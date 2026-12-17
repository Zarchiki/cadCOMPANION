# cadCompanion .NET Revision R03 (side by side)

## ข้อบ่งใช้: Codex ที่รันใน sandbox

ใช้สาขา .NET นี้เมื่อ Codex รันใน sandbox หรือเดสก์ท็อปแยก และต่อ AutoCAD Live COM ตรงไม่ได้ ตัวรับคิว .NET ทำงานภายใน AutoCAD ส่วน Codex ส่งงานผ่านคิวไฟล์ในเครื่อง โดยไม่ต้องผ่อนข้อจำกัด sandbox วิธีนี้ต้องให้ AutoCAD เปิดและโหลดปลั๊กอินก่อน ไม่ได้เปิด AutoCAD จากสถานะปิดเอง

Use this .NET branch when Codex runs in a sandbox or separate Windows desktop and cannot attach to AutoCAD via Live COM. The .NET host runs inside AutoCAD; Codex submits jobs through a local file queue without relaxing the sandbox. AutoCAD must already be open and the plugin loaded.

No input register and no fixture alias. The user names a saved local DWG per job. AutoCAD must have it active and clean (finish commands and save the working DWG if necessary). Never writes over the source. Saves a new _R001/_R002 revision, reopens it and verifies the entity, original model entity count, layouts and units before publishing. The R02 queue remains unchanged. An unlocked, ordinary local path is required. Output beside the source, or a separate Documents folder for Approved/Master/Issued folders. Existing revisions are never overwritten.

Install for an explicit test only: manually NETLOAD cadCompanionDOTNET.RevisionR03.dll using the current AutoCAD security policy, with no trust changes. It starts the separate R03 queue. CCREVSTOP stops it; CCREVSTART resumes it. Until loaded, the client refuses to send.
Commands (PowerShell 7):
  pwsh -NoProfile -File .\Revision.ps1 status
  pwsh -NoProfile -File .\Revision.ps1 plan-heart -Source 'C:\CAD\Sample.dwg' -Width 100
  pwsh -NoProfile -File .\Revision.ps1 submit-heart -Source 'C:\CAD\Sample.dwg' -Width 100
  pwsh -NoProfile -File .\Revision.ps1 receipt -Id <returned id>
Width is in drawing units; check the source units first. Native edit surface in this build is adding a closed model-space polyline, not every CAD operation; no plot operation. A claim without a receipt is not safe to replay. Native AutoCAD execution is not yet verified.



Build from source: run Build.ps1 with -AutoCADDir pointing at your AutoCAD 2026 installation. The compiled DLL is not committed.
