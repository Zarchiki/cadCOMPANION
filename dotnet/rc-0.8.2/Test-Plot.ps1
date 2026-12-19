param([Parameter(Mandatory)][string]$BuildDir,[Parameter(Mandatory)][string]$Python)
$ErrorActionPreference='Stop'
$env:LOCALAPPDATA=(New-Item -ItemType Directory "$BuildDir\test-plot-$([guid]::NewGuid().ToString('N'))").FullName
$root="$env:LOCALAPPDATA\cadCompanion\RevisionV082"
$client="$BuildDir\Client\Plot.ps1"
foreach($n in 'inbox','claimed','receipts','publication'){$null=New-Item -ItemType Directory "$root\$n"}
function Get-Process {param($Id) [pscustomobject]@{Id=$Id;ProcessName='acad'}}
function Sha($file){(Get-FileHash $file).Hash}
function JsonFile($file,$data){[IO.File]::WriteAllText($file,($data|ConvertTo-Json -Compress))}
$source="$env:LOCALAPPDATA\scratch.dwg"
[IO.File]::WriteAllText($source,'synthetic DWG')
$p=& $client -Action stage -Source $source -Layout Layout1 -Media ISO_A3 |ConvertFrom-Json
$dir=Split-Path $p.open_copy
$id=$p.id
if($p.status -ne 'STAGED_NOT_SUBMITTED' -or (Sha $source) -ne (Sha $p.open_copy)){throw 'STAGE'}
$sha=Sha "$BuildDir\cadCompanion.RevisionHost.dll"
JsonFile "$root\host.json" @{state='IDLE';pid=$PID;root=$root;sha=$sha;session=('a'*32);quietSamples=2;cmdactive=0;blockeditor=0;utc=[datetime]::UtcNow}
try{& $client -Action submit -Id $id -PlanSha256 ('0'*64);throw 'accepted'}catch{if($_.Exception.Message -ne 'PLAN_CHANGED'){throw}}
$j=& $client -Action submit -Id $id -PlanSha256 $p.plan_sha256|ConvertFrom-Json
if($j.id -ne $id -or $j.status -ne 'QUEUED_NOT_EXECUTED'){throw 'SUBMIT'}
$claim="$root\claimed\$id.json"
Move-Item -LiteralPath "$root\inbox\$id.json" -Destination $claim
function Lookup($expected){
 $r=& $client -Action receipt -Id $id -Python $Python|ConvertFrom-Json
 if($r.status -ne $expected -or $r.release -or $r.automatic_replay){throw ($r|ConvertTo-Json)}
}
Lookup HOLD
& $Python "$PSScriptRoot\Test-Pdf.py" "$BuildDir\Client" $p.output
if($LASTEXITCODE){throw 'PDF'}
$record="$root\publication\$id.json"
JsonFile $record @{id=$id;source=$p.open_copy;source_sha256=(Sha $source);claim_sha256=(Sha $claim);revision=$p.output;revision_sha256=(Sha $p.output)}
Lookup HOLD
[IO.File]::WriteAllText("$root\publication\$id.moved",(Sha $record))
function CheckNext {
 JsonFile "$root\host.json" @{state='IDLE';pid=$PID;root=$root;sha=$sha;session=('a'*32);quietSamples=2;cmdactive=0;blockeditor=0;utc=[datetime]::UtcNow}
 $new=& "$BuildDir\Client\DrawingR05.ps1" -Action inspect -Source $source|ConvertFrom-Json
 if($new.status -ne 'QUEUED_NOT_EXECUTED'){throw 'NEXT_JOB'}
 Move-Item -LiteralPath "$root\inbox\$($new.id).json" -Destination $env:LOCALAPPDATA
}
Lookup PDF_RECOVERED_QA_PASS
CheckNext
JsonFile "$root\receipts\$id.json" @{id=$id;status='PDF_PUBLISHED_PENDING_QA';pid=$PID;pdf=$p.output;sha256=(Sha $p.output);source_sha256=(Sha $source)}
Lookup PDF_QA_PASS
CheckNext
try{& $client -Action submit -Id $id -PlanSha256 $p.plan_sha256;throw 'accepted'}catch{if($_.Exception.Message -ne 'EXISTING_ID_LOOKUP_ONLY'){throw}}
[IO.File]::AppendAllText($p.output,'drift')
Lookup HOLD
try{CheckNext;throw 'accepted drift'}catch{if($_.Exception.Message -ne 'PLOT_CLAIM_UNRESOLVED'){throw}}
if((Get-ChildItem "$root\inbox") -or @(Get-ChildItem $dir -Filter *.pdf).Count -ne 1){throw 'DUPLICATE'}
"PASS $dir"
