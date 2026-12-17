# cadCOMPANION คู่มือภาษาไทย

[English](README.md) · [วิธี build ตัวเสริม .NET](https://github.com/Zarchiki/cadCOMPANION/blob/feature/cadcompanion-dotnet-queue/dotnet-queue/README.md)

## เลือกวิธีเชื่อมต่อ

| วิธี | ใช้เมื่อ | ถ้าใช้ไม่ได้ |
|---|---|---|
| **1. Desktop MCP / Live COM** | ต้องอ่านหรือแก้ DWG และพล็อต Layout ใน AutoCAD ที่เปิดอยู่ ผ่านเครื่องมือที่ได้รับอนุญาตบน Windows Desktop เดียวกัน | ถ้า COM มองไม่เห็น AutoCAD ให้ใช้วิธี 2 สำหรับงานทดลองที่รองรับ ถ้าเป็นงานโครงการจริงให้ผู้ควบคุมตรวจผ่าน Desktop ที่ได้รับอนุญาต |
| **2. cadCompanionDOTNET Queue R02** | Codex หรือแววติดต่อ COM ไม่ได้ แต่ผู้ควบคุมโหลด DLL ใน AutoCAD 2026 ได้ ใช้ทดลองอ่าน เขียนเส้นและวงกลม เปิด DWG กลับ และทดสอบพล็อต | ถ้า NETLOAD ถูกบล็อก ให้กลับไปวิธี 1 เมื่อเชื่อมต่อได้และยืนยันสำเนาแล้ว ห้ามปิดระบบความปลอดภัย |
| **ทางสำรอง อ่าน DXF ออฟไลน์** | ทั้งสองวิธีใช้ไม่ได้ หรือต้องการตรวจข้อมูลโดยไม่เปิด AutoCAD | ใช้ DXF สำเนาที่ได้รับอนุญาต งานเขียน DWG และพล็อตจริงยังคง HOLD |

**ก่อนเปลี่ยนวิธี** ตรวจสถานะคิว ใบรับงาน ไฟล์ที่เกิดขึ้น และ handle ของวัตถุเดิมก่อนเสมอ ห้ามส่งงานเขียนซ้ำโดยอัตโนมัติ หากระบบแจ้งว่า AutoCAD กำลังทำงาน ให้รอคำสั่งเดิมจบก่อน ห้ามให้สองตัวเขียนไฟล์เดียวกันพร้อมกัน

<a id="live-com"></a>

## วิธี 1 ใช้ Desktop MCP ผ่าน Live COM

ใช้ Windows และ Python สำหรับ Windows ติดตั้งจากราก repository ด้วย `python -m pip install .` แล้วใช้ `Get-Command cadcompanion, cadcompanion-codex` ดูพาธโปรแกรมจริง

ตัวอย่างสำหรับ Antigravity ให้รวมรายการนี้เข้ากับ `mcp_config.json` เดิม เปลี่ยนพาธให้ตรงกับเครื่องและใช้เมื่ออนุญาตให้เชื่อมต่อ Desktop อยู่แล้ว

```json
{
  "mcpServers": {
    "cadcompanion": {
      "command": "D:/venv/Scripts/cadcompanion.exe",
      "args": [],
      "env": {"PYTHONUTF8": "1"}
    }
  }
}
```

1. เปิดเฉพาะสำเนา DWG ที่ได้รับอนุญาต ตรวจไฟล์อ้างอิง หน่วยและ Layout
2. ให้ผู้ช่วยเรียก `connection_status` ด้วย `mode="quick"` และ `expected_full_path` เป็นพาธเต็มของสำเนา ตรวจว่าได้ `READY_TO_INSPECT` และ `target_verified=true` ผลนี้ยืนยันเป้าหมายสำหรับอ่านเท่านั้น
3. เมื่อได้รับอนุญาตให้เขียน ให้ตรวจผลทีละขั้น บันทึกเป็นไฟล์ใหม่ เปิดกลับ และตรวจ PDF จาก Layout จริง

หากได้ `COM_NOT_VISIBLE_FROM_THIS_DESKTOP` แม้เห็น acad.exe อยู่ ให้ตรวจบริบท Desktop ของตัวเชื่อม หรือเปลี่ยนไปวิธี 2 สำหรับงานทดลอง หากได้ `DRAWING_MISMATCH` ให้หยุดและตรวจไฟล์ก่อน อย่าส่งงานไปช่องทางอื่นเพื่อข้ามการตรวจเป้าหมาย

<a id="dotnet-queue"></a>

## วิธี 2 ใช้ .NET Queue ใน AutoCAD 2026

**สถานะทดลอง** R01 เขียนและเปิด DWG กลับได้ แต่พล็อตติด `eNoMatchingMedia` ส่วน R02 พล็อต PDF จาก AutoCAD 2026 ได้สองรอบบนเครื่องทดลอง ตรวจขนาด A3 แนวนอนและมาตราส่วน 1:50 แล้ว ต้องทดสอบซ้ำบนเครื่องที่จะใช้จริง ผลนี้ครอบคลุมเฉพาะแบบทดสอบ คิว .NET อยู่ในสาขาทดลองแยกจาก `v1.3.0`

เตรียม Windows x64, PowerShell 7, .NET SDK พร้อมชุดอ้างอิงและ Runtime .NET 8, Python 3.11 ขึ้นไป และ pypdfium2 สำหรับตรวจ PDF ใช้ไดรฟ์ภายในเครื่องและโฟลเดอร์ที่อนุญาตเฉพาะผู้ร่วมงานที่เชื่อถือได้ ชื่อเจ้าของงานเป็นป้ายติดตาม ไม่ใช่การยืนยันตัวตน

เตรียม **สำเนาเปล่า** ที่เป็น Model Space หน่วยมิลลิเมตร INSUNITS=4 ไม่มีวัตถุใน Model ไม่มี Xref ใช้ระบบ CTB และมี BasedOnTrueScale.ctb ที่อนุมัติแล้วตรงกับไฟล์ที่ AutoCAD ใช้ ห้ามใช้ Master หรือแบบลูกค้า ตัวอย่างนี้ต้องแทนพาธให้ตรงกับเครื่องก่อนรัน

```powershell
git clone --branch feature/cadcompanion-dotnet-queue https://github.com/Zarchiki/cadCOMPANION.git
cd cadCOMPANION/dotnet-queue
$env:CC_QUEUE_ROOT = 'D:\CAD-Review\Queue01'
.\Build.ps1 -BlankCopy 'D:\CAD-Review\BlankCopy.dwg' -QueueRoot $env:CC_QUEUE_ROOT -PlotStyle 'D:\CAD-Review\BasedOnTrueScale.ctb' -AutoCadDir 'D:\Autodesk\AutoCAD 2026'
```

โฟลเดอร์คิวต้องเป็นพาธใหม่ภายนอก repository สคริปต์จะสร้างสำเนาทดลอง บันทึก hash ทดสอบคิว และแสดงพาธ DLL ของเครื่องนั้น เก็บโฟลเดอร์ build-local ไว้ในเครื่อง

1. ใช้ AutoCAD รอบทดลองที่ไม่มีแบบลูกค้าเปิดอยู่ เปิด `CC_QUEUE_TEST.dwg` ในโฟลเดอร์คิว คงแท็บ Model ไว้โดยไม่แก้ไข
2. พิมพ์ `NETLOAD` เลือก DLL ที่ build ได้ตามข้อกำหนดความปลอดภัยเดิม โหลดครั้งเดียวต่อโปรเซส AutoCAD หลังปิดโปรแกรมต้องโหลดใหม่
3. พิมพ์ `CCQ2STATUS` เพื่อตรวจสถานะ ใช้ `CCQ2STOP` หยุดรับคิว และ `CCQ2START` เริ่มใหม่ ห้ามโหลดหลายรุ่นพร้อมกัน
4. ให้ Codex และแววตั้ง `CC_QUEUE_ROOT` ตรงกันในแต่ละ shell แล้วเรียกคำสั่งจากโฟลเดอร์ dotnet-queue คิวจะทำงานเมื่อ AutoCAD ว่างและแท็บทดลองพร้อม

```powershell
$env:CC_QUEUE_ROOT = 'D:\CAD-Review\Queue01'
python Client.py status
python Client.py inspect --owner Waew --key probe01
python Client.py write --owner Codex --key line01 --lines '[[0,0,5000,0]]'
python Client.py write_plot --owner Codex --key cal01 --lines '[[0,0,10000,0],[0,0,0,6000]]' --circles '[[5000,3000,1000]]'
python Client.py verify --id <แทนด้วยรหัสงานที่ได้>
```

แต่ละงานเริ่มจากสำเนาเปล่า รับเส้น [x1,y1,x2,y2] และวงกลม [cx,cy,r] รวมสูงสุด 200 วัตถุในช่วง 0–10000 × 0–6000 มม. พล็อตทดสอบ A3 แนวนอน 1:50 ผ่าน DWG To PDF.pc3 โดยเปิดสำเนาผลลัพธ์อ่านอย่างเดียวชั่วคราว รุ่นนี้ยังไม่รองรับการแก้แบบโครงการทั่วไป

### ตรวจผลและกู้คืนเมื่อเกิดปัญหา

| สถานะ | สิ่งที่ทำต่อ |
|---|---|
| NO_HEARTBEAT หรือ STALE_OR_BUSY | ตรวจว่าโหลด DLL ถูกตัวและ AutoCAD ว่าง ตรวจ host.json กับประวัติ F2 |
| WAIT_TEST_TAB | เปิดแท็บสำเนาที่ลงทะเบียนไว้ |
| HOLD_DIRTY_COPY | หยุดตรวจว่ามีใครแก้แบบอยู่ ห้ามทับต้นฉบับ |
| NO_OP | งานเดิมมีอยู่แล้ว ใช้รหัสเดิมตรวจผล |
| HOLD_PLOT | ตรวจ DWG ใน jobs และสาเหตุใน receipts ก่อนพล็อตซ้ำ |
| EXECUTED_REVIEW_REQUIRED | ใช้ verify ตรวจ hash ผลเปิดกลับและ PDF แล้วตรวจภาพจริงด้วยตา |

หาก DWG บันทึกแล้วแต่ PDF ไม่ผ่าน ให้ตรวจเครื่องพล็อต ขนาดกระดาษ และ CTB หากต้องการพล็อตซ้ำเฉพาะงานล่าสุดที่เปิดกลับผ่านของเจ้าของคนเดียวกันในโปรเซสนี้ ใช้ `python Client.py replot_calibration --owner Codex --key plot02` แล้วตรวจรหัสงานต้นทาง ห้ามใช้เมื่อไม่แน่ใจว่างานล่าสุดตรงกับที่ต้องการ หลังปิด AutoCAD ข้อมูลอ้างอิงงานล่าสุดในหน่วยความจำจะหายไป

หากงานค้างใน claimed แต่ไม่มีใบรับ ให้ตรวจไฟล์ก่อน อย่าลบ .once หรือสั่งเขียนซ้ำ ตรวจ PDF ว่ามีเนื้อหา ขนาด A3 และระยะพิมพ์ถูกต้อง เช่น 10,000 มม. ที่ 1:50 ต้องวัดได้ 200 มม. สำหรับการทดลองเท่านั้น ห้ามใช้ผลนี้อนุมัติก่อสร้าง

<a id="offline-dxf"></a>

## ทางสำรองเมื่อต่อ AutoCAD ไม่ได้

ติดตั้งแพ็กเกจตามวิธี 1 แล้วตั้งค่า Codex ใน `config.toml` ให้ชี้โฟลเดอร์ที่มีเฉพาะ DXF สำเนาทดลอง

```toml
[mcp_servers.cadcompanion]
command = "D:/venv/Scripts/cadcompanion-codex.exe"
args = ["stdio"]

[mcp_servers.cadcompanion.env]
CADCOMPANION_DXF_ROOT = "D:/review-copies"
PYTHONUTF8 = "1"
```

เปิดไคลเอนต์ใหม่ ตรวจว่าเห็น `cad_read_dxf` แล้วลอง `{"action":"inspect","path":"plan.dxf"}` หรือใช้คำสั่งต่อไปนี้โดยตรง

```powershell
$env:CADCOMPANION_DXF_ROOT = 'D:\review-copies'
cadcompanion-codex status
cadcompanion-codex inspect plan.dxf
cadcompanion-codex query plan.dxf --layer A-DIM --entity-type DIMENSION
cadcompanion-codex audit plan.dxf
```

ตรวจค่า `result.passed` ของ audit และ hash ของไฟล์ด้วย หากไม่มี DXF ที่ถูกต้อง ให้ขอไฟล์ส่งออกจากผู้ควบคุม ไม่เปลี่ยนนามสกุล DWG เป็น DXF
