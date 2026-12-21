# Called under the shared enqueue lock. Only reconcile the published bytes here.
# Independent page and rendering checks remain mandatory in VerifyPlot.py.
function Test-PlotClaim($root,$item){
 $id=$item.BaseName
 $blocked='PLOT_CLAIM_UNRESOLVED'
 function SafeFile($path){
  for($part=$path;$part;$part=[IO.Path]::GetDirectoryName($part)){
    if((Get-Item -LiteralPath $part -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw $blocked}
  }
  $path
 }
 function ReadRecord($path){Get-Content -LiteralPath (SafeFile $path) -Raw|ConvertFrom-Json}
 function ShaRecord($path){(Get-FileHash -LiteralPath (SafeFile $path)).Hash}
 $claim=ReadRecord $item.FullName
 # A validation job cannot publish or change a drawing. Reconcile its own receipt,
 # including the exact claim and nonce, before allowing subsequent legacy jobs.
 if($claim.operation -ceq 'g08_validate_only'){
  if($id -cnotmatch '^[a-f0-9]{32}$'){throw 'G08_CLAIM_UNRESOLVED'}
  $reply=ReadRecord "$root\receipts\$id.json"
  if($reply.id -cne $id -or $reply.operation -cne 'g08_validate_only' -or
     $reply.pid -ne $claim.host_pid -or $reply.session -cne $claim.session -or
     $reply.claim_sha256 -ine (ShaRecord $item.FullName) -or
     $reply.write_performed -ne $false -or $reply.cad_dispatch -ne $false -or
     (Test-Path -LiteralPath "$root\publication\$id.json") -or
     (Test-Path -LiteralPath "$root\publication\$id.moved")){throw 'G08_CLAIM_UNRESOLVED'}
  if($reply.status -ceq 'HOLD'){return $true}
  if($reply.status -cne 'G08_VALIDATED'){throw 'G08_CLAIM_UNRESOLVED'}
  $identity=$reply.reply.identity
  $validate=$reply.reply.validation
  $receipt=$validate.receipt
  $header=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($claim.header_b64))|ConvertFrom-Json
  if($identity.nonce -cne $claim.nonce -or $validate.nonce -cne $claim.nonce -or
     $identity.protocol -cne 'BTS-PS/G08/MethodB/1' -or $identity.operation -cne 'VALIDATE_ONLY' -or
     $identity.mvid -cne $reply.mvid -or $validate.mvid -cne $reply.mvid -or
     $validate.staged -ne $false -or $validate.dispatch -ne $false -or
     $receipt.status -cne 'VALIDATED' -or $receipt.schema -cne $header.schema -or
     $receipt.operation -cne 'VALIDATE_ONLY' -or $receipt.request -cne $header.request -or
     $receipt.payload_sha256 -cne $header.payload_sha256 -or $receipt.execute -ne $false){throw 'G08_CLAIM_UNRESOLVED'}
  return $true
 }

 if($claim.operation -cne 'plot_staged_a3'){return $false}
 if($id -cnotmatch '^[a-f0-9]{32}$'){throw $blocked}
 $stage="$root\plots\$id"
 $record="$root\publication\$id.json"
 $marker="$root\publication\$id.moved"
 $done="$root\receipts\$id.json"
 $reply=$null
 if(Test-Path -LiteralPath $done -PathType Leaf){
  $reply=ReadRecord $done
  if($reply.id -cne $id){throw $blocked}
  if($reply.status -eq 'HOLD' -and !(Test-Path $record) -and !(Test-Path $marker) -and
     !(Test-Path "$stage\sheet.pdf") -and !(Test-Path "$stage\render.pdf")){return $true}
 }
 $entry=ReadRecord $record
 $intent=ReadRecord "$stage\intent.json"
 $pdf="$stage\sheet.pdf"
 if($entry.id -cne $id -or $intent.id -cne $id -or
    $claim.source -ne "$stage\sheet.dwg" -or $entry.source -ne $claim.source -or
    $entry.source_sha256 -ne $claim.source_sha256 -or $entry.revision -ne $pdf -or
    $entry.claim_sha256 -ne (ShaRecord $item.FullName) -or $intent.claim_sha256 -ne $entry.claim_sha256 -or
    $intent.plan_sha256 -ne $claim.plan_sha256 -or $claim.plan_sha256 -ne (ShaRecord "$stage\plan.json") -or
    (Get-Content -LiteralPath (SafeFile $marker) -Raw) -cne (ShaRecord $record) -or
    $entry.revision_sha256 -ne (ShaRecord $pdf)){throw $blocked}
 if($reply -and $reply.status -ne 'PDF_PUBLISHED_RECEIPT_ERROR'){
  if($reply.status -ne 'PDF_PUBLISHED_PENDING_QA' -or $reply.pdf -ne $pdf -or
     $reply.sha256 -ne $entry.revision_sha256 -or $reply.pid -ne $claim.host_pid){throw $blocked}
 }
 return $true
}
