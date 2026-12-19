param([Parameter(Mandatory)][string]$BuildDir,[Parameter(Mandatory)][string]$Fixture)
$ErrorActionPreference='Stop'
$lab=Split-Path $Fixture
$client="$BuildDir\Client\DrawingR05.ps1"
$meta=Get-Content "$lab\fixture.json" -Raw|ConvertFrom-Json
$original=(Get-FileHash -LiteralPath $Fixture).Hash
if($original -ne $meta.sha -or (Split-Path $Fixture -Leaf) -ne 'vp-fixture.dwg' -or $meta.handles.Count -ne 2 -or $meta.handles[0] -eq $meta.handles[1]){throw 'WRONG_FIXTURE'}
$state=& $client -Action status|ConvertFrom-Json
$dll=(Resolve-Path "$BuildDir\cadCompanion.RevisionHost.dll").Path
$mods=@((Get-Process -Id $state.pid).Modules|Where-Object ModuleName -match 'cadCompanion')
if($state.pid -ne $meta.pid -or $mods.Count -ne 1 -or $mods[0].FileName -ne $dll -or (Get-FileHash $dll).Hash -ne (Get-Content "$BuildDir\Client\host.sha256" -Raw).Trim()){throw 'HOST'}
$out=(New-Item -ItemType Directory "$lab\out").FullName
function Invoke-LayerCase($case,$action,$drawing,$operations){
 $h=& $client -Action status|ConvertFrom-Json
 if($h.pid -ne $state.pid -or $h.session -ne $state.session -or $h.state -ne 'READY'){throw 'SESSION'}
 $file="$lab\$case-input.json"
 ConvertTo-Json -InputObject @($operations) -Depth 8|Set-Content $file -Encoding utf8
 $hash=(Get-FileHash $drawing).Hash
 $params=@{Source=$drawing;Edits=$file;ExpectedSha256=$hash;OutputFolder=$out}
 $plan=& $client -Action plan @params|ConvertFrom-Json
 if($plan.status -ne 'PLAN_ONLY' -or $plan.effective_output_folder -ne $out -or $plan.source_sha256 -ne $hash){throw 'PLAN'}
 $job=& $client -Action $action @params|ConvertFrom-Json
 $job|ConvertTo-Json|Set-Content "$lab\$case-job.json"
 if($job.status -ne 'QUEUED_NOT_EXECUTED' -or $job.host_pid -ne $state.pid){throw 'SUBMIT'}
 $until=[datetime]::UtcNow.AddSeconds(20)
 do{
   Start-Sleep -Milliseconds 450
   $r=& $client -Action receipt -Id $job.id|ConvertFrom-Json
 }while($r.reason -eq 'PUBLICATION_EVIDENCE_MISSING' -and [datetime]::UtcNow -lt $until)
 $r|ConvertTo-Json -Depth 20|Set-Content "$lab\$case-result.json"
 if($r.id -ne $job.id -or $r.source_sha256 -ne $hash -or (Get-FileHash $drawing).Hash -ne $hash -or $r.source -ne $drawing){throw "$case DRIFT"}
 if($action -eq 'inspect'){
   if($r.status -ne 'SAVED_COPY_INSPECTED' -or $r.write_performed -ne $false){throw "$case $($r.reason)"}
 }elseif($case -like 'deny*'){
   if($r.status -ne 'HOLD' -or $r.revision){throw "$case WRONG_OUTCOME"}
 }elseif($r.status -ne 'REVISION_WRITTEN_REOPENED' -or $r.model_entity_delta -ne 0 -or $r.revision_sha256 -ne (Get-FileHash $r.revision).Hash){throw "$case $($r.reason)"}
 return $r
}
$layer='DEV-VP-CHECK'
$a,$b=$meta.handles
$create=@{op='add_layer';layer=$layer}
$update=@{op='layer_update';layer=$layer;on=$true;frozen=$false;locked=$true;color=3;linetype='Continuous';lineweight=25;plottable=$false}
$freeze=@{op='viewport_layer';layout='Layout1';viewport_handle=$a;layer=$layer;action='freeze'}
$first=Invoke-LayerCase freeze edit $Fixture @($create,$update,$freeze)
function Inspect-Layer($name,$drawing,$handle,$expect){
 $r=Invoke-LayerCase $name inspect $drawing @{op='list_layers';pattern=$layer;viewport_handle=$handle}
 $row=$r.list_layers.layers[0]
 if($r.list_layers.matched_count -ne 1 -or $row.name -ne $layer -or !$row.on -or $row.frozen -or !$row.locked -or $row.color_index -ne 3 -or $row.lineweight -ne 25 -or $row.plottable -or $row.linetype -ne 'Continuous' -or $null -eq $row.viewport_frozen -or $row.viewport_frozen -ne $expect){throw "$name READBACK"}
}
Inspect-Layer frozenA $first.revision $a $true
Inspect-Layer unaffectedB $first.revision $b $false
$thaw=$freeze.Clone()
$thaw.action='thaw'
$second=Invoke-LayerCase thaw edit $first.revision $thaw
Inspect-Layer thawedA $second.revision $a $false
Inspect-Layer stillB $second.revision $b $false
$bad=$freeze.Clone()
$bad.layout='Layout2'
$denied=Invoke-LayerCase denyLayout edit $second.revision $bad
if($denied.reason -ne 'VIEWPORT_LAYOUT_MISMATCH'){throw 'LAYOUT_NOT_BLOCKED'}
$denied=Invoke-LayerCase denyCurrent edit $second.revision @{op='layer_update';layer='0';frozen=$true}
if($denied.reason -ne 'CURRENT_LAYER_VISIBILITY'){throw 'ACTIVE_NOT_BLOCKED'}
if(@(Get-ChildItem $out -Filter '*.dwg').Count -ne 2 -or (Get-FileHash $Fixture).Hash -ne $original -or (Get-FileHash $first.revision).Hash -ne $first.revision_sha256 -or (Get-FileHash $second.revision).Hash -ne $second.revision_sha256){throw 'FINAL_DRIFT'}
"PASS $lab"
