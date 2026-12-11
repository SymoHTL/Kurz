using System.Globalization;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// X13: a hole's format writes what .NET's standard numeric format of the same letter and precision writes with the invariant culture
/// (issue 626, Q4, Q-G and Q-M), for each number type, every letter in either case, with a precision and without one, over the values a
/// xorshift sequence draws, the edges of each type and the ties of its rounding: a <c>double</c> and a <c>float</c> rounded from the
/// exact value with a tie to the even digit, a <c>decimal</c> and an integer with a tie away from zero, as .NET rounds them. Where the
/// two texts differ by design, the test names it: a <c>decimal</c> keeps the sign of a result whose digits are all zero (Q4-A, "Keep the
/// sign"), and a <c>G</c> with no precision writes the fewest digits that read back where the text of the runtime the test runs on does
/// not read back (knowledge/a-test-of-dotnets-own-text-breaks-on-a-runtime-patch.md).
/// </summary>
public sealed class FormatTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] FloatingFormats =
        ["F", "F0", "F1", "F2", "F5", "F17", "f3", "E", "E0", "E1", "E5", "E16", "E20", "e3", "G", "G0", "G1", "G2", "G5", "G15", "G17", "G20", "g4", "N", "N0", "N2", "n1", "P", "P0", "P2", "p1"];

    private static readonly string[] IntegerFormats =
        ["D", "D0", "D1", "D5", "D20", "d3", "X", "X1", "X8", "X17", "x", "x4", "E", "E0", "E3", "e2", "F", "F0", "F3", "G", "G0", "G1", "G3", "G10", "G20", "N", "N0", "N3", "P", "P0", "P1"];

    private static readonly string[] LongFloatingFormats = ["F99", "E99", "e99", "G99", "N99", "P99"];

    private static readonly string[] LongIntegerFormats = ["D99", "X99", "E99", "F99", "G99", "N99", "P99"];

    private IReadOnlyList<string> Run(string text, string name, params string[] grants)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), grants, toolchain.Runtime, true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, name));
        Assert.Equal((0, ""), (run.Code, run.Error));
        return run.Output;
    }

    /// <summary>The line of a value's holes: each format in its own hole, apart by <c>|</c>, which no text of a number holds.</summary>
    private static string Holes(IEnumerable<string> formats) => string.Join("|", formats.Select(f => "{v:" + f + "}"));

    /// <summary>
    /// A function <c>Show</c> of a <paramref name="type"/> read from the bits of a <paramref name="bitsType"/> through a raw read, as
    /// <c>FloatingTests</c> reads a value from its bits, that prints the value's holes.
    /// </summary>
    private static string ShowFromBits(string name, string type, string bitsType, IEnumerable<string> formats) => $$"""
        void {{name}}({{bitsType}} value) {
            mut {{bitsType}} held = value
            mut {{type}} v = 0
            raw {
                v = *Ptr<{{type}}>(&held)
            }

            print("{{Holes(formats)}}")
        }


        """;

    /// <summary>The cells of the lines the program printed that differ from the lines expected, by value and format, at most 20.</summary>
    private static void Holds<T>(IReadOnlyList<T> values, IReadOnlyList<string> formats, IReadOnlyList<string> output, int first, Func<T, string, string, bool> same, Func<T, string> name)
    {
        Assert.True(output.Count >= first + values.Count, $"{output.Count} lines printed, {first + values.Count} expected");
        Assert.NotEmpty(values);
        var wrong = new List<string>();
        for (var i = 0; i < values.Count; i++)
        {
            var cells = output[first + i].Split('|');
            Assert.True(cells.Length == formats.Count, $"{name(values[i])}: {cells.Length} cells, {formats.Count} formats: {output[first + i]}");
            for (var f = 0; f < formats.Count; f++)
            {
                if (!same(values[i], formats[f], cells[f]))
                {
                    wrong.Add($"{name(values[i])} :{formats[f]} gave {cells[f]}");
                }
            }
        }

        Assert.True(wrong.Count == 0, $"{wrong.Count} cells differ from .NET's text:\n" + string.Join("\n", wrong.Take(20)));
    }

    /// <summary>The bits of the values a xorshift sequence draws, as <c>FloatingTests</c> draws them.</summary>
    private static List<ulong> Drawn(int count, ulong mask)
    {
        var bits = new List<ulong>();
        var state = 88172645463325252UL;
        for (var round = 0; round < count; round++)
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            bits.Add(state & mask);
        }

        return bits;
    }

    /// <summary>
    /// A <c>G</c> with no precision writes the fewest digits that read back as the value (A4): .NET's text where it reads back, and
    /// where the runtime the test runs on writes digits that do not, digits that do, of which no fewer do.
    /// </summary>
    private static bool Shortest(string format) => format is "G" or "G0" or "g" or "g0";

    private static bool SameDouble(double value, string format, string shown) => SameDoubleText(value, format, shown, value.ToString(format, Invariant));

    /// <summary>As <see cref="SameDouble"/>, with the text .NET wrote given, as a runtime patch wrote it.</summary>
    private static bool SameDoubleText(double value, string format, string shown, string dotnet) =>
        dotnet == shown
        || (Shortest(format) && double.IsFinite(value) && double.Parse(dotnet, Invariant) != value && double.Parse(shown, Invariant) == value
            && Fewest(shown, p => double.Parse(value.ToString("G" + p, Invariant), Invariant) == value));

    private static bool SameFloat(float value, string format, string shown) => SameFloatText(value, format, shown, value.ToString(format, Invariant));

    /// <summary>As <see cref="SameFloat"/>, with the text .NET wrote given.</summary>
    private static bool SameFloatText(float value, string format, string shown, string dotnet) =>
        dotnet == shown
        || (Shortest(format) && float.IsFinite(value) && float.Parse(dotnet, Invariant) != value && float.Parse(shown, Invariant) == value
            && Fewest(shown, p => float.Parse(value.ToString("G" + p, Invariant), Invariant) == value));

    /// <summary>
    /// Whether no <c>G</c> precision smaller than the count of digits <paramref name="shown"/> writes, from its first digit that is not
    /// zero to its last one that is not, reads back as the value: the fewest digits that do.
    /// </summary>
    private static bool Fewest(string shown, Func<int, bool> readsBack)
    {
        var digits = shown.ToUpperInvariant().Split('E')[0].Where(char.IsAsciiDigit).SkipWhile(d => d == '0').Reverse().SkipWhile(d => d == '0').Count();
        return !Enumerable.Range(1, Math.Max(digits - 1, 0)).Any(readsBack);
    }

    [Fact]
    public void Where_dotnet_s_text_of_g_does_not_read_back_the_test_takes_the_fewest_digits_that_do_and_no_more()
    {
        // A4, X13: .NET 10.0.13 and 10.0.14 wrote 2^-958 and 2^-25 with `G` in 16 digits that read back as other values, where 10.0.15
        // writes the 17 that read back (knowledge/a-test-of-dotnets-own-text-breaks-on-a-runtime-patch.md): beside such a text the test
        // takes those 17 digits, and not the 18 of `G18`, which read back too; a `float` the same, with its text of one digit fewer than
        // its fewest standing for .NET's
        (double Value, string Old, string New)[] doubles =
        [
            (double.ScaleB(1, -958), "4.104536801298376E-289", "4.1045368012983762E-289"),
            (double.ScaleB(1, -25), "2.980232238769531E-08", "2.9802322387695312E-08"),
        ];
        foreach (var (value, old, @new) in doubles)
        {
            Assert.NotEqual(value, double.Parse(old, Invariant));
            Assert.True(SameDoubleText(value, "G", @new, old));
            Assert.False(SameDoubleText(value, "G", value.ToString("G18", Invariant), old));
        }

        var single = float.ScaleB(1, -25);
        var shortest = single.ToString("G", Invariant);
        var fewer = single.ToString("G" + (shortest.Split('E')[0].Count(char.IsAsciiDigit) - 1), Invariant);
        Assert.NotEqual(single, float.Parse(fewer, Invariant));
        Assert.True(SameFloatText(single, "G", shortest, fewer));
        Assert.False(SameFloatText(single, "G", single.ToString("G9", Invariant), fewer));
    }

    /// <summary>
    /// .NET's text of a <c>decimal</c>, with the sign of a negative value whose digits round to zero, which .NET drops and Kurz keeps, as
    /// a <c>double</c>'s format and a <c>decimal</c>'s own text keep it (the owner, 2026-11-29, issue 626, Q4-A, "Keep the sign").
    /// </summary>
    private static string DecimalText(decimal value, string format)
    {
        var text = value.ToString(format, Invariant);
        return decimal.IsNegative(value) && !text.StartsWith('-') ? "-" + text : text;
    }

    /// <summary>The bits of doubles to show: those of the ties of rounding, the edges, the powers of ten near one and their neighbours.</summary>
    private static List<ulong> DoubleEdges()
    {
        var listed = new List<double> { 0.5, 1.5, 2.5, 3.5, 9.5, 99.5, 999.5, 0.125, 0.375, 0.625, 0.875, 0.0625, 0.95, 0.995, 9.995, 1.005, 2.675, 0.045 };
        listed.AddRange(listed.Select(v => -v).ToList());
        listed.AddRange([1e15, 1e16, 1e17, 123456789012345678.0, 0.0001, 0.00001, 1234.5678, -0.000012345, 1.0 / 3.0, 2.0 / 3.0, 0.1, 0.2, 0.3, 1e21, 1e-7]);
        var bits = listed.Select(BitConverter.DoubleToUInt64Bits).ToList();
        for (var exponent = -30; exponent <= 30; exponent++)
        {
            var power = BitConverter.DoubleToUInt64Bits(double.Parse($"1E{exponent}", Invariant));
            bits.AddRange([power - 1, power, power + 1]);
        }

        bits.AddRange([0, 0x8000000000000000, 1, 0x000FFFFFFFFFFFFF, 0x0010000000000000, 0x7FEFFFFFFFFFFFFF, 0xFFEFFFFFFFFFFFFF, 0x7FF0000000000000, 0xFFF0000000000000, 0x7FF8000000000000, 0xFFF8000000000000]);
        return bits;
    }

    [Fact]
    public void A_double_with_a_format_writes_what_dotnet_writes()
    {
        var bits = Drawn(1000, ulong.MaxValue);
        bits.AddRange(DoubleEdges());
        var text = new StringBuilder(ShowFromBits("Show", "double", "ulong", FloatingFormats));
        foreach (var value in bits)
        {
            text.Append(Invariant, $"Show({value})\n");
        }

        var output = Run(text.ToString(), "double-formats", "raw");
        var values = bits.Select(BitConverter.UInt64BitsToDouble).ToList();
        Holds(values, FloatingFormats, output, 0, SameDouble, v => $"0x{BitConverter.DoubleToUInt64Bits(v):X16} ({v.ToString("R", Invariant)})");
    }

    [Fact]
    public void A_float_with_a_format_writes_what_dotnet_writes()
    {
        var bits = Drawn(1000, 0xFFFFFFFFUL);
        var listed = new List<float> { 0.5f, 1.5f, 2.5f, 9.5f, 0.125f, 0.375f, 1234.5678f, 0.1f, 16777216f, 16777217f, 3.4028235e38f, 1e-45f, 1.17549435e-38f };
        listed.AddRange(listed.Select(v => -v).ToList());
        bits.AddRange(listed.Select(v => (ulong)BitConverter.SingleToUInt32Bits(v)));
        bits.AddRange([0, 0x80000000, 0x7F800000, 0xFF800000, 0x7FC00000, 0xFFC00000]);
        var text = new StringBuilder(ShowFromBits("Show", "float", "uint", FloatingFormats));
        foreach (var value in bits)
        {
            text.Append(Invariant, $"Show({value})\n");
        }

        var output = Run(text.ToString(), "float-formats", "raw");
        var values = bits.Select(b => BitConverter.UInt32BitsToSingle((uint)b)).ToList();
        Holds(values, FloatingFormats, output, 0, SameFloat, v => $"0x{BitConverter.SingleToUInt32Bits(v):X8} ({v.ToString("R", Invariant)})");
    }

    [Fact]
    public void A_decimal_with_a_format_writes_what_dotnet_writes_and_keeps_the_sign_of_a_zero()
    {
        var random = new Random(626);
        var values = new List<decimal>();
        for (var i = 0; i < 1000; i++)
        {
            // every width of the 96-bit value, every scale and both signs
            var width = random.Next(1, 97);
            var low = width >= 32 ? random.Next() ^ (random.Next() << 1) : random.Next(1 << Math.Min(width, 30));
            var middle = width > 32 ? random.Next() ^ (random.Next() << 1) : 0;
            var high = width > 64 ? random.Next() ^ (random.Next() << 1) : 0;
            values.Add(new decimal(low, middle, high, random.Next(2) == 1, (byte)random.Next(29)));
        }

        values.AddRange([0m, 0.00m, 2.5m, 3.5m, 0.125m, 0.375m, 1.005m, 1234.5678m, 1.230m, 0.0000001m, 950m, 25m, 0.5m, 0.05m, 9.995m, decimal.MaxValue, 0.0000000000000000000000000001m, 7.9228162514264337593543950335m]);
        values.AddRange(values.Skip(1000).Select(v => -v).ToList());
        values.AddRange([new decimal(0, 0, 0, true, 2), -0.001m, -0.4m, -0.004m]);
        var text = new StringBuilder($$"""
            void Show(decimal v) {
                print("{{Holes(FloatingFormats)}}")
            }


            """);
        foreach (var value in values)
        {
            // a negative value as `-` before its literal, so that a negative zero keeps its sign
            text.Append(Invariant, $"Show({(decimal.IsNegative(value) ? "-" : "")}{Math.Abs(value).ToString(Invariant)}m)\n");
        }

        var output = Run(text.ToString(), "decimal-formats");
        Holds(values, FloatingFormats, output, 0, (v, f, shown) => DecimalText(v, f) == shown, v => (decimal.IsNegative(v) ? "-" : "") + Math.Abs(v).ToString(Invariant) + "m");
    }

    /// <summary>Each integer type: its name in Kurz and its value from the bits of a <c>ulong</c>, as the raw read of its bytes gives it.</summary>
    private static readonly (string Name, Func<ulong, IFormattable> Read)[] Integers =
    [
        ("sbyte", b => (sbyte)(byte)b), ("byte", b => (byte)b), ("short", b => (short)(ushort)b), ("ushort", b => (ushort)b),
        ("int", b => (int)(uint)b), ("uint", b => (uint)b), ("long", b => (long)b), ("ulong", b => b),
    ];

    [Fact]
    public void An_integer_of_each_type_with_a_format_writes_what_dotnet_writes()
    {
        var bits = Drawn(300, ulong.MaxValue);
        bits.AddRange([0, 1, ulong.MaxValue, 5, 15, 25, 35, 95, 125, 950, 1250, 999, 1234567, 9999999, 0x80, 0x7F, 0x8000, 0x7FFF, 0x80000000, 0x7FFFFFFF, 0x8000000000000000, 0x7FFFFFFFFFFFFFFF]);
        bits.AddRange(bits.Skip(300).Select(b => (ulong)-(long)b).ToList());
        var text = new StringBuilder();
        for (var t = 0; t < Integers.Length; t++)
        {
            text.Append(ShowFromBits($"Show{t}", Integers[t].Name, "ulong", IntegerFormats));
        }

        for (var t = 0; t < Integers.Length; t++)
        {
            foreach (var value in bits)
            {
                text.Append(Invariant, $"Show{t}({value})\n");
            }
        }

        var output = Run(text.ToString(), "integer-formats", "raw");
        for (var t = 0; t < Integers.Length; t++)
        {
            var (name, read) = Integers[t];
            Holds(bits, IntegerFormats, output, t * bits.Count, (b, f, shown) => read(b).ToString(f, Invariant) == shown, b => $"{name} {read(b).ToString(null, Invariant)}");
        }
    }

    [Fact]
    public void A_precision_of_99_writes_what_dotnet_writes()
    {
        var doubles = Drawn(40, ulong.MaxValue);
        doubles.AddRange([BitConverter.DoubleToUInt64Bits(0.1), 1, 0x7FEFFFFFFFFFFFFF, BitConverter.DoubleToUInt64Bits(-2.5), 0x8000000000000000]);
        var decimals = new List<decimal> { 0.1m, decimal.MaxValue, -0.0000000000000000000000000001m, 1.230m, -2.5m };
        var integers = new List<ulong> { 0, 7, ulong.MaxValue, 0x8000000000000000, 1234567 };
        var text = new StringBuilder(ShowFromBits("ShowDouble", "double", "ulong", LongFloatingFormats));
        text.Append(ShowFromBits("ShowLong", "long", "ulong", LongIntegerFormats));
        text.Append(ShowFromBits("ShowULong", "ulong", "ulong", LongIntegerFormats));
        text.Append($$"""
            void ShowDecimal(decimal v) {
                print("{{Holes(LongFloatingFormats)}}")
            }


            """);
        foreach (var value in doubles)
        {
            text.Append(Invariant, $"ShowDouble({value})\n");
        }

        foreach (var value in decimals)
        {
            text.Append(Invariant, $"ShowDecimal({(decimal.IsNegative(value) ? "-" : "")}{Math.Abs(value).ToString(Invariant)}m)\n");
        }

        foreach (var value in integers)
        {
            text.Append(Invariant, $"ShowLong({value})\n");
        }

        foreach (var value in integers)
        {
            text.Append(Invariant, $"ShowULong({value})\n");
        }

        var output = Run(text.ToString(), "long-formats", "raw");
        Holds(doubles.Select(BitConverter.UInt64BitsToDouble).ToList(), LongFloatingFormats, output, 0, SameDouble, v => v.ToString("R", Invariant));
        Holds(decimals, LongFloatingFormats, output, doubles.Count, (v, f, shown) => DecimalText(v, f) == shown, v => v.ToString(Invariant));
        Holds(integers, LongIntegerFormats, output, doubles.Count + decimals.Count, (b, f, shown) => ((long)b).ToString(f, Invariant) == shown, b => ((long)b).ToString(Invariant));
        Holds(integers, LongIntegerFormats, output, doubles.Count + decimals.Count + integers.Count, (b, f, shown) => b.ToString(f, Invariant) == shown, b => b.ToString(Invariant));
    }
}
