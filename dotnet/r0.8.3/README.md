# cadCOMPANION .NET R0.8.3

This source snapshot builds the exact Candidate verified by the R4 review and retained in the controlled AutoCAD 2026 deployment. It corrects direct Xref graph detection for dependent records backed by a local insertion and preserves the existing viewport lock state while setting scale. G08 is wired as validation-only with no CAD dispatch or staging. The existing RevisionV082 queue and legacy standalone client contract remain in place.

- Production smoke on synthetic drawings: G08, D1, D3, E1, E4 and G3 passed. D1 and D3 are separate read jobs. E4 passed by rejecting edits on a locked layer without publishing.
- R4 DEV full Phase B: 13/16 supported cases passed, 3 unsupported; 81.25/100. This is not a Production full benchmark.
- Existing DBText edit, Hatch pattern output and full Dimension intelligence are outside R0.8.3 scope.

## Reproducible build

Build only; this script does not register or install the plug-in, launch AutoCAD, or send anything to its queue. Use PowerShell 7, Windows, AutoCAD 2026 managed references, .NET SDK 9.0.321 and .NET 8.0.34 reference pack. From this folder:

~~~powershell
./Build.ps1 -AutoCADRoot 'C:\Program Files\Autodesk\AutoCAD 2026'
~~~

Use the matching Autodesk managed inputs from an authorized local installation. The build checks source, compiler and reference hashes, then refuses an unexpected output hash. References, DLLs, DWG fixtures and private traces are not distributed in Git. The generated bundle manifest and client files are for separately reviewed maintenance, not an automated installer.

Reviewed DLL SHA-256: fb18ea54abf4e56ca47bcda209ac2828eb0f3eed3e217e1ebb8930554c04b39b
MVID: 3c4b1900-d369-41d8-8184-79ebc08918e0
Git release label: R0.8.3. The reviewed DLL's G08 identity still reports 0.8.3-dev.1+g08.validate1, while the legacy heartbeat label reports 0.8.2+g08.validate1. Assembly Version 0.8.2.0 is intentionally retained for compatibility. Use DLL SHA-256 and MVID to verify loaded identity rather than the label.

[Historical 0.8.2 RC source](../rc-0.8.2/README.md)
