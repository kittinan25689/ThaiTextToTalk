"""Exercise the actual SQL template against mock Echoglossian schemas."""
from pathlib import Path
import sqlite3
import tempfile
import unittest

SOURCE = Path(__file__).resolve().parents[1] / 'src/ThaiTextToTalk/TranslationCache.cs'
TEMPLATE = SOURCE.read_text(encoding='utf-8').split('query.CommandText = $"""', 1)[1].split('""";', 1)[0]

class CacheQueryTests(unittest.TestCase):
    def test_lookup_readonly(self):
        for table, base in [('talkmessages', 'Talk'), ('battletalkmessages', 'BattleTalk')]:
            with self.subTest(table=table), tempfile.TemporaryDirectory() as temp:
                path = Path(temp) / 'test.db'
                db = sqlite3.connect(path)
                original, translated, language = f'Original{base}Message', f'Translated{base}Message', f'Original{base}MessageLang'
                db.execute(f'CREATE TABLE {table}(Id INTEGER PRIMARY KEY, SenderName TEXT, {original} TEXT, {translated} TEXT, {language} TEXT, TranslationLang TEXT, TranslationEngine INTEGER, UpdatedDate TEXT)')
                db.executemany(f'INSERT INTO {table} VALUES (?,?,?,?,?,?,?,?)', [
                    (1, 'NPC', "Let's go!", 'ไปกันเถอะ', 'en', 'th', 1, '2026-01-01'),
                    (2, 'NPC', "Let's go!", 'ออกเดินทางกัน', 'en', 'th', 2, '2026-01-02'),
                    (3, 'NPC', "Let's go!", 'Wrong target', 'en', 'de', 1, '2026-01-03'),
                    (4, 'Other', "Let's go!", 'คนอื่น', 'en', 'th', 1, '2026-01-04'),
                    (5, 'NPC', "Let's go!", 'ผิดต้นฉบับ', 'ja', 'th', 1, '2026-01-05'),
                ])
                db.commit(); db.close()
                ro = sqlite3.connect(path.as_uri() + '?mode=ro', uri=True)
                query = TEMPLATE.format(table=table, original=original, translated=translated, language=language)
                params = dict(text="Let's go!", speaker='NPC', source='en', engine=None)
                self.assertEqual(ro.execute(query, params).fetchone()[0], 'ออกเดินทางกัน')
                self.assertEqual(ro.execute(query, dict(params, engine=1)).fetchone()[0], 'ไปกันเถอะ')
                self.assertIsNone(ro.execute(query, dict(params, text="' OR 1=1 --")).fetchone())
                self.assertIsNone(ro.execute(query, dict(params, speaker='Unknown')).fetchone())
                with self.assertRaises(sqlite3.OperationalError): ro.execute(f'DELETE FROM {table}')
                ro.close()

if __name__ == '__main__': unittest.main()
