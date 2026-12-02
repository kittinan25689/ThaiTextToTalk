using Microsoft.Data.Sqlite;

namespace ThaiTextToTalk;

internal sealed class TranslationCache(string path, int? engine)
{
    public string? Find(Dialogue dialogue)
    {
        if (!File.Exists(path)) return null;
        // Whitelisted schema identifiers; values are always SQL parameters.
        var (table, original, translated, language) = dialogue.Surface switch
        {
            "Talk" => ("talkmessages", "OriginalTalkMessage", "TranslatedTalkMessage", "OriginalTalkMessageLang"),
            "_BattleTalk" => ("battletalkmessages", "OriginalBattleTalkMessage", "TranslatedBattleTalkMessage", "OriginalBattleTalkMessageLang"),
            _ => throw new ArgumentException("Unknown dialogue surface")
        };
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly,
            Pooling = false, DefaultTimeout = 1
        }.ToString());
        db.Open();
        using var query = db.CreateCommand();
        query.CommandTimeout = 1;
        query.CommandText = $"""
            SELECT {translated} FROM {table}
            WHERE {original} = $text COLLATE BINARY
              AND COALESCE(SenderName, '') = $speaker COLLATE BINARY
              AND lower({language}) = $source
              AND lower(TranslationLang) IN ('th', 'th-th')
              AND ($engine IS NULL OR TranslationEngine = $engine)
              AND {translated} IS NOT NULL AND trim({translated}) <> ''
            ORDER BY UpdatedDate DESC, Id DESC LIMIT 1
            """;
        query.Parameters.AddWithValue("$text", dialogue.Original);
        query.Parameters.AddWithValue("$speaker", dialogue.Speaker);
        query.Parameters.AddWithValue("$source", dialogue.SourceLanguage);
        query.Parameters.AddWithValue("$engine", (object?)engine ?? DBNull.Value);
        var result = query.ExecuteScalar() as string;
        return result is not null && ThaiText.ContainsThai(result) ? result.Trim() : null;
    }
}
