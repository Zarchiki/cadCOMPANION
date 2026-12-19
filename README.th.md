# cadCompanion .NET

[Writer และ Shell Client 0.8.1 RC](dotnet/rc-0.8.1/README.md) · คู่มือด้านล่างเป็นของ R06B รุ่นก่อน

## เลือก branch ให้ตรงกับงาน

| Branch | Antigravity · Live COM | Codex · แก้ DWG ใน AutoCAD | Codex · DXF ออฟไลน์ | ฟีเจอร์หลัก |
|---|---|---|---|---|
| [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | ✅ | — ต่อ Live COM ตรงจาก sandbox ไม่ได้ | ✅ อ่านอย่างเดียว | อ่าน แก้แบบ และพล็อตผ่าน COM; ตรวจ DXF แยกแบบออฟไลน์ |
| [dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) | — ถ้าจะใช้ Live COM ให้ไป main | ✅ ทดสอบการเขียนแล้ว* | — ให้ใช้ main | ไม่ต้องลงทะเบียนไฟล์ แก้แบบด้วยชุดคำสั่งที่รองรับ และเซฟเป็น DWG revision ใหม่ ยังไม่รองรับพล็อต |

\* ตัวเขียน R06B เซฟและเปิดตรวจ DWG ทดสอบได้ 2 ไฟล์ใน AutoCAD 2026 ไม่ได้ยืนยันทุกคำสั่ง ต้องเปิด AutoCAD และโหลดปลั๊กอินก่อน

**ใช้ Codex เพื่อแก้ DWG ใน AutoCAD ให้ใช้สาขานี้** โดยเฉพาะเมื่อ Codex รันใน sandbox และต่อ Live COM โดยตรงไม่ได้ ปลั๊กอินทำงานภายใน AutoCAD และรับงานผ่านคิวในเครื่อง

[วิธีบิลด์และใช้งาน cadCompanion .NET](dotnet/README.md) · [Live COM และ DXF ออฟไลน์](https://github.com/Zarchiki/cadCOMPANION/tree/main)

ไม่ต้องลงทะเบียน DWG ล่วงหน้า ให้ระบุไฟล์ DWG ที่บันทึกแล้ว ระบบแก้บนสำเนาภายในและบันทึกผลเป็น revision ใหม่ ไม่ทับต้นฉบับ รุ่นนี้ไม่ได้รองรับทุกคำสั่งของ Live COM และไม่เปิดพล็อต PDF อัตโนมัติ
