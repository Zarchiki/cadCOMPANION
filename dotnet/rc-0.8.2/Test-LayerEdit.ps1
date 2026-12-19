param([Parameter(Mandatory)][string]$BuildDir)
$ErrorActionPreference='Stop'
$client=Join-Path $BuildDir 'Client\DrawingR05.ps1'
$sha=(Get-FileHash "$BuildDir\cadCompanion.RevisionHost.dll").Hash
if((Get-Content "$BuildDir\Client\host.sha256" -Raw).Trim() -ne $sha){throw 'HOST_HASH'}
$lab=Join-Path $BuildDir ('layers-'+[guid]::NewGuid().ToString('N'))
$env:LOCALAPPDATA=$lab
$q="$lab\cadCompanion\RevisionV082"
foreach($name in 'inbox','claimed','receipts'){$null=New-Item -ItemType Directory "$q\$name"}
Add-Type -Path "$PSScriptRoot\LayerEdit.cs","$PSScriptRoot\LayerFixture.cs" -CompilerOptions '/nullable:enable'
$passed=[Collections.Generic.List[string]]::new()
function Check($valid,$label){if(!$valid){throw $label};$passed.Add($label)}
function Reject($json,$reason,$current=$false,$dependent=$false){
 try{$null=[LayerFixture]::Apply($json,$current,$dependent);throw 'unexpected success'}
 catch{Check ($_.Exception.GetBaseException().Message -eq $reason) $reason}
}
$change='{"op":"layer_update","layer":"A-WALL","on":false,"frozen":true,"locked":true,"color":3,"linetype":"Continuous","lineweight":25,"plottable":false}'
$freeze='{"op":"viewport_layer","layout":"Layout1","viewport_handle":"2F","layer":"A-WALL","action":"freeze"}'
$thaw=$freeze.Replace('freeze','thaw')
function ApplyFixture($json){[LayerFixture]::Apply($json,$false,$false)|ConvertFrom-Json}
$r=ApplyFixture $change
Check (!$r.On -and $r.Frozen -and $r.Locked -and !$r.Plottable -and $r.ColorIndex -eq 3 -and $r.Linetype -eq 'Continuous' -and $r.Lineweight -eq 25) 'update'
$r=ApplyFixture '{"op":"layer_update","layer":"A-WALL","locked":true}'
Check ($r.Locked -and $r.ColorIdentity -eq 'RGB:1,2,3' -and $r.Linetype -eq 'Hidden' -and !$r.Frozen -and $r.On) 'preserve unspecified properties'
Check (((ApplyFixture $freeze).ids -join ',') -eq '1,2,3') 'freeze one layer'
Check (((ApplyFixture $thaw).ids -join ',') -eq '1,3') 'thaw one layer'
Check ([LayerFixture]::Idempotent()) 'idempotent viewport changes'
Reject $change CURRENT_LAYER_VISIBILITY $true
Reject $change XREF_LAYER_READ_ONLY $false $true
Reject $freeze XREF_LAYER_READ_ONLY $false $true
Reject ($freeze.Replace('Layout1','Model')) PAPER_LAYOUT_REQUIRED
Reject ($freeze.Replace('2F','0')) INVALID_VIEWPORT_HANDLE
Reject ($freeze.Replace('freeze','reset')) INVALID_VIEWPORT_ACTION
Reject ($change.Replace('A-WALL','*')) EXACT_LOCAL_NAME_REQUIRED
Reject ($change.Replace('Continuous','Missing')) LINETYPE_NOT_FOUND
Reject ($change.Replace(':25',':27')) INVALID_LINEWEIGHT
Reject ($change.Replace(':3',':256')) ACI_REQUIRED
Reject ($change.Replace('"on":false','"on":0')) BOOLEAN_REQUIRED
Reject ($change.Replace('"on":false','"on":true,"on":false')) UNEXPECTED_LAYER_FIELD
Reject '{"op":"layer_update","layer":"Defpoints","plottable":true}' DEFPOINTS_NOT_PLOTTABLE
Reject '{"op":"layer_update","layer":"A"}' EMPTY_LAYER_UPDATE
function Get-Process {param($Id) [pscustomobject]@{ProcessName='acad';Id=$Id}}
@{pid=$PID;state='IDLE';root=$q;sha=$sha;session=('a'*32);quietSamples=2;cmdactive=0;blockeditor=0;utc=[datetime]::UtcNow}|ConvertTo-Json|Set-Content "$q\host.json"
$src="$lab\sample.dwg"
[IO.File]::WriteAllText($src,'synthetic')
[IO.File]::WriteAllText("$lab\ops.json","[$change,$freeze]")
$params=@{Source=$src;ExpectedSha256=(Get-FileHash $src).Hash;Edits="$lab\ops.json";OutputFolder=$lab}
try{& $client -Action inspect @params;throw 'accepted'}catch{Check ($_.Exception.Message -eq 'UNSUPPORTED_READ_QUERY') 'inspect rejects writes'}
$plan=& $client -Action plan @params|ConvertFrom-Json
Check ($plan.status -eq 'PLAN_ONLY' -and !$plan.writes -and !(Get-ChildItem "$q\inbox")) 'dry run'
$j=& $client -Action edit @params|ConvertFrom-Json
$job=Get-Content "$q\inbox\$($j.id).json" -Raw|ConvertFrom-Json
Check ($job.operation -eq 'edit_batch' -and $job.edits[0].op -eq 'layer_update' -and $job.edits[1].viewport_handle -ceq '2F' -and $job.edits[1].action -eq 'freeze' -and $job.source_sha256 -eq $params.ExpectedSha256) 'queue payload'
@{simulation=$true;passed=$passed.Count;checks=$passed;sha=$sha}|ConvertTo-Json|Set-Content "$lab\result.json"
"PASS $($passed.Count) $lab"
