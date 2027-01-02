using System.Globalization;
using System.Text;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>Y20: how a snapshot's text is written: as a string literal, and as the lines in which two texts differ (proposed).</summary>
internal static class SnapshotText
{
    /// <summary>The lines shown around a change.</summary>
    private const int Context = 3;

    /// <summary>The most pairs of lines compared for the shortest difference; two texts with more between their common ends show every line there as changed.</summary>
    private const long Pairs = 4_000_000;

    /// <summary>The text as a string literal of one line (L7, L16), every character a terminal does not show, or that turns the direction of text, as its escape.</summary>
    public static string Literal(string text) => $"\"{Shown(text, quoted: true)}\"";

    /// <summary>The text of a string literal as the compiler reads it, null where it is no literal without a hole.</summary>
    public static string? Of(string literal)
    {
        var problems = new DiagnosticBag();
        var statements = Parser.Parse(SourceText.FromString("snapshot", "text = " + literal + "\n"), problems).Statements;
        return !problems.HasErrors && statements is [AssignOrDeclare { Value: StringLiteral { IsPlain: true } read }] ? string.Concat(read.Segments.OfType<TextSegment>().Select(s => s.Text)) : null;
    }

    private static string Shown(string text, bool quoted)
    {
        var shown = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            shown.Append(rune.Value switch
            {
                '\\' => "\\\\", // in a line too, so that an escape there is never text
                '"' or '{' when quoted => "\\" + rune,
                '\n' => "\\n",
                '\t' => "\\t",
                '\r' => "\\r",
                var c when Unshown(c) => c > 0xFFFF ? $"\\U{c:X8}" : $"\\u{c:X4}",
                _ => rune.ToString(),
            });
        }

        return shown.ToString();
    }

    /// <summary>
    /// Whether a terminal shows nothing of the character, or shows it as another: an unprinted one but U+0020 (<see cref="PinnedUnicode"/>), and
    /// those of other categories that Unicode lets a font leave out or that are blank: the combining joiner, the fillers of Hangul, the
    /// vowels of Khmer that are none, the selectors of a variation and the blank of Braille.
    /// </summary>
    private static bool Unshown(int c) =>
        (c != ' ' && PinnedUnicode.IsUnprinted(c))
        || c is 0x034F or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or (>= 0x180B and <= 0x180F) or 0x2800 or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFFA0 or (>= 0xE0100 and <= 0xE01EF);

    /// <summary>
    /// The lines in which <paramref name="now"/> differs from <paramref name="stored"/>, <c>-</c> before a stored one and <c>+</c> before a
    /// new one, with three around each change after a line that names the first by its number in the new text; every line of the new text
    /// where none is stored. A character a terminal does not show stands as its escape and a backslash as two, as in a literal, and spaces at a
    /// line's end as <c>·</c>, a dot there as its escape, so that no two lines that differ look alike for one of these.
    /// </summary>
    public static IEnumerable<string> Diff(string? stored, string now)
    {
        var after = now.Split('\n');
        if (stored is null)
        {
            return after.Select(l => Line('+', l));
        }

        var changes = Changes(stored.Split('\n'), after);
        var near = new bool[changes.Count];
        foreach (var i in Enumerable.Range(0, changes.Count).Where(i => changes[i].Mark != ' '))
        {
            for (var k = Math.Max(0, i - Context); k <= Math.Min(changes.Count - 1, i + Context); k++)
            {
                near[k] = true;
            }
        }

        return Enumerable.Range(0, changes.Count).Where(i => near[i]).SelectMany(i => i == 0 || !near[i - 1]
            ? new[] { string.Create(CultureInfo.InvariantCulture, $"@@ line {changes[i].Number} @@"), Line(changes[i].Mark, changes[i].Text) }
            : [Line(changes[i].Mark, changes[i].Text)]);
    }

    private static string Line(char mark, string text)
    {
        var kept = text.TrimEnd(' ');
        var dots = kept.Length - kept.TrimEnd('·').Length; // a dot of the text at the line's end is no space
        return $"{mark} {Shown(kept[..^dots], quoted: false)}{string.Concat(Enumerable.Repeat("\\u00B7", dots))}{new string('·', text.Length - kept.Length)}".TrimEnd(' ');
    }

    /// <summary>Every line of both texts in order, a kept one once, each with the number its place has in the new text.</summary>
    private static List<(char Mark, string Text, int Number)> Changes(string[] old, string[] now)
    {
        var start = 0;
        while (start < Math.Min(old.Length, now.Length) && old[start] == now[start])
        {
            start++;
        }

        var end = 0;
        while (end < Math.Min(old.Length, now.Length) - start && old[^(end + 1)] == now[^(end + 1)])
        {
            end++;
        }

        var (rows, columns) = (old.Length - start - end, now.Length - start - end);
        var common = (long)rows * columns <= Pairs ? new int[rows + 1, columns + 1] : null; // the longest common lines from each pair on
        for (var i = rows - 1; common is not null && i >= 0; i--)
        {
            for (var k = columns - 1; k >= 0; k--)
            {
                common[i, k] = old[start + i] == now[start + k] ? common[i + 1, k + 1] + 1 : Math.Max(common[i + 1, k], common[i, k + 1]);
            }
        }

        var changes = now.Take(start).Select((l, i) => (' ', l, i + 1)).ToList();
        for (var (i, k) = (0, 0); i < rows || k < columns;)
        {
            if (common is not null && i < rows && k < columns && old[start + i] == now[start + k])
            {
                changes.Add((' ', now[start + k], start + k + 1));
                i++;
                k++;
            }
            else if (i < rows && (k == columns || common is null || common[i + 1, k] >= common[i, k + 1]))
            {
                changes.Add(('-', old[start + i], start + k + 1));
                i++;
            }
            else
            {
                changes.Add(('+', now[start + k], start + k + 1));
                k++;
            }
        }

        changes.AddRange(now.Skip(now.Length - end).Select((l, i) => (' ', l, now.Length - end + i + 1)));
        return changes;
    }
}
