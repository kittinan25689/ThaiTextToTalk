using System.Text.RegularExpressions;

namespace ThaiTextToTalk;

// Echoglossian v4 TalkMessage/BattleTalkMessage clipboard record format.
// Only accept records matching the actual visible game dialogue. Never speak
// arbitrary clipboard text, speaker names, metadata or a previous clipboard value.
internal sealed record ClipboardTranslation(string Speaker, string Original, string SourceLanguage, string Text)
{
    private static readonly Regex Format = new(
        @"\AId: [0-9]+, Sender: (?<speaker>.*?), OriginalMsg: (?<original>.*?), OriginalLang: (?<source>[a-zA-Z-]+), OriginalSenderNameLang: [a-zA-Z-]*, TranslatedName: .*?, TranslMsg: (?<text>.*?), TransLang: (?<target>th(?:-TH)?), TranEngine: [0-9]*, CreatedAt: .*?, UpdatedAt: [^\r\n]*\z",
        RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(30));

    internal static ClipboardTranslation? Parse(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 32000) return null;
        // Ambiguous embedded field delimiters are rejected rather than guessed.
        foreach (var marker in new[] { ", Sender: ", ", OriginalMsg: ", ", OriginalLang: ", ", OriginalSenderNameLang: ", ", TranslatedName: ", ", TranslMsg: ", ", TransLang: ", ", TranEngine: ", ", CreatedAt: ", ", UpdatedAt: " })
        {
            var first = raw.IndexOf(marker, StringComparison.Ordinal);
            if (first < 0 || raw.IndexOf(marker, first + marker.Length, StringComparison.Ordinal) >= 0) return null;
        }
        try
        {
            var match = Format.Match(raw);
            if (!match.Success) return null;
            var text = match.Groups["text"].Value.Trim();
            if (text.Length == 0 || text.Length > 8000 || !ThaiText.ContainsThai(text)) return null;
            return new(match.Groups["speaker"].Value, match.Groups["original"].Value,
                match.Groups["source"].Value.ToLowerInvariant(), text);
        }
        catch (RegexMatchTimeoutException) { return null; }
    }

    internal bool Matches(Dialogue line) =>
        string.Equals(SourceLanguage, line.SourceLanguage, StringComparison.OrdinalIgnoreCase) &&
        Normalize(Speaker) == Normalize(line.Speaker) &&
        Normalize(Original) == Normalize(line.Original);

    private static string Normalize(string text) => text.ReplaceLineEndings("\n").Trim();
}
