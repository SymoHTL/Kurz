using System.Globalization;
using System.Numerics;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// T42: <c>ulong.MultiplyHigh</c> and <c>long.MultiplyHigh</c> against the product .NET's <see cref="BigInteger"/> gives, for every pair of the numbers at
/// the ends of the type, those around 2^32, where the first carry of a product of halves stands, and drawn ones, in both builds, of
/// plain numbers and with a secret on one side and on both (H8), whose results are the plain one's.
/// </summary>
public sealed class MultiplyHighTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly ulong[] Words =
    [
        0, 1, 2, 3, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, 0x100000000, 0x100000001, 0x7FFFFFFF00000000, 0x7FFFFFFFFFFFFFFF, 0x8000000000000000,
        0x8000000000000001, 0xFFFFFFFF00000000, 0xFFFFFFFF00000001, 0xFFFFFFFFFFFFFFFE, 0xFFFFFFFFFFFFFFFF, 0x9E3779B97F4A7C15, 0x3C6EF372FE94F82A,
        0xDAA66D2C7DDF743F, 0x78DDE6E5FD29F054, 0x1715609D7C746C69, 0xB54CDA54FBBEE87E, 0x53845412FB096493,
    ];

    [Theory]
    [InlineData("ulong")]
    [InlineData("long")]
    public void The_upper_half_is_that_of_the_whole_product(string type)
    {
        var signed = type == "long";
        var literals = Words.Select(w => signed ? w == 0x8000000000000000 ? "long.MinValue" : $"({((long)w).ToString(CultureInfo.InvariantCulture)}L)" : $"{w.ToString(CultureInfo.InvariantCulture)}UL");
        var text = $$"""
            List<{{type}}> words = [{{string.Join(", ", literals)}}]
            for a in words {
                for b in words {
                    high = {{type}}.MultiplyHigh(a, b)
                    x = Secret(a)
                    y = Secret(b)
                    same = {{type}}.MultiplyHigh(x, y).Declassify() == high && {{type}}.MultiplyHigh(a, y).Declassify() == high && {{type}}.MultiplyHigh(b: b, a: x).Declassify() == high
                    print("{high} {same}")
                }
            }

            """;
        BigInteger Value(ulong w) => signed ? (long)w : w;
        var expected = Words.SelectMany(a => Words.Select(b => $"{(Value(a) * Value(b)) >> 64} true")).ToList();
        foreach (var testBuild in new[] { true, false })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, $"multiply-high-{type}-{testBuild}"));
            Assert.Equal((0, ""), (code, error));
            Assert.Equal(expected, output);
        }
    }
}
