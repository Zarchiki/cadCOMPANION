# cadCompanion .NET

## เลือก branch ให้ตรงกับงาน

| Branch | Antigravity · Live COM | Codex · แก้ DWG ใน AutoCAD | Codex · DXF ออฟไลน์ | ฟีเจอร์หลัก |
|---|---|---|---|---|
| [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | ✅ | — ต่อ Live COM ตรงจาก sandbox ไม่ได้ | ✅ อ่านอย่างเดียว | อ่าน แก้แบบ และพล็อตผ่าน COM; ตรวจ DXF แยกแบบออฟไลน์ |
| [dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) | — ถ้าจะใช้ Live COM ให้ไป main | ✅ ทางที่ออกแบบไว้* | — ให้ใช้ main | ไม่ต้องลงทะเบียนไฟล์ เพิ่มเส้นปิดและเซฟเป็น DWG revision ใหม่ ยังไม่รองรับพล็อต |

\* สาขา dotnet บิลด์ผ่านแล้ว แต่ยังไม่ได้ยืนยันการเขียน DWG จริง ต้องเปิด AutoCAD และโหลดปลั๊กอินก่อน

**ใช้ Codex เพื่อแก้ DWG ใน AutoCAD ให้ใช้สาขานี้** โดยเฉพาะเมื่อ Codex รันใน sandbox และต่อ Live COM โดยตรงไม่ได้ ปลั๊กอินทำงานภายใน AutoCAD และรับงานผ่านคิวในเครื่อง

[วิธีบิลด์และใช้งาน cadCompanion .NET](dotnet/README.md) · [Live COM และ DXF ออฟไลน์](https://github.com/Zarchiki/cadCOMPANION/tree/main)

ไม่ต้องลงทะเบียน DWG ล่วงหน้า ให้ระบุไฟล์ที่เซฟและเปิดค้างไว้ ระบบบันทึกผลเป็นไฟล์ revision ใหม่ ไม่ทับต้นฉบับ โค้ดบิลด์ผ่านแล้ว ขอบเขตปัจจุบันคือเพิ่มเส้นปิดใน Model Space ยังไม่ได้ยืนยันการเขียน DWG หรือพล็อต PDF จริงในสาขานี้ ต้องเปิด AutoCAD และโหลดปลั๊กอินก่อน
