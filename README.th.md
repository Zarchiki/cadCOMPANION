# cadCOMPANION คู่มือภาษาไทย

สนับสนุนโดยเพจ Facebook **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)**

## เปรียบเทียบฟีเจอร์

| ฟีเจอร์ | [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | [.NET](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) |
|---|---|---|
| เหมาะกับ | ใช้งาน Python และ .NET รุ่น RC ที่รวมไว้แล้ว | พัฒนาและทดสอบ .NET |
| เชื่อมต่อ AutoCAD | Live COM บนเดสก์ท็อป หรือคิว .NET | คิว .NET โดยไม่ต้องต่อ COM โดยตรง |
| แก้ DWG | แก้แบบที่เปิดอยู่ผ่าน COM หรือสร้าง revision ใหม่ผ่าน .NET | สร้าง revision ใหม่และเปิดตรวจ |
| ตรวจวัตถุและ Layer | แบบที่เปิดอยู่หรือสำเนาที่บันทึกแล้ว | สำเนาที่บันทึกแล้ว |
| แก้ Layer และ Freeze/Thaw ราย Viewport | ผ่าน COM หรือ .NET | รองรับในชุดพัฒนา |
| พล็อต PDF | Layout ที่เปิดอยู่ผ่าน COM หรือทดลองพล็อต A3 ผ่าน .NET | ทดลองพล็อต A3 ในชุดพัฒนา |
| อ่าน DXF ออฟไลน์ | มีเครื่องมือ Python | มีเครื่องมือ Python เช่นกัน |
| การติดตั้ง Writer | แพ็กเกจ RC ผ่านการทดสอบโหลดอัตโนมัติบนเครื่องทดลอง | บิลด์แยกสำหรับทดสอบ |

**งาน .NET ใหม่ให้ใช้ [0.8.2 RC บน main](https://github.com/Zarchiki/cadCOMPANION/tree/main/dotnet)** ส่วน [branch dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet/dotnet/query-dev) เก็บชุดพัฒนา ใช้ Writer ครั้งละตัวกับ Client และคิวที่ตรงรุ่น ห้ามส่งงานเก่าซ้ำข้ามคิว

การทดสอบ PDF ผ่าน .NET บน AutoCAD 2026 ครอบคลุมแบบทดลอง A3 แนวนอนหนึ่ง Layout ที่ 1:1 ยังไม่ได้ยืนยันการพล็อตหลาย Layout หรือกระดาษขนาดอื่น

> **Using Codex for native DWG editing? Use [cadCompanion .NET](dotnet/README.md).** This `main` branch does not provide Live COM access from sandboxed Codex. Its offline DXF route is still available for read-only inspection.
>
> **ถ้าใช้ Codex แก้ไฟล์ DWG ใน AutoCAD ให้ใช้ [cadCompanion .NET](dotnet/README.md)** เพราะ `main` ต่อ Live COM ตรงจาก sandbox ของ Codex ไม่ได้ ส่วนการอ่าน DXF ออฟไลน์ยังใช้ได้

[English](README.md) · [วิธี build ตัวเสริม .NET](dotnet/README.md)

## เลือกวิธีเชื่อมต่อ

| วิธี | ใช้เมื่อ | ถ้าใช้ไม่ได้ |
|---|---|---|
| **1. Desktop MCP / Live COM** | ต้องอ่านหรือแก้ DWG และพล็อต Layout ใน AutoCAD ที่เปิดอยู่ ผ่านเครื่องมือที่ได้รับอนุญาตบน Windows Desktop เดียวกัน | ถ้า COM มองไม่เห็น AutoCAD ให้ใช้วิธี 2 สำหรับงานทดลองที่รองรับ ถ้าเป็นงานโครงการจริงให้ผู้ควบคุมตรวจผ่าน Desktop ที่ได้รับอนุญาต |
| **2. cadCompanion .NET** | ใช้ .NET สำหรับ Codex ที่ต่อ Live COM จาก sandbox ไม่ได้ ไม่ต้องลงทะเบียนไฟล์ และเซฟออกเป็น revision ใหม่ | ต้องเปิด AutoCAD และโหลดปลั๊กอินก่อน ใช้ 0.8.2 RC สำหรับพล็อต PDF A3 ผ่านคิว |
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

หากได้ `COM_NOT_VISIBLE_FROM_THIS_DESKTOP` แม้เห็น acad.exe อยู่ ให้ตรวจบริบท Desktop ของตัวเชื่อม หรือเปลี่ยนไปวิธี 2 สำหรับงานที่รองรับ หากได้ `DRAWING_MISMATCH` ให้หยุดและตรวจไฟล์ก่อน อย่าส่งงานไปช่องทางอื่นเพื่อข้ามการตรวจเป้าหมาย

<a id="dotnet-queue"></a>

## วิธี 2 ใช้ cadCompanion .NET

เหมาะกับ Codex ที่รันใน sandbox และต่อ Live COM โดยตรงไม่ได้ ให้ปลั๊กอินทำงานภายใน AutoCAD 2026 และรับงานผ่านคิวไฟล์ในเครื่อง ไม่ต้องลงทะเบียน DWG ล่วงหน้า ใช้คำสั่งแก้แบบที่รองรับและเซฟเป็น revision ใหม่ ไม่ทับต้นฉบับ ส่วน .NET บิลด์แยกจากรุ่นเสถียร 1.3.0 บน main

เปิด [คู่มือ cadCompanion .NET](dotnet/README.md) เพื่อดูวิธีบิลด์ โหลดปลั๊กอิน และส่งงาน AutoCAD ต้องเปิดอยู่ก่อน ไม่ต้องลดข้อกำหนดความปลอดภัยเพื่อเชื่อมต่อ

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

### ข้อควรทราบเมื่อใช้ Live COM จากสาขา main

- เครื่องมือบล็อกที่ต้องใช้พื้นที่เขียนแบบปกติจะหยุดเมื่อ Block Editor เปิดอยู่หรือตรวจสถานะไม่ได้ ไม่ปิดหรือเซฟการแก้บล็อกแทนผู้ใช้
- เครื่องมือที่พักกล่องโต้ตอบจะเก็บค่า `FILEDIA`, `CMDDIA`, `ATTDIA` และ `ATTREQ` ก่อนแก้ และอ่านค่าที่เปลี่ยนกลับมาตรวจหลังคืนค่า ถ้ายืนยันไม่ได้ ให้ตรวจค่ากับแบบหรือไฟล์ผลลัพธ์ก่อนสั่งซ้ำ เพราะงาน CAD อาจเกิดขึ้นแล้ว
