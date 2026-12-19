# Keep the original process handle for exit proof. Refresh window data independently.
function Get-PlotProcess($handle,$ticks,$exe){
 if($handle.HasExited){throw 'PLOT_HOST_EXITED'}
 $fresh=Get-Process -Id $handle.Id -ErrorAction Stop
 if($fresh.Id -ne $handle.Id -or $fresh.StartTime.ToUniversalTime().Ticks.ToString() -cne $ticks){throw 'PLOT_PID_CHANGED'}
 if(!$fresh.Path){return}
 if($fresh.Path -ne $exe){throw 'PLOT_EXE_CHANGED'}
 if($handle.HasExited){throw 'PLOT_HOST_EXITED'}
 $fresh
}
function Wait-PlotStartup($handle,$ticks,$exe,$client,$attempts=150){
 for($i=0;$i -lt $attempts;$i++){
  $fresh=Get-PlotProcess $handle $ticks $exe
  if($fresh){
   $state=& $client -Action status|ConvertFrom-Json
   if($state.state -eq 'READY'){
    if($state.pid -ne $handle.Id -or !$state.session){throw 'PLOT_WRONG_HOST'}
    if($fresh.MainWindowTitle -eq 'Autodesk AutoCAD 2026 - [shell.dwg]' -and $fresh.Responding){return $state}
   }
  }
  Start-Sleep -Milliseconds 500
 }
 throw 'PLOT_START_TIMEOUT'
}
function Request-PlotExit($handle,$ticks,$exe,$expectedTitle,$attempts=30){
 $stable=0
 for($i=0;$i -lt $attempts;$i++){
  if($handle.HasExited){return}
  $fresh=Get-PlotProcess $handle $ticks $exe
  if($fresh -and $fresh.Responding -and $fresh.MainWindowHandle -ne 0 -and
     $fresh.MainWindowTitle -in $expectedTitle -and
     $fresh.MainWindowTitle -in 'Autodesk AutoCAD 2026 - [shell.dwg]','Autodesk AutoCAD 2026 - [sheet.dwg - Read Only]','Autodesk AutoCAD 2026 - [sheet.dwg]'){
    $stable++
    if($stable -ge 3){
     if(!$fresh.CloseMainWindow()){throw 'PLOT_CLOSE_DECLINED'}
     return
    }
  }else{$stable=0}
  Start-Sleep -Milliseconds 500
 }
 throw 'PLOT_CLOSE_UNCONFIRMED'
}
