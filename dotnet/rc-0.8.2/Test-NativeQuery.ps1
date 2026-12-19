param([Parameter(Mandatory)][string]$BuildDir,[Parameter(Mandatory)][string]$Fixture)
$ErrorActionPreference='Stop'
$expected='6689EA305FDBBB5311377B2A7BB5B7193F565048B80637510DC24C0441D32955'
if((Get-FileHash -LiteralPath $Fixture).Hash -ne $expected){throw 'DISPOSABLE_CIRCLE_REQUIRED'}
$client=Join-Path $BuildDir 'Client\DrawingR05.ps1'
$dll=(Resolve-Path "$BuildDir\cadCompanion.RevisionHost.dll").Path
$sha=(Get-FileHash $dll).Hash
if($sha -ne (Get-Content "$BuildDir\Client\host.sha256" -Raw).Trim()){throw 'PAIR'}
$readyUntil=[datetime]::UtcNow.AddSeconds(20)
do{
 Start-Sleep -Milliseconds 400
 $state=& $client -Action status|ConvertFrom-Json
}until($state.state -eq 'READY' -or [datetime]::UtcNow -ge $readyUntil)
if($state.state -ne 'READY'){throw 'DEV_HOST_NOT_READY_NO_JOB_SENT'}
$cad=@(Get-Process -Name acad)
if($cad.Count -ne 1 -or $cad[0].Id -ne $state.pid){throw 'HOST_MISMATCH'}
$mods=@($cad[0].Modules|Where-Object ModuleName -like 'cadCompanion*')
if($mods.Count -ne 1 -or $mods[0].FileName -ne $dll){throw 'WRITER_MISMATCH'}
$lab=(New-Item -Type Directory "$BuildDir\native-$([guid]::NewGuid().ToString('N'))").FullName
$src="$lab\copy.dwg"
Copy-Item -LiteralPath $Fixture -Destination $src
foreach($space in 'Model','Layout1','Layers'){
 $op="$lab\$space.json"
 if($space -eq 'Layers'){
   '[{"op":"list_layers","pattern":"0"}]'|Set-Content $op
 }else{
 @(@{op='query_entities';space=$space;object_types=@('AcDbCircle');bbox=@(450,320,490,360)})|ConvertTo-Json -AsArray -Depth 6|Set-Content $op
 }
 $j=& $client -Action inspect -Source $src -ExpectedSha256 $expected -Edits $op|ConvertFrom-Json
 $j|ConvertTo-Json|Set-Content "$lab\$space-job.json"
 if($j.status -ne 'QUEUED_NOT_EXECUTED' -or $j.host_pid -ne $state.pid){throw 'SUBMIT'}
 $until=[datetime]::UtcNow.AddSeconds(25)
 do{
   Start-Sleep -Milliseconds 500
   $r=& $client -Action receipt -Id $j.id|ConvertFrom-Json
 }while($r.reason -eq 'PUBLICATION_EVIDENCE_MISSING' -and [datetime]::UtcNow -lt $until)
 $r|ConvertTo-Json -Depth 20|Set-Content "$lab\$space-result.json"
 $answer=$r.query_entities
 if($r.status -ne 'SAVED_COPY_INSPECTED' -or $r.id -ne $j.id -or $r.pid -ne $state.pid -or $r.source -ne $src -or $r.source_sha256 -ne $expected -or $r.write_performed -ne $false -or ($space -ne 'Layers' -and $answer.space -ne $space)){throw 'UNCONFIRMED'}
 if($space -eq 'Model'){
   if($answer.matched_count -ne 1 -or $answer.entities[0].handle -ne '80' -or [math]::Abs($answer.total_area-([math]::PI*289)) -gt 0.001){throw 'CIRCLE'}
 }elseif($space -eq 'Layers'){
   if($r.list_layers.matched_count -ne 1 -or $r.list_layers.layers[0].name -ne '0'){throw 'LAYER_ZERO'}
 }elseif($answer.matched_count -ne 0){throw 'LAYOUT'}
 if((Get-FileHash $src).Hash -ne $expected -or @(Get-ChildItem $lab -Filter '*.dwg').Count -ne 1){throw 'DRIFT'}
}
"PASS $lab"
