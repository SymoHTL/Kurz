using System.Globalization;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// H8: <c>Secret&lt;T&gt;</c>. What the checker refuses of one, each place by itself; what a program gets of one, beside the same work on plain
/// values; that every result of an operation passes a barrier in the IR; and that a release build's comparison and choice take the same time for
/// every value, measured beside a comparison that stops at the first byte that differs, which the same measurement tells apart.
/// </summary>
public sealed class SecretTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>A secret number and secret bytes, each read once, so that no row is an unused variable.</summary>
    private const string Setup = """
        s = Secret(5)
        key = Secret("abc".Bytes)
        print(s.Declassify() + key.Count)

        """;

    private string Reported(string text)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        return string.Join('\n', compilation.Diagnostics.Sorted.Select(d => $"{d.Line} {(d.IsNotSupported ? "not supported" : d.Id)}"));
    }

    [Theory]
    [InlineData("if s < 3 { print(1) }", "secret-timing")]
    [InlineData("print(s < 3 ? 1 : 2)", "secret-timing")]
    [InlineData("print([1, 2][s])", "secret-timing")]
    [InlineData("print(key[s].Declassify())", "secret-timing")]
    [InlineData("print([1, 2][0..<s])", "secret-timing")]
    [InlineData("for i in 0..<s { print(i) }", "secret-timing")]
    [InlineData("match s { else => print(1) }", "secret-timing")]
    [InlineData("print((s / 2).Declassify())", "secret-timing")]
    [InlineData("print((7 % s).Declassify())", "secret-timing")]
    [InlineData("print((s + 1).Declassify())", "secret-timing")]
    [InlineData("print((1 - s).Declassify())", "secret-timing")]
    [InlineData("print((s * s).Declassify())", "secret-timing")]
    [InlineData("print((-s).Declassify())", "secret-timing")]
    [InlineData("print((!(s < 3)).Declassify())", "secret-timing")]
    [InlineData("print((s < 3 && true).Declassify())", "secret-timing")]
    [InlineData("print((1 << s).Declassify())", "secret-timing")]
    [InlineData("print(key == key)", "secret-timing")]
    [InlineData("print((Secret(1.5) < 2.0).Declassify())", "secret-timing")]
    [InlineData("print(s)", "secret-logged")]
    [InlineData("print(\"{key}\")", "secret-logged")]
    [InlineData("print(string.Join(\", \", [s, s]))", "secret-logged")]
    [InlineData("Secret<int>? maybe = s\nprint(\"{maybe}\")", "secret-logged")]
    [InlineData("print([s] == [s])", "type-mismatch")]
    [InlineData("print([s].Contains(s))", "type-mismatch")]
    [InlineData("print(Map<Secret<int>, int>().Count)", "type-mismatch")]
    [InlineData("print(s.Value)", "unknown-name")]
    [InlineData("Secret<int>? maybe = s\nprint(maybe?.Value)", "unknown-name")]
    [InlineData("data Login(Secret<int> Pin)\nLogin? maybe = Login(s)\nprint(maybe?.Pin.Value)", "unknown-name")]
    [InlineData("mut maybe = Secret(1)\nprint(maybe.Declassify())\nmaybe.Value = 2", "unknown-name")]
    [InlineData("print(Secret(Value: 5).Declassify())", "argument-mismatch")]
    [InlineData("print(key.Contains(1))", "unknown-name")]
    [InlineData("print(Secret(\"a\")[0])", "type-mismatch")]
    [InlineData("print((Secret(true) == true).Declassify())", "secret-timing")]
    [InlineData("print(((s < 3) ^ (s < 4)).Declassify())", "secret-timing")]
    [InlineData("print((~(s < 3)).Declassify())", "secret-timing")]
    [InlineData("interface Shown {\n    string Text()\n}\n\nstring Of<T: Shown>(T maybe) => maybe.Text()\nprint(Of(s))", "type-mismatch")]
    [InlineData("data Login(string User, List<Secret<int>?> Pins)\nint Names<T>(T maybe) {\n    mut n = 0\n    for f in T.Fields {\n        n = n + f.Name.Bytes.Count\n    }\n\n    return n\n}\n\nprint(Names(Login(\"ann\", [s])))", "secret-logged")]
    [InlineData("data Login(string User, Secret<int> Pin)\nT Made<T>(T maybe) => T.Make(f => f.Get(maybe))\nprint(Made(Login(\"ann\", s)).User)", "secret-logged")]
    [InlineData("print((s with { Value = 3 }).Declassify())", "type-mismatch")]
    [InlineData("print(s.Declassify)", "syntax")]
    [InlineData("print(Secret.Select(s < 3, Secret(\"a\"), Secret(\"b\")).Declassify())", "type-mismatch")]
    [InlineData("print(Secret.Select(s < 3, 1, s).Declassify())", "type-mismatch")]
    [InlineData("print(Secret.Select(true, s, s).Declassify())", "type-mismatch")]
    [InlineData("print(Secret.Select(s < 3, 1, 2).Declassify())", "cannot-infer")]
    [InlineData("print(Secret.Select(s < 3, s, Secret(2L)).Declassify())", "cannot-infer")]
    [InlineData("print(Secret.Choose(s < 3, s, s).Declassify())", "unknown-name")]
    [InlineData("print(Sha256.Hash(key).Count)", "type-mismatch")]
    [InlineData("Secret<int> other = 7\nprint(other.Declassify())", "type-mismatch")]
    [InlineData("print(Map<string, int>()[Secret(\"a\")] ?? 1)", "type-mismatch")]
    [InlineData("int plain = Secret.Select(s < 3, s, s)\nprint(plain)", "type-mismatch")]
    [InlineData("print(Hmac.Sha256(key, key).Count)", "type-mismatch")]
    public void A_secret_is_refused_where_its_value_would_show_with_the_one_error_of_its_place(string use, string id)
    {
        Assert.Equal("", Reported(Setup)); // the control: the setup alone is clean
        var line = use.Contains("maybe", StringComparison.Ordinal) ? 4 + use.Count(c => c == '\n') : 4; // the last line of a use that names something `maybe`, else the first
        Assert.Equal($"{line} {id}", Reported(Setup + use + "\n"));
    }

    /// <summary>H8, N2: an operator that takes a secret and a plain value asks for the check of the nullable one, on whichever side it stands.</summary>
    [Theory]
    [InlineData("+%")]
    [InlineData("&")]
    [InlineData("<")]
    [InlineData("+")]
    public void A_nullable_value_beside_a_secret_is_the_fault_on_either_side(string op)
    {
        const string Given = "int? Given(bool some) => some ? 3 : null\nn = Given(true)\n";
        Assert.Equal("", Reported(Setup + Given + "print(n ?? 1)\n")); // the control
        Assert.Equal("6 nullable-unchecked", Reported(Setup + Given + $"print((n {op} s).Declassify())\n"));
        Assert.Equal("6 nullable-unchecked", Reported(Setup + Given + $"print((s {op} n).Declassify())\n"));
    }

    /// <summary>H8: the uses of a secret list that the language has and the build does not read, each with a secret where an item stands.</summary>
    [Theory]
    [InlineData("for b in key { print(b.Declassify()) }")]
    [InlineData("Secret<Bytes>? maybe = key\nprint(maybe?[0] == null)")]
    [InlineData("mut maybe = key\nmaybe[0] = Secret(byte(1))\nprint(maybe.Count)")]
    public void A_use_of_a_secret_list_that_the_build_does_not_read_is_not_supported(string use)
    {
        var line = use.StartsWith("for", StringComparison.Ordinal) ? 4 : 5;
        Assert.Equal($"{line} not supported", Reported(Setup + use + "\n"));
    }

    /// <summary>H8, N5: the length of a secret list is plain after <c>?.</c> too, of a variable and of a field.</summary>
    [Fact]
    public void The_length_of_a_secret_list_is_read_after_a_question_mark()
    {
        const string Text = """
            data Login(string User, Secret<Bytes> Key)
            Secret<Bytes>? Given(bool some) => some ? Secret("abc".Bytes) : null
            Login? Known(bool some) => some ? Login("ann", Secret("abcd".Bytes)) : null
            print("{Given(true)?.Count} {Given(false)?.Count ?? -1} {Known(true)?.Key.Count} {Known(false)?.Key.Count ?? -1}")

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "secret-length"));
        Assert.Equal((0, "", "3 -1 4 -1"), (code, error, string.Join('|', output)));
    }

    /// <summary>The operators and the choice on every pair of a few values, those at the ends of the type among them, beside the plain operators.</summary>
    [Theory]
    [InlineData("int", "[0, 1, -1, 7, 2147483647, -2147483647 - 1]")]
    [InlineData("uint", "[0U, 1U, 7U, 2147483648U, 4294967295U]")]
    [InlineData("long", "[0L, 1L, -1L, 9223372036854775807L, -9223372036854775807L - 1L]")]
    [InlineData("ulong", "[0UL, 1UL, 9223372036854775808UL, 18446744073709551615UL]")]
    [InlineData("byte", "[byte(0), byte(1), byte(127), byte(128), byte(255)]")]
    public void An_operator_on_secrets_gives_what_it_gives_on_the_plain_values(string type, string values)
    {
        var text = $$"""
            void Hold(bool same, string what) {
                if !same {
                    print(what)
                }
            }

            mut tried = 0
            List<{{type}}> values = {{values}}
            for a in values {
                for b in values {
                    x = Secret(a)
                    y = Secret(b)
                    Hold((x +% y).Declassify() == a +% b, "+%")
                    Hold((x -% b).Declassify() == a -% b, "-%")
                    Hold((a *% y).Declassify() == a *% b, "*%")
                    Hold((x & y).Declassify() == (a & b), "&")
                    Hold((x | y).Declassify() == (a | b), "|")
                    Hold((x ^ y).Declassify() == (a ^ b), "^")
                    Hold((~x).Declassify() == ~a, "~")
                    Hold((x << 3).Declassify() == a << 3, "<<")
                    Hold((x >> 5).Declassify() == a >> 5, ">>")
                    Hold((x < y).Declassify() == (a < b), "<")
                    Hold((x <= y).Declassify() == (a <= b), "<=")
                    Hold((x > y).Declassify() == (a > b), ">")
                    Hold((x >= y).Declassify() == (a >= b), ">=")
                    Hold((x == y).Declassify() == (a == b), "==")
                    Hold((x != b).Declassify() == (a != b), "!=")
                    Hold(Secret.Select(x < y, x, y).Declassify() == (a < b ? a : b), "Select")
                    Hold(Secret.Select(x == y, x < y, y < x).Declassify() == (a == b ? a < b : b < a), "Select of bools")
                    tried = tried + 1
                }
            }

            print(tried)

            """;
        var pairs = values.Count(c => c == ',') + 1;
        foreach (var testBuild in new[] { true, false })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, $"secret-{type}-{testBuild}"));
            Assert.Equal((0, "", (pairs * pairs).ToString(CultureInfo.InvariantCulture)), (code, error, string.Join('|', output)));
        }
    }

    /// <summary>
    /// H7, H8: the digits of a <c>Secret&lt;string&gt;</c> give the bytes and the errors that the same digits give in a plain string, every byte of
    /// ASCII in either half of a pair among them, and the bytes are a secret; and the code that reads them names no table.
    /// </summary>
    [Fact]
    public void The_digits_of_a_secret_decode_as_those_of_a_plain_string()
    {
        const string Text = """
            string Plain(string s) => match Hex.Decode(s) {
                Bytes b => Hex.Encode(b)
                HexError e => "{e}"
            }

            string Hidden(string s) => match Hex.Decode(Secret(s)) {
                Secret<Bytes> b => Hex.Encode(b.Declassify())
                HexError e => "{e}"
            }

            void Hold(string s, mut int right) {
                if Plain(s) == Hidden(s) {
                    right = right + 1
                } else {
                    print("{s}: {Plain(s)} and {Hidden(s)}")
                }
            }

            mut same = 0
            for c in 0..<128 {
                one = string.FromUtf8Lossy([byte(c)])
                Hold("{one}0", mut same)
                Hold("f{one}", mut same)
                Hold("00{one}{one}7F", mut same)
            }

            for s in ["", "0", "abc", "é", "0é", "00é0", "0123456789abcdefABCDEF", "0g1h", "g0h0", "00zz0"] {
                Hold(s, mut same)
            }

            print("{same} {Hidden("0123456789abcdefABCDEF")} {Hidden("00g0")}")

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "secret-hex"));
        Assert.Equal((0, "", "394 0123456789abcdefabcdef invalid digit at 2"), (code, error, string.Join('|', output)));

        const string Table = "@\"hex.digits\"";
        string Decoded(string type, string digits)
        {
            var one = Builder.Compile(SourceText.FromString("program.kz", $"match Hex.Decode({digits}) {{\n    {type} b => print(b.Count)\n    HexError e => print(e)\n}}\n"), [], toolchain.Runtime, testBuild: false);
            Assert.True(one.Program is not null, string.Join("; ", one.Diagnostics.Sorted));
            return one.Program.Ir;
        }

        Assert.Contains(Table, Decoded("Bytes", "\"00\""), StringComparison.Ordinal); // the control: the same program over plain digits
        Assert.DoesNotContain(Table, Decoded("Secret<Bytes>", "Secret(\"00\")"), StringComparison.Ordinal);
    }

    /// <summary>
    /// H8: an integer and a <c>bool</c> that become a secret, an item of a secret list and every result of an operation pass an <c>asm</c> with no
    /// instruction, which hides from LLVM what the value can be, so that a mask is no choice to it; the same operations on plain values pass none.
    /// </summary>
    [Fact]
    public void Every_result_of_an_operation_on_a_secret_passes_a_barrier()
    {
        const string Barrier = " asm \"\", \"=r,0\"(";
        int Barriers(string text)
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: false);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            return compilation.Program.Ir.Split(Barrier).Length - 1;
        }

        const string Plain = "x = 5U\ny = 9U\n";
        const string Hidden = "x = Secret(5U)\ny = Secret(9U)\n";
        var none = Barriers(Plain + "print((x ^ y) | (x << 2))\n");
        Assert.Equal(0, none);
        Assert.Equal(none, Barriers("print(Secret(\"abc\").Declassify())\n")); // no integer and no `bool`: a string's place and count are no secret
        Assert.Equal(none, Barriers("print(Hex.Encode(Sha256.Hash(\"abc\".Bytes)))\n")); // plain bytes are hashed by the rounds without a secret, with the CPU's instructions and without them
        Assert.True(Barriers("print(Hex.Encode(Hmac.Sha256(\"abc\".Bytes, \"abc\".Bytes)))\n") > none + 10); // the control: the rounds of the keyed hash
        var two = Barriers(Hidden + "print(x.Declassify() + y.Declassify())\n");
        Assert.Equal(none + 2, two); // one for each value that became a secret
        Assert.Equal(two + 3, Barriers(Hidden + "print(((x ^ y) | (x << 2)).Declassify())\n"));
        foreach (var op in new[] { "+%", "-%", "*%", "&", "|", "^", "<", "<=", ">", ">=", "==", "!=" })
        {
            Assert.Equal((op, two + 1), (op, Barriers(Hidden + $"print((x {op} y).Declassify())\n")));
            Assert.Equal((op, none), (op, Barriers(Plain + $"print(x {op} y)\n")));
        }

        foreach (var op in new[] { "<<", ">>" })
        {
            Assert.Equal((op, two + 1), (op, Barriers(Hidden + $"print((x {op} 3).Declassify() + y.Declassify())\n")));
        }

        Assert.Equal(two + 1, Barriers(Hidden + "print(ulong.MultiplyHigh(x, y).Declassify())\n")); // T42
        Assert.Equal(none, Barriers(Plain + "print(ulong.MultiplyHigh(x, y))\n"));
        Assert.Equal(two + 2, Barriers(Hidden + "print((~x -% y).Declassify())\n"));
        Assert.Equal(two + 4, Barriers(Hidden + "print(Secret.Select(x < y, x, y).Declassify())\n")); // the comparison, the condition, its mask and the choice
        const string Flags = "p = Secret(true)\nq = Secret(false)\n";
        var flags = Barriers(Flags + "print(p.Declassify())\nprint(q.Declassify())\n");
        Assert.Equal(none + 2, flags); // one for each `bool` that became a secret
        Assert.Equal(flags + 3, Barriers(Flags + "print(Secret.Select(p, p, q).Declassify())\nprint(q.Declassify())\n")); // the condition, its mask and the choice
        Assert.Equal(two + 1, Barriers(Hidden + "key = Secret(\"abc\".Bytes)\nprint(key[1].Declassify() + x.Declassify() + y.Declassify())\n"));
    }

    /// <summary>A pointer to secret bytes and a secret vector, each read once, in a program that has the grant <c>raw</c>, with a use at its line 8.</summary>
    private const string Raw = """
        void Go() {
            v = Secret(Vector128.Create(5UL))
            raw {
                byte* room = List<byte>.Allocate(32L)
                Secret<byte>* p = Ptr<Secret<byte>>(room)
                p[0] = Secret(byte(7))
                print(p[0].Declassify() + int(v.GetElement(0).Declassify()))
                USE
                print(List<byte>.FromRaw(room, 32L).Count)
            }
        }

        Go()

        class Held(mut Secret<byte> At)
        data Keys(Secret<byte> K)

        """;

    private Compilation InRaw(string use, bool testBuild = true) =>
        Builder.Compile(SourceText.FromString("program.kz", Raw.Replace("USE", use, StringComparison.Ordinal)), ["raw"], toolchain.Runtime, testBuild);

    /// <summary>H8, R10, R18: what a program with <c>raw</c> cannot do with a secret, the control of each beside it.</summary>
    [Theory]
    [InlineData("print(Ptr<byte>(p)[0])", "type-mismatch", "print(Ptr<Secret<byte>>(p)[0].Declassify())")]
    [InlineData("print(Ptr<void>(p) == null)", "type-mismatch", "print(Ptr<Secret<uint>>(p) == null)")]
    [InlineData("print(List<byte>.FromRaw(p, 0L).Count)", "type-mismatch", "print(List<byte>.FromRaw(null, 0L).Count)")]
    [InlineData("print(Ptr<byte>(Ptr<Keys>(room))[0])", "type-mismatch", "print(Ptr<Keys>(Ptr<Keys>(room))[0].K.Declassify())")]
    [InlineData("print(p[p[0]].Declassify())", "secret-timing", "print(p[0].Declassify())")]
    [InlineData("print((*(p + p[0])).Declassify())", "secret-timing", "print((*(p + 0)).Declassify())")]
    [InlineData("p[p[0]] = p[1]", "secret-timing", "p[2] = p[1]")]
    [InlineData("if p[0] == 3 { print(1) }", "secret-timing", "if p[0].Declassify() == 3 { print(1) }")]
    [InlineData("print(v.GetElement(Secret(1)).Declassify())", "secret-timing", "print(v.GetElement(1).Declassify())")]
    [InlineData("print(X86.Sse2.Add(Secret(Vector128.Create(5.0)), Vector128.Create(5.0)).GetElement(0).Declassify())", "secret-timing", "print(X86.Sse2.Add(v, Vector128.Create(5UL)).GetElement(0).Declassify())")]
    [InlineData("print(X86.Sse41.Extract(v.AsInt32(), Secret(1)).Declassify())", "secret-timing", "print(X86.Sse41.Extract(v.AsInt32(), 1).Declassify())")]
    [InlineData("print(X86.Sse2.Shuffle(v.AsInt32(), Secret(3)).GetElement(0).Declassify())", "secret-timing", "print(X86.Sse2.Shuffle(v.AsInt32(), 3).GetElement(0).Declassify())")]
    [InlineData("X86.Sse2.Store(Ptr<ulong>(room), v)", "type-mismatch", "X86.Sse2.Store(Ptr<Secret<ulong>>(p), v)")]
    [InlineData("print(X86.Sse2.MoveMask(v.AsByte()))", "secret-logged", "print(X86.Sse2.MoveMask(v.AsByte()).Declassify())")]
    [InlineData("print(byte(Secret(300)).Declassify())", "secret-timing", "print(byte(Secret(300) & 0xFF).Declassify())")]
    [InlineData("print(byte(Secret(300) & 0x1FF).Declassify())", "secret-timing", "print(byte(255 & Secret(300)).Declassify())")]
    [InlineData("print(byte(Secret(300U) >> 23).Declassify())", "secret-timing", "print(byte(Secret(300U) >> 24).Declassify())")]
    [InlineData("print(byte(Secret(300) >> 24).Declassify())", "secret-timing", "print(ushort(Secret(300) >> 24 & 0xFF).Declassify())")]
    [InlineData("print(uint(Secret(1)).Declassify())", "secret-timing", "print(long(Secret(1)).Declassify())")]
    [InlineData("print(double(Secret(1)).Declassify())", "secret-timing", "print(double(Secret(1).Declassify()))")]
    public void A_secret_stays_one_through_a_pointer_an_instruction_and_a_conversion(string use, string id, string allowed)
    {
        static string Said(Compilation c) => string.Join('\n', c.Diagnostics.Sorted.Select(d => $"{d.Line} {(d.IsNotSupported ? "not supported" : d.Id)}"));
        Assert.Equal("", Said(InRaw(allowed)));
        Assert.Equal($"8 {id}", Said(InRaw(use)));
    }

    /// <summary>H8, T20: the conversions of a secret integer that are refused, each with what its error says to write, which compiles and keeps a value that fits.</summary>
    [Fact]
    public void A_refused_conversion_of_a_secret_names_one_that_compiles()
    {
        string[] types = ["sbyte", "byte", "short", "ushort", "int", "uint", "long", "ulong"];
        var pairs = types.SelectMany(from => types.Select(to => (From: from, To: to))).ToList();
        string Text(IReadOnlyList<string> written) => string.Concat(pairs.Select((p, i) => $"void F{i}() {{\ns = Secret({p.From}(100))\nprint({written[i]}.Declassify())\n}}\n")) + string.Concat(pairs.Select((_, i) => $"F{i}()\n"));
        var plain = pairs.Select(p => $"{p.To}(s)").ToList();
        var refused = Builder.Compile(SourceText.FromString("program.kz", Text(plain)), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted;
        Assert.All(refused, d => Assert.Equal(ErrorIds.SecretTiming, d.Id));
        // four of an `sbyte`, one of a `byte`, five of a `short`, three of a `ushort`, six of an `int`, five of a `uint`, and seven each of a `long` and a `ulong`
        Assert.Equal(38, refused.Select(d => d.Line).Distinct().Count());
        var named = plain.ToList();
        foreach (var d in refused)
        {
            var at = (d.Line - 1) / 4; // each function has four lines
            named[at] = d.Message.Split('`').Single(part => part.StartsWith($"{pairs[at].To}(s & 0x", StringComparison.Ordinal));
        }

        var compilation = Builder.Compile(SourceText.FromString("program.kz", Text(named)), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "secret-named"));
        Assert.Equal((0, "", string.Join('|', pairs.Select(_ => "100"))), (code, error, string.Join('|', output)));
    }

    /// <summary>
    /// H8, R18: the intrinsics that take a secret, by name, each of which Intel or Arm lists among the instructions whose time follows no value they
    /// are given ("Data Operand Independent Timing Instructions", and the instructions of <c>PSTATE.DIT</c>), and those that do not. One that the
    /// compiler gains stands in neither, so that whoever adds it looks it up there.
    /// </summary>
    [Fact]
    public void The_instructions_that_take_a_secret_are_the_ones_on_this_list()
    {
        string Named(bool takes) => string.Join(' ', Intrinsics.Functions.Values.SelectMany(l => l).Where(i => Intrinsics.TakesSecrets(i) == takes)
            .Select(i => i.Owner.StartsWith("Vector", StringComparison.Ordinal) ? $"Vector.{i.Name}" : $"{i.Owner}.{i.Name}{(i.Op == "add" ? $"<{((VectorType)i.Result).Lane}>" : "")}").Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(
            "Arm.AdvSimd.Add<byte> Arm.AdvSimd.Add<int> Arm.AdvSimd.Add<long> Arm.AdvSimd.Add<sbyte> Arm.AdvSimd.Add<short> Arm.AdvSimd.Add<uint> Arm.AdvSimd.Add<ulong> Arm.AdvSimd.Add<ushort> "
            + "Arm.AdvSimd.AddPairwise Arm.AdvSimd.And Arm.AdvSimd.CompareEqual Arm.AdvSimd.ExtractNarrowingLower Arm.AdvSimd.ExtractNarrowingUpper Arm.AdvSimd.ExtractVector128 Arm.AdvSimd.ExtractVector64 "
            + "Arm.AdvSimd.LoadVector128 Arm.AdvSimd.LoadVector64 Arm.AdvSimd.MaxPairwise Arm.AdvSimd.MultiplyWideningLower Arm.AdvSimd.MultiplyWideningUpper Arm.AdvSimd.Or Arm.AdvSimd.ReverseElement8 Arm.AdvSimd.Store Arm.AdvSimd.Xor "
            + "Arm.AdvSimd.ZeroExtendWideningLower Arm.AdvSimd.ZeroExtendWideningUpper "
            + "Arm.Aes.Decrypt Arm.Aes.Encrypt Arm.Aes.InverseMixColumns Arm.Aes.MixColumns Arm.Aes.PolynomialMultiplyWideningLower Arm.Aes.PolynomialMultiplyWideningUpper Arm.Crc32.ComputeCrc32 Arm.Crc32.ComputeCrc32C "
            + "Arm.Sha1.FixedRotate Arm.Sha1.HashUpdateChoose Arm.Sha1.HashUpdateMajority Arm.Sha1.HashUpdateParity Arm.Sha1.ScheduleUpdate0 Arm.Sha1.ScheduleUpdate1 "
            + "Arm.Sha256.HashUpdate1 Arm.Sha256.HashUpdate2 Arm.Sha256.ScheduleUpdate0 Arm.Sha256.ScheduleUpdate1 "
            + "Vector.AsByte Vector.AsDouble Vector.AsInt16 Vector.AsInt32 Vector.AsInt64 Vector.AsSByte Vector.AsSingle Vector.AsUInt16 Vector.AsUInt32 Vector.AsUInt64 Vector.Create Vector.GetElement Vector.GetLower Vector.GetUpper Vector.ToVector128 "
            + "X86.Aes.Decrypt X86.Aes.DecryptLast X86.Aes.Encrypt X86.Aes.EncryptLast X86.Aes.InverseMixColumns X86.Aes.KeygenAssist X86.Pclmulqdq.CarrylessMultiply "
            + "X86.Sha.Sha1FourRounds X86.Sha.Sha1MessageSchedule1 X86.Sha.Sha1MessageSchedule2 X86.Sha.Sha1NextE X86.Sha.Sha256MessageSchedule1 X86.Sha.Sha256MessageSchedule2 X86.Sha.Sha256TwoRounds "
            + "X86.Sse2.Add<byte> X86.Sse2.Add<int> X86.Sse2.Add<long> X86.Sse2.Add<sbyte> X86.Sse2.Add<short> X86.Sse2.Add<uint> X86.Sse2.Add<ulong> X86.Sse2.Add<ushort> "
            + "X86.Sse2.And X86.Sse2.CompareEqual X86.Sse2.LoadVector128 X86.Sse2.MoveMask X86.Sse2.ShiftLeftLogical128BitLane X86.Sse2.ShiftRightLogical128BitLane X86.Sse2.Shuffle X86.Sse2.Store X86.Sse2.Xor X86.Sse41.Blend X86.Sse41.Extract X86.Ssse3.AlignRight X86.Ssse3.Shuffle",
            Named(true));
        Assert.Equal("Arm.AdvSimd.Add<double> Arm.AdvSimd.Add<float> X86.Sse2.Add<double>", Named(false));
    }

    /// <summary>
    /// H8: the barriers of a program with <c>raw</c>: one where a secret is read through a pointer, none where an assignment copies it from one address to
    /// another, one for a rotation, which is one operation, one for a conversion, and none on a vector, whose lane passes one where it leaves.
    /// </summary>
    [Theory]
    [InlineData("print(p[1].Declassify())", 1)]
    [InlineData("print((*p).Declassify())", 1)]
    [InlineData("p[1] = p[2]", 0)]
    [InlineData("*p = *(p + 1)", 0)]
    [InlineData("held = Held(p[1])\nheld.At = p[2]", 2)] // a field is read without one, so the copy into it passes one
    [InlineData("mut Secret<byte> x = p[1]\nSecret<byte>* at = &x\n*at = p[2]\nprint(x.Declassify())", 2)] // the read of `p[1]` and the address of `x`
    [InlineData("mut keys = Keys(p[1])\nKeys* at = &keys\n*Ptr<Secret<byte>>(at) = p[2]\nprint(keys.K.Declassify())", 2)]
    [InlineData("mut int x = 1\nint* at = &x\n*at = 2\nprint(x)", 0)] // the address of a plain place passes none
    [InlineData("p[1] = p[2] ^ p[3]", -1)] // the result is an `int`, which no byte takes: the control that a row compiles
    [InlineData("Ptr<Secret<uint>>(p)[1] = Ptr<Secret<uint>>(p)[2] ^ Ptr<Secret<uint>>(p)[3]", 3)]
    [InlineData("Secret<uint> w = Ptr<Secret<uint>>(p)[1]\nprint((w << 7 | w >> 25).Declassify())", 2)]
    [InlineData("Secret<uint> w = Ptr<Secret<uint>>(p)[1]\nprint((w >> 7 | w << 25).Declassify())", 2)]
    [InlineData("Secret<uint> w = Ptr<Secret<uint>>(p)[1]\nprint((w << 7 | w >> 24).Declassify())", 4)]
    [InlineData("Secret<uint> w = Ptr<Secret<uint>>(p)[1]\nprint((w << 7 ^ w >> 25).Declassify())", 4)]
    [InlineData("print(byte(p[1] & 0x7F).Declassify())", 3)]
    [InlineData("print(X86.Sse2.Xor(v, v).AsUInt32().GetElement(1).Declassify())", 1)]
    [InlineData("X86.Sse2.Store(p, X86.Sse2.Add(X86.Sse2.LoadVector128(p), v.AsByte()))", 0)]
    public void A_secret_passes_a_barrier_where_a_number_is_made_of_it(string use, int more)
    {
        static int Barriers(Compilation c) => c.Program is { } p ? p.Ir.Split(" asm \"\", \"=r,0\"(").Length - 1 : -1;
        var none = Barriers(InRaw("print(1)", testBuild: false));
        Assert.True(none > 0);
        var some = Barriers(InRaw(use, testBuild: false));
        Assert.Equal(more, some < 0 ? some : some - none);
    }

    /// <summary>H8, T22, R18: rotations of every count, conversions, lanes and instructions on secrets, each beside the same on the plain value.</summary>
    [Fact]
    public void Rotations_conversions_and_instructions_on_secrets_give_what_they_give_on_plain_values()
    {
        var text = new System.Text.StringBuilder();
        text.Append("mut same = 0\nvoid Hold(bool good, string what, mut int held) {\n    if good {\n        held = held + 1\n    } else {\n        print(what)\n    }\n}\n\n");
        var expected = 0;
        foreach (var (type, width, suffix) in new[] { ("uint", 32, "U"), ("ulong", 64, "UL") })
        {
            text.Append(CultureInfo.InvariantCulture, $"for x in [0{suffix}, 1{suffix}, {type}.MaxValue, {(width == 32 ? "2882400001U" : "12379813738877118345UL")}] {{\n    s = Secret(x)\n");
            for (var n = 1; n < width; n++)
            {
                text.Append(CultureInfo.InvariantCulture, $"    Hold((s << {n} | s >> {width - n}).Declassify() == (x << {n} | x >> {width - n}), \"{type} left {n}\", mut same)\n");
                text.Append(CultureInfo.InvariantCulture, $"    Hold((s >> {n} | s << {width - n}).Declassify() == (x >> {n} | x << {width - n}), \"{type} right {n}\", mut same)\n");
                expected += 8;
            }

            text.Append("}\n\n");
        }

        text.Append("""
            for x in [0, 1, -1, 200, int.MaxValue, int.MinValue] {
                s = Secret(x)
                Hold(long(s).Declassify() == long(x), "long", mut same)
                Hold(byte(s & 0xFF).Declassify() == byte(x & 0xFF), "byte", mut same)
                Hold(sbyte(s & 0x7F).Declassify() == sbyte(x & 0x7F), "sbyte", mut same)
                Hold(ulong(s & 0x7FFFFFFF).Declassify() == ulong(x & 0x7FFFFFFF), "ulong", mut same)
            }

            for x in [0UL, 1UL << 40, ulong.MaxValue, 12379813738877118345UL, 81985529216486895UL, 1UL << 63] {
                Hold(uint(Secret(x) >> 40).Declassify() == uint(x >> 40), "uint", mut same)
            }

            void Lanes(mut int held) {
                plain = Vector128.Create(12379813738877118345UL, 81985529216486895UL)
                v = Secret(plain)
                w = Vector128.Create(v.GetElement(1), 5UL)
                Hold(w.GetElement(0).Declassify() == plain.GetElement(1) && w.GetElement(1).Declassify() == 5UL, "create", mut held)
                kept = [v, w]
                Hold(kept[1].GetElement(0).Declassify() == plain.GetElement(1), "list", mut held)
                raw {
                    if X86.Aes.IsSupported && X86.Pclmulqdq.IsSupported {
                        for i in 0..<16 {
                            Hold(X86.Aes.Encrypt(v.AsByte(), plain.AsByte()).GetElement(i).Declassify() == X86.Aes.Encrypt(plain.AsByte(), plain.AsByte()).GetElement(i), "aes", mut held)
                        }

                        for i in 0..<2 {
                            Hold(X86.Pclmulqdq.CarrylessMultiply(plain, v, 0x10).GetElement(i).Declassify() == X86.Pclmulqdq.CarrylessMultiply(plain, plain, 0x10).GetElement(i), "product", mut held)
                        }
                    }

                    Hold(SizeOf<Secret<uint>>() == 4L && SizeOf<Secret<Vector128<byte>>>() == 16L, "size", mut held)
                    byte* room = List<byte>.Allocate(32L)
                    Secret<byte>* p = Ptr<Secret<byte>>(room)
                    X86.Sse2.Store(p, v.AsByte())
                    X86.Sse2.Store(p + 16, X86.Sse2.LoadVector128(p))
                    made = List<byte>.FromRaw(room, 32L)
                    for i in 0..<16 {
                        Hold(made[i] == plain.AsByte().GetElement(i) && made[16 + i] == made[i], "store", mut held)
                    }
                }
            }

            Lanes(mut same)
            print(same)

            """);
        expected += 30 + 1 + 1 + 1 + 16;
        if (System.Runtime.Intrinsics.X86.Aes.IsSupported && System.Runtime.Intrinsics.X86.Pclmulqdq.IsSupported)
        {
            expected += 16 + 2; // the checks that the program makes with these instructions alone
        }

        foreach (var testBuild in (bool[])[true, false])
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text.ToString()), ["raw"], toolchain.Runtime, testBuild);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, $"secret-lanes-{testBuild}"));
            Assert.Equal((0, "", expected.ToString(CultureInfo.InvariantCulture)), (code, error, string.Join('|', output)));
        }
    }

    /// <summary>
    /// H4, H8: <c>FixedTime.Equal</c> sees a difference at every place of lists of 0 to 50 bytes, in every bit, sixteen bytes at a time and one by one.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_comparison_in_fixed_time_sees_a_difference_at_every_place(bool vectors)
    {
        const string Text = """
            mut wrong = 0
            mut seen = 0
            for n in 0..50 {
                mut left = Bytes()
                for i in 0..<n {
                    left.Add(byte(i * 37 % 256))
                }

                mut right = left
                if !FixedTime.Equal(left, right) || !FixedTime.Equal(Secret(left), right) {
                    wrong = wrong + 1
                }

                for i in 0..<n {
                    for bit in 0..<8 {
                        right[i] = byte(left[i] ^ 1 << bit)
                        if FixedTime.Equal(left, right) || FixedTime.Equal(right, Secret(left)) {
                            wrong = wrong + 1
                        }

                        seen = seen + 1
                    }

                    right[i] = left[i]
                }
            }

            print("{wrong} {seen}")

            """;
        const string Guard = "n >= 16 && HasLanes()";
        var runtime = vectors ? toolchain.Runtime : ListTests.Edited(("std/std.kz", Guard, "false"));
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Text), [], runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, $"fixed-time-{vectors}"));
        Assert.Equal((0, "", "0 10200"), (code, error, string.Join('|', output)));
    }

    /// <summary>
    /// H7, H8, H9: where the library lets go of a secret, each place of <c>std/std.kz</c> by its function: a CRC, which is none, made by the steps
    /// the ciphers take; the tag of a message, the encrypted bytes and
    /// their tag, whether a tag is right, and the text of one that is; whether two lists are the same; and where the first digit stands that is none. A
    /// place that comes to them is seen here, and read by whoever writes it down.
    /// </summary>
    [Fact]
    public void The_library_lets_go_of_a_secret_at_these_places()
    {
        var places = new List<string>();
        var function = "";
        foreach (var line in File.ReadLines(Path.Combine(CorpusTests.Root, "std", "std.kz")))
        {
            if (line.Length > 0 && char.IsLetter(line[0]) && line.Contains('(', StringComparison.Ordinal))
            {
                function = line[..line.IndexOf('(', StringComparison.Ordinal)].Split(' ')[^1];
            }

            if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                places.AddRange(Enumerable.Repeat(function, line.Split(".Declassify()").Length - 1));
            }
        }

        Assert.Equal("Crc32Folded HmacFinish HmacVerifySha256 FixedTimeEqual GcmEncrypted GcmEncrypted GcmEncrypted GcmDecrypted GcmDecrypted HexDecodeHidden", string.Join(' ', places));
    }

    /// <summary>
    /// H8: the time of a comparison and a choice on 64 secret bytes does not tell equal bytes from bytes that differ at the first, by the t test
    /// of the dudect tool (Reparaz, Balasch and Verbauwhede, 2017): two classes of input in a random order, the slowest tenth left out, and
    /// Welch's t of the two means. A loop that returns at the first byte that differs is the control, which the same measurement tells apart.
    /// </summary>
    [Fact]
    public void A_comparison_and_a_choice_on_secrets_take_the_same_time_for_every_value() => HoldTimes(toolchain.Runtime, "secret-time", """
        uint Hidden(Bytes left, Bytes right) {
            a = Secret(left)
            b = Secret(right)
            mut Secret<int> differs = Secret(0)
            for i in 0..<a.Count {
                differs = differs | (a[i] ^ b[i])
            }

            return Secret.Select(differs == 0, Secret(1U), Secret(2U)).Declassify()
        }

        Measure(counted, late, b => Hidden(counted, b))

        """, 1);

    /// <summary>
    /// H9: neither the bytes of a key nor the place where a wrong tag differs is in the time of a cipher or of the keyed hash, by the same t test:
    /// a key of zeros beside one of drawn bytes, for a message that is encrypted, one that its key opens, one that neither key opens and one that
    /// is signed, and a tag that differs in its first byte beside one that differs in its last. Once with the CPU's instructions and once without them.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_ciphers_and_the_keyed_hash_take_the_same_time_for_every_key(bool instructions)
    {
        var runtime = instructions ? toolchain.Runtime : ListTests.Edited(
            ("std/std.kz", "X86.Aes.IsSupported && X86.Pclmulqdq.IsSupported && X86.Ssse3.IsSupported", "false"),
            ("std/std.kz", "X86.Sha.IsSupported && X86.Sse41.IsSupported", "false"));
        HoldTimes(runtime, $"cipher-time-{instructions}", """
            Bytes Behind(Bytes key, Bytes text) {
                mut both = key
                for b in text {
                    both.Add(b)
                }

                return both
            }

            mut zeros = Bytes()
            mut drawn = Bytes()
            mut ulong state = 88172645463325252UL
            for i in 0..<32 {
                state = state ^ (state << 13)
                state = state ^ (state >> 7)
                state = state ^ (state << 17)
                zeros.Add(byte(0))
                drawn.Add(byte(state >> 40 & 0xFFUL))
            }

            nonce = counted[0..<12]
            none = Bytes()
            Measure(zeros, drawn, k => uint(AesGcm.Encrypt(k, nonce, counted, none).Count))
            // each key opens the message that stands behind it, which it wrote
            Measure(Behind(zeros, AesGcm.Encrypt(zeros, nonce, counted, none)), Behind(drawn, AesGcm.Encrypt(drawn, nonce, counted, none)), k => match AesGcm.Decrypt(k[0..<32], nonce, k[32..<k.Count], none) {
                Bytes b => uint(b.Count)
                Tampered => 0U
            })
            // each key tries a message of another one, which reads the whole of it and refuses it
            sealedText = AesGcm.Encrypt(counted[0..<32], nonce, counted, none)
            Measure(zeros, drawn, k => match AesGcm.Decrypt(k, nonce, sealedText, none) {
                Bytes b => uint(b.Count)
                Tampered => 1U
            })
            Measure(zeros, drawn, k => uint(Hmac.Sha256(k, counted).Count))
            tag = Hmac.Sha256(drawn, counted)
            mut first = tag
            first[0] = byte(first[0] ^ 1)
            mut last = tag
            last[31] = byte(last[31] ^ 1)
            Measure(first, last, t => Hmac.VerifySha256(drawn, counted, t) ? 1U : 2U)

            """, 5);
    }

    /// <summary>
    /// Holds what a program measures, <paramref name="count"/> calls of <c>Measure</c> with the two values of a secret, to one time for both, and
    /// the control, which it measures after them, to two: a comparison that returns at the first byte that differs.
    /// </summary>
    private void HoldTimes(CheckedRuntime runtime, string name, string measured, int count)
    {
        const string Text = """
            uint Early(Bytes a, Bytes b) {
                for i in 0..<a.Count {
                    if a[i] != b[i] {
                        return 2U
                    }
                }

                return 1U
            }

            void Measure(Bytes one, Bytes other, (Bytes) => uint work) {
                // one block for both classes, so that no address tells them apart
                mut Bytes right = one
                values = [one, other]
                mut List<long> ofSame = []
                mut List<long> ofDifferent = []
                mut uint draws = 2463534242U
                mut uint sum = 0U
                for i in 0..<40000 {
                    draws = draws ^ (draws << 13)
                    draws = draws ^ (draws >> 17)
                    draws = draws ^ (draws << 5)
                    chosen = int((draws >> 7) & 1U)
                    for k in 0..<right.Count {
                        right[k] = values[chosen][k]
                    }

                    start = instant.Now
                    for again in 0..<4 {
                        sum = sum +% work(right)
                    }

                    spent = start.Elapsed.WholeNanoseconds
                    if chosen == 0 {
                        ofSame.Add(spent)
                    } else {
                        ofDifferent.Add(spent)
                    }
                }

                for times in [ofSame, ofDifferent] {
                    mut sorted = times
                    sorted.Sort()
                    kept = sorted.Count * 9 / 10
                    mut double all = 0.0
                    mut double squares = 0.0
                    for t in sorted[0..<kept] {
                        all = all + double(t)
                        squares = squares + double(t) * double(t)
                    }

                    print("{kept} {all} {squares}")
                }

                print(sum)
            }

            mut counted = Bytes()
            for i in 0..<64 {
                counted.Add(byte(i * 3))
            }

            mut late = counted
            late[0] = byte(255)

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Text + measured + "Measure(counted, late, b => Early(counted, b))\n"), [], runtime, testBuild: false);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var program = toolchain.Build(compilation.Program, name);
        var seen = new List<string>();
        var open = Enumerable.Range(0, count).ToHashSet(); // the ones that no round has shown with one time for both values
        for (var round = 0; round < 3; round++)
        {
            var (code, output, error) = Toolchain.Run(program);
            Assert.Equal((0, "", 3 * count + 3), (code, error, output.Count));
            var times = Enumerable.Range(0, count + 1).Select(i => T(output[3 * i], output[3 * i + 1])).ToList();
            seen.Add($"t of the secrets {string.Join(", ", times.Take(count).Select(t => t.ToString("F1", CultureInfo.InvariantCulture)))}, of the control {times[count]:F1}");
            Assert.True(times[count] > Limit, $"the measurement does not tell the control apart: {seen[^1]}");
            open.RemoveWhere(i => times[i] < Limit);
            if (open.Count == 0)
            {
                return; // a machine that runs other tests beside it can shift one round, and code that follows the value shifts each
            }
        }

        Assert.Fail(string.Join("; ", seen));
    }

    /// <summary>The t above which two classes are told apart; dudect takes 10 for a proof on a quiet machine.</summary>
    private const double Limit = 10;

    /// <summary>Welch's t of two classes, each given as its count, the sum of its times and the sum of their squares.</summary>
    private static double T(string first, string second)
    {
        static (double Count, double Mean, double Variance) Of(string line)
        {
            var parts = line.Split(' ').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            var mean = parts[1] / parts[0];
            return (parts[0], mean, Math.Max(parts[2] / parts[0] - mean * mean, 0));
        }

        var (a, b) = (Of(first), Of(second));
        return Math.Abs(a.Mean - b.Mean) / Math.Sqrt(a.Variance / a.Count + b.Variance / b.Count + 1e-9);
    }
}
