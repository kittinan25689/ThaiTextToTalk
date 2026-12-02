# ThaiTextToTalk — v0.3.0 prototype

ปลั๊กอิน Dalamud สำหรับ FFXIV ที่อ่านข้อความแปลไทยจากฐานข้อมูล Echoglossian และส่งไปสร้างเสียงด้วย Azure Speech โดยไม่ต้องติดตั้ง TextToTalk ตัวเดิม ไม่แก้ไขไฟล์ของเกมหรือฐานข้อมูลของ Echoglossian

**สถานะ:** v0.2.1 ผ่าน CI; v0.3 เพิ่ม Clipboard และ Hybrid (ยังต้องผ่าน CI และทดสอบในเกม).

## ติดตั้งผ่าน Dalamud

เมื่อ GitHub Actions เผยแพร่เวอร์ชันแรกสำเร็จ ให้เปิด `/xlsettings` > Experimental > Custom Plugin Repositories แล้วเพิ่ม:

```text
https://raw.githubusercontent.com/kittinan25689/ThaiTextToTalk/refs/heads/main/pluginmaster.json
```

กด + และ Save and Close จากนั้นเปิด `/xlplugins` ค้นหา ThaiTextToTalk และกด Install ต้องติดตั้ง Echoglossian เลือกภาษาไทย และเปิดหน้าต่างตั้งค่าด้วย /thaittt จากนั้นเลือก Windows หรือ Azure แล้วกด Test Thai voice และ Enable automatic speech. Windows ต้องมีเสียงภาษาไทยที่ SAPI มองเห็น (Windows Settings > Time & language > Speech > Manage voices > Add voices; เสียง Narrator/OneCore บางตัวไม่ปรากฏใน SAPI) ไม่จำเป็นต้องใช้ API key; หาก Detect voices ไม่พบ ให้ใช้ Azure. Azure key กรอกในเกมได้ (เก็บด้วย Windows DPAPI); ไม่ต้องใช้ PowerShell. เลือกเสียง ปรับ Volume / Speed และ Save ได้ในหน้าต่าง.

### การออกเวอร์ชันใหม่

แก้ `Version` ใน csproj และ `AssemblyVersion` ใน manifest ให้ตรงกันและมากกว่าเวอร์ชันที่เผยแพร่ แล้ว push เข้า main. CI จะ build, ทดสอบ และเผยแพร่ ZIP ไปยัง GitHub Releases ตาม tag เวอร์ชัน พร้อมอัปเดต pluginmaster.json หลังตรวจสอบ asset แล้วเท่านั้น. Pull requests จะ build/test แต่ไม่เผยแพร่. เวอร์ชันเดิมไม่ถูกเขียนทับ และ release แรกเป็น prerelease เนื่องจากยังไม่ได้ทดสอบในเกม.

## Clipboard และ Hybrid Mode (v0.3)

1. เปิด Echoglossian เลือกภาษาไทย และติ๊ก Automatically copy the last translation to the Plugin Clipboard ใน Miscellaneous Options.
2. เปิด `/thaittt` เลือก Translation source: **Hybrid** (แนะนำ) หรือ **Clipboard** แล้วทดสอบเสียงและเปิด Enable automatic speech.
3. Hybrid ให้โอกาส clipboard ก่อน 700 ms แล้วค้นฐานข้อมูล หากคำแปลมาจากช่องทางใดช่องทางหนึ่งแล้ว จะอ่านเพียงครั้งเดียวต่อบรรทัดที่มองเห็น.
4. Database เป็นค่าเริ่มต้น ไม่อ่าน clipboard. Clipboard/Hybrid อ่านเฉพาะค่าที่เพิ่งเปลี่ยนขณะ Talk/BattleTalk แสดงอยู่ และต้องตรงกับชื่อผู้พูด ข้อความต้นฉบับ และภาษาเดิมของบรรทัดนั้น รวมทั้งเป้าหมายภาษาไทย. ไม่เขียนหรือเคลียร์ clipboard ไม่บันทึกข้อความที่อ่านมา. หากใช้ Azure เฉพาะคำแปลที่ผ่านเงื่อนไขจะถูกส่งไปยัง Azure.
5. ไม่รับประกันการรับทุกบรรทัด: Echoglossian v4 คัดลอกข้อมูลหลัง persistence สำเร็จเท่านั้น; cache hit หรือ runtime-only อาจไม่มีเหตุการณ์ clipboard. Clipboard format อาจเปลี่ยนตามรุ่น; ไม่ใช่ IPC และไม่สามารถยืนยันตัวผู้ส่งจาก clipboard ได้. Hybrid ใช้ SQLite เป็น fallback.
6. ดู Clipboard status ในหน้าต่างตั้งค่า. หากไม่พบ record ให้ลองบทสนทนาใหม่ขณะที่เปิดฟังก์ชันทั้งสองปลั๊กอิน และปิด Experimental IPC.

