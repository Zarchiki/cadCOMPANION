$ErrorActionPreference='Stop'
. "$PSScriptRoot\PlotLifecycle.ps1"
$handle=[pscustomobject]@{Id=345;HasExited=$false}
$fake=[pscustomobject]@{Id=345;Path='';StartTime=[datetime]::UtcNow;Responding=$true;MainWindowHandle=1;MainWindowTitle='Autodesk AutoCAD 2026 - [shell.dwg]';Calls=0;Accept=$true}
$fake|Add-Member ScriptMethod CloseMainWindow {$this.Calls++;return $this.Accept}
$stamp=$fake.StartTime.Ticks.ToString()
function Get-Process($Id){$fake}
function Start-Sleep($Milliseconds){if($script:slow){$fake.Path='acad.exe'}}
function Assert-Rejected($reason,$callback){
 try{& $callback;throw 'accepted'}catch{if($_.Exception.Message -ne $reason){throw}}
}
$client={param($Action) @{state='READY';session='test';pid=$script:hostId}|ConvertTo-Json}
$hostId=345
$slow=$true
$state=Wait-PlotStartup $handle $stamp acad.exe $client 2
if($state.pid -ne 345){throw 'slow startup'}
$hostId=999
Assert-Rejected PLOT_WRONG_HOST {Wait-PlotStartup $handle $stamp acad.exe $client 1}
Assert-Rejected PLOT_PID_CHANGED {Get-PlotProcess $handle '0' acad.exe}
Assert-Rejected PLOT_EXE_CHANGED {Get-PlotProcess $handle $stamp other.exe}
$slow=$false
$fake.Path=''
Assert-Rejected PLOT_START_TIMEOUT {Wait-PlotStartup $handle $stamp acad.exe $client 2}
$fake.Path='acad.exe'
$title='Autodesk AutoCAD 2026 - [sheet.dwg - Read Only]'
Assert-Rejected PLOT_CLOSE_UNCONFIRMED {Request-PlotExit $handle $stamp acad.exe $title 4}
if($fake.Calls){throw 'unsafe close'}
$fake.MainWindowTitle=$title
$fake.Accept=$false
Assert-Rejected PLOT_CLOSE_DECLINED {Request-PlotExit $handle $stamp acad.exe $title 4}
$fake.Accept=$true
Request-PlotExit $handle $stamp acad.exe $title 4
if($fake.Calls -ne 2){throw 'close count'}
$handle.HasExited=$true
Assert-Rejected PLOT_HOST_EXITED {Get-PlotProcess $handle $stamp acad.exe}
'PASS 9 simulated lifecycle checks'
