param([Parameter(Mandatory)]$BuildDir,[Parameter(Mandatory)]$Fixture)
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Test-NativeQuery.ps1" -BuildDir $BuildDir -Fixture $Fixture
$lab=(New-Item -Type Directory "$BuildDir\revision-$([guid]::NewGuid().ToString('N'))").FullName
$source="$lab\circle.dwg"
Copy-Item -LiteralPath $Fixture -Destination $source
$pin=(Get-FileHash $source).Hash
if($pin -ne '6689EA305FDBBB5311377B2A7BB5B7193F565048B80637510DC24C0441D32955'){throw 'SOURCE'}
$client="$BuildDir\Client\DrawingR05.ps1"
$edits="$lab\ops.json"
'[{"op":"circle","center":[2,3],"radius":7}]'|Set-Content $edits
$opts=@{Source=$source;Edits=$edits;ExpectedSha256=$pin;OutputFolder=$lab}
$plan=& $client -Action plan @opts|ConvertFrom-Json
$plan|ConvertTo-Json|Set-Content "$lab\plan.json"
if($plan.status -ne 'PLAN_ONLY' -or $plan.source_sha256 -ne $pin -or $plan.effective_output_folder -ne $lab){throw 'PLAN'}
$job=& $client -Action edit @opts|ConvertFrom-Json
$job|ConvertTo-Json|Set-Content "$lab\job.json"
if(!$job.id -or $job.status -ne 'QUEUED_NOT_EXECUTED'){throw 'SUBMIT'}
$until=[datetime]::UtcNow.AddSeconds(30)
do{
 Start-Sleep -Milliseconds 500
 $r=& $client -Action receipt -Id $job.id|ConvertFrom-Json
}while($r.reason -eq 'PUBLICATION_EVIDENCE_MISSING' -and [datetime]::UtcNow -lt $until)
$r|ConvertTo-Json -Depth 15|Set-Content "$lab\receipt.json"
if($r.status -ne 'REVISION_WRITTEN_REOPENED' -or $r.id -ne $job.id -or $r.pid -ne $job.host_pid -or $r.model_entity_delta -ne 1 -or $r.source_sha256 -ne $pin -or (Split-Path $r.revision) -ne $lab){throw 'REVISION'}
$again=& $client -Action edit -Id $job.id|ConvertFrom-Json
if($again.revision_sha256 -ne $r.revision_sha256 -or (Get-FileHash $r.revision).Hash -ne $r.revision_sha256 -or (Get-FileHash $source).Hash -ne $pin -or @(Get-ChildItem $lab -Filter *.dwg).Count -ne 2){throw 'DRIFT'}
"PASS $lab"
