using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> M12: <c>+=</c> and its kin: which operators are read, on which targets, what each takes on a target narrower than <c>int</c>, and what the
/// errors say. The cases <c>values/compound-assignment*.kz</c> hold what a program with one prints, and tests-compounds.kz holds the compiler written in Kurz
/// to the same rows.
/// </summary>
public sealed class CompoundTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Before = """
        class Box(mut int N) {
            pub mut List<int> Items = [1]
        }
        data Point(int X, int Y)
        int One() => 1
        box = Box(1)
        i = 1
        l = 5L
        mut p = Point(1, 2)
        mut xs = [1, 2, 3]
        mut names = Map<string, int>()
        mut s = "a"
        mut n = 1
        mut d = 1.5
        mut byte b = 250
        mut sbyte tiny = 1
        mut short w = 1

        """;

    private List<Diagnostic> Told(string text) =>
        [.. Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted.Where(d => d.IsError)];

    /// <summary>The ids of the errors of a line behind the variables above, each of which is read; an error at another line says so.</summary>
    private string Errors(string line)
    {
        var own = Before.Count(c => c == '\n') + 1;
        var text = $"{Before}{line}\nprint(\"{{box.N}} {{i}} {{l}} {{p}} {{xs}} {{names}} {{s}} {{n}} {{d}} {{b}} {{tiny}} {{w}} {{One()}}\")\n";
        return string.Join(", ", Told(text).Select(d => d.Line == own ? d.Id : $"{d.Id} at {d.Line - own}"));
    }

    [Theory]
    [InlineData("+=")]
    [InlineData("-=")]
    [InlineData("*=")]
    [InlineData("/=")]
    [InlineData("%=")]
    [InlineData("+%=")]
    [InlineData("-%=")]
    [InlineData("*%=")]
    [InlineData("&=")]
    [InlineData("|=")]
    [InlineData("^=")]
    [InlineData("<<=")]
    [InlineData(">>=")]
    public void Each_operator_of_two_numbers_writes_every_target_an_assignment_has(string op)
    {
        foreach (var target in (string[])["n", "box.N", "p.X", "xs[0]", "xs[i]", "xs[One()]", "xs[i - 1]", "box.Items[0]", "b", "tiny", "w"])
        {
            Assert.Equal("", Errors($"{target} {op} 2"));
        }

        Assert.Equal("assign-immutable", Errors($"i {op} 2"));
        Assert.Equal("syntax", Errors($"One() {op} 2"));
        Assert.Equal("assign-immutable", Errors($"Box(1).N {op} 2"));
    }

    [Theory]
    [InlineData("xs[0..1] += 2")]
    [InlineData("n ??= 2")]
    [InlineData("n &&= 2")]
    [InlineData("n + = 2")]
    [InlineData("n >>>= 2")]
    [InlineData("n + 1 += 2")]
    [InlineData("k = n += 2")]
    [InlineData("int k += 2")]
    [InlineData("n++")]
    [InlineData("n--")]
    [InlineData("++n")]
    [InlineData("--n")]
    [InlineData("k = n++")]
    [InlineData("k = --n")]
    [InlineData("k = ++n")]
    [InlineData("xs[n++] = 1")]
    public void What_only_looks_like_one_is_syntax(string line) => Assert.Equal("syntax", Errors(line));

    /// <summary>A target narrower than <c>int</c> takes what widens into its type and a constant the type holds; a shift takes any count.</summary>
    [Theory]
    [InlineData("b += 10", "")]
    [InlineData("b += b", "")]
    [InlineData("b += 255", "")]
    [InlineData("b += 256", "constant-overflow")]
    [InlineData("b += -1", "constant-overflow")]
    [InlineData("b += i", "narrowing-conversion")]
    [InlineData("b += l", "narrowing-conversion")]
    [InlineData("b += tiny", "sign-mix")]
    [InlineData("tiny += b", "sign-mix")]
    [InlineData("b += d", "type-mismatch")]
    [InlineData("b += 1.5", "type-mismatch")]
    [InlineData("xs[One()] += 2 + 3", "")]
    [InlineData("tiny += -1", "")]
    [InlineData("tiny += 127", "")]
    [InlineData("w += b", "")]
    [InlineData("w += tiny", "")]
    [InlineData("w += 40000", "constant-overflow")]
    [InlineData("b <<= i", "")]
    [InlineData("b >>= tiny", "")]
    [InlineData("b /= 0", "constant-divide-by-zero")]
    [InlineData("b %= 0", "constant-divide-by-zero")]
    [InlineData("n += b", "")]
    [InlineData("n += l", "narrowing-conversion")]
    [InlineData("d += n", "")]
    [InlineData("n += 1.5", "type-mismatch")]
    public void A_right_side_fits_the_type_of_the_target(string line, string ids) => Assert.Equal(ids, Errors(line));

    /// <summary>An error of the target is told once, though the line both reads and writes it.</summary>
    [Theory]
    [InlineData("s += \"b\"", "type-mismatch")]
    [InlineData("n += \"b\"", "type-mismatch")]
    [InlineData("n += true", "type-mismatch")]
    [InlineData("names[\"a\"] += 1", "nullable-unchecked")]
    [InlineData("nope += 1", "unknown-name")]
    [InlineData("nope.N += 1", "unknown-name")]
    [InlineData("nope[0] += 1", "unknown-name")]
    [InlineData("box.Nope += 1", "unknown-name")]
    [InlineData("xs[\"a\"] += 1", "type-mismatch")]
    [InlineData("n += nope", "unknown-name")]
    [InlineData("xs[nope] += 1", "unknown-name")]
    public void An_error_of_a_target_is_told_once(string line, string ids) => Assert.Equal(ids, Errors(line));

    [Fact]
    public void The_errors_say_what_to_write_instead()
    {
        var text = Told("mut s = \"a\"\ns += \"b\"\nprint(s)\n").Single();
        Assert.Equal((ErrorIds.TypeMismatch, 2), (text.Id, text.Line));
        Assert.Contains("s = \"{s}", text.Help, StringComparison.Ordinal);
        Assert.Contains("+=", text.Message, StringComparison.Ordinal);
        var up = Told("mut n = 1\nn++\nprint(n)\n").Single();
        Assert.Equal((ErrorIds.Syntax, 2), (up.Id, up.Line));
        Assert.Contains("n += 1", up.Message, StringComparison.Ordinal);
        foreach (var program in new[] { "mut n = 1\nprint(--n)\n", "mut n = 1\nn--\nprint(n)\n" })
        {
            var down = Told(program).Single();
            Assert.Equal((ErrorIds.Syntax, 2), (down.Id, down.Line));
            Assert.Contains("n -= 1", down.Message, StringComparison.Ordinal);
        }

        Assert.Empty(Told("a = 5\nb = 3\nprint(a--b)\nprint(a - -b)\nprint(-(-a))\n"));
    }

    /// <summary>F16: a parameter with a written type may have the name of a top-level variable, and nothing else in a function may.</summary>
    [Theory]
    [InlineData("int F(int n) => n + 1", "")]
    [InlineData("void F(mut int n) {\n    n += 1\n}", "")]
    [InlineData("int F(int n = 3) => n", "")]
    [InlineData("int F(int a) {\n    n = a\n    return n\n}", "2 redeclared")]
    [InlineData("int F(int a) {\n    n += a\n    return a\n}", "2 unknown-name")]
    [InlineData("int F(int a) {\n    for n in 0..<a {\n        print(n)\n    }\n    return a\n}", "2 redeclared")]
    [InlineData("int F(int a) {\n    f = (int n) => n\n    return f(a)\n}", "2 redeclared")]
    [InlineData("int F(int a) => a + n", "1 unknown-name")]
    public void A_parameter_alone_takes_the_name_of_a_top_level_variable(string function, string wanted) =>
        Assert.Equal(wanted, string.Join(", ", Told($"{function}\nmut n = 1\nn = 2\nprint(n)\n").Select(d => $"{d.Line} {d.Id}")));

    /// <summary>L7: <c>\}</c> is a brace, in the text and in a hole's string, and a lone <c>}</c> stays one.</summary>
    [Fact]
    public void A_closing_brace_is_written_with_a_backslash_too()
    {
        Assert.Empty(Told("print(\"\\{ {1} \\}\")\nprint(\"} \\}\")\nprint(\"{\"\\}\"}\")\n"));
        Assert.Equal("unknown-escape", Told("print(\"\\]\")\n").Single().Id);
    }
}
