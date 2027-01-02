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

    /// <summary>The full upper case of a character, as the standard library's <c>CaseMapped</c> reads it from the same table: up to three characters, 0 after the last.</summary>
    private static (int First, int Second, int Third) Upper(int c)
    {
        if (c < 128)
        {
            return (c is >= 'a' and <= 'z' ? c - 32 : c, 0, 0);
        }

        var delta = c < 0x20000 ? CaseTables.UpperDeltas[(32 * CaseTables.UpperIndex[c >> 5]) + (c & 31)] : 0;
        if (delta != 32768)
        {
            return ((c & ~0xFFFF) | ((c + delta) & 0xFFFF), 0, 0);
        }

        var multis = CaseTables.UpperMultis;
        var at = Enumerable.Range(0, multis.Length / 4).First(i => multis[4 * i] == c) * 4;
        return (multis[at + 1], multis[at + 2], multis[at + 3]);
    }
}
