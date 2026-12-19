param(
 [Parameter(Mandatory)][string]$AutoCADDir,
 [string]$Output=(Join-Path $PSScriptRoot 'bin'),
 [switch]$Bundle
)
$ErrorActionPreference='Stop'
$acad=(Resolve-Path -LiteralPath $AutoCADDir).Path
$dotnet=(Get-Command dotnet -CommandType Application).Source
$root=Split-Path $dotnet -Parent
$sdk=Get-ChildItem -LiteralPath (Join-Path $root 'sdk') -Directory | Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' -and ([version]$_.Name).Major -ge 8 } | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
$ref=Get-ChildItem -LiteralPath (Join-Path $root 'packs\Microsoft.NETCore.App.Ref') -Directory | Where-Object {$_.Name -match '^8\.0\.\d+$'} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
if(!$sdk -or !$ref){throw 'Install the .NET 8 SDK or a newer SDK with the .NET 8 targeting pack.'}
$paths=@(Get-ChildItem -LiteralPath (Join-Path $ref.FullName 'ref\net8.0') -Filter '*.dll' | ForEach-Object FullName)
foreach($n in 'AcMgd.dll','AcDbMgd.dll','AcCoreMgd.dll'){$paths+=(Resolve-Path -LiteralPath (Join-Path $acad $n)).Path}
New-Item -ItemType Directory -Path $Output -Force|Out-Null
$dest=Join-Path (Resolve-Path -LiteralPath $Output).Path 'cadCompanionDOTNET.MainContractR06BDEV.dll'
$rsp=Join-Path $Output 'revision-r06b.rsp'
$items=@('/nologo','/nostdlib+','/target:library','/nullable:enable','/deterministic+','/langversion:latest',('/out:"'+$dest+'"'))
$items+=@($paths|ForEach-Object{'/reference:"'+$_+'"'})
foreach($file in 'RevisionQueue.cs','ParityLayouts.cs','ParityXrefs.cs','ParityDimensionsBlocks.cs'){
 $items+=('"'+(Join-Path $PSScriptRoot $file)+'"')
}
Set-Content -LiteralPath $rsp -Value $items -Encoding UTF8
& $dotnet (Join-Path $sdk.FullName 'Roslyn\bincore\csc.dll') "@$rsp"
if($LASTEXITCODE){exit $LASTEXITCODE}
Get-Item -LiteralPath $dest

if($Bundle){
 $root=Join-Path $Output 'cadCompanion.R06B.bundle'
 $contents=Join-Path $root 'Contents\Win64'
 New-Item -ItemType Directory -Path $contents -Force | Out-Null
 Copy-Item -LiteralPath $dest -Destination (Join-Path $contents (Split-Path $dest -Leaf)) -Force
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PackageContents.xml') -Destination (Join-Path $root 'PackageContents.xml') -Force
 Get-Item -LiteralPath $root
}
