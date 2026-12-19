# cadCompanion .NET (R06B)

Use this branch for native DWG edits from a Windows Codex sandbox that cannot reach Live COM. The plug-in runs inside AutoCAD; the client and plug-in must be able to access the same local file queue. This does not start AutoCAD, cross a cloud/machine boundary by itself, or change sandbox or AutoCAD trust settings.

## Build and load

On Windows, use PowerShell 7 (pwsh), AutoCAD 2026 and the .NET 8 SDK, or a newer SDK with the .NET 8 targeting pack. A runtime alone is not sufficient to build. From the repository root, enter the dotnet directory first:

```powershell
Set-Location .\dotnet
pwsh -NoProfile -File .\Build.ps1 -AutoCADDir 'C:\Program Files\Autodesk\AutoCAD 2026' -Bundle
```

This source build targets the .NET 8 AutoCAD 2026 host used in the test. Other AutoCAD updates/runtimes were not verified. The Autodesk DLLs and built plug-in are not committed. For a one-session check, use AutoCAD's NETLOAD on the DLL in bin; for startup loading, place the generated cadCompanion.R06B.bundle in your normal Autodesk ApplicationPlugins directory while AutoCAD is closed. Follow the installed AutoCAD trust policy. Do not keep the old R03 and replacement loaded in the same test session. To roll back, restore the old bundle/config before restarting AutoCAD. Do not copy or replay pending jobs between queue versions.

## Write and verify

Keep the working directory at the repository’s dotnet folder for these PowerShell examples.

No drawing registration. Use a saved local DWG and a new output revision. The source is not overwritten; protected folders require an explicit non-protected output folder. The host opens a disk copy; unsaved edits in another document are not part of that copy.

```powershell
pwsh -NoProfile -File .\Revision.ps1 -Action status
$hash = (Get-FileHash -LiteralPath 'C:\CAD\Review.dwg').Hash
'[{"op":"line","a":[0,0],"b":[100,0],"layer":"0"}]' | Set-Content -Encoding utf8 .\edits.json
pwsh -NoProfile -File .\Revision.ps1 -Action plan -Source 'C:\CAD\Review.dwg' -Edits .\edits.json
pwsh -NoProfile -File .\Revision.ps1 -Action edit -Source 'C:\CAD\Review.dwg' -Edits .\edits.json -ExpectedSha256 $hash
pwsh -NoProfile -File .\Revision.ps1 -Action receipt -Id '<job-id>'
```

The plan does not submit to AutoCAD. A job ID is not a success receipt. Check REVISION_WRITTEN_REOPENED, revision path and source hash before relying on the output. If the reply is uncertain, reconcile the receipt and output before retrying. CCREV06BDEVSTART and CCREV06BDEVSTOP start and stop this receiver inside AutoCAD.

For a scoped MCP connection, set CADCOMPANION_JOB_ROOT to a dedicated local folder and, from the repository root, run python dotnet/cadcompanion_dotnet_mcp.py using the repository’s Python environment. The .NET MCP entry point only accepts relative drawing paths under that root; cadcompanion-codex is the separate read-only DXF tool.

The supported operations are typed, not raw AutoCAD commands. The tested R06B writer saved and reopened two scratch DWG revisions on AutoCAD 2026; this does not establish full Live COM parity or production readiness. AutoCAD layout dictionary enumerators are explicitly disposed after use. **This build does not include PDF plotting or the experimental plot operator.** Plot manually in AutoCAD.

## ภาษาไทย

ให้เปิด PowerShell 7 แล้วเข้าโฟลเดอร์ dotnet ของ repository ก่อนรัน Build.ps1 และ Revision.ps1 ต้องมี .NET SDK พร้อม .NET 8 targeting pack (ติดตั้ง Runtime อย่างเดียวไม่พอสำหรับบิลด์)

ใช้กับ Codex บน Windows ที่ต่อ Live COM ไม่ได้ โดย AutoCAD ต้องเปิดและโหลดปลั๊กอินแล้ว ไม่ต้องลงทะเบียนไฟล์และไม่ทับต้นฉบับ ตรวจใบยืนยันการบันทึกและเปิดอ่านไฟล์ revision ใหม่ก่อนใช้งาน คำสั่งพล็อต PDF อัตโนมัติไม่รวมใน build นี้
