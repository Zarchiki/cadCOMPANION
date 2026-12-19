# Entity query · development only

Based on dotnet 32f2023. This candidate uses RevisionQueryDev and a separate Client. Keep the installed writer unchanged. No autoload bundle is produced. Do not load alongside a production writer.

From this directory in PowerShell 7 on Windows with the [0.8.1 build requirements](../README.md):

~~~powershell
pwsh -NoProfile -File Build.ps1 -AutoCADRoot 'C:\Program Files\Autodesk\AutoCAD 2026'
# Set $dir to the absolute output directory printed after the DLL hash.
pwsh -NoProfile -File Test-Query.ps1 -BuildDir $dir
pwsh -NoProfile -File "$dir\Test-Recovery.ps1"
~~~

The first test uses synthetic entities and a simulated queue. The second exercises publication recovery across PowerShell processes. Neither opens a DWG.

On an isolated DEV host with only the matching candidate already loaded, Test-NativeQuery.ps1 -BuildDir $dir -Fixture $fixture accepts only the hash-pinned disposable circle used in the restart pilot. It checks Model and Layout1, area, handle, original hash and file count. No customer drawing is needed.

## Inspect a saved copy

Send a JSON array containing one operation through the built Client/DrawingR05.ps1 with -Action inspect -Source $dwg -Edits $json -ExpectedSha256 $sha. Read with -Action receipt -Id $id. On SAVED_COPY_INSPECTED use the query_entities property. Never send a query as an edit.

~~~json
[{"op":"query_entities","space":"Model","layer_pattern":["A-*","0"],"object_types":["AcDbCircle"],"bbox":[450,320,490,360],"limit":20}]
~~~

All filters are optional. Space defaults to Model or accepts a paper layout name. Layer patterns use * and ?. Type names are native RX class names. text_contains searches DBText and MText without regard to case. The XY bounding rectangle includes touching extents. Objects without extents are counted separately when filtering by rectangle. The query scans top-level objects only. Limit is 1–1000, default 200. Counts and sums include matches beyond the returned rows. Length covers lines and lightweight polylines. Area covers circles, arcs, ellipses, hatches and lightweight polylines when the API exposes it. Missing measurements are null and excluded from sums. This is a saved-file query, so unsaved changes in an editor are excluded.

Supported by **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)** (Facebook Page)

## Inspect layers

Use one operation per inspect request. For example, use `[{"op":"list_layers","pattern":["0","A-*"],"limit":100}]`. The optional viewport_handle is a hexadecimal handle of a paper viewport. The list_layers result distinguishes global frozen from viewport_frozen. Without a viewport, viewport_frozen is null. The color index alone does not describe RGB true color. The query never changes layer properties.

## DEV validation

AutoCAD 2026 GUI on a disposable millimetre drawing returned one AcDbCircle in Model (handle 80, bounds 453/323/487/357, area 907.9203) and zero matching circles in Layout1. Layer 0 was current, on and plottable. All three inspections returned write_performed=false. SHA-256 and file count stayed unchanged. The GUI exited with code 0. Text filters have synthetic coverage only. No production deployment.

## Layer edits and per-viewport visibility

Run `pwsh -NoProfile -File Test-LayerEdit.ps1 -BuildDir $dir` for synthetic policy and Shell Client checks. The matching DEV host accepts the following JSON with plan and edit. Use an existing exact layer name or include add_layer. Obtain the layout and viewport handle from a fresh inspection of the same saved source. The handle below is only an example.

~~~json
[
  {"op":"layer_update","layer":"A-WALL","color":3,"locked":true,"linetype":"Continuous","plottable":false,"lineweight":25},
  {"op":"viewport_layer","layout":"Layout1","viewport_handle":"89","layer":"A-WALL","action":"freeze"}
]
~~~

Use thaw to remove a single viewport freeze. Global on and frozen are independent. Colors are ACI 1–255. Lineweights use AutoCAD's supported hundredths of a millimetre or -3 for default. Linetypes must already exist. Unspecified properties remain unchanged. The writer processes layout operations first, then model operations, then these layer edits in input order. Writes reject wildcard targets, dependent Xref layers, hiding the current layer and viewport/layout mismatches. The writer verifies final layer properties and the complete frozen-layer set of each targeted viewport after reopening the staged DWG. See verified_layer_changes in the receipt.

### Native fixture

