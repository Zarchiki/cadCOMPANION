param([string]$Fixture)
$ErrorActionPreference='Stop'
if(!$Fixture -and (Get-Content "$PSScriptRoot\Client\host.sha256" -Raw).Trim() -eq 'BUILD_REQUIRED'){throw 'RUN_FROM_BUILD'}
$id='testjob01'
if($Fixture -and ([IO.Path]::GetDirectoryName($Fixture) -ne "$PSScriptRoot\build" -or [IO.Path]::GetFileName($Fixture) -notmatch "^test-[0-9a-f]{32}$" -or (Get-ChildItem -LiteralPath $Fixture -Force))){throw "EMPTY_TEST_DIRECTORY_REQUIRED"}
if(!$Fixture){
  $dir=New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ("build\test-"+[guid]::NewGuid().ToString('N')))
  & pwsh -NoProfile -File $PSCommandPath -Fixture $dir.FullName
  if($LASTEXITCODE){throw 'Producer failed'}
  $env:LOCALAPPDATA=$dir.FullName
  $root=Join-Path $dir.FullName 'cadCompanion\RevisionQueryDev'
  $id=Get-Content (Join-Path $dir.FullName job.txt)
  Write-Output "Evidence $root job=$id"
  Add-Type -Path (Join-Path $PSScriptRoot Publication.cs)
  $duplicate=Join-Path $root "inbox\$id.json"
  [IO.File]::WriteAllText($duplicate,'{"edits":[{"op":"erase"}]}')
  if([RevisionPublication]::Claim($root,$id,$duplicate,(Join-Path $root "claimed\$id.json"),(Join-Path $root "receipts\$id.json"))){throw 'Duplicate accepted'}
  $launcher=Join-Path $PSScriptRoot Client\DrawingR05.ps1
  $bad=& pwsh -NoProfile -File $launcher -Action edit -Id $id -Edits different.json | ConvertFrom-Json
  if($bad.status -ne 'HOLD' -or $bad.reason -ne 'EXISTING_ID_LOOKUP_ONLY_NO_PAYLOAD'){throw 'Different payload accepted'}
  $cut=& pwsh -NoProfile -File $launcher -Action edit -Id interrupted01 | ConvertFrom-Json
  if($cut.reason -ne 'PUBLICATION_UNCONFIRMED'){throw 'Interrupted publication falsely confirmed'}
  Write-Output "Duplicate quarantined, payload rejected, interrupted reservation HOLD"
  function Check-Result($action,$expected){
    $r=& pwsh -NoProfile -File (Join-Path $PSScriptRoot Client\DrawingR05.ps1) -Action $action -Id $id | ConvertFrom-Json
    if($LASTEXITCODE -or $r.status -ne $expected -or $r.id -ne $id -or $r.automatic_replay -ne $false){throw ($r|ConvertTo-Json)}
    if(@(Get-ChildItem $root -Filter '*.dwg').Count -ne 1 -or @(Get-ChildItem "$root\inbox").Count){throw 'Revision count or replay'}
    Write-Output "$action $expected count=1"
  }
  Check-Result edit PUBLISHED_RECEIPT_RECOVERED
  Check-Result receipt PUBLISHED_RECEIPT_RECOVERED
  $result=Join-Path $root 'sample_R001.dwg'
  $original=[IO.File]::ReadAllBytes($result)
  try{
    [IO.File]::AppendAllText($result,'drift')
    Check-Result edit HOLD
  }finally{[IO.File]::WriteAllBytes($result,$original)}
  Check-Result receipt PUBLISHED_RECEIPT_RECOVERED
  # Copy only the confirmed job into a fresh synthetic queue.
  $env:LOCALAPPDATA=Join-Path $dir.FullName 'next'
  $next=Join-Path $env:LOCALAPPDATA 'cadCompanion\RevisionQueryDev'
  foreach($name in 'inbox','claimed','receipts','publication'){
    $null=New-Item -ItemType Directory -Path "$next\$name"
  }
  foreach($item in "claimed\$id.json","publication\$id.json","publication\$id.moved"){
    Copy-Item "$root\$item" "$next\$item"
  }
  function Get-Process {param($Id) [pscustomobject]@{ProcessName='acad';Id=$Id}}
  $heartbeat=Get-Content "$root\host.json" -Raw|ConvertFrom-Json
  $heartbeat.root=$next
  $heartbeat.pid=$PID
  $heartbeat.utc=[datetime]::UtcNow
  $heartbeat|ConvertTo-Json|Set-Content "$next\host.json"
  $source=Join-Path $dir.FullName sample.dwg
  [IO.File]::WriteAllText("$next\ops.json",'[{"op":"circle","center":[2,3],"radius":7}]')
  $params=@{Source=$source;OutputFolder=$next;Edits="$next\ops.json";ExpectedSha256=(Get-FileHash $source).Hash}
  function Expect-Blocked {
    try {& $launcher -Action edit @params;throw 'Unexpected enqueue'}
    catch {if($_.Exception.Message -ne 'JOB_PENDING_OR_UNRESOLVED_NO_JOB_SENT'){throw}}
  }
  $marker="$next\publication\$id.moved"
  [IO.File]::WriteAllText($marker,'invalid')
  Expect-Blocked
  Copy-Item "$root\publication\$id.moved" $marker -Force
  $newJob=& $launcher -Action edit @params|ConvertFrom-Json
  if($newJob.status -ne 'QUEUED_NOT_EXECUTED' -or $newJob.id -eq $id -or
     !(Test-Path "$next\inbox\$($newJob.id).json")){throw 'Recovered job blocked new request'}
  Expect-Blocked
  if(@(Get-ChildItem "$next\inbox").Count -ne 1 -or (Get-ChildItem "$next\receipts")){throw 'Unexpected queue mutation'}
  Write-Output 'Recovered job permits new request. Invalid marker and pending job block writes.'
  return
}
$root=Join-Path $Fixture 'cadCompanion\RevisionQueryDev'
$null=New-Item -ItemType Directory -Path (Join-Path $root claimed) -Force
Add-Type -Path (Join-Path $PSScriptRoot Publication.cs)
$env:LOCALAPPDATA=$Fixture
$source=Join-Path $Fixture sample.dwg
$output=Join-Path $root sample_R001.dwg
$tmp=Join-Path $root staged.tmp
[IO.File]::WriteAllText($source,'synthetic source')
$pin=(Get-FileHash $source).Hash
[IO.File]::WriteAllText($tmp,'synthetic fixture')
$hash=(Get-FileHash $tmp).Hash
foreach($name in 'inbox','receipts'){$null=New-Item -ItemType Directory -Path (Join-Path $root $name)}
# Simulated heartbeat only. Exercise the unchanged launcher and file queue.
function Get-Process {param($Id) [pscustomobject]@{ProcessName='acad'}}
[IO.File]::WriteAllText("$root\host.json",(@{state='IDLE';pid=$PID;root=$root;sha=(Get-Content "$PSScriptRoot\Client\host.sha256" -Raw).Trim();session=("a"*32);cmdactive=0;blockeditor=0;quietSamples=2;utc=[datetime]::UtcNow}|ConvertTo-Json))
[IO.File]::WriteAllText("$Fixture\ops.json",'[{"op":"circle","center":[0,0],"radius":5}]')
[IO.File]::WriteAllText("$Fixture\pins.json",(@{'ref.dwg'=$pin}|ConvertTo-Json))
$params=@{Source=$source;OutputFolder=$root;Edits="$Fixture\ops.json";XrefPins="$Fixture\pins.json";ExpectedSha256=$pin}
$launcher=Join-Path $PSScriptRoot Client\DrawingR05.ps1
$plan=& $launcher -Action plan @params | ConvertFrom-Json
$submit=& $launcher -Action edit @params | ConvertFrom-Json
$id=$submit.id
if($plan.status -ne 'PLAN_ONLY' -or $submit.status -ne 'QUEUED_NOT_EXECUTED'){throw 'Launcher failed'}
[IO.File]::WriteAllText("$Fixture\job.txt",$id)
$claim="$root\claimed\$id.json"
if(![RevisionPublication]::Claim($root,$id,"$root\inbox\$id.json",$claim,"$root\receipts\$id.json")){throw 'Claim failed'}
$jobData=Get-Content $claim -Raw | ConvertFrom-Json
if($jobData.output_folder -ne $plan.effective_output_folder -or $plan.xref_pins -ne 1 -or $jobData.xref_pins.'ref.dwg' -ne $pin){throw 'Queue mismatch'}
$digest=(Get-FileHash $claim).Hash
$null=New-Item -ItemType Directory -Path "$root\receipts\$id.json"
foreach($job in @('blocked01','interrupted01','collision01')){
  Copy-Item -LiteralPath $claim -Destination "$root\claimed\$job.json"
}
$null=New-Item -ItemType Directory -Path (Join-Path $root 'publication\blocked01.json') -Force
try{[RevisionPublication]::Publish($root,'blocked01',$source,$pin,$tmp,$output,$hash,$digest);throw 'Unexpected publish'}catch [System.Management.Automation.MethodInvocationException]{}
try{[RevisionPublication]::Publish($root,'interrupted01',$source,$pin,$tmp,$output,$pin,$digest);throw 'Unexpected publish'}catch [IO.IOException]{if($_.Exception.Message -notmatch 'STAGED_REVISION_DRIFT'){throw}}
if(Test-Path $output){throw 'Published without reservation'}
[RevisionPublication]::Publish($root,$id,$source,$pin,$tmp,$output,$hash,$digest)
try{[RevisionPublication]::Publish($root,'collision01',$source,$pin,$source,$output,$pin,$digest);throw 'Unexpected overwrite'}catch [IO.IOException]{if($_.Exception.Message -notmatch 'PUBLICATION_PATH_UNAVAILABLE'){throw}}
if((Get-FileHash $output).Hash -ne $hash -or (Get-FileHash $source).Hash -ne $pin){throw 'Hash drift'}
try{[IO.File]::WriteAllText((Join-Path $root "receipts\$id.json"),'{}');throw 'Unexpected receipt'}catch [System.UnauthorizedAccessException]{}
Write-Output "Producer PID $PID reservation failure blocked, receipt unavailable"
