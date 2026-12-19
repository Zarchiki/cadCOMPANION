param(
 [ValidateSet('status','plan','inspect','edit','receipt')][string]$Action='status',
 [string]$Source,[string]$Edits,[string]$ExpectedSha256,[string]$OutputFolder,[string]$XrefPins,
 [ValidatePattern('^[a-zA-Z0-9_-]{8,64}$')][string]$Id
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'cadCompanion\RevisionQueryDev'
$hp=Join-Path $root host.json
function HostState {
  if(!(Test-Path -LiteralPath $hp)){return @{state='NOT_LOADED'}}
  try{
    $h=Get-Content -LiteralPath $hp -Raw | ConvertFrom-Json
    $age=([DateTime]::UtcNow-([DateTimeOffset]$h.utc).UtcDateTime).TotalSeconds
    $process=Get-Process -Id ([int]$h.pid) -ErrorAction Stop
    $hash=(Get-Content "$PSScriptRoot\host.sha256" -Raw).Trim()
    if($h.state -eq 'IDLE' -and $h.cmdactive -eq 0 -and $h.blockeditor -eq 0 -and $h.quietSamples -eq 2 -and $age -ge -2 -and $age -le 5 -and $process.ProcessName -eq 'acad' -and
       $h.root -eq $root -and $hash -match '^[A-F0-9]{64}$' -and $h.sha -eq $hash -and $h.session -cmatch '^[a-f0-9]{32}$'){
      return @{state='READY';pid=$process.Id;session=$h.session}
    }
  }catch{return @{state='HOST_NOT_READY'}}
  return @{state='HOST_NOT_READY'}
}
# Package assembly appends the common path, receipt and operation validators.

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
function Read-RevisionEvidence([string]$jobId) {
  $record=Join-Path $root "publication\$jobId.json"
  $receipt=Join-Path $root "receipts\$jobId.json"
  try {
    $reply=$null
    if(Test-Path -LiteralPath $receipt -PathType Leaf){
      $reply=Get-Content -LiteralPath $receipt -Raw | ConvertFrom-Json
      if($reply.id -cne $jobId){throw 'RECEIPT_ID_MISMATCH'}
    }
    if(!(Test-Path -LiteralPath $record)){
      if($reply -and $reply.status -in 'HOLD','SAVED_COPY_INSPECTED' -and !$reply.revision){return $reply}
      throw 'PUBLICATION_EVIDENCE_MISSING'
    }
    $entry=Get-Content -LiteralPath (LocalPlain $record $false).FullName -Raw | ConvertFrom-Json
    $claim=LocalPlain (Join-Path $root "claimed\$jobId.json") $false
    $request=Get-Content -LiteralPath $claim.FullName -Raw | ConvertFrom-Json
    if($entry.id -cne $jobId -or $entry.claim_sha256 -ne (Get-FileHash -LiteralPath $claim.FullName).Hash -or
       $request.operation -ne 'edit_batch' -or $request.source -ne $entry.source -or
       $request.source_sha256 -ne $entry.source_sha256 -or $entry.source_sha256 -notmatch '^[a-f0-9]{64}$'){
      throw 'JOB_EVIDENCE_MISMATCH'
    }
    $marker=Join-Path $root "publication\$jobId.moved"
    if(!(Test-Path -LiteralPath $marker -PathType Leaf)){throw 'PUBLICATION_UNCONFIRMED'}
    $confirmed=Get-Content -LiteralPath (LocalPlain $marker $false).FullName -Raw
    if($confirmed -cne (Get-FileHash -LiteralPath $record).Hash){throw 'PUBLICATION_MARKER_MISMATCH'}
    $dest=LocalPlain $entry.revision $false
    $folder=if($request.output_folder){$request.output_folder}else{Split-Path -Parent $request.source}
    if($dest.DirectoryName -ne [IO.Path]::TrimEndingDirectorySeparator([string]$folder) -or
       $dest.Extension -ne '.dwg' -or $dest.FullName -eq $entry.source -or
       (Get-FileHash -LiteralPath $dest.FullName).Hash -ne $entry.revision_sha256){
      throw 'REVISION_EVIDENCE_MISMATCH'
    }
    if($reply){
      if($reply.revision -ne $entry.revision -or $reply.source -ne $entry.source -or
         $reply.source_sha256 -ne $entry.source_sha256){throw 'RECEIPT_MISMATCH'}
      if($reply.status -eq 'REVISION_WRITTEN_REOPENED' -and $reply.revision_sha256 -eq $entry.revision_sha256){return $reply}
      if($reply.status -ne 'PUBLISHED_RECEIPT_ERROR'){throw 'RECEIPT_MISMATCH'}
    }
    return [ordered]@{status='PUBLISHED_RECEIPT_RECOVERED';id=$jobId;source=$entry.source;source_sha256=$entry.source_sha256;revision=$dest.FullName;revision_sha256=$entry.revision_sha256;automatic_replay=$false;title_and_plot_verified=$false}
  }catch{return [ordered]@{status='HOLD';id=$jobId;reason=$_.Exception.Message;automatic_replay=$false}}
}
# Existing IDs are lookup-only, even when the host is offline.
if($Action -eq 'receipt' -or ($Action -eq 'edit' -and $Id)){
  if(!$Id){throw 'JOB_ID_REQUIRED'}
  if(@('Source','Edits','ExpectedSha256','OutputFolder','XrefPins') | Where-Object {$PSBoundParameters.ContainsKey($_)}){
    [ordered]@{status='HOLD';id=$Id;reason='EXISTING_ID_LOOKUP_ONLY_NO_PAYLOAD';automatic_replay=$false}|ConvertTo-Json -Compress
    return
  }
  Read-RevisionEvidence $Id | ConvertTo-Json -Depth 32 -Compress
  return
}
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
 $allowed=@('line','circle','arc','polyline','text','add_layer','layer_update','viewport_layer','hatch_closed','mleader','main_dim','move','copy','rotate','scale','mirror','erase','set_layer','layout_clone','layout_rename','viewport_scale','dim_aligned','dim_chain','block_define','block_insert','block_read','query_entities','list_layers','block_update_attributes')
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
if($Action -eq 'edit' -and @($batch|Where-Object op -In 'block_read','query_entities','list_layers').Count){throw 'USE_INSPECT_FOR_READ_QUERY'}
if($Action -eq 'inspect' -and @($batch|Where-Object op -NotIn 'block_read','query_entities','list_layers').Count){throw 'UNSUPPORTED_READ_QUERY'}
if(@($batch|Where-Object op -eq 'list_layers').Count -and $batch.Count -ne 1){throw 'SINGLE_LAYER_QUERY_REQUIRED'}
if(@($batch|Where-Object op -eq 'query_entities').Count -and $batch.Count -ne 1){throw 'SINGLE_ENTITY_QUERY_REQUIRED'}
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
  . "$PSScriptRoot\PlotGuard.ps1"
  $blocked='JOB_PENDING_OR_UNRESOLVED_NO_JOB_SENT'
  if(@(Get-ChildItem -LiteralPath $inbox -Force -Filter '*.json').Count){throw $blocked}
  foreach($prior in Get-ChildItem -LiteralPath $claims -Force -Filter '*.json'){
    $key=$prior.BaseName
    if($prior.PSIsContainer -or $key -notmatch '^[a-zA-Z0-9_-]{8,64}$'){throw $blocked}
    if(Test-PlotClaim $root $prior){continue}
    $path=Join-Path $receipts $prior.Name
    if(Test-Path -LiteralPath $path -PathType Leaf){
      $priorReply=Get-Content -LiteralPath (LocalPlain $path $false).FullName -Raw|ConvertFrom-Json
      if($priorReply.id -cne $key){throw $blocked}
      if($priorReply.status -in 'REVISION_WRITTEN_REOPENED','SAVED_COPY_INSPECTED'){continue}
      if($priorReply.status -eq 'HOLD' -and !$priorReply.revision -and
         !(Test-Path -LiteralPath "$root\publication\$key.json") -and
         !(Test-Path -LiteralPath "$root\publication\$key.moved")){continue}
      if($priorReply.status -ne 'PUBLISHED_RECEIPT_ERROR'){throw $blocked}
    }
    # Reconcile under the enqueue lock. Never rewrite the old claim or receipt.
    $proof=Read-RevisionEvidence $key
    if($proof.status -notin 'PUBLISHED_RECEIPT_RECOVERED','REVISION_WRITTEN_REOPENED'){throw $blocked}
  }
  $jid=[Guid]::NewGuid().ToString('N')
  $job=[ordered]@{operation=if($Action -eq 'inspect'){'inspect_copy'}else{'edit_batch'};source=$f.FullName;source_sha256=$pin;host_pid=[int]$h.pid;edits=$batch}
  if($dest){$job.output_folder=$dest.FullName};if($null -ne $xrefMap){$job.xref_pins=$xrefMap}

  $job.session=$h.session
  $job.expires=[datetime]::UtcNow.AddSeconds(12)
  $json=$job | ConvertTo-Json -Depth 12 -Compress
  if([Text.Encoding]::UTF8.GetByteCount($json) -ge 63000){throw 'JOB_TOO_LARGE_NO_JOB_SENT'}
  $tmp=Join-Path $inbox "$jid.tmp"
  [IO.File]::WriteAllText($tmp,$json)
  [IO.File]::Move($tmp,(Join-Path $inbox "$jid.json"))
  [ordered]@{status='QUEUED_NOT_EXECUTED';id=$jid;source_sha256=$pin;host_pid=$h.pid}|ConvertTo-Json -Compress
}finally{$lock.Dispose()}
