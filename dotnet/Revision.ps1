param(
 [ValidateSet('status','plan','inspect','edit','receipt')][string]$Action='status',
 [string]$Source, [string]$Edits, [string]$ExpectedSha256,[string]$OutputFolder,[string]$XrefPins,
 [ValidatePattern('^[a-zA-Z0-9_-]{8,64}$')][string]$Id
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'cadCompanion\RevisionR06BMainContractDEV'
$hp=Join-Path $root 'host.json'
function HostState {
  if(!(Test-Path -LiteralPath $hp)){return [ordered]@{state='NOT_LOADED'}}
  try{
    $h=Get-Content -LiteralPath $hp -Raw | ConvertFrom-Json
    $age=([DateTime]::UtcNow-([DateTimeOffset]$h.utc).UtcDateTime).TotalSeconds
    $p=Get-Process -Id ([int]$h.pid) -ErrorAction SilentlyContinue
    if($h.state -eq 'IDLE' -and $age -ge -2 -and $age -le 10 -and $p.ProcessName -eq 'acad'){return [ordered]@{state='READY';pid=$h.pid}}
    return [ordered]@{state='HOST_NOT_READY';reported=$h.state}
  }catch{return [ordered]@{state='HOST_NOT_READY'}}
}
function LocalPlain($raw,$container) {
  if(!$raw -or $raw -notmatch '^[A-Za-z]:\\' -or $raw.Substring(2).Contains(':')){throw 'LOCAL_ABSOLUTE_PATH_REQUIRED'}
  $obj=Get-Item -LiteralPath $raw -ErrorAction Stop
  if($obj.PSIsContainer -ne $container){throw 'FILE_OR_FOLDER_TYPE_MISMATCH'}
  $current=$obj
  while($null -ne $current){
    if(($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw 'REPARSE_PATH'}
    $current=if($current.PSIsContainer){$current.Parent}else{$current.Directory}
  }
  return $obj
}
if($Action -eq 'status'){HostState | ConvertTo-Json -Compress; return}
if($Action -eq 'receipt'){if(!$Id){throw 'JOB_ID_REQUIRED'};Get-Content -LiteralPath (Join-Path $root "receipts\$Id.json") -Raw;return}
$f=LocalPlain $Source $false
if($f.Extension -ine '.dwg'){throw 'DWG_REQUIRED'}
$pin=(Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
if($ExpectedSha256 -and $pin -ine $ExpectedSha256){throw 'HOLD_SOURCE_DRIFT_NO_JOB_SENT'}
$batch=@()
if($Edits){
 $ef=Get-Item -LiteralPath $Edits
 if($ef.Length -gt 50000){throw 'EDITS_FILE_TOO_LARGE'}
 $body=Get-Content -LiteralPath $ef.FullName -Raw -Encoding utf8
 if(-not $body.TrimStart().StartsWith('[')){throw 'EDITS_JSON_ARRAY_REQUIRED'}
 $batch=@(ConvertFrom-Json -InputObject $body)
 if($batch.Count -lt 1 -or $batch.Count -gt 100){throw 'INVALID_BATCH_COUNT'}
 $allowed=@('line','circle','arc','polyline','text','add_layer','hatch_closed','mleader','main_dim','move','copy','rotate','scale','mirror','erase','set_layer','layout_clone','layout_rename','viewport_scale','dim_aligned','dim_chain','block_define','block_insert','block_read','block_update_attributes')
 foreach($op in $batch){if($op.op -cnotin $allowed){throw "UNSUPPORTED_OPERATION:$($op.op)"}}
}
$xrefMap=$null
if($XrefPins){
 $xp=Get-Item -LiteralPath $XrefPins
 if($xp.PSIsContainer -or $xp.Length -gt 16000){throw 'XREF_MAP_TOO_LARGE_OR_NOT_FILE'}
 $xrefMap=Get-Content -LiteralPath $xp.FullName -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
 if($xrefMap -isnot [System.Collections.IDictionary] -or $xrefMap.Count -gt 40){throw 'XREF_MAP_OBJECT_REQUIRED'}
 foreach($key in $xrefMap.Keys){if([string]$xrefMap[$key] -notmatch '^[0-9a-fA-F]{64}$'){throw 'XREF_SHA256_REQUIRED'}}
}
$dest=$null
if($OutputFolder){$dest=LocalPlain $OutputFolder $true}
$protected='(^|[\\])(?:Approved|Issued|Master)([\\]|$)'
$isProtected=($f.Directory.FullName -imatch $protected)
if($dest -and $dest.FullName -imatch $protected){throw 'PROTECTED_OUTPUT_FOLDER'}
if($Action -eq 'plan'){
 [ordered]@{status='PLAN_ONLY';source=$f.FullName;source_sha256=$pin;source_registered=$false;auto_work_copy=$true;operations=@($batch|ForEach-Object{$_.op});xref_pins=if($xrefMap){$xrefMap.Count}else{0};effective_output_folder=if($dest){$dest.FullName}elseif($isProtected){$null}else{$f.Directory.FullName};requires_output_folder=$isProtected -and !$dest;native=(HostState).state;writes=$false}|ConvertTo-Json -Depth 5; return
}
if($Action -eq 'edit' -and @($batch|Where-Object op -eq 'block_read').Count){throw 'USE_INSPECT_FOR_BLOCK_READ'}
if($Action -eq 'inspect' -and @($batch|Where-Object op -ne 'block_read').Count){throw 'INSPECT_ONLY_ACCEPTS_BLOCK_READ'}
if($Action -eq 'edit' -and (!$Edits -or !$ExpectedSha256)){throw 'REVIEW_PLAN_THEN_PROVIDE_EDITS_AND_EXPECTED_SHA256'}
if($Action -eq 'edit' -and $isProtected -and !$dest){throw 'SELECT_EXISTING_NONPROTECTED_OUTPUT_FOLDER'}
$h=HostState
if($h.state -ne 'READY'){throw "$($h.state): NO_JOB_SENT"}
$inbox=Join-Path $root inbox
$claims=Join-Path $root claimed
$receipts=Join-Path $root receipts
if(!(Test-Path -LiteralPath $inbox) -or !(Test-Path -LiteralPath $claims) -or !(Test-Path -LiteralPath $receipts)){throw 'QUEUE_DIRECTORIES_NOT_READY_NO_JOB_SENT'}
$guard=Join-Path $root 'client-enqueue.lock'
$lock=[IO.File]::Open($guard,[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
try {
  if(@(Get-ChildItem -LiteralPath $inbox -Filter '*.json').Count -or @(Get-ChildItem -LiteralPath $claims -Filter '*.json'|Where-Object{!(Test-Path -LiteralPath (Join-Path $receipts $_.Name))}).Count){throw 'JOB_PENDING_OR_UNRESOLVED_NO_JOB_SENT'}
  $jid=[Guid]::NewGuid().ToString('N')
  $job=[ordered]@{operation=if($Action -eq 'inspect'){'inspect_copy'}else{'edit_batch'};source=$f.FullName;source_sha256=$pin;host_pid=[int]$h.pid;edits=$batch}
  if($dest){$job.output_folder=$dest.FullName};if($null -ne $xrefMap){$job.xref_pins=$xrefMap}
  $json=$job | ConvertTo-Json -Depth 12 -Compress
  if([Text.Encoding]::UTF8.GetByteCount($json) -ge 63000){throw 'JOB_TOO_LARGE_NO_JOB_SENT'}
  $tmp=Join-Path $inbox "$jid.tmp"
  [IO.File]::WriteAllText($tmp,$json)
  [IO.File]::Move($tmp,(Join-Path $inbox "$jid.json"))
  [ordered]@{status='QUEUED_NOT_EXECUTED';id=$jid;source_sha256=$pin;host_pid=$h.pid}|ConvertTo-Json -Compress
}finally{$lock.Dispose()}
