using ThaiTextToTalk;

const string raw = "Id: 42, Sender: NPC, OriginalMsg: Hello, traveler!\r\nCome in., OriginalLang: en, OriginalSenderNameLang: en, TranslatedName: ตัวละคร, TranslMsg: สวัสดี, นักเดินทาง!\r\nเข้ามาสิ, TransLang: th, TranEngine: 1, CreatedAt: 1/1/2026, UpdatedAt: 1/1/2026";
var line = new Dialogue("Talk", "NPC", "Hello, traveler!\nCome in.", "en");
var parsed = ClipboardTranslation.Parse(raw) ?? throw new Exception("Valid clipboard format rejected");
void Check(bool condition, string reason) { if (!condition) throw new Exception(reason); }
Check(parsed.Matches(line), "Visible line not matched");
Check(parsed.Text == "สวัสดี, นักเดินทาง!\r\nเข้ามาสิ", "Incorrect translation extracted");
Check(parsed.Matches(line with { Surface = "_BattleTalk" }), "BattleTalk record format");
Check(!parsed.Matches(line with { Speaker = "Other" }), "Wrong speaker accepted");
Check(!parsed.Matches(line with { Original = "Different line" }), "Stale translation accepted");
Check(!parsed.Matches(line with { SourceLanguage = "ja" }), "Wrong source language accepted");
Check(ClipboardTranslation.Parse("ข้อความส่วนตัว") is null, "Unrelated clipboard accepted");
Check(ClipboardTranslation.Parse(raw.Replace("TransLang: th", "TransLang: en")) is null, "Wrong target accepted");
Check(ClipboardTranslation.Parse(raw.Replace("TransLang: th", "TransLang: th-TH")) is not null, "Thai locale rejected");
Check(ClipboardTranslation.Parse(raw.Replace("สวัสดี, นักเดินทาง!\r\nเข้ามาสิ", "Hello")) is null, "Non-Thai translation accepted");
Check(ClipboardTranslation.Parse(raw.Replace("TranslMsg: ", "TranslMsg: , TranslMsg: ")) is null, "Ambiguous fields accepted");
Check(ClipboardTranslation.Parse(raw.Replace("Sender: NPC, ", "")) is null, "Non-dialogue shape accepted");
Check(ClipboardTranslation.Parse(raw + new string('x', 33000)) is null, "Oversized record accepted");
Console.WriteLine("Clipboard parser and dialogue matching tests passed.");
