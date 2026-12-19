function Watch-ProcessExit {
  param([Parameter(Mandatory)][Diagnostics.Process]$Process,
        [ValidateRange(1,600000)][int]$TimeoutMs=20000,
        [scriptblock]$AfterAttach)
  # Bind the kernel handle before the owner is allowed to request close.
  $handle=$Process.SafeHandle
  if(!$handle -or $handle.IsInvalid -or $handle.IsClosed){throw 'NO_PROCESS_HANDLE'}
  try {
    if($AfterAttach){$null=& $AfterAttach $Process}
    if(!$Process.WaitForExit($TimeoutMs)){return}
    $code=$Process.get_ExitCode()
    if($null -eq $code){throw 'UNKNOWN_EXIT_CODE'}
    [pscustomobject]@{pid=$Process.Id;exit=$code}
  } finally {
    [GC]::KeepAlive($handle)
  }
}
