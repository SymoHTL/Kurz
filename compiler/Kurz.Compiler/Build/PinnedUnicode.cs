using System.Text;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;

namespace Kurz.Compiler.Build;

/// <summary>
/// What the version of Unicode that X3 pins (<see cref="CaseTables"/>) says of a character: a stored text and the name of its file (Y20) hold for
/// every machine and for the compiler written in Kurz, and .NET's own tables are of the version its release brought.
/// </summary>
internal static class PinnedUnicode
{
    private static readonly int[] Letters = RegexPattern.Categories("l", "nd");

    private static readonly int[] Unprinted = RegexPattern.Categories("cc", "cf", "zl", "zp", "zs", "co", "cn");

    /// <summary>Whether the character is a letter or a decimal digit of any script.</summary>
    public static bool IsLetterOrDigit(int c) => RegexPattern.In(Letters, c);

    /// <summary>Whether the character is a control, a format character, a separator or a space, U+0020 among them, of private use, or none that is assigned.</summary>
    public static bool IsUnprinted(int c) => RegexPattern.In(Unprinted, c);

    /// <summary>Whether two texts are one but for the case of their letters: character for character the same, or with the same full upper case.</summary>
    public static bool SameButCase(string a, string b)
    {
        var one = a.EnumerateRunes().ToList();
        var two = b.EnumerateRunes().ToList();
        return one.Count == two.Count && one.Zip(two).All(p => p.First == p.Second || Upper(p.First.Value) == Upper(p.Second.Value));
    }

    /// <summary>X3: the text in lower or in upper case, as the standard library's <c>UnicodeCase</c> gives it, the sigma at the end of a word among it.</summary>
    public static string Cased(string text, bool upper)
    {
        var runes = text.EnumerateRunes().Select(r => r.Value).ToList();
        var cased = new StringBuilder();
        for (var i = 0; i < runes.Count; i++)
        {
            var (first, second, third) = upper ? Upper(runes[i]) : runes[i] == Sigma ? (EndsWord(runes, i) ? 0x3C2 : 0x3C3, 0, 0) : Lower(runes[i]);
            foreach (var c in new[] { first, second, third }.Where((c, at) => at == 0 || c != 0))
            {
                cased.Append(new Rune(c).ToString());
            }
        }

        return cased.ToString();
    }

    private const int Sigma = 0x3A3;

    /// <summary>X3: whether the capital sigma at <paramref name="at"/> ends a word: a letter with a case stands before it and none behind it, what the rule skips left aside.</summary>
    private static bool EndsWord(List<int> runes, int at)
    {
        static bool IsCased(int? c) => c is { } found && RegexPattern.In(CaseTables.Cased, found);
        static bool Counts(int c) => !RegexPattern.In(CaseTables.CaseIgnorable, c);
        return IsCased(runes.Take(at).Where(Counts).Select(c => (int?)c).LastOrDefault()) && !IsCased(runes.Skip(at + 1).Where(Counts).Select(c => (int?)c).FirstOrDefault());
    }

    /// <summary>The full upper case of a character, as the standard library's <c>CaseMapped</c> reads it from the same table: up to three characters, 0 after the last.</summary>
    private static (int First, int Second, int Third) Upper(int c) =>
        c < 128 ? (c is >= 'a' and <= 'z' ? c - 32 : c, 0, 0) : Mapped(c, CaseTables.UpperIndex, CaseTables.UpperDeltas, CaseTables.UpperMultis);

    private static (int First, int Second, int Third) Lower(int c) =>
        c < 128 ? (c is >= 'A' and <= 'Z' ? c + 32 : c, 0, 0) : Mapped(c, CaseTables.LowerIndex, CaseTables.LowerDeltas, CaseTables.LowerMultis);

    private static (int First, int Second, int Third) Mapped(int c, int[] index, int[] deltas, int[] multis)
    {
        var delta = c < 0x20000 ? deltas[(32 * index[c >> 5]) + (c & 31)] : 0;
        if (delta != 32768)
        {
            return ((c & ~0xFFFF) | ((c + delta) & 0xFFFF), 0, 0);
        }

        var at = Enumerable.Range(0, multis.Length / 4).First(i => multis[4 * i] == c) * 4;
        return (multis[at + 1], multis[at + 2], multis[at + 3]);
    }
}
