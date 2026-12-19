param(
 [Parameter(Mandatory)][ValidateSet('stage','submit','receipt')]$Action,
 [string]$Source,[string]$Layout,[string]$Media,[string]$Device='DWG To PDF.pc3',
 [string]$Style='',[switch]$Portrait,
 [ValidatePattern('^[a-f0-9]{32}$')][string]$Id,
 [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$PlanSha256,
 [string]$Python='python',[ValidateRange(0,180)][int]$WaitSeconds=0
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'cadCompanion\RevisionQueryDev'
function Require($ok,$why){if(!$ok){throw $why}}
function HashFile($file){
 $stream=[IO.File]::Open($file,'Open','Read','ReadWrite')
 try{[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}finally{$stream.Dispose()}
}
function Plain($path){
 Require ($path -match '^[a-zA-Z]:\\' -and !$path.Substring(2).Contains(':') -and [IO.Path]::GetFullPath($path) -eq $path) 'LOCAL_PATH_REQUIRED'
 for($n=$path;$n;$n=[IO.Path]::GetDirectoryName($n)){
  if(Test-Path -LiteralPath $n){Require (!((Get-Item -LiteralPath $n -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) 'LINK_REJECTED'}
 }
}
function SaveNew($file,$data){
 $stream=[IO.File]::Open($file,'CreateNew','Write','None')
 try{$stream.Write([Text.Encoding]::UTF8.GetBytes(($data|ConvertTo-Json -Depth 8 -Compress)));$stream.Flush($true)}finally{$stream.Dispose()}
}
Plain $root
if($Action -eq 'stage'){
 Require (!$Id -and $Source -and $Layout.Trim() -and $Layout -ne 'Model' -and $Media.Trim()) 'SOURCE_LAYOUT_MEDIA_REQUIRED'
 Plain $Source
 Require ([IO.Path]::GetExtension($Source) -eq '.dwg' -and (Test-Path -LiteralPath $Source -PathType Leaf)) 'DWG_REQUIRED'
 $Id=[guid]::NewGuid().ToString('N')
}elseif(!$Id){throw 'ID_REQUIRED'}
$dir="$root\plots\$Id"
$copy="$dir\sheet.dwg"
$file="$dir\plan.json"
Plain $dir
if($Action -eq 'stage'){
 $null=New-Item -ItemType Directory -Path $dir
 $pin=HashFile $Source
 [IO.File]::Copy($Source,$copy,$false)
 Require ((HashFile $copy) -eq $pin -and (HashFile $Source) -eq $pin) 'SOURCE_DRIFT'
 SaveNew $file ([ordered]@{id=$Id;stage=$dir;copy=$copy;original=$Source;source_sha256=$pin;layout=$Layout;device=$Device;media=$Media;style=$Style;landscape=!$Portrait})
 [ordered]@{status='STAGED_NOT_SUBMITTED';id=$Id;plan=$file;plan_sha256=(HashFile $file);open_copy=$copy;output="$dir\sheet.pdf"}|ConvertTo-Json
 return
}
if($Action -eq 'receipt'){
 $until=[datetime]::UtcNow.AddSeconds($WaitSeconds)
 while([datetime]::UtcNow -lt $until -and !(Test-Path "$root\receipts\$Id.json" -PathType Leaf) -and !(Test-Path "$root\publication\$Id.moved" -PathType Leaf)){Start-Sleep -Milliseconds 400}
 & $Python "$PSScriptRoot\VerifyPlot.py" $root $Id
 if($LASTEXITCODE){throw 'PDF_QA_PROCESS_FAILED'}
 return
}
Plain $file
Plain $copy
Require ($PlanSha256 -and (HashFile $file) -eq $PlanSha256) 'PLAN_CHANGED'
$p=Get-Content $file -Raw|ConvertFrom-Json
Plain $p.original
Require ($p.id -ceq $Id -and $p.stage -eq $dir -and $p.copy -eq $copy -and $p.source_sha256 -eq (HashFile $copy) -and $p.source_sha256 -eq (HashFile $p.original)) 'STAGE_DRIFT'
foreach($sub in 'inbox','claimed','receipts','publication'){Plain "$root\$sub"}
Plain "$root\client-enqueue.lock"
$lock=[IO.File]::Open("$root\client-enqueue.lock",'OpenOrCreate','ReadWrite','None')
try{
 foreach($path in "$dir\intent.json","$dir\sheet.pdf","$dir\render.pdf","$root\claimed\$Id.json","$root\inbox\$Id.json","$root\receipts\$Id.json","$root\publication\$Id.json","$root\publication\$Id.moved"){
  Require (!(Test-Path -LiteralPath $path)) 'EXISTING_ID_LOOKUP_ONLY'
 }
 $h=& "$PSScriptRoot\DrawingR05.ps1" -Action status|ConvertFrom-Json
 Require ($h.state -eq 'READY') 'HOST_NOT_READY'
 . "$PSScriptRoot\PlotGuard.ps1"
 Require (!(Get-ChildItem "$root\inbox" -Force)) 'QUEUE_BUSY_OR_UNRESOLVED'
 foreach($prior in Get-ChildItem "$root\claimed" -Filter '*.json' -Force){
  if(Test-PlotClaim $root $prior){continue}
  $result=Get-Content -LiteralPath "$root\receipts\$($prior.Name)" -Raw|ConvertFrom-Json
  Require ($result.id -ceq $prior.BaseName -and $result.status -in 'REVISION_WRITTEN_REOPENED','SAVED_COPY_INSPECTED','HOLD') 'QUEUE_BUSY_OR_UNRESOLVED'
  if($result.status -eq 'HOLD'){
   Require (!$result.revision -and !(Test-Path "$root\publication\$($prior.Name)") -and !(Test-Path "$root\publication\$($prior.BaseName).moved")) 'QUEUE_BUSY_OR_UNRESOLVED'
  }
 }
 $tmp="$dir\request.tmp"
 SaveNew $tmp ([ordered]@{operation='plot_staged_a3';source=$copy;source_sha256=$p.source_sha256;plan_sha256=$PlanSha256;host_pid=$h.pid;session=$h.session;expires=[datetime]::UtcNow.AddSeconds(45)})
 SaveNew "$dir\intent.json" @{id=$Id;claim_sha256=(HashFile $tmp);plan_sha256=$PlanSha256}
 [IO.File]::Move($tmp,"$root\inbox\$Id.json",$false)
 [ordered]@{id=$Id;status='QUEUED_NOT_EXECUTED';host_pid=$h.pid}|ConvertTo-Json
}finally{$lock.Dispose()}
