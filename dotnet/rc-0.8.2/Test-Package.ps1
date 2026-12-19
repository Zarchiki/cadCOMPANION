param([Parameter(Mandatory)]$Zip,[Parameter(Mandatory)]$ExpectedSha256,[Parameter(Mandatory)]$Baseline)
$ErrorActionPreference='Stop'
function Check($ok,$why){if(!$ok){throw $why}}
function Digest($file){(Get-FileHash -LiteralPath $file).Hash}
Check ((Digest $Zip) -eq $ExpectedSha256) 'ZIP'
$old='121EBF5BB341FCD1A686D98C74DA3F81C741CA4ED8260EDEA86AD2454DCF689F'
$new='F5D6277CC2B3FA1E685A332B6835593499FF8CBFEEDAB3060AB918EAAFB6560A'
$dll='cadCompanion.RevisionHost.dll'
Check ((Digest "$Baseline\$dll") -eq $old) 'BASELINE'
$lab=(New-Item -Type Directory "$PSScriptRoot\build\upgrade-$([guid]::NewGuid().ToString('N'))").FullName
$pkg="$lab\extracted"
[IO.Compression.ZipFile]::ExtractToDirectory($Zip,$pkg)
$manifest=Get-Content "$pkg\files.json" -Raw|ConvertFrom-Json
Check ($manifest.Count -eq 8 -and @(Get-ChildItem $pkg -Recurse -File).Count -eq 9) 'FILES'
foreach($item in $manifest){Check ((Digest "$pkg\$($item.file)") -eq $item.sha256) 'HASH'}
Check ((Digest "$pkg\$dll") -eq $new -and (Get-Content "$pkg\Client\host.sha256" -Raw).Trim() -eq $new) 'PAIR'
Check ([Reflection.AssemblyName]::GetAssemblyName("$pkg\$dll").Version.ToString() -eq '0.8.2.0') 'VERSION'
function Snapshot($folder){
 (@(Get-ChildItem $folder -File -Recurse|Sort-Object FullName|ForEach-Object {
 [IO.Path]::GetRelativePath($folder,$_.FullName)+' '+(Digest $_.FullName)
 }) -join '|')
}
foreach($stop in 1..4){
 $case="$lab\case-$stop"
 $active="$case\active"
 $bundle="$active\cadCompanion.bundle"
 $bin="$bundle\Contents\Win64"
 New-Item -Type Directory $active|Out-Null
 Copy-Item "$Baseline\cadCompanion.bundle" $active -Recurse
 Copy-Item "$Baseline\..\..\Client" $active -Recurse
 'settings'|Set-Content "$case\settings"
 'old job'|Set-Content "$case\queue"
 $before=Snapshot $case
 try{
  Move-Item $bundle "$case\previous.bundle"
  if($stop -eq 1){continue}
  Move-Item "$active\Client" "$case\previous-client"
  if($stop -eq 2){continue}
  New-Item -Type Directory $bin|Out-Null
  Copy-Item "$pkg\$dll" $bin
  Copy-Item "$pkg\PackageContents.xml" $bundle
  if($stop -eq 3){continue}
  Copy-Item "$pkg\Client" $active -Recurse
  $xml=[xml](Get-Content "$bundle\PackageContents.xml" -Raw)
  $entry=$xml.ApplicationPackage.Components.ComponentEntry
  Check ($entry.Version -eq '0.8.2' -and (Digest "$bundle\$($entry.ModuleName)") -eq $new) 'LOADER'
  Check (@(Get-ChildItem $active -Recurse -Filter *.dll).Count -eq 1) 'WRITERS'
  $env:LOCALAPPDATA=$case
  $reply=& "$active\Client\Revision.ps1" -Action status|ConvertFrom-Json
  Check ($reply.state -eq 'NOT_LOADED') 'STATUS'
 }finally{
  if(Test-Path $bundle){Move-Item $bundle "$lab\inactive-$stop.bundle"}
  if(Test-Path "$case\previous-client"){
   if(Test-Path "$active\Client"){Move-Item "$active\Client" "$lab\inactive-$stop-client"}
   Move-Item "$case\previous-client" "$active\Client"
  }
  Move-Item "$case\previous.bundle" $bundle
  Check ((Snapshot $case) -ceq $before) 'ROLLBACK'
 }
}
"PASS 4 rollback checkpoints $lab"
