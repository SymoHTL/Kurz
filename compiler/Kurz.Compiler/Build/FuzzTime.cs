using System.Globalization;
using System.Text.RegularExpressions;

namespace Kurz.Compiler.Build;

/// <summary>Y26: the duration of <c>kurz test --fuzz</c>, the bound of each picked test with parameters, in the milliseconds the process of the test is given, and as the command line wrote it, which the help of a failure repeats.</summary>
public sealed partial record FuzzTime(long Milliseconds, string Written)
{
    private const long Most = 9_999_999_999; // what the runtime's `InputsStart` reads, some 115 days

    /// <summary>
    /// The duration <paramref name="written"/> names as a program writes one (A12): a count and a unit, and more of them after a space, <c>30s</c>,
    /// <c>5min</c>, <c>"1min 30s"</c>; null for any other word, for less than a millisecond and for more than the process takes (assumed: the
    /// reading of the build).
    /// </summary>
    public static FuzzTime? Of(string written)
    {
        ArgumentNullException.ThrowIfNull(written);
        decimal nanoseconds = 0;
        foreach (var piece in written.Split(' '))
        {
            if (Piece().Match(piece) is not { Success: true } match || TestRunner.UnitOf(match.Groups[2].Value) is not { } unit)
            {
                return null;
            }

            var count = decimal.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if (count > Most * 1_000_000m / unit)
            {
                return null;
            }

            nanoseconds += count * unit;
        }

        return decimal.Ceiling(nanoseconds / 1_000_000) is var milliseconds && nanoseconds >= 1_000_000 && milliseconds <= Most ? new FuzzTime((long)milliseconds, written) : null;
    }

    [GeneratedRegex(@"^([0-9]{1,16})([a-z]+)\z")]
    private static partial Regex Piece();
}
