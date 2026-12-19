param([ValidateSet('status','plan-heart','submit-heart','receipt')][string]$Action='status',
 [string]$Source,[ValidateRange(0.01,1000000)][double]$Width=100,[string]$Id)
$ErrorActionPreference='Stop'
$shell=Join-Path $PSScriptRoot DrawingR05.ps1
if($Action -eq 'status'){& $shell -Action status;return}
if($Action -eq 'receipt'){& $shell -Action receipt -Id $Id;return}
if($Id){throw 'EXISTING_ID_LOOKUP_ONLY'}
$points=[Collections.Generic.List[object]]::new()
for($i=0;$i -lt 160;$i++){
  $t=$i*[Math]::PI/80
  $x=$Width/2*[Math]::Pow([Math]::Sin($t),3)
  $y=$Width/32*(13*[Math]::Cos($t)-5*[Math]::Cos(2*$t)-2*[Math]::Cos(3*$t)-[Math]::Cos(4*$t)+17)
  $points.Add(@([Math]::Round($x,6),[Math]::Round($y,6)))
}
$path=Join-Path ([IO.Path]::GetTempPath()) ("heart-"+[guid]::NewGuid().ToString('N')+".json")
$pin=(Get-FileHash -LiteralPath $Source).Hash
$data=ConvertTo-Json -InputObject @(@{op='polyline';vertices=$points;closed=$true;layer='0';color_index=1}) -Compress -Depth 6
[IO.File]::WriteAllText($path,$data)
try{
  $plan=& $shell -Action plan -Source $Source -ExpectedSha256 $pin -Edits $path | ConvertFrom-Json
  if($plan.status -ne 'PLAN_ONLY'){throw 'PLAN_FAILED'}
  if($Action -eq 'plan-heart'){
    $plan | Add-Member vertices $points.Count
    $plan | Add-Member width_drawing_units $Width
    $plan|ConvertTo-Json -Compress
  }else{& $shell -Action edit -Source $Source -ExpectedSha256 $pin -Edits $path}
}finally{[IO.File]::Delete($path)}
