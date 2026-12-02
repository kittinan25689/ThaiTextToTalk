# Echoglossian Thai Voice — local integration kit

นี่คือชุดโค้ด TTS อิสระสำหรับรวมเข้ากับ Echoglossian ต้นฉบับบนเครื่องส่วนตัว ไม่ใช่ Fork หรือ Release ที่เผยแพร่แล้ว และยังไม่ได้ compile รวมกับ upstream

ทดสอบ anchor กับ upstream branch v4-series commit `a2ac7b3bf248a8397fd3bb9d09a978b7b3a200e1`. สคริปต์จะหยุดหากโครงสร้าง upstream ไม่ตรงกัน ไม่แก้ LICENSE และไม่ push/upload/release

## ขั้นตอนสำหรับนักพัฒนา (Windows)

ติดตั้ง Git, Python 3 และ .NET 10 SDK พร้อม Dalamud API 15 development assemblies ก่อน จากนั้นใน PowerShell:

```powershell
git clone --branch v4-series https://github.com/lokinmodar/Echoglossian.git Echoglossian-local
git -C Echoglossian-local checkout a2ac7b3bf248a8397fd3bb9d09a978b7b3a200e1
git -C Echoglossian-local submodule update --init --recursive
git clone --branch echoglossian-integration https://github.com/kittinan25689/ThaiTextToTalk.git ThaiTextToTalk-integration
python ThaiTextToTalk-integration/integration/echoglossian/apply.py Echoglossian-local
dotnet build Echoglossian-local/Echoglossian.csproj -c Release
```

หาก build ผ่าน ให้ปิด Echoglossian ปกติกับ ThaiTextToTalk เดิมก่อน แล้วโหลด DLL ที่ build ผ่าน Dev Plugin Locations ใน Dalamud (ไม่ใช้พร้อมปลั๊กอินที่มี InternalName เดียวกัน). ใช้ /eglotts เปิด Settings, เลือก Windows (ต้องมี Thai SAPI voice) หรือ Azure (ต้องมี key/region), Test Thai voice, Enable Thai speech. ตั้ง Echoglossian ให้แปลภาษาไทยและเปิด Talk/BattleTalk.

ระบบ hook ใน PublishOverlay และ request/clear lifecycle ของ Talk/BattleTalk รับคำแปลที่ยืนยันแล้วโดยตรง ไม่อ่าน Clipboard หรือ SQLite. เริ่มปิดไว้และไม่ส่งข้อความออกนอกเครื่องเว้นแต่เลือก Azure. มีการยกเลิกเสียงและ dedup ตาม request id. ยังต้องทดสอบ timing ของ lifecycle, package dependencies และเสียงจริงก่อนใช้งาน.

ข้อกำหนดสิทธิ์: LICENSE.txt ของ Echoglossian ระบุ CC BY 4.0 แต่ source headers และ csproj ระบุ CC BY-NC-ND 4.0. ไม่ควรเผยแพร่ fork ที่แก้ไขหรือ modified DLL จนกว่าจะยืนยันสิทธิ์กับเจ้าของ. ชุดนี้ประกอบด้วยโค้ด TTS ของโปรเจกต์ ThaiTextToTalk เองและสคริปต์แทรก hook สั้น ๆ ไม่ได้คัดลอก upstream repository.
