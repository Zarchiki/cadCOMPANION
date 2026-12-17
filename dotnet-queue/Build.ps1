# PowerShell 7, Windows x64. Never loads AutoCAD or changes trusted paths.
param(
    [Parameter(Mandatory)][string]$BlankCopy,
    [Parameter(Mandatory)][string]$QueueRoot,
    [Parameter(Mandatory)][string]$PlotStyle,
    [string]$AutoCadDir="$env:ProgramFiles\Autodesk\AutoCAD 2026"
)
$ErrorActionPreference='Stop'
function Assert-LocalQueuePath([string]$Name) {
    if ($Name -notmatch '^[a-zA-Z]:[\\/]' -or $Name.Substring(2).Contains(':')) { throw "Local absolute path required" }
    $p=[IO.Path]::GetFullPath($Name)
    if ([IO.DriveInfo]::new($p.Substring(0,3)).DriveType -ne 'Fixed') { throw "Local fixed drive required" }
    while ($p) {
        if ((Test-Path -LiteralPath $p) -and ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint)) { throw "Redirected path" }
        $p=[IO.Path]::GetDirectoryName($p)
    }
}
foreach ($path in $BlankCopy,$QueueRoot,$PlotStyle,$AutoCadDir) { Assert-LocalQueuePath $path }
$BlankCopy=[IO.Path]::GetFullPath($BlankCopy)
$QueueRoot=[IO.Path]::GetFullPath($QueueRoot)
if ([IO.Path]::GetExtension($BlankCopy) -ne '.dwg' -or [IO.Path]::GetFileName($PlotStyle) -ne 'BasedOnTrueScale.ctb') {throw "Expected a blank DWG copy and BasedOnTrueScale.ctb"}
if (Test-Path -LiteralPath $QueueRoot) {throw "Use a new, empty queue path"}
$pin=(Get-FileHash -LiteralPath $BlankCopy).Hash
$stylePin=(Get-FileHash -LiteralPath $PlotStyle).Hash
$dotnet=(Get-Command dotnet.exe -CommandType Application).Source
$runtime=Split-Path $dotnet
$csc=Get-ChildItem "$runtime\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object {[version]$_.Directory.Parent.Parent.Name} -Descending | Select-Object -First 1
$ref=Get-ChildItem "$runtime\packs\Microsoft.NETCore.App.Ref\8.*\ref\net8.0" -Directory | Sort-Object {[version]$_.Parent.Parent.Name} -Descending | Select-Object -First 1
if (!$csc -or !$ref) { throw "Install a .NET SDK and .NET 8 reference pack" }
$acRefs=foreach ($n in 'AcCoreMgd.dll','AcDbMgd.dll','AcMgd.dll') {(Get-Item -LiteralPath (Join-Path $AutoCadDir $n)).FullName}
$refs=Get-ChildItem -LiteralPath $ref.FullName -Filter '*.dll' | ForEach-Object FullName
$build=Join-Path $PSScriptRoot 'build-local'
[void][IO.Directory]::CreateDirectory($build)
$build=Join-Path $build ([guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($build)
$copy=Join-Path $QueueRoot 'CC_QUEUE_TEST.dwg'
[void][IO.Directory]::CreateDirectory($QueueRoot)
foreach ($n in 'inbox','claimed','jobs','receipts') { [void][IO.Directory]::CreateDirectory((Join-Path $QueueRoot $n)) }
[IO.File]::Copy($BlankCopy,$copy,$false)
if ((Get-FileHash -LiteralPath $copy).Hash -ne $pin -or (Get-FileHash -LiteralPath $BlankCopy).Hash -ne $pin) {throw 'Source changed'}
@{original=$BlankCopy;copy=$copy;sha256=$pin;style_sha256=$stylePin;scope='Disposable blank test only'} | ConvertTo-Json | Set-Content -LiteralPath "$QueueRoot\register.json" -Encoding utf8
@"
namespace CCQueue;
internal static class Local {
    internal const string Home=@"$QueueRoot";
    internal const string Original=@"$BlankCopy";
    internal const string Pin="$pin";
    internal const string StylePin="$stylePin";
}
"@ | Set-Content -LiteralPath "$build\Local.cs" -Encoding utf8
foreach ($kind in 'tests','plugin') {
    $argsList=@('/nologo','/nostdlib+','/nullable:enable','/langversion:latest','/deterministic+')
    $argsList+=@($refs | ForEach-Object { '/reference:"'+$_+'"' })
    $argsList+=@(('"'+$build+'\Local.cs"'),('"'+$PSScriptRoot+'\Queue.cs"'))
    if ($kind -eq 'tests') {
        $argsList+=@('/target:exe',('/out:"'+$build+'\Tests.dll"'),('"'+$PSScriptRoot+'\tests\Checks.cs"'))
    } else {
        $argsList+=@($acRefs | ForEach-Object {'/reference:"'+$_+'"'})
        $argsList+=@('/target:library',('/out:"'+$build+'\cadCompanionDOTNET.QueueR02.dll"'),('"'+$PSScriptRoot+'\Host.cs"'))
    }
    $argsList | Set-Content -LiteralPath "$build\$kind.rsp" -Encoding utf8
    & $dotnet $csc.FullName "@$build\$kind.rsp"
    if ($LASTEXITCODE) {throw "$kind compile failed"}
    if ($kind -eq 'tests') {
        '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' | Set-Content -LiteralPath "$build\Tests.runtimeconfig.json"
        & $dotnet "$build\Tests.dll"
        if ($LASTEXITCODE) {throw "Queue tests failed"}
    }
}
Get-FileHash -LiteralPath "$build\cadCompanionDOTNET.QueueR02.dll" | Format-List Path,Hash
Write-Output "Test copy $copy"
