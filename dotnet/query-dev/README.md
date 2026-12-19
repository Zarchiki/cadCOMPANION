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

## Inspect layers

Use one operation per inspect request. For example, use `[{"op":"list_layers","pattern":["0","A-*"],"limit":100}]`. The optional viewport_handle is a hexadecimal handle of a paper viewport. The list_layers result distinguishes global frozen from viewport_frozen. Without a viewport, viewport_frozen is null. The color index alone does not describe RGB true color. The query never changes layer properties.

## DEV validation

AutoCAD 2026 GUI on a disposable millimetre drawing returned one AcDbCircle in Model (handle 80, bounds 453/323/487/357, area 907.9203) and zero matching circles in Layout1. Layer 0 was current, on and plottable. All three inspections returned write_performed=false. SHA-256 and file count stayed unchanged. The GUI exited with code 0. Per-viewport freezing and text filters have synthetic coverage only. No production deployment.
