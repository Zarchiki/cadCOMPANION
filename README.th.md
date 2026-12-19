# cadCOMPANION .NET

สนับสนุนโดยเพจ Facebook **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)**

[English](README.md) · [คู่มือชุดพัฒนา](dotnet/query-dev/README.md) · [เอกสารรุ่นก่อน](dotnet/README.md)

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
