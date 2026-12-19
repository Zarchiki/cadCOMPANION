param([Parameter(Mandatory)][string]$AutoCADRoot,
      [string]$RefRoot='C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\8.0.34\ref\net8.0',
      [string]$Compiler='C:\Program Files\dotnet\sdk\9.0.321\Roslyn\bincore\csc.dll')
$OutFolder=Join-Path $PSScriptRoot ("build\"+[guid]::NewGuid().ToString("N"))
$ErrorActionPreference='Stop'
foreach($p in @($AutoCADRoot,$RefRoot,$Compiler)){if(!(Test-Path -LiteralPath $p)){throw "Missing build input: $p"}}
New-Item -ItemType Directory -Force -Path $OutFolder | Out-Null
$items=[System.Collections.Generic.List[string]]::new()
@('/nologo','/nostdlib+','/target:library','/nullable:enable','/deterministic+','/langversion:latest') | ForEach-Object {$items.Add($_)}
Get-ChildItem -LiteralPath $RefRoot -Filter '*.dll' -File | Sort-Object Name | ForEach-Object {$items.Add('/reference:"'+$_.FullName+'"')}
foreach($n in 'AcMgd.dll','AcDbMgd.dll','AcCoreMgd.dll'){$items.Add('/reference:"'+(Join-Path $AutoCADRoot $n)+'"')}
  $items.Add('/define:UPGRADE')
  $out=Join-Path $OutFolder 'cadCompanion.RevisionHost.dll'
  $items.Add('"'+(Join-Path $PSScriptRoot 'UpgradeHost.cs')+'"')
$items.Add('/out:"'+$out+'"')
$items.Add('"'+(Join-Path $PSScriptRoot 'Publication.cs')+'"')
foreach($n in 'RevisionQueueR05.cs','ParityLayouts.cs','ParityXrefs.cs','ParityDimensionsBlocks.cs','ParityPlot.cs','PlotOperatorCommand.cs'){
  $items.Add('"'+(Join-Path $PSScriptRoot $n)+'"')
}
$rsp=Join-Path $OutFolder 'build.rsp'
$items | Set-Content -LiteralPath $rsp -Encoding utf8
& dotnet $Compiler "@$rsp"
if($LASTEXITCODE -ne 0){throw 'Compiler failed'}
$sha=(Get-FileHash $out).Hash
if($sha -ne (Get-Content "$PSScriptRoot\Client\host.sha256" -Raw).Trim()){throw "UNVERIFIED_BUILD $sha"}
$bundle="$OutFolder\cadCompanion.bundle"
$null=New-Item -ItemType Directory "$bundle\Contents\Win64" -Force
Copy-Item "$PSScriptRoot\UpgradePackage.xml" "$bundle\PackageContents.xml"
Copy-Item $out "$bundle\Contents\Win64"
Write-Output "Verified $sha $bundle"
