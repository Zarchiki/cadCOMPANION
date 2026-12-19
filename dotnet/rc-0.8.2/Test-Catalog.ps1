param([Parameter(Mandatory)]$Proof,[Parameter(Mandatory)]$Python)
$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot\PdfCatalog.cs"
$dir=New-Item -ItemType Directory "$PSScriptRoot\build\catalog-$([guid]::NewGuid().ToString('N'))"
$out="$dir\corrected.pdf"
$sha=(Get-FileHash -LiteralPath $Proof).Hash
Copy-Item -LiteralPath $Proof -Destination $out
if(![CadCompanion.DotNet.PdfCatalog]::NormalizeScratch($out)){throw 'NO_MATCH'}
if([CadCompanion.DotNet.PdfCatalog]::NormalizeScratch($out)){throw 'NOT_IDEMPOTENT'}
$bad="$dir\unknown.pdf"
$enc=[Text.Encoding]::Latin1
[IO.File]::WriteAllText($bad,[IO.File]::ReadAllText($Proof,$enc).Replace('/UseOC','/Other'),$enc)
$before=(Get-FileHash $bad).Hash
if([CadCompanion.DotNet.PdfCatalog]::NormalizeScratch($bad) -or (Get-FileHash $bad).Hash -ne $before){throw 'UNKNOWN_CHANGED'}
& $Python "$PSScriptRoot\Test-Catalog.py" $Proof $out
if($LASTEXITCODE -or (Get-FileHash -LiteralPath $Proof).Hash -ne $sha){throw 'CHECK_FAILED'}
$out
