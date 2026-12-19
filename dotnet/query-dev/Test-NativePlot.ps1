param([Parameter(Mandatory)][string]$BuildDir,[Parameter(Mandatory)][string]$Lab,[Parameter(Mandatory)][string]$Python)
$ErrorActionPreference='Stop'
function Assert-Test($ok,$why){if(!$ok){throw $why}}
$client="$BuildDir\Client\Plot.ps1"
$shell="$BuildDir\Client\DrawingR05.ps1"
$meta=Get-Content "$Lab\fixture.json" -Raw|ConvertFrom-Json
$s=& $shell -Action status|ConvertFrom-Json
$writer=Get-Process -Id $s.pid
$mods=@($writer.Modules|Where-Object ModuleName -like 'cadCompanion*')
Assert-Test ($s.state -eq 'READY' -and $s.pid -eq $meta.pid -and $mods.Count -eq 1 -and $mods[0].FileName -eq "$BuildDir\cadCompanion.QueryDev.dll" -and $writer.MainWindowTitle -like '*[[]shell.dwg[]]*') 'HOST'
Assert-Test (($meta.background -band 1) -eq 0) 'NO_BACKGROUND_PLOT'
$src="$Lab\shell.dwg"
function Get-DrawingHash($file){
 $s=[IO.File]::Open($file,'Open','Read','ReadWrite')
 try{[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($s))}finally{$s.Dispose()}
}
$hash=Get-DrawingHash $src
$plan=& $client -Action stage -Source $src -Layout $meta.layout -Device $meta.device -Media $meta.media -Style $meta.style|ConvertFrom-Json
$plan|ConvertTo-Json|Set-Content "$Lab\plan.json"
Assert-Test ($plan.status -eq 'STAGED_NOT_SUBMITTED' -and (Get-FileHash $plan.open_copy).Hash -eq $hash) 'STAGE'
[IO.File]::WriteAllText("$Lab\request.tmp",$plan.id)
[IO.File]::Move("$Lab\request.tmp","$Lab\open.id")
$until=[datetime]::UtcNow.AddSeconds(30)
do{
 Start-Sleep -Milliseconds 500
 if(Test-Path "$Lab\sample-error.json"){throw (Get-Content "$Lab\sample-error.json" -Raw)}
 $h=& $shell -Action status|ConvertFrom-Json
 $writer.Refresh()
}until(((Test-Path "$Lab\opened.json") -and $writer.MainWindowTitle -like '*[[]sheet.dwg*' -and $h.state -eq 'READY') -or [datetime]::UtcNow -gt $until)
$opened=Get-Content "$Lab\opened.json" -Raw|ConvertFrom-Json
Assert-Test ($h.pid -eq $s.pid -and $h.session -eq $s.session -and $opened.path -eq $plan.open_copy -and $opened.pid -eq $s.pid -and $opened.id -eq $plan.id) 'COPY_SESSION'
$j=& $client -Action submit -Id $plan.id -PlanSha256 $plan.plan_sha256|ConvertFrom-Json
$j|ConvertTo-Json|Set-Content "$Lab\submit.json"
Assert-Test ($j.status -eq 'QUEUED_NOT_EXECUTED' -and $j.host_pid -eq $s.pid) 'NO_JOB'
$qa=& $client -Action receipt -Id $j.id -Python $Python -WaitSeconds 60|ConvertFrom-Json
$qa|ConvertTo-Json|Set-Content "$Lab\qa.json"
Assert-Test ($qa.status -in 'PDF_QA_PASS','PDF_RECOVERED_QA_PASS','PDF_QA_WARNING') "QA_HOLD $($qa.reason)"
$again=& $client -Action receipt -Id $j.id -Python $Python|ConvertFrom-Json
Assert-Test ($qa.sha256 -eq $again.sha256 -and (Get-FileHash $plan.output).Hash -eq $qa.sha256 -and @(Get-ChildItem (Split-Path $plan.output) -Filter *.pdf).Count -eq 1 -and (Get-DrawingHash $src) -eq $hash -and (Get-FileHash $plan.open_copy).Hash -eq $hash) 'DRIFT'
Copy-Item -LiteralPath $plan.output -Destination "$Lab\proof.pdf"
"$($qa.status) $Lab"
