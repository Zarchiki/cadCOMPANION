# AutoCAD 2026 revision writer 0.8.1 RC

This directory contains the Windows writer and matched PowerShell clients. See the [bilingual setup guide](../README.md) for installation, rollback and your first revision. Run only one writer. This source snapshot excludes site-specific migration, Python adapters, registry exports and job data.

## Build and verify

Use PowerShell 7 on Windows with AutoCAD 2026, .NET SDK 9.0.321 and Microsoft.NETCore.App.Ref 8.0.34. From this directory run the commands below. Adjust the AutoCAD path for your machine.

~~~powershell
pwsh -NoProfile -File Build.ps1 -AutoCADRoot 'C:\Program Files\Autodesk\AutoCAD 2026'
pwsh -NoProfile -File Test-Recovery.ps1
pwsh -NoProfile -File Test-Exit.ps1
pwsh -NoProfile -File Client\DrawingR05.ps1 -Action status
~~~

The build stages a bundle under build only when the DLL matches Client/host.sha256. The pinned SHA-256 is 121EBF5BB341FCD1A686D98C74DA3F81C741CA4ED8260EDEA86AD2454DCF689F. Changed compiler or reference inputs may require a new pilot. Do not repin an unverified build.

The recovery test uses a synthetic queue across PowerShell processes. Status reads the current user's RevisionV081 heartbeat. A closed or unavailable AutoCAD host cannot accept work. Keep Client outside plugin discovery. Before any separate deployment close CAD, reconcile pending claims, back up existing bundles and loader registrations, and ensure older writers cannot start. Never migrate or retry an uncertain write.

## Pilot scope

AutoCAD 2026 loaded one writer at startup. A disposable circle passed SaveAs and entity readback. A test directory at one job's receipt path prevented both final receipt writes. After a GUI restart, the Shell Client recovered that job by ID. The sole revision retained its hash and timestamp, and the source hash stayed unchanged. Plotting and drawing quality are outside this test.

An existing ID is lookup-only. Use DrawingR05.ps1 -Action receipt -Id ID for recovery. Before accepting new work, the client reconciles missing receipts against the claim, journal, move marker and revision. Conflicting or incomplete publication evidence blocks submission. No replacement receipt is created.

The original GUI exit code was unavailable. Watch-ProcessExit.ps1 now retains the process handle before waiting and returns no result on timeout. Test-Exit.ps1 checks attached PowerShell processes with zero and nonzero exits. The corrected observer has not yet measured a GUI exit.
