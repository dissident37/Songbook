using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Songbook.Web.Helpers;

/// <summary>Аппликатура из таблицы в тексте песни. Frets: от 6-й струны к 1-й, -1 — не звучит.</summary>
public sealed record ChordVoicing(int[] Frets, bool Barre, string Scope);

/// <summary>Поиск аккордов и авторских аппликатур в тексте песни.</summary>
public static class ChordMarkup
{
    // Am, F#m7, Asus2, C#5, Dmadd9, Em7b5, G/B, Asus2/F#
    private const string Chord =
        @"[A-G][#b]?(?:maj|min|m|dim|aug|sus|add|[#b](?=\d)|69|11|13|[245679]){0,5}(?:/[A-G][#b]?)?";

    private static readonly Regex ChordRegex =
        new($@"(?<![\p{{L}}#]){Chord}(?![\p{{L}}\d#])", RegexOptions.Compiled);

    // Строка таблицы: «Am7 в припеве    x02013  баррэ», лады от 10 — в скобках: «9(11)9xxx»
    private static readonly Regex VoicingRegex =
        new($@"^\s*(?<name>{Chord})(?<scope>\s[^|]*?)?\s{{2,}}(?<frets>(?:[xX]|\d|\(\d{{1,2}}\)){{6}})(?:\s+(?<note>.*))?$",
            RegexOptions.Compiled);

    private static readonly Regex FretRegex = new(@"[xX]|\d+(?=\))|\d", RegexOptions.Compiled);
    private static readonly Regex BarreRegex = new(@"барр|barr", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static List<string> FindChordNames(string content) =>
        ChordRegex.Matches(content).Select(m => m.Value).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Аппликатуры по имени аккорда в порядке таблицы. Scope — подпись варианта и строка над таблицей
    /// («Куплет — …»): по ним chords.js выбирает вариант для раздела песни.
    /// </summary>
    public static List<KeyValuePair<string, List<ChordVoicing>>> ParseVoicings(string content)
    {
        var result = new List<KeyValuePair<string, List<ChordVoicing>>>();
        var heading = "";

        foreach (var raw in content.Split('\n'))
        {
            var line = raw.TrimEnd();
            var m = VoicingRegex.Match(line);
            if (!m.Success)
            {
                heading = line.Trim();
                continue;
            }

            var frets = FretRegex.Matches(m.Groups["frets"].Value)
                .Select(f => f.Value is "x" or "X" ? -1 : int.Parse(f.Value))
                .ToArray();
            var voicing = new ChordVoicing(
                frets,
                BarreRegex.IsMatch(m.Groups["note"].Value),
                $"{m.Groups["scope"].Value.Trim()} {heading}".Trim());

            var name = m.Groups["name"].Value;
            var entry = result.Find(e => e.Key == name);
            if (entry.Key == null)
                result.Add(entry = new(name, new()));
            entry.Value.Add(voicing);
        }

        return result;
    }

    public static string Render(string content)
    {
        var sb = new StringBuilder();
        int last = 0;

        foreach (Match m in ChordRegex.Matches(content))
        {
            if (m.Index > last)
                sb.Append(HtmlEncoder.Default.Encode(content[last..m.Index]));

            var name = HtmlEncoder.Default.Encode(m.Value);
            sb.Append($"""<span class="chord" data-chord="{name}">{name}</span>""");
            last = m.Index + m.Length;
        }

        if (last < content.Length)
            sb.Append(HtmlEncoder.Default.Encode(content[last..]));

        return sb.ToString();
    }
}
