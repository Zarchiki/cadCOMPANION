# cadCOMPANION .NET

Current: [R0.8.3 source and reproducible build](r0.8.3/README.md).

## Historical 0.8.2 RC guide

Supported by **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)** (Facebook Page)

[Source, examples and tests](rc-0.8.2/README.md) · [Previous 0.8.1 guide](https://github.com/Zarchiki/cadCOMPANION/tree/02d5cdc/dotnet)

This optional Windows component combines the 0.8.1 DWG writer and query-dev in a single build. Python / COM and offline DXF require no changes. The RC has its own RevisionV082 queue. Keep the old client for old receipt lookups. Never migrate or replay pending jobs or load both writers together.

รุ่นทดสอบนี้รวมการเขียน DWG ตรวจวัตถุ จัดการ Layer และทดลองพล็อต PDF A3 ไว้ในตัวเดียว ใช้คิว RevisionV082 แยกจาก 0.8.1 ให้ตรวจงานเก่าด้วย Client เดิม ห้ามย้ายคิว ส่งงานเก่าซ้ำ หรือโหลด Writer สองรุ่นพร้อมกัน การดาวน์โหลดซอร์สและบิลด์จะไม่เปลี่ยนตัวติดตั้ง

## Build and verify

Use Windows x64, AutoCAD 2026, PowerShell 7, .NET SDK 9.0.321 and Microsoft.NETCore.App.Ref 8.0.34. The PDF checks use Python with pypdf, pypdfium2 and Pillow. From the repository root run these commands in PowerShell. Set $acad and $python to your local installation paths.

~~~powershell
Set-Location dotnet/rc-0.8.2
$acad = 'C:\Program Files\Autodesk\AutoCAD 2026'
$python = 'python'
$p = & ./Package.ps1 -AutoCADRoot $acad | ConvertFrom-Json
$p
pwsh -NoProfile -File Test-Query.ps1 -BuildDir $p.build
pwsh -NoProfile -File Test-LayerEdit.ps1 -BuildDir $p.build
pwsh -NoProfile -File Test-Plot.ps1 -BuildDir $p.build -Python $python
pwsh -NoProfile -File "$($p.build)\Test-Recovery.ps1"
pwsh -NoProfile -File Test-PlotLifecycle.ps1
pwsh -NoProfile -File Test-Exit.ps1
~~~

Package.ps1 pins the writer hash and produces a portable test ZIP with the DLL, client, bundle metadata and file hashes. Extract it outside ApplicationPlugins. The DLL stays at the ZIP root for manual loading in an isolated test session. The XML describes the target bundle structure. Do not copy the extracted directory into autoload. No installer runs.

For a disposable upgrade rehearsal, build the previous [0.8.1 source](https://github.com/Zarchiki/cadCOMPANION/tree/02d5cdc/dotnet/rc-0.8.1) separately. Set $baseline to the generated build directory containing cadCompanion.bundle. Run in a fresh PowerShell process.

~~~powershell
pwsh -NoProfile -File Test-Package.ps1 -Zip $p.zip -ExpectedSha256 $p.sha256 -Baseline $baseline
~~~

This exercises four rollback points using file copies. It does not switch live registrations. A separate installation check in AutoCAD 2026 confirmed one automatically loaded 0.8.2 RC writer, READY status, saved-copy queries and one reopened DWG revision. The A3 test used the same writer build in the earlier isolated pilot.

## AutoCAD 2026 pilot

The extracted writer SHA-256 was F5D6277CC2B3FA1E685A332B6835593499FF8CBFEEDAB3060AB918EAAFB6560A. The GUI plotted a disposable A3 landscape sheet at 1:1. The next test stopped before submission while the host was not READY. A second GUI session used the same queue after checking the PDF evidence. Model, Layout1 and layer queries passed. A circle edit saved and reopened one revision, with unchanged source hash and the same result on ID lookup. Both hosts exited with code 0. Restoration of the first session required independent verification of surviving Autodesk services. The previous writer files, registration and queue were restored. Receipt loss was tested in simulation. No live crash, receipt denial or unattended production upgrade is claimed.