อ้างอิง [TalkMessage format](https://github.com/lokinmodar/Echoglossian/blob/v4-series/EFCoreSqlite/Models/TalkMessage.cs), [persistence clipboard](https://github.com/lokinmodar/Echoglossian/blob/v4-series/DBHelpers/DialoguePersistenceOperations.cs).

## การทำงาน

- ตรวจสอบบทสนทนา NPC ที่กำลังแสดง (Talk และ _BattleTalk) บน framework thread ทุก 150 ms
- จับคู่ข้อความต้นฉบับ ชื่อผู้พูด ภาษาต้นฉบับ และภาษาเป้าหมาย `th` ใน `Echoglossian.db` แบบ read-only
- หากยังไม่มีคำแปล รอและตรวจซ้ำขณะบทสนทนายังปรากฏอยู่ สูงสุด 30 วินาที
- ส่งเฉพาะคำแปลที่มีตัวอักษรไทยไปยัง Azure Speech (ไม่ส่งชื่อ NPC/ข้อความต้นฉบับแยกต่างหาก)
- ยกเลิกเสียงและคำขอก่อนหน้าเมื่อบทสนทนาเปลี่ยน ไม่พูดซ้ำสำหรับข้อความเดิมที่ยังเปิดอยู่
- ปิดเป็นค่าเริ่มต้น ต้องเปิดเอง; ไม่มีการบันทึก API key ลงใน source code

## Build บน Windows

1. ติดตั้ง .NET 10 SDK และ XIVLauncher/Dalamud ที่มี API 15 ตรงกับ SDK ของโปรเจกต์
2. เปิดเกมหนึ่งครั้งเพื่อให้ Dalamud ดาวน์โหลดไฟล์ development dependencies; ถ้า SDK หาไฟล์ไม่พบ ให้ตั้งค่า `DALAMUD_HOME` ไปยังโฟลเดอร์ dev ของ Dalamud ที่มี Dalamud.dll ตามสภาพแวดล้อมของคุณ
3. เปิด PowerShell ในโฟลเดอร์โปรเจกต์:

```powershell
dotnet restore .\src\ThaiTextToTalk\ThaiTextToTalk.csproj
dotnet build .\src\ThaiTextToTalk\ThaiTextToTalk.csproj -c Release
Get-ChildItem .\src\ThaiTextToTalk\bin -Recurse -Filter ThaiTextToTalk.dll
```

4. สร้าง Azure Speech resource ที่รองรับเสียงภาษาไทย ดู region และ key จาก Azure portal ตั้ง environment variables เฉพาะเครื่อง (อย่านำ key ไป commit หรือส่งในแชท):

```powershell
# ใส่ค่าจริงของคุณแทนตัวอย่าง
[Environment]::SetEnvironmentVariable('THAITTT_AZURE_REGION', 'southeastasia', 'User')
[Environment]::SetEnvironmentVariable('THAITTT_AZURE_KEY', 'YOUR_KEY', 'User')
```

Region ต้องตรงกับ resource ของคุณ การใช้งาน Azure อาจมีค่าใช้จ่าย และข้อความบทสนทนาที่แปลจะถูกส่งไปยัง Azure เพื่อสังเคราะห์เสียง หากไม่ต้องการส่งข้อความไปยังบริการภายนอก อย่าเปิดปลั๊กอิน

5. ปิด/เปิด XIVLauncher และเกมใหม่เพื่อให้ process รับ environment variables (อาจต้อง sign out/in Windows หากไม่รับค่าที่เปลี่ยน) ใน Dalamud Settings > Experimental ตั้ง Dev Plugin Locations ไปยัง DLL ที่ build ได้ โดยเก็บ dependencies ที่ build มาด้วยในโฟลเดอร์เดียวกัน แล้วโหลด dev plugin
6. เปิด Echoglossian เลือกภาษาไทย เปิดการแปล Talk / BattleTalk เปิด overlay และตรวจสอบว่าใช้ฐานข้อมูลที่มีคำแปลจริง
7. ในเกมใช้ `/thaittt status` แล้ว `/thaittt test` เพื่อทดสอบเสียง จากนั้น `/thaittt on` เพื่อเริ่มอ่านบทสนทนา

## คำสั่ง

| Command | Action |
|---|---|
| `/thaittt on` | เปิดการอ่านอัตโนมัติ |
| `/thaittt off` | ปิดและหยุดเสียง |
| `/thaittt stop` | หยุดเสียงบรรทัดปัจจุบัน |
| `/thaittt test` | ทดลองเสียงด้วยข้อความตัวอย่าง |
| `/thaittt female` | Premwadee |
| `/thaittt male` | Niwat |
| `/thaittt achara` | Achara |
| `/thaittt status` | ตรวจสถานะ key/region, DB และเสียง |

หากไม่พบ DB ให้กำหนด `THAITTT_ECHO_DB` เป็น path เต็มไปยัง Echoglossian.db; ค่าเริ่มต้นค้นหาจากโฟลเดอร์ config ของปลั๊กอินที่อยู่ข้างกัน หากใช้หลาย translation engine ให้กำหนด `THAITTT_ECHO_ENGINE` เป็น ID ตัวเลขของ engine ที่ใช้ใน Echoglossian เพื่อป้องกันการเลือกคำแปลจาก engine อื่น; หากไม่กำหนดจะเลือกแถวที่อัปเดตล่าสุดจาก engine ใดก็ได้

## ข้อจำกัดที่ต้องทดสอบ

- Echoglossian v4-series สามารถแปลแบบ runtime-only dialogue context โดยไม่ persist คำแปลใหม่ โหมดนี้จะไม่สามารถรับได้จาก DB โดยตรง และอาจอ่านคำแปล cache เก่าหากเคยมีข้อความเดียวกัน
- การจับคู่ใช้ข้อความและชื่อแบบ exact match หากเกมแสดงข้อความแบบทยอยปรากฏ หรือการจัดรูปแบบ native ต่างจากข้อความในฐานข้อมูล อาจไม่พบคำแปล
- ต้องตรวจสอบ schema, native node IDs, dependency loading และความเข้ากันได้กับ Dalamud ในเกมจริง
- หากเปลี่ยนบรรทัดก่อนแปลหรือสร้างเสียงเสร็จ จะข้ามบรรทัดเก่าแทนการสะสมคิว; Talk ถูกให้ความสำคัญกว่า BattleTalk เมื่อเปิดพร้อมกัน
- ยังไม่รองรับการเลือกเสียงตามเพศ NPC โดยอัตโนมัติ, cutscene subtitles, การตรวจเสียงพากย์เดิม หรือ audio cache
- เกมมีข้อกำหนดเรื่องโปรแกรมเสริมของบุคคลที่สาม ผู้ใช้ควรพิจารณาความเสี่ยงก่อนใช้งาน

## IPC แบบทดลอง

เสนอให้ผู้พัฒนา Echoglossian เพิ่ม event IPC เมื่อคำแปลของบรรทัดปัจจุบันได้รับการยืนยันแล้ว (ทั้งจาก cache และ fresh/runtime-only translation) และ event clear เมื่อปิดหน้าต่างหรือเปลี่ยนบรรทัด ควรส่ง surface, line ID, original speaker, translated speaker, translated text, target language และสถานะ visibility; ThaiTextToTalk จะรับ event นี้แทน polling ฐานข้อมูลและตรวจ language, line ID, cancellation ก่อนสังเคราะห์เสียง

**เพิ่ม subscriber ฝั่ง ThaiTextToTalk แล้ว แต่ stock Echoglossian ยังไม่มี publisher ที่ยืนยันได้** ให้ปิด Experimental IPC ไว้ตามค่าเริ่มต้นและใช้ฐานข้อมูล. ดู [สัญญา IPC](docs/IPC.md).

## แหล่งอ้างอิง

- TextToTalk: https://github.com/karashiiro/TextToTalk (MIT; ใช้เป็นแนวทางการออกแบบ ไม่มีการนำ source code ส่วนใหญ่หรือ asset มาคัดลอก)
- Echoglossian: https://github.com/lokinmodar/Echoglossian/tree/v4-series
- Schema: https://github.com/lokinmodar/Echoglossian/blob/v4-series/EFCoreSqlite/Models/TalkMessage.cs และ BattleTalkMessage.cs ในโฟลเดอร์เดียวกัน
- Talk handler: https://github.com/lokinmodar/Echoglossian/blob/v4-series/NativeUI/AddonHandlers/Talk/TalkHandler.cs
- Thai overlay policy: https://github.com/lokinmodar/Echoglossian/blob/v4-series/UIOverlays/TextPresentation/LanguagePresentationPolicy.cs
- Azure REST: https://learn.microsoft.com/en-us/azure/ai-services/speech-service/rest-text-to-speech
- Azure voices: https://learn.microsoft.com/en-us/azure/ai-services/speech-service/language-support?tabs=tts

Echoglossian มีข้อความ license ไม่ตรงกันระหว่าง LICENSE.txt (CC BY 4.0) และ source headers/project metadata (CC BY-NC-ND 4.0) จึงไม่ได้นำโค้ดของ Echoglossian มาดัดแปลงหรือแจกจ่ายในโปรเจกต์นี้ ควรสอบถามเจ้าของก่อนเผยแพร่ fork ที่แก้ไข Echoglossian

## Tests

`python tests/test_cache_query.py` ทดสอบ SQL จริงจาก TranslationCache.cs บน SQLite จำลอง ไม่ใช่การทดสอบ C# หรือเกม
