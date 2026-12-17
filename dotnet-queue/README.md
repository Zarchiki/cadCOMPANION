# cadCompanionDOTNET Queue R02 · development

[Compare Live COM and the queue](../README.md#choose-a-connection) · [คู่มือภาษาไทย](../README.th.md)

The AutoCAD plug-in reads a local file queue during idle time. A single NETLOAD starts it for the current AutoCAD process. The Python client only submits structured jobs and reads receipts. No listener, automatic loading or raw AutoCAD commands are provided.

**คิวทดลอง R02** ปลั๊กอินอ่านคิวไฟล์ในเครื่องเมื่อ AutoCAD ว่าง ใช้ `NETLOAD` ครั้งเดียวต่อการเปิด AutoCAD แต่ละครั้ง ไคลเอนต์ Python ส่งงานตามรูปแบบที่กำหนดและอ่านใบรับงานเท่านั้น ไม่มีการเปิดพอร์ต โหลดอัตโนมัติ หรือรับคำสั่ง AutoCAD อิสระ

## Pilot results

**Evidence and limits.** The local R01 pilot read a blank model, wrote four lines and a circle, reopened the DWG and checked five handles. Plotting returned `eNoMatchingMedia`. R02 queries the installed driver for A3 media and checks the validated settings. The local R02 pilot produced two native AutoCAD 2026 PDFs. Both were checked for landscape A3 and 1:50 scale. Repeat calibration on the target workstation before relying on the build.

**สถานะทดลอง** R01 เขียนและเปิด DWG กลับได้ แต่พล็อตติด `eNoMatchingMedia` ส่วน R02 พล็อต PDF จาก AutoCAD 2026 ได้สองรอบบนเครื่องทดลอง ตรวจขนาด A3 แนวนอนและมาตราส่วน 1:50 แล้ว ต้องทดสอบซ้ำบนเครื่องที่จะใช้จริง ผลนี้ครอบคลุมเฉพาะแบบทดสอบ R02 เลือกกระดาษจากรายการของไดรเวอร์ การคอมไพล์ DLL และผลทดสอบคิวอย่างเดียวไม่ยืนยันคุณภาพแบบ

## Build from the branch

Use Windows x64, PowerShell 7, a .NET SDK with .NET 8 reference assemblies and runtime, AutoCAD 2026, and Python 3.11+ with pypdfium2 for PDF readback. Use a dedicated workspace on a local fixed drive. Restrict access to trusted operators and agents. Owner labels track jobs but do not authenticate users.

Prepare an approved disposable blank DWG in Model space with INSUNITS=4, no external references or model entities, and CTB plot styles. Use the same approved BasedOnTrueScale.ctb as the active AutoCAD plot-style search path. Keep the input copy unchanged. No DWG, CTB, DLL, job or workstation profile is distributed here.

**เตรียมเครื่องและแบบเปล่า**

ใช้ Windows x64, PowerShell 7, .NET SDK พร้อม reference assemblies และ runtime ของ .NET 8, AutoCAD 2026 และ Python 3.11+ พร้อม pypdfium2 สำหรับอ่าน PDF กลับ ใช้พื้นที่แยกบนไดรฟ์ภายในเครื่อง จำกัดการเข้าถึงเฉพาะผู้ใช้และเอเจนต์ที่ไว้ใจได้ ชื่อ owner มีไว้ติดตามงานเท่านั้น

เตรียมสำเนา DWG เปล่าที่อนุมัติให้ทดลอง เปิด Model ตั้ง `INSUNITS=4` ไม่มี Xref หรือวัตถุใน Model ใช้ระบบ CTB และไฟล์ `BasedOnTrueScale.ctb` ที่อนุมัติตรงกับไฟล์ในพาธค้นหาของ AutoCAD เก็บสำเนาต้นทางไว้ตามเดิม ที่นี่ไม่แจก DWG, CTB, DLL, งานคิว หรือโปรไฟล์เครื่อง

### Build the plug-in

Replace all paths first. QueueRoot must be new, outside the checkout, and shared with the local client. The script creates a test copy, pins hashes and paths at build time, runs queue tests and prints the DLL path and SHA-256. Keep build-local private. Run in a dedicated test session with no customer drawings open.

```powershell
git clone --branch feature/cadcompanion-dotnet-queue https://github.com/Zarchiki/cadCOMPANION.git
cd cadCOMPANION/dotnet-queue
$env:CC_QUEUE_ROOT = 'D:\CAD-Review\Queue01'
.\Build.ps1 -BlankCopy 'D:\CAD-Review\BlankCopy.dwg' -QueueRoot $env:CC_QUEUE_ROOT -PlotStyle 'D:\CAD-Review\BasedOnTrueScale.ctb' -AutoCadDir 'D:\Autodesk\AutoCAD 2026'
```

**สร้างปลั๊กอิน** แก้พาธตัวอย่างทั้งหมดก่อนรัน ใช้ `QueueRoot` ใหม่ที่อยู่นอกโฟลเดอร์ซอร์สและไคลเอนต์ในเครื่องเข้าถึงได้ สคริปต์สร้างสำเนาทดลอง บันทึกพาธและแฮชตอนสร้าง ทดสอบคิว แล้วแสดงพาธ DLL และ SHA-256 เก็บ `build-local` ไว้เป็นส่วนตัว ใช้เซสชันทดลองที่ไม่มีแบบลูกค้าเปิดอยู่

## Load and submit a test

1. Open `CC_QUEUE_TEST.dwg` inside the new root. Leave Model active and unmodified.
2. NETLOAD the printed DLL only if allowed by existing trust settings. Use `CCQ2STATUS` to check it. `CCQ2STOP` pauses processing and `CCQ2START` resumes. Do not load multiple builds together.
3. Set the same CC_QUEUE_ROOT in each client shell. Run the following from dotnet-queue. Replace the ID with the one returned for each request.

```powershell
python Client.py status
python Client.py inspect --owner Waew --key probe01
python Client.py write_plot --owner Codex --key test01 --lines '[[0,0,10000,0],[0,0,0,6000]]' --circles '[[5000,3000,1000]]'
python Client.py verify --id <returned-id>
```

**โหลดและส่งงานทดลอง**

1. เปิด `CC_QUEUE_TEST.dwg` จากโฟลเดอร์คิวใหม่ คงแท็บ Model ไว้โดยไม่แก้ไข
2. ใช้ `NETLOAD` โหลด DLL ตามพาธที่ได้เฉพาะเมื่อการตั้งค่าความปลอดภัยเดิมอนุญาต ตรวจด้วย `CCQ2STATUS` หยุดชั่วคราวด้วย `CCQ2STOP` และเริ่มต่อด้วย `CCQ2START` ห้ามโหลดหลายรุ่นพร้อมกัน
3. ตั้ง `CC_QUEUE_ROOT` ให้ตรงกันทุกไคลเอนต์ รันจาก `dotnet-queue` ตามตัวอย่าง และแทน `<returned-id>` ด้วยรหัสที่ได้จากแต่ละงานก่อนตรวจผล

### Calibration limits

Use `write` for DWG only. Each write starts from the blank copy. Lines are [x1,y1,x2,y2] and circles are [cx,cy,radius], all in mm. The permitted rectangle is 0–10000 × 0–6000 mm with at most 200 entities. Output uses layer 0. This is a calibration tool, not a project editor. Plotting temporarily opens the result read-only and uses DWG To PDF.pc3, A3 landscape, 1:50. Check the active tab after a failure.

**ขอบเขตการทดสอบ** ใช้ `write` หากต้องการเฉพาะ DWG ทุกงานเขียนเริ่มจากสำเนาเปล่า กำหนดเส้นด้วย `[x1,y1,x2,y2]` และวงกลมด้วย `[cx,cy,radius]` หน่วยมิลลิเมตร ภายในช่วง X 0–10000 และ Y 0–6000 รวมไม่เกิน 200 วัตถุบนเลเยอร์ 0 ใช้สอบเทียบเท่านั้น เมื่อพล็อต ระบบเปิดผลลัพธ์ชั่วคราวแบบอ่านอย่างเดียว ใช้ `DWG To PDF.pc3` กระดาษ A3 แนวนอน 1:50 ตรวจแท็บปัจจุบันก่อนส่งงานถัดไป

## Recovery

- Reusing the same owner, key and data is a no-op. Changing the payload for that key is rejected. Each owner should have a single submitting client. Never delete claims to retry.
- Read `host.json`, `receipts/<id>.json` and `jobs/<id>/`. A stale heartbeat or claimed request without a receipt requires manual reconciliation. A partial DWG may already exist.
- On `HOLD_PLOT`, verify the DWG before doing anything else. After checking the device, A3 media and CTB, use `python Client.py replot_calibration --owner Codex --key plot02` only if the intended DWG is that owner's latest verified write in this loaded host. Confirm the parent ID. This plots a fresh byte copy without redrawing. After an AutoCAD restart the in-memory parent is unavailable.
- Verification checks receipt hashes and native readback metadata. The optional PDF check requires A3, nonblank content and measurable vector lines at least 1250 mm long in model space. Inspect the actual PDF visually. Never issue these tests for construction.
- When the host is unavailable, see the [connection alternatives](../README.md#choose-a-connection). Unload by stopping the queue and exiting the dedicated test session normally. No registry or startup changes are required.

**กู้คืนเมื่อคิวหยุด**

- การส่ง owner, key และข้อมูลเดิมซ้ำไม่ทำงานเพิ่ม หากเปลี่ยนข้อมูลแต่ใช้ key เดิมระบบจะปฏิเสธ ใช้ไคลเอนต์ส่งงานเพียงตัวเดียวต่อ owner ห้ามลบรายการจองงานเพื่อลองใหม่
- ตรวจ `host.json`, `receipts/<id>.json` และ `jobs/<id>/` หากสัญญาณสถานะค้างหรือรับงานแล้วไม่มีใบรับ ให้ตรวจไฟล์ที่อาจสร้างค้างก่อน
- เมื่อพบ `HOLD_PLOT` ให้ตรวจ DWG ก่อน ตามด้วยอุปกรณ์ กระดาษ A3 และ CTB ใช้คำสั่ง `replot_calibration` ข้างต้นเฉพาะเมื่อยืนยันรหัสงานต้นทางว่าตรงกับงานเขียนล่าสุดของ owner ที่ตรวจผ่านในโฮสต์รอบนี้ ระบบพล็อตจากสำเนาใหม่โดยไม่วาดซ้ำ เมื่อปิดเปิด AutoCAD ใหม่จะไม่มีรหัสงานต้นทางในหน่วยความจำ
- ระบบตรวจแฮชในใบรับและข้อมูลการอ่านกลับจาก AutoCAD การตรวจ PDF ต้องได้ A3 มีเนื้อหาและมีเส้นเวกเตอร์ที่วัดได้ยาวอย่างน้อย 1250 มม. ใน Model เปิดดู PDF จริงทุกครั้ง ห้ามใช้แบบทดลองเพื่อก่อสร้าง
- หากโฮสต์ไม่พร้อม ให้ดู [ช่องทางอื่น](../README.md#choose-a-connection) เมื่อต้องการเลิกใช้ ให้หยุดคิวแล้วปิดเซสชันทดลองตามปกติ ไม่ต้องแก้ Registry หรือการเริ่มโปรแกรม
