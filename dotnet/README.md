# cadCompanion .NET 0.8.1 RC · Setup and first revision / ติดตั้งและทดลองเขียนแบบ

[English overview](../README.md) · [ภาพรวมภาษาไทย](../README.th.md) · [Tests / ผลทดสอบ](rc-0.8.1/README.md)

**Already using this writer?** Skip to [Status](#status). The commands below use PowerShell 7 on Windows. Run them in order in one shell. Only **Submit** requests a DWG write.

**ติดตั้ง Writer รุ่นนี้แล้ว** ข้ามไป [Status](#status) ได้เลย ใช้ PowerShell 7 บน Windows หน้าต่างเดียวกันตลอดตัวอย่าง เฉพาะขั้น **Submit** เท่านั้นที่สั่งเขียน DWG

## Build

Use the `dotnet` branch. Start at the repository root. Install AutoCAD 2026 Win64 (R25.1), the .NET SDK and the .NET 8 reference pack. The tested defaults are SDK `9.0.321` and `Microsoft.NETCore.App.Ref\8.0.34\ref\net8.0`. Adjust the AutoCAD directory below. For other tool locations, pass `-Compiler` pointing to Roslyn's `csc.dll` and `-RefRoot` pointing to the reference directory.

เริ่มที่โฟลเดอร์หลักของ branch `dotnet` ต้องมี AutoCAD 2026 Win64, .NET SDK และชุดอ้างอิง .NET 8 ตามรุ่นข้างต้น แก้พาธ AutoCAD ให้ตรงกับเครื่อง อย่าเรียก `dotnet\Build.ps1` ของรุ่นเก่า

```powershell
pwsh -NoProfile -File .\dotnet\rc-0.8.1\Build.ps1 -AutoCADRoot 'C:\Program Files\Autodesk\AutoCAD 2026'
```

Use the exact bundle directory printed after `Verified`. Each build gets its own directory. On `UNVERIFIED_BUILD`, stop and check the toolchain and reference files. Do not change `Client\host.sha256` to accept an unknown binary.

ใช้โฟลเดอร์ bundle ที่แสดงหลัง `Verified` ของรอบนี้เท่านั้น หากพบ `UNVERIFIED_BUILD` ให้หยุดตรวจรุ่นเครื่องมือและไฟล์อ้างอิง ห้ามแก้ค่า hash เพื่อให้ผ่าน

## Install

1. Save drawings and close AutoCAD and Core Console. Check pending jobs and preserve queue evidence. Resolve uncertain work before switching. Back up existing bundles and loader registrations outside plugin discovery. Retire any R03/R06B or duplicate startup loaders first.
2. Copy the entire verified `cadCompanion.bundle` to `%APPDATA%\Autodesk\ApplicationPlugins\cadCompanion.bundle`. Check that `PackageContents.xml` sits directly inside it. Keep the matching `Client` directory together **outside** ApplicationPlugins.
3. Start AutoCAD normally under the same Windows account. Follow existing trust settings. If startup fails, close CAD before restoring the previous bundle, loader registrations and matched client. Never copy old jobs into the new queue.

1. เซฟงาน ปิด AutoCAD และ Core Console ตรวจงานค้างและเก็บหลักฐานก่อนสลับรุ่น ถ้ายังยืนยันผลไม่ได้ให้หยุดก่อน สำรอง bundle และค่าลงทะเบียนโหลดไว้นอกเส้นทาง autoload แล้วพักตัวโหลด R03/R06B หรือชุดที่ซ้ำ
2. คัดลอกทั้งโฟลเดอร์ `cadCompanion.bundle` ไปยังพาธข้างต้น ตรวจว่าไม่มีโฟลเดอร์ bundle ซ้อนกัน เก็บไฟล์ใน `Client` ไว้ด้วยกันนอก ApplicationPlugins
3. เปิด AutoCAD ตามปกติในบัญชี Windows เดียวกัน คงค่าความปลอดภัยเดิม หากต้องย้อนกลับ ให้ปิด CAD แล้วคืน bundle ค่าลงทะเบียน และ Client ชุดเดิม ห้ามย้ายงานเก่าเข้าคิวใหม่

## Status

From the repository root, set the client path once. If you copied the client elsewhere, use its absolute path instead.

เริ่มจากโฟลเดอร์หลักของ repository ถ้าแยกติดตั้ง Client ไว้ที่อื่น ให้ระบุพาธเต็มของสคริปต์ที่ติดตั้ง

```powershell
$client = (Resolve-Path '.\dotnet\rc-0.8.1\Client\DrawingR05.ps1').Path
& $client -Action status
```

Wait for `READY`. For `NOT_LOADED` or `HOST_NOT_READY`, check that a single matching writer is active, finish any running command, leave Block Editor and allow a few seconds for the heartbeat. The queue is `%LOCALAPPDATA%\cadCompanion\RevisionV081`.

รอ `READY` หากยังไม่พร้อม ให้ตรวจว่ามี Writer รุ่นตรงกันเพียงตัวเดียว จบคำสั่งที่ค้าง ออกจาก Block Editor แล้วรอให้สถานะอัปเดต

## Plan

Use a disposable saved DWG in millimetres without Xrefs for this example. Close the source drawing first. Supply an absolute local path without links or junctions. This creates only a scratch directory and JSON input. Review the planned circle at (100, 200), radius 25 mm.

ใช้สำเนา DWG ทดลองที่บันทึกแล้ว หน่วยมิลลิเมตร ไม่มี Xref และปิดไฟล์ต้นทางก่อน ระบุพาธเต็มในเครื่องที่ไม่ผ่านลิงก์ ขั้นนี้สร้างโฟลเดอร์ทดลองกับไฟล์ JSON เท่านั้น ตรวจวงกลมศูนย์กลาง (100, 200) รัศมี 25 มม.

```powershell
$source = Read-Host 'Absolute path to disposable DWG (without quotes)'
$out = (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString('N')))).FullName
$edits = Join-Path $out 'circle.json'
'[{"op":"circle","center":[100,200],"radius":25}]' | Set-Content -LiteralPath $edits -Encoding utf8
$request = @{ Source=$source; Edits=$edits; OutputFolder=$out }
$plan = & $client -Action plan @request | ConvertFrom-Json
$plan
```

Check `PLAN_ONLY`, `writes=false`, `source_sha256`, `operations` and `effective_output_folder`. Keep the inputs unchanged. Choose an existing output folder outside `Master`, `Approved` and `Issued`. A plan does not validate the DWG geometry.

ตรวจ hash ต้นทาง รายการคำสั่ง และพาธผลลัพธ์ตามค่าข้างต้น อย่าแก้ไฟล์ระหว่าง Plan กับ Submit หากเปลี่ยนให้วางแผนใหม่ โฟลเดอร์ผลลัพธ์ต้องมีอยู่และอยู่นอกพื้นที่คุ้มครอง ขั้น Plan ยังไม่ได้ตรวจรูปทรงใน DWG

**Xrefs** — For a drawing with references, add `$request.XrefPins` with the absolute path of a JSON file **before** planning. Map every relative DWG path, including nested references, to its SHA-256. Matching copies must already exist under both source and output roots. Reuse the same request for submission.

**แบบที่มี Xref** ให้เพิ่ม `$request.XrefPins` เป็นพาธเต็มของไฟล์ JSON ก่อน Plan ระบุพาธสัมพัทธ์ของ DWG อ้างอิงทุกไฟล์รวมถึงไฟล์ซ้อน พร้อม SHA-256 ของแต่ละไฟล์ จัดวางสำเนาที่ hash ตรงกันใต้ทั้งต้นทางและปลายทาง ใช้ชุดพารามิเตอร์เดิมตอนส่งงาน

## Submit

**Run once after review.** Each fresh submission creates a new ID. Save the ID immediately.

**ตรวจแล้วรันเพียงครั้งเดียว** การส่งใหม่แต่ละครั้งสร้าง ID ใหม่ ให้เก็บ ID ทันที

```powershell
if ($plan.status -ne 'PLAN_ONLY' -or $plan.writes -or $plan.effective_output_folder -ne $out) { throw 'Review plan' }
$job = & $client -Action edit @request -ExpectedSha256 $plan.source_sha256 | ConvertFrom-Json
$job
```

## Receipt

`QUEUED_NOT_EXECUTED` means queued only. Wait a few seconds. Run **only this lookup** again if needed. In a new shell, set `$client` as above and assign the saved ID to `$jobId` instead of the first line.

`QUEUED_NOT_EXECUTED` หมายถึงเข้าคิวแล้ว รอสักครู่แล้วตรวจผล หากต้องตรวจซ้ำให้รันเฉพาะส่วนนี้ เมื่อเปิด PowerShell ใหม่ ให้ตั้งค่า `$client` และแทนบรรทัดแรกด้วยการกำหนด `$jobId` จาก ID ที่เก็บไว้

```powershell
$jobId = $job.id
$result = & $client -Action receipt -Id $jobId | ConvertFrom-Json
$result
```

| Result | Action | วิธีตรวจ |
|---|---|---|
| `REVISION_WRITTEN_REOPENED` | Check the revision path, hashes and verified handles. | ตรวจพาธไฟล์ใหม่ hash และ handle ที่เปิดกลับตรวจแล้ว |
| `PUBLISHED_RECEIPT_RECOVERED` | Publication verified from evidence. Keep the existing revision. | ยืนยันไฟล์จากหลักฐานได้แล้ว ใช้ revision เดิม |
| `HOLD` or missing result | Read the reason. Preserve evidence. An early lookup may precede completion. Never resubmit on uncertainty. | อ่านสาเหตุ เก็บหลักฐาน ถ้าตรวจเร็วเกินไปให้รอแล้วค้น ID เดิม ห้ามส่งซ้ำเมื่อยังไม่ทราบผล |

For either confirmed result, compare `revision_sha256` with the file on disk and `source_sha256` with the plan. Inspect the resulting drawing before use. Receipt recovery does not certify sheets or plots.

เมื่อยืนยันผลได้แล้ว ให้เทียบ hash ของ revision กับไฟล์จริงและ hash ต้นฉบับกับ Plan เปิดตรวจแบบก่อนใช้ ผลการกู้สถานะไม่ได้รับรองหน้ากระดาษหรือผลพล็อต
