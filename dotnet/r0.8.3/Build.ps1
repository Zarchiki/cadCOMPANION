param([Parameter(Mandatory)][string]$AutoCADRoot,
 [string]$RefRoot=(Join-Path $env:ProgramFiles 'dotnet\packs\Microsoft.NETCore.App.Ref\8.0.34\ref\net8.0'),
 [string]$Compiler=(Join-Path $env:ProgramFiles 'dotnet\sdk\9.0.321\Roslyn\bincore\csc.dll'))
$ErrorActionPreference='Stop'
$recipe=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Build-Pins.json') -Raw | ConvertFrom-Json -AsHashtable
function AssertPin([string]$Path,[string]$Sha){
 if(!(Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ine $Sha){throw "Build input hash mismatch: $Path"}
}
AssertPin $Compiler $recipe.compilerSha
$refs=@(Get-ChildItem -LiteralPath $RefRoot -Filter '*.dll' -File)
$names=[string[]]@($refs.Name)
[Array]::Sort($names,[StringComparer]::OrdinalIgnoreCase)
if($names.Count -ne $recipe.frameworkRefs.Count){throw 'Framework reference set differs from reviewed build'}
$opts=[System.Collections.Generic.List[string]]::new()
foreach($s in $recipe.compilerSwitches){$opts.Add($s)}
foreach($n in $names){
 $file=Join-Path $RefRoot $n
 AssertPin $file $recipe.frameworkRefs[$n]
 $opts.Add('/reference:"'+$file+'"')
}
foreach($n in 'AcMgd.dll','AcDbMgd.dll','AcCoreMgd.dll'){
 $file=Join-Path $AutoCADRoot $n
 AssertPin $file $recipe.vendorRefs[$n]
 $opts.Add('/reference:"'+$file+'"')
}
foreach($n in $recipe.sourceOrder){AssertPin (Join-Path $PSScriptRoot $n) $recipe.sourcePins[$n]}
foreach($n in $recipe.clientPins.Keys){AssertPin (Join-Path $PSScriptRoot "Client\$n") $recipe.clientPins[$n]}
$buildRoot=Join-Path $PSScriptRoot 'build'
$dest=Join-Path $buildRoot ([guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory $dest
$out=Join-Path $dest 'cadCompanion.RevisionHost.dll'
$opts.Add('/out:"'+$out+'"')
foreach($n in $recipe.sourceOrder){$opts.Add('"'+(Join-Path $PSScriptRoot $n)+'"')}
$rsp=Join-Path $dest 'build.rsp'
[IO.File]::WriteAllLines($rsp,$opts,[Text.UTF8Encoding]::new($false))
& dotnet $Compiler "@$rsp"
if($LASTEXITCODE -ne 0){throw 'Compiler failed'}
AssertPin $out $recipe.dllSha256
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Client') -Destination (Join-Path $dest 'Client') -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UpgradePackage.xml') -Destination $dest
[ordered]@{release=$recipe.release;sha256=$recipe.dllSha256;expectedMvid=$recipe.mvid;buildDirectory=$dest;installed=$false}|ConvertTo-Json