LayerSample.cs is a separate test command excluded from the writer build. Compile it as LayerSample.dll using just the compiler and reference flags from build.rsp. Use only in an isolated test window with disposable shell.dwg and hash-pinned return.dwg beside the helper. Run CCDEVLAYERFIXTURE to generate vp-fixture.dwg and fixture.json, then load the DEV writer alone and run Test-NativeLayers.ps1 with -BuildDir and -Fixture pointing to that generated drawing in the same session. Use a fresh test directory each time.

The AutoCAD 2026 GUI run verified two saved revisions, four independent layer inspections, and two rejected requests. Freezing and thawing one viewport left the other unchanged. Wrong layout and current-layer freeze returned HOLD. The original fixture hash stayed unchanged. Both GUI processes exited with code 0. Wildcard batch edits, viewport reset and arbitrary layer creation through layer_update are outside this test.

### Native A3 PDF preview (DEV only)

Use an isolated AutoCAD 2026 GUI session with one matching QueryDev writer. Use only a disposable, saved, self-contained drawing. Relative references are not staged. The active paper layout must already match the requested device, canonical A3 medium, orientation, plot style and 1:1 scale with foreground plotting enabled. The client does not change preferences. Use PowerShell 7 from the build directory and a Python interpreter with pypdf, pypdfium2 and Pillow.

```powershell
$plan = & ./Client/Plot.ps1 -Action stage -Source $fixture -Layout Layout1 -Media 'ISO_A3_(297.00_x_420.00_MM)' | ConvertFrom-Json
$plan | Format-List
# Review the plan and open only the returned open_copy in the isolated GUI.
# Keep its saved paper layout active without editing. Submit once.
& ./Client/Plot.ps1 -Action submit -Id $plan.id -PlanSha256 $plan.plan_sha256
& ./Client/Plot.ps1 -Action receipt -Id $plan.id -WaitSeconds 60 -Python $python
```

Keep the ID. On timeout repeat only the receipt command. Keep the evidence under %LOCALAPPDATA%\cadCompanion\RevisionQueryDev including plots\<id>\sheet.pdf. Publication and page QA are separate. Both clients check previous plot claims against publication evidence before enqueueing. A missing receipt can be reconciled from matching evidence. Changed bytes block further submissions. No status authorizes automatic replay or release.

Run Test-Plot.ps1 -BuildDir $dir -Python $python from the source directory for synthetic checks. Test-NativePlot.ps1 requires a separately prepared GUI fixture and PlotSample helper, excluded from the writer. The GUI trial produced one landscape A3 page. Autodesk emitted duplicate /PageMode entries, so readback reports PDF_QA_WARNING and release=false. Inspect the render manually. The fixture footer position was adjusted after this trial. The subsequent GUI run verified the revised footer. Cross-job queue checks remain simulation-only.

### Catalog regression

Before hashing, the DEV writer now blanks the duplicate sidebar preference only in the recognized DWG To PDF scratch catalog (classic xref, up to 64 MiB). It keeps /UseOC and the outline tree. Other formats remain unchanged. Native tests now reject QA warnings. Published files and receipts remain immutable.

Run `pwsh -File Test-Catalog.ps1 -Proof $originalPilotPdf -Python $python` on the original pilot proof. A separate copy passed strict parsing, A3 checks and pixel comparison at 144 dpi. AutoCAD 2026 GUI retest on 2026-12-19 with DLL SHA-256 B39F84A9849EBC08B50C3D3218B9A7A7573AAAD0A877D72E6A30ED52E9C0412C passed PDF_QA_PASS for disposable job 13d9c005852242e19ea34d68204f3a21. The single 1:1 landscape page measured 420.158 × 297.039 mm with no warnings. Both DWG hashes stayed unchanged and the footer fit inside the frame. The harness needed manual process identity verification before submission and a normal close after plotting. Exit code 0 and production restoration were verified. This run did not test unattended lifecycle recovery.

### AutoCAD GUI process checks

Run `pwsh -NoProfile -File ./Test-PlotLifecycle.ps1` for nine simulated checks. PlotLifecycle.ps1 is a helper for the local maintenance runner, separate from the writer. Keep the original process handle through WaitForExit and exit-code collection. Wait-PlotStartup polls a fresh process view for matching start time, executable, shell title and READY PID. Request-PlotExit requires a stable approved test title and sends one normal close request. Continue to require independent exit proof before restoring the bundle.

On 2026-12-19 the local runner embedded these helpers for job 47b7744f1f0c4cc8bfacd5e0fd27714a. The test GUI started, plotted one A3 sheet at 1:1 with PDF_QA_PASS and closed automatically with exit 0. File, registration and queue restoration checks passed. A separate launch verified the original writer READY. This single normal run did not exercise live termination failures or crash recovery.
