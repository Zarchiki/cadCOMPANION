param([Parameter(Mandatory)][string]$AutoCADRoot)
$ErrorActionPreference='Stop'
$line=& "$PSScriptRoot\Build.ps1" -AutoCADRoot $AutoCADRoot
$hash,$dir=$line -split ' ',2
if($hash -ne 'F5D6277CC2B3FA1E685A332B6835593499FF8CBFEEDAB3060AB918EAAFB6560A'){throw "Unexpected RC build $hash"}
$stage=(New-Item -Type Directory "$dir\package").FullName
Copy-Item "$dir\cadCompanion.RevisionHost.dll" $stage
Copy-Item "$PSScriptRoot\UpgradePackage.xml" "$stage\PackageContents.xml"
New-Item -Type Directory "$stage\Client"|Out-Null
foreach($name in 'DrawingR05.ps1','Revision.ps1','Plot.ps1','PlotGuard.ps1','VerifyPlot.py','host.sha256'){
 Copy-Item "$dir\Client\$name" "$stage\Client"
}
$files=Get-ChildItem $stage -File -Recurse | Sort-Object FullName | ForEach-Object {
 [ordered]@{file=[IO.Path]::GetRelativePath($stage,$_.FullName);sha256=(Get-FileHash $_.FullName).Hash}
}
$files|ConvertTo-Json|Set-Content "$stage\files.json"
$zip="$dir\cadCompanion-0.8.2-rc.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
[pscustomobject]@{zip=$zip;sha256=(Get-FileHash $zip).Hash;build=$dir;writer=$hash}|ConvertTo-Json
