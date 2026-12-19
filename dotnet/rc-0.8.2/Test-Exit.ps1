$ErrorActionPreference='Stop'
. "$PSScriptRoot/Watch-ProcessExit.ps1"
foreach($expected in 0,37,0,37){
  $info=[Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
  $info.UseShellExecute=$false
  $info.CreateNoWindow=$true
  $info.RedirectStandardInput=$true
  $info.Arguments='-NoProfile -NonInteractive -Command "$null=[Console]::ReadLine();exit '+$expected+'"'
  $child=[Diagnostics.Process]::Start($info)
  try {
    $null=$child.SafeHandle
    $attached=Get-Process -Id $child.Id
    try {
      if($null -ne (Watch-ProcessExit $attached -TimeoutMs 30)){throw 'FALSE_EXIT'}
      $result=Watch-ProcessExit $attached -AfterAttach {param($p) $child.StandardInput.WriteLine('done')}
      if(!$result -or $result.pid -ne $child.Id -or $result.exit -ne $expected -or
         !$child.WaitForExit(5000) -or $child.get_ExitCode() -ne $result.exit){throw 'EXIT_MISMATCH'}
      $result
    } finally {$attached.Dispose()}
  } finally {$child.StandardInput.Dispose();$child.Dispose()}
}
