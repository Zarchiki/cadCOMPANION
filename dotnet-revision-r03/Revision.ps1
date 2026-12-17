param(
 [ValidateSet('status','plan-heart','submit-heart','receipt')][string]$Action='status',
 [string]$Source,
 [ValidateRange(0.01,1000000)][double]$Width=100,
 [ValidatePattern('^[A-Za-z0-9_-]{8,64}$')][string]$Id
)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'cadCompanion\RevisionR03'
$hostpath=Join-Path $root 'host.json'
if($Action -eq 'receipt'){if(!$Id){throw 'Specify -Id'}; Get-Content -LiteralPath (Join-Path $root "receipts\$Id.json") -Raw; exit}
if($Action -eq 'status'){if(Test-Path -LiteralPath $hostpath){Get-Content -LiteralPath $hostpath -Raw}else{'{"state":"NOT_LOADED"}'};exit}
if(!$Source -or $Source -notmatch '^[A-Za-z]:\\' -or [IO.Path]::GetExtension($Source) -ine '.dwg'){throw 'Provide an absolute local DWG path via -Source'}
$target=(Get-Item -LiteralPath $Source -ErrorAction Stop)
if($target.PSIsContainer -or ($target.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Use a regular saved DWG file'}
$points=[Collections.Generic.List[object]]::new()
for($i=0;$i -lt 160;$i++){
 $t=$i*[Math]::PI/80
 $x=$Width/2*[Math]::Pow([Math]::Sin($t),3)
 $y=$Width/32*(13*[Math]::Cos($t)-5*[Math]::Cos(2*$t)-2*[Math]::Cos(3*$t)-[Math]::Cos(4*$t)+17)
 $points.Add(@([Math]::Round($x,6),[Math]::Round($y,6)))
}
$id=[Guid]::NewGuid().ToString('N')
$json=[ordered]@{operation='add_closed_polyline';source=$target.FullName;vertices=$points}|ConvertTo-Json -Depth 6 -Compress
if($Action -eq 'plan-heart'){
 [ordered]@{status='PLAN_ONLY';source=$target.FullName;width_drawing_units=$Width;vertices=$points.Count;writes=$false}|ConvertTo-Json -Compress
 exit
}
if(!(Test-Path -LiteralPath $hostpath)){throw 'R03 host is not loaded in AutoCAD. No job sent.'}
$h=Get-Content -LiteralPath $hostpath -Raw|ConvertFrom-Json
$proc=Get-Process -Id $h.pid -ErrorAction SilentlyContinue
if($h.state -ne 'IDLE' -or ([DateTime]::UtcNow-([DateTimeOffset]$h.utc).UtcDateTime).TotalSeconds -gt 10 -or $proc.ProcessName -ne 'acad'){throw 'R03 AutoCAD host is not ready. No job sent.'}
if(@(Get-ChildItem -LiteralPath (Join-Path $root 'inbox') -Filter '*.json').Count -or @(Get-ChildItem -LiteralPath (Join-Path $root 'claimed') -Filter '*.json'|Where-Object{!(Test-Path -LiteralPath (Join-Path $root "receipts\$($_.Name)"))}).Count){throw 'Another job is pending or unresolved. No job sent.'}
$inbox=Join-Path $root 'inbox'
$tmp=Join-Path $inbox "$Id.tmp"
[IO.File]::WriteAllText($tmp,$json)
[IO.File]::Move($tmp,(Join-Path $inbox "$Id.json"))
[ordered]@{status='QUEUED_NOT_YET_EXECUTED';id=$Id;source=$target.FullName}|ConvertTo-Json -Compress
