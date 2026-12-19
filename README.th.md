# cadCOMPANION .NET 0.8.2 RC

สนับสนุนโดยเพจ Facebook **[Based on True Scale](https://www.facebook.com/BasedOnTrueScale)**

[English](README.md) · [บิลด์และตรวจแพ็กเกจ](dotnet/README.md) · [ตัวอย่างคำสั่ง](dotnet/rc-0.8.2/README.md)

ใช้ Client และ Writer 0.8.2 RC คู่กันบน Windows เปิด AutoCAD 2026 แล้วตรวจสถานะจากโฟลเดอร์ Client ที่ติดตั้งไว้ รอ READY ก่อนส่งงาน

~~~powershell
pwsh -NoProfile -File .\DrawingR05.ps1 -Action status
~~~

ใช้คิว `RevisionV082` และโหลด Writer ครั้งละตัวเท่านั้น หากใบรับงานหายให้ตรวจ Job ID เดิม ห้ามส่งงานซ้ำข้ามคิว การพล็อตผ่าน GUI ทดสอบแล้วกับ A3 แนวนอนหนึ่ง Layout ที่ 1:1 ยังไม่ได้ยืนยันหลาย Layout หรือกระดาษขนาดอื่น

## เลือก branch

| ฟีเจอร์ | [main](https://github.com/Zarchiki/cadCOMPANION/tree/main) | [dotnet](https://github.com/Zarchiki/cadCOMPANION/tree/dotnet) |
|---|---|---|
| ระบบ | Python / Live COM | Native .NET 0.8.2 RC |
| การเชื่อมต่อ | เดสก์ท็อปที่เข้าถึง AutoCAD ได้ | PowerShell Client และ Writer หนึ่งตัวใน AutoCAD 2026 |
| แก้ DWG | ทำงานกับแบบที่เปิดอยู่ | แก้จากไฟล์ที่บันทึกแล้ว สร้าง revision ใหม่และเปิดตรวจ |
| ค้นหาวัตถุและ Layer | ตรวจแบบที่เปิดอยู่ | ตรวจสำเนาที่บันทึกแล้ว |
| แก้ Layer และ Freeze/Thaw ราย Viewport | ผ่าน Live COM | ผ่านคิว |
| พล็อต PDF | Layout ที่เปิดอยู่ผ่าน COM | ทดลองพล็อต A3 จากสำเนา Layout |
| ตรวจแบบออฟไลน์ | อ่าน DXF อย่างเดียว | ใช้ main สำหรับ DXF |
| กู้สถานะงาน | ตรวจแบบก่อนทำซ้ำ | ตรวจ Job ID เดิมและ hash ของไฟล์ที่สร้าง |
