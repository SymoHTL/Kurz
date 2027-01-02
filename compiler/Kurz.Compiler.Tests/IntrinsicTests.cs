using System.Globalization;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> R18's decisions of the emitter that no corpus case pins (section 13): a guarded block compiled as a function of its
/// own for its sets, called after a test of the CPU's word, which the module reads once; a test the build's CPU answers, constant,
/// with the branch it skips left out; a function such a block calls compiled again for its sets, and every function that copy
/// calls, the runtime's among them, while a function value is not; a run guarded by a class under <c>Arm</c> never reached on
/// x86-64, nor one under <c>X86</c> on an Arm machine; an intrinsic in <c>raw</c> without a test, a call of a function compiled for
/// its set; the ways out of a guarded block, under the allocator that makes every freed block inaccessible; every intrinsic giving
/// what .NET's gives; an element outside the lanes; and a call of copies in a guarded block begun in an argument of another, each
/// reading its own copies.
/// </summary>
public sealed partial class IntrinsicTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime, Cpu? cpu = null, params string[] grants) =>
        Builder.Compile(SourceText.FromString("program.kz", text), grants, runtime, testBuild: true, cpu: cpu is null ? null : () => cpu);

    private string Ir(string text, Cpu? cpu = null, params string[] grants)
    {
        var compilation = Compile(text, cpu is null ? toolchain.Runtime : toolchain.For(cpu), cpu, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program.Ir;
    }

    private (int Code, IReadOnlyList<string> Output, string Error) BuildAndRun(string text, CheckedRuntime runtime, string name, params string[] grants)
    {
        var compilation = Compile(text, runtime, null, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name));
    }

    [GeneratedRegex(@"^define [^@]*@(""[^""]*""|[\w.]+)\(.*?$", RegexOptions.Multiline)]
    private static partial Regex Definition();

    /// <summary>Each function the IR defines by its name, unquoted, with its line of <c>define</c> and its body up to its closing brace.</summary>
    private static Dictionary<string, (string Header, string Body)> Functions(string ir)
    {
        var functions = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (Match m in Definition().Matches(ir))
        {
            var end = Regex.Match(ir[m.Index..], @"\r?\n}").Index; // the IR ends its lines in CR LF on Windows
            functions[m.Groups[1].Value.Trim('"')] = (m.Value, ir.Substring(m.Index + m.Length, end - m.Length));
        }

        Assert.NotEmpty(functions);
        return functions;
    }

    /// <summary>The CPU of a build that names one with x86-64's baseline and the classes given.</summary>
    private static Cpu CpuWith(params string[] classes) => new("test", [.. Cpu.Baseline.Classes, .. classes], []);

    /// <summary>Whether this machine has the sets the runs below take the guarded paths of: SSE4.1, AES, PCLMULQDQ and, by cpuid's leaf 7, SHA.</summary>
    private static void HasTheSets() =>
        Assert.True(Sse41.IsSupported && Aes.IsSupported && Pclmulqdq.IsSupported && (X86Base.CpuId(7, 0).Ebx & (1 << 29)) != 0, "this machine lacks SSE4.1, AES, PCLMULQDQ or SHA, so the guarded paths are not run here");

    private const string Guarded = """
        v = Vector128.Create(1, 2, 3, 4)
        if X86.Sse41.IsSupported {
            print(X86.Sse41.Extract(v, 2))
        } else {
            print("plain")
        }

        """;

    [Fact]
    public void A_guarded_block_is_a_function_of_its_own_for_its_sets_called_after_a_test_of_the_word_the_module_reads_once()
    {
        var ir = Ir(Guarded);
        var functions = Functions(ir);
        var (header, body) = Assert.Single(functions, f => f.Key.StartsWith("f.main.guarded.", StringComparison.Ordinal)).Value;
        Assert.Contains("\"target-features\"=\"+sse,+sse2,+sse3,+sse4.1,+ssse3\"", header, StringComparison.Ordinal);
        Assert.Contains("extractelement <4 x i32>", body, StringComparison.Ordinal);
        var main = functions["kz.main"].Body;
        Assert.Contains("load i64, ptr @kz.cpu", main, StringComparison.Ordinal);
        Assert.Contains("and i64 ", main, StringComparison.Ordinal);
        Assert.Contains(", 524801", main, StringComparison.Ordinal); // SSE4.1's bit 19 with SSSE3's 9 and SSE3's 0 of ECX, leaf 1
        Assert.Contains("call i32 @\"f.main.guarded.", main, StringComparison.Ordinal);
        Assert.DoesNotContain("extractelement", main, StringComparison.Ordinal);
        Assert.DoesNotContain("target-features", functions["kz.main"].Header, StringComparison.Ordinal);
        var start = functions["main"].Body;
        Assert.True(start.IndexOf("call void @kz.cpu.read()", StringComparison.Ordinal) is >= 0 and var read && read < start.IndexOf(".Start", StringComparison.Ordinal), start);
        Assert.Contains("asm \"cpuid\"", functions["kz.cpu.read"].Body, StringComparison.Ordinal);

        // the right side of `&&` after a test is guarded too, as a function of its own: no intrinsic is called through a wrapper
        var right = Functions(Ir("v = Vector128.Create(1, 2, 3, 4)\nif X86.Sse41.IsSupported && X86.Sse41.Extract(v, 0) == 1 {\n    print(1)\n}\n"));
        Assert.Contains(right, f => f.Key.StartsWith("f.main.guarded.", StringComparison.Ordinal) && f.Value.Body.Contains("extractelement <4 x i32>", StringComparison.Ordinal));
        Assert.DoesNotContain(right.Keys, k => k.StartsWith("intrinsic.", StringComparison.Ordinal));
        Assert.DoesNotContain("extractelement", right["kz.main"].Body, StringComparison.Ordinal);

        // a program whose tests the baseline answers reads no word: SSE2 is in every x86-64 CPU
        Assert.DoesNotContain("@kz.cpu", Ir("print(1)\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("@kz.cpu", Ir("print(X86.Sse2.IsSupported)\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_guarded_side_of_a_conditional_is_named_at_the_line_of_the_statement_that_holds_it()
    {
        // T40, R18: a side the condition guards is a guarded block's function, which carries the line of the statement that queued it,
        // line 2 here, and not line 3, where the side stands after the `?` (L4)
        var functions = Functions(Ir("v = Vector128.Create(1, 2, 3, 4)\nx = X86.Sse41.IsSupported ?\n    X86.Sse41.Extract(v, 2) :\n    0\nprint(x)\n"));
        var side = Assert.Single(functions, f => f.Key.StartsWith("f.main.guarded.", StringComparison.Ordinal));
        Assert.StartsWith("f.main.guarded.2.", side.Key, StringComparison.Ordinal);
        Assert.Contains("extractelement <4 x i32>", side.Value.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_guarded_blocks_function_is_named_after_the_function_it_stands_in_in_the_trace_and_in_the_line_tables()
    {
        // section 13: `<function>.guarded`, in the pattern of a lambda's `main.lambda`, in the trace and in the line tables alike;
        // section 13: a guarded block written in one adds its own mark, `Doubler.Twice.guarded.guarded`; section 13, assumed: a lambda
        // written in a guarded block is named after the function the block stands in, as its symbol is; `Pick` takes its value from a
        // list, not from the command line, which the runtime of Windows does not give (S11)
        HasTheSets();
        const string text = """
            int Pick(int n) {
                v = Vector128.Create(n, 2, 3, 4)
                if X86.Sse41.IsSupported {
                    x = X86.Sse41.Extract(v, 0)
                    if x > 2 {
                        throw "lane 0 too big"
                    }

                    return x
                }

                return n
            }

            int Apply((int) => int f, int n) => f(n)

            if X86.Sse41.IsSupported {
                print(Apply(y => y + 1, 1))
            }

            class Doubler {
                pub int Twice(int n) {
                    if X86.Sse41.IsSupported {
                        if X86.Sha.IsSupported {
                            return X86.Sse41.Extract(Vector128.Create(n, n, n, n), 0) * 2
                        }

                        return X86.Sse41.Extract(Vector128.Create(n, n, n, n), 0) * 2
                    }

                    return n * 2
                }
            }

            print(Doubler().Twice(1))
            print(Apply(x => {
                if X86.Sse41.IsSupported {
                    return X86.Sse41.Extract(Vector128.Create(x, x, x, x), 1)
                }

                return x
            }, 3))

            values = [6]
            print(Pick(values[0]))

            """;
        var ir = Ir(text);
        var names = Regex.Matches(ir, @"!DISubprogram\(name: ""([^""]*)"", linkageName: ""([^""]*)""")
            .Where(m => m.Groups[2].Value.Contains(".guarded", StringComparison.Ordinal) || m.Groups[2].Value.Contains(".lambda", StringComparison.Ordinal))
            .Select(m => $"{Regex.Replace(m.Groups[2].Value, @"^f\.|(\.[0-9]+)+$", string.Empty)} {m.Groups[1].Value}") // the symbol as the trace shows it, and the name
            .Distinct()
            .Order(StringComparer.Ordinal);
        Assert.Equal(
            "Doubler.Twice.guarded Doubler.Twice.guarded, Doubler.Twice.guarded.guarded Doubler.Twice.guarded.guarded, Pick.guarded Pick.guarded, main.guarded main.guarded, main.lambda main.lambda, main.lambda.guarded main.lambda.guarded",
            string.Join(", ", names));
        // the block guarded by `X86.Sha` in the one of `Doubler.Twice` is a function of its own under a name of its own, so each of the two
        // names is one function's
        int Subprograms(string name) => Regex.Matches(ir, $@"!DISubprogram\(name: ""{Regex.Escape(name)}"", linkageName: ""[^""]*""").Select(m => m.Value).Distinct().Count();
        Assert.Equal(1, Subprograms("Doubler.Twice.guarded"));
        Assert.Equal(1, Subprograms("Doubler.Twice.guarded.guarded"));

        Ran(
            Toolchain.Run(toolchain.Build(Compile(text, toolchain.Runtime).Program!, "guarded-trace-name"), null), // the trace on
            1,
            ["2", "2", "3"],
            "error: thrown at program.kz:6:\nlane 0 too big\n"
            + (OperatingSystem.IsLinux() ? "  at Pick.guarded in program.kz:6\n  at Pick in program.kz:3\n  at main in program.kz:45\n" : string.Empty));
    }

    [Fact]
    public void A_trace_and_the_line_tables_name_a_copy_for_a_set_as_its_function()
    {
        // section 13, assumed, issue K1100: the copies of `Half` and `Through` that the block calls stand in the trace under the names in
        // the source, one called by the other among them, though their symbols name the set
        HasTheSets();
        const string text = """
            int Half(int n) {
                return 10 / n
            }

            int Through(int n) {
                return Half(n) + 1
            }

            zero = 0
            if X86.Sse41.IsSupported {
                print(Half(5))
                print(Through(zero))
            }

            """;
        var ir = Ir(text);
        Assert.Contains("!DISubprogram(name: \"Half\", linkageName: \"f.Half.1.for.X86.Sse41\"", ir, StringComparison.Ordinal);
        Assert.Contains("!DISubprogram(name: \"Through\", linkageName: \"f.Through.5.for.X86.Sse41\"", ir, StringComparison.Ordinal);
        Ran(
            Toolchain.Run(toolchain.Build(Compile(text, toolchain.Runtime).Program!, "copy-trace-name"), null), // the trace on
            1,
            ["2"],
            "error: divide-by-zero at program.kz:2\n"
            + (OperatingSystem.IsLinux() ? "  at Half in program.kz:2\n  at Through in program.kz:6\n  at main.guarded in program.kz:12\n  at main in program.kz:10\n" : string.Empty));
    }

    [Fact]
    public void Where_the_build_names_a_cpu_that_has_the_set_the_test_is_true_and_the_else_is_dropped()
    {
        var named = Ir(Guarded, CpuWith("X86.Sse3", "X86.Ssse3", "X86.Sse41"));
        Assert.DoesNotContain("@kz.cpu", named, StringComparison.Ordinal);
        Assert.DoesNotContain("guarded", named, StringComparison.Ordinal);
        Assert.DoesNotContain("plain", named, StringComparison.Ordinal);
        Assert.Contains("extractelement <4 x i32>", Functions(named)["kz.main"].Body, StringComparison.Ordinal);

        // the positive control: the baseline keeps the else, and a CPU without SSE4.1 does too
        Assert.Contains("plain", Ir(Guarded), StringComparison.Ordinal);
        Assert.Contains("plain", Ir(Guarded, CpuWith("X86.Sse3", "X86.Ssse3")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_named_cpu_reaches_clang_and_a_guarded_function_carries_its_features_in_front_of_the_blocks()
    {
        // a function's features replace those the driver passes for the CPU clang was given, so a block's function names the driver's
        // first and its sets' after them
        const string text = "v = Vector128.Create(uint(1))\nif X86.Sha.IsSupported {\n    print(X86.Sha.Sha256MessageSchedule1(v, v).GetElement(0))\n}\n";
        var made = Compile(text, toolchain.Runtime, new Cpu("made", Cpu.Baseline.Classes, ["+cx16", "-avx512f"])).Program!;
        Assert.Equal("-march=made", made.CpuFlag);
        var header = Assert.Single(Functions(made.Ir), f => f.Key.StartsWith("f.main.guarded.", StringComparison.Ordinal)).Value.Header;
        Assert.Contains("\"target-features\"=\"+cx16,-avx512f,+sha,+sse,+sse2\"", header, StringComparison.Ordinal);
        Assert.Null(Compile(text, toolchain.Runtime).Program!.CpuFlag);

        // `native` as clang describes this machine, which has SHA: the test is `true`, clang gets the CPU, and the program runs
        HasTheSets();
        var native = Compile(text, toolchain.Runtime, toolchain.Clang.DescribeCpu("native", x86: true, out _)).Program!;
        Assert.Equal("-march=native", native.CpuFlag);
        Assert.DoesNotContain("load i64, ptr @kz.cpu", native.Ir, StringComparison.Ordinal); // the start check reads the CPU, and no test reads the word

        // a SHA instruction has no VEX form, so on a CPU with AVX a run of statements a test of `X86.Sha` guards starts by cleaning the
        // upper halves of the YMM registers, once; on a CPU without AVX nothing does
        Assert.True(System.Runtime.Intrinsics.X86.Avx.IsSupported, "this machine lacks AVX, so `native` has no VEX form to clean up after");
        var main = Functions(native.Ir)["kz.main"].Body;
        Assert.True(main.IndexOf("call void @llvm.x86.avx.vzeroupper()", StringComparison.Ordinal) is >= 0 and var clean && clean < main.IndexOf("@llvm.x86.sha256msg1", StringComparison.Ordinal), main);
        Assert.Equal(1, main.Split("vzeroupper").Length - 1);
        Assert.DoesNotContain("vzeroupper", made.Ir, StringComparison.Ordinal);
        Ran(Toolchain.Run(toolchain.Build(native, "intrinsic-native")), 0, [(1u + (uint.RotateRight(1u, 7) ^ uint.RotateRight(1u, 18) ^ (1u >> 3))).ToString(CultureInfo.InvariantCulture)], "");
    }

    [Fact]
    public void On_a_cpu_with_avx_a_run_a_test_of_sha_guards_cleans_the_upper_halves_once_and_a_function_it_calls_does_not()
    {
        // under `native`, on this machine with AVX, the first statement of a run that a test of `X86.Sha` guards is preceded by
        // `vzeroupper`: once a run, not before each statement, not in a function the run calls, which a loop may run, and not for a run
        // another class guards; the code after a run that cleaned cleans again, since another path may reach it
        const string text = """
            Vector128<uint> Next(Vector128<uint> w) {
                mut Vector128<uint> next = w
                raw {
                    next = X86.Sha.Sha256MessageSchedule1(w, w)
                }

                return next
            }

            void Twice(Vector128<uint> u, bool first) {
                if first {
                    if X86.Sha.IsSupported {
                        print(X86.Sha.Sha256MessageSchedule1(u, u).GetElement(0))
                    }
                }

                if !X86.Sha.IsSupported {
                    return
                }

                print(X86.Sha.Sha256MessageSchedule1(u, u).GetElement(1))
            }

            n = Vector128.Create(1, 2, 3, 4)
            if X86.Sse41.IsSupported {
                print(X86.Sse41.Extract(n, 1))
            }

            mut v = Vector128.Create(uint(1))
            if X86.Sha.IsSupported {
                mut i = 0
                while i < 3 {
                    v = Next(v)
                    i = i + 1
                }

                print(v.GetElement(0))
            }

            Twice(v, true)

            """;
        HasTheSets();
        Assert.True(System.Runtime.Intrinsics.X86.Avx.IsSupported, "this machine lacks AVX, so `native` has no VEX form to clean up after");
        var native = Compile(text, toolchain.Runtime, toolchain.Clang.DescribeCpu("native", x86: true, out _), "raw").Program!;
        var functions = Functions(native.Ir);
        static int Cleans(string body) => body.Split("call void @llvm.x86.avx.vzeroupper()").Length - 1;
        Assert.Equal(1, Cleans(functions["kz.main"].Body));
        Assert.Equal(0, Cleans(Assert.Single(functions, f => f.Key.StartsWith("f.Next.", StringComparison.Ordinal)).Value.Body));
        Assert.Equal(2, Cleans(Assert.Single(functions, f => f.Key.StartsWith("f.Twice.", StringComparison.Ordinal)).Value.Body));
        static uint Sigma0(uint x) => uint.RotateRight(x, 7) ^ uint.RotateRight(x, 18) ^ (x >> 3);
        var x = 1u;
        for (var i = 0; i < 3; i++)
        {
            x = unchecked(x + Sigma0(x));
        }

        var y = unchecked(x + Sigma0(x)).ToString(CultureInfo.InvariantCulture);
        Ran(Toolchain.Run(toolchain.Build(native, "intrinsic-clean")), 0, ["2", x.ToString(CultureInfo.InvariantCulture), y, y], "");
    }

    [Fact]
    public void A_function_a_guarded_block_calls_is_compiled_again_for_its_sets_with_every_function_it_calls_but_a_function_value()
    {
        const string text = """
            int Inner(Vector128<int> lanes) {
                if X86.Sse41.IsSupported {
                    return X86.Sse41.Extract(lanes, 1)
                }

                return lanes.GetElement(1)
            }

            int Outer(Vector128<int> lanes) => Inner(lanes)

            int Counted() {
                mut m = Map<int, int>()
                m[7] = 1
                return m.Count
            }

            v = Vector128.Create(1, 2, 3, 4)
            seven = () => 7
            print(Outer(v))
            if X86.Sse41.IsSupported {
                print(Outer(v) + seven() + Counted())
                made = () => X86.Sse41.Extract(Vector128.Create(5, 6, 7, 8), 0)
                print(made())
            }

            """;
        var functions = Functions(Ir(text));
        const string Features = "\"target-features\"=\"+sse,+sse2,+sse3,+sse4.1,+ssse3\"";
        foreach (var name in new[] { "f.Inner.1", "f.Outer.9" })
        {
            Assert.DoesNotContain("target-features", functions[name].Header, StringComparison.Ordinal);
            Assert.Contains(Features, functions[name + ".for.X86.Sse41"].Header, StringComparison.Ordinal);
        }

        // the copy's own test is `true`: no read of the word, no block of its own; the plain function tests and calls its block
        Assert.DoesNotContain("@kz.cpu", functions["f.Inner.1.for.X86.Sse41"].Body, StringComparison.Ordinal);
        Assert.DoesNotContain("guarded", functions["f.Inner.1.for.X86.Sse41"].Body, StringComparison.Ordinal);
        Assert.Contains("load i64, ptr @kz.cpu", functions["f.Inner.1"].Body, StringComparison.Ordinal);
        Assert.Contains("call i32 @\"f.Inner.guarded.", functions["f.Inner.1"].Body, StringComparison.Ordinal);

        // the runtime's functions the block reaches are copied too (the copy is transitive)
        Assert.Contains(functions, f => f.Key.StartsWith("rt.common.Print.", StringComparison.Ordinal) && f.Key.EndsWith(".for.X86.Sse41", StringComparison.Ordinal));

        // a lambda the block calls through its value is compiled once, for what it was made in: the one made outside for the CPU
        // alone, the one made in the block for the block's sets, with its intrinsic in place
        var lambdas = functions.Where(f => f.Key.Contains(".lambda.", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lambdas.Count);
        var made = Assert.Single(lambdas, f => f.Value.Header.Contains(Features, StringComparison.Ordinal));
        Assert.Contains("extractelement <4 x i32>", made.Value.Body, StringComparison.Ordinal);
        Assert.Single(lambdas, f => !f.Value.Header.Contains("target-features", StringComparison.Ordinal));

        // nothing else carries features: not the helpers a copy calls (retain, release), nor any function a copy is not of
        var featured = functions.Where(f => f.Value.Header.Contains("target-features", StringComparison.Ordinal)).Select(f => f.Key).ToList();
        Assert.All(featured, name => Assert.True(name.EndsWith(".for.X86.Sse41", StringComparison.Ordinal) || name.Contains(".guarded.", StringComparison.Ordinal) || name == made.Key, name));
        Assert.Contains(featured, name => name.Contains(".guarded.", StringComparison.Ordinal));

        // and none of the others calls a copy: a helper serves every caller, so what it calls is compiled for the CPU alone, the map's
        // helpers among them, which the copy of `Counted` is the first to call
        Assert.All(functions.Where(f => !featured.Contains(f.Key)), f => Assert.False(f.Value.Body.Contains(".for.", StringComparison.Ordinal), f.Key));
        Assert.Contains(featured, name => functions[name].Body.Contains(".for.", StringComparison.Ordinal));
        Assert.Contains("f.Counted.11.for.X86.Sse41", featured);
        Assert.Contains(functions.Keys, k => k.StartsWith("set.", StringComparison.Ordinal));
        Assert.Contains(functions.Keys, k => k.StartsWith("retain.", StringComparison.Ordinal) || k.StartsWith("release.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_test_of_a_class_under_arm_is_false_on_x86_64_and_what_it_guards_is_not_compiled()
    {
        const string text = """
            v = Vector128.Create(1, 2, 3, 4)
            if Arm.AdvSimd.IsSupported {
                print(Arm.AdvSimd.Add(v, v).GetElement(0))
            } else {
                print("x86")
            }

            while Arm.AdvSimd.IsSupported && Arm.AdvSimd.Add(v, v).GetElement(1) == 4 {
                print(Arm.AdvSimd.Add(v, v).GetElement(2))
            }

            if !Arm.AdvSimd.IsSupported {
                print("done")
                return
            }

            print(Arm.AdvSimd.Add(v, v).GetElement(3))

            """;
        var ir = Ir(text);
        Assert.DoesNotContain("@kz.cpu", ir, StringComparison.Ordinal);
        Assert.DoesNotContain("guarded", ir, StringComparison.Ordinal);
        Assert.DoesNotContain("add <4 x i32>", ir, StringComparison.Ordinal);
        var compilation = Compile(text, toolchain.Runtime);
        Ran(Toolchain.Run(toolchain.Build(compilation.Program!, "intrinsic-arm")), 0, ["x86", "done"], "");
    }

    [Fact]
    public void On_an_arm_machine_a_run_and_a_right_side_that_a_test_of_an_x86_class_guards_are_never_reached()
    {
        // a run guarded behind a condition that is not tests alone, and the right side of `&&` that a test guards, compiled for an Arm
        // machine, where the test is false, as a run guarded by a class under `Arm` is on x86-64; and the standard library's SHA-256,
        // whose blocks a test of each architecture's class guards, for Arm's instructions alone; on x86-64 without SSE4.1 the same program
        // compiles each as a guarded block's function
        const string text = """
            v = Vector128.Create(1, 2, 3, 4)
            n = 3
            if n > 2 && X86.Sse41.IsSupported {
                print(X86.Sse41.Extract(v, 2))
            }

            print(n > 2 && X86.Sse41.IsSupported && X86.Sse41.Extract(v, 2) == 3)
            print(Sha256.Hash(Bytes()).Count)

            """;
        var arm = Ir(text, Cpu.ArmBaseline);
        Assert.DoesNotContain("f.main.guarded", arm, StringComparison.Ordinal);
        Assert.DoesNotContain("X86", arm, StringComparison.Ordinal);
        Assert.DoesNotContain("llvm.x86", arm, StringComparison.Ordinal);
        Assert.Contains("@llvm.aarch64.crypto.sha256h(", arm, StringComparison.Ordinal);
        Assert.Equal("\"+sha2\"", string.Join(' ', Regex.Matches(arm, "\"target-features\"=(\"[^\"]*\")").Select(m => m.Groups[1].Value).Distinct()));
        Assert.Equal(2, Regex.Count(Ir(text, Cpu.Baseline), @"call i32 @""f\.main\.guarded\."));
    }

    [Fact]
    public void On_an_arm_machine_a_test_of_an_x86_class_is_false_and_one_of_adv_simd_which_every_arm_cpu_has_is_true()
    {
        var ir = Ir(Guarded, Cpu.ArmBaseline);
        Assert.DoesNotContain("@kz.cpu", ir, StringComparison.Ordinal);
        Assert.DoesNotContain("guarded", ir, StringComparison.Ordinal);
        Assert.Contains("plain", ir, StringComparison.Ordinal);
        var arm = Ir("v = Vector128.Create(1, 2, 3, 4)\nif Arm.AdvSimd.IsSupported {\n    print(Arm.AdvSimd.Add(v, v).GetElement(0))\n} else {\n    print(\"no vectors\")\n}\n", Cpu.ArmBaseline);
        Assert.Contains("add <4 x i32>", arm, StringComparison.Ordinal);
        Assert.DoesNotContain("@kz.cpu", arm, StringComparison.Ordinal);
        Assert.DoesNotContain("guarded", arm, StringComparison.Ordinal);
        Assert.DoesNotContain("no vectors", arm, StringComparison.Ordinal);
    }

    [Fact]
    public void An_intrinsic_in_raw_without_a_test_is_a_call_of_a_function_compiled_for_its_set_and_one_of_the_baseline_stands_in_place()
    {
        const string text = "v = Vector128.Create(1, 2, 3, 4)\nraw {\n    print(X86.Sse41.Extract(v, 2))\n    print(X86.Sse2.Add(v, v).GetElement(3))\n}\n";
        var functions = Functions(Ir(text, null, "raw"));
        var wrapper = Assert.Single(functions, f => f.Key.StartsWith("intrinsic.", StringComparison.Ordinal));
        Assert.Equal("intrinsic.X86.Sse41.Extract(Vector128<int> value, byte index).2", wrapper.Key);
        Assert.Contains("\"target-features\"=\"+sse,+sse2,+sse3,+sse4.1,+ssse3\"", wrapper.Value.Header, StringComparison.Ordinal);
        Assert.Contains("call i32 @\"intrinsic.X86.Sse41.Extract", functions["kz.main"].Body, StringComparison.Ordinal);
        Assert.Contains("add <4 x i32>", functions["kz.main"].Body, StringComparison.Ordinal);
        HasTheSets();
        Ran(BuildAndRun(text, toolchain.Runtime, "intrinsic-raw", "raw"), 0, ["3", "8"], "");

        // on an Arm machine no function of the set can be compiled: the intrinsic is refused, as one of a class under `Arm` is on x86-64
        var arm = Compile(text, toolchain.For(Cpu.ArmBaseline), Cpu.ArmBaseline, "raw");
        Assert.Null(arm.Program);
        var d = Assert.Single(arm.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 3, "`X86.Sse41.Extract` outside a test of `X86.Sse41.IsSupported`, which the target does not have (R18)"), (d.Kind, d.Line, d.Message));
    }

    [Fact]
    public void A_break_with_a_value_out_of_a_guarded_block_is_not_supported_at_the_break()
    {
        // C11: the value of `break v` goes into a slot of the function the `loop` stands in, which the function of a guarded block does
        // not hold, so the build says `not supported` at the `break`, a form it does not lower (compiler/README.md); the same `loop` whose
        // `break v` stands outside the guarded block builds
        const string text = "x = loop {\n    if X86.Sse41.IsSupported {\n        break 1\n    }\n    break 2\n}\nprint(x)\n";
        var refused = Compile(text, toolchain.For(Cpu.Baseline), Cpu.Baseline);
        Assert.Null(refused.Program);
        var d = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 3, "a `break` with a value out of a guarded block (C11)"), (d.Kind, d.Line, d.Message));
        Assert.NotNull(Compile(text.Replace("break 1", "print(1)", StringComparison.Ordinal), toolchain.For(Cpu.Baseline), Cpu.Baseline).Program); // the positive control
    }

    [Fact]
    public void A_jump_with_a_label_out_of_a_guarded_block_reaches_the_loop_around_it_and_no_loop_further_out()
    {
        // C12: a guarded block's function holds the loop around its call as one entry, so that `continue inner` and `break inner` to that
        // loop build and run under the fenced allocator, and a jump to a loop further out is `not supported` at the jump, a form the build
        // does not lower (compiler/README.md)
        const string text = "outer: for i in 1..2 {\n    inner: for j in 1..4 {\n        if X86.Sse41.IsSupported {\n            if j == 2 {\n                continue inner\n            }\n\n            if j == 4 {\n                break inner\n            }\n        }\n\n        print(i * 10 + j)\n    }\n}\n";
        HasTheSets();
        Ran(BuildAndRun(text, ListTests.Fenced, "label-guarded"), 0, ["11", "13", "21", "23"], "");
        var refused = Compile(text.Replace("break inner", "break outer", StringComparison.Ordinal), toolchain.For(Cpu.Baseline), Cpu.Baseline);
        Assert.Null(refused.Program);
        var d = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 9), (d.Kind, d.Line));
        Assert.Contains("(C12)", d.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_guarded_block_leaves_by_return_break_and_continue_and_holds_what_it_reads_under_the_fenced_allocator()
    {
        // `Pick` breaks and continues its loop from the block; `Name` returns a string it made after a test that leaves; the right
        // sides of `&&` and `||`, an `else if` and a lambda are guarded; a block inside a block adds SHA to SSE4.1
        const string text = """
            int Pick(List<int> xs) {
                mut total = 0
                for x in xs {
                    if X86.Sse41.IsSupported {
                        if x == 3 {
                            continue
                        }

                        if x == 6 {
                            break
                        }

                        Vector128<int> v = Vector128.Create(x, x + 1, x + 2, x + 3)
                        total = total + X86.Sse41.Extract(v, 3)
                    }
                }

                return total
            }

            string Name(int n) {
                if !X86.Ssse3.IsSupported {
                    return "none"
                }

                mut s = "lanes"
                Vector128<byte> v = X86.Ssse3.Shuffle(Vector128.Create(byte(n)), Vector128.Create(byte(0)))
                s = "{s} {v.GetElement(15)}"
                return s
            }

            print(Pick([1, 2, 3, 4, 5, 6, 7]))
            print(Name(7))
            u = Vector128.Create(1, 2, 3, 4)
            if X86.Sse41.IsSupported && X86.Sse41.Extract(u, 0) == 1 {
                print("and")
            }

            if !X86.Sse41.IsSupported || X86.Sse41.Extract(u, 1) == 2 {
                print("or")
            }

            if X86.Sse41.IsSupported {
                print(from x in [1, 2, 3] where X86.Sse41.Extract(Vector128.Create(x, x, x, x), 0) > 1 count)
            }

            if !X86.Sse41.IsSupported {
                print("old")
            } else if X86.Aes.IsSupported {
                print(X86.Aes.Encrypt(u.AsByte(), u.AsByte()).GetElement(0))
            }

            if X86.Sse41.IsSupported {
                if X86.Sha.IsSupported {
                    print(X86.Sse41.Extract(X86.Sha.Sha256MessageSchedule1(u.AsUInt32(), u.AsUInt32()), 0))
                }
            }

            """;
        HasTheSets();
        var aes = Aes.Encrypt(Vector128.Create(1, 2, 3, 4).AsByte(), Vector128.Create(1, 2, 3, 4).AsByte()).GetElement(0);

        // SHA256MSG1's first word: W0 + σ0(W1), with W0 = 1 and W1 = 2 (Intel's guide)
        var schedule = 1u + (uint.RotateRight(2u, 7) ^ uint.RotateRight(2u, 18) ^ (2u >> 3));
        Ran(BuildAndRun(text, ListTests.Fenced, "intrinsic-flow"), 0, ["24", "lanes 7", "and", "or", "2", aes.ToString(CultureInfo.InvariantCulture), schedule.ToString(CultureInfo.InvariantCulture)], "");
    }

    [Fact]
    public void Every_intrinsic_gives_what_dotnets_gives_on_the_same_lanes()
    {
        var a = Vector128.Create(Enumerable.Range(0, 16).Select(i => (byte)((i * 37 + 11) % 256)).ToArray());
        var b = Vector128.Create(Enumerable.Range(0, 16).Select(i => (byte)((i * 53 + 200) % 256)).ToArray());
        // a with five bytes of b, so that some lanes of each width are equal to a's and some are not
        var c = Vector128.Create(Enumerable.Range(0, 16).Select(i => i is 0 or 3 or 9 or 10 or 15 ? b.GetElement(i) : a.GetElement(i)).ToArray());
        static string Bytes(Vector128<byte> v) => string.Concat(Enumerable.Range(0, 16).Select(i => " " + v.GetElement(i).ToString(CultureInfo.InvariantCulture)));
        static string Create(Vector128<byte> v) => "Vector128.Create(" + string.Join(", ", Enumerable.Range(0, 16).Select(i => $"byte({v.GetElement(i).ToString(CultureInfo.InvariantCulture)})")) + ")";
        var text = $$"""
            string Lanes(Vector128<byte> v) {
                mut s = ""
                for i in 0..<16 {
                    s = "{s} {v.GetElement(i)}"
                }

                return s
            }

            a = {{Create(a)}}
            b = {{Create(b)}}
            c = {{Create(c)}}
            print(Lanes(a))
            print(Lanes(Vector128.Create(byte(9))))
            if X86.Sse2.IsSupported {
                print(Lanes(X86.Sse2.Add(a, b)))
                print(Lanes(X86.Sse2.Add(a.AsInt64(), b.AsInt64()).AsByte()))
                print(Lanes(X86.Sse2.Shuffle(a.AsUInt32(), 0x1B).AsByte()))
                print(Lanes(X86.Sse2.Shuffle(a.AsInt32(), 0xB1).AsByte()))
                print(X86.Sse2.Add(Vector128.Create(2147483647, 0, 0, 0), Vector128.Create(1, 0, 0, 0)).GetElement(0))
                print(X86.Sse2.Add(Vector128.Create(1.5, 2.25), Vector128.Create(0.25, 0.5)).GetElement(1) == 2.75)
                print(Lanes(X86.Sse2.CompareEqual(a, c)))
                print(Lanes(X86.Sse2.CompareEqual(a.AsSByte(), c.AsSByte()).AsByte()))
                print(Lanes(X86.Sse2.CompareEqual(a.AsInt16(), c.AsInt16()).AsByte()))
                print(Lanes(X86.Sse2.CompareEqual(a.AsUInt16(), c.AsUInt16()).AsByte()))
                print(Lanes(X86.Sse2.CompareEqual(a.AsInt32(), c.AsInt32()).AsByte()))
                print(Lanes(X86.Sse2.CompareEqual(a.AsUInt32(), c.AsUInt32()).AsByte()))
                print(Lanes(X86.Sse2.And(a, b)))
                print(Lanes(X86.Sse2.And(a.AsInt64(), b.AsInt64()).AsByte()))
                print(Lanes(X86.Sse2.Xor(a, b)))
                print(Lanes(X86.Sse2.Xor(a.AsUInt64(), b.AsUInt64()).AsByte()))
                print(X86.Sse2.MoveMask(a))
                print(X86.Sse2.MoveMask(b.AsSByte()))
                print(X86.Sse2.MoveMask(X86.Sse2.CompareEqual(a, c)))
                print(Lanes(X86.Sse2.ShiftLeftLogical128BitLane(a, 0)))
                print(Lanes(X86.Sse2.ShiftLeftLogical128BitLane(a, 4)))
                print(Lanes(X86.Sse2.ShiftLeftLogical128BitLane(a.AsInt32(), 15).AsByte()))
                print(Lanes(X86.Sse2.ShiftLeftLogical128BitLane(a.AsUInt64(), 16).AsByte()))
                print(Lanes(X86.Sse2.ShiftLeftLogical128BitLane(a.AsSByte(), 255).AsByte()))
                print(Lanes(X86.Sse2.ShiftRightLogical128BitLane(a, 0)))
                print(Lanes(X86.Sse2.ShiftRightLogical128BitLane(a, 3)))
                print(Lanes(X86.Sse2.ShiftRightLogical128BitLane(a.AsUInt16(), 15).AsByte()))
                print(Lanes(X86.Sse2.ShiftRightLogical128BitLane(a.AsInt64(), 16).AsByte()))
                print(Lanes(X86.Sse2.ShiftRightLogical128BitLane(a.AsUInt32(), 200).AsByte()))
            }

            print(Vector256.Create(1, 2, 3, 4, 5, 6, 7, 8).GetElement(7))
            print(Vector256.Create(byte(1)).AsUInt64().GetElement(3))
            mut Vector128<uint> words = Vector128.Create(uint(1), uint(2), uint(3), uint(4))
            raw {
                uint* p = Ptr<uint>(&words)
                X86.Sse2.Store(p, X86.Sse2.Add(X86.Sse2.LoadVector128(p), X86.Sse2.LoadVector128(p)))
            }

            print(words.GetElement(3))
            if X86.Sse41.IsSupported && X86.Aes.IsSupported {
                print(Lanes(X86.Ssse3.Shuffle(a, b)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 0)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 4)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 16)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 20)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 31)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 32)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 40)))
                print(Lanes(X86.Ssse3.AlignRight(a, b, 255)))
                print(Lanes(X86.Ssse3.AlignRight(a.AsUInt32(), b.AsUInt32(), 12).AsByte()))
                print(X86.Sse41.Extract(a, 13))
                print(X86.Sse41.Extract(a.AsInt32(), 2))
                print(X86.Sse41.Extract(a.AsUInt32(), 3))
                print(X86.Sse41.Extract(a.AsSingle(), 1) == a.AsSingle().GetElement(1))
                print(Lanes(X86.Sse41.Blend(a.AsUInt16(), b.AsUInt16(), 0xA5).AsByte()))
                print(Lanes(X86.Aes.Encrypt(a, b)))
                print(Lanes(X86.Aes.EncryptLast(a, b)))
                print(Lanes(X86.Aes.Decrypt(a, b)))
                print(Lanes(X86.Aes.DecryptLast(a, b)))
                print(Lanes(X86.Aes.InverseMixColumns(a)))
                print(Lanes(X86.Aes.KeygenAssist(a, 0x1B)))
            }

            if X86.Pclmulqdq.IsSupported {
                print(Lanes(X86.Pclmulqdq.CarrylessMultiply(a.AsInt64(), b.AsInt64(), 0x00).AsByte()))
                print(Lanes(X86.Pclmulqdq.CarrylessMultiply(a.AsInt64(), b.AsInt64(), 0x01).AsByte()))
                print(Lanes(X86.Pclmulqdq.CarrylessMultiply(a.AsUInt64(), b.AsUInt64(), 0x10).AsByte()))
                print(Lanes(X86.Pclmulqdq.CarrylessMultiply(a.AsUInt64(), b.AsUInt64(), 0x11).AsByte()))
            }

            """;
        HasTheSets();
        string[] expected =
        [
            Bytes(a),
            Bytes(Vector128.Create((byte)9)),
            Bytes(Sse2.Add(a, b)),
            Bytes(Sse2.Add(a.AsInt64(), b.AsInt64()).AsByte()),
            Bytes(Sse2.Shuffle(a.AsUInt32(), 0x1B).AsByte()),
            Bytes(Sse2.Shuffle(a.AsInt32(), 0xB1).AsByte()),
            Sse2.Add(Vector128.Create(int.MaxValue, 0, 0, 0), Vector128.Create(1, 0, 0, 0)).GetElement(0).ToString(CultureInfo.InvariantCulture), // the lanes wrap, as C#'s
            "true",
            Bytes(Sse2.CompareEqual(a, c)),
            Bytes(Sse2.CompareEqual(a.AsSByte(), c.AsSByte()).AsByte()),
            Bytes(Sse2.CompareEqual(a.AsInt16(), c.AsInt16()).AsByte()),
            Bytes(Sse2.CompareEqual(a.AsUInt16(), c.AsUInt16()).AsByte()),
            Bytes(Sse2.CompareEqual(a.AsInt32(), c.AsInt32()).AsByte()),
            Bytes(Sse2.CompareEqual(a.AsUInt32(), c.AsUInt32()).AsByte()),
            Bytes(Sse2.And(a, b)),
            Bytes(Sse2.And(a.AsInt64(), b.AsInt64()).AsByte()),
            Bytes(Sse2.Xor(a, b)),
            Bytes(Sse2.Xor(a.AsUInt64(), b.AsUInt64()).AsByte()),
            Sse2.MoveMask(a).ToString(CultureInfo.InvariantCulture),
            Sse2.MoveMask(b.AsSByte()).ToString(CultureInfo.InvariantCulture),
            Sse2.MoveMask(Sse2.CompareEqual(a, c)).ToString(CultureInfo.InvariantCulture), // 0x79F6: the eleven bytes c kept
            Bytes(a),
            Bytes(Sse2.ShiftLeftLogical128BitLane(a, 4)),
            Bytes(Sse2.ShiftLeftLogical128BitLane(a.AsInt32(), 15).AsByte()),
            Bytes(Vector128<byte>.Zero),
            Bytes(Vector128<byte>.Zero),
            Bytes(a),
            Bytes(Sse2.ShiftRightLogical128BitLane(a, 3)),
            Bytes(Sse2.ShiftRightLogical128BitLane(a.AsUInt16(), 15).AsByte()),
            Bytes(Vector128<byte>.Zero),
            Bytes(Vector128<byte>.Zero),
            "8",
            "72340172838076673",
            "8",
            Bytes(Ssse3.Shuffle(a, b)),
            Bytes(Ssse3.AlignRight(a, b, 0)),
            Bytes(Ssse3.AlignRight(a, b, 4)),
            Bytes(Ssse3.AlignRight(a, b, 16)),
            Bytes(Ssse3.AlignRight(a, b, 20)),
            Bytes(Ssse3.AlignRight(a, b, 31)),
            Bytes(Ssse3.AlignRight(a, b, 32)),
            Bytes(Ssse3.AlignRight(a, b, 40)),
            Bytes(Ssse3.AlignRight(a, b, 255)),
            Bytes(Ssse3.AlignRight(a.AsUInt32(), b.AsUInt32(), 12).AsByte()),
            Sse41.Extract(a, 13).ToString(CultureInfo.InvariantCulture),
            Sse41.Extract(a.AsInt32(), 2).ToString(CultureInfo.InvariantCulture),
            Sse41.Extract(a.AsUInt32(), 3).ToString(CultureInfo.InvariantCulture),
            "true",
            Bytes(Sse41.Blend(a.AsUInt16(), b.AsUInt16(), 0xA5).AsByte()),
            Bytes(Aes.Encrypt(a, b)),
            Bytes(Aes.EncryptLast(a, b)),
            Bytes(Aes.Decrypt(a, b)),
            Bytes(Aes.DecryptLast(a, b)),
            Bytes(Aes.InverseMixColumns(a)),
            Bytes(Aes.KeygenAssist(a, 0x1B)),
            Bytes(Pclmulqdq.CarrylessMultiply(a.AsInt64(), b.AsInt64(), 0x00).AsByte()),
            Bytes(Pclmulqdq.CarrylessMultiply(a.AsInt64(), b.AsInt64(), 0x01).AsByte()),
            Bytes(Pclmulqdq.CarrylessMultiply(a.AsUInt64(), b.AsUInt64(), 0x10).AsByte()),
            Bytes(Pclmulqdq.CarrylessMultiply(a.AsUInt64(), b.AsUInt64(), 0x11).AsByte()),
        ];
        Ran(BuildAndRun(text, toolchain.Runtime, "intrinsic-ops", "raw"), 0, expected, "");
    }

    [Fact]
    public void The_sha1_instructions_compress_a_block_as_sha1_does()
    {
        // .NET has no `X86.Sha`, so its SHA-1 is the oracle of the four SHA-1 functions: the block of `abc`, compressed as Intel's sample
        // compresses one (each message schedule, each of the four round functions, and the next `e` of every group of four rounds)
        const string text = """
            Vector128<uint> Xor(Vector128<uint> a, Vector128<uint> b) =>
                Vector128.Create(a.GetElement(0) ^ b.GetElement(0), a.GetElement(1) ^ b.GetElement(1), a.GetElement(2) ^ b.GetElement(2), a.GetElement(3) ^ b.GetElement(3))

            Vector128<uint> Words(Bytes message, int at) {
                Vector128<byte> bytes = Vector128.Create(message[at], message[at + 1], message[at + 2], message[at + 3], message[at + 4], message[at + 5], message[at + 6], message[at + 7], message[at + 8], message[at + 9], message[at + 10], message[at + 11], message[at + 12], message[at + 13], message[at + 14], message[at + 15])
                if !X86.Ssse3.IsSupported {
                    return bytes.AsUInt32()
                }

                return X86.Ssse3.Shuffle(bytes, Vector128.Create(byte(15), byte(14), byte(13), byte(12), byte(11), byte(10), byte(9), byte(8), byte(7), byte(6), byte(5), byte(4), byte(3), byte(2), byte(1), byte(0))).AsUInt32()
            }

            mut block = Bytes()
            block.Add(byte(97))
            block.Add(byte(98))
            block.Add(byte(99))
            block.Add(byte(128))
            while block.Count < 63 {
                block.Add(byte(0))
            }

            block.Add(byte(24))
            if X86.Sha.IsSupported {
                mut w0 = Words(block, 0)
                mut w1 = Words(block, 16)
                mut w2 = Words(block, 32)
                mut w3 = Words(block, 48)
                Vector128<uint> start = X86.Sse2.Shuffle(Vector128.Create(uint(0x67452301), uint(0xEFCDAB89), uint(0x98BADCFE), uint(0x10325476)), 0x1B)
                Vector128<uint> e = Vector128.Create(uint(0), uint(0), uint(0), uint(0xC3D2E1F0))
                mut abcd = start
                mut before = abcd
                mut g = 0
                while g < 20 {
                    mut Vector128<uint> w = w0
                    if g >= 4 {
                        w = X86.Sha.Sha1MessageSchedule2(Xor(X86.Sha.Sha1MessageSchedule1(w0, w1), w2), w3)
                    }

                    w0 = w1
                    w1 = w2
                    w2 = w3
                    w3 = w
                    mut Vector128<uint> next = X86.Sse2.Add(e, w)
                    if g > 0 {
                        next = X86.Sha.Sha1NextE(before, w)
                    }

                    before = abcd
                    if g < 5 {
                        abcd = X86.Sha.Sha1FourRounds(abcd, next, 0)
                    } else if g < 10 {
                        abcd = X86.Sha.Sha1FourRounds(abcd, next, 1)
                    } else if g < 15 {
                        abcd = X86.Sha.Sha1FourRounds(abcd, next, 2)
                    } else {
                        abcd = X86.Sha.Sha1FourRounds(abcd, next, 3)
                    }

                    g = g + 1
                }

                Vector128<uint> last = X86.Sha.Sha1NextE(before, e)
                Vector128<uint> sum = X86.Sse2.Shuffle(X86.Sse2.Add(abcd, start), 0x1B)
                print("{sum.GetElement(0)} {sum.GetElement(1)} {sum.GetElement(2)} {sum.GetElement(3)} {last.GetElement(3)}")
            }

            """;
        HasTheSets();
#pragma warning disable CA5350 // SHA-1 is what the instructions under test compute, and .NET's is the digest they are held to
        var digest = System.Security.Cryptography.SHA1.HashData("abc"u8);
#pragma warning restore CA5350
        var words = Enumerable.Range(0, 5).Select(i => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(digest.AsSpan(4 * i)).ToString(CultureInfo.InvariantCulture));
        Ran(BuildAndRun(text, toolchain.Runtime, "intrinsic-sha1"), 0, [string.Join(' ', words)], "");
    }

    [Fact]
    public void Every_class_and_the_class_it_derives_from_are_those_of_dotnet_but_sha_which_dotnet_has_not()
    {
        // R18 names C#'s classes; the table holds .NET's of the runtime the suite runs on, and `X86.Sha` as .NET's proposal of it, of
        // `X86.Sse2`, the one class .NET does not have
        var assembly = typeof(System.Runtime.Intrinsics.X86.Sse2).Assembly;
        var read = 0;
        foreach (var c in Kurz.Compiler.Semantics.Intrinsics.Classes.Values.Where(c => c.Name != "X86.Sha"))
        {
            var type = assembly.GetType($"System.Runtime.Intrinsics.{c.Name}");
            Assert.True(type is not null, $"{c.Name} is no class of .NET's");
            var dotnetBase = type.BaseType == typeof(object) ? null : $"{type.BaseType!.Namespace![(type.BaseType.Namespace!.LastIndexOf('.') + 1)..]}.{type.BaseType.Name}";
            Assert.Equal((c.Name, dotnetBase), (c.Name, c.Base));
            read++;
        }

        Assert.Equal(Kurz.Compiler.Semantics.Intrinsics.Classes.Count - 1, read);
        Assert.Null(assembly.GetType("System.Runtime.Intrinsics.X86.Sha"));
        Assert.Equal("X86.Sse2", Kurz.Compiler.Semantics.Intrinsics.Classes["X86.Sha"].Base);
    }

    [Fact]
    public void An_element_outside_the_lanes_is_index_out_of_range_at_its_line()
    {
        const string text = "v = Vector128.Create(1, 2, 3, 4)\nmut i = 3\nprint(v.GetElement(i))\ni = i + 1\nprint(v.GetElement(i))\n";
        Ran(BuildAndRun(text, toolchain.Runtime, "intrinsic-lane"), 1, ["4"], "error: index-out-of-range at program.kz:5\n");
        Ran(BuildAndRun("v = Vector128.Create(1, 2, 3, 4)\nmut i = -1\nprint(v.GetElement(i))\n", toolchain.Runtime, "intrinsic-lane-negative"), 1, [], "error: index-out-of-range at program.kz:3\n");
    }

    [Fact]
    public void A_guarded_block_in_a_method_reads_and_changes_the_fields_of_its_instance_and_a_method_it_calls_is_copied_for_its_sets()
    {
        // K7 with R18: the block's function takes the address of the method's `this` as it takes a variable's, by its name and through
        // `this`; the method it calls is compiled again for its sets, named by its class and its sets, and reads its own `this`
        const string text = """
            class Acc(mut int Total) {
                pub int Add(Vector128<int> v) {
                    if X86.Sse41.IsSupported {
                        Total = Total + X86.Sse41.Extract(v, 2)
                        this.Total = this.Total + Lane(v)
                        return Total
                    }

                    return -1
                }

                pub int Lane(Vector128<int> v) => v.GetElement(0) + Total - Total
            }

            a = Acc(10)
            print(a.Add(Vector128.Create(1, 2, 3, 4)))
            print(a.Total)

            """;
        var functions = Functions(Ir(text));
        var block = Assert.Single(functions, f => f.Key.StartsWith("f.Acc.Add.guarded.", StringComparison.Ordinal)).Value;
        Assert.Contains("extractelement <4 x i32>", block.Body, StringComparison.Ordinal);
        Assert.Contains("call i32 @\"f.Acc.Lane.12.for.X86.Sse41\"", block.Body, StringComparison.Ordinal);
        Assert.Contains("\"target-features\"=\"+sse,+sse2,+sse3,+sse4.1,+ssse3\"", functions["f.Acc.Lane.12.for.X86.Sse41"].Header, StringComparison.Ordinal);
        Ran(BuildAndRun(text, ListTests.Fenced, "intrinsic-method"), 0, ["14", "14"], "");
    }

    [Fact]
    public void A_call_of_copies_in_a_guarded_block_begun_in_an_argument_of_another_reads_its_own_copies_and_that_call_its_own()
    {
        // U12 with R18: the right side of `&&` after a test is a function of its own, begun in the middle of `Keep`'s arguments, whose names
        // are counted apart from the function around it, so that the session of `Both`'s copies in it can bear the name of `Keep`'s open
        // session; the calls of `Id` before it move its number, and one of the nine functions names the two alike (the check of the IR
        // below); each call reads the copies its own session made
        var runs = string.Concat(Enumerable.Range(0, 9).Select(k =>
            $"void Run{k}(Box a, Box b, Box c, Box d) {{\n    Keep(copy a, copy b, X86.Sse41.IsSupported && Two({string.Concat(Enumerable.Repeat("Id(", k))}true{new string(')', k)}, Both(copy c, copy d)))\n}}\n\n"));
        var text = "class Box(mut int N)\n\nbool Id(bool b) => b\n\nbool Two(bool x, bool y) => x && y\n\nvoid Keep(Box a, Box b, bool t) {\n    print(\"{a.N} {b.N} {t}\")\n}\n\nbool Both(Box c, Box d) => c.N + d.N > 0\n\n"
            + runs + string.Concat(Enumerable.Range(0, 9).Select(k => $"Run{k}(Box(1), Box(2), Box(3), Box(4))\n"));
        var functions = Functions(Ir(text));
        static IEnumerable<string> Sessions(string body) => Regex.Matches(body, @"%v\.session\.\d+(?= = alloca \[)").Select(m => m.Value);
        Assert.Contains(Enumerable.Range(0, 9), k => functions.Where(f => f.Key.StartsWith($"f.Run{k}.guarded.", StringComparison.Ordinal))
            .Any(g => Sessions(g.Value.Body).Intersect(Sessions(Assert.Single(functions, f => f.Key.StartsWith($"f.Run{k}.", StringComparison.Ordinal) && !f.Key.Contains(".guarded.", StringComparison.Ordinal)).Value.Body)).Any()));
        HasTheSets();
        Ran(BuildAndRun(text, toolchain.Runtime, "intrinsic-copies"), 0, [.. Enumerable.Repeat("1 2 true", 9)], "");
    }

    private static void Ran((int Code, IReadOnlyList<string> Output, string Error) run, int code, string[] lines, string error)
    {
        Assert.Equal(lines, run.Output);
        Assert.Equal((code, error), (run.Code, run.Error));
    }
}
