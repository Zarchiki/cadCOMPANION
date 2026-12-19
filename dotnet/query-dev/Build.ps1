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
  $out=Join-Path $OutFolder 'cadCompanion.QueryDev.dll'
  $items.Add('"'+(Join-Path $PSScriptRoot 'UpgradeHost.cs')+'"')
$items.Add('/out:"'+$out+'"')
$shared=Join-Path $PSScriptRoot '..\rc-0.8.1'
foreach($n in 'PdfCatalog.cs','ParityPlot.cs','PlotQueue.cs','LayerQuery.cs','LayerDatabase.cs','LayerEdit.cs','LayerChanges.cs','EntityQuery.cs','QueryDatabase.cs','RevisionQueueR05.cs'){
  $items.Add('"'+(Join-Path $PSScriptRoot $n)+'"')
}
foreach($n in 'Publication.cs','ParityLayouts.cs','ParityXrefs.cs','ParityDimensionsBlocks.cs','PlotOperatorCommand.cs'){
  $items.Add('"'+(Join-Path $shared $n)+'"')
}
$rsp=Join-Path $OutFolder 'build.rsp'
$items | Set-Content -LiteralPath $rsp -Encoding utf8
& dotnet $Compiler "@$rsp"
if($LASTEXITCODE -ne 0){throw 'Compiler failed'}
$sha=(Get-FileHash $out).Hash
Copy-Item "$PSScriptRoot\Client" "$OutFolder\Client" -Recurse
[IO.File]::WriteAllText("$OutFolder\Client\host.sha256",$sha)
Write-Output "$sha $OutFolder"
Copy-Item "$PSScriptRoot\Test-Recovery.ps1","$shared\Publication.cs" $OutFolder
