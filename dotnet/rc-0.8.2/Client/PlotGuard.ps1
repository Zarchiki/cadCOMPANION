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
