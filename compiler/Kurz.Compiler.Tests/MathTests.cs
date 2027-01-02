using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// T43 to T45: the functions on a number type against .NET's where .NET computes the same one, and against numbers that <see cref="Exact"/>
/// calculates with integers of any size where it does not: every rounding of a <c>double</c> to digits, every table of <c>std/std.kz</c>'s
/// mathematics, and what each function that the library calculates gives for drawn numbers, which is less than one unit in the last place away.
/// </summary>
public sealed partial class MathTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly double[] Reals =
    [
        0.0, -0.0, 0.1, -0.1, 0.125, 0.25, 0.375, 0.5, -0.5, 0.49999999999999994, 1, -1, 1.5, -1.5, 2.5, -2.5, 2.675, 1.005, 1234.5678, -1234.5675, 4503599627370495.5,
        4503599627370497.5, 9007199254740991, 1e20, -1e300, double.MaxValue, double.MinValue, double.Epsilon, -double.Epsilon, double.PositiveInfinity, double.NegativeInfinity, double.NaN,
    ];

    private static readonly string[] Modes = ["ToEven", "AwayFromZero", "ToZero", "ToNegativeInfinity", "ToPositiveInfinity"];

    /// <summary>What the program prints, line by line, in a build of the kind.</summary>
    private List<string> Printed(string text, string name, bool testBuild, bool crashes = false)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, $"{name}-{testBuild}"));
        Assert.Equal((0, ""), (code, crashes ? "" : error)); // each crash writes a line of the log
        return [.. output];
    }

    private static string Bits(double x) => BitConverter.DoubleToUInt64Bits(x).ToString("x16", CultureInfo.InvariantCulture);

    private static string Bits(float x) => BitConverter.SingleToUInt32Bits(x).ToString("x8", CultureInfo.InvariantCulture);

    private static string Literal(double x) => $"double.FromBits(0x{BitConverter.DoubleToUInt64Bits(x):X16}UL)";

    /// <summary>T43: the compiler written in Kurz has the functions this one has, on the same types and with the same parameters.</summary>
    [Fact]
    public void Both_compilers_have_the_same_functions()
    {
        static string On(MathTypes types) => string.Concat(
            new[] { (MathTypes.WholeWithSign, "s"), (MathTypes.WholeWithout, "u"), (MathTypes.Real, "r"), (MathTypes.Tenths, "d") }.Where(t => types.HasFlag(t.Item1)).Select(t => t.Item2));
        var rows = File.ReadLines(Path.Combine(CorpusTests.Root, "compiler", "kz", "math.kz")).Where(l => l.StartsWith("    MathForm(", StringComparison.Ordinal)).Select(l => l.Trim().TrimEnd(','));
        Assert.Equal(MathFunction.All.Select(f => $"MathForm(\"{f.Name}\", \"{On(f.On)}\", \"{f.Parameters}\", \"{f.Result switch
        {
            MathResult.Count => "int",
            MathResult.Bool => "bool",
            _ => "",
        }}\")"), rows);
    }

    [Theory]
    [InlineData("sbyte", 8, true)]
    [InlineData("byte", 8, false)]
    [InlineData("short", 16, true)]
    [InlineData("ushort", 16, false)]
    [InlineData("int", 32, true)]
    [InlineData("uint", 32, false)]
    [InlineData("long", 64, true)]
    [InlineData("ulong", 64, false)]
    public void The_functions_of_whole_numbers_are_those_of_the_numbers_themselves(string type, int width, bool withSign)
    {
        // T43, T5: a release build, in which what leaves the type wraps, for each pair of numbers at the ends of the type and around the powers
        // of two in it; and a test build of the calls whose result the type holds, in which none may raise
        var all = BigInteger.One << width;
        var least = withSign ? -(all >> 1) : BigInteger.Zero;
        var most = withSign ? (all >> 1) - 1 : all - 1;
        BigInteger Wrapped(BigInteger x)
        {
            var low = ((x % all) + all) % all;
            return low > most ? low - all : low;
        }

        List<BigInteger> values = [.. new[] { least, least + 1, 0, 1, 2, 3, 6, 9, 10, 100, (most >> 1) + 1, most - 1, most }.Concat(withSign ? new BigInteger[] { -1, -2, -3, -12 } : []).Distinct()];
        string Written(BigInteger x) => x == long.MinValue ? "long.MinValue" : width == 64 && !withSign ? $"{x}UL" : $"{x}";
        int[] counts = [0, 1, 7, width - 1, width, width + 3, -1];
        BigInteger Word(BigInteger x) => ((x % all) + all) % all;
        BigInteger Turned(BigInteger x, int count)
        {
            var places = ((count % width) + width) % width;
            var word = Word(x);
            return Wrapped((word << places) | (word >> (width - places)));
        }

        var calls = new List<(string Call, BigInteger Result)>();
        foreach (var a in values)
        {
            var word = Word(a);
            var ones = Enumerable.Range(0, width).Count(k => !((word >> k) & 1).IsZero);
            var leading = Enumerable.Range(0, width).TakeWhile(k => ((word >> (width - 1 - k)) & 1).IsZero).Count();
            var trailing = Enumerable.Range(0, width).TakeWhile(k => ((word >> k) & 1).IsZero).Count();
            var x = Written(a);
            calls.AddRange([($"PopCount({x})", ones), ($"LeadingZeroCount({x})", leading), ($"TrailingZeroCount({x})", trailing)]);
            if (withSign)
            {
                calls.AddRange([($"Abs({x})", BigInteger.Abs(a)), ($"Sign({x})", a.Sign)]);
            }

            if (a.Sign >= 0)
            {
                calls.Add(($"Sqrt({x})", Exact.WholeRoot(a)));
            }

            foreach (var count in counts)
            {
                calls.AddRange([($"RotateLeft({x}, {count})", Turned(a, count)), ($"RotateRight({x}, {count})", Turned(a, -count))]);
                if (count >= 0)
                {
                    calls.Add(($"Pow({x}, {count})", BigInteger.Pow(a, count)));
                }
            }

            foreach (var b in values)
            {
                var y = Written(b);
                calls.AddRange([($"Min({x}, {y})", BigInteger.Min(a, b)), ($"Max({x}, {y})", BigInteger.Max(a, b)), ($"GreatestCommonDivisor({x}, {y})", BigInteger.GreatestCommonDivisor(a, b))]);
                if (a <= b)
                {
                    calls.Add(($"Clamp({Written(values[calls.Count % values.Count])}, {x}, {y})", BigInteger.Clamp(values[calls.Count % values.Count], a, b)));
                }
            }
        }

        foreach (var testBuild in new[] { false, true })
        {
            var held = testBuild ? calls.Where(c => c.Result >= least && c.Result <= most).ToList() : calls;
            Assert.True(held.Count > 500, $"{held.Count} calls");
            var output = Printed(string.Concat(held.Select(c => $"print({type}.{c.Call})\n")), $"math-whole-{type}", testBuild);
            Assert.Equal(held.Select(c => $"{c.Call} {Wrapped(c.Result)}"), held.Select((c, i) => $"{c.Call} {output[i]}"));
        }

        // what leaves the type raises `overflow` in the test build, whichever function it is
        var outside = calls.Where(c => c.Result < least || c.Result > most).GroupBy(c => c.Call[..c.Call.IndexOf('(')]).SelectMany(g => g.Take(12)).ToList();
        Assert.Equal(withSign ? ["Abs", "GreatestCommonDivisor", "Pow"] : ["Pow"], outside.Select(c => c.Call[..c.Call.IndexOf('(')]).Distinct().Order(StringComparer.Ordinal));
        var raised = Printed("void Say(RuntimeError e) {\n    print(e.Kind)\n}\n\n" + string.Concat(outside.Select(c => $"attempt {{\n    print({type}.{c.Call})\n}} else {{\n    Crashed c => Say(c.Reason)\n}}\n\n")),
            $"math-outside-{type}", true, crashes: true);
        Assert.Equal(outside.Select(c => $"{c.Call} Overflow"), outside.Select((c, i) => $"{c.Call} {raised[i]}"));
    }

    [Fact]
    public void A_number_with_a_point_has_dotnets_operations_and_its_ways_to_round()
    {
        // T43, T44: each operation of IEEE 754 and each way to a whole number, bit for bit but for the bits of a NaN
        var text = $$"""
            string Bits(double x) => double.IsNaN(x) ? "none" : "{x.Bits:x16}"
            string Bits(float x) => float.IsNaN(x) ? "none" : "{x.Bits:x8}"
            List<double> values = [{{string.Join(", ", Reals.Select(Literal))}}]
            for x in values {
                f = float(x)
                print("{Bits(double.Floor(x))} {Bits(double.Ceiling(x))} {Bits(double.Truncate(x))} {Bits(double.Round(x))} {Bits(double.Abs(x))} {Bits(double.Sqrt(x))}")
                print("{Bits(float.Floor(f))} {Bits(float.Ceiling(f))} {Bits(float.Truncate(f))} {Bits(float.Round(f))} {Bits(float.Abs(f))} {Bits(float.Sqrt(f))}")
                print("{double.IsNaN(x)} {double.IsInfinity(x)} {double.IsFinite(x)} {float.IsNaN(f)} {float.IsInfinity(f)} {float.IsFinite(f)}")
                {{string.Join("\n    ", Modes.Select(m => $$"""print("{Bits(double.Round(x, MidpointRounding.{{m}}))} {Bits(float.Round(f, MidpointRounding.{{m}}))}")"""))}}
                for y in values {
                    g = float(y)
                    print("{Bits(double.Min(x, y))} {Bits(double.Max(x, y))} {Bits(double.CopySign(x, y))} {Bits(double.FusedMultiplyAdd(x, y, 0.1))}")
                    print("{Bits(float.Min(f, g))} {Bits(float.Max(f, g))} {Bits(float.CopySign(f, g))} {Bits(float.FusedMultiplyAdd(f, g, 0.1f))}")
                }
            }

            """;
        string Told(double x) => double.IsNaN(x) ? "none" : Bits(x);
        string Single(float x) => float.IsNaN(x) ? "none" : Bits(x);
        string Answer(bool b) => b ? "true" : "false";
        var expected = new List<string>();
        foreach (var x in Reals)
        {
            var f = (float)x;
            expected.Add($"{Told(Math.Floor(x))} {Told(Math.Ceiling(x))} {Told(Math.Truncate(x))} {Told(Math.Round(x))} {Told(Math.Abs(x))} {Told(Math.Sqrt(x))}");
            expected.Add($"{Single(MathF.Floor(f))} {Single(MathF.Ceiling(f))} {Single(MathF.Truncate(f))} {Single(MathF.Round(f))} {Single(MathF.Abs(f))} {Single(MathF.Sqrt(f))}");
            expected.Add($"{Answer(double.IsNaN(x))} {Answer(double.IsInfinity(x))} {Answer(double.IsFinite(x))} {Answer(float.IsNaN(f))} {Answer(float.IsInfinity(f))} {Answer(float.IsFinite(f))}");
            expected.AddRange(Modes.Select(Enum.Parse<MidpointRounding>).Select(m => $"{Told(Math.Round(x, m))} {Single(MathF.Round(f, m))}"));
            foreach (var y in Reals)
            {
                var g = (float)y;
                expected.Add($"{Told(Math.Min(x, y))} {Told(Math.Max(x, y))} {Told(Math.CopySign(x, y))} {Told(Math.FusedMultiplyAdd(x, y, 0.1))}");
                expected.Add($"{Single(MathF.Min(f, g))} {Single(MathF.Max(f, g))} {Single(MathF.CopySign(f, g))} {Single(MathF.FusedMultiplyAdd(f, g, 0.1f))}");
            }
        }

        foreach (var testBuild in new[] { true, false })
        {
            Assert.Equal(expected, Printed(text, "math-real", testBuild));
        }
    }

    [Fact]
    public void A_double_is_rounded_to_digits_by_the_number_it_is()
    {
        // T44: the exact number times the power of ten, rounded as an integer, and the `double` nearest to that integer over the power
        var values = new List<double>(Reals.Where(double.IsFinite))
        {
            -0.049999999999999996, 0.049999999999999996, -0.49999999999999994, // next to a half from below, on both sides of 0
            9.100000000000005, -9.100000000000005, 9.007199254740993, // times 10 to the 15th a number of 54 bits, where one direction gives the `double` beside x
        };
        for (var k = 1UL; k <= 400; k++)
        {
            var bits = Mixed(k * 0x9E3779B97F4A7C15UL);
            values.Add(BitConverter.UInt64BitsToDouble((bits & 0x800FFFFFFFFFFFFFUL) | ((1013 + ((bits >> 52) & 0x7FF) % 40) << 52)));
            values.Add(((long)(bits % 200001) - 100000) / 1000.0); // three digits as a program writes them, one in ten next to a tie of two digits
            values.Add(((long)(bits % 20001) - 10000) / 32.0); // ties of four digits, and of fewer
            values.Add(((long)(bits >> 9) - (1L << 54)) / (k % 2 == 0 ? 1e15 : 1e14)); // up to 18 before the point, whose product with the power has 53 to 56 bits
        }

        int[] digits = [0, 1, 2, 3, 4, 7, 14, 15];
        int[] few = [0, 1, 3, 6]; // a `float` has at most 6
        var text = $$"""
            List<double> values = [{{string.Join(", ", values.Select(Literal))}}]
            for x in values {
                for digits in [{{string.Join(", ", digits)}}] {
                    print("{double.Round(x, digits).Bits:x16} {{string.Join(" ", Modes.Select(m => $$"""{double.Round(x, digits, MidpointRounding.{{m}}).Bits:x16}"""))}}")
                }

                f = float(x)
                for digits in [{{string.Join(", ", few)}}] {
                    print("{float.Round(f, digits).Bits:x8} {{string.Join(" ", Modes.Select(m => $$"""{float.Round(f, digits, MidpointRounding.{{m}}).Bits:x8}"""))}}")
                }
            }

            """;
        var expected = values.SelectMany(x => digits.Select(d => string.Join(" ", Modes.Prepend("ToEven").Select(m => Bits(Exact.Rounded(x, d, Enum.Parse<MidpointRounding>(m))))))
            .Concat(few.Select(d => string.Join(" ", Modes.Prepend("ToEven").Select(m => Bits(float.IsFinite((float)x) ? Exact.Rounded((float)x, d, Enum.Parse<MidpointRounding>(m)) : (float)x)))))).ToList();
        foreach (var testBuild in new[] { true, false })
        {
            Assert.Equal(expected, Printed(text, "math-digits", testBuild));
        }

        Assert.Equal(2.67, Exact.Rounded(2.675, 2, MidpointRounding.ToEven)); // the reference's number
    }

    [Fact]
    public void A_decimal_is_rounded_and_compared_as_dotnet_does_it()
    {
        // T43, T44: the scale of the result among them, which the text shows
        decimal[] values =
        [
            0m, 0.00m, 1m, -1m, 1.5m, 2.5m, -2.5m, 2.50m, 0.05m, 1.45m, -1.455m, 1.005m, 123456789.987654321m, 0.0000000000000000000000000001m, -0.0000000000000000000000000005m,
            7.9228162514264337593543950335m, 79228162514264337593543950335m, -79228162514264337593543950335m, 7922816251426433759354395033.5m,
        ];
        int[] digits = [0, 1, 2, 5, 27, 28];
        string Written(decimal m) => m.ToString(CultureInfo.InvariantCulture) + "m";
        var text = $$"""
            List<decimal> values = [{{string.Join(", ", values.Select(Written))}}]
            for x in values {
                print("{decimal.Floor(x)} {decimal.Ceiling(x)} {decimal.Truncate(x)} {decimal.Round(x)} {decimal.Abs(x)} {decimal.Sign(x)}")
                print("{{string.Join(" ", Modes.Select(m => $$"""{decimal.Round(x, MidpointRounding.{{m}})}"""))}}")
                for digits in [{{string.Join(", ", digits)}}] {
                    print("{decimal.Round(x, digits)} {{string.Join(" ", Modes.Select(m => $$"""{decimal.Round(x, digits, MidpointRounding.{{m}})}"""))}}")
                }

                for y in values {
                    print("{decimal.Min(x, y)} {decimal.Max(x, y)}")
                    if x <= y {
                        print(decimal.Clamp(0.5m, x, y))
                    }
                }
            }

            """;
        var expected = new List<string>();
        foreach (var x in values)
        {
            expected.Add(Invariant($"{decimal.Floor(x)} {decimal.Ceiling(x)} {decimal.Truncate(x)} {decimal.Round(x)} {Math.Abs(x)} {Math.Sign(x)}"));
            expected.Add(string.Join(" ", Modes.Select(m => decimal.Round(x, Enum.Parse<MidpointRounding>(m)).ToString(CultureInfo.InvariantCulture))));
            expected.AddRange(digits.Select(d => Invariant($"{decimal.Round(x, d)} ")
                + string.Join(" ", Modes.Select(m => decimal.Round(x, d, Enum.Parse<MidpointRounding>(m)).ToString(CultureInfo.InvariantCulture)))));
            foreach (var y in values)
            {
                expected.Add(Invariant($"{(x <= y ? x : y)} {(x >= y ? x : y)}")); // the first of two equal ones, 2.5 and 2.50 among them
                if (x <= y)
                {
                    expected.Add(Math.Clamp(0.5m, x, y).ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        foreach (var testBuild in new[] { true, false })
        {
            Assert.Equal(expected, Printed(text, "math-decimal", testBuild));
        }
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>The numbers of a table of std/std.kz, by the places its arms name; the last arm's place is the one after the arm above it.</summary>
    private static SortedDictionary<int, ulong> TableOf(string name)
    {
        var table = new SortedDictionary<int, ulong>();
        var lines = File.ReadLines(Path.Combine(CorpusTests.Root, "std", "std.kz")).SkipWhile(l => l != $"ulong {name}(int place) => match place {{").Skip(1).TakeWhile(l => l != "}");
        var last = -1;
        foreach (var line in lines)
        {
            var arm = Arm().Match(line);
            Assert.True(arm.Success, line);
            last = arm.Groups[1].Value == "else" ? last + 1 : int.Parse(arm.Groups[1].Value, CultureInfo.InvariantCulture);
            table.Add(last, ulong.Parse(arm.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return table;
    }

    [GeneratedRegex("^    ([0-9]+|else) => 0x([0-9A-F]{16})UL$")]
    private static partial Regex Arm();

    /// <summary>The two <c>double</c>s of an entry, each the nearest to what it stands for: the number, and what lacks in the first.</summary>
    private static void Holds(string what, BigInteger number, ulong head, ulong tail)
    {
        var first = Exact.Nearest(number);
        Assert.True((Bits(first), Bits(Exact.Nearest(number - Exact.Of(first)))) == (head.ToString("x16", CultureInfo.InvariantCulture), tail.ToString("x16", CultureInfo.InvariantCulture)),
            $"{what}: the table has {head:x16} {tail:x16}");
    }

    [Fact]
    public void Every_table_of_the_library_holds_the_numbers_its_comment_names()
    {
        var (heads, tails) = (TableOf("MathExpHeads"), TableOf("MathExpTails"));
        Assert.Equal(Enumerable.Range(0, 128), heads.Keys);
        Assert.Equal(128, tails.Count);
        foreach (var k in heads.Keys)
        {
            var power = Exact.Exp(Exact.Ln2 * k / 128);
            var head = Exact.Nearest(power);
            Assert.Equal(BitConverter.DoubleToUInt64Bits(head) - ((ulong)k << 45), heads[k]);
            Assert.Equal(BitConverter.DoubleToUInt64Bits(Exact.Nearest(Exact.Over(power - Exact.Of(head), power))), tails[k]);
        }

        var (inverses, logHeads, logTails) = (TableOf("MathLogInverses"), TableOf("MathLogHeads"), TableOf("MathLogTails"));
        Assert.Equal(Enumerable.Range(0, 128), inverses.Keys);
        Assert.Equal((128, 128), (logHeads.Count, logTails.Count));
        foreach (var k in inverses.Keys)
        {
            var inverse = Exact.Of(BitConverter.UInt64BitsToDouble(inverses[k]));
            Assert.True((inverse & ((Exact.One >> 9) - 1)).IsZero, $"the inverse of the place {k} is no multiple of 2 to the -9th");
            foreach (var end in new[] { k, k + 1 })
            {
                var number = Exact.Of(BitConverter.UInt64BitsToDouble(0x3FE68AAA00000000UL + ((ulong)end << 45)));
                Assert.True(BigInteger.Abs(Exact.Times(number, inverse) - Exact.One) < Exact.One / 128, $"the inverse of the place {k} is far from its interval's end {end}");
            }

            var logarithm = inverse == Exact.One ? BigInteger.Zero : -Exact.Ln(inverse);
            var step = Exact.One >> 42;
            var multiple = BigInteger.Divide(logarithm + (logarithm.Sign * step / 2), step) * step;
            Assert.Equal((Bits(Exact.Nearest(multiple)), Bits(Exact.Nearest(logarithm - multiple))), (logHeads[k].ToString("x16", CultureInfo.InvariantCulture), logTails[k].ToString("x16", CultureInfo.InvariantCulture)));
        }

        var (circle, circleTails) = (TableOf("MathCircleHeads"), TableOf("MathCircleTails"));
        Assert.Equal(Enumerable.Range(0, 128), circle.Keys);
        Assert.Equal(128, circleTails.Count);
        foreach (var k in circle.Keys)
        {
            if (k % 64 > 51)
            {
                Assert.Equal((0UL, 0UL), (circle[k], circleTails[k])); // past pi / 4, where no angle goes
                continue;
            }

            var (sine, cosine) = Exact.Circle(Exact.One * (k % 64) / 64);
            Holds($"the circle's place {k}", k < 64 ? sine : cosine, circle[k], circleTails[k]);
        }

        // the middle of one of the 16 intervals of an octave, from 2 to the power given on, the place counted from there
        static BigInteger Middle(int place, int power) => (Exact.One * (33 + (2 * (place % 16))) / 32 << 7) >> (7 - power - (place / 16));

        var (tangents, tangentTails) = (TableOf("MathTangents"), TableOf("MathTangentTails"));
        Assert.Equal(Enumerable.Range(0, 256), tangents.Keys);
        Assert.Equal(256, tangentTails.Count);
        foreach (var k in tangents.Keys)
        {
            var (sine, cosine) = Exact.Circle(Middle(k % 128, -7));
            Holds($"the tangent's place {k}", k < 128 ? Exact.Over(sine, cosine) : Exact.Over(cosine, sine), tangents[k], tangentTails[k]);
        }

        var (arcs, arcTails) = (TableOf("MathArcs"), TableOf("MathArcTails"));
        Assert.Equal(Enumerable.Range(0, 128), arcs.Keys);
        Assert.Equal(128, arcTails.Count);
        foreach (var k in arcs.Keys)
        {
            Holds($"the arc's place {k}", Exact.Atan(Middle((k + 64) % 128, -3)), arcs[k], arcTails[k]);
        }

        var words = TableOf("MathTwoOverPi");
        Assert.Equal(Enumerable.Range(0, words.Count), words.Keys);
        Assert.True(words.Count * 64 >= 1024 + 53 + 64, $"{words.Count} words of 2 over pi reach no further than the largest `double`"); // its last bit stands for 2 to the 971st
        foreach (var k in words.Keys)
        {
            Assert.Equal((ulong)((Exact.Over(Exact.One * 2, Exact.Pi) >> (Exact.Places - (64 * (k + 1)))) & ulong.MaxValue), words[k]);
        }
    }

    /// <summary>A word of which every bit follows from every bit of the seed, as the drawn numbers of the program below are made.</summary>
    private static ulong Mixed(ulong seed)
    {
        var first = (seed ^ (seed >> 30)) * 0xBF58476D1CE4E5B9UL;
        var second = (first ^ (first >> 27)) * 0x94D049BB133111EBUL;
        return second ^ (second >> 31);
    }

    /// <summary>What the library calculates: the function's name, the program's call of it on the drawn number, and its true result, null where it has none.</summary>
    private static readonly (string Name, string Call, Func<BigInteger, BigInteger?> True)[] Calculated =
    [
        ("Cbrt", "x", x => x.Sign * Exact.Exp(Exact.Ln(BigInteger.Abs(x)) / 3)),
        ("Hypot", "x, 1.0", x => Exact.Root(Exact.Times(x, x) + Exact.One)),
        ("Pow", "double.Abs(x), 2.5", x => Exact.Exp(Exact.Ln(BigInteger.Abs(x)) * 5 / 2)),
        ("Pow", "0.75, x", x => Exact.Exp(Exact.Times(Exact.Ln(Exact.Of(0.75)), x))),
        ("Exp", "x", x => Exact.Exp(x)),
        ("Exp2", "x", x => Exact.Exp(Exact.Times(x, Exact.Ln2))),
        ("Exp10", "x", x => Exact.Exp(Exact.Times(x, Exact.Ln10))),
        ("ExpM1", "x", x => Exact.Exp(x) - Exact.One),
        ("Log", "double.Abs(x)", x => Exact.Ln(BigInteger.Abs(x))),
        ("Log2", "double.Abs(x)", x => Exact.Over(Exact.Ln(BigInteger.Abs(x)), Exact.Ln2)),
        ("Log10", "double.Abs(x)", x => Exact.Over(Exact.Ln(BigInteger.Abs(x)), Exact.Ln10)),
        ("LogP1", "x", x => x <= -Exact.One ? null : Exact.Ln(Exact.One + x)),
        ("Sin", "x", x => Exact.Circle(x).Sine),
        ("Sin", "x * 1e300", null!),
        ("Cos", "x", x => Exact.Circle(x).Cosine),
        ("Tan", "x", x => Exact.Over(Exact.Circle(x).Sine, Exact.Circle(x).Cosine)),
        ("Asin", "x", x => BigInteger.Abs(x) > Exact.One ? null : ArcSine(x)),
        ("Acos", "x", x => BigInteger.Abs(x) > Exact.One ? null : (Exact.Pi / 2) - ArcSine(x)),
        ("Atan", "x", x => Exact.Atan(x)),
        ("Atan2", "x, -0.75", x => Exact.Atan(Exact.Over(x, Exact.Of(-0.75))) + (x.Sign * Exact.Pi)),
        ("Sinh", "x", x => (Exact.Exp(x) - Exact.Exp(-x)) / 2),
        ("Cosh", "x", x => (Exact.Exp(x) + Exact.Exp(-x)) / 2),
        ("Tanh", "x", x => Exact.Over(Exact.Exp(x) - Exact.Exp(-x), Exact.Exp(x) + Exact.Exp(-x))),
        ("Asinh", "x", x => x.Sign * Exact.Ln(BigInteger.Abs(x) + Exact.Root(Exact.Times(x, x) + Exact.One))),
        ("Acosh", "double.Abs(x)", x => BigInteger.Abs(x) < Exact.One ? null : Exact.Ln(BigInteger.Abs(x) + Exact.Root(Exact.Times(x, x) - Exact.One))),
        ("Atanh", "x", x => BigInteger.Abs(x) >= Exact.One ? null : Exact.Ln(Exact.Over(Exact.One + x, Exact.One - x)) / 2),
    ];

    private static BigInteger ArcSine(BigInteger x) => Exact.Atan(Exact.Over(x, Exact.Root(Exact.One - Exact.Times(x, x))));

    /// <summary>T45: the cosine of a number near 0 is the <c>double</c> nearest to it, 1 up to where half its square passes 2 to the -54th.</summary>
    [Fact]
    public void The_cosine_of_a_number_near_0_is_exactly_1_where_no_double_lies_nearer() =>
        Assert.Equal(["1", "1", "1", "1", "0.9999999999999999"], Printed("""
            for x in [0.0, 5e-324, 1e-9, -0.00000001, 0.000000011] {
                print(double.Cos(x))
            }

            """, "math-cosine", testBuild: true));

    [Fact]
    public void Each_function_the_library_calculates_is_less_than_one_unit_in_the_last_place_away()
    {
        // T45: 200 drawn numbers of either sign between 2 to the -20th and 2 to the 10th for each function, and what the program prints for them
        const int Count = 200;
        var text = $$"""
            ulong Mixed(ulong seed) {
                first = (seed ^ (seed >> 30)) *% 0xBF58476D1CE4E5B9UL
                second = (first ^ (first >> 27)) *% 0x94D049BB133111EBUL
                return second ^ (second >> 31)
            }

            for n in 1..{{Count}} {
                bits = Mixed(ulong(n) *% 0x9E3779B97F4A7C15UL)
                x = double.FromBits((bits & 0x800FFFFFFFFFFFFFUL) | ((1003UL + ((bits >> 52) & 0x7FFUL) % 30UL) << 52))
                {{string.Join("\n    ", Calculated.Select(c => $$"""print("{double.{{c.Name}}({{c.Call}}).Bits:x16} {float.{{c.Name}}({{Regex.Replace(c.Call, "([0-9]+(\\.[0-9]+)?(e300)?)", m => m.Value == "1e300" ? "1e30f" : m.Value + "f").Replace("x", "float(x)", StringComparison.Ordinal).Replace("double.Abs", "float.Abs", StringComparison.Ordinal)}}).Bits:x8}")"""))}}
            }

            """;
        var output = Printed(text, "math-library", testBuild: true);
        Assert.Equal(output, Printed(text, "math-library", testBuild: false));
        Assert.Equal(Count * Calculated.Length, output.Count);
        var wrong = new List<string>();
        for (var n = 1; n <= Count; n++)
        {
            var bits = Mixed((ulong)n * 0x9E3779B97F4A7C15UL);
            var x = BitConverter.UInt64BitsToDouble((bits & 0x800FFFFFFFFFFFFFUL) | ((1003 + ((bits >> 52) & 0x7FF) % 30) << 52));
            for (var k = 0; k < Calculated.Length; k++)
            {
                var (name, call, of) = Calculated[k];
                var line = output[((n - 1) * Calculated.Length) + k].Split(' ');
                var result = BitConverter.UInt64BitsToDouble(ulong.Parse(line[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                var single = BitConverter.UInt32BitsToSingle(uint.Parse(line[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                of ??= at => Exact.Circle(at).Sine;
                if (!Exact.Near(result, of(Exact.Of(call.EndsWith("e300", StringComparison.Ordinal) ? x * 1e300 : x))))
                {
                    wrong.Add(Invariant($"double.{name}({call}) at {x:R}: {result:R}"));
                }

                if (!Exact.Near(single, of(Exact.Of(call.EndsWith("e300", StringComparison.Ordinal) ? (float)x * 1e30f : (float)x))))
                {
                    wrong.Add(Invariant($"float.{name}({call}) at {(float)x:R}: {single:R}"));
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(20)));
    }

    /// <summary>
    /// Numbers as counts of 2 to the -<see cref="Places"/>th, in integers of any size: as many places that every <c>double</c> is one of them, and that
    /// the largest one, taken modulo pi, keeps more than a <c>double</c>'s.
    /// </summary>
    private static class Exact
    {
        internal const int Places = 1300;

        internal static readonly BigInteger One = BigInteger.One << Places;

        /// <summary>By 2 artanh(1/3), and pi by Machin's 16 arctan(1/5) - 4 arctan(1/239).</summary>
        internal static readonly BigInteger Ln2 = 2 * OfInverse(3, alternating: false);

        internal static readonly BigInteger Ln10 = Ln(10 * One);

        internal static readonly BigInteger Pi = (16 * OfInverse(5, alternating: true)) - (4 * OfInverse(239, alternating: true));

        /// <summary>1/n + 1/(3 n^3) + 1/(5 n^5) and so on, the signs in turn where <paramref name="alternating"/>.</summary>
        private static BigInteger OfInverse(int n, bool alternating)
        {
            var (sum, power) = (BigInteger.Zero, One / n);
            for (var k = 1; !power.IsZero; k += 2)
            {
                sum += alternating && k % 4 == 3 ? -(power / k) : power / k;
                power /= n * n;
            }

            return sum;
        }

        internal static BigInteger Of(double x)
        {
            var bits = BitConverter.DoubleToInt64Bits(x);
            var exponent = (int)((bits >> 52) & 0x7FF);
            var digits = new BigInteger((bits & 0xFFFFFFFFFFFFF) | (exponent == 0 ? 0 : 1L << 52)) << (Places - 1075 + Math.Max(exponent, 1));
            return bits < 0 ? -digits : digits;
        }

        internal static BigInteger Times(BigInteger a, BigInteger b) => (a * b) >> Places;

        internal static BigInteger Over(BigInteger a, BigInteger b) => (a << Places) / b;

        /// <summary>The largest whole number whose square is not above <paramref name="x"/>, by Newton's way from above.</summary>
        internal static BigInteger WholeRoot(BigInteger x)
        {
            if (x.IsZero)
            {
                return x;
            }

            var root = BigInteger.One << (int)((x.GetBitLength() + 1) / 2);
            while (true)
            {
                var nearer = (root + (x / root)) >> 1;
                if (nearer >= root)
                {
                    return root;
                }

                root = nearer;
            }
        }

        internal static BigInteger Root(BigInteger x) => WholeRoot(x << Places);

        /// <summary>By the power of two in it, and of what is left the series of a 2^20th, squared twenty times.</summary>
        internal static BigInteger Exp(BigInteger x)
        {
            var twos = (int)(x / Ln2);
            var rest = (x - (twos * Ln2)) >> 20;
            var (sum, term) = (One, One);
            for (var k = 1; !term.IsZero; k++)
            {
                term = Times(term, rest) / k;
                sum += term;
            }

            for (var k = 0; k < 20; k++)
            {
                sum = Times(sum, sum);
            }

            return twos >= 0 ? sum << twos : sum >> -twos;
        }

        /// <summary>By the power of two in it, and of what is left, 3/4 to 3/2, 2 artanh((m - 1) / (m + 1)).</summary>
        internal static BigInteger Ln(BigInteger x)
        {
            var twos = (int)x.GetBitLength() - Places;
            var left = twos >= 0 ? x >> twos : x << -twos;
            if (left < One * 3 / 4)
            {
                (left, twos) = (left * 2, twos - 1);
            }

            left = twos >= 0 ? Over(x, One << twos) : x << -twos;
            var ratio = Over(left - One, left + One);
            var square = Times(ratio, ratio);
            var (sum, power) = (BigInteger.Zero, ratio);
            for (var k = 1; BigInteger.Abs(power) > 1; k += 2)
            {
                sum += power / k;
                power = Times(power, square);
            }

            return (2 * sum) + (twos * Ln2);
        }

        internal static BigInteger Atan(BigInteger x)
        {
            if (x.Sign < 0)
            {
                return -Atan(-x);
            }

            if (x > One)
            {
                return (Pi / 2) - Atan(Over(One, x));
            }

            for (var k = 0; k < 4; k++)
            {
                x = Over(x, One + Root(One + Times(x, x)));
            }

            var square = Times(x, x);
            var (sum, power) = (BigInteger.Zero, x);
            for (var k = 1; !power.IsZero; k += 2)
            {
                sum += k % 4 == 3 ? -(power / k) : power / k;
                power = Times(power, square);
            }

            return sum << 4;
        }

        internal static (BigInteger Sine, BigInteger Cosine) Circle(BigInteger x)
        {
            var quarters = BigInteger.Divide((4 * x / Pi) + x.Sign, 2);
            var rest = x - (quarters * Pi / 2);
            var square = Times(rest, rest);
            var (sine, cosine) = (BigInteger.Zero, BigInteger.Zero);
            var (odd, even) = (rest, One);
            for (var k = 1; BigInteger.Abs(even) > 1; k += 2)
            {
                (sine, cosine) = (sine + odd, cosine + even);
                even = -Times(even, square) / (k * (k + 1));
                odd = -Times(odd, square) / ((k + 1) * (k + 2));
            }

            return (int)(((quarters % 4) + 4) % 4) switch
            {
                0 => (sine, cosine),
                1 => (cosine, -sine),
                2 => (-sine, -cosine),
                _ => (-cosine, sine),
            };
        }

        /// <summary>The <c>double</c> nearest to the number, which lies among the normal ones, half to even.</summary>
        internal static double Nearest(BigInteger x)
        {
            if (x.IsZero)
            {
                return 0;
            }

            var size = BigInteger.Abs(x);
            var shift = (int)size.GetBitLength() - 53;
            if (shift > 0)
            {
                var digits = size >> shift;
                var twice = (size - (digits << shift)) * 2;
                var one = BigInteger.One << shift;
                size = twice > one || (twice == one && !digits.IsEven) ? digits + 1 : digits;
            }

            return x.Sign * Math.ScaleB((double)(ulong)size, Math.Max(shift, 0) - Places);
        }

        /// <summary>Whether the result is less than one unit in its last place away from the true one: NaN where there is none, an infinity past the largest number.</summary>
        internal static bool Near(double result, BigInteger? truth) =>
            truth is not { } number ? double.IsNaN(result)
            : double.IsInfinity(result) ? number.Sign == Math.Sign(result) && BigInteger.Abs(number) >= Of(double.MaxValue)
            : double.IsFinite(result) && BigInteger.Abs(Of(result) - number) < Of(Math.BitIncrement(Math.Abs(result)) is var above && double.IsFinite(above) ? above - Math.Abs(result) : 1.99584030953472e292);

        internal static bool Near(float result, BigInteger? truth) =>
            truth is not { } number ? float.IsNaN(result)
            : float.IsInfinity(result) ? number.Sign == Math.Sign(result) && BigInteger.Abs(number) >= Of(float.MaxValue)
            : float.IsFinite(result) && BigInteger.Abs(Of(result) - number) < Of(MathF.BitIncrement(Math.Abs(result)) is var above && float.IsFinite(above) ? above - Math.Abs(result) : 2.028241e31);

        /// <summary>The number rounded to so many digits after the point by the integers it is made of, and the <c>double</c> nearest to the result.</summary>
        internal static double Rounded(double x, int digits, MidpointRounding mode) =>
            Math.CopySign(double.Parse(Text(x, digits, mode), NumberStyles.Float, CultureInfo.InvariantCulture), x);

        /// <summary>The same with the <c>float</c> nearest to the result.</summary>
        internal static float Rounded(float x, int digits, MidpointRounding mode) =>
            MathF.CopySign(float.Parse(Text(x, digits, mode), NumberStyles.Float, CultureInfo.InvariantCulture), x);

        private static string Text(double x, int digits, MidpointRounding mode)
        {
            var power = BigInteger.Pow(10, digits);
            var whole = Of(x) * power;
            var below = whole >> Places; // the shift goes down for a number below 0 too
            var part = whole - (below << Places);
            var up = mode switch
            {
                MidpointRounding.ToEven => part * 2 > One || (part * 2 == One && !below.IsEven),
                MidpointRounding.AwayFromZero => part * 2 > One || (part * 2 == One && x > 0),
                MidpointRounding.ToZero => x < 0 && !part.IsZero,
                MidpointRounding.ToNegativeInfinity => false,
                _ => !part.IsZero,
            };
            return $"{(up ? below + 1 : below)}E-{digits}";
        }
    }
}
