param([Parameter(Mandatory)][string]$BuildDir)
$ErrorActionPreference='Stop'
$client=Join-Path $BuildDir 'Client\DrawingR05.ps1'
$sha=(Get-FileHash "$BuildDir\cadCompanion.QueryDev.dll").Hash
if((Get-Content "$BuildDir\Client\host.sha256" -Raw).Trim() -ne $sha){throw 'HOST_HASH'}
$lab=Join-Path $BuildDir ('test-'+[guid]::NewGuid().ToString('N'))
$env:LOCALAPPDATA=$lab
$q="$lab\cadCompanion\RevisionQueryDev"
foreach($name in 'inbox','claimed','receipts'){$null=New-Item -Type Directory "$q\$name"}
Add-Type -Path "$PSScriptRoot\LayerQuery.cs","$PSScriptRoot\EntityQuery.cs","$PSScriptRoot\QueryFixture.cs" -CompilerOptions '/nullable:enable'
function Check($pass,$reason){if(!$pass){throw $reason}}
function Query($fields){[QueryFixture]::Run('{"op":"query_entities",'+$fields+'}')|ConvertFrom-Json}
$r=Query '"layer_pattern":"a-wa*","limit":1'
Check ($r.matched_count -eq 2 -and $r.returned_count -eq 1 -and $r.truncated -and $r.total_area -eq 20 -and $r.total_length -eq 12 -and $r.by_layer.'A-Wall' -eq 2) 'aggregate'
$r=Query '"bbox":[10,10,10,10]'
Check ($r.matched_count -eq 2 -and $r.skipped_missing_bbox -eq 1) 'bbox'
$r=Query '"space":"Layout1","layer_pattern":["B-*","A-*"],"object_types":["acdbtext"],"text_contains":"ROOM 13"'
Check ($r.space -eq 'Layout1' -and $r.matched_count -eq 1 -and $r.entities[0].handle -eq 'D') 'text'
Check ((Query '"layer_pattern":"missing"').matched_count -eq 0) 'empty'
foreach($bad in '"limit":0','"limit":1001','"bbox":[1,2,0,0]','"bbox":[1]','"unknown":1','"space":""','"limit":5,"limit":2'){
  try{$null=Query $bad;throw 'accepted'}catch{if($_.Exception.GetBaseException().Message -ne 'INVALID_ENTITY_QUERY'){throw}}
}
$layers=[QueryFixture]::Layers('{"op":"list_layers","pattern":"a-*","viewport_handle":"EF","limit":1}')|ConvertFrom-Json
Check ($layers.matched_count -eq 2 -and $layers.truncated -and $layers.layers[0].viewport_frozen -and !$layers.layers[0].frozen -and $layers.layers[0].locked) 'viewport'
$all=[QueryFixture]::Layers('{"op":"list_layers","pattern":["0","a-*"]}')|ConvertFrom-Json
Check ($all.returned_count -eq 3 -and $all.layers[0].current -and $null -eq $all.layers[0].viewport_frozen -and !$all.layers[2].plottable) 'global layers'
foreach($bad in '"pattern":[]','"limit":1001','"viewport_handle":"0"','"viewport_handle":"not-a-handle"','"locked":true'){
 try{$null=[QueryFixture]::Layers('{"op":"list_layers",'+$bad+'}');throw 'accepted'}catch{if($_.Exception.GetBaseException().Message -ne 'INVALID_LAYER_QUERY'){throw}}
}
function Get-Process {param($Id) [pscustomobject]@{Id=$Id;ProcessName='acad'}}
@{pid=$PID;state='IDLE';utc=[datetime]::UtcNow;root=$q;sha=$sha;session=('a'*32);quietSamples=2;cmdactive=0;blockeditor=0}|ConvertTo-Json|Set-Content "$q\host.json"
$src="$lab\fixture.dwg"
[IO.File]::WriteAllText($src,'synthetic only')
$pin=(Get-FileHash $src).Hash
$params=@{Source=$src;ExpectedSha256=$pin;Edits="$lab\query.json"}
function Reject($action,$json,$code){
 [IO.File]::WriteAllText($params.Edits,$json)
 try{& $client -Action $action @params;throw 'accepted'}catch{if($_.Exception.Message -ne $code){throw}}
}
Reject edit '[{"op":"query_entities"}]' USE_INSPECT_FOR_READ_QUERY
Reject edit '[{"op":"list_layers"}]' USE_INSPECT_FOR_READ_QUERY
Reject inspect '[{"op":"list_layers"},{"op":"block_read"}]' SINGLE_LAYER_QUERY_REQUIRED
Reject inspect '[{"op":"erase"}]' UNSUPPORTED_READ_QUERY
Reject inspect '[{"op":"query_entities"},{"op":"block_read"}]' SINGLE_ENTITY_QUERY_REQUIRED
[IO.File]::WriteAllText($params.Edits,'[{"op":"query_entities","layer_pattern":["A-*"],"bbox":[1,2,3,4],"limit":1}]')
$plan=& $client -Action plan @params|ConvertFrom-Json
Check ($plan.status -eq 'PLAN_ONLY' -and !$plan.writes -and !(Get-ChildItem "$q\inbox")) 'plan'
$j=& $client -Action inspect @params|ConvertFrom-Json
$request=Get-Content "$q\inbox\$($j.id).json" -Raw|ConvertFrom-Json
Check ($request.operation -eq 'inspect_copy' -and $request.edits[0].op -eq 'query_entities' -and $request.edits[0].bbox.Count -eq 4 -and $request.source_sha256 -eq $pin) 'inspect'
@{status='SAVED_COPY_INSPECTED';id=$j.id;source=$src;source_sha256=$pin;write_performed=$false;query_entities=$r}|ConvertTo-Json -Depth 10|Set-Content "$q\receipts\$($j.id).json"
$reply=& $client -Action receipt -Id $j.id|ConvertFrom-Json
Check ($reply.query_entities.entities[0].handle -eq 'D' -and !$reply.write_performed -and (Get-FileHash $src).Hash -eq $pin) 'lookup'
Move-Item -LiteralPath "$q\inbox\$($j.id).json" -Destination "$q\claimed\$($j.id).json"
[IO.File]::WriteAllText($params.Edits,'[{"op":"list_layers","pattern":["A-*"],"viewport_handle":"EF"}]')
$heartbeat=Get-Content "$q\host.json" -Raw|ConvertFrom-Json
$heartbeat.utc=[datetime]::UtcNow
$heartbeat|ConvertTo-Json|Set-Content "$q\host.json"
$j=& $client -Action inspect @params|ConvertFrom-Json
$request=Get-Content "$q\inbox\$($j.id).json" -Raw|ConvertFrom-Json
Check ($request.operation -eq 'inspect_copy' -and $request.edits[0].op -eq 'list_layers' -and $request.edits[0].viewport_handle -eq 'EF') 'inspect layers'
@{status='SAVED_COPY_INSPECTED';id=$j.id;source=$src;source_sha256=$pin;write_performed=$false;list_layers=$layers}|ConvertTo-Json -Depth 10|Set-Content "$q\receipts\$($j.id).json"
$reply=& $client -Action receipt -Id $j.id|ConvertFrom-Json
Check ($reply.list_layers.layers[0].name -eq 'A-WALL' -and !$reply.write_performed -and (Get-FileHash $src).Hash -eq $pin) 'lookup layers'
@{result='PASS';simulation=$true;sha=$sha;filters=6;invalid=12;blocked=5;client=5}|ConvertTo-Json|Tee-Object "$lab\result.json"
