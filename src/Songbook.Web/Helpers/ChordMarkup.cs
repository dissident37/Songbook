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

    // Аккорды, которые в английском и немецком тексте бывают обычными словами: «A day», «Am Fenster», «Ab heute»
    private static readonly Regex WordLikeRegex = new(@"^(?:[A-G]|[AE]m|Ab)$", RegexOptions.Compiled);

    // Латинские слова, кроме аккордов, ладов (xx0232) и подписей вроде «Intro: Am» или «135 BPM»
    private static readonly Regex LatinWordRegex =
        new($@"(?<![\p{{L}}#])(?!{Chord}(?![\p{{L}}\d#])|[xX]+(?!\p{{L}})|(?i:intro|outro|verse|strophe|chorus|refrain|bridge|solo|coda|ending|schluss|einleitung|zwischenspiel|interlude|pre|capo|kapo|key|tonart|tuning|bpm|barre|sus|maj|min|dim|aug|add)(?!\p{{L}}))[A-Za-zÀ-ÖØ-öø-ɏ]{{2,}}",
            RegexOptions.Compiled);

    private static readonly Regex CyrillicRegex = new(@"\p{IsCyrillic}", RegexOptions.Compiled);

    public static List<string> FindChordNames(string content) =>
        FindChords(content).Select(c => c.Name).Distinct(StringComparer.Ordinal).ToList();

    private static IEnumerable<(int Index, string Name)> FindChords(string content)
    {
        var lineStart = 0;
        foreach (var line in content.Split('\n'))
        {
            var chords = ChordRegex.Matches(line);
            var isText = IsLatinText(line, chords.Count(m => !IsBracketed(line, m)));

            foreach (Match m in chords)
            {
                if (!isText || IsBracketed(line, m) || !WordLikeRegex.IsMatch(m.Value))
                    yield return (lineStart + m.Index, m.Value);
            }

            lineStart += line.Length + 1;
        }
    }

    // Слов не меньше, чем аккордов, — это текст, а не строка аккордов. В русских строках латиница и есть аккорды
    private static bool IsLatinText(string line, int chordCount) =>
        chordCount > 0 && !CyrillicRegex.IsMatch(line) && LatinWordRegex.Matches(line).Count >= chordCount;

    // «[Am]» — всегда аккорд
    private static bool IsBracketed(string line, Match m)
    {
        var end = m.Index + m.Length;
        return m.Index > 0 && line[m.Index - 1] == '[' && end < line.Length && line[end] == ']';
    }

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

        foreach (var chord in FindChords(content))
        {
            if (chord.Index > last)
                sb.Append(HtmlEncoder.Default.Encode(content[last..chord.Index]));

            var name = HtmlEncoder.Default.Encode(chord.Name);
            sb.Append($"""<span class="chord" data-chord="{name}">{name}</span>""");
            last = chord.Index + chord.Name.Length;
        }

        if (last < content.Length)
            sb.Append(HtmlEncoder.Default.Encode(content[last..]));

        return sb.ToString();
    }
}
