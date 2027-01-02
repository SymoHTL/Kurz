using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The emitter's decisions that no corpus case pins: where a refused write and a refused allocation end the program and what they say (design record, section 6), the test build left unoptimised and the line tables (section 2), the texts of the integers at their edges (A2), a conversion from an unsigned
/// type to a signed one (T20), the empty string's pointer (R15), the largest string (T15), the integer an enum's value is stored in (D12; section 4, an assumption there), the layout of a nullable value and the address of one known not null (N1, N3, R10), the reference to an instance of a class (K6), the
/// constraints and the attributes of an `asm` and the module's assembly of a `naked` function (R11, R12), the runtime of every target emitted, and a construct of the runtime the emitter does not lay out, which is the compiler's defect.
/// </summary>
public sealed class EmitterTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime, bool testBuild = true, params string[] grants) =>
        Builder.Compile(SourceText.FromString("program.kz", text), grants, runtime, testBuild);

    private EmittedProgram Emit(string text, params string[] grants)
    {
        var compilation = Compile(text, toolchain.Runtime, testBuild: true, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program;
    }

    private (int Code, IReadOnlyList<string> Output, string Error) BuildAndRun(string text, string name, params string[] grants) =>
        Toolchain.Run(toolchain.Build(Emit(text, grants), name));

    /// <summary>
    /// Issue K966: the emitter reads each type once to say whether it lays it out. The walk of 40 classes that each hold two fields of
    /// the one after them took each path through them, 2 to the 40th.
    /// </summary>
    [Fact]
    public async Task The_types_that_classes_reach_through_one_another_are_read_once()
    {
        const int count = 40;
        var classes = string.Concat(Enumerable.Range(0, count).Select(i => $"class C{i}(C{i + 1}? Left, C{i + 1}? Right)\n"));
        var program = classes + $"class C{count}(int N)\na = C0(null, null)\nprint(a.Left == null)\n";
        var emitted = await Task.Run(() => Emit(program)).WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(["true"], Toolchain.Run(toolchain.Build(emitted, "classes-in-classes")).Output);
    }

    /// <summary>
    /// Issue K928: the emitter measures each data type and union once for the module, and asks once whether one holds a counted value. A walk
    /// at each value of a union took every way into the first of 40 unions that each hold the one before them in two of their cases, 2 to
    /// the 40th.
    /// </summary>
    [Fact]
    public async Task The_size_of_a_union_that_holds_another_in_two_cases_is_read_once()
    {
        const int count = 40;
        var types = string.Concat(Enumerable.Range(1, count).Select(i => $"data A{i}(int N, L{i - 1} V)\ndata B{i}(int N, L{i - 1} V)\nunion L{i}(A{i}, B{i})\n"));
        var values = string.Concat(Enumerable.Range(1, count).Select(i => $"L{i} v{i} = A{i}({i}, v{i - 1})\n"));
        var program = $"data Z(int N)\nunion L0(Z, bool)\n{types}L{count} Same(L{count} x) => x\nL0 v0 = Z(1)\n{values}print(v{count} == Same(v{count}))\nprint([v{count}, Same(v{count})].Count)\n";
        var emitted = await Task.Run(() => Emit(program)).WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Equal(["true", "2"], Toolchain.Run(toolchain.Build(emitted, "unions-in-unions")).Output);
    }

    private static void Ran((int Code, IReadOnlyList<string> Output, string Error) run, int code, string[] lines, string error)
    {
        Assert.Equal(lines, run.Output);
        Assert.Equal((code, error), (run.Code, run.Error));
    }

    /// <summary>The runtime of this machine's target with the target's <c>Memory</c> refusing every request, as a system out of memory does.</summary>
    internal static CheckedRuntime RuntimeWithoutMemory(Target target)
    {
        var path = $"runtime/{Runtime.Directory(target)}/{Runtime.Directory(target)}.kz"; // the target's own file, beside its architectures' directories
        var files = Runtime.Files.Select(f => f.Path == path
            ? new RuntimeFile(f.Path, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(f.Bytes).Replace("pub byte* Memory(long bytes) {", "byte* Granted(long bytes) {", StringComparison.Ordinal) + "\npub byte* Memory(long bytes) => null\n"))
            : f).ToList();
        Assert.NotEqual(Runtime.Files.Select(f => f.Bytes), files.Select(f => f.Bytes)); // the target's file did change
        var errors = new List<string>();
        var runtime = Runtime.Check(files, target, errors);
        Assert.Empty(errors);
        return runtime;
    }

    [Fact]
    public void An_eprint_writes_its_line_to_standard_error_as_a_print_writes_to_standard_output()
    {
        // A17: the text and the one line feed of `print` (A1), on standard error, and nothing of it on standard output
        var run = BuildAndRun("eprint(\"to error\")\nprint(1)\nname = \"kurz\"\neprint(\"hi {name}\")\neprint(25)\n", "eprint");
        Assert.Equal(["1"], run.Output);
        Assert.Equal(0, run.Code);
        Assert.Equal("to error\nhi kurz\n25\n", run.Error);
    }

    [Fact]
    public async Task An_eprint_the_system_refuses_ends_the_program_with_the_code_of_an_error_and_its_report_dropped()
    {
        // A17: the failed write raises `print-failed`, whose report goes to the same closed standard error and is dropped; the program
        // ends with 1, as a crash does (section 6), and no statement after the `eprint` runs
        var compilation = Compile("mut i = 0\nwhile i < 100000000 {\n    eprint(\"line\")\n    i = i + 1\n}\nprint(\"after\")\n", toolchain.Runtime, false);
        var executable = toolchain.Build(compilation.Program!, "eprint-failed");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(info)!;
        try
        {
            process.StandardError.Close(); // the reader is gone: the next write is refused (a closed pipe)
            var output = process.StandardOutput.ReadToEndAsync();
            Assert.True(process.WaitForExit(30_000), "the program did not end once its standard error was closed");
            Assert.Equal(1, process.ExitCode);
            Assert.Equal("", await output);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // a release build names the line too
    public async Task A_print_the_system_refuses_raises_print_failed_at_the_file_and_line_of_the_print(bool testBuild)
    {
        var compilation = Compile("mut i = 0\nwhile i < 100000000 {\n    print(\"line\")\n    i = i + 1\n}\n", toolchain.Runtime, testBuild);
        var executable = toolchain.Build(compilation.Program!, testBuild ? "print-failed-test" : "print-failed-release");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["KURZ_TRACE"] = "0"; // the error line alone: the trace below it is TraceTests'
        using var process = Process.Start(info)!;
        try
        {
            process.StandardOutput.Close(); // the reader is gone: the next write is refused (a closed pipe)
            var error = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(30_000), "the program did not end once its output was closed");
            Assert.Equal((1, "error: print-failed at program.kz:3\n"), (process.ExitCode, await error));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    [Fact]
    public void An_allocation_the_system_refuses_ends_the_program_with_the_id_and_the_size_and_no_line()
    {
        // the text's 5 bytes and the 16 in front of them, its counts and its room (design record, section 4, assumed)
        var compilation = Compile("print(12345)\n", RuntimeWithoutMemory(Builder.HostTarget!.Value));
        Ran(Toolchain.Run(toolchain.Build(compilation.Program!, "allocation-failed")), 1, [], "error: allocation-failed (21 bytes)\n");

        // the positive control: the same program with the runtime as it is
        Ran(BuildAndRun("print(12345)\n", "allocation-granted"), 0, ["12345"], "");
    }

    [Fact]
    public void The_test_build_keeps_every_call_and_the_release_build_turns_a_tail_call_into_a_loop()
    {
        // a test build is compiled at -O0, as Rust's dev profile: a recursion of a test build runs as deep as the program wrote it
        const string text = "long Count(long n) {\n    if n == 0 {\n        return 0\n    }\n\n    return Count(n - 1)\n}\n\nprint(Count(10000000))\n";
        Ran(Toolchain.Run(toolchain.Build(Compile(text, toolchain.Runtime, testBuild: false).Program!, "tail-release")), 0, ["0"], "");
        Assert.NotEqual(0, BuildAndRun(text, "tail-test").Code); // ten million frames do not fit the stack
    }

    /// <summary>
    /// D16, N5 (issues K1202 and K1203): a change that keeps the length counts the calls apart from the other holders of a block, and a call
    /// writes its nullable place down, only in a program where a method on an item can reach the instance that holds the list, and the
    /// second only where something is set to <c>null</c> there: not where the method reaches no instance, and not where every write is a value.
    /// </summary>
    [Fact]
    public void A_place_is_written_down_only_where_a_call_can_meet_a_null_and_a_change_counts_calls_only_where_one_can_run()
    {
        const string calls = "1099511627775"; // the counts below the mark
        const string text = """
            data Leaf(int N) {
                pub mut void Add(Keep k) {
                    k.Items[1] = null
                    N = N + 5
                }
            }

            class Keep(mut List<Leaf?> Items)

            keep = Keep([Leaf(1), Leaf(2)])
            keep.Items[0]?.Add(keep)
            print(keep.Items.Count)
            """;
        var both = Emit(text).Ir;
        Assert.Contains(calls, both, StringComparison.Ordinal);
        Assert.Contains("std.PlacesHeld.", both, StringComparison.Ordinal);
        var written = Emit(text.Replace("= null", "= Leaf(3)", StringComparison.Ordinal)).Ir;
        Assert.Contains(calls, written, StringComparison.Ordinal);
        Assert.DoesNotContain("std.PlacesHeld.", written, StringComparison.Ordinal);
        var apart = Emit(text.Replace("Add(Keep k)", "Add(int k)", StringComparison.Ordinal).Replace("k.Items[1] = null", "print(k)", StringComparison.Ordinal)
            .Replace("Add(keep)", "Add(1)", StringComparison.Ordinal) + "\nkeep.Items[1] = null\n").Ir;
        Assert.DoesNotContain(calls, apart, StringComparison.Ordinal);
        Assert.DoesNotContain("std.PlacesHeld.", apart, StringComparison.Ordinal);
    }

    /// <summary>
    /// M3, issue K891: a call marks the blocks its place stands in, and a read tests for the mark, in a program where the code of a call can reach
    /// the instance the place belongs to, be it to keep what it reads there or to write there; not where the instance is out of its reach.
    /// </summary>
    [Fact]
    public void A_block_is_marked_only_where_the_code_a_call_runs_can_reach_an_instance()
    {
        const string mark = "1099511627776"; // 1 << 40, above every count
        const string text = """
            data Leaf(int N) {
                pub mut void Add(Keep k) {
                    k.Old = k.Items
                    N = N + 5
                }
            }

            class Keep(mut List<Leaf?> Items, mut List<Leaf?> Old)

            keep = Keep([Leaf(1)], [])
            keep.Items[0]?.Add(keep)
            print(keep.Items.Count)
            """;
        Assert.Contains(mark, Emit(text).Ir, StringComparison.Ordinal);
        Assert.Contains(mark, Emit(text.Replace("k.Old = k.Items", "k.Items[0] = Leaf(3)", StringComparison.Ordinal)).Ir, StringComparison.Ordinal);
        Assert.DoesNotContain(
            mark, Emit(text.Replace("Add(Keep k)", "Add(int k)", StringComparison.Ordinal).Replace("k.Old = k.Items", "print(k)", StringComparison.Ordinal)
                .Replace("Add(keep)", "Add(1)", StringComparison.Ordinal) + "\nkeep.Old = keep.Items\n").Ir, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_through_Hint_BlackBox_is_stored_hidden_by_an_empty_asm_and_read_back_and_no_constant_to_the_optimiser()
    {
        // F18, lowered as rustc lowers Rust's `black_box` (section 12): the value goes to a slot, an empty `asm sideeffect` takes the
        // slot's address and clobbers memory, and the value is read back. In the IR clang optimises as a release build is optimised,
        // 7340032 is stored to a slot, the asm takes that slot, a load reads it after the asm and the sum adds 1 to what it read, so the
        // sum is nowhere a constant; the same program without the hint folds the sum, and its text, into the digits it writes, so that
        // 7340032 is nowhere in its IR (the positive control); both builds print the sum
        const string hinted = "n = Hint.BlackBox(7340032)\nprint(n + 1)\n";
        const string plain = "n = 7340032\nprint(n + 1)\n";
        string Optimised(string text, string name)
        {
            var program = Compile(text, toolchain.Runtime, testBuild: false).Program!;
            Ran(Toolchain.Run(toolchain.Build(program, name)), 0, ["7340033"], "");
            var directory = Path.Combine(toolchain.Directory, name);
            Directory.CreateDirectory(directory);
            var input = Path.Combine(directory, "program.ll");
            var output = Path.Combine(directory, "optimised.ll");
            File.WriteAllText(input, program.Ir);
            List<string> arguments = ["-O2", "-S", "-emit-llvm", input, "-o", output];
            if (program.CpuFlag is { } cpu)
            {
                arguments.Add(cpu);
            }

            var (code, _, error) = Processes.Capture(toolchain.Clang.Path, arguments, null, TimeSpan.FromMinutes(2));
            Assert.True(code == 0, error);
            return File.ReadAllText(output);
        }

        var ir = Optimised(hinted, "hint-black-box");
        Assert.Matches(
            new Regex("""store i32 7340032, ptr (%[\w.]+).*call void asm sideeffect "", "r,~\{memory\}"\(ptr (nonnull )?\1\).*(%[\w.]+) = load i32, ptr \1\b.*= add (nsw )?i32 \3, 1\b""", RegexOptions.Singleline),
            ir);
        Assert.DoesNotContain("7340033", ir, StringComparison.Ordinal);
        var control = Optimised(plain, "hint-black-box-control");
        Assert.DoesNotContain("7340032", control, StringComparison.Ordinal);
        Assert.DoesNotContain("asm sideeffect \"\", \"r,~{memory}\"", control, StringComparison.Ordinal);
    }

    [Fact]
    public void A_test_build_and_a_release_build_with_lines_carry_line_tables_under_the_names_a_trace_shows_and_a_release_build_does_not()
    {
        const string text = "T Max<T>(T a, T b) => a\n\nint Apply((int) => int f, int n) => f(n)\n\nint Twice(int n) => Apply(x => x * 2, n)\n\n"
            + "print(Max(1, 2))\nprint(Apply(x => x + 1, Twice(3)))\n";
        var test = Emit(text);
        var release = Compile(text, toolchain.Runtime, testBuild: false).Program!;
        var lines = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: false, lines: true).Program!;
        Assert.Equal((false, true, true, false, true, true), (test.Release, test.Lines, release.Release, release.Lines, lines.Release, lines.Lines));

        // design record, section 6
        foreach (var name in new[] { "main", "Max<int>", "Apply", "Twice", "Twice.lambda", "main.lambda" })
        {
            Assert.Contains($"!DISubprogram(name: \"{name}\",", test.Ir, StringComparison.Ordinal);
            Assert.Contains($"!DISubprogram(name: \"{name}\",", lines.Ir, StringComparison.Ordinal);
        }

        // the build's directory, as rustc names it
        Assert.Contains($"directory: {IrModule.Quote(Environment.CurrentDirectory)})", test.Ir, StringComparison.Ordinal);
        Assert.DoesNotContain("!dbg", release.Ir, StringComparison.Ordinal);
        Assert.DoesNotContain("DISPFlagOptimized", test.Ir, StringComparison.Ordinal);
        Assert.Contains("DISPFlagOptimized", lines.Ir, StringComparison.Ordinal);

        // in the executable on Linux, in the PDB beside it on Windows
        var built = new[] { (test, "lines-test"), (release, "lines-release"), (lines, "lines-lines") }.Select(b => Toolchain.HasLineTables(toolchain.Build(b.Item1, b.Item2)));
        Assert.Equal([true, false, true], built);
    }

    /// <summary>
    /// O3, issue K1439: each call whose outcome leaves the function makes a value of the function's result, and a test build, which merges no places of
    /// its code, has one place for all of them, so that the function's frame holds its result once. A release build has one for each, which its optimiser takes apart.
    /// </summary>
    [Fact]
    public void A_function_of_a_test_build_has_one_place_for_the_outcomes_that_leave_it()
    {
        const string text = "data Wide(string A, string B, string C, string D)\n\nint | ParseError One(string text) => int.Parse(text)\n\n"
            + "Wide | ParseError Made(string a) {\n    x1 = One(a)\n    x2 = One(a)\n    x3 = One(a)\n    return Wide(\"{x1 + x2 + x3}\", \"b\", \"c\", a)\n}\n\n"
            + "none = Wide(\"none\", \"\", \"\", \"\")\nprint((Made(\"14\") else { ParseError => none }).A)\nprint((Made(\"x\") else { ParseError => none }).A)\n";
        static int Places(string ir)
        {
            var made = Regex.Match(ir, "^define internal (\\S[^@]*) @\"f\\.Made[^\"]*\"\\(.*?^\\}", RegexOptions.Multiline | RegexOptions.Singleline);
            return Regex.Count(made.Value, $" = alloca {Regex.Escape(made.Groups[1].Value)}\\r?$", RegexOptions.Multiline);
        }

        var test = Emit(text);
        Assert.Equal((1, 4), (Places(test.Ir), Places(Compile(text, toolchain.Runtime, testBuild: false).Program!.Ir)));
        Ran(Toolchain.Run(toolchain.Build(test, "one-place")), 0, ["42", "none"], "");
    }

    /// <summary>
    /// A record of CodeView ends a name at its first zero byte, so that lld refused a program for Windows with a copy for <c>'\0'</c> (T35), "The
    /// CodeView record is corrupted": each name of the line tables has a character as a literal of the source writes it, and a zero written as
    /// it is in the name of a <c>test</c> block (Y1) stands as its escape.
    /// </summary>
    [Fact]
    public void No_name_of_the_line_tables_holds_a_zero_byte()
    {
        const string text = "void Show<const char C>(int n) {\n    f = () => \"{n}\"\n    print(f())\n}\n\n"
            + "Show<'\\0'>(1)\nShow<'\\n'>(2)\nShow<'\\''>(3)\nShow<'\\\\'>(4)\nShow<'\\x1f'>(5)\nShow<'\"'>(6)\n";
        var ir = Emit(text).Ir;
        foreach (var name in new[] { @"'\5C0'", @"'\5Cn'", @"'\5C''", @"'\5C\5C'", @"'\5Cu001F'", @"'\22'" })
        {
            Assert.Contains($"!DISubprogram(name: \"Show<{name}>\",", ir, StringComparison.Ordinal);
            Assert.Contains($"!DISubprogram(name: \"Show<{name}>.lambda\",", ir, StringComparison.Ordinal);
        }

        var tested = Builder.Compile(SourceText.FromString("program.kz", "test \"a\0b\" {\n    check 1 == 1\n}\n"), [], toolchain.Runtime, testBuild: true, tests: true).Program!.Ir;
        Assert.Contains(@"!DISubprogram(name: ""test \22a\5C0b\22"",", tested, StringComparison.Ordinal);
        foreach (var made in new[] { ir, tested })
        {
            Assert.DoesNotContain(made.Split('\n'), l => l.Contains("!DISubprogram(", StringComparison.Ordinal) && l.Contains(@"\00", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_lambda_and_a_parallel_block_in_a_statement_of_a_parallel_block_are_named_after_the_statement()
    {
        // design record, section 6: a statement of a `parallel` block is `<function>.parallel` in the line tables, and a lambda or a
        // `parallel` block written in it is named after it, as a lambda is after its function, whatever function was emitted before
        // the statement's: `Apply` and `Twice`, which the first statement calls, come before the lambda and the second statement
        const string text = "int Twice(int n) => n * 2\n\nint Apply((int) => int f, int n) => f(n)\n\nparallel {\n    a = Apply(x => x + 1, Twice(1))\n"
            + "    if Twice(2) > 0 {\n        parallel {\n            p = 1\n            q = 2\n        }\n\n        print(p + q)\n    }\n}\n\nprint(a)\n";
        var ir = Emit(text).Ir;
        foreach (var name in new[] { "main.parallel", "main.parallel.lambda", "main.parallel.parallel" })
        {
            Assert.Contains($"!DISubprogram(name: \"{name}\",", ir, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_statement_that_takes_a_variable_with_move_is_handed_it_in_place_where_it_runs_in_the_top_level_code()
    {
        // Z5 (section 6): the code around a statement that takes `cart` with `move` asks where it runs (`ParallelInPlace`), and there its
        // heap puts off the frees of blocks of other heaps (`HeapDefers`) and the instance is walked where it stands (`adopt.into`), else
        // copied; the block's end frees what the statement put off (`HeapDeferred`) before it takes the statement's heap. A statement that
        // takes `cart` with `copy` does none of it
        const string program = "class Cart(mut int Items)\n\nint Count(Cart c) => c.Items\n\ncart = Cart(2)\nparallel {\n    n = Count(@ cart)\n    m = 1\n}\n\nprint(n + m)\n";
        string Main(string word)
        {
            var ir = Emit(program.Replace("@", word, StringComparison.Ordinal)).Ir;
            var start = ir.IndexOf("define internal void @kz.main()", StringComparison.Ordinal);
            Assert.True(start >= 0, "no kz.main in the IR");
            return ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        }

        var moved = Main("move");
        var copied = Main("copy");
        foreach (var name in new[] { "ParallelInPlace", "HeapDefers", "adopt.into.", "HeapDeferred" })
        {
            Assert.Contains(name, moved, StringComparison.Ordinal);
            Assert.DoesNotContain(name, copied, StringComparison.Ordinal);
        }

        Assert.True(moved.LastIndexOf("HeapDeferred", StringComparison.Ordinal) < moved.LastIndexOf("HeapTake", StringComparison.Ordinal), "the frees put off come before the heap is taken");
    }

    [Fact]
    public void Each_loop_written_in_a_statement_of_a_parallel_block_loads_the_flag_at_its_turn_in_the_copy_a_deadline_runs_and_no_other_loop_does()
    {
        // Z15 (section 6): each statement is emitted twice. In the copy a block with a deadline runs, each loop written in the statement's own code, a `while`, a
        // range of each kind, a list's, a map's, a `loop` and the loop over a file's lines, loads the statement's flag at its turn, an atomic load, and calls
        // `ParallelTurn` only behind it; the copy a block with no deadline runs holds no test, and neither does a loop of the top-level code or of a function a
        // statement calls; a build for Windows, whose runtime gives no files (S11), reads the program without the loop over a file's lines
        var statements = OperatingSystem.IsWindows() ? 6 : 7;
        var functions = Emit(OperatingSystem.IsWindows() ? TurnsProgram : LinesProgram).Ir.Split("\ndefine ").Skip(1).ToList();
        string Head(string f) => f[..f.IndexOf('\n', StringComparison.Ordinal)];
        var bounded = functions.Where(f => Head(f).Contains("(ptr %env, ptr %out, ptr %stop)", StringComparison.Ordinal)).ToList();
        var free = functions.Where(f => Head(f).Contains("(ptr %env, ptr %out)", StringComparison.Ordinal)).ToList();
        Assert.Equal(statements, bounded.Count);
        Assert.Equal(statements, free.Count);
        foreach (var statement in bounded)
        {
            Assert.Equal(1, Regex.Count(statement, "call void [^(]*ParallelTurn[^(]*\\("));
            var load = Assert.Single(Regex.Matches(statement, "(%[\\w.]+) = load atomic i64, ptr %stop monotonic"));
            Assert.Contains($"icmp ne i64 {load.Groups[1].Value}, 0", statement, StringComparison.Ordinal);
            Assert.Equal(1, Regex.Count(statement, "%stop\\b(?!\\))")); // no other use of the flag than that load
            var name = Head(statement)[Head(statement).IndexOf('@', StringComparison.Ordinal)..Head(statement).IndexOf('(', StringComparison.Ordinal)];
            Assert.EndsWith(".bounded\"", name, StringComparison.Ordinal);
            Assert.Single(free, f => Head(f).Contains($"{name[..^".bounded\"".Length]}\"(", StringComparison.Ordinal));
        }

        foreach (var statement in free)
        {
            Assert.DoesNotContain("%stop", statement, StringComparison.Ordinal);
            Assert.DoesNotContain("ParallelTurn", statement, StringComparison.Ordinal);
            Assert.DoesNotContain("load atomic", statement, StringComparison.Ordinal);
        }

        foreach (var name in new[] { "@kz.main()", "@\"f.Count." })
        {
            var other = Assert.Single(functions, f => Head(f).Contains(name, StringComparison.Ordinal));
            Assert.DoesNotContain("ParallelTurn", other, StringComparison.Ordinal);
            Assert.DoesNotContain("%stop", other, StringComparison.Ordinal);
        }
    }

    /// <summary>A program of one <c>parallel</c> block of six statements, a loop of each kind, beside a loop of the top-level code and one of a function.</summary>
    private const string TurnsProgram = "int Count(int n) {\n    mut s = 0\n    while s < n {\n        s = s + 1\n    }\n\n    return s\n}\n\n"
        + "mut t = 0\nwhile t < 2 {\n    t = t + 1\n}\n\nxs = [1, 2]\nmut ages = Map<string, int>()\nages[\"a\"] = 1\nparallel {\n"
        + "    while Count(1) < 0 {\n    }\n\n    for i in 0..<2 {\n        print(i)\n    }\n\n    for i in 1..2 {\n        print(i)\n    }\n\n"
        + "    for x in xs {\n        print(x)\n    }\n\n    for name, age in ages {\n        print(age)\n    }\n\n"
        + "    m = loop {\n        break Count(2)\n    }\n}\n\nprint(m + t)\n";

    /// <summary>
    /// <see cref="TurnsProgram"/> with a block of one statement in a function, the loop over a file's lines, whose failures the function
    /// passes on: a program for the systems whose runtime gives files (S11).
    /// </summary>
    private const string LinesProgram = TurnsProgram + "Show() else {\n    IoError => throw\n    InvalidUtf8 => throw\n}\n\n"
        + "void | IoError | InvalidUtf8 Show() {\n    parallel {\n        for line in File.Open(\"turns.txt\").Lines() {\n            print(line)\n        }\n    }\n}\n";

    [Fact]
    public void A_statement_of_a_block_inside_a_statement_is_emitted_twice_and_no_more()
    {
        // Z15 (section 6): a block inside a statement, and a block inside a statement of that one, give two functions for each of
        // their statements, the copy with the test and the copy without, and one function of its message, where each copy of the
        // statement around a block queued the block's statements once more, four functions at one level and eight at two
        var functions = Emit("parallel {\n    parallel {\n        parallel {\n            a = 1\n            b = 2\n        }\n\n        c = 3\n    }\n\n    d = 4\n}\n\nprint(a + b + c + d)\n").Ir.Split("\ndefine ").Skip(1).ToList();
        var heads = functions.Select(f => f[..f.IndexOf('\n', StringComparison.Ordinal)]).ToList();
        Assert.Equal(6, heads.Count(h => h.Contains("(ptr %env, ptr %out, ptr %stop)", StringComparison.Ordinal)));
        Assert.Equal(6, heads.Count(h => h.Contains("(ptr %env, ptr %out)", StringComparison.Ordinal)));
        Assert.Equal(6, heads.Count(h => h.Contains("parallel.run.", StringComparison.Ordinal)));
        foreach (var line in new[] { 2, 3, 4, 5, 8, 11 })
        {
            Assert.Equal(2, heads.Count(h => Regex.IsMatch(h, $"\\.parallel\\.{line}\\.\\d+(\\.bounded)?\"\\(ptr %env")));
        }
    }

    [Fact]
    public void A_lambda_written_in_a_statement_of_a_block_is_emitted_once_and_the_blocks_inside_it_twice()
    {
        // Z15 (section 6): the block of an `attempt` and a lambda, with captures and without, written in a statement give one function
        // each, which both copies of the statement name, and one environment; a block inside the `attempt` gives its statement two
        // functions and one of its message. Each copy queued them once more until then: two functions of the `attempt` and four of the
        // lambdas and of the block's statement
        const string text = "int Twice((int) => int f) => f(2)\n\nn = 3\nparallel {\n    v = attempt {\n        parallel {\n            a = n\n        }\n\n        return a\n    } else {\n        Crashed e => 0\n    }\n"
            + "    w = Twice(x => x + n) + Twice(x => x + 1)\n}\n\nprint(v + w)\n";
        var ir = Emit(text).Ir;
        var heads = ir.Split("\ndefine ").Skip(1).Select(f => f[..f.IndexOf('\n', StringComparison.Ordinal)]).ToList();
        Assert.Single(heads, h => Regex.IsMatch(h, "\\.lambda\\.5\\.\\d+\"\\(ptr %env"));
        Assert.Equal(2, heads.Count(h => Regex.IsMatch(h, "\\.lambda\\.14\\.\\d+\"\\(ptr %env")));
        Assert.Equal(2, Regex.Count(ir, "\n%\"env\\.[^\"]*\\.lambda\\.\\d+\\.\\d+\" = type ")); // the `attempt`'s and the first lambda's
        Assert.Equal(2, heads.Count(h => Regex.IsMatch(h, "\\.parallel\\.7\\.\\d+(\\.bounded)?\"\\(ptr %env")));
        Assert.Single(heads, h => Regex.IsMatch(h, "parallel\\.run\\.[^\"]*\\.parallel\\.7\\.\\d+\""));
    }

    [Fact]
    public void The_function_of_a_statement_s_message_picks_the_copy_of_the_statement_by_whether_a_deadline_bounds_it()
    {
        // Z15 (section 6): the function of each statement's message asks the runtime for the statement's flag (`StatementFlag`), null where
        // no deadline bounds the statement, and branches on it: the copy whose loops load the flag, called with it, on the one side, the
        // copy with no test on the other, each called once, in the module emitted for each system, read with the line ends of neither: a
        // block's label ends its line, and the module's lines end as the system's do
        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", TurnsProgram), [], Builder.CheckRuntime(target, Arch.X64), true, cpu: () => Cpu.Baseline);
            Assert.True(compilation.Program is not null, $"{target}: " + string.Join("; ", compilation.Diagnostics.Sorted));
            var functions = compilation.Program.Ir.ReplaceLineEndings("\n").Split("\ndefine ").Skip(1).ToList();
            var runs = functions.Where(f => f[..f.IndexOf('\n', StringComparison.Ordinal)].Contains("parallel.run.", StringComparison.Ordinal)).ToList();
            Assert.Equal(6, runs.Count);
            foreach (var run in runs)
            {
                var flag = Assert.Single(Regex.Matches(run, "(%[\\w.]+) = call ptr [^(]*StatementFlag[^(]*\\(\\)")).Groups[1].Value;
                var test = Assert.Single(Regex.Matches(run, $"(%[\\w.]+) = icmp ne ptr {Regex.Escape(flag)}, null")).Groups[1].Value;
                var branch = Assert.Single(Regex.Matches(run, $"br i1 {Regex.Escape(test)}, label %([\\w.]+), label %([\\w.]+)"));
                var with = Assert.Single(Regex.Matches(run, $"\n([\\w.]+):\n[^\n]*call [^@]*(@\"[^\"]*)\\.bounded\"\\(ptr %[\\w.]+, ptr %[\\w.]+, ptr {Regex.Escape(flag)}\\)"));
                var without = Assert.Single(Regex.Matches(run, $"\n([\\w.]+):\n[^\n]*call [^@]*{Regex.Escape(with.Groups[2].Value)}\"\\(ptr %[\\w.]+, ptr %[\\w.]+\\)"));
                Assert.Equal(branch.Groups[1].Value, with.Groups[1].Value);
                Assert.Equal(branch.Groups[2].Value, without.Groups[1].Value);
            }
        }
    }

    [Fact]
    public void An_instruction_after_a_nested_statement_carries_the_line_of_the_statement_around_it()
    {
        // compiler/README.md: the line of each statement on the instructions emitted for it, so that the back edge of a loop, emitted
        // after its body, is the `while`'s at line 2 and not the line of the body's last statement
        var ir = Emit("mut i = 0\nwhile i < 2 {\n    i = i + 1\n}\nprint(i)\n").Ir;
        var start = ir.IndexOf("define internal void @kz.main()", StringComparison.Ordinal);
        Assert.True(start >= 0, "no kz.main in the IR");
        var body = ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        var lines = Regex.Matches(body, @"br label %while\.[0-9]+, !dbg (![0-9]+)")
            .Select(m => Regex.Match(ir, $@"^{m.Groups[1].Value} = !DILocation\(line: ([0-9]+),", RegexOptions.Multiline).Groups[1].Value);
        Assert.Equal(["2"], lines);
    }

    [Fact]
    public void A_module_rendered_twice_writes_the_same_text()
    {
        // the line tables' nodes, the module's flags among them, are made once
        var module = new IrModule { Debug = new DebugInfo(".", "program.kz", "kurz", optimized: false, codeView: false) };
        Assert.Equal(module.Render(), module.Render());
    }

    [Fact]
    public void The_integers_at_their_edges_have_their_texts()
    {
        const string text = "long Least() => -9223372036854775807 - 1\nulong Most() => 18446744073709551615\n\nprint(Least())\nprint(Most())\nprint(sbyte(-128))\nprint(0)\n";
        Ran(BuildAndRun(text, "edges"), 0, ["-9223372036854775808", "18446744073709551615", "-128", "0"], "");
    }

    [Fact]
    public void A_function_whose_first_instruction_starts_a_block_enters_it_from_the_entry_block()
    {
        // a `mut` parameter is the caller's storage, so no store comes before the loop's first block
        const string text = "void Down(mut int n) {\n    while n > 0 {\n        n = n - 1\n    }\n}\n\nmut int k = 3\nDown(mut k)\nprint(k)\n";
        Ran(BuildAndRun(text, "loop-first"), 0, ["0"], "");
    }

    [Theory]
    [InlineData("int(Most())", "overflow")] // the high bit set: the cut to 32 bits and its sign extension give the value back
    [InlineData("sbyte(Most())", "overflow")]
    [InlineData("long(Most())", "overflow")] // of the same width
    [InlineData("int(Most() / 8589934592)", "2147483647")] // the largest that fits, the positive control
    public void A_conversion_from_an_unsigned_type_to_a_signed_one_raises_overflow_above_the_signed_maximum(string conversion, string result)
    {
        var run = BuildAndRun($"ulong Most() => 18446744073709551615\n\nprint({conversion})\n", $"narrow-{result}-{conversion.Length}");
        if (result == "overflow")
        {
            Ran(run, 1, [], "error: overflow at program.kz:3\n");
        }
        else
        {
            Ran(run, 0, [result], "");
        }
    }

    [Fact]
    public void The_pointer_of_the_empty_string_is_not_null()
    {
        const string text = "string empty = \"\"\nraw {\n    print(empty.Pointer != null)\n    print(empty.Bytes.Count)\n}\n";
        Ran(BuildAndRun(text, "empty-pointer", "raw"), 0, ["true", "0"], "");
    }

    [Theory]
    [InlineData("print(string.FromRaw(string.Allocate(1), 2147483647).Bytes.Count)", 0, "2147483647", "")] // the largest that fits, the positive control: a count past the block's room, which nothing reads beyond, freed as the block's room says
    [InlineData("print(string.FromRaw(Ptr<byte>(16), 2147483648).Bytes.Count)", 1, null, "error: allocation-failed (2147483648 bytes)\n")]
    [InlineData("print(\"{string.FromRaw(string.Allocate(1), 2147483647)}a\")", 1, null, "error: allocation-failed (2147483648 bytes)\n")] // a join
    [InlineData("print(string.Allocate(2147483648) != null)", 1, null, "error: allocation-failed (2147483648 bytes)\n")]
    public void A_string_holds_at_most_the_largest_int_of_bytes_and_a_longer_one_ends_as_a_refused_allocation(string statement, int code, string? line, string error)
    {
        // C#'s limit of a string's length, and `allocation-failed` past it; no byte at the pointer is read
        Ran(BuildAndRun($"raw {{\n    {statement}\n}}\n", $"string-limit-{code}-{statement.Length}", "raw"), code, line is null ? [] : [line], error);
    }

    [Fact]
    public void An_asm_takes_the_constraints_and_the_attributes_Rusts_compiler_gives_it_and_a_naked_function_is_assembly_of_the_module()
    {
        // R11, R12, lowered as rustc lowers `asm!` and `#[naked]` (README, "What the emitter emits"); what each call does is run by the
        // corpus cases memory/asm-operands.kz and memory/naked-function.kz, and what a run cannot show is pinned here: the options' words,
        // clobbers and attributes, each statement a control of the others, and the registers each `clobber_abi` lets go of
        const string text = "mut long a = 1\nmut long b = 2\nmut long c = 3\nraw {\n"
            + "    asm(\"add {r}, 1\", r = inout(reg) a)\n"
            + "    asm(\"lea {o}, [{i} + 1]\", i = in(reg) a, o = out(reg) b, options(pure, nomem, nostack, preserves_flags))\n"
            + "    asm(\"mov ({p}), {o}\", p = in(reg) &c, o = out(reg) b, options(pure, readonly, att_syntax))\n"
            + "    asm(\"nop\", options(nomem, nostack))\n"
            + "    asm(\"nop\", out(\"rsi\") b, clobber_abi(\"sysv64\"))\n"
            + "    asm(\"nop\", clobber_abi(\"win64\"))\n"
            + "}\nprint(b)\n";
        var program = Compile(text, Builder.CheckRuntime(Target.Linux), testBuild: true, "raw").Program;
        Assert.True(program is not null, "no program");
        var calls = program.Ir.ReplaceLineEndings("\n").Split('\n').Where(l => l.Contains(" asm ", StringComparison.Ordinal) && l.Contains("call ", StringComparison.Ordinal) && !l.Contains("\"\", \"r,~{memory}\"", StringComparison.Ordinal))
            .Select(l => Regex.Replace(l, @", !srcloc !\{i64 \d+\}, !dbg !\d+$", string.Empty)).ToList(); // the call's mark and the line's location set aside
        var shown = string.Join("\n", calls);
        Assert.True(calls.Count == 6, shown);
        Assert.Contains("asm sideeffect alignstack inteldialect \"add ${0:q}, 1\", \"=&r,0,~{dirflag},~{fpsr},~{flags},~{memory}\"(", calls[0], StringComparison.Ordinal);
        Assert.EndsWith(") nounwind", calls[0], StringComparison.Ordinal);
        Assert.Contains("asm inteldialect \"lea ${0:q}, [${1:q} + 1]\", \"=&r,r\"(", calls[1], StringComparison.Ordinal);
        Assert.EndsWith(") nounwind willreturn memory(none)", calls[1], StringComparison.Ordinal);
        Assert.Contains("asm alignstack \"mov (${1:q}), ${0:q}\", \"=&r,r,~{dirflag},~{fpsr},~{flags},~{memory}\"(", calls[2], StringComparison.Ordinal);
        Assert.EndsWith(") nounwind willreturn memory(read)", calls[2], StringComparison.Ordinal);
        Assert.Contains("call void asm sideeffect inteldialect \"nop\", \"~{dirflag},~{fpsr},~{flags}\"()", calls[3], StringComparison.Ordinal);
        Assert.EndsWith(") nounwind memory(inaccessiblemem: readwrite)", calls[3], StringComparison.Ordinal);
        Assert.Contains("\"=&{si},={ax},={cx},={dx},={di},={r8},={r9},={r10},={r11},={xmm0},", calls[4], StringComparison.Ordinal); // rsi once, as the output names it
        Assert.Contains(",={xmm15},~{xmm16},", calls[4], StringComparison.Ordinal); // Rust 1.91's list: AVX-512's registers, which no operand names, as clobbers
        Assert.Contains(",~{xmm31},~{k0},", calls[4], StringComparison.Ordinal);
        Assert.Contains(",~{k7},~{st},~{st(1)},", calls[4], StringComparison.Ordinal);
        Assert.Contains(",~{mm7},~{tmm0},", calls[4], StringComparison.Ordinal);
        Assert.Contains(",~{tmm7},~{dirflag},", calls[4], StringComparison.Ordinal);
        Assert.Contains("\"={ax},={cx},={dx},={r8},={r9},={r10},={r11},={xmm0},", calls[5], StringComparison.Ordinal); // no rsi, no rdi
        Assert.Contains(",={xmm5},={xmm6},", calls[5], StringComparison.Ordinal); // xmm6 to xmm15 too, whose upper halves no callee keeps
        Assert.Contains(",={xmm15},~{xmm16},", calls[5], StringComparison.Ordinal);

        const string naked = "long Nine() => 9\n\nnaked long Forward() {\n    asm(\"jmp {f}\", f = sym Nine)\n}\n\nprint(Forward())\n";
        const string symbol = @"\\22[^\\""]*\bForward\b[^\\""]*\\22"; // the function's symbol, quoted as LLVM writes a quote in a string
        foreach (var (target, typed) in new[] { (Target.Linux, $@"module asm ""\.type {symbol},@function"""), (Target.Windows, $@"module asm ""\.def {symbol}""") })
        {
            var emitted = Compile(naked, Builder.CheckRuntime(target), testBuild: true, "raw").Program;
            Assert.True(emitted is not null, $"no program for {target}");
            var ir = emitted.Ir.ReplaceLineEndings("\n"); // the module's lines end as the system's do
            var module = string.Join("\n", ir.Split('\n').Where(l => l.StartsWith("module asm ", StringComparison.Ordinal) || l.StartsWith("@llvm.compiler.used", StringComparison.Ordinal)));
            Assert.True(Regex.IsMatch(module, typed), $"{target}:\n{module}");
            Assert.Matches($@"module asm ""{symbol}:""", module);
            Assert.Contains("module asm \".p2align 4\"", module, StringComparison.Ordinal);
            Assert.Contains("module asm \".popsection\"", module, StringComparison.Ordinal); // the section the module's assembly was in, given back
            Assert.Contains(target == Target.Windows ? "module asm \".pushsection .text,\\22xr\\22\"" : "module asm \".pushsection .text\"", module, StringComparison.Ordinal);
            Assert.Matches(@"module asm ""jmp \\22[^\\""]*\bNine\b[^\\""]*\\22""", module); // the `sym` as the symbol it names
            Assert.Matches(@"@llvm\.compiler\.used = appending global \[1 x ptr\] \[ptr @""[^""]*\bNine\b[^""]*""\]", module);
            Assert.Matches(@"(?m)^declare dso_local i64 @""[^""]*\bForward\b[^""]*""\(\)$", ir);
            Assert.DoesNotMatch(@"(?m)^define [^\n]*@""[^""]*\bForward\b", ir); // no body of LLVM's, so no prologue
        }
    }

    [Fact]
    public void White_space_after_the_operand_of_a_placeholder_is_set_aside_as_Rusts_parser_sets_it_aside()
    {
        // R11 (assumed: Rust's reading of a template, as section 3 marks it): `{ }` takes the operands without a name in their order, `{0 }` the
        // first and `{o }` the one named `o`, as `{}`, `{0}` and `{o}` do, as Rust's parser sets white space aside after the operand
        // (rustc_parse_format's `argument`); the program the emitter writes from them runs and prints twice its input
        const string text = "long a = 1\nmut long b = 0\nraw {\n    asm(\"lea {o }, [{ } + {0 }]\", in(reg) a, o = out(reg) b)\n}\nprint(b)\n";
        Ran(BuildAndRun(text, "asm-white-space", "raw"), 0, ["2"], "");
    }

    [Fact]
    public void White_space_at_the_end_of_a_modifier_is_set_aside_and_an_empty_modifier_is_none_as_Rusts_parser_reads_them()
    {
        // R11 (assumed: Rust's reading of a template, as section 3 marks it): `{o:e }` is `{o:e}`, the low 32 bits of `o`'s register, as
        // Rust's parser sets white space aside before the `}` (rustc_parse_format's `next`), and `{0:}` and `{0: }` are `{0}`, the 64 bits
        // of the first operand's, as an empty modifier is none (rustc_builtin_macros' `expand_preparsed_asm`); the program the emitter
        // writes from them runs and prints the low 32 bits of twice its input, 2 of 2^32 + 2, where all 64 would print 4294967298
        const string text = "long a = 2147483649\nmut long b = 0\nraw {\n    asm(\"lea {o:e }, [{0:} + {0: }]\", in(reg) a, o = out(reg) b)\n}\nprint(b)\n";
        Ran(BuildAndRun(text, "asm-modifier-white-space", "raw"), 0, ["2"], "");
    }

    [Fact]
    public void On_an_arm_machine_a_naked_function_is_assembly_of_the_module_and_an_asm_is_not_supported_at_its_line()
    {
        // R12 on 64-bit Arm: a `naked` function is the module's assembly there as on x86-64, in the one syntax Arm's assembler reads, on Linux typed `%function`, since `@` begins a comment in it, and on Windows, whose module is
        // COFF, named by `.def` and typed `.type 32`, as on x86-64; on an Arm machine it runs. R11: an `asm` statement, whose operands the checker reads for x86-64 alone, gets one `not supported` at its line in a build for Arm and
        // no assembly of x86-64 in a module of Arm; the same program builds for x86-64 (the control)
        const string asm = "mut long n = 1\nraw {\n    asm(\"add {r}, 1\", r = inout(reg) n)\n}\nprint(n)\n";
        var refused = Builder.Compile(SourceText.FromString("program.kz", asm), ["raw"], toolchain.For(Cpu.ArmBaseline), testBuild: true, cpu: () => Cpu.ArmBaseline);
        Assert.Null(refused.Program);
        var d = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 3), (d.Kind, d.Line));
        Assert.NotNull(Builder.Compile(SourceText.FromString("program.kz", asm), ["raw"], toolchain.For(Cpu.Baseline), testBuild: true, cpu: () => Cpu.Baseline).Program); // x86-64's baseline, whatever machine runs the test

        const string naked = "long Two() => 2\n\nnaked long Seven() {\n    asm(\"mov x0, #7\", \"ret\")\n}\n\nprint(Seven())\n";
        var built = Builder.Compile(SourceText.FromString("program.kz", naked), ["raw"], toolchain.For(Cpu.ArmBaseline), testBuild: true, cpu: () => Cpu.ArmBaseline);
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var module = string.Join("\n", built.Program.Ir.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("module asm ", StringComparison.Ordinal)));
        Assert.Matches(OperatingSystem.IsWindows() ? @"module asm ""\.def \\22[^\\""]*\bSeven\b[^\\""]*\\22""\nmodule asm ""\.scl 3""\nmodule asm ""\.type 32""" : @"module asm ""\.type \\22[^\\""]*\bSeven\b[^\\""]*\\22,%function""", module); // the module of the host's system on Arm
        Assert.Contains("module asm \"mov x0, #7\"", module, StringComparison.Ordinal);
        Assert.DoesNotContain("_syntax", module, StringComparison.Ordinal);
        if (Builder.HostCpu.X86)
        {
            return; // the run, on an Arm machine alone
        }

        Ran(Toolchain.Run(toolchain.Build(built.Program, "naked-arm")), 0, ["7"], "");
    }

    [Fact]
    public void The_switch_of_every_target_and_architecture_is_assembled_by_clang_for_its_machine()
    {
        // section 2, the switch of a thread to an actor's stack, a `naked` function of each architecture's directory:
        // the program of each pair is emitted on this machine and compiled into an object by clang for the pair's machine, so
        // that the assembler of each reads its switch, whose last load from the save area the module holds
        var counter = "actor Counter {\n    mut long count = 0\n\n    pub void Add(long n) {\n        count = count + n\n    }\n\n    pub long Get() => count\n}\n\nc = spawn Counter()\nsend c.Add(2)\nprint(c.Get())\n";
        foreach (var (target, arch, triple, last) in new[]
        {
            (Target.Linux, Arch.X64, "x86_64-unknown-linux-gnu", "mov r15, qword ptr [rsi + 48]"),
            (Target.Windows, Arch.X64, "x86_64-pc-windows-msvc", "mov r15, qword ptr [rdx + 64]"),
            (Target.Linux, Arch.Arm64, "aarch64-unknown-linux-gnu", "ldr x16, [x1, #104]"),
            (Target.Windows, Arch.Arm64, "aarch64-pc-windows-msvc", "ldr x16, [x1, #104]"),
        })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", counter), [], Builder.CheckRuntime(target, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir;
            Assert.Contains($"module asm \"{last}\"", ir, StringComparison.Ordinal);
            var directory = Path.Combine(toolchain.Directory, $"switch-{triple}");
            Directory.CreateDirectory(directory);
            var input = Path.Combine(directory, "program.ll");
            File.WriteAllText(input, ir);
            var (code, _, error) = Processes.Capture(toolchain.Clang.Path, [$"--target={triple}", "-O0", "-c", input, "-o", Path.Combine(directory, "program.o")], null, TimeSpan.FromMinutes(2));
            Assert.True(code == 0, $"{triple}: {error}");
        }
    }

    [Fact]
    public void A_call_of_std_s_LeadingZeros_is_llvm_s_ctlz_and_no_function_of_it_is_emitted()
    {
        // #K694: the parse of a `double` and of a `float` reaches `Lemire` and `LemireFloat`, which call std's `LeadingZeros`; each
        // call is LLVM's `ctlz` of the 64 bits with `i1 false`, truncated to an `int`, and no function of `LeadingZeros` is
        // defined, for each system and architecture the build emits for
        const string program = "match double.Parse(\"1.5\") {\n    double d => print(d)\n    ParseError e => print(e)\n}\n\nmatch float.Parse(\"2.5\") {\n    float f => print(f)\n    ParseError e => print(e)\n}\n";
        foreach (var (target, arch) in new[] { (Target.Linux, Arch.X64), (Target.Windows, Arch.X64), (Target.Linux, Arch.Arm64), (Target.Windows, Arch.Arm64) })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", program), [], Builder.CheckRuntime(target, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, $"{target} {arch}: " + string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir;
            Assert.DoesNotMatch(new Regex(@"^define [^\n]*@""?std\.LeadingZeros\b", RegexOptions.Multiline), ir);
            foreach (var lemire in new[] { "Lemire", "LemireFloat" })
            {
                var body = Regex.Match(ir, $@"^define [^\n]*@""?std\.{lemire}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(body.Success, $"{target} {arch}: no function of `{lemire}` in the IR");
                Assert.Matches(@"(%[\w.]+) = call i64 @llvm\.ctlz\.i64\(i64 %[\w.]+, i1 false\)[^\n]*\n\s*%[\w.]+ = trunc i64 \1 to i32", body.Groups[1].Value); // a line may end in its `!dbg`
                Assert.DoesNotContain("LeadingZeros", body.Groups[1].Value);
            }
        }
    }

    [Fact]
    public void The_LeadingZeros_the_emitter_makes_ctlz_is_std_s_one_of_one_ulong_and_a_narrower_argument_reaches_it_widened()
    {
        // #K694: the function whose call is `ctlz` is the one top-level `LeadingZeros` of std whose parameters are one `ulong`, so that an
        // overload for another type leaves the build as it was, where the lookup by the name alone found two, and none or two such are the
        // compiler's own error, which names `LeadingZeros(ulong)`; the argument is converted to the parameter's `ulong` as the argument of
        // every call is, where a `uint` reached `ctlz` as an `i32` written as an `i64`. A program cannot call `LeadingZeros`, so each case
        // edits std and parses a `double`, which reaches `Lemire`
        const string path = "std/std.kz";
        var program = SourceText.FromString("program.kz", "match double.Parse(\"1.5\") {\n    double d => print(d)\n    ParseError e => print(e)\n}\n");
        var std = Encoding.UTF8.GetString(Runtime.Files.Single(f => f.Path == path).Bytes).ReplaceLineEndings("\n");
        CheckedRuntime Edited(Func<string, string> edit, List<string> errors)
        {
            var files = Runtime.Files.Select(f => f.Path == path ? new RuntimeFile(f.Path, Encoding.UTF8.GetBytes(edit(std))) : f).ToList();
            Assert.NotEqual(Runtime.Files.Select(f => f.Bytes), files.Select(f => f.Bytes)); // std did change
            return Runtime.Check(files, Target.Linux, Arch.X64, errors);
        }

        string Lemire(CheckedRuntime runtime)
        {
            var compilation = Builder.Compile(program, [], runtime, true, cpu: () => Cpu.Baseline);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var body = Regex.Match(compilation.Program.Ir, @"^define [^\n]*@""?std\.Lemire\b[^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(body.Success, "no function of `Lemire` in the IR");
            return body.Groups[1].Value;
        }

        var overloadErrors = new List<string>();
        var overload = Lemire(Edited(t => t + "\nint LeadingZeros(uint w) => 32\n", overloadErrors));
        Assert.Empty(overloadErrors);
        Assert.Matches(@"call i64 @llvm\.ctlz\.i64\(i64 %[\w.]+, i1 false\)", overload);
        Assert.DoesNotContain("LeadingZeros", overload);

        var narrowErrors = new List<string>();
        var narrow = Lemire(Edited(t => t.Replace("LeadingZeros(w)", "LeadingZeros(uint(w))", StringComparison.Ordinal), narrowErrors));
        Assert.Empty(narrowErrors);
        var zeros = Regex.Match(narrow, @"call i64 @llvm\.ctlz\.i64\(i64 (%[\w.]+), i1 false\)");
        Assert.True(zeros.Success, narrow);
        Assert.Matches($@"{Regex.Escape(zeros.Groups[1].Value)} = zext i32 %[\w.]+ to i64", narrow);

        var noneErrors = new List<string>();
        var none = Edited(t => t.Replace("int LeadingZeros(ulong w)", "int LeadingZeros(uint w)", StringComparison.Ordinal).Replace("LeadingZeros(w)", "LeadingZeros(uint(w))", StringComparison.Ordinal).Replace("LeadingZeros(ulong(steps) | 4uL)", "LeadingZeros(uint(steps | 4))", StringComparison.Ordinal).Replace("LeadingZeros(~w & (w -% 1UL))", "LeadingZeros(uint(w))", StringComparison.Ordinal), noneErrors);
        Assert.Empty(noneErrors);
        var noneThrown = Assert.Throws<InvalidOperationException>(() => Builder.Compile(program, [], none, true, cpu: () => Cpu.Baseline));
        Assert.Contains("has 0 functions `LeadingZeros(ulong)`", noneThrown.Message, StringComparison.Ordinal);

        var twoErrors = new List<string>();
        var two = Edited(t => t + "\nint LeadingZeros(ulong v) => 64\n", twoErrors);
        var again = std.Split('\n').Length + 1;
        Assert.Contains(twoErrors, e => e.StartsWith($"{path}:{again}: duplicate-function: ", StringComparison.Ordinal)); // the check refuses it
        var twoThrown = Assert.Throws<InvalidOperationException>(() => Builder.Compile(program, [], two, true, cpu: () => Cpu.Baseline));
        Assert.Contains("has 2 functions `LeadingZeros(ulong)`", twoThrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_lock_word_s_wait_and_wake_call_futex_by_its_number_on_each_architecture_and_windows_waits_on_the_address()
    {
        // section 2: `futex` is 202 on x86-64, and 98 on AArch64, where 202 is `accept`, so each Linux
        // architecture's file gives the lock word's wait and wake with its own number, which every program reaches through the lock of
        // its streams (`Print`): the wait by `FUTEX_WAIT_PRIVATE` (128) while the word holds the value the lock gives it, 2, with no time
        // limit or, for the writer of the log lines (`LockWaitFor`, issue K1247), with the address of one, and the wake of one by
        // `FUTEX_WAKE_PRIVATE` (129); Windows waits by `WaitOnAddress` on the 4 bytes of the word with no time limit (`INFINITE`), or with
        // one in milliseconds, and wakes by `WakeByAddressSingle`, as Rust's futex does there
        const string windowsWait = @"@WaitOnAddress\(ptr %[\w.]+, ptr %[\w.]+, i64 4, i32 -1\)";
        const string windowsFor = @"@WaitOnAddress\(ptr %[\w.]+, ptr %[\w.]+, i64 4, i32 %[\w.]+\)";
        foreach (var (target, arch, wait, waitFor, wake) in new[]
        {
            (Target.Linux, Arch.X64, @"@syscall\(i64 202, ptr %[\w.]+, i64 128, i64 %[\w.]+, i64 0\)", @"@syscall\(i64 202, ptr %[\w.]+, i64 128, i64 %[\w.]+, ptr %[\w.]+\)", @"@syscall\(i64 202, ptr %[\w.]+, i64 129, i64 1\)"),
            (Target.Linux, Arch.Arm64, @"@syscall\(i64 98, ptr %[\w.]+, i64 128, i64 %[\w.]+, i64 0\)", @"@syscall\(i64 98, ptr %[\w.]+, i64 128, i64 %[\w.]+, ptr %[\w.]+\)", @"@syscall\(i64 98, ptr %[\w.]+, i64 129, i64 1\)"),
            (Target.Windows, Arch.X64, windowsWait, windowsFor, @"@WakeByAddressSingle\(ptr %"),
            (Target.Windows, Arch.Arm64, windowsWait, windowsFor, @"@WakeByAddressSingle\(ptr %"),
        })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", "print(1)\n"), [], Builder.CheckRuntime(target, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir;
            foreach (var (function, call) in new[] { ("LockWait", wait), ("LockWaitFor", waitFor), ("LockWake", wake) })
            {
                var body = Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(body.Success, $"{target} {arch}: no `{function}` in the module");
                Assert.True(Regex.IsMatch(body.Groups[1].Value, call), $"{target} {arch}: no `{call}` in `{function}`:\n{body.Groups[1].Value}");
            }

            // the value the wait sleeps on, which the lock gives it: 2, taken with a thread that may sleep (`Lock`)
            var locked = Regex.Match(ir, @"^define [^\n]*@""rt\.common\.Lock\.[0-9]+""\([^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(locked.Success, $"{target} {arch}: no `Lock` in the module");
            Assert.True(Regex.IsMatch(locked.Groups[1].Value, @"@""?rt\.sys\.LockWait\b[^\n(]*\(ptr %[\w.]+, i32 2\)"), $"{target} {arch}: `Lock` waits on no 2:\n{locked.Groups[1].Value}");
            Assert.Equal(target == Target.Linux ? 4 : 0, Regex.Count(ir, @"@syscall\(i64 (202|98), ")); // the two waits, the wake of one and the wake of all, and no other number of the two
        }
    }

    [Fact]
    public void The_functions_that_an_end_of_the_process_calls_are_published_after_what_names_them()
    {
        // issue K1247: the thread that writes the first log line names two functions to the system's code, one that runs before `Exit` (`EndWatch`) and one that
        // a signal or an event of the console asks (`SignalWatch`). Another thread can end the process, or run the handler, at that moment, so each block is stored
        // once it holds all it has, by a store that releases it, and is read by a load that acquires it. So are the words of `Environment.NextSignal`
        // (`SignalsTake`), since the handler of the log lines can run on another thread at the first such call (the round of pull request K1465)
        foreach (var (target, arch) in new[] { (Target.Linux, Arch.X64), (Target.Linux, Arch.Arm64), (Target.Windows, Arch.X64), (Target.Windows, Arch.Arm64) })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", "Log.Information(\"a\")\nprint(Environment.NextSignal())\n"), [], Builder.CheckRuntime(target, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir;
            foreach (var word in new[] { "endWords", "askWords", "signalPage" })
            {
                Assert.Single(Regex.Matches(ir, $@"store atomic ptr %[\w.]+, ptr @""s\.rt\.sys\.{word}"" release, align 8"));
                Assert.Single(Regex.Matches(ir, $@"load atomic ptr, ptr @""s\.rt\.sys\.{word}"" acquire, align 8"));
                Assert.Empty(Regex.Matches(ir, $@"store ptr %[\w.]+, ptr @""s\.rt\.sys\.{word}"""));
            }

            // the numbers of the two calls of a kernel timer and the bound, which Linux's handler reads
            var body = Regex.Match(ir, @"^define [^\n]*@""?rt\.sys\.SignalWatch\b[^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
            var before = body[..body.IndexOf("store atomic ptr", StringComparison.Ordinal)];
            Assert.Equal(target == Target.Linux ? 3 : 0, Regex.Count(before, @"store i64 %[\w.]+, ptr %t"));
        }
    }

    [Fact]
    public void The_threads_that_wait_for_a_walk_of_the_actors_waits_are_woken_all_at_once()
    {
        // section 6: a thread that looks for a `deadlock` holds the others at one word, and its end wakes each of them by one call
        // (`WorldLeft`), as does a worker that hands the end of the process to the main thread, which can be any of the sleepers
        // (`EndHanded`): by the largest `int` for the count of `futex` on Linux, and on Windows by `WakeByAddressAll`, since
        // `WakeByAddressSingle` does not say whether it woke one, which left every waiter but one asleep (issue K1204). The control is
        // the wake of one (`LockWake`), which neither of the two calls and which the lock's end still does
        const string text = "actor Counter {\n    mut int n = 0\n\n    pub int Next() {\n        n = n + 1\n        return n\n    }\n}\n\nc = spawn Counter()\nprint(c.Next())\n";
        foreach (var (target, arch, all) in new[]
        {
            (Target.Linux, Arch.X64, @"@syscall\(i64 202, ptr %[\w.]+, i64 129, i64 2147483647\)"),
            (Target.Linux, Arch.Arm64, @"@syscall\(i64 98, ptr %[\w.]+, i64 129, i64 2147483647\)"),
            (Target.Windows, Arch.X64, @"@WakeByAddressAll\(ptr %"),
            (Target.Windows, Arch.Arm64, @"@WakeByAddressAll\(ptr %"),
        })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(target, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir;
            string Body(string function)
            {
                var body = Regex.Match(ir, $@"^define [^\n]*@""?rt\.{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(body.Success, $"{target} {arch}: no `{function}` in the module");
                return body.Groups[1].Value;
            }

            Assert.Matches(all, Body(@"sys\.LockWakeAll"));
            foreach (var function in new[] { @"common\.WorldLeft", @"common\.EndHanded" })
            {
                Assert.Matches(@"@""?rt\.sys\.LockWakeAll\b", Body(function));
                Assert.DoesNotMatch(@"@""?rt\.sys\.LockWake\b", Body(function));
            }

            Assert.Matches(@"@""?rt\.sys\.LockWake\b", Body(@"common\.Unlock"));
        }
    }

    [Fact]
    public void A_build_with_fine_timers_asks_windows_for_a_period_of_1_ms_at_its_start_and_is_the_build_without_it_on_linux()
    {
        // section 6 (assumed there: the form, a flag of `kurz build`): on Windows `main` calls the runtime's `FineTimers` after the
        // runtime's start and before the program's first statement, and `FineTimers` calls `timeBeginPeriod` of `winmm` with 1; the build
        // without the flag, the control, has neither the call nor the library; a build for Linux emits the same module with the flag as
        // without it
        const string text = "print(1)\n";
        foreach (var (arch, cpu) in new[] { (Arch.X64, Cpu.Baseline), (Arch.Arm64, Cpu.ArmBaseline) })
        {
            var runtime = Builder.CheckRuntime(Target.Windows, arch);
            var fine = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, true, cpu: () => cpu, fineTimers: true).Program;
            var plain = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, true, cpu: () => cpu).Program;
            Assert.True(fine is not null && plain is not null, $"{arch}: no program");
            var ir = fine.Ir.ReplaceLineEndings("\n");
            var main = Regex.Match(ir, @"^define i32 @main\(i32 %argc, ptr %argv\)[^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(main.Success, $"{arch}: no `main`");
            Assert.Matches(@"call void @""?rt\.common\.Start\b[^\n]*\n\s*call void @""?rt\.sys\.FineTimers\b[^\n]*\n\s*call void @kz\.main\(\)", main.Groups[1].Value);
            var body = Regex.Match(ir, @"^define [^\n]*@""?rt\.sys\.FineTimers\b[^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(body.Success, $"{arch}: no `FineTimers` in the module");
            Assert.Matches(@"call i32 @timeBeginPeriod\(i32 1\)", body.Groups[1].Value);
            Assert.Contains("winmm", fine.Libraries);
            Assert.DoesNotContain("timeBeginPeriod", plain.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain("FineTimers", plain.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain("winmm", plain.Libraries);
        }

        var linux = Builder.CheckRuntime(Target.Linux, Arch.X64);
        var without = Builder.Compile(SourceText.FromString("program.kz", text), [], linux, true, cpu: () => Cpu.Baseline).Program;
        var flagged = Builder.Compile(SourceText.FromString("program.kz", text), [], linux, true, cpu: () => Cpu.Baseline, fineTimers: true).Program;
        Assert.True(without is not null && flagged is not null, "no program for Linux");
        Assert.Equal(without.Ir, flagged.Ir);
        Assert.Equal(without.Libraries, flagged.Libraries);
    }

    /// <summary>
    /// The functions of the runtime of Windows, x64 and Arm64, that a program with a <c>spawn</c> emits, each body by its name, for the
    /// tests of the poller and of the pool of blocking calls, or those the program <paramref name="text"/> emits where it is given.
    /// </summary>
    private static IEnumerable<(Arch Arch, Func<string, string> Body)> WindowsBodies(string text = "actor A {\n    pub int Get() => 1\n}\n\na = spawn A()\nprint(a.Get())\n")
    {
        foreach (var (arch, cpu) in new[] { (Arch.X64, Cpu.Baseline), (Arch.Arm64, Cpu.ArmBaseline) })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Windows, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            yield return (arch, function =>
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            });
        }
    }

    /// <summary>The lines of <paramref name="body"/> that match <paramref name="lines"/> in their order, other lines between them.</summary>
    private static void InOrder(Arch arch, string function, string body, params string[] lines) =>
        Assert.True(Regex.IsMatch(body, string.Join(@"[^\n]*\n(?:[^\n]*\n)*?[^\n]*?", lines)), $"{arch}: `{function}` lacks, in this order, {string.Join(" / ", lines)}:\n{body}");

    [Fact]
    public void The_poller_of_windows_is_a_completion_port_per_thread_that_an_event_wakes_by_one_packet()
    {
        // section 6 (assumed there: the mechanism): the poller of a thread is a completion port of its own, made with one thread
        // that runs its packets; an event is 1073741824 and its index in a table of 65536 the process installs once, by a
        // compare-exchange; a signal swaps its count to 1 and posts one packet, its descriptor as the key and `EPOLLIN` as the count of
        // bytes, only where the count was 0 and a port stands; an arming stores the thread's port and posts where the count stands,
        // both sequentially consistent, so that of a signal and an arming that meet one posts; a drain sets the count to 0; the wait is
        // `GetQueuedCompletionStatusEx`, not alertable, `WAIT_TIMEOUT` (258) giving 0, each entry's key at 0 and its count of bytes at
        // 24 of its 32 bytes; the bound in milliseconds rounded up; a descriptor that is no event is a socket's, which `SocketPoll`
        // polls
        foreach (var (arch, body) in WindowsBodies())
        {
            var made = body("EventNew");
            InOrder(arch, "EventNew", made, @"cmpxchg ptr %[\w.]+, i64 0, i64 %[\w.]+ acq_rel acquire", @"atomicrmw add ptr %[\w.]+, i64 1 monotonic",
                @"icmp sge i64 %[\w.]+, 65536", @"ret i64 -4\b", @"@llvm\.sadd\.with\.overflow\.i64\(i64 1073741824, i64 %");
            InOrder(arch, "EventAt", body("EventAt"), @"@llvm\.ssub\.with\.overflow\.i64\(i64 %[\w.]+, i64 1073741824\)", @"icmp sge i64 %[\w.]+, 65536",
                @"load atomic i64, ptr %[\w.]+ acquire", @"@llvm\.smul\.with\.overflow\.i64\(i64 %[\w.]+, i64 16\)");

            InOrder(arch, "EventSignal", body("EventSignal"), @"call ptr @""?rt\.sys\.EventAt\b", @"icmp ne ptr %[\w.]+, null", @"call void @""?rt\.sys\.Signalled\b");
            var signal = body("Signalled");
            var swap = Regex.Match(signal, @"(%[\w.]+) = atomicrmw xchg ptr %[\w.]+, i64 1 seq_cst");
            Assert.True(swap.Success, $"{arch}: `Signalled` swaps no 1:\n{signal}");
            InOrder(arch, "Signalled", signal, $@"(%[\w.]+) = icmp eq i64 {Regex.Escape(swap.Groups[1].Value)}, 0", @"br i1 %[\w.]+, label %then",
                @"load atomic i64, ptr %[\w.]+ seq_cst", @"icmp ne i64 %[\w.]+, 0", @"call i32 @PostQueuedCompletionStatus\(ptr %[\w.]+, i32 1, i64 %[\w.]+, ptr null\)");
            Assert.Single(Regex.Matches(signal, "@PostQueuedCompletionStatus"));
            Assert.Matches(@"store atomic i64 0, ptr %[\w.]+ seq_cst", body("EventDrain"));

            var add = body("PollAdd");
            InOrder(arch, "PollAdd", add, @"call i64 @""?rt\.sys\.SocketPoll\b", @"call i64 @""?rt\.sys\.Port\b", @"store atomic i64 %[\w.]+, ptr %[\w.]+ seq_cst",
                @"(%[\w.]+) = load atomic i64, ptr %[\w.]+ seq_cst", @"icmp ne i64 %[\w.]+, 0", @"call i32 @PostQueuedCompletionStatus\(ptr %[\w.]+, i32 1, i64 %[\w.]+, ptr null\)");
            InOrder(arch, "Port", body("Port"), @"inttoptr i64 -1 to ptr", @"call ptr @CreateIoCompletionPort\(ptr %[\w.]+, ptr null, i64 0, i32 1\)");

            var wait = body("PollWait");
            InOrder(arch, "PollWait", wait, @"call i64 @""?rt\.sys\.Milliseconds\b", @"icmp sgt i64 %[\w.]+, 64",
                @"call i32 @GetQueuedCompletionStatusEx\(ptr %[\w.]+, ptr %[\w.]+, i32 %[\w.]+, ptr %[\w.]+, i32 %[\w.]+, i32 0\)", @"icmp eq i32 %[\w.]+, 258", @"ret i64 0\b",
                @"@llvm\.smul\.with\.overflow\.i64\(i64 %[\w.]+, i64 32\)", @"sext i32 24 to i64", @"load i32, ptr %");
            InOrder(arch, "Milliseconds", body("Milliseconds"), @"sdiv i64 %[\w.]+, %[\w.]+", @"srem i64 %[\w.]+, %[\w.]+", @"icmp ne i64 %[\w.]+, 0",
                @"@llvm\.sadd\.with\.overflow\.i64\(i64 %[\w.]+, i64 1\)", @"icmp sgt i64 %[\w.]+, 2147483647");
        }
    }

    [Fact]
    public void The_pool_of_blocking_calls_on_windows_runs_on_threads_of_2_mib_under_a_slim_lock_and_wakes_the_thread_that_handed_a_job()
    {
        // S10 (issue K661, as Tokio's blocking pool; section 6 for the mechanism, assumed there): a thread starts by `CreateThread` with
        // 2 MiB reserved (`STACK_SIZE_PARAM_IS_A_RESERVATION`, 65536) where fewer than 512 run, an idle one woken where one waits; the
        // queue stands under a slim reader/writer lock; an idle thread waits 10 seconds on the condition and ends at `ERROR_TIMEOUT`
        // (1460); a job done goes to the box of the worker thread that handed it, a swap of its end, and that thread's event at 24 of
        // the box is signalled, or among the jobs done, the pool's event at 160 signalled; a look at the jobs done clears the flag of the
        // registration at 192 and drains the event before it takes them
        foreach (var (arch, body) in WindowsBodies())
        {
            InOrder(arch, "Submit", body("Submit"), @"call void @AcquireSRWLockExclusive\(", @"call void @WakeConditionVariable\(", @"icmp slt i32 %[\w.]+, 512",
                @"call void @ReleaseSRWLockExclusive\(");
            Assert.Matches(@"call ptr @CreateThread\(ptr null, i64 2097152, ptr @""?rt\.sys\.PoolThread\b[^\n(]*, ptr %[\w.]+, i32 65536, ptr null\)", body("Started"));
            var thread = body("PoolThread");
            InOrder(arch, "PoolThread", thread, @"call void @""?rt\.sys\.JobRun\b", @"atomicrmw xchg ptr %[\w.]+, ptr %[\w.]+ acq_rel", @"sext i32 24 to i64",
                @"call void @""?rt\.sys\.EventSignal\b", @"call void @AcquireSRWLockExclusive\(", @"sext i32 160 to i64", @"call void @""?rt\.sys\.EventSignal\b",
                @"call i32 @SleepConditionVariableSRW\(ptr %[\w.]+, ptr %[\w.]+, i32 10000, i32 0\)", @"icmp eq i32 %[\w.]+, 1460", @"call void @ReleaseSRWLockExclusive\(");
            InOrder(arch, "PoolDone", body("PoolDone"), @"sext i32 192 to i64", @"store i32 0, ptr %", @"call void @""?rt\.sys\.EventDrain\b",
                @"call void @AcquireSRWLockExclusive\(");
            Assert.Matches(@"store i64 -87, ptr %", body("JobMade"));
        }
    }

    [Fact]
    public void A_build_for_windows_hands_an_opening_a_read_a_write_and_a_lookup_to_the_pool_as_a_build_for_linux_does()
    {
        // S10, S11: in a build for Windows an opening, a read and a write of a file and the lookup of a name are jobs of the
        // pool of threads for blocking calls of the kinds 3, 1, 2 and 5 where the thread hands a call (`Handing`, which reads
        // whether a cut call on the descriptor stands, `CutBefore`), each job given back once its call read the result
        // (`Unhanded`), and a cut read or write put among the cut calls (`CutListed`); the pool's thread makes those four
        // kinds by the code a thread with no waiter runs (`JobRun`, `JobMade`), a read or a write after the cut calls on its
        // descriptor ended (`Behind`, which waits with no bound, -1, on the condition the end of a read or a write wakes,
        // `JobEnded`, after `JobRun`); a close takes the descriptor's ended cut calls out of the list and marks those that
        // have not ended, 16 at 72, returning 0 before its `CloseHandle` where one has not (`CutDropped`), and the end of the
        // last such call, `(flags & 17) == 16` giving -1 where another runs (`Closing`), closes the handle once the pool's
        // lock is let go (`JobEnded`; issue K772, as a build for Linux closes it); and a job the scheduler drops closes the
        // handle an opening gave and gives back the list a lookup gave (`JobDropped`). The pool's thread and the drop make a
        // lookup's calls through the function its `Lookup` stores in the job before it hands it (`LookupCall`,
        // `LookupCalled`), 1 the lookup and every other the list given back, so that a program that looks up no name links no
        // `ws2_32` (S11)
        const string text = "void | IoError Main() {\n    f = File.Create(\"pool.txt\")\n    f.Write(\"x\".Bytes)\n    f.Close()\n    c = TcpStream.Connect(\"db.local:5432\")\n    c.Close()\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        const string handed = @"call i64 @""?rt\.sys\.Handed\b";
        const string unhanded = @"call void @""?rt\.sys\.Unhanded\b";
        foreach (var (arch, body) in WindowsBodies(text))
        {
            InOrder(arch, "OpenedTo", body("OpenedTo"), @"call ptr @""?rt\.sys\.PathHanding\b[^\n(]*\(i64 3, ", handed, unhanded, @"call ptr @CreateFileW\(");
            InOrder(arch, "PathHanding", body("PathHanding"), @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 %[\w.]+, i32 -1, ");
            InOrder(arch, "ReadHandle", body("ReadHandle"), @"call [^\n@]*@""?rt\.sys\.Socketed\b", @"call ptr @""?rt\.sys\.ReadAsked\b", @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 1, i32 %", handed,
                @"call void @""?rt\.sys\.CutListed\b", @"call i64 @""?rt\.sys\.AskedEnded\b", unhanded, @"call i64 @""?rt\.sys\.ReadPlaced\b", @"call i32 @ReadFile\(");
            InOrder(arch, "WriteHandle", body("WriteHandle"), @"call [^\n@]*@""?rt\.sys\.Socketed\b", @"call [^\n@]*@""?rt\.sys\.OwnBegan\b", @"call i64 @""?rt\.sys\.Written\b",
                @"call [^\n@]*@""?rt\.sys\.OwnEnded\b", @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 2, i32 %", handed, @"call void @""?rt\.sys\.CutListed\b", unhanded, @"call i64 @""?rt\.sys\.Written\b");
            InOrder(arch, "Written", body("Written"), @"call i32 @WriteFile\(");
            InOrder(arch, "Lookup", body("Lookup"), @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 5, i32 -1, ", @"store ptr @""?rt\.sys\.LookupCall\b", handed, unhanded,
                @"call i64 @""?rt\.sys\.Looked\b");
            InOrder(arch, "LookupCall", body("LookupCall"), @"icmp eq i32 %[\w.]+, 1\b", @"call i64 @""?rt\.sys\.Looked\b", @"call void @freeaddrinfo\(");
            Assert.Matches(@"call [^\n@]*@""?rt\.sys\.CutBefore\b", body("Handing"));

            var made = body("JobMade");
            foreach (var kind in new[] { 1, 2, 3, 5, 6 })
            {
                Assert.Matches($@"icmp eq i64 %[\w.]+, {kind}\b", made);
            }

            InOrder(arch, "JobRun", body("JobRun"), @"call i64 @""?rt\.sys\.JobMade\b");
            InOrder(arch, "JobMade", made, @"store i64 -87, ptr %", @"call i64 @""?rt\.sys\.Behind\b", @"call i64 @""?rt\.sys\.ReadHandle\b", @"call i64 @""?rt\.sys\.WriteHandle\b",
                @"call i64 @""?rt\.sys\.OpenedTo\b", @"call i64 @""?rt\.sys\.LookupCalled\b", @"call i64 @""?rt\.sys\.FlushDirectory\b");
            InOrder(arch, "PoolThread", body("PoolThread"), @"call void @""?rt\.sys\.JobRun\b", @"call void @""?rt\.sys\.JobEnded\b", @"atomicrmw xchg ptr %");
            InOrder(arch, "JobEnded", body("JobEnded"), @"call void @AcquireSRWLockExclusive\(", @"or i32 %[\w.]+, 1\b", @"and i32 %[\w.]+, 16\b",
                @"call i64 @""?rt\.sys\.Closing\b", @"call void @WakeAllConditionVariable\(", @"call void @ReleaseSRWLockExclusive\(", @"icmp sge i64 %[\w.]+, 0\b",
                @"call i32 @""?rt\.sys\.HandleClosed\b");
            InOrder(arch, "Behind", body("Behind"), @"call void @AcquireSRWLockExclusive\(", @"call i32 @SleepConditionVariableSRW\(ptr %[\w.]+, ptr %[\w.]+, i32 -1, i32 0\)",
                @"call void @ReleaseSRWLockExclusive\(");
            InOrder(arch, "CloseFile", body("CloseFile"), @"call i1 @""?rt\.sys\.CutDropped\b", @"br i1 %", @"ret i64 0\b", @"call i32 @""?rt\.sys\.HandleClosed\b");
            InOrder(arch, "HandleClosed", body("HandleClosed"), @"call void @""?rt\.sys\.PlaceMarked\b[^\n(]*\(i32 %[\w.]+, i64 0\)", @"call i32 @CloseHandle\(");
            InOrder(arch, "CutDropped", body("CutDropped"), @"and i32 %[\w.]+, 1\b", @"or i32 %[\w.]+, 16\b", @"call void @""?rt\.sys\.Unlisted\b");
            InOrder(arch, "Closing", body("Closing"), @"and i32 %[\w.]+, 17\b", @"icmp eq i32 %[\w.]+, 16\b", @"store i64 -1, ptr %",
                @"call void @""?rt\.sys\.Unlisted\b");
            InOrder(arch, "JobDropped", body("JobDropped"), @"call i32 @""?rt\.sys\.HandleClosed\b", @"call i64 @""?rt\.sys\.LookupCalled\b", unhanded);
        }
    }

    [Fact]
    public void A_build_for_windows_opens_a_file_for_overlapped_calls_and_asks_for_a_read_before_the_pool_has_it()
    {
        // Section 12: a file is opened with `FILE_FLAG_OVERLAPPED` (0x40000000) and gets a cell for its position, which the system
        // keeps for no such handle; a worker thread that runs an actor (`OwnCall`) calls `ReadFile` with an `OVERLAPPED` that holds the
        // position and, where the system says `ERROR_IO_PENDING` (997), asks once more without a wait whether the read has ended, so
        // that only one that has not (`ERROR_IO_INCOMPLETE`, 996) keeps its job for the pool, whose thread waits for its end
        // (`AskedEnded`) and makes it again where its thread ended (`ERROR_OPERATION_ABORTED`, 995); any other call on such a handle
        // waits on the thread that makes it (`PlacedCall`); the end of a file (`ERROR_HANDLE_EOF`, 38) and of a pipe (109, 232) are a
        // read of 0 bytes
        const string text = "void | IoError Main() {\n    f = File.OpenOrCreate(\"a.txt\")\n    mut into = Bytes()\n    f.Read(mut into, 4)\n    f.Write(into)\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, body) in WindowsBodies(text))
        {
            InOrder(arch, "OpenedTo", body("OpenedTo"), @"store i32 1073741824, ptr %", @"call ptr @CreateFileW\(ptr %[\w.]+, i32 %[\w.]+, i32 7, ptr null, i32 %[\w.]+, i32 %[\w.]+, ptr null\)", @"call i1 @""?rt\.sys\.PlaceBegun\b");
            // the access of a file to write (`GENERIC_WRITE`) is the same number, so that the store is held to the place the call reads its flags from
            var flags = Regex.Match(body("OpenedTo"), @"call ptr @CreateFileW\(ptr %[\w.]+, i32 %[\w.]+, i32 7, ptr null, i32 %[\w.]+, i32 (%[\w.]+), ptr null\)").Groups[1].Value;
            var place = Regex.Match(body("OpenedTo"), $@"^  {Regex.Escape(flags)} = load i32, ptr (%[\w.]+)", RegexOptions.Multiline);
            Assert.True(place.Success, $"{arch}: the flags of `CreateFileW` come from no place: {flags}");
            Assert.Matches($@"store i32 1073741824, ptr {Regex.Escape(place.Groups[1].Value)}\b", body("OpenedTo"));
            InOrder(arch, "ReadAsked", body("ReadAsked"), @"call i64 @""?rt\.sys\.PlaceState\b", @"call i1 @""?rt\.sys\.OwnCall\b", @"call ptr @""?rt\.sys\.JobLaid\b[^\n(]*\(i64 1, i32 %", @"call i64 @""?rt\.sys\.PlaceAt\b",
                @"call i32 @ReadFile\(", @"icmp eq i32 %[\w.]+, 997\b", @"call i32 @GetOverlappedResult\(ptr %[\w.]+, ptr %[\w.]+, ptr %[\w.]+, i32 0\)", @"call void @""?rt\.sys\.PlaceMoved\b", @"icmp ne i64 %[\w.]+, -996\b",
                @"call i1 @""?rt\.sys\.OwnEnded\b", @"call void @""?rt\.sys\.PlaceMarked\b[^\n(]*\(i32 %[\w.]+, i64 2\)");
            InOrder(arch, "AskedEnded", body("AskedEnded"), @"call i32 @GetOverlappedResult\(ptr %[\w.]+, ptr %[\w.]+, ptr %[\w.]+, i32 1\)", @"call void @""?rt\.sys\.PlaceMoved\b", @"icmp eq i64 %[\w.]+, -995\b",
                @"call i64 @""?rt\.sys\.ReadPlaced\b");
            InOrder(arch, "PlacedCall", body("PlacedCall"), @"call i64 @""?rt\.sys\.PlaceAt\b", @"call i32 @ReadFile\(", @"call i32 @WriteFile\(", @"icmp eq i32 %[\w.]+, 997\b",
                @"call i32 @GetOverlappedResult\(ptr %[\w.]+, ptr %[\w.]+, ptr %[\w.]+, i32 1\)", @"call void @""?rt\.sys\.PlaceMoved\b");
            foreach (var end in new[] { -38, -109, -232 })
            {
                Assert.Matches($@"icmp eq i64 %[\w.]+, {end}\b", body("ReadGiven"));
            }

            InOrder(arch, "JobMade", body("JobMade"), @"call i64 @""?rt\.sys\.Behind\b", @"and i32 %[\w.]+, 32\b", @"call i64 @""?rt\.sys\.AskedEnded\b", @"call i64 @""?rt\.sys\.ReadHandle\b");
        }
    }

    [Fact]
    public void A_build_for_windows_gives_a_line_of_print_that_its_stream_may_not_take_at_once_to_the_pool()
    {
        // A1, U33 (issue K1246): a pipe is asked how many bytes it takes at once by `NtQueryInformationFile` with `FilePipeLocalInformation` (24),
        // whose `WriteQuotaAvailable` stands at 28 and whose state, 3 where it is connected, at 32; what lacks there beyond the bytes this process
        // wrote since the pipe was last seen empty is a read that waits, so that the pipe is empty, takes its size beside it and lets go of
        // the count (`PipeOwn`), which each write raises for both streams; a line it has no room for, and every line
        // to a console, is -11 with nothing written, which `LineOut` hands to the pool whole (kind 7), and the thread of the pool lets the
        // stream go once it ended (`LineEnded`) and asked the pipe again; a line that its code's deadline cut and that ended within 10 ms gives
        // what its write gave, which the job says; a line that meets one under way pauses a millisecond at a time (`LinePaused`). With `2>&1` both
        // streams are one pipe, which the system says nothing of while a write on it waits: what the streams are is asked before the first write to
        // either, a write that can wait is counted, and no pipe is asked beside one (the round of pull request K1465)
        foreach (var (arch, body) in WindowsBodies("actor Teller {\n    pub int Tell() {\n        print(\"told\")\n        return 1\n    }\n}\n\nt = spawn Teller()\nt.Tell()\n"))
        {
            InOrder(arch, "StreamWay", body("StreamWay"), @"call i1 @""?rt\.sys\.Console\b", @"call i32 @GetFileType\(", @"icmp eq i32 %[\w.]+, 3\b");
            InOrder(arch, "Ways", body("Ways"), @"call void @AcquireSRWLockExclusive\(", @"call i32 @""?rt\.sys\.StreamWay\b[^\n(]*\(i32 1\)", @"call i32 @""?rt\.sys\.StreamWay\b[^\n(]*\(i32 2\)", @"icmp eq i32 %[\w.]+, 10\b",
                @"call i32 @""?rt\.sys\.OneOutput\b", @"icmp ne i32 %[\w.]+, 0\b", @"store atomic i32 %[\w.]+, ptr %[\w.]+ monotonic\b", @"call void @""?rt\.sys\.PipeLeft\b");
            InOrder(arch, "OneOutput", body("OneOutput"), @"icmp sle i64 %[\w.]+, 0\b", @"ret i32 0\b", @"call ptr @LoadLibraryExA\(ptr %[\w.]+, ptr null, i32 2048\)", @"ret i32 -1\b", @"call ptr @GetProcAddress\(", @"ret i32 -1\b",
                @"call i32 %[\w.]+\(ptr %[\w.]+, i64 %[\w.]+\)", @"icmp eq i32 %[\w.]+, 0\b");
            InOrder(arch, "StreamsAreOne", body("StreamsAreOne"), @"call i32 @""?rt\.sys\.OneOutput\b", @"icmp eq i32 %[\w.]+, 1\b"); // a system without the function: two pipes are one for the lock of `Ways`, and two here
            InOrder(arch, "PipeHeld", body("PipeHeld"), @"call i32 @""?rt\.sys\.Ways\b", @"and i32 %[\w.]+, 16\b", @"ret i1 false\b", @"call void @AcquireSRWLockExclusive\(", @"ret i1 true\b");
            InOrder(arch, "WriteSoon", body("WriteSoon"), @"call i32 @""?rt\.sys\.Ways\b", @"icmp eq i32 %[\w.]+, 3\b", @"ret i64 -11\b", @"icmp ne i32 %[\w.]+, 2\b", @"call i64 @""?rt\.sys\.WriteOut\b",
                @"call i1 @""?rt\.sys\.PipeHeld\b", @"call i1 @""?rt\.sys\.PipeTakes\b", @"call i64 @""?rt\.sys\.WriteMade\b", @"call void @""?rt\.sys\.PipeLeft\b");
            InOrder(arch, "PipeTakes", body("PipeTakes"), @"call i32 @NtQueryInformationFile\(ptr %[\w.]+, ptr %[\w.]+, ptr %[\w.]+, i32 40, i32 24\)", @"icmp slt i32 %[\w.]+, 0\b", @"ret i1 false\b", @"icmp ne i32 %[\w.]+, 3\b",
                @"icmp eq i64 %[\w.]+, 0\b", @"icmp sgt i64 %", @"atomicrmw add ptr %[\w.]+, i64 %[\w.]+ monotonic\b", @"icmp sge i64 %", @"icmp sge i64 %");
            InOrder(arch, "Write", body("Write"), @"call void @""?rt\.sys\.WritesWait\b[^\n(]*\(i64 1\)", @"call i64 @""?rt\.sys\.WriteMade\b", @"call void @""?rt\.sys\.WritesWait\b[^\n(]*\(i64 -1\)");
            InOrder(arch, "WriteMade", body("WriteMade"), @"call ptr @""?rt\.sys\.PipeOwn\b[^\n(]*\(i32 1\)", @"call ptr @""?rt\.sys\.PipeOwn\b[^\n(]*\(i32 2\)", @"atomicrmw add ptr %", @"atomicrmw add ptr %", @"call i32 @WriteFile\(");
            InOrder(arch, "LineEnded", body("LineEnded"), @"call i64 @""?rt\.sys\.WriteWaiting\b", @"call i1 @""?rt\.sys\.PipeHeld\b", @"call i1 @""?rt\.sys\.PipeTakes\b[^\n(]*\(i32 %[\w.]+, i64 0\)", @"store atomic i64 %[\w.]+, ptr %[\w.]+ release\b",
                @"call void %[\w.]+\(ptr %[\w.]+\)");
            Assert.Matches(@"ret i1 true\b", body("LinesHanded"));
            // issue K1246: the 10 ms a line has run from its start, so that one whose code waited longer is cut at the deadline
            InOrder(arch, "LineRest", body("LineRest"), @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 7, i32 %", @"call i1 @""?rt\.sys\.MonotonicNow\b", @"call i64 @""?rt\.sys\.Handed\b", @"call i64 @""?rt\.sys\.DeadlineCut\b", @"call i1 @""?rt\.sys\.MonotonicNow\b",
                @"call i64 @""?rt\.sys\.LineLooks\b", @"call void @""?rt\.sys\.LockWaitFor\b[^\n(]*\(ptr %[\w.]+, i32 1, i64 %", @"load atomic i64, ptr %[\w.]+ acquire\b", @"call void @""?rt\.sys\.Unhanded\b");
            Assert.Matches(@"ret i64 10000000\b", body("LineLooks"));
            InOrder(arch, "JobMade", body("JobMade"), @"icmp eq i64 %[\w.]+, 7\b", @"call i64 @""?rt\.sys\.LineEnded\b");
        }
    }

    [Fact]
    public void A_build_for_windows_opens_a_file_to_read_and_write_flushes_it_and_its_folder_and_locks_one_byte_past_its_content()
    {
        // S30 to S32, S11 (issue K1030): in a build for Windows `File.OpenOrCreate` opens with `GENERIC_READ | GENERIC_WRITE` (0xC0000000,
        // -1073741824 as an i32) and `OPEN_ALWAYS` (4), and cuts nothing off; a flush of a file is `FlushFileBuffers`, on the pool a write
        // with -1 for its count (`WithoutBytes`), listed among the cut calls where a deadline cut it; one of a folder looks at its attributes
        // first, whose lack of `FILE_ATTRIBUTE_DIRECTORY` (16) gives `ERROR_DIRECTORY` (-267), and flushes a handle opened to write
        // (0x40000000) with `FILE_FLAG_BACKUP_SEMANTICS` (0x02000000), its failure read before the handle closes; and an attempt at a lock
        // is `LockFileEx` with 3, exclusive and at once, of the one byte at 2 to the 62nd, the code 33 giving `LockHeld()`, -4104, whose
        // kind is `WouldBlock` and whose number 33 (`ErrorCode`); and the move back before a write asks first whether the handle is a file
        // on a disk (`GetFileType`, 1), since a pipe has no position to move
        const string text = "void | IoError Main() {\n    f = File.OpenOrCreate(\"a.txt\")\n    f.TryLock()\n    f.Lock()\n    f.Write(\"x\".Bytes)\n    f.FlushToDisk()\n    Directory.FlushToDisk(\"a\")\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, body) in WindowsBodies(text))
        {
            Assert.Matches(@"call i64 @""?rt\.sys\.OpenedTo\b[^\n(]*\(ptr %[\w.]+, i64 2\)", body("OpenOrCreateFile"));
            InOrder(arch, "OpenedTo", body("OpenedTo"), @"icmp eq i64 %[\w.]+, 1\b", @"store i32 1073741824, ptr %", @"icmp eq i64 %[\w.]+, 2\b", @"store i32 -1073741824, ptr %", @"store i32 4, ptr %",
                @"icmp eq i64 %[\w.]+, 3\b", @"store i32 -1073741824, ptr %", @"store i32 1, ptr %", @"store i32 1075838976, ptr %", // `CREATE_NEW` and `FILE_FLAG_OPEN_REPARSE_POINT` (2097152) beside `FILE_FLAG_OVERLAPPED`, for `File.CreateNew` (issue K1320)
                @"call ptr @CreateFileW\(", @"icmp eq i64 %[\w.]+, 1\b", @"call i32 @SetFileInformationByHandle\(");
            Assert.Matches(@"call i64 @""?rt\.sys\.WithoutBytes\b[^\n(]*\(i32 %[\w.]+, i64 -1, i64 0\)", body("FlushFile"));
            InOrder(arch, "WithoutBytes", body("WithoutBytes"), @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 2, i32 %[\w.]+, i64 8\)", @"store i64 %[\w.]+, ptr %", @"store i64 %[\w.]+, ptr %", @"call i64 @""?rt\.sys\.Handed\b",
                @"call void @""?rt\.sys\.CutListed\b", @"call void @""?rt\.sys\.Unhanded\b", @"icmp eq i64 %[\w.]+, -1\b", @"call i64 @""?rt\.sys\.Forced\b", @"call i64 @""?rt\.sys\.LengthSet\b");
            Assert.Contains("call i32 @FlushFileBuffers(", body("Forced"), StringComparison.Ordinal);
            InOrder(arch, "JobMade", body("JobMade"), @"call i64 @""?rt\.sys\.Behind\b", @"icmp slt i64 %[\w.]+, 0\b", @"call i64 @""?rt\.sys\.WithoutBytes\b", @"call i64 @""?rt\.sys\.WriteHandle\b");
            InOrder(arch, "FlushDirectory", body("FlushDirectory"), @"call ptr @""?rt\.sys\.PathHanding\b[^\n(]*\(i64 6, ", @"call i32 @GetFileAttributesW\(", @"and i32 %[\w.]+, 16\b", @"store i64 -267, ptr %",
                @"call ptr @CreateFileW\(ptr %[\w.]+, i32 1073741824, i32 7, ptr null, i32 3, i32 33554432, ptr null\)", @"call i32 @FlushFileBuffers\(", @"call i64 @""?rt\.sys\.Failed\b", @"call i32 @CloseHandle\(");
            InOrder(arch, "LockAttempt", body("LockAttempt"), @"store i64 4611686018427387904, ptr %", @"call i32 @LockFileEx\(ptr %[\w.]+, i32 3, i32 0, i32 1, i32 0, ptr %[\w.]+\)",
                @"icmp eq i64 %[\w.]+, -33\b", @"call i64 @""?rt\.sys\.LockHeld\b");
            InOrder(arch, "SeekBack", body("SeekBack"), @"call i32 @GetFileType\(", @"icmp ne i32 %[\w.]+, 1\b", @"ret i64 -1\b", @"call i32 @SetFilePointerEx\(");
            Assert.Contains("ret i64 -4104", body("LockHeld"), StringComparison.Ordinal);
            InOrder(arch, "ErrorCode", body("ErrorCode"), @"call i64 @""?rt\.sys\.LockHeld\b", @"ret i32 33\b");
        }
    }

    [Fact]
    public void A_build_for_linux_opens_a_file_to_read_and_write_flushes_it_and_its_folder_and_tries_its_lock_without_a_wait()
    {
        // S30 to S32 (issue K1030): `O_RDWR | O_CREAT` (66) with `O_CLOEXEC` (524288), 524354, for `File.OpenOrCreate`, no `O_TRUNC` in
        // it; `fdatasync` for a file, on the pool a write with -1 for its count (`WithoutBytes`), which the pool's thread makes behind the cut calls of its
        // descriptor; `opendir`, which refuses what is no folder, `fsync` and `closedir` for a folder, in one job (kind 6), whose fall
        // leaves no descriptor; and `flock` with `LOCK_EX | LOCK_NB` (6), the attempt of a `Lock` too, whose wait between two attempts
        // is a sleep among the timers (`Park`) and no job of the pool
        const string text = "void | IoError Main() {\n    f = File.OpenOrCreate(\"a.txt\")\n    f.Lock()\n    f.FlushToDisk()\n    Directory.FlushToDisk(\"a\")\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, Body) in LinuxBodies(text))
        {
            Assert.Contains("524354", Body(@"sys\.OpenedTo"), StringComparison.Ordinal);
            Assert.Contains("524482", Body(@"sys\.OpenedTo"), StringComparison.Ordinal); // `O_RDWR | O_CREAT | O_EXCL` (194) with `O_CLOEXEC`, for `File.CreateNew` (issue K1320)
            Assert.Matches(@"call i64 @""?rt\.sys\.WithoutBytes\b[^\n(]*\(i32 %[\w.]+, i64 -1, i64 0\)", Body(@"sys\.FlushFile"));
            InOrder(arch, "WithoutBytes", Body(@"sys\.WithoutBytes"), @"call ptr @""?rt\.sys\.Handing\b[^\n(]*\(i64 2, i32 %[\w.]+, i64 8\)", @"store i64 %[\w.]+, ptr %", @"store i64 %[\w.]+, ptr %", @"call void @""?rt\.sys\.CutListed\b",
                @"icmp eq i64 %[\w.]+, -1\b", @"call i64 @""?rt\.sys\.Forced\b", @"call i64 @""?rt\.sys\.LengthSet\b");
            Assert.Contains("call i32 @fdatasync(", Body(@"sys\.Forced"), StringComparison.Ordinal);
            InOrder(arch, "JobRun", Body(@"sys\.JobRun"), @"call i64 @""?rt\.sys\.Behind\b", @"icmp slt i64 %[\w.]+, 0\b", @"call i64 @""?rt\.sys\.WithoutBytes\b", @"call i64 @""?rt\.sys\.WriteFile\b", @"call i64 @""?rt\.sys\.FlushDirectory\b");
            InOrder(arch, "FlushDirectory", Body(@"sys\.FlushDirectory"), @"call ptr @""?rt\.sys\.PathHanding\b[^\n(]*\(i64 6, ", @"call ptr @opendir\(", @"call i32 @dirfd\(", @"call i32 @fsync\(", @"call i32 @closedir\(");
            Assert.Matches(@"call i32 @flock\(i32 %[\w.]+, i32 6\)", Body(@"sys\.LockAttempt"));
            var locked = Body(@"common\.FileLocked");
            InOrder(arch, "FileLocked", locked, @"call i64 @""?rt\.sys\.LockAttempt\b", @"call void @""?rt\.common\.Park\b", @"call i64 @""?rt\.sys\.DeadlineCut\b", @"call void @""?rt\.common\.Park\b", @"call i64 @""?rt\.sys\.HandleShut\b");
            Assert.DoesNotContain("Handing", locked, StringComparison.Ordinal);
        }
    }

    /// <summary>For each architecture of Linux the body of a function of the runtime in the module of <paramref name="text"/>, asked for by its name behind `rt.`.</summary>
    private static IEnumerable<(Arch Arch, Func<string, string> Body)> LinuxBodies(string text)
    {
        foreach (var (arch, cpu) in new[] { (Arch.X64, Cpu.Baseline), (Arch.Arm64, Cpu.ArmBaseline) })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            yield return (arch, function =>
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?rt\.{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            });
        }
    }

    [Fact]
    public void A_length_of_a_file_is_a_call_without_bytes_that_moves_a_position_behind_the_end_to_it_on_both_systems()
    {
        // S33 (issue K1143): `SetFileLength` hands every length to `WithoutBytes`, beside -2 for the count of a write; `LengthSet` calls
        // `ftruncate` again where a signal cut it (`EINTR`, 4), and `SetFileInformationByHandle` with `FileEndOfFileInfo` (6) and its 8 bytes on
        // Windows, asks where the position stands (from where it stands, 1) and moves it to the end where that is behind it
        const string text = "void | IoError Main() {\n    f = File.OpenOrCreate(\"a.txt\")\n    f.SetLength(5)\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, body) in LinuxBodies(text))
        {
            Assert.Matches(@"call i64 @""?rt\.sys\.WithoutBytes\b[^\n(]*\(i32 %[\w.]+, i64 -2, i64 %[\w.]+\)", body(@"sys\.SetFileLength"));
            InOrder(arch, "LengthSet", body(@"sys\.LengthSet"), @"call i32 @ftruncate\(i32 %[\w.]+, i64 %[\w.]+\)", @"icmp eq i32 %[\w.]+, 4\b", @"call i32 @ftruncate\(", @"call i64 @""?rt\.sys\.Checked\b",
                @"call i64 @lseek\(i32 %[\w.]+, i64 0, i32 1\)", @"icmp sgt i64 %[\w.]+, %[\w.]+", @"call i64 @lseek\(i32 %[\w.]+, i64 %[\w.]+, i32 0\)");
        }

        foreach (var (arch, body) in WindowsBodies(text))
        {
            Assert.Matches(@"call i64 @""?rt\.sys\.WithoutBytes\b[^\n(]*\(i32 %[\w.]+, i64 -2, i64 %[\w.]+\)", body("SetFileLength"));
            InOrder(arch, "LengthSet", body("LengthSet"), @"call i32 @SetFileInformationByHandle\(ptr %[\w.]+, i32 6, ptr %[\w.]+, i32 8\)", @"call i64 @""?rt\.sys\.Failed\b",
                @"call i32 @SetFilePointerEx\(ptr %[\w.]+, i64 0, ptr %[\w.]+, i32 1\)", @"icmp sgt i64 %[\w.]+, %[\w.]+", @"call i32 @SetFilePointerEx\(ptr %[\w.]+, i64 %[\w.]+, ptr null, i32 0\)");
        }
    }

    [Fact]
    public void A_length_of_a_file_is_set_under_the_lock_of_what_was_read_ahead()
    {
        // S33: the bytes read ahead are dropped and the length is set under one hold of the lock of the handle's buffer, so that a fill
        // through another holder reads no byte between the two that the call cuts; the helper that drops them takes the lock no second time
        const string text = "void | IoError Main() {\n    f = File.OpenOrCreate(\"a.txt\")\n    f.SetLength(5)\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (target, arch, cpu) in new[] { (Target.Linux, Arch.X64, Cpu.Baseline), (Target.Linux, Arch.Arm64, Cpu.ArmBaseline), (Target.Windows, Arch.X64, Cpu.Baseline) })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(target, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            var length = Assert.Single(Regex.Matches(ir, @"call i64 @""?lock\.reader""?\(ptr (?<lock>%[\w.]+)\)(?<between>(?:(?!\n\}).)*?)call i64 @""?rt\.sys\.SetFileLength\b[^\n]*\n[^\n]*call void @""?unlock\.reader""?\(ptr \k<lock>\)", RegexOptions.Singleline));
            Assert.Contains("call void @\"rewind.locked.reader\"(", length.Groups["between"].Value, StringComparison.Ordinal);
            Assert.DoesNotContain("unlock.reader", length.Groups["between"].Value, StringComparison.Ordinal);
            var rewind = Regex.Match(ir, @"^define [^\n]*@""rewind\.locked\.reader""[^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.Matches(@"call i64 @""?rt\.sys\.SeekBack\b", rewind.Groups[1].Value);
            Assert.DoesNotContain("lock.reader", rewind.Groups[1].Value, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_pool_of_windows_that_loses_its_publication_gives_back_its_event_and_its_page()
    {
        // S10, U35 (section 6, the mechanism assumed there): the pool is published by a compare-exchange on the word at 8 of the
        // process's words, and a thread that lost it gives back the event it made for its pool (`EventBack`) and then the pool's page,
        // so that no entry of the table of events stays taken for a pool nobody uses; the event goes back where it is the last the table
        // made, the table's count lowered from its index to the one before by a compare-exchange (assumed: no list of free entries)
        foreach (var (arch, body) in WindowsBodies())
        {
            InOrder(arch, "PoolMade", body("PoolMade"), @"call i64 @""?rt\.sys\.EventNew\b", @"cmpxchg ptr %[\w.]+, i64 0, i64 %[\w.]+ acq_rel acquire",
                @"call void @""?rt\.sys\.EventBack\b[^\n(]*\(i64 %", @"call void @""?rt\.sys\.Release\b");
            InOrder(arch, "EventBack", body("EventBack"), @"i64 1073741824\)", @"load atomic i64, ptr %[\w.]+ acquire",
                @"cmpxchg ptr %[\w.]+, i64 %[\w.]+, i64 %[\w.]+ monotonic monotonic");
        }
    }

    [Fact]
    public void A_close_of_a_file_whose_cut_call_still_runs_returns_at_once_and_the_last_such_call_to_end_closes_its_number()
    {
        // S10, U38 (issue K772): a close of a descriptor on which a cut call of the pool
        // of blocking calls still runs marks those calls, 16 at 72, keeps them in the list of cut calls and returns 0 before its
        // own `close` (`CloseFile`, `CutDropped`), and a cut call that ended is taken out of the list (`Unlisted`); a call's end, 1
        // at 72, reads the mark and, where no call on the descriptor runs, `(flags & 17) == 16` giving -1 (`Closing`), takes them
        // out of the list and closes the number once the pool's mutex is let go (`JobEnded`). Read in the IR of x64 and Arm64; a
        // program reaches it where the crash a cut raises closes the files of the code it ends before the answer
        // (`std.HandlesShut`; S5, issue K799, closed by pull request K810), a file a cut call still uses among them, whose descriptor
        // closes at that call's end, which the answer does not wait for, as the case of `FileTests` of a cut write that lands in
        // its own file runs
        const string text = "void | IoError Main() {\n    w = File.Create(\"x\")\n    w.Write(Bytes())\n    w.Close()\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, cpu) in new[] { (Arch.X64, Cpu.Baseline), (Arch.Arm64, Cpu.ArmBaseline) })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            string Body(string function)
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            }

            InOrder(arch, "CloseFile", Body("CloseFile"), @"call i1 @""?rt\.sys\.CutDropped\b", @"br i1 %", @"ret i64 0\b", @"call i32 @close\(");
            InOrder(arch, "CutDropped", Body("CutDropped"), @"and i32 %[\w.]+, 1\b", @"or i32 %[\w.]+, 16\b", @"call void @""?rt\.sys\.Unlisted\b");
            InOrder(arch, "Closing", Body("Closing"), @"and i32 %[\w.]+, 17\b", @"icmp eq i32 %[\w.]+, 16\b", @"store i64 -1, ptr %",
                @"call void @""?rt\.sys\.Unlisted\b");
            InOrder(arch, "JobEnded", Body("JobEnded"), @"or i32 %[\w.]+, 1\b", @"and i32 %[\w.]+, 16\b", @"call i64 @""?rt\.sys\.Closing\b",
                @"call i32 @pthread_mutex_unlock\(", @"icmp sge i64 %[\w.]+, 0\b", @"call i32 @close\(");
        }
    }

    [Fact]
    public void A_build_for_linux_reads_the_page_of_the_pool_of_blocking_calls_from_its_word_with_acquire_as_a_build_for_windows_does()
    {
        // S10 (issue 39): the page of the pool of blocking calls stands at 8 of `sysWords`
        // alone, published by a compare-exchange (`PoolMade`), and every thread reads it from there by a load with acquire (`Pool`), as
        // the runtime of Windows reads its own, so that a thread that reads the address reads the stores that filled the page; no
        // `static` copy of the address is kept, whose store on one thread and load on another race. Read in the IR of x64 and Arm64,
        // the users of the page, the submission, the look at the jobs done and the close, each through `Pool`
        const string text = "void | IoError Main() {\n    w = File.Create(\"x\")\n    w.Write(Bytes())\n    w.Close()\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, cpu) in new[] { (Arch.X64, Cpu.Baseline), (Arch.Arm64, Cpu.ArmBaseline) })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            string Body(string function)
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            }

            Assert.Matches(@"load atomic i64, ptr %[\w.]+ acquire", Body("Pool"));
            foreach (var user in new[] { "Submit", "PoolDone", "CutDropped" })
            {
                Assert.Matches(@"call ptr @""?rt\.sys\.Pool\b", Body(user));
            }
        }
    }

    [Fact]
    public void A_build_for_windows_with_a_spawn_reads_KURZ_THREADS_and_its_workers_count_the_processors_guard_their_stacks_and_spin_as_rust()
    {
        // U35, section 6 (against one thread on Windows): a build for Windows with a `spawn` reads `KURZ_THREADS` through the
        // runtime's `Variable` before the first statement and hands it to `ThreadsRead`, as a build for Linux does, and one with
        // neither a `spawn` nor a block that splits work, the control, reads none; the cores are the processors of the process's
        // affinity, capped by its job's CPU limit rounded up, as .NET's `Environment.ProcessorCount` counts them (section 6,
        // against the processors of the group that `GetSystemInfo` counts): the count starts at the 32-bit
        // `dwNumberOfProcessors` at 32 of the struct `GetSystemInfo` fills; a process over more than one group,
        // `GetProcessGroupAffinity` failing with `ERROR_INSUFFICIENT_BUFFER` (122) for more than one, counts the active
        // processors of every group, and any other the bits of `GetProcessAffinityMask`; then `QueryInformationJobObject` of the
        // process's job, `JobObjectCpuRateControlInformation` (15) in 8 bytes, caps it by the rate in hundredths of a percent of
        // those processors, rounded up, as .NET's `GetCurrentProcessCpuCount` does (assumed there: the groups and a failed
        // call); 1 where it gives 0; a worker's start sets the guarantee of its own stack to 0x5000 bytes, as the main thread's
        // start does; the hint of a spin is `pause` on x64 and `isb sy` on Arm64, as Rust's `spin_loop` gives them, a naked
        // function and no body of another beside it
        const string text = "actor A {\n    pub int Get() => 1\n}\n\na = spawn A()\nprint(a.Get())\n";
        foreach (var (arch, cpu, hint) in new[] { (Arch.X64, Cpu.Baseline, "pause"), (Arch.Arm64, Cpu.ArmBaseline, "isb sy") })
        {
            var runtime = Builder.CheckRuntime(Target.Windows, arch);
            var spawns = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, true, cpu: () => cpu).Program;
            var plain = Builder.Compile(SourceText.FromString("program.kz", "print(1)\n"), [], runtime, true, cpu: () => cpu).Program;
            Assert.True(spawns is not null && plain is not null, $"{arch}: no program");
            var ir = spawns.Ir.ReplaceLineEndings("\n");
            string Body(string function)
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            }

            InOrder(arch, "kz.main", Body(@"kz\.main"), @"call i32 @""?rt\.sys\.Variable\b", @"call void @""?rt\.common\.ThreadsRead\b");
            Assert.DoesNotMatch(@"call void @""?rt\.common\.ThreadsRead\b", plain.Ir);
            InOrder(arch, "Cores", Body(@"rt\.sys\.Cores"), @"call void @GetSystemInfo\(ptr %", @"sext i32 32 to i64", @"load i32, ptr %",
                @"call ptr @GetCurrentProcess\(\)", @"call i32 @GetProcessGroupAffinity\(ptr %[\w.]+, ptr %[\w.]+, ptr null\)", @"call i32 @GetLastError\(\)",
                @"icmp eq i32 %[\w.]+, 122\b", @"load i16, ptr %v\.groups\b", @"icmp sgt i32 %[\w.]+, %[\w.]+", @"call i32 @GetActiveProcessorCount\(i16 zeroext -1\)",
                @"call ptr @GetCurrentProcess\(\)",
                @"call i32 @GetProcessAffinityMask\(ptr %[\w.]+, ptr %[\w.]+, ptr %[\w.]+\)",
                @"call i32 @QueryInformationJobObject\(ptr null, i32 15, ptr %[\w.]+, i32 8, ptr null\)", @"\b9999\b", @"\b10000\b", @"ret i32 1\b");
            InOrder(arch, "ThreadStart", Body(@"rt\.sys\.ThreadStart"), @"store i32 20480, ptr %", @"call i32 @SetThreadStackGuarantee\(ptr %");
            Assert.Matches($@"module asm ""\\22rt\.sys\.SpinHint\b[^""\n]*\\22:""\n(?:module asm ""\.[^""\n]*""\n)*module asm ""{hint}""\nmodule asm ""ret""\n", ir);
            Assert.DoesNotMatch(@"define [^\n]*@""?rt\.sys\.SpinHint\b", ir);
        }
    }

    [Fact]
    public void A_directory_s_creation_reads_st_mode_at_the_byte_of_its_architecture_s_struct_stat()
    {
        // S8, section 2: `Directory.Create` takes a directory that is there by the type in `st_mode`, at byte
        // 24 of x86-64's `struct stat` and at byte 16 of AArch64's, the kernel's generic one, where 24 is `st_uid`; each Linux
        // architecture's file gives the byte (`StatModeAt`), the emitted call passes it to `CreateDirectories`, which hands it through
        // `MakeDirectory` to `IsDirectory`, and `IsDirectory` reads the mode at the byte it was given
        const string text = "void | IoError Make() {\n    Directory.Create(\"made\")\n}\n\nMake() else {\n    IoError e => print(e)\n}\n";
        foreach (var (arch, at) in new[] { (Arch.X64, 24), (Arch.Arm64, 16) })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            string Body(string function)
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            }

            var given = Body(@"rt\.sys\.StatModeAt");
            Assert.True(Regex.IsMatch(given, $@"\bi64 {at}\b") && !Regex.IsMatch(given, $@"\bi64 {40 - at}\b"), $"{arch}: `StatModeAt` gives no {at}:\n{given}");
            var made = Body(@"f\.Make\.[0-9]+");
            Assert.True(Regex.IsMatch(made, @"(%[\w.]+) = call i64 @""?rt\.sys\.StatModeAt\b[^\n(]*\(\)[^\n]*\n(?:[^\n]*\n)*?[^\n]*call i64 @""?rt\.sys\.CreateDirectories\b[^\n(]*\(ptr %[\w.]+, i64 %[\w.]+, i64 \1\)"),
                $"{arch}: `CreateDirectories` is not given what `StatModeAt` gave:\n{made}");
            // the mode loaded from the pointer the parameter's own load offsets, since a literal offset is a value too (`sext i32 24
            // to i64`), so that no operand of a pointer's offset is a constant
            var read = Body(@"rt\.sys\.IsDirectory");
            Assert.True(Regex.IsMatch(read, @"store i64 %p1, ptr (%[\w.]+)\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*?(%[\w.]+) = load i64, ptr \1\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*?(%[\w.]+) = getelementptr i8, ptr %[\w.]+, i64 \2\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*load i32, ptr \3\b"),
                $"{arch}: `IsDirectory` reads `st_mode` at no byte its parameter gave:\n{read}");
            // each function between the emitted call and that read hands on its own parameter: `CreateDirectories`' `modeAt` to its two
            // calls of `MakeDirectory` and its call of itself, `MakeDirectory`'s to its call of `IsDirectory`, each a load of the slot
            // the parameter was stored in, so that a byte of a function's own given on turns it red
            const string chain = @"call [^\n@]*@""?rt\.sys\.(?:IsDirectory|MakeDirectory|CreateDirectories)\b[^\n(]*\(";
            foreach (var (function, parameter, calls) in new[] { (@"rt\.sys\.CreateDirectories", "%p2", 3), (@"rt\.sys\.MakeDirectory", "%p1", 1) })
            {
                var passing = Body(function);
                var slot = Regex.Match(passing, $@"store i64 {parameter}, ptr (%[\w.]+)\b");
                Assert.True(slot.Success, $"{arch}: `{function}` stores no `{parameter}`:\n{passing}");
                var loaded = Regex.Matches(passing, $@"(%[\w.]+) = load i64, ptr {Regex.Escape(slot.Groups[1].Value)}\b").Select(m => m.Groups[1].Value).ToHashSet();
                var handed = Regex.Matches(passing, chain + @"[^\n]*, i64 ([%\w.-]+)\)").Select(m => m.Groups[1].Value).ToList();
                Assert.True(handed.Count == calls && handed.All(loaded.Contains), $"{arch}: `{function}` hands on {string.Join(", ", handed)}, not {calls} loads of its `{parameter}`:\n{passing}");
            }

            Assert.Equal(5, Regex.Count(ir, chain)); // the emitted call and the four above, no other
        }
    }

    [Fact]
    public void A_read_that_asks_first_calls_preadv2_by_its_number_and_reads_st_mode_at_its_byte_on_each_architecture()
    {
        // S10, section 2: an actor's read of a regular file asks the system by `preadv2`, 327 on x86-64 and 286
        // on AArch64, where 327 is no call, and what a regular file is stands in `st_mode`, at byte 24 of x86-64's `struct stat` and at
        // byte 16 of AArch64's; each Linux architecture's file gives the two (`ReadNowCall`, `StatModeAt`), the common runtime hands them
        // to `AsksFirst`, which stores them at 1448 and 1440 of the thread's page, and `ReadNow` and `Kind` take them from there; a `print`
        // that must not wait asks by `pwritev2` with `RWF_NOWAIT` (8), 328 and 287, which `StreamSoon` hands to `WriteSoon` (A1, issue
        // K1240)
        const string text = """
            actor Reader {
                pub int Read() {
                    bytes = File.ReadAll("data") else {
                        IoError e => return 0
                    }

                    return bytes.Count
                }
            }

            r = spawn Reader()
            print(r.Read())

            """;
        foreach (var (arch, call, at, write) in new[] { (Arch.X64, 327, 24, 328), (Arch.Arm64, 286, 16, 287) })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            string Body(string function)
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            }

            Assert.Matches($@"\bret i64 {call}\b", Body(@"rt\.sys\.ReadNowCall"));
            Assert.Matches($@"\bret i64 {at}\b", Body(@"rt\.sys\.StatModeAt"));
            const string given = @"(%[\w.]+) = call i64 @""?rt\.sys\.StatModeAt\b[^\n(]*\(\)[^\n]*\n(?:[^\n]*\n)*?[^\n]*?(%[\w.]+) = call i64 @""?rt\.sys\.ReadNowCall\b[^\n(]*\(\)[^\n]*\n(?:[^\n]*\n)*?[^\n]*call void @""?rt\.sys\.AsksFirst\b[^\n(]*\([^\n]*, i64 \1, i64 \2\)";
            var calls = Regex.Count(ir, @"call void @""?rt\.sys\.AsksFirst\b");
            Assert.True(calls > 0 && Regex.Count(ir, given) == calls, $"{arch}: {calls} calls of `AsksFirst`, of which {Regex.Count(ir, given)} are given the two numbers");
            // `AsksFirst` keeps the two, the one at 1440 and the other at 1448, `ReadNow` makes the call by the number it reads there, and
            // `Kind` reads `st_mode` at the byte it reads there
            static string At(int byteOf) => $@"(?<far>%[\w.]+) = sext i32 {byteOf} to i64[^\n]*\n *(?<place>%[\w.]+) = getelementptr i8, ptr %[\w.]+, i64 \k<far>\b[^\n]*\n";
            var keeps = Body(@"rt\.sys\.AsksFirst");
            foreach (var (parameter, byteOf) in new[] { (1, 1440), (2, 1448) })
            {
                Assert.True(Regex.IsMatch(keeps, $@"store i64 %p{parameter}, ptr (?<slot>%[\w.]+)[^\n]*\n(?:[^\n]*\n)*? *{At(byteOf)} *(?<given>%[\w.]+) = load i64, ptr \k<slot>\b[^\n]*\n *store i64 \k<given>, ptr \k<place>\b"),
                    $"{arch}: `AsksFirst` keeps its number {parameter} otherwise:\n{keeps}");
            }

            var asked = Body(@"rt\.sys\.ReadNow");
            Assert.True(Regex.IsMatch(asked, $@"{At(1448)} *(?<number>%[\w.]+) = load i64, ptr \k<place>\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*@syscall\(i64 \k<number>, i64 %[\w.]+, ptr %[\w.]+, i64 1, i64 [^,()]+, i64 0, i64 8\)"),
                $"{arch}: `ReadNow` asks otherwise:\n{asked}");
            var kind = Body(@"rt\.sys\.Kind");
            Assert.True(Regex.IsMatch(kind, $@"{At(1440)} *(?<byte>%[\w.]+) = load i64, ptr \k<place>\b[^\n]*\n *(?<mode>%[\w.]+) = getelementptr i8, ptr %[\w.]+, i64 \k<byte>\b[^\n]*\n *%[\w.]+ = load i32, ptr \k<mode>\b"),
                $"{arch}: `Kind` reads otherwise:\n{kind}");
            Assert.Matches($@"\bret i64 {write}\b", Body(@"rt\.sys\.WriteNowCall"));
            Assert.Matches(@"(%[\w.]+) = call i64 @""?rt\.sys\.WriteNowCall\b[^\n(]*\(\)[^\n]*\n(?:[^\n]*\n)*?[^\n]*call i64 @""?rt\.sys\.WriteSoon\b[^\n(]*\([^\n]*, i64 \1\)", Body(@"rt\.common\.StreamSoon"));
            Assert.Matches(@"@syscall\(i64 %[\w.]+, i64 %[\w.]+, ptr %[\w.]+, i64 1, i64 [^,()]+, i64 0, i64 8\)", Body(@"rt\.sys\.WriteSoon"));
        }
    }

    [Fact]
    public void The_kernel_timer_of_a_forked_child_is_made_and_armed_by_the_numbers_of_its_architecture()
    {
        // Z15, section 2: the child of a `fork` arms a kernel timer for a flag by `timer_create` and
        // `timer_settime`, 222 and 223 on x86-64 and 107 and 110 on AArch64, where 222 is `mmap` and 107 on x86-64 `geteuid`; each
        // Linux architecture's file gives the two numbers (`TimerMakeCall`, `TimerSetCall`), the common runtime hands them to `StopArm`
        // and `StopDisarm` in each function that calls those, and the two make their system calls by the numbers they were given, with
        // no number of their own
        const string text = "within 1s {\n    parallel {\n        a = 1\n    }\n\n    print(a)\n}\n";
        foreach (var (arch, make, set) in new[] { (Arch.X64, 222, 223), (Arch.Arm64, 107, 110) })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            string Body(string function)
            {
                var defined = Regex.Match(ir, $@"^define [^\n]*@""?{function}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                Assert.True(defined.Success, $"{arch}: no `{function}` in the module");
                return defined.Groups[1].Value;
            }

            foreach (var (function, number) in new[] { ("TimerMakeCall", make), ("TimerSetCall", set) })
            {
                var given = Body($@"rt\.sys\.{function}");
                Assert.True(Regex.IsMatch(given, $@"\bret i64 {number}\b"), $"{arch}: `{function}` gives no {number}:\n{given}");
            }

            // the numbers reach the system calls as the third and the fourth parameter of `StopArm` and the second of `StopDisarm`:
            // `timer_create` on `CLOCK_MONOTONIC` (1), and `timer_settime` with no flag and no place for the time the timer held
            const string settime = @"@syscall\(i64 {0}, i64 %[\w.]+, i64 0, ptr %[\w.]+, i64 0\)";
            foreach (var (function, parameter, call) in new[]
            {
                (@"rt\.sys\.StopArm", "%p2", @"@syscall\(i64 {0}, i64 1, ptr %[\w.]+, ptr %[\w.]+\)"),
                (@"rt\.sys\.StopArm", "%p3", settime),
                (@"rt\.sys\.StopDisarm", "%p1", settime),
            })
            {
                var body = Body(function);
                var slot = Regex.Match(body, $@"store i64 {parameter}, ptr (%[\w.]+)\b");
                Assert.True(slot.Success, $"{arch}: `{function}` stores no `{parameter}`:\n{body}");
                var loaded = Regex.Matches(body, $@"(%[\w.]+) = load i64, ptr {Regex.Escape(slot.Groups[1].Value)}\b").Select(m => m.Groups[1].Value).ToList();
                Assert.True(loaded.Any(l => Regex.IsMatch(body, string.Format(call, Regex.Escape(l)))), $"{arch}: `{function}` makes no `{string.Format(call, parameter)}` by a load of its `{parameter}`:\n{body}");
            }

            // each call of the two is given what a call of the architecture's function gave in the function that makes it: `StopNew`
            // and `StopForked` arm, `StopLeft` disarms
            const string one = @"[^\n]*?(%[\w.]+) = call i64 @""?rt\.sys\.{0}\b[^\n(]*\(\)[^\n]*\n(?:[^\n]*\n)*?";
            var arm = string.Format(one, "TimerMakeCall") + string.Format(one, "TimerSetCall").Replace(@"(%[\w.]+)", @"(?<set>%[\w.]+)") + @"[^\n]*call i64 @""?rt\.sys\.StopArm\b[^\n(]*\(ptr %[\w.]+, i64 %[\w.]+, i64 \1, i64 \k<set>\)";
            var disarm = string.Format(one, "TimerSetCall") + @"[^\n]*call void @""?rt\.sys\.StopDisarm\b[^\n(]*\(ptr %[\w.]+, i64 \1\)";
            foreach (var (function, call) in new[] { (@"rt\.common\.StopNew\.[0-9]+", arm), (@"rt\.common\.StopForked", arm), (@"rt\.common\.StopLeft\.[0-9]+", disarm) })
            {
                var body = Body(function);
                Assert.True(Regex.IsMatch(body, call), $"{arch}: `{function}` hands on no number its architecture's function gave:\n{body}");
            }

            Assert.Equal(2, Regex.Count(ir, @"call i64 @""?rt\.sys\.StopArm\b")); // those of `StopNew` and `StopForked`, no other
            Assert.Equal(1, Regex.Count(ir, @"call void @""?rt\.sys\.StopDisarm\b"));
            Assert.Equal(0, Regex.Count(ir, @"@syscall\(i64 (222|223|107|110), ")); // no number of the four written at a call
        }
    }

    [Fact]
    public void The_poller_reads_the_data_of_an_event_at_the_byte_of_its_architecture_s_struct_epoll_event()
    {
        // S10, issue K658: the data of an `epoll_event` stands at byte 4 of x86-64's struct, which the kernel packs, and at byte 8 of
        // AArch64's, the kernel's generic one; each Linux architecture's file gives the byte (`EpollDataAt`), and every call of the
        // registration (`PollAdd`, from `SocketWaited`, `Rearm` and the wait for a child, `ManyWaited`, for the pool of
        // threads for blocking calls from `PoolArm`, issue K661, and for the event of a worker thread from `WakeArmed`, U35) and of the
        // wait (`PollWait`, from `Polled`) is given, in the
        // function that makes it, what a call of `EpollDataAt` gave there
        const string text = "actor A {\n    pub int Get() => 1\n}\n\na = spawn A()\nprint(a.Get())\n";
        foreach (var (arch, at) in new[] { (Arch.X64, 4), (Arch.Arm64, 8) })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            var bodies = Regex.Matches(ir, @"^define [^\n]*@(""?[^\s(]+)\([^\n]*\n(.*?)\n\}", RegexOptions.Multiline | RegexOptions.Singleline);
            var given = bodies.Where(b => Regex.IsMatch(b.Groups[1].Value, @"^""?rt\.sys\.EpollDataAt\b")).ToList();
            Assert.True(given.Count == 1, $"{arch}: {given.Count} definitions of `EpollDataAt`");
            Assert.True(Regex.IsMatch(given[0].Groups[2].Value, $@"\bi64 {at}\b") && !Regex.IsMatch(given[0].Groups[2].Value, $@"\bi64 {12 - at}\b"),
                $"{arch}: `EpollDataAt` gives no {at}:\n{given[0].Groups[2].Value}");
            foreach (var callee in new[] { "PollAdd", "PollWait" })
            {
                var calls = 0;
                foreach (Match body in bodies)
                {
                    foreach (Match call in Regex.Matches(body.Groups[2].Value, $@"call i64 @""?rt\.sys\.{callee}\b[^\n(]*\([^\n]*, i64 (%[\w.]+)\)"))
                    {
                        calls++;
                        Assert.True(Regex.IsMatch(body.Groups[2].Value, $@"{Regex.Escape(call.Groups[1].Value)} = call i64 @""?rt\.sys\.EpollDataAt\b"),
                            $"{arch}: `{body.Groups[1].Value}` gives `{callee}` no byte of `EpollDataAt`:\n{body.Groups[2].Value}");
                    }
                }

                Assert.True(calls == (callee == "PollAdd" ? 5 : 1), $"{arch}: {calls} calls of `{callee}`");
            }
        }
    }

    [Fact]
    public void A_function_of_sys_that_neither_file_or_both_give_is_named_with_both_files()
    {
        // a call on a file finds the runtime's function in the target's file or in the architecture's, which the
        // folder `sys` reads beside it (`SysFunction`); where neither gives it, the error names both files and the function, and where both
        // do, which the runtime's check refuses as `redeclared` (V9), it names each declaration by its file and line, where `.Single` named
        // neither
        const string linux = "runtime/linux/linux.kz", x64 = "runtime/linux/x86-64/x86-64.kz";
        var program = SourceText.FromString("program.kz", "print(Environment.Args().Count)\n");
        CheckedRuntime Edited(string path, Func<string, string> edit, List<string> errors)
        {
            var files = Runtime.Files.Select(f => f.Path == path ? new RuntimeFile(f.Path, Encoding.UTF8.GetBytes(edit(Encoding.UTF8.GetString(f.Bytes).ReplaceLineEndings("\n")))) : f).ToList();
            Assert.NotEqual(Runtime.Files.Select(f => f.Bytes), files.Select(f => f.Bytes)); // the file did change
            return Runtime.Check(files, Target.Linux, Arch.X64, errors);
        }

        Assert.NotNull(Builder.Compile(program, [], Builder.CheckRuntime(Target.Linux, Arch.X64), true, cpu: () => Cpu.Baseline).Program); // the positive control

        var errors = new List<string>();
        var missing = Edited(linux, t => t.Replace("pub int Arguments(", "int Arguments(", StringComparison.Ordinal), errors);
        Assert.Empty(errors); // only a program's call reaches `Arguments`, so that the check finds nothing missing
        var none = Assert.Throws<InvalidOperationException>(() => Builder.Compile(program, [], missing, true, cpu: () => Cpu.Baseline));
        Assert.True(none.Message.Contains(linux, StringComparison.Ordinal) && none.Message.Contains(x64, StringComparison.Ordinal) && none.Message.Contains("`Arguments`", StringComparison.Ordinal), none.Message);

        var declared = Encoding.UTF8.GetString(Runtime.Files.Single(f => f.Path == linux).Bytes).ReplaceLineEndings("\n").Split('\n').ToList().FindIndex(l => l.StartsWith("pub int Arguments(", StringComparison.Ordinal)) + 1;
        var twice = Edited(x64, t => t + "\npub int Arguments(int skip) => skip\n", errors);
        var again = Encoding.UTF8.GetString(Runtime.Files.Single(f => f.Path == x64).Bytes).ReplaceLineEndings("\n").Split('\n').Length + 1;
        Assert.Contains(errors, e => e.StartsWith($"{x64}:{again}: redeclared: ", StringComparison.Ordinal)); // the check refuses it
        var both = Assert.Throws<InvalidOperationException>(() => Builder.Compile(program, [], twice, true, cpu: () => Cpu.Baseline));
        Assert.True(declared > 0 && both.Message.Contains($"{linux}:{declared}", StringComparison.Ordinal) && both.Message.Contains($"{x64}:{again}", StringComparison.Ordinal) && both.Message.Contains("`Arguments`", StringComparison.Ordinal), both.Message);
    }

    [Fact]
    public void Random_s_words_on_linux_are_each_thread_s_own()
    {
        // section 6 (assumed: each thread's own, as the `rand` crate's `ThreadRng` is one per thread, not checked at source): the two flags and the descriptor `Random` keeps
        // on Linux are the thread's local storage, since an atomic view takes the address of its word (R19) and no `static` gives one
        foreach (var arch in new[] { Arch.X64, Arch.Arm64 })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var compilation = Builder.Compile(SourceText.FromString("program.kz", "print(1)\n"), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            foreach (var name in new[] { "insecureTaken", "getrandomRefused", "urandom" })
            {
                Assert.Matches($@"@""s\.[\w.]+\.{name}"" = internal thread_local\(localexec\) global ", compilation.Program.Ir);
            }
        }
    }

    [Fact]
    public void A_variable_of_a_thread_is_reached_by_its_distance_from_the_thread_s_own_storage()
    {
        // issue K1054: Kurz builds programs alone, so each global of a thread's own storage says `localexec`, a load of one makes no call (one instruction on
        // Linux for x86-64, a few on Windows, which read the thread's table first), and no
        // function that reads one keeps registers for the call the form of a shared library makes; the program's own, the waiting frees'
        // and the runtime's
        const string text = "thread static mut int mine = 1\n\nclass Node(Node? Next, List<string> Names)\n\nraw {\n    mine = mine + 1\n    print(mine)\n}\n\nmut head = Node(null, [\"a\"])\nhead = Node(head, [\"b\"])\nprint(head.Names)\n";
        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw"], Builder.CheckRuntime(target, Arch.X64), true, cpu: () => Cpu.Baseline);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var threads = compilation.Program.Ir.Split('\n').Where(l => l.Contains(" thread_local", StringComparison.Ordinal)).ToList();
            Assert.All(threads, l => Assert.Contains(" = internal thread_local(localexec) global ", l, StringComparison.Ordinal));
            Assert.Contains(threads, l => l.Contains(".mine\"", StringComparison.Ordinal));
            Assert.Contains(threads, l => l.Contains(".servingHeads\"", StringComparison.Ordinal));
            Assert.Contains(threads, l => l.StartsWith("@\"kz.waiting\"", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_build_refuses_a_runtime_of_another_architecture_than_its_cpus()
    {
        // a program for one architecture calls that architecture's switch, so a runtime checked for the other
        // is refused and not emitted, by the emitter, which `Compile` calls; the command reads `--cpu` for the machine's own
        // architecture, and a caller of the API names both
        var source = SourceText.FromString("program.kz", "print(1)\n");
        foreach (var (arch, own, other) in new[] { (Arch.X64, Cpu.Baseline, Cpu.ArmBaseline), (Arch.Arm64, Cpu.ArmBaseline, Cpu.Baseline) })
        {
            var runtime = Builder.CheckRuntime(Target.Linux, arch);
            Assert.NotNull(Builder.Compile(source, [], runtime, testBuild: true, cpu: () => own).Program); // the positive control
            Assert.Throws<InvalidOperationException>(() => Builder.Compile(source, [], runtime, testBuild: true, cpu: () => other));
        }
    }

    [Fact]
    public void An_instruction_the_assembler_refuses_is_asm_refused_at_the_line_of_its_asm()
    {
        // R11, R12 (for the error at the line of the `asm`, for the order): clang's text for IR names no line of the
        // program, so where it refuses inline assembly the build assembles the program's `asm`s together in the
        // order LLVM meets them, a `naked` function's module-level assembly before every function, each with those
        // before it that clang took, and each one whose addition clang refuses is `asm-refused` at its line, an
        // inline one and a `naked` function's, in that order, each under its rule; one that assembles is named by
        // none, and the program without the refused instructions builds (the controls). Of two `naked` functions
        // that define one label and are called in the order of their lines, the second is named, whose label clang
        // refuses beside the first's, and an `asm` between them that assembles is named by none; an inline `asm`
        // defines no named label (R11)
        const string program = """
            mut long n = 1
            raw {
                asm("add {r}, 1", r = inout(reg) n)
                asm("frobnicate {r}", r = inout(reg) n)
            }

            naked long Seven() {
                asm("mov eax, 7", "frobnicate eax", "ret")
            }

            print(n)
            print(Seven())
            """;
        var compiled = Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!;
        Assert.Equal([(8, "R12"), (3, "R11"), (4, "R11")], compiled.Asms.Select(a => (a.Line, a.Rule)).ToList());
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(compiled, "asm-refused"));
        Assert.Equal([(ErrorIds.AsmRefused, 8), (ErrorIds.AsmRefused, 4)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(toolchain.Build(Compile(program.Replace("frobnicate", "inc", StringComparison.Ordinal), toolchain.Runtime, testBuild: true, "raw").Program!, "asm-assembled")));
        const string twice = "naked long One() {\n    asm(\"twice:\", \"mov eax, 1\", \"ret\")\n}\n\nnaked long Two() {\n    asm(\"mov eax, 2\", \"ret\")\n}\n\n"
            + "naked long Three() {\n    asm(\"twice:\", \"mov eax, 3\", \"ret\")\n}\n\nprint(One() + Two() + Three())\n";
        refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(twice, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-twice"));
        Assert.Equal([(ErrorIds.AsmRefused, 10)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
    }

    [Fact]
    public void Of_two_naked_functions_that_define_one_label_the_build_names_the_one_LLVM_refuses_in_the_order_of_their_calls()
    {
        // R12: the compiler writes the functions in the order their first uses are reached (R11), and LLVM writes the
        // `naked` functions' module-level assembly in that order, so of two that define one label and are called out of the
        // order of their lines, LLVM refuses the label of the earlier line, the one it meets second, and the build names
        // that line
        const string program = """
            naked long One() {
                asm("twice:", "mov eax, 1", "ret")
            }

            naked long Two() {
                asm("mov eax, 2", "ret")
            }

            naked long Three() {
                asm("twice:", "mov eax, 3", "ret")
            }

            print(Three() + Two() + One())
            """;
        var compiled = Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!;
        Assert.Equal([10, 6, 2], compiled.Asms.Select(a => a.Line).ToList());
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(compiled, "asm-twice-out-of-order"));
        Assert.Equal([(ErrorIds.AsmRefused, 2)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
    }

    [Fact]
    public void Of_two_asm_statements_that_define_one_symbol_the_build_names_the_one_LLVM_refuses_in_the_order_of_their_functions()
    {
        // R11, R18: the compiler writes a guarded block's function before the function the block stands in, so LLVM meets the `asm` of
        // the block before the function's own `asm` of an earlier line and refuses the symbol of the earlier line, and the build names
        // that line; `.equiv` defines a symbol that is no label (named-asm-label), and the program with one of the two builds (the
        // control)
        const string program = """
            mut long n = 1
            raw {
                asm(".equiv twice, 1", "add {r}, 1", r = inout(reg) n)
            }
            if X86.Sse41.IsSupported {
                raw {
                    asm(".equiv twice, 2", "add {r}, 2", r = inout(reg) n)
                }
            }
            print(n)
            """;
        var compiled = Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!;
        Assert.Equal([7, 3], compiled.Asms.Select(a => a.Line).ToList());
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(compiled, "asm-symbol-twice"));
        Assert.Equal([(ErrorIds.AsmRefused, 3)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(toolchain.Build(Compile(program.Replace(".equiv twice, 2", ".equiv once, 2", StringComparison.Ordinal), toolchain.Runtime, testBuild: true, "raw").Program!, "asm-symbol-once")));
    }

    [Fact]
    public void The_copies_the_build_assembles_define_no_symbol_the_program_does_not()
    {
        // R11, R12: the build writes the calls of the `asm` statements in the copies' `main`, which every program defines, in place of its
        // label, so no symbol of the program, a `naked` function's label or a symbol an `asm` statement's directive defines, meets a
        // function only the copies define: the build names the one `asm` the assembler refuses and no other, the copy it took before it,
        // the second, assembles whole, as no symbol is defined twice, and the program without the refused one builds (the control)
        const string program = """
            naked long Seven() {
                asm("kz.asm1:", "mov eax, 7", "ret")
            }

            mut long n = 1
            raw {
                asm(".equiv kz.asm0, 1", "add {r}, 1", r = inout(reg) n)
                asm("frobnicate {r}", r = inout(reg) n)
            }
            print(n)
            print(Seven())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-copies-names"));
        Assert.Equal([(ErrorIds.AsmRefused, 8)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(Path.Combine(toolchain.Directory, "asm-copies-names", "asm1.o")));
        Assert.True(File.Exists(toolchain.Build(Compile(program.Replace("frobnicate", "inc", StringComparison.Ordinal), toolchain.Runtime, testBuild: true, "raw").Program!, "asm-copies-names-built")));
    }

    [Fact]
    public void A_label_of_a_naked_function_that_is_a_symbol_of_the_program_is_asm_refused_at_the_line_of_its_asm()
    {
        // R12, R11: LLVM writes a `naked` function's module-level assembly before the program's own definitions, and refuses a label of it
        // that is a symbol the program defines where it writes that definition, with no line of the template, so the build assembles the
        // copies beside a label for each symbol the program's IR defines: `main`, which the C library's start calls, `kz.main`, the
        // program's top-level code, and the string constant `.str.0`, private, `.L.str.0` in the assembly; each is refused in its
        // function's text and named at its line, and a label that is no symbol of the program is named by none (the control)
        const string program = """
            naked long One() {
                asm("main:", "mov eax, 1", "ret")
            }

            naked long Two() {
                asm("kz.main:", "mov eax, 2", "ret")
            }

            naked long Three() {
                asm(".L.str.0:", "mov eax, 3", "ret")
            }

            naked long Four() {
                asm("done:", "mov eax, 4", "ret")
            }

            print(One() + Two() + Three() + Four())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-symbol"));
        Assert.Equal([(ErrorIds.AsmRefused, 2), (ErrorIds.AsmRefused, 6), (ErrorIds.AsmRefused, 10)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
    }

    [Fact]
    public void A_pure_asm_whose_output_nothing_reads_is_asm_refused_in_a_test_build_and_builds_in_a_release_build()
    {
        // R11: an `asm` the optimiser drops before the assembler reads it raises nothing, so a `pure` one whose output nothing reads, in a
        // function, is `asm-refused` at its line in a test build, whose store into the variable keeps the call, and builds in a release
        // build, whose optimiser drops the store and the call, as Rust's dev and release profiles hand LLVM the same call; the variable is
        // read before the `asm` alone, as V5 refuses one never read
        const string program = """
            long Zero() {
                mut long n = 0
                long kept = n
                raw {
                    asm("frobnicate {r}", r = out(reg) n, options(pure, nomem))
                }
                return kept
            }

            print(Zero())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-dropped-test"));
        Assert.Equal([(ErrorIds.AsmRefused, 5)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(toolchain.Build(Compile(program, toolchain.Runtime, testBuild: false, "raw").Program!, "asm-dropped-release")));
    }

    [Fact]
    public void A_pure_asm_the_assembler_refuses_is_asm_refused_at_its_line_in_a_test_build_and_a_release_build()
    {
        // R11: the call of a `pure` `asm` has no effect, and LLVM drops a call of no effect whose value nothing uses, at -O0 too, so the
        // copy the build assembles to find a refused `asm` has an effect whatever its options; the program's own call has its value used
        const string program = """
            mut long n = 1
            mut long m = 2
            raw {
                asm("frobnicate {r}", r = inout(reg) n, options(pure, nomem))
                asm("frobnicate {r}", r = inout(reg) m, options(pure, readonly))
            }
            print(n)
            print(m)
            """;
        foreach (var testBuild in new[] { true, false })
        {
            var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild, "raw").Program!, testBuild ? "asm-pure-test" : "asm-pure-release"));
            Assert.Equal([(ErrorIds.AsmRefused, 4), (ErrorIds.AsmRefused, 5)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        }
    }

    [Fact]
    public void An_asm_the_optimiser_of_a_release_build_copies_is_asm_refused_at_its_line_where_the_assembler_refuses_a_copy()
    {
        // R11: the optimiser of a release build inlines `Bump` into its two callers, so the module defines the symbol of `.equiv k, 1` twice
        // and clang refuses it; the build reads the calls its code generator holds by the mark on each, its line, and assembles a copy of
        // each, so the second is refused and named at the line of the `asm`, once; a test build, which keeps one call, builds the program
        // (the control)
        const string program = """
            long Bump(long x) {
                mut long n = x
                raw {
                    asm(".equiv k, 1", "add {r}, 1", r = inout(reg) n)
                }
                return n
            }

            long One() => Bump(1)

            long Two() => Bump(2)

            print(One() + Two())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: false, "raw").Program!, "asm-copied-release"));
        Assert.Equal([(ErrorIds.AsmRefused, 4)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-copied-test")));
    }

    [Fact]
    public void An_asm_the_code_generator_of_a_release_build_copies_is_asm_refused_at_its_line_where_the_assembler_refuses_a_copy()
    {
        // R11 (for the line named in a release build, the one LLVM refuses): the optimised module of a release build holds one
        // call of `.equiv k, 1`, and LLVM's code generator duplicates the block that holds it, after the inner `if`, into the
        // two blocks before it, so clang refuses the second copy; the build reads the calls the code generator holds once it
        // placed the blocks, by the mark each copy keeps (assumed: the build's mechanism, as section 3 marks it), so the second
        // is refused and named at the line of the `asm`, once; a test build, which copies no block, builds the program (the
        // control)
        const string program = """
            void Pick(bool a, bool b) {
                if a {
                    if b { print(1) } else { print("two") }
                    raw { asm(".equiv k, 1") }
                } else {
                    print(3.5)
                }
                print(4)
            }

            Pick(true, false)
            Pick(true, true)
            Pick(false, true)
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: false, "raw").Program!, "asm-generated-release"));
        Assert.Equal([(ErrorIds.AsmRefused, 4)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-generated-test")));
    }

    [Fact]
    public void A_release_build_names_no_asm_its_optimiser_dropped_beside_one_the_assembler_refuses()
    {
        // R11: where clang refuses a release build, the build assembles copies of the calls its code generator holds
        // alone, so the `pure` `asm` whose output nothing reads, which the optimiser dropped, raises nothing beside the
        // `asm` of the top-level code the assembler refuses; a test build's copies, taken as the compiler wrote the
        // program, hold both calls and name both, in the order LLVM meets them, the top-level code's function first (the
        // control)
        const string program = """
            long Zero() {
                mut long n = 0
                long kept = n
                raw {
                    asm("frobnicate {r}", r = out(reg) n, options(pure, nomem))
                }
                return kept
            }

            raw {
                asm("frobnicate")
            }
            print(Zero())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: false, "raw").Program!, "asm-held-release"));
        Assert.Equal([(ErrorIds.AsmRefused, 11)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, "asm-held-test"));
        Assert.Equal([(ErrorIds.AsmRefused, 11), (ErrorIds.AsmRefused, 5)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
    }

    [Fact]
    public void Of_two_asm_statements_at_one_line_a_release_build_copies_each_call_as_its_own_asm()
    {
        // R11: the mark of a call is its line, and two `asm`s can stand at one line, so the build copies each call the
        // code generator holds as the `asm` of that line whose template the call has: the one the assembler refuses is
        // named, and the one beside it that it takes is no copy of it (the control: the program without the refused
        // instruction builds)
        const string program = """
            long Pick(bool c) {
                if c { raw { asm("nop") } } else { raw { asm("frobnicate") } }
                return 1
            }

            print(Pick(true) + Pick(false))
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: false, "raw").Program!, "asm-one-line-release"));
        Assert.Equal([(ErrorIds.AsmRefused, 2)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Assert.True(File.Exists(toolchain.Build(Compile(program.Replace("frobnicate", "pause", StringComparison.Ordinal), toolchain.Runtime, testBuild: false, "raw").Program!, "asm-one-line-built")));
    }

    [Fact]
    public void Copies_of_one_asm_the_assembler_refuses_with_two_texts_are_two_errors_at_its_line()
    {
        // R11 (assumed: Rust's, whose compiler reports identical diagnostics once, as section 3 marks it): the optimiser of a release
        // build inlines `Bump` into its two callers, and the build assembles the copies in the order LLVM meets them, the first, then
        // the `asm` of `Two`, which defines `j`, then the second; the assembler refuses the first for `frobnicate` and the second for
        // the `.err` the `.ifdef j` before it reaches, beside `frobnicate`, whose message comes after the one of `.err`, the first the
        // build compares, two messages, so the line of the `asm` is named twice; with `nop` in place of `.equiv j, 1` it refuses both
        // copies with one message, which are one error at that line (the control)
        const string program = """
            long Bump(long x) {
                mut long n = x
                raw {
                    asm(".ifdef j", ".err", ".endif", "frobnicate", "add {r}, 1", r = inout(reg) n)
                }
                return n
            }

            long One() => Bump(1)

            long Two() {
                raw { asm(".equiv j, 1") }
                return Bump(2)
            }

            print(One() + Two())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: false, "raw").Program!, "asm-two-texts"));
        Assert.Equal([(ErrorIds.AsmRefused, 4), (ErrorIds.AsmRefused, 4)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program.Replace(".equiv j, 1", "nop", StringComparison.Ordinal), toolchain.Runtime, testBuild: false, "raw").Program!, "asm-one-text"));
        Assert.Equal([(ErrorIds.AsmRefused, 4)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
    }

    [Fact]
    public void A_global_the_IR_declares_and_does_not_define_takes_no_label_beside_the_copies()
    {
        // R12: the copies hold a label for each symbol the program's IR defines, and a global the IR declares, `external` or `extern_weak`,
        // defines none, so where clang refuses another `asm` the label of a `naked` function of that name is named by none; the program
        // whose `asm` the assembler takes builds beside the same declarations (the control: clang takes both labels)
        const string program = """
            naked long Seven() {
                asm("declared:", "mov eax, 7", "ret")
            }

            naked long Eight() {
                asm("weakly:", "mov eax, 8", "ret")
            }

            raw {
                asm("frobnicate")
            }
            print(Seven() + Eight())
            """;
        const string declarations = "@declared = external global i64\n@weakly = extern_weak global i64\n";
        var compiled = Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(compiled with { Ir = compiled.Ir + declarations }, "asm-declared"));
        Assert.Equal([(ErrorIds.AsmRefused, 10)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        var built = Compile(program.Replace("frobnicate", "nop", StringComparison.Ordinal), toolchain.Runtime, testBuild: true, "raw").Program!;
        Assert.True(File.Exists(toolchain.Build(built with { Ir = built.Ir + declarations }, "asm-declared-built")));
    }

    [Fact]
    public void A_C_function_the_program_declares_takes_no_label_beside_the_copies()
    {
        // R12 (assumed: Rust's way, as section 3 marks it): a label of a `naked` function's `asm` that is a symbol the program defines is
        // `asm-refused`, and a C function the program declares (R16) is a `declare` line of the IR, no definition, beside which the
        // assembler takes a label of its name, so where clang refuses another `asm` the label `abs:` is named by none; the program whose
        // `asm` the assembler takes builds beside the same declaration (the control: clang takes the label), and its call of `abs`, which
        // the assembler resolves in the one object a test build writes, runs the label's code and prints 7, where the C library's
        // `abs(-3)` is 3: a misuse of `raw` code, which no compiler checks (assumed: Rust's way, as section 3 marks it)
        const string program = """
            extern "C" {
                int abs(int n)
            }

            naked long Seven() {
                asm("abs:", "mov eax, 7", "ret")
            }

            raw {
                asm("frobnicate")
                print(abs(-3))
            }
            print(Seven())
            """;
        var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(Compile(program, toolchain.Runtime, testBuild: true, "raw", "native").Program!, "asm-c-declared"));
        Assert.Equal([(ErrorIds.AsmRefused, 10)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
        Ran(Toolchain.Run(toolchain.Build(Compile(program.Replace("frobnicate", "nop", StringComparison.Ordinal), toolchain.Runtime, testBuild: true, "raw", "native").Program!, "asm-c-declared-built")), 0, ["7", "7"], "");
    }

    [Fact]
    public void The_command_writes_each_asm_the_assembler_refuses_as_a_compile_error_at_its_line()
    {
        // R11, R12: a build the assembler refuses reaches the command's error stream as its other compile errors do,
        // `<file>:<line>: <id>: <text>`, one line for each refused `asm` in the order LLVM meets them, and not as clang's failure; a program
        // clang builds writes nothing (the control)
        const string program = """
            mut long n = 1
            raw {
                asm("add {r}, 1", r = inout(reg) n)
                asm("frobnicate {r}", r = inout(reg) n)
            }

            naked long Seven() {
                asm("mov eax, 7", "frobnicate eax", "ret")
            }

            print(n)
            print(Seven())
            """;
        var directory = Path.Combine(toolchain.Directory, "asm-command");
        using var error = new StringWriter();
        Assert.False(Command.Built(Compile(program, toolchain.Runtime, testBuild: true, "raw").Program!, toolchain.Clang, directory, Path.Combine(directory, OperatingSystem.IsWindows() ? "refused.exe" : "refused"), SourceText.FromString("program.kz", program), error));
        Assert.Matches(@"^program\.kz:8: asm-refused: [^\n]*\nprogram\.kz:4: asm-refused: [^\n]*\n$", error.ToString());
        using var none = new StringWriter();
        Assert.True(Command.Built(Compile(program.Replace("frobnicate", "inc", StringComparison.Ordinal), toolchain.Runtime, testBuild: true, "raw").Program!, toolchain.Clang, directory, Path.Combine(directory, OperatingSystem.IsWindows() ? "built.exe" : "built"), SourceText.FromString("program.kz", program), none));
        Assert.Equal("", none.ToString());
    }

    [Fact]
    public void The_runtime_of_every_target_is_emitted_with_its_own_calls_of_the_system()
    {
        foreach (var (target, call) in new[] { (Target.Linux, "@write("), (Target.Windows, "@WriteFile(") })
        {
            var program = Compile("print(1)\n", Builder.CheckRuntime(target)).Program;
            Assert.True(program is not null, $"no program for {target}");
            Assert.Contains("define i32 @main(i32 %argc, ptr %argv)", program.Ir, StringComparison.Ordinal);
            Assert.Contains(call, program.Ir, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_function_carries_its_unwind_tables_and_on_linux_the_inline_probe_of_a_frame_larger_than_a_page()
    {
        // design record, sections 2 and 6: the unwinder walks from a fault in a prologue, and no frame steps past the guard page; on
        // Windows the backend's `__chkstk` probes, and the attribute there names the function the backend calls
        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            var program = Compile("int Twice(int n) => n * 2\n\nprint(Twice(2))\n", Builder.CheckRuntime(target)).Program;
            Assert.True(program is not null, $"no program for {target}");
            var defines = program.Ir.Split('\n').Where(l => l.StartsWith("define ", StringComparison.Ordinal)).ToList();
            Assert.True(defines.Count >= 10, $"{target}: {defines.Count} functions, and the program's, the runtime's and the standard library's are more"); // a floor
            Assert.All(defines, d => Assert.Contains(" uwtable", d, StringComparison.Ordinal));
            Assert.All(defines, d => Assert.Equal(target == Target.Linux, d.Contains(" \"probe-stack\"=\"inline-asm\"", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void A_bool_of_a_c_function_carries_its_attribute_where_llvm_reads_it()
    {
        // R16, issue K906: after a parameter's type, and nowhere in the type of a function, which a call of a C function with `...` writes
        // out; a result C gives carries none (issue K916)
        var ir = Emit("extern \"C\" {\n    bool Wire(bool on, ...)\n}\n\nraw {\n    print(Wire(true, 1))\n}\n", "raw", "native").Ir;
        Assert.Contains("declare i1 @Wire(i1 zeroext, ...)", ir, StringComparison.Ordinal);
        Assert.Contains("call i1 (i1, ...) @Wire(i1 zeroext true, i32 1)", ir, StringComparison.Ordinal);
    }

    [Fact]
    public void An_integer_narrower_than_an_int_crosses_to_c_extended_by_its_caller()
    {
        // R16, issue K916: C code of x86-64 Linux reads the whole register, so a bare `i8` of -1 arrived as 255. What C gives, a result and a
        // parameter of the program's function, says nothing of the rest of its register, since C extends neither on Windows and on Arm
        var ir = Emit("extern \"C\" {\n    short Wire(sbyte a, byte b, short c, ushort d, int e)\n}\n\nextern \"C\" byte Same(byte n) {\n    return n\n}\n\nraw {\n    print(Wire(1, 2, 3, 4, 5))\n    print(Same(4))\n    f = Same\n    print(f(5))\n}\n", "raw", "native").Ir;
        Assert.Contains("declare i16 @Wire(i8 signext, i8 zeroext, i16 signext, i16 zeroext, i32)", ir, StringComparison.Ordinal);
        Assert.Contains("call i16 @Wire(i8 signext 1, i8 zeroext 2, i16 signext 3, i16 zeroext 4, i32 5)", ir, StringComparison.Ordinal);
        Assert.Matches(@"define [^\n]*zeroext i8 @[^\n]*Same[^\n]*\(i8 %p0\)", ir);
        Assert.Matches(@"= call i8 @[^\n]*Same[^\n]*\(i8 zeroext 4\)", ir);
        Assert.Matches(@"= call i8 %[^\n]*\(i8 zeroext 5\)", ir);
    }

    /// <summary> Q3 (section 4): the two lists and the map that keep the rows of a <c>join</c>'s
    /// second source take room for each row in front of the loop over it, the map up to 1 MiB of it,
    /// by the count of a list, a view, a map, a range and a query; no other loop of a query makes
    /// any.
    /// </summary>
    [Theory]
    [InlineData("join y in xs on x == y count", 1)]
    [InlineData("join y in xs.Parallel() on x == y count", 1)]
    [InlineData("join y in m on x == y.Key count", 1)]
    [InlineData("join y in 1..3 on x == y count", 1)]
    [InlineData("join y in 1L..<3L on y == x count", 1)]
    [InlineData("join y in (from z in xs where z > 1) on x == y count", 1)]
    [InlineData("join y? in xs on x == y join z in m on x == z.Key count", 2)]
    [InlineData("from y in m order by x select x + y.Key", 0)]
    public void The_rows_of_a_joins_second_source_have_room_before_they_are_read(string clauses, int joins)
    {
        var ir = Emit($"xs = [1, 2]\nmut m = Map<int, int>()\nm[1] = 2\nprint(from x in xs {clauses})\n").Ir;
        Assert.Equal(joins * 2, Regex.Count(ir, "= call ptr @\"list\\.room\"\\("));
        Assert.Equal(joins, Regex.Count(ir, "= call ptr @\"map\\.room\"\\("));
        Assert.Equal(joins, Regex.Count(ir, "= udiv i64 1048576, ")); // the bytes the map takes at most
    }

    [Fact]
    public void The_lookup_of_a_map_reads_the_control_bytes_of_a_group_as_one_word()
    {
        // the control bytes of Rust's `HashMap` (hashbrown's SwissTable, its generic groups of 8): the helper loads the group's word,
        // marks the bytes equal to the hash's control byte and takes the first mark by counting trailing zeros
        var program = Compile("mut m = Map<long, long>()\nm[1] = 2\nprint(m[1] ?? 0)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(program is not null, "no program");
        var start = program.Ir.IndexOf("define internal ptr @\"find.", StringComparison.Ordinal);
        Assert.True(start >= 0, "no find helper in the IR");
        var body = program.Ir[start..program.Ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        Assert.Contains(", 72340172838076673", body, StringComparison.Ordinal); // the hash's control byte in each of the 8 bytes
        Assert.Contains(", -9187201950435737472", body, StringComparison.Ordinal); // the high bit of each byte
        Assert.Contains("call i64 @llvm.cttz.i64(", body, StringComparison.Ordinal);
        Assert.Contains("@\"std.MapControl.", body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_walk_of_a_map_takes_its_slots_64_at_a_time_from_one_number()
    {
        // the loop over a map, in `kz.main`, and the walk of its text, in the text helper, ask the library for the slots with an entry of
        // the next 64 as the bits of one number and take them lowest first by counting trailing zeros, with no load of a control byte
        var program = Compile("mut m = Map<int, int>()\nm[1] = 2\nfor k, v in m {\n    print(k + v)\n}\nprint(m)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(program is not null, "no program");
        foreach (var name in new[] { "define internal void @kz.main(", "define internal %kz.str @\"text." })
        {
            var start = program.Ir.IndexOf(name, StringComparison.Ordinal);
            Assert.True(start >= 0, $"no {name} in the IR");
            var body = program.Ir[start..program.Ir.IndexOf("\n}", start, StringComparison.Ordinal)];
            Assert.Matches(@"= call i64 @""std\.MapFull\.[^""]*""\(ptr %[^,]+, i64 %", body); // the slots with an entry of those left
            Assert.Matches(@"= add i64 %[^,]+, 64[,\r\n]", body);
            Assert.Contains("call i64 @llvm.cttz.i64(", body, StringComparison.Ordinal);
            Assert.DoesNotContain("load i8, ptr", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_map_keeps_the_hash_of_a_key_whose_hash_reads_more_than_one_word()
    {
        // `KeepsHash`: a slot of a key of one word holds the key and the value, as hashbrown's bucket, and its growth hashes the key
        // again; a slot of a key of a kind whose hash can read more than one word holds its hash first, as .NET keeps an entry's hash
        // code (issue 21, item 14): each key type the checker takes, with its layout
        const string program =
            "enum Color { Red, Green }\ndata Pair(string A, string B)\nclass Cell(mut int N)\nclass Spot(int X, int Y)\ninterface Named {\n    string Name()\n}\n\n" +
            "class Tag(string N) : Named {\n    pub string Name() => N\n}\n\nlongduration far = 100000days\n" +
            "mut a = Map<int, int>()\na[1] = 1\nmut b = Map<long, int>()\nb[1] = 1\nmut c = Map<char, int>()\nc['x'] = 1\n" +
            "mut d = Map<bool, int>()\nd[true] = 1\nmut e = Map<Color, int>()\ne[Color.Green] = 1\nmut f = Map<double, int>()\nf[1.5] = 1\n" +
            "mut g = Map<string, int>()\ng[\"x\"] = 1\nmut h = Map<Pair, int>()\nh[Pair(\"a\", \"b\")] = 1\nmut i = Map<List<int>, int>()\ni[[1, 2]] = 1\n" +
            "mut j = Map<duration, int>()\nj[90min] = 1\nmut k = Map<longduration, int>()\nk[far] = 1\nmut l = Map<int?, int>()\nl[null] = 1\n" +
            "mut m = Map<float, int>()\nm[1.5f] = 1\nmut n = Map<Cell, int>()\nn[Cell(1)] = 1\nmut o = Map<Spot, int>()\no[Spot(1, 2)] = 1\n" +
            "mut p = Map<Named, int>()\np[Tag(\"a\")] = 1\n" +
            "print(a.Count + b.Count + c.Count + d.Count + e.Count + f.Count + g.Count + h.Count + i.Count + j.Count + k.Count + l.Count + m.Count + n.Count + o.Count + p.Count)\n";
        var compiled = Compile(program, Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(compiled is not null, "no program");
        string[] layouts =
        [
            "Map<int, int>\" = type { i32, i32 }",
            "Map<long, int>\" = type { i64, i32 }",
            "Map<char, int>\" = type { i32, i32 }",
            "Map<bool, int>\" = type { i1, i32 }",
            "Map<Color, int>\" = type { i8, i32 }",
            "Map<double, int>\" = type { double, i32 }",
            "Map<duration, int>\" = type { i64, i32 }",
            "Map<float, int>\" = type { float, i32 }",
            "Map<Cell, int>\" = type { ptr, i32 }",
            "Map<string, int>\" = type { i64, %kz.str, i32 }",
            "Map<Pair, int>\" = type { i64, %\"d.Pair\", i32 }",
            "Map<List<int>, int>\" = type { i64, ptr, i32 }",
            "Map<longduration, int>\" = type { i64, i128, i32 }",
            "Map<int?, int>\" = type { i64, { i8, [1 x i32] }, i32 }",
            "Map<Spot, int>\" = type { i64, ptr, i32 }",
            "Map<Named, int>\" = type { i64, %kz.obj, i32 }",
        ];
        Assert.All(layouts, layout => Assert.Contains($"\n%\"entry.{layout}", compiled.Ir, StringComparison.Ordinal));
    }

    [Fact]
    public void A_map_hashes_an_actors_reference_by_its_number_and_keeps_no_hash_of_it()
    {
        // U2, U12: a reference is the index of its actor's slot in the runtime's table and its number, two words (section 6); its
        // hash reads the number alone, as `==` does, which no other actor of the process has, so that the hashes are those of the
        // number the record held before the table, and a key of one word keeps no hash in its slot (`KeepsHash`; section 6,
        // assumed there). A run cannot tell the index's hash from the number's, which `==` tells apart (ActorTests), so the IR is
        // read
        const string program = "actor Counter {\n    pub int Get() => 1\n}\n\nc = spawn Counter()\nmut m = Map<Counter, int>()\nm[c] = 1\nprint(m.Count)\n";
        var compiled = Compile(program, Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(compiled is not null, "no program");
        Assert.Contains("\n%\"entry.Map<Counter, int>\" = type { %kz.actor, i32 }", compiled.Ir, StringComparison.Ordinal);
        Assert.NotEmpty(Regex.Matches(compiled.Ir, @"(%[\w.]+) = extractvalue %kz\.actor %[\w.]+, 1(, !dbg ![0-9]+)?\r?\n\s+store i64 \1, ptr %v\.key\."));
        Assert.DoesNotMatch(@"(%[\w.]+) = extractvalue %kz\.actor %[\w.]+, 0(, !dbg ![0-9]+)?\r?\n\s+store i64 \1, ptr %v\.key\.", compiled.Ir);
    }

    [Theory]
    [InlineData("d", 1)]
    [InlineData("2s", 0)]
    [InlineData("(2s)", 0)]
    [InlineData("(1s + 1s)", 0)]
    [InlineData("(d)", 1)]
    [InlineData("ds[0]", 1)]
    [InlineData("(ds[0])", 1)]
    public void A_message_whose_clauses_bound_can_raise_with_no_call_in_it_is_built_in_a_heap_of_its_own(string bound, int heaps)
    {
        // U39, U12: the bound of a call's clause runs after the message is built, so a bound that can raise with no call in it, an index,
        // or a read of a name, whose value of zero or less is `invalid-input` (U41; assumed), either in brackets, builds the
        // message in a heap of its own (the runtime's `MessageHeapNew`), which the crash of its builder frees (ActorTests,
        // `A_message_whose_clauses_bound_crashes_its_builder_leaves_no_block_in_its_callees_heap` and
        // `A_message_whose_clauses_bound_is_refused_at_run_time_leaves_no_block_in_its_callees_heap`); a constant, a duration's literal or
        // one folded from literals (T25), in brackets or not, raises nothing, the checker refusing one of zero or less (assumed),
        // and the message is built in the callee's heap; the IR is read, since a call whose
        // bound raises nothing answers alike from either heap
        var compilation = Compile("actor Store {\n    pub int Get(List<int> xs) => xs[0]\n}\n\ns = spawn Store()\nds = [1s]\nd = 1s\nitems = [1]\n"
            + $"print([d, ds[0]].Count)\nprint(s.Get(items) within {bound})\n", Builder.CheckRuntime(Builder.HostTarget!.Value));
        var program = compilation.Program;
        Assert.True(program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(heaps, Regex.Count(program.Ir, @"call ptr @""[^""]+\.MessageHeapNew\.[0-9]+[^""]*""\(\)"));
    }

    [Theory]
    [InlineData("print(s.Take(items, n))", 0, "")]
    [InlineData("print(s.Take(items, (n)))", 0, "")]
    [InlineData("print(s.Take(items, 2))", 0, "")]
    [InlineData("print(s.Text(items, \"a\"))", 0, "")]
    [InlineData("print(s.Letter(items, 'a'))", 0, "")]
    [InlineData("print(s.Flag(items, true))", 0, "")]
    [InlineData("print(s.Maybe(items, null))", 0, "")]
    [InlineData("print(s.Wait(items, -2s))", 0, "")]
    [InlineData("print(s.Take(items, -2))", 0, "")]
    [InlineData("print(s.Take(items, ns[0]))", 0, "after")]
    [InlineData("print(s.Take(items, (ns[0])))", 0, "after")]
    [InlineData("print(s.Take(items, n + 1))", 0, "after")]
    [InlineData("print(s.Text(items, \"{n}\"))", 0, "")]
    [InlineData("send s.Add(items, ns[0])", 0, "after")]
    [InlineData("print(s.Take(items, ns[0]) within 2s)", 0, "after")]
    [InlineData("print(s.Take(items, n))\nprint(Cache.Take(items, n))", 0, "")]
    [InlineData("print(s.Take(items, n))\nprint(Cache.Take(items, ns[0]))", 0, "after")]
    [InlineData("print(s.Three(items, ns[0], items))", 0, "after")]
    [InlineData("print(s.First(ns[0], items))", 0, "")]
    [InlineData("print(s.Two(n, ns[0]))", 0, "")]
    [InlineData("print(s.Take(items, ns[s.Two(n, n)]))", 1, "before")]
    [InlineData("print(s.Take(move items, ns[0]))", 0, "after")]
    public void A_message_whose_argument_after_a_crossing_one_can_raise_with_no_call_in_it_copies_its_crossing_arguments_after_its_last(string statement, int heaps, string copies)
    {
        // section 6: where an argument after one that crosses, `items`, can raise with no call in it, an index, an operator or a string's
        // hole, the crossing arguments are copied into the callee's heap after the last argument, `items` held as it was read from its
        // name, or as it was moved, so that the raise comes before the last copy and leaves no copy (ActorTests,
        // `A_message_whose_argument_after_a_crossing_one_crashes_its_builder_leaves_no_block_in_its_callees_heap`), and no heap of its own
        // is made (the runtime's `MessageHeapNew`, which T24 (1), made there), a `send`'s, a call's with a clause and a `per node` actor's
        // alike; a message with an argument that runs a call, which can wait, is built in a heap of its own, `items` copied into it where
        // it is evaluated, before the raise that follows; a literal, a number's or a duration's with its sign, and a read of a name, either
        // in brackets, raise nothing, and neither does a message whose argument that can raise comes before every crossing one, or none of
        // whose arguments crosses, each copied where it is evaluated, which no program tells
        // from a copy after the last; the IR is read, since the copy of a message whose builder does not crash answers alike wherever it is
        // made
        var text = "actor Store {\n    pub int Take(List<int> xs, int k) => k\n\n    pub int First(int k, List<int> xs) => k\n\n"
            + "    pub int Two(int a, int k) => k\n\n    pub int Three(List<int> xs, int k, List<int> zs) => k\n\n    pub int Text(List<int> xs, string t) => xs.Count\n\n"
            + "    pub int Letter(List<int> xs, char c) => xs.Count\n\n    pub int Flag(List<int> xs, bool b) => xs.Count\n\n"
            + "    pub int Maybe(List<int> xs, string? t) => xs.Count\n\n    pub int Wait(List<int> xs, duration d) => xs.Count\n\n"
            + "    pub void Add(List<int> xs, int k) {\n    }\n}\n\nactor Cache per node {\n    pub int Take(List<int> xs, int k) => k\n}\n\n"
            + $"s = spawn Store()\nns = [1]\nn = 1\nitems = [1]\nprint(ns.Count + n + items.Count)\n{statement}\n";
        var compilation = Compile(text, Builder.CheckRuntime(Builder.HostTarget!.Value));
        var program = compilation.Program;
        Assert.True(program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(heaps, Regex.Count(program.Ir, @"call ptr @""[^""]+\.MessageHeapNew\.[0-9]+[^""]*""\(\)"));
        if (copies.Length > 0)
        {
            // the raise at the statement's last line, and the last copy of the function that holds it and builds the message, after or
            // before it
            var line = text.Split('\n').Length - 1;
            var raise = new Regex($@"call void @""[^""]+\.Raise\.[0-9]+[^""]*""\([^\n]*, i32 {line}\)");
            var function = Assert.Single(program.Ir.Split("\ndefine "), f => raise.IsMatch(f) && f.Contains("@\"message.table.", StringComparison.Ordinal));
            var copy = function.LastIndexOf("call void @\"copy.run\"(", StringComparison.Ordinal);
            Assert.True(copy >= 0, $"no copy in the function that raises at line {line}");
            Assert.Equal(copies, copy > raise.Match(function).Index ? "after" : "before");
        }
    }

    /// <summary>
    /// The program of the tests of a <c>spawn</c>'s heap: the actors <c>Holder</c>, <c>First</c> and <c>Two</c>, whose slots of a list
    /// cross into the new actor's heap, an actor whose method a call waits for, a function, and <paramref name="statement"/>, which
    /// spawns <c>h</c>.
    /// </summary>
    private static string SpawnProgram(string statement) =>
        "actor Holder(List<int> Items, int K) {\n    pub int Get() => K\n}\n\nactor First(int K, List<int> Items) {\n    pub int Get() => K\n}\n\n"
        + "actor Two(int A, int K) {\n    pub int Get() => K\n}\n\nactor Store {\n    pub int Get() => 1\n}\n\nint Twice(int k) => k * 2\n\n"
        + $"s = spawn Store()\nns = [1]\nn = 1\nitems = [1]\nrows = [[1]]\nprint(ns.Count + n + items.Count + rows.Count + s.Get() + Twice(n))\n{statement}\nprint(h.Get())\n";

    [Theory]
    [InlineData("h = spawn Holder(items, n)", 0)]
    [InlineData("h = spawn Holder(items, 2)", 0)]
    [InlineData("h = spawn Holder(items, ns[0])", 1)]
    [InlineData("h = spawn Holder(items, n + 1)", 1)]
    [InlineData("h = spawn Holder(items, Twice(n))", 1)]
    [InlineData("h = spawn Holder(items, s.Get())", 1)]
    [InlineData("h = spawn Holder(rows[0], n)", 1)]
    [InlineData("h = spawn Holder([ns[0]], n)", 1)]
    [InlineData("h = spawn First(ns[0], items)", 0)]
    [InlineData("h = spawn Two(n, ns[0])", 0)]
    [InlineData("h = spawn Two(n, s.Get())", 0)]
    [InlineData("h = spawn First(s.Get(), items)", 0)]
    public void A_spawn_whose_first_crossing_argument_or_one_after_it_can_raise_or_wait_lists_its_heap_with_its_builder(string statement, int listed)
    {
        // section 6: the heap a `spawn` makes just before its first argument that crosses into it, `items`, `rows[0]` or the list
        // `[ns[0]]`, is listed with the actor whose code spawns (the runtime's `SpawnHeapNew`) where that argument or one after it
        // can raise, an index, an operator or a call, or wait, a call of another actor's method, so that its crash frees it
        // (ActorTests,
        // `A_spawn_whose_argument_after_a_crossing_one_crashes_its_spawner_leaves_no_heap_of_the_actor_it_was_making`), and taken
        // off that list before the actor takes it (`SpawnHeapTaken`); a literal and a read of a name raise nothing, and an
        // argument before the first crossing one, or of a `spawn` none of whose arguments crosses, whose heap is made after its
        // last, runs before the heap is made and lists nothing (`ActorHeapNew`); the IR is read, since a `spawn` whose spawner
        // does not crash answers alike with its heap listed or not
        var compilation = Compile(SpawnProgram(statement), Builder.CheckRuntime(Builder.HostTarget!.Value));
        var program = compilation.Program;
        Assert.True(program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(listed, Regex.Count(program.Ir, @"call ptr @""[^""]+\.SpawnHeapNew\.[0-9]+[^""]*""\(i64 "));
        Assert.Equal(listed, Regex.Count(program.Ir, @"call void @""[^""]+\.SpawnHeapTaken\.[0-9]+[^""]*""\(ptr "));
    }

    [Theory]
    [InlineData("h = spawn Two(n, ns[0]) on crash stop", "raise heap")]
    [InlineData("h = spawn First(ns[0], items) on crash stop", "raise heap copy")]
    [InlineData("h = spawn Holder(items, ns[0]) on crash stop", "heap copy raise")]
    public void A_spawn_makes_its_heap_just_before_its_first_crossing_argument_or_after_its_last_where_none_crosses(string statement, string order)
    {
        // section 6: the new actor's heap (the runtime's `ActorHeapNew` or `SpawnHeapNew`) is made after the index `ns[0]` where no
        // argument crosses, after it and before the copy of `items` into the heap where the index comes before the first crossing
        // argument, and before both where `items` comes first, so that a raise before that point finds no heap (ActorTests,
        // `A_spawn_whose_argument_raises_before_its_heap_is_made_leaves_no_heap`); the statement's raise, the last heap made and the
        // last copy of the function that holds them are read in the IR, `on crash stop` keeping no copy of the arguments for a
        // restart, so that the one copy is the crossing one
        var text = SpawnProgram(statement);
        var compilation = Compile(text, Builder.CheckRuntime(Builder.HostTarget!.Value));
        var program = compilation.Program;
        Assert.True(program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var line = Array.IndexOf(text.Split('\n'), statement) + 1;
        var raise = new Regex($@"call void @""[^""]+\.Raise\.[0-9]+[^""]*""\([^\n]*, i32 {line}\)");
        var function = Assert.Single(program.Ir.Split("\ndefine "), f => raise.IsMatch(f));
        var marks = new (string Name, int At)[]
        {
            ("raise", raise.Match(function).Index),
            ("heap", Regex.Matches(function, @"call ptr @""[^""]+\.(ActorHeapNew|SpawnHeapNew)\.[0-9]+[^""]*""\(i64 ").LastOrDefault()?.Index ?? -1),
            ("copy", function.LastIndexOf("call void @\"copy.run\"(", StringComparison.Ordinal)),
        };
        Assert.Equal(order, string.Join(" ", marks.Where(m => m.At >= 0).OrderBy(m => m.At).Select(m => m.Name)));
    }

    [Fact]
    public void A_slot_of_an_actor_s_table_for_an_interface_lets_go_of_an_argument_written_move_once_it_crossed()
    {
        // U1 with U12: the call through the interface gives the slot an argument of a parameter written `move`, whose copy crosses into
        // the actor's heap, and the slot lets go of the moved value, as a message with `move` does (`Emitter.Arguments`), while one of a
        // parameter with no word stays the caller's; the IR is read, since nothing a run prints shows the release, which no reference of
        // the program reaches
        var ir = Emit("class Tag(string Name)\n\ninterface Shelf {\n    void Look(Tag t)\n    void Keep(move Tag t)\n}\n\n"
            + "actor Store : Shelf {\n    pub void Look(Tag t) {\n        print(t.Name)\n    }\n\n    pub void Keep(move Tag t) {\n        print(t.Name)\n    }\n}\n\n"
            + "Shelf s = spawn Store()\ns.Look(Tag(\"a\"))\nb = Tag(\"b\")\ns.Keep(move b)\n").Ir;
        string Slot(int index) => Assert.Single(ir.Split("\ndefine "), f => f.StartsWith($"internal void @\"face.actor.Store.Shelf.{index}\"(", StringComparison.Ordinal));
        const string release = "call void @\"release.class.Tag\"(ptr %a1)";
        Assert.Contains(release, Slot(1), StringComparison.Ordinal);
        Assert.DoesNotContain(release, Slot(0), StringComparison.Ordinal);

        // U35: the table of the slot's message holds a fourth function, which copies the message's arguments out of a heap of its
        // own on worker threads (the runtime's `Adopted`), as a message through the actor's reference does
        Assert.Equal(2, Regex.Count(ir, @"@""message\.table\.[0-9]+"" = private unnamed_addr constant \[4 x ptr\] \[[^\n]*@""message\.adopt\.Store\."));
    }

    [Fact]
    public void A_message_whose_argument_is_the_name_of_a_property_is_built_in_a_heap_of_its_own()
    {
        // U39, U12, K7: a name that reads a property inside its class, `Items`, is the call of its getter, which can raise, an index
        // there, and the checker reads it as a call that can wait (`Checker.Calls`, `SemanticModel.CanWait`), so that a message with it
        // among its arguments is built in a heap of its own, as one whose argument runs a call is; the name of a field, `items`, raises
        // nothing, and its message is built in the callee's heap: one call of `MessageHeapNew` in the IR, the property's; the bounds are
        // literals, which raise nothing, since a name there can raise `invalid-input` (U41)
        var compilation = Compile("actor Store {\n    pub int Get(List<int> xs) => xs[0]\n}\n\nclass Box {\n    List<List<int>> ls = [[1]]\n"
            + "    List<int> items = [1]\n\n    List<int> Items => ls[0]\n\n    pub void Ask(Store store) {\n"
            + "        print(store.Get(Items) within 1s)\n        print(store.Get(items) within 1s)\n    }\n}\n\ns = spawn Store()\nBox().Ask(s)\n",
            Builder.CheckRuntime(Builder.HostTarget!.Value));
        var program = compilation.Program;
        Assert.True(program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(1, Regex.Count(program.Ir, @"call ptr @""[^""]+\.MessageHeapNew\.[0-9]+[^""]*""\(\)"));
    }

    [Fact]
    public void Remove_finds_the_slot_of_its_key_once_and_takes_the_slot_of_a_copy_at_its_offset()
    {
        // hashbrown's `remove_entry` finds the key's slot once, and so does the helper of `Remove`: where the block it found the slot in
        // was shared and was copied (M3), it takes the copy's slot at the offset the slot has in that block, since the copy holds the
        // block's bytes (`MapCopy`)
        var program = Compile("mut m = Map<long, long>()\nm[1] = 2\nprint(m.Remove(1) ?? 0)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(program is not null, "no program");
        var lines = program.Ir.Split('\n').Select(l => l.TrimEnd('\r')).ToArray(); // the IR ends its lines in CR LF on Windows
        var first = Array.FindIndex(lines, l => l.StartsWith("define ", StringComparison.Ordinal) && l.Contains("@\"remove.", StringComparison.Ordinal));
        Assert.True(first >= 0, "no remove helper in the IR");
        var body = lines[first..Array.IndexOf(lines, "}", first)];
        var find = Assert.Single(body, l => l.Contains("call ptr @\"find.", StringComparison.Ordinal)); // the lookup alone
        var found = Regex.Match(find, @"^\s*(%\S+) = call ptr @""find\.[^""]+""\(ptr (%[^,\s]+),");
        Assert.True(found.Success, find);
        var (slot, block) = (found.Groups[1].Value, found.Groups[2].Value);

        // the branch into the copy's slot is taken where the block the map holds after `OwnBlock` is not the block the slot was found
        // in, and the slot found is taken where it is
        var branch = Assert.Single(body, l => l.TrimStart().StartsWith("br i1 ", StringComparison.Ordinal) && l.Contains("label %in.copy.", StringComparison.Ordinal));
        Assert.Matches(@"label %take\.\d+, label %in\.copy\.", branch);
        var condition = branch.TrimStart()["br i1 ".Length..].Split(',')[0];
        var test = Assert.Single(body, l => l.TrimStart().StartsWith(condition + " = ", StringComparison.Ordinal));
        var compared = Regex.Match(test, @"= icmp eq ptr (%[^,\s]+), (%[^,\s]+)$");
        Assert.True(compared.Success, test);
        Assert.Equal(block, compared.Groups[2].Value);
        var current = compared.Groups[1].Value;

        // in the copy: the slot's address less the address of the block it was found in, added to the address of the copy
        var start = Array.FindIndex(body, l => l.StartsWith("in.copy.", StringComparison.Ordinal));
        var end = Array.FindIndex(body, start + 1, l => l.EndsWith(':') && !l.StartsWith(' '));
        var copy = string.Join("\n", body[(start + 1)..end]);
        var from = Regex.Match(copy, $@"(%\S+) = ptrtoint ptr {Regex.Escape(slot)} to i64$", RegexOptions.Multiline);
        var of = Regex.Match(copy, $@"(%\S+) = ptrtoint ptr {Regex.Escape(block)} to i64$", RegexOptions.Multiline);
        Assert.True(from.Success && of.Success, copy);
        var offset = Regex.Match(copy, $@"(%\S+) = sub i64 {Regex.Escape(from.Groups[1].Value)}, {Regex.Escape(of.Groups[1].Value)}$", RegexOptions.Multiline);
        Assert.True(offset.Success, copy);
        var stepped = Regex.Match(copy, $@"^\s*(%\S+) = getelementptr i8, ptr {Regex.Escape(current)}, i64 {Regex.Escape(offset.Groups[1].Value)}$", RegexOptions.Multiline);
        Assert.True(stepped.Success, copy);

        // the slot `take` erases: the found slot is kept in one place, the copy's slot is the one store there in the copy, and `take`
        // loads that place and gives what it loads to `MapErase` with the block the map holds
        var kept = Regex.Match(string.Join("\n", body), $@"^\s*store ptr {Regex.Escape(slot)}, ptr (%\S+)$", RegexOptions.Multiline);
        Assert.True(kept.Success, "the found slot is kept nowhere");
        var place = kept.Groups[1].Value;
        var stored = $"store ptr {stepped.Groups[1].Value}, ptr {place}";
        bool TakesTheCopy(string[] lines)
        {
            var inCopy = lines[(start + 1)..end].Select(l => l.Trim()).Where(l => l.Contains($"ptr {place}", StringComparison.Ordinal)).ToArray();
            var takeStart = Array.FindIndex(lines, l => l.StartsWith("take.", StringComparison.Ordinal));
            if (inCopy is not [var only] || only != stored || takeStart < 0)
            {
                return false;
            }

            var takeEnd = Array.FindIndex(lines, takeStart + 1, l => l.EndsWith(':') && !l.StartsWith(' '));
            var taken = lines[(takeStart + 1)..(takeEnd < 0 ? lines.Length : takeEnd)];
            var loaded = Regex.Match(string.Join("\n", taken), $@"^\s*(%\S+) = load ptr, ptr {Regex.Escape(place)}$", RegexOptions.Multiline);
            return loaded.Success && taken.Any(l => l.Contains("MapErase", StringComparison.Ordinal) && l.Contains($"(ptr {current}, ptr {loaded.Groups[1].Value}, i64 ", StringComparison.Ordinal));
        }

        Assert.True(TakesTheCopy(body), string.Join("\n", body));

        // the positive controls: the found slot stored again in the copy, which leaves the copy's slot unused, and a `take` that gives
        // `MapErase` the found slot, not what it loaded, each fail the check
        var unused = body.Select(l => l.Trim() == stored ? l.Replace($"store ptr {stepped.Groups[1].Value},", $"store ptr {slot},", StringComparison.Ordinal) : l).ToArray();
        Assert.NotEqual(body, unused);
        Assert.False(TakesTheCopy(unused));
        var erasedFound = body.Select(l => l.Contains("MapErase", StringComparison.Ordinal) ? Regex.Replace(l, $@"\(ptr {Regex.Escape(current)}, ptr %[^,\s]+, i64 ", m => $"(ptr {current}, ptr {slot}, i64 ") : l).ToArray();
        Assert.NotEqual(body, erasedFound);
        Assert.False(TakesTheCopy(erasedFound));
    }

    [Fact]
    public void The_push_of_a_list_widens_its_count_without_a_sign()
    {
        // std's ListPush reads the count as a `uint`, so that the item's offset is no sign extension and a loop of `Add`s reads the count
        // the `Add` before stored by a plain load
        var program = Compile("mut b = Bytes()\nb.Add(1)\nprint(b.Count)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(program is not null, "no program");
        var start = program.Ir.IndexOf("define internal ptr @\"std.ListPush.", StringComparison.Ordinal);
        Assert.True(start >= 0, "no ListPush in the IR");
        var body = program.Ir[start..program.Ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        Assert.Contains("zext i32 %", body, StringComparison.Ordinal);
        Assert.DoesNotContain("sext i32 %", body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_helper_of_Add_holds_the_push_and_calls_the_making_of_room_out_of_line()
    {
        // the push is small enough for the optimiser to inline at every `Add`, as Rust's `Vec::push`; the copy, the growth and the
        // refused block stay in a helper it never inlines
        var ir = Compile("mut xs = List<int>()\nxs.Add(1)\nxs.Add(2)\nprint(xs)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir;
        string Body(string name)
        {
            var start = ir.IndexOf($"define internal void @\"{name}\"(", StringComparison.Ordinal);
            Assert.True(start >= 0, $"no {name} in the IR");
            return ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        }

        var add = Body("add.List<int>");
        Assert.Contains("call void @\"reserve.List<int>\"(ptr %a0)", add, StringComparison.Ordinal);
        Assert.DoesNotContain("ListGrow", add, StringComparison.Ordinal);
        Assert.DoesNotContain("ListCopy", add, StringComparison.Ordinal);
        var reserve = Body("reserve.List<int>");
        Assert.Contains(" noinline cold ", reserve.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("ListGrow", reserve, StringComparison.Ordinal);
        Assert.Contains("ListCopy", reserve, StringComparison.Ordinal);
    }

    [Fact]
    public void A_builder_writes_the_digits_of_an_integer_in_its_block_and_its_ToString_shares_the_block()
    {
        // X15 (section 12): `tb.Append(n)` writes the digits into the builder's bytes with no text made of them, and
        // `ToString()` takes a count of the block, copying nothing (assumed there); the room is found in line and made by the
        // helper of a list's `AddRange`, which the optimiser never inlines
        var ir = Compile("mut tb = TextBuilder()\nn = 42\ntb.Append(n)\ns = tb.ToString()\nprint(s)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir.ReplaceLineEndings("\n");
        string Body(string start)
        {
            var at = ir.IndexOf(start, StringComparison.Ordinal);
            Assert.True(at >= 0, $"no {start} in the IR");
            return ir[at..ir.IndexOf("\n}", at, StringComparison.Ordinal)];
        }

        var main = Regex.Match(ir, @"^define [^\n]*@kz\.main\([^\n]*\n(.*?)\n\}\n", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("WriteDigits", main, StringComparison.Ordinal);
        Assert.Contains("ListString", main, StringComparison.Ordinal);
        Assert.DoesNotContain("TextOfLong", main, StringComparison.Ordinal);
        Assert.DoesNotContain("AllocateString", main, StringComparison.Ordinal);
        Assert.Contains("call void @\"builder.room\"(ptr ", main, StringComparison.Ordinal);
        var room = Body("define internal void @\"builder.room\"(");
        Assert.Contains("ListHasRoomFor", room, StringComparison.Ordinal);
        Assert.DoesNotContain("ListReserve", room, StringComparison.Ordinal);
        Assert.Contains("call ptr @\"addroom.", room, StringComparison.Ordinal);
        var reserve = Body("define internal ptr @\"addroom.");
        Assert.Contains(" noinline cold ", reserve.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("ListReserve", reserve, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mut tb = TextBuilder()\ntb.Append(#)\n")]
    [InlineData("mut tb = TextBuilder(\"ab\")\ntb.Insert(1, #)\ntb.AppendLine(#)\n")]
    [InlineData("print(\"{#}{#}\")\n")]
    [InlineData("mut s = \"a\"\ns = \"{s}{#}\"\nprint(s)\n")]
    [InlineData("print(\"{#}\")\n")]
    [InlineData("data P(char C)\nprint(P(#))\n")]
    public void A_character_is_written_into_a_text_with_no_string_made_of_it(string uses)
    {
        // issue 81: the bytes of a `char` stand in four bytes of the function, and are copied from there as a literal's are; `print(c)`
        // alone, the control, makes the string it prints
        const string Before = "c = \"a€\".Chars[1]\n";
        string Ir(string text) => Compile(text, Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir;
        bool MakesString(string ir) => Regex.IsMatch(ir, @"call %kz\.str @""rt\.common\.TextOfChar[^\n]*\n");
        Assert.True(MakesString(Ir(Before + "print(c)\n")));
        var written = Ir(Before + uses.Replace("#", "c", StringComparison.Ordinal));
        Assert.False(MakesString(written));
        Assert.Matches(@"call i64 @""std\.Utf8\.\d+""\(i32 %\S+, ptr %", written);

        // a character known while the program is built is a literal's bytes, but in the field of a `data` value, which is read there
        var known = Ir(uses.Replace("#", "'é'", StringComparison.Ordinal));
        Assert.False(MakesString(known));
        Assert.Equal(uses.Contains("data", StringComparison.Ordinal), Regex.IsMatch(known, @"call i64 @""std\.Utf8\.\d+""\(i32 %\S+, ptr %"));
        Assert.DoesNotMatch(@"call i64 @""std\.Utf8\.\d+""\(i32 \d", known);
    }

    [Fact]
    public void An_append_to_a_string_writes_into_its_block_where_the_variable_alone_holds_it_and_else_makes_a_block()
    {
        // X16 (section 12): `s = "{s}{n}"` tests that the string holds a block, that one value holds it and that
        // the variable holds it still, then writes the digits after its bytes in the room the helper of a
        // builder's write makes, with no text made of them; where a test fails, the interpolation is made in a
        // block of its own (`AllocateString`) and assigned, as built. A part that is a text is tested against
        // the variable's bytes too; `s = "{n}{s}"`, whose first part is no hole of the variable, is made as
        // built
        string Main(string text)
        {
            var ir = Compile(text, Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir.ReplaceLineEndings("\n");
            return Regex.Match(ir, @"^define [^\n]*@kz\.main\([^\n]*\n(.*?)\n\}\n", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        }

        var main = Main("mut s = \"a\"\nn = 42\ns = \"{s}{n}\"\nprint(s)\n");
        Assert.Contains("call void @\"builder.room\"(ptr ", main, StringComparison.Ordinal);
        Assert.Contains("WriteDigits", main, StringComparison.Ordinal);
        Assert.DoesNotContain("TextOfLong", main, StringComparison.Ordinal);
        Assert.Contains("AllocateString", main, StringComparison.Ordinal);
        Assert.Matches(@"(%\S+) = icmp slt i64 %\S+, 0[^\n]*\n\s*br i1 \1, label %append\.check\.\d+, label %append\.built\.\d+", main);
        var alone = Regex.Match(main, @"(%\S+) = getelementptr i8, ptr (%\S+), i64 -16[^\n]*\n\s*(%\S+) = load i64, ptr \1[^\n]*\n\s*(%\S+) = icmp eq i64 \3, 1[^\n]*\n");
        Assert.True(alone.Success, "no test that one value holds the block");
        var same = Regex.Match(main, @"(%\S+) = load %kz\.str, ptr %v\.s\.\d+[^\n]*\n\s*(%\S+) = extractvalue %kz\.str \1, 0[^\n]*\n\s*(%\S+) = icmp eq ptr \2, " + Regex.Escape(alone.Groups[2].Value) + @"[,\n]");
        Assert.True(same.Success, "no test that the variable holds the block");
        Assert.Contains($"= and i1 {alone.Groups[4].Value}, {same.Groups[3].Value},", main, StringComparison.Ordinal);

        var text = Main("mut s = \"a\"\nt = \"b{1}\"\ns = \"{s}{t}\"\nprint(s)\n");
        Assert.Matches(@"= icmp ne ptr %[^,\s]+, %[^,\s]+[,\n]", text);

        var first = Main("mut s = \"a\"\nn = 42\ns = \"{n}{s}\"\nprint(s)\n");
        Assert.DoesNotContain("builder.room", first, StringComparison.Ordinal);
        Assert.Contains("AllocateString", first, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_of_a_builder_shares_its_block()
    {
        // X15: `print(tb)` writes the text the builder holds from its block, taking a count of it as `ToString()` does, with no string allocated for
        // it
        var ir = Compile("mut tb = TextBuilder()\ntb.Append(\"ab\")\nprint(tb)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir.ReplaceLineEndings("\n");
        var main = Regex.Match(ir, @"^define [^\n]*@kz\.main\([^\n]*\n(.*?)\n\}\n", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains("ListString", main, StringComparison.Ordinal);
        Assert.DoesNotContain("AllocateString", main, StringComparison.Ordinal);
    }

    [Fact]
    public void A_builder_copies_a_repeat_into_its_block_and_sets_its_room_through_one_function()
    {
        // X15 (section 12): `Append(value, repeatCount)` and `Insert(index, value, count)` copy the bytes into the
        // builder's block with the standard library's `CopyRepeated`, after a negative count is read by the runtime's
        // `NegativeCount`, before the room is made, with C#'s name of the parameter; `AppendJoin` writes the text the
        // helper of `string.Join` makes; `Capacity` reads the room with `ListRoom`, and its setter and `EnsureCapacity` set
        // it with `BytesRoom`
        var ir = Compile("mut tb = TextBuilder()\nn = 3\ntb.Append('-', n)\ntb.Insert(0, \"ab\", n)\ntb.AppendJoin(\",\", [1, 2])\ntb.Capacity = 32\nprint(tb.EnsureCapacity(8))\nprint(tb.Capacity)\n",
            Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir.ReplaceLineEndings("\n");
        var main = Regex.Match(ir, @"^define [^\n]*@kz\.main\([^\n]*\n(.*?)\n\}\n", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        Assert.Equal(2, Regex.Count(main, "@[^ (]*CopyRepeated[^ (]*\\("));
        Assert.Equal(4, Regex.Count(main, "@[^ (]*NegativeCount[^ (]*\\("));
        Assert.True(main.IndexOf("NegativeCount", StringComparison.Ordinal) < main.IndexOf("@\"builder.room\"", StringComparison.Ordinal), "the count is read after the room is made");
        Assert.Contains("c\"repeatCount\"", ir, StringComparison.Ordinal);
        Assert.Contains("c\"count\"", ir, StringComparison.Ordinal);
        Assert.Contains("c\"capacity\"", ir, StringComparison.Ordinal);
        Assert.Contains("call %kz.str @\"join.", main, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(main, "@[^ (]*BytesRoom[^ (]*\\("));
        Assert.Contains("ListRoom", main, StringComparison.Ordinal);
    }

    [Fact]
    public void The_end_of_a_block_and_the_end_of_an_instance_let_go_of_their_fields_in_their_order()
    {
        // R1: the end of a value lets go of what its fields hold in the order of the fields, as Rust drops a value's fields, a
        // block by the release of its family and an instance by its class's; `Pair` and `Two` let go of their string before their
        // list, `Rev` and `Owt` of their list before their string, so that an order by the kind of a field fails one of them; a
        // derived block lets go of its base's fields first (R1, assumed), so `Tagged` lets go of the string of `Named` before its
        // own list, and so does an instance of a derived class (R1, assumed: read from it), so `Hand` lets go of the
        // string of `Who` before its own list
        const string text = "data Pair(string A, List<int> B, Pair? Next)\nclass Two(string A, List<int> B)\ndata Rev(List<int> B, string A, Rev? Next)\nclass Owt(List<int> B, string A)\ndata Named(string A)\ndata Tagged(List<int> B) : Named\nclass Who(string A)\nclass Hand(List<int> B) : Who\n\np = Pair(\"{1}\", [2], null)\nt = Two(\"{3}\", [4])\nr = Rev([5], \"{6}\", null)\no = Owt([7], \"{8}\")\ng = Tagged(\"{9}\", [10])\nh = Hand(\"{11}\", [12])\nprint(p.B)\nprint(t.B)\nprint(r.B)\nprint(o.B)\nprint(g.B)\nprint(h.B)\n";
        const string release = "call void @\"release.string\"(";
        const string releaseList = "call void @\"release.List<int>\"(";
        var ir = Compile(text, Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir;
        string Body(string name)
        {
            var start = ir.IndexOf($"define internal void @\"{name}\"(", StringComparison.Ordinal);
            Assert.True(start >= 0, $"no {name} in the IR");
            return ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        }

        foreach (var (name, earlier, later) in new[]
        {
            ("drop.block.Pair", release, releaseList), ("drop.class.Two", release, releaseList),
            ("drop.block.Rev", releaseList, release), ("drop.class.Owt", releaseList, release),
            ("drop.class.Hand", release, releaseList),
        })
        {
            var body = Body(name);
            var first = body.IndexOf(earlier, StringComparison.Ordinal);
            var second = body.IndexOf(later, StringComparison.Ordinal);
            Assert.True(first >= 0 && second >= 0, $"{name} lets go of no string or of no list");
            Assert.True(first < second, $"{name} lets go of its fields out of their order");
        }

        // the release of the family `Named` branches on the number the block holds: one arm for `Named`, one for `Tagged`
        var arms = Body("drop.block.Named").Split("\nkind.").Skip(1).ToList();
        Assert.Equal(2, arms.Count);
        Assert.Contains(arms, arm => arm.Contains(release, StringComparison.Ordinal) && !arm.Contains(releaseList, StringComparison.Ordinal));
        var tagged = Assert.Single(arms, arm => arm.Contains(releaseList, StringComparison.Ordinal));
        Assert.True(tagged.Contains(release, StringComparison.Ordinal), "a `Tagged` block lets go of no string of its base");
        Assert.True(tagged.IndexOf(release, StringComparison.Ordinal) < tagged.IndexOf(releaseList, StringComparison.Ordinal), "a `Tagged` block lets go of its own list before its base's string");
    }

    [Fact]
    public void The_drain_finds_the_work_list_that_holds_a_value_by_its_bit_and_reads_no_other()
    {
        // R1, issue K1090: the function that works the lists off read the list of every type in each of its rounds, and the round after the
        // last value too, so that the end of one value cost two reads for each type of the program. A list that holds a value has its bit set
        // in `kz.waiting`, one word for 64 lists, set where the value is put on it; the drain takes the first bit at or after the list it
        // worked off last, or else the first of all, so that the lists are worked off in the order they were, and reads that list alone.
        var declared = string.Concat(Enumerable.Range(0, 130).Select(i => $"class A{i}(int V)\n"));
        var made = string.Concat(Enumerable.Range(0, 130).Select(i => $"print(A{i}({i}).V)\n"));
        var ir = Compile(declared + made, Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir.ReplaceLineEndings("\n");
        var lists = Regex.Count(ir, "^@\"pending\\.[^\n]* = internal thread_local\\(localexec\\) global ptr null$", RegexOptions.Multiline);
        Assert.True(lists >= 130, $"{lists} work lists");
        Assert.Contains($"\n@\"kz.waiting\" = internal thread_local(localexec) global [{(lists + 63) / 64} x i64] zeroinitializer\n", ir, StringComparison.Ordinal);
        var start = ir.IndexOf("define internal void @\"kz.drain\"(", StringComparison.Ordinal);
        Assert.True(start >= 0, "no drain in the IR");
        var drain = ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        var chosen = drain.IndexOf("  switch i64 ", StringComparison.Ordinal);
        Assert.True(chosen >= 0, $"the drain takes no list by its number:\n{drain}");
        Assert.DoesNotContain("@\"pending.", drain[..chosen], StringComparison.Ordinal);
        Assert.Equal(lists, Regex.Count(drain, "= load ptr, ptr @\"pending\\."));
    }

    [Fact]
    public void A_closure_whose_captures_can_hold_a_function_value_goes_on_the_work_list_of_closures_and_no_other_closure_does()
    {
        // R1, section 3, "A long chain": the function that lets go of the environment of a closure whose captures can
        // hold a function value, directly, through a field of a data value, an item of a list or a value of a map, or
        // through a type parameter its instantiation makes a function type, puts it on the work list of closures, which
        // the drain gives back to that function at 4; a closure that captures no function value, the instantiation
        // `Keep<int>` among them, whose closure holds an int alone (the reading), and one whose capture holds one only
        // inside an instance, whose release has a work list of its own (assumed), is let go of as before, with no call of
        // the list
        const string text = "data F(int V, () => int G)\nclass Box(int N, () => int G)\n\n() => int Plain(int x, List<int> xs) => () => x + xs.Count\n() => int Direct(() => int g) => () => g() + 1\n() => int Field(F p) => () => p.V\n() => int Item(List<() => int> fs) => () => fs.Count\n() => int Valued(Map<int, () => int> m) => () => m.Count\n() => int Held(Box b) => () => b.N\n() => T Keep<T>(T x) => () => x\n\nc1 = Plain(1, [2])\nc2 = Direct(() => 3)\nc3 = Field(F(4, () => 5))\nc4 = Item([() => 6])\nmut table = Map<int, () => int>()\ntable[1] = () => 7\nc5 = Valued(table)\nc6 = Held(Box(8, () => 9))\nc7 = Keep(10)\nc8 = Keep<() => int>(() => 11)\nk = c8()\nprint(c1() + c2() + c3() + c4() + c5() + c6() + c7() + k())\n";
        const string enlist = "call void @\"enlist.fn\"(ptr %a0)";
        var compilation = Compile(text, Builder.CheckRuntime(Builder.HostTarget!.Value));
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
        string Drop(string function)
        {
            var match = Regex.Match(ir, $"^define internal void @\"drop\\.[^\"]*\\.{Regex.Escape(function)}\\.lambda\\.[0-9]+\\.[0-9]+\"\\(ptr %a0, i32 %a1\\)[^\\n]*\\n(.*?)\\n\\}}\\n", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(match.Success, $"no function that lets go of the environment of the lambda of `{function}` in the IR");
            return match.Groups[1].Value;
        }

        foreach (var function in new[] { "Direct", "Field", "Item", "Valued", "Keep<() => int>" })
        {
            Assert.True(Drop(function).Contains(enlist, StringComparison.Ordinal), $"the closure of `{function}` takes no work list");
        }

        foreach (var function in new[] { "Plain", "Held", "Keep<int>" })
        {
            Assert.False(Drop(function).Contains(enlist, StringComparison.Ordinal), $"the closure of `{function}` takes the work list");
        }

        // one list for every such closure: its global, and the drain's call of the function the environment holds, at 4
        Assert.Single(Regex.Matches(ir, "^@\"pending\\.fn\" = internal thread_local\\(localexec\\) global ptr null$", RegexOptions.Multiline));
        var drain = Regex.Match(ir, "^define internal void @\"drop\\.fn\"\\(ptr %a0\\)[^\\n]*\\n(.*?)\\n\\}\\n", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(drain.Success, "no function that ends an environment the work list of closures gives");
        Assert.Matches("call void %[0-9a-z.]+\\(ptr %a0, i32 4\\)", drain.Groups[1].Value);
        Assert.Contains("call void @\"drop.fn\"(ptr ", ir, StringComparison.Ordinal);
    }

    [Fact]
    public void The_lookup_of_a_map_hands_its_probe_past_the_bound_to_a_helper_out_of_line()
    {
        // the lookup is small enough for the optimiser to inline at every read, write and `Remove`, as before the bound of a lookup:
        // the test of the bound's rehash, the rehash, the second hash and the probe again with no bound stay in a helper it never
        // inlines, which it hands the block, the key and its hash alone and whose result it returns, and the lookup does not call itself
        var ir = Compile("mut m = Map<int, int>()\nm[1] = 2\nprint(m[1] ?? 0)\n", Builder.CheckRuntime(Builder.HostTarget!.Value)).Program!.Ir;
        string Body(string name)
        {
            var start = ir.IndexOf($"define internal ptr @\"{name}\"(", StringComparison.Ordinal);
            Assert.True(start >= 0, $"no {name} in the IR");
            return ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
        }

        var find = Body("find.Map<int, int>");
        var call = find.IndexOf("call ptr @\"far.Map<int, int>\"(ptr %a0, i32 %a1, i64 %a2)", StringComparison.Ordinal);
        Assert.True(call >= 0, "the lookup hands no probe past the bound on");
        Assert.StartsWith("ret ptr %", find[(find.IndexOf('\n', call) + 1)..].TrimStart(), StringComparison.Ordinal);
        Assert.DoesNotContain("call ptr @\"find.Map<int, int>\"", find, StringComparison.Ordinal);
        Assert.DoesNotContain("MapLongLookup", find, StringComparison.Ordinal);
        Assert.DoesNotContain("MapHash", find, StringComparison.Ordinal);
        var far = Body("far.Map<int, int>");
        Assert.StartsWith("define internal ptr @\"far.Map<int, int>\"(ptr %a0, i32 %a1, i64 %a2)", far, StringComparison.Ordinal);
        Assert.Contains(" noinline cold ", far.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains("MapLongLookup", far, StringComparison.Ordinal);
        Assert.Contains("call void @\"rehash.Map<int, int>\"(ptr %a0)", far, StringComparison.Ordinal);
        Assert.Contains("call ptr @\"find.Map<int, int>\"(ptr %a0, i32 %a1, i64 ", far, StringComparison.Ordinal);
        Assert.DoesNotContain("call ptr @\"far.Map<int, int>\"", far, StringComparison.Ordinal);
    }

    [Fact]
    public void A_construct_of_the_runtime_the_emitter_does_not_lay_out_is_the_compilers_defect_and_names_its_file()
    {
        var target = Builder.HostTarget!.Value;
        var path = $"runtime/{Runtime.Directory(target)}/";
        var files = Runtime.Files.Select(f => f.Path.StartsWith(path, StringComparison.Ordinal)
            ? new RuntimeFile(f.Path, Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(f.Bytes).Replace("pub void Start(int count, byte* values) {", "pub void Start(int count, byte* values) {\n    mut xs = [1]\n    xs.SortBy((mut int x) => x)", StringComparison.Ordinal)))
            : f).ToList();
        var errors = new List<string>();
        var runtime = Runtime.Check(files, target, errors);
        Assert.Empty(errors);
        var e = Assert.Throws<InvalidOperationException>(() => Compile("print(1)\n", runtime));
        Assert.StartsWith($"{path}{Runtime.Directory(target)}.kz:", e.Message, StringComparison.Ordinal);
        Assert.Contains("(M7)", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_enum_value_is_stored_in_the_smallest_integer_that_holds_it_and_read_by_its_sign()
    {
        // section 4, an assumption there: as Rust stores an enum without fields, signed where a number is negative
        const string Program = "enum Few { A, B }\nenum Signed { Low = -1, High = 5 }\nenum Unsigned { High = 200, Low = 1 }\nenum Middle { A = 300 }\nenum Wide { A = 70000 }\n\n"
            + "bool Above(Unsigned x, Unsigned y) {\n    return x > y\n}\n\nbool Below(Signed x, Signed y) {\n    return x < y\n}\n\n"
            + "print(Few.B)\nprint(Signed.High)\nprint(Signed.Low.Number)\nprint(Unsigned.Low)\nprint(Unsigned.High.Number)\nprint(Above(Unsigned.High, Unsigned.Low))\n"
            + "print(Below(Signed.Low, Signed.High))\nprint(Middle.A)\nprint(Wide.A)\nprint(Wide.A.Number)";
        var program = Emit(Program);
        foreach (var (name, ir) in (List<(string, string)>)[("Few", "i8"), ("Signed", "i8"), ("Unsigned", "i8"), ("Middle", "i16"), ("Wide", "i32")])
        {
            Assert.Contains($"@\"text.{name}\"({ir} %a0)", program.Ir, StringComparison.Ordinal);
        }

        Ran(Toolchain.Run(toolchain.Build(program, "enum-layout")), 0, ["B", "High", "-1", "Low", "200", "true", "true", "A", "A", "70000"], string.Empty);
    }

    [Fact]
    public void A_set_of_flags_is_an_int_of_its_bits_with_its_names_as_its_text()
    {
        // D19: a set is stored in an `int`, the bits of its names, whose `Number` it is; `From` gives the set of a number with no other
        // bit and `Invalid` otherwise, a negative number among them; D17: `~` of a set that is not a constant keeps the type's bits alone;
        // A13: the names in the order of their declaration, whatever their bits, and `None` for the empty set, in a hole too
        const string Program = "flags Access { Read, Write, Run }\nflags Mode { Read = 4, Write = 2, Exec = 1 }\n\n"
            + "Access Flip(Access a) => ~a\n\nstring Show(Access a) => \"[{a}]\"\n\n"
            + "void Look(int n) {\n    match Access.From(n) {\n        Access a => print(a)\n        Invalid => print(\"invalid\")\n    }\n}\n\n"
            + "Look(0)\nLook(6)\nLook(8)\nLook(-1)\nprint(Flip(Access.Read))\nprint(Flip(Access.Read).Number)\nprint(Flip(Access.None))\n"
            + "print(Mode.Exec | Mode.Read)\nprint((Mode.Exec | Mode.Read).Number)\nprint(Show(Access.Run | Access.Read))\nprint(Access.Read.Has(Access.None))\n"
            + "mut q = Access.None\nq = q | Access.Write\nprint(q)\nprint(q.Has(Access.Write | Access.Run))\nprint(~Access.Write)";
        var program = Emit(Program);
        Assert.Contains("@\"text.Access\"(i32 %a0)", program.Ir, StringComparison.Ordinal);
        Ran(Toolchain.Run(toolchain.Build(program, "flags-layout")), 0,
            ["None", "Write | Run", "invalid", "invalid", "Write | Run", "6", "Read | Write | Run", "Read | Exec", "5", "[Read | Run]", "true", "Write", "false", "Read | Run"], string.Empty);
    }

    [Fact]
    public void Two_sets_of_flags_are_equal_by_their_names_and_a_set_is_a_key_by_them()
    {
        // D13 (section 4): `==` compares the bits of two sets, written in any order; a list finds a set by them, a map hashes a set by
        // them, and a `data` value compares and hashes a field of a set as the set compares
        const string Program = "flags Access { Read, Write, Run }\ndata Grant(string Who, Access Can)\n\n"
            + "a = Access.Read | Access.Write\nb = Access.Write | Access.Read\nprint(a == b)\nprint(a != b)\nprint(a == Access.Read)\n"
            + "print([Access.Run, b].IndexOf(a))\nmut names = Map<Access, string>()\nnames[a] = \"rw\"\nprint(names[b] ?? \"none\")\nprint(names[Access.Run] ?? \"none\")\n"
            + "print(Grant(\"x\", a) == Grant(\"x\", b))\nprint(Grant(\"x\", a) == Grant(\"x\", Access.Run))\n"
            + "mut grants = Map<Grant, int>()\ngrants[Grant(\"x\", a)] = 1\nprint(grants[Grant(\"x\", b)] ?? 0)\nprint(grants[Grant(\"x\", Access.Run)] ?? 0)";
        Ran(Toolchain.Run(toolchain.Build(Emit(Program), "flags-equal")), 0, ["true", "false", "false", "1", "rw", "none", "true", "false", "1", "0"], string.Empty);
    }

    [Fact]
    public void A_nullable_value_is_a_union_and_the_address_of_one_known_not_null_is_the_address_of_its_value()
    {
        // N1 with section 5, a reading of this directory: the tag beside the room of a `long`; N3, R10: where the checker reads a nullable
        // variable as the type it makes nullable, `&` gives the place of that value in the variable's room, so that a write through it
        // writes the variable's value
        var program = Emit("mut long? n = 5\nraw {\n    long* p = &n\n    *p = 7\n}\nprint(n)\n", "raw");
        Assert.Contains("alloca { i8, [1 x i64] }", program.Ir, StringComparison.Ordinal);
        Ran(Toolchain.Run(toolchain.Build(program, "null-address")), 0, ["7"], string.Empty);
    }

    [Fact]
    public void A_class_of_a_type_whose_name_holds_a_quote_builds_through_an_interface_a_weak_field_and_a_generic_function()
    {
        // R17, T19: the type `extern "C" () => int` as a type argument stands in the names of the class's block, its table, its helpers and
        // the default values of its fields, and a name of the IR holds no quote as it is (the round of pull request K1141, issue 39)
        const string text = """
            extern "C" int Three() => 3

            interface Counted {
                int Count()
            }

            class Box<T>(T value) : Counted {
                pub T Value = value
                pub mut int N = 5
                pub mut weak Box<T>? Other = null

                pub int Count() => N
            }

            int Of<T>(Box<T> x) => x.Count() + 1

            mut b = Box<extern "C" () => int>(Three)
            b.Other = b
            Counted n = b
            print("{n.Count()} {Of(b)} {b.Other?.N ?? 0}")
            raw { print(b.Value()) }
            """;
        Ran(Toolchain.Run(toolchain.Build(Emit(text, "raw", "native"), "quoted-type-argument")), 0, ["5 6 5", "3"], string.Empty);
    }

    [Fact]
    public void A_pointer_to_a_data_value_reads_and_writes_the_value_in_its_place()
    {
        // R10, D1: a `data` value that holds no counted reference is a pointee, so its address is a value the emitter lays out, and a cast
        // of it reaches the value's bytes, as the runtime builds an error line in one on the stack (issue K765); the checker refuses one
        // that holds a counted reference (`counted-pointee`)
        const string text = "data Block(long A, long B)\ndata Pair(Block First, Block Second)\n\nmut p = Pair(Block(1, 2), Block(3, 4))\nPair* q = &p\nraw {\n    long* words = Ptr<long>(q)\n    words[2] = 7\n"
            + "    print((*q).Second.A)\n    print((*q).Second.B)\n    *q = Pair(Block(5, 6), (*q).Second)\n}\nprint(p.First.B)\nprint(p.Second.A)\n";
        Ran(Toolchain.Run(toolchain.Build(Emit(text, "raw"), "data-pointer")), 0, ["7", "4", "6", "7"], string.Empty);

        // a field written through a pointer, one of a value inside it among them, is written in its place, and the pointer is read first
        const string written = "data In(int A, long B)\ndata Out(int N, In I)\n\nOut* Said(Out* p) {\n    print(\"at\")\n    return p\n}\n\nint Five() {\n    print(\"five\")\n    return 5\n}\n\n"
            + "mut a = Out(1, In(2, 3))\nmut xs = [a, a]\nraw {\n    (*Said(&a)).N = Five()\n    (*&a).I.B = 6\n    p = xs.Pointer\n    p[1].I.B = 7\n    (p[0]).N = 8\n}\n(a).I = In(9, a.I.B)\nprint(a)\nprint(xs)\n";
        Ran(Toolchain.Run(toolchain.Build(Emit(written, "raw"), "data-pointer-fields")), 0,
            ["at", "five", "Out { N = 5, I = In { A = 9, B = 6 } }", "[Out { N = 8, I = In { A = 2, B = 3 } }, Out { N = 1, I = In { A = 2, B = 7 } }]"], string.Empty);

        // the distance of two pointers counts values, of the size each is laid out in; a type that points to itself is a pointee too
        const string apart = "data Cell(byte A, int B, short C)\ndata Node(int V, Node* Next)\n\nmut cells = [Cell(1, 2, 3), Cell(4, 5, 6)]\nmut last = Node(7, null)\nfirst = Node(8, &last)\nraw {\n    Cell* c = cells.Pointer\n"
            + "    print(c + 2 - c)\n    print(long(c + 2) - long(c))\n    print(c[1].B)\n    print((*first.Next).V)\n}\n";
        Ran(Toolchain.Run(toolchain.Build(Emit(apart, "raw"), "data-pointer-distance")), 0, ["2", "24", "5", "7"], string.Empty);

        // a value that takes no byte leaves nothing to count a distance by, so no pointer to one is laid out, of a type without fields and
        // of one whose fields have none; with a field of one byte it builds
        foreach (var (fields, built) in new[] { ("data Mark", false), ("data Part\ndata Mark(Part P)", false), ("data Mark(byte B)", true) })
        {
            var marks = Builder.Compile(SourceText.FromString("program.kz", $"{fields}\n\nvoid F(Mark* p) {{\n    print(p == null)\n}}\n\nF(null)\n"), ["raw"], toolchain.Runtime, testBuild: true);
            Assert.Equal(built, marks.Program is not null);
        }

        // a value of a type with a derived one is a counted block, which no pointer reads uncounted: no program comes of the address
        // of one or of a value that holds one, whichever of the checker and the emitter says so; without the derived type it builds
        const string plain = "data Shape(int A)\ndata Held(Shape S)\n\nmut h = Held(Shape(1))\nHeld* p = &h\nprint(p == null)\n";
        Assert.NotNull(Builder.Compile(SourceText.FromString("program.kz", plain), ["raw"], toolchain.Runtime, testBuild: true).Program);
        Assert.Null(Builder.Compile(SourceText.FromString("program.kz", plain + "\ndata Round(int B) : Shape\n"), ["raw"], toolchain.Runtime, testBuild: true).Program);
    }

    [Fact]
    public void A_nullable_list_or_block_is_its_address_alone_with_a_null_no_value_of_it_has()
    {
        // section 4: a `List<int>?` and a node's `Next` take 8 bytes, a block's `null` is the address 0 and a list's the address 1,
        // since a list without items is the address 0; the `long?` beside them keeps its tag
        const string Program = "data Node(int Value, Node? Next)\n\nList<int>? Items(int n) {\n    if n < 0 {\n        return null\n    }\n    mut xs = List<int>()\n"
            + "    for i in 0..<n {\n        xs.Add(i)\n    }\n    return xs\n}\n\nint Length(Node? node) {\n    mut Node? at = node\n    mut count = 0\n"
            + "    while at != null {\n        count = count + 1\n        at = at.Next\n    }\n    return count\n}\n\n"
            + "print(Items(0))\nprint(Items(-1))\nprint(Items(2))\nprint(Items(0) == null)\nprint(Items(-1)?[0])\nprint(Length(Node(1, Node(2, null))))\nprint(Length(null))\n"
            + "mut long? wide = 5\nprint(wide)\n";
        var program = Emit(Program);
        Assert.Contains("icmp eq ptr", program.Ir, StringComparison.Ordinal);
        Assert.Contains("inttoptr (i64 1 to ptr)", program.Ir, StringComparison.Ordinal);
        Assert.Contains("type { i64, i32, i32, ptr }", program.Ir, StringComparison.Ordinal); // the node's block: its count, its type's number, `Value` and `Next`
        Assert.Contains("alloca { i8, [1 x i64] }", program.Ir, StringComparison.Ordinal);
        Ran(Toolchain.Run(toolchain.Build(program, "null-niche")), 0, ["[]", "null", "[0, 1]", "false", "null", "2", "0", "5"], string.Empty);
    }

    [Fact]
    public void A_class_nothing_derives_from_is_the_one_word_of_its_address_and_a_base_class_adds_the_table_of_the_instance()
    {
        // K6, in the layout that is the faster one: a reference whose class has derived classes is the address of the instance's block and
        // the table of its class, as Rust lays out `Rc<dyn Trait>`, its `null` the pair of the address 0 (N1, as Rust's
        // `Option<Rc<dyn Trait>>`) and its `weak` the same two words (R3); a class nothing derives from, a derived one among them, stays
        // the one word of its address, so that a class with no derived class never pays for the table, and no block holds a table
        const string Program = """
            class Base(int N) {
                pub virtual int Get() => N
            }

            class Mid(int M) : Base {
                pub override int Get() => M
            }

            class Leaf(int K)
            class Holder(weak Leaf? A, weak Base? B, Leaf? C, Base? D)

            int Leaves(Leaf x, Leaf? y) {
                if y == null {
                    return x.K
                }

                return x.K + y.K
            }

            int Bases(Base x, Base? y) {
                if y == null {
                    return x.Get()
                }

                return x.Get() + y.Get()
            }

            int Mids(Mid x) => x.Get()

            l = Leaf(1)
            m = Mid(2, 3)
            h = Holder(l, m, null, null)
            print(Leaves(l, null))
            print(Leaves(l, Leaf(4)))
            print(Bases(m, null))
            print(Bases(Base(5), m))
            print(Mids(m))
            print(h.D == null)
            """;
        var program = Emit(Program);
        string Parameters(string name) =>
            Regex.Match(program.Ir, $@"^define [^@\n]*@""[^""]*\.{name}\.[0-9]+""\(([^)]*)\)", RegexOptions.Multiline).Groups[1].Value;
        Assert.Equal("ptr %p0, ptr %p1", Parameters("Leaves"));
        Assert.Equal("%kz.obj %p0, %kz.obj %p1", Parameters("Bases"));
        Assert.Equal("ptr %p0", Parameters("Mids"));
        Assert.Contains("%kz.obj = type { ptr, ptr }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("%\"c.Holder\" = type { i64, ptr, %kz.obj, ptr, %kz.obj }", program.Ir, StringComparison.Ordinal); // no `weak Holder?`, so its one count (issue K901)
        Assert.Contains("%\"c.Mid\" = type { i64, i64, i32, i32 }", program.Ir, StringComparison.Ordinal); // the counts, the base's `N`, then `M`
        Ran(Toolchain.Run(toolchain.Build(program, "class-layout")), 0, ["1", "5", "3", "8", "3", "true"], string.Empty);
    }

    [Fact]
    public void The_block_of_an_instance_holds_a_weak_count_only_where_a_weak_reference_can_point_at_its_class()
    {
        // section 3: `Plain`, which no `weak` names, holds its one count; `Kid`, which one names, two, and so do its base, whose
        // fields stand at one place in both blocks (K6), and the class beside it; `Box<int>` two, since a `weak` names
        // `Box<string>`, an instance of the same class (T19); and the table of a class without the count holds null in the slot of
        // its weak release
        const string Program = """
            class Plain(int N)

            class Top(int N) {
                pub virtual int Get() => N
            }

            class Kid(int M) : Top {
                pub override int Get() => M
            }

            class Beside(int K) : Top {
                pub override int Get() => K
            }

            class Root(int N) {
                pub virtual int Get() => N
            }

            class Leaf(int M) : Root {
                pub override int Get() => N + M
            }

            class Box<T>(T value) {
                pub T Value() => value
            }

            class Seen(weak Kid? K, weak Box<string>? B)

            int Read(Top t) => t.Get() + t.N

            int ReadRoot(Root r) => r.Get() + r.N

            k = Kid(1, 2)
            s = Seen(k, Box("gone"))
            print(Read(k) + Read(Beside(3, 4)) + Read(Top(5)))
            print(ReadRoot(Leaf(6, 7)) + ReadRoot(Root(8)))
            print(s.K?.M ?? 0)
            print(s.B == null)
            print(Box(9).Value() + Plain(10).N)
            """;
        var program = Emit(Program);
        Assert.Contains("%\"c.Plain\" = type { i64, i32 }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("%\"c.Top\" = type { i64, i64, i32 }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("%\"c.Kid\" = type { i64, i64, i32, i32 }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("%\"c.Beside\" = type { i64, i64, i32, i32 }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("%\"c.Leaf\" = type { i64, i32, i32 }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("%\"c.Box<int>\" = type { i64, i64, i32 }", program.Ir, StringComparison.Ordinal);
        Assert.Matches(@"@""table\.Leaf"" = internal constant \[[0-9]+ x ptr\] \[ptr @[^,]+, ptr null,", program.Ir);
        Assert.Matches(@"@""table\.Kid"" = internal constant \[[0-9]+ x ptr\] \[ptr @[^,]+, ptr @", program.Ir);
        Ran(Toolchain.Run(toolchain.Build(program, "weak-count-layout")), 0, ["20", "35", "2", "true", "19"], string.Empty);
    }

    [Fact]
    public void An_instance_without_a_weak_count_is_made_copied_moved_and_ended_with_no_read_of_one()
    {
        // section 3, issue K901: the second word of `One`'s block is its first field, which no construction, copy (U12), walk of a `move` (Z5)
        // or end reads or writes as a count; `Two`, which a `weak` names, has its weak count there in each of them, so that the search finds one
        const string Program = """
            class One(mut int N, mut int M)
            class Two(mut int N, mut int M)
            class Seen(weak Two? T)

            int SumOne(One o) {
                o.N = o.N + 1
                return o.N + o.M
            }

            int SumTwo(Two t) {
                t.N = t.N + 1
                return t.N + t.M
            }

            one = One(1, 2)
            two = Two(3, 4)
            print(Seen(two).T == null)
            print(SumOne(copy one) + SumTwo(copy two))
            parallel {
                a = SumOne(move one)
                b = SumTwo(move two)
            }
            print(a + b)
            """;
        var program = Emit(Program);
        // the functions that write or read the second word of the class's block as a count; an instruction of the program's own code ends in its line
        List<string> Reads(string name) => program.Ir.ReplaceLineEndings("\n").Split("\ndefine ").Where(f => Regex.IsMatch(f, $@"= getelementptr %""c\.{name}"", ptr [^,]+, i32 0, i32 1(, !dbg !\d+)?\n  (store i64 1,|%\S+ = load i64,)"))
            .Select(f => Regex.Match(f, @"@""?([^""(]+)").Groups[1].Value).ToList();
        Assert.Contains("@\"adopt.fill.class.", program.Ir, StringComparison.Ordinal);
        Assert.Contains("@\"copy.class.One\"", program.Ir, StringComparison.Ordinal);
        Assert.Equal([], Reads("One"));
        // the control: made in the top-level code, copied, walked and ended, each found in its own function, beside the weak release of `Seen.T`
        Assert.Equal(["adopt.into.Two", "copy.class.Two", "drop.class.Two", "kz.main", "release.weak.Two"], Reads("Two").Order(StringComparer.Ordinal));
        Ran(Toolchain.Run(toolchain.Build(program, "weak-count-crossing")), 0, ["false", "12", "12"], string.Empty);
    }

    [Fact]
    public void A_call_through_a_limit_is_direct_in_a_copy_that_binds_a_class_and_through_the_table_in_one_that_binds_the_interface()
    {
        // T19: in `AreaOf<Square>` the call is `Square`'s `Area`, as a call on a `Square` runs it, with no table read; in `AreaOf<Shape>`
        // it loads the slot of `Area` from the instance's table for `Shape` (K6)
        var program = Compile(
            "interface Shape {\n    int Area()\n}\n\nclass Square(int Side) : Shape {\n    pub int Area() => Side * Side\n}\n\nint AreaOf<T: Shape>(T item) => item.Area()\n\nShape s = Square(2)\nprint(AreaOf(Square(3)) + AreaOf(s))\n",
            Builder.CheckRuntime(Builder.HostTarget!.Value)).Program;
        Assert.True(program is not null, "no program");
        string Body(string copy)
        {
            var lines = program.Ir.ReplaceLineEndings("\n").Split('\n'); // the module's lines end as the system's do
            var start = Array.FindIndex(lines, l => l.StartsWith("define ", StringComparison.Ordinal) && l.Contains($".AreaOf<{copy}>.", StringComparison.Ordinal));
            Assert.True(start >= 0, $"no copy `AreaOf<{copy}>` in the IR");
            return string.Join("\n", lines.Skip(start).TakeWhile(l => l != "}"));
        }

        var direct = Body("Square");
        Assert.Contains(".Square.Area.", direct, StringComparison.Ordinal);
        Assert.DoesNotContain("extractvalue %kz.obj", direct, StringComparison.Ordinal);
        var through = Body("Shape");
        Assert.DoesNotContain(".Square.Area.", through, StringComparison.Ordinal);
        Assert.Contains("extractvalue %kz.obj", through, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_of_an_interface_is_the_address_and_the_table_its_class_has_for_the_interface()
    {
        // K6, as Rust lays out `Rc<dyn Trait>`: a value of an interface is the address of the instance's block and its class's table for
        // the interface, whose words are the class's release, its weak release, its equality and its hash (null where no `==` and no key
        // reads them), the class's own table (null for a class with no base and no derived class), and a slot for each method of the
        // interface in its order, so `Dot`'s table for `Shape` is 7 words; its `null` is the pair of the address 0 (N1); a class with no
        // base and no derived class, as `Dot`, has that table alone, and its own references stay the one word of the address
        const string Program = """
            interface Shape {
                int Area()
                int Twice(int k)
            }

            class Dot(int R) : Shape {
                pub int Area() => R
                pub int Twice(int k) => R * k
            }

            class Holder(Shape S, Shape? T)

            int Both(Shape x, Shape? y) {
                if y == null {
                    return x.Area()
                }

                return x.Area() + y.Twice(2)
            }

            int Own(Dot d) => d.R

            h = Holder(Dot(1), null)
            print(Both(h.S, h.T))
            print(Both(Dot(2), Dot(3)))
            print(Own(Dot(4)))
            """;
        var program = Emit(Program);
        string Parameters(string name) =>
            Regex.Match(program.Ir, $@"^define [^@\n]*@""[^""]*\.{name}\.[0-9]+""\(([^)]*)\)", RegexOptions.Multiline).Groups[1].Value;
        Assert.Equal("%kz.obj %p0, %kz.obj %p1", Parameters("Both"));
        Assert.Equal("ptr %p0", Parameters("Own"));
        Assert.Contains("%\"c.Holder\" = type { i64, %kz.obj, %kz.obj }", program.Ir, StringComparison.Ordinal);
        Assert.Contains("@\"table.Dot.Shape\" = internal constant [8 x ptr] [", program.Ir, StringComparison.Ordinal);
        Assert.DoesNotContain("@\"table.Dot\" =", program.Ir, StringComparison.Ordinal);
        Ran(Toolchain.Run(toolchain.Build(program, "interface-layout")), 0, ["1", "8", "4"], string.Empty);
    }

    [Theory]
    [InlineData("(move Cart) => void g = (Cart c) => print(c.Items)\ng(move Cart(4))\n")]
    [InlineData("((move Cart) => void)? g = (Cart c) => print(c.Items)\nif g != null {\n    g(move Cart(4))\n}\n")]
    public void A_function_value_whose_parameter_is_not_written_move_given_for_a_type_that_writes_it_is_not_supported_through_a_nullable_too(string text)
    {
        // U12: a lambda whose parameter's type is written without `move` fits a type that writes it, which the build does
        // not wrap, so that the callee would borrow what its caller hands over; a nullable function type reaches the refusal through its
        // case, as the plain one does
        var refused = Compile("class Cart(mut int Items)\n\n" + text, toolchain.Runtime);
        Assert.Null(refused.Program);
        var d = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 3), (d.Kind, d.Line));
    }

    /// <summary>The lines of a program's IR that hold an atomic instruction of the program's own, which the values given mark.</summary>
    private static List<string> AtomicLines(EmittedProgram program) =>
        Regex.Match(program.Ir.ReplaceLineEndings("\n"), @"^define [^\n]*@kz\.main\([^\n]*\n(.*?)\n\}\n", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value
            .Split('\n').Where(l => Regex.IsMatch(l, @"\b(load atomic|store atomic|atomicrmw|cmpxchg|fence) .*\b7000\d\b|^\s*fence ")).ToList();

    [Fact]
    public void An_atomic_member_with_its_order_written_is_one_llvm_instruction_of_that_order_aligned_to_its_word()
    {
        // R19 (section 6): Rust's lowering, `Relaxed` LLVM's `monotonic`; the values 70001 to 70009 mark the program's own
        // instructions among the runtime's, which are read in the program's `main`, where its fence stands apart from the runtime's of
        // the worker threads (U35)
        const string text = "mut long w = 5\nmut int i = 1\nmut bool b = false\nmut long* slot = &w\na = AtomicLong.FromPtr(&w)\nn = AtomicInt.FromPtr(&i)\n"
            + "c = AtomicBool.FromPtr(&b)\np = AtomicPtr<long>.FromPtr(&slot)\nraw {\n"
            + "    a.Store(70001, MemoryOrder.Release)\n    print(a.Swap(70002, MemoryOrder.AcqRel))\n    print(a.FetchAdd(70003, MemoryOrder.Acquire))\n"
            + "    print(a.FetchSub(70004, MemoryOrder.SeqCst))\n    print(n.FetchAnd(70005, MemoryOrder.Relaxed))\n    print(long(p.FetchOr(70006, MemoryOrder.Relaxed)) - long(&w))\n"
            + "    print(a.FetchXor(70007, MemoryOrder.Relaxed))\n"
            + "    match a.CompareExchangeWeak(70008, 70009, MemoryOrder.AcqRel, MemoryOrder.Acquire) {\n        long found => print(found)\n        NotExchanged<long> missed => print(missed.Value)\n    }\n"
            + "    print(c.Swap(true, MemoryOrder.SeqCst))\n    print(a.Load(MemoryOrder.Relaxed))\n    Fence(MemoryOrder.Acquire)\n}\n";
        var program = Emit(text, "raw");
        var lines = AtomicLines(program);
        var shown = string.Join("\n", lines);
        string[] expected =
        [
            @"store atomic i64 70001, ptr %[\w.]+ release, align 8",
            @"atomicrmw xchg ptr %[\w.]+, i64 70002 acq_rel, align 8",
            @"atomicrmw add ptr %[\w.]+, i64 70003 acquire, align 8",
            @"atomicrmw sub ptr %[\w.]+, i64 70004 seq_cst, align 8",
            @"atomicrmw and ptr %[\w.]+, i32 70005 monotonic, align 4",
            @"atomicrmw or ptr %[\w.]+, i64 70006 monotonic, align 8", // an `AtomicPtr`'s bits on the address as an `i64`
            @"atomicrmw xor ptr %[\w.]+, i64 70007 monotonic, align 8",
            @"cmpxchg weak ptr %[\w.]+, i64 70008, i64 70009 acq_rel acquire, align 8",
            @"^\s*fence acquire",
        ];
        Assert.True(lines.Count == expected.Length, shown);
        for (var k = 0; k < expected.Length; k++)
        {
            Assert.Matches(expected[k], lines[k]);
        }

        Assert.Matches(@"atomicrmw xchg ptr %[\w.]+, i8 %[\w.]+ seq_cst, align 1", program.Ir); // a `bool`'s word is a byte
        Assert.Matches(@"load atomic i64, ptr %[\w.]+ monotonic, align 8", program.Ir);
        Assert.Matches(@"inttoptr i64 %[\w.]+ to ptr", program.Ir);
        Ran(Toolchain.Run(toolchain.Build(program, "atomic-orders")), 0, ["70001", "70002", "140005", "1", "0", "70001", "6", "false", "6"], string.Empty);
    }

    [Fact]
    public void An_atomic_order_held_in_a_value_is_chosen_when_the_call_runs_and_one_rust_refuses_raises_at_the_call()
    {
        // R19: a `switch` over the five values of `MemoryOrder`, as Rust's `match` on the order: each order a load takes goes to its
        // instruction, and `Release` and `AcqRel`, which a load does not take, raise `invalid-ordering-at-run-time` at the call's line
        const string text = "long Read(AtomicLong a, MemoryOrder order) {\n    mut long v = 0\n    raw {\n        v = a.Load(order)\n    }\n\n    return v\n}\n\n"
            + "mut long w = 70001\nview = AtomicLong.FromPtr(&w)\nprint(Read(view, MemoryOrder.Relaxed))\nprint(Read(view, MemoryOrder.Acquire))\nprint(Read(view, MemoryOrder.SeqCst))\nprint(Read(view, MemoryOrder.AcqRel))\n";
        var program = Emit(text, "raw");
        foreach (var order in new[] { "monotonic", "acquire", "seq_cst" })
        {
            Assert.Matches($@"load atomic i64, ptr %[\w.]+ {order}, align 8", program.Ir);
        }

        Assert.Matches(@"switch i8 %[\w.]+, label %[\w.]+ \[ i8 0, label %[\w.]+ i8 1, label %[\w.]+ i8 2, label %[\w.]+ i8 3, label %[\w.]+ i8 4, label %[\w.]+ \]", program.Ir);
        Ran(Toolchain.Run(toolchain.Build(program, "atomic-order-chosen")), 1, ["70001", "70001", "70001"], "error: invalid-ordering-at-run-time at program.kz:4\n");
    }

    [Fact]
    public void The_reply_and_the_state_word_are_taken_and_set_by_atomic_operations_of_their_protocols_orders()
    {
        // U12, U17, R19: the call stores its reply's waiter (`ReplyWaiter`) before `Enqueue` queues its message; the message's function
        // takes the reply off the message after the method returned by one swap (`ReplyTaken`), as the crash's unhook does, so that one
        // of them owns it, as tokio's `oneshot` decides by one word (not checked at source); the owner reads the waiter, then stores the
        // reply's word with release, then wakes (`Replied`, `Unanswered`), the waiter loads it with acquire (`ReplyState`), which the
        // waits, the readiness, the take and the crash call (`Answer`, its loop in the top-level code in `RootLoop`, its loop in an activation and its
        // kind, `Ready`, `RunTake`, `Fall`), as the crash and the end take a reply by the swap (`Fall`, the end's `Drained`); a wake sets QUEUED by
        // one `or` (`Wake`), a take, a hold's end, a constructor's end and a restart's hold change the state word by one compare-exchange
        // (`Exchanged`) after a load with acquire, the restart's hold loading it with acquire again while a take holds the actor
        // (`HeldAlone`); the orders are Rust's for each, which a thread of their own needs and one thread does not show
        const string text = "actor Counter {\n    mut long count = 0\n\n    pub void Add(long n) {\n        count = count + n\n    }\n\n    pub long Get() => count\n}\n\n"
            + "c = spawn Counter()\nsend c.Add(2)\nprint(c.Get())\n";
        var program = Emit(text);
        var ir = program.Ir.ReplaceLineEndings("\n");
        string Body(string name)
        {
            var defined = Regex.Match(ir, $@"^define [^\n]*@{name}\([^\n]*\n(.*?)\n\}}\n", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(defined.Success, $"no function {name}");
            return defined.Groups[1].Value;
        }

        string Runtime(string name) => Body($@"""rt\.common\.{name}\.[0-9]+""");
        void InOrder(string body, params string[] patterns)
        {
            var at = 0;
            foreach (var pattern in patterns)
            {
                var found = new Regex(pattern).Match(body, at);
                Assert.True(found.Success, $"no `{pattern}` after the place {at} of:\n{body}");
                at = found.Index + found.Length;
            }
        }

        InOrder(Body(@"kz\.main"), @"store i32 0, ptr %v\.reply\.\d+", @"call void @""rt\.common\.ReplyWaiter\.\d+""\(ptr %v\.reply\.\d+\)",
            @"store ptr %v\.reply\.\d+, ptr %t\d+", @"call void @""rt\.common\.Enqueue\.\d+""", @"call void @""rt\.common\.Wait\.\d+""");
        Assert.Contains("getelementptr { i32, ptr, i64, ptr, ptr, i64, ptr, i64, i64, ptr, ptr, i64 }, ptr %v.reply.", ir, StringComparison.Ordinal); // U36, U43, U22: the deadline, the timers' links, the time of a crash or an end and the call's place, and U60: the callee, before the heap
        InOrder(Body(@"""message\.Counter\.Get\.\d+"""), @"call i64 @""f\.Counter\.Get\.\d+""", @"call ptr @""rt\.common\.ReplyTaken\.\d+""\(ptr %a1\)",
            @"call void @""rt\.common\.Replied\.\d+""");
        InOrder(Runtime("ReplyTaken"), @"atomicrmw xchg ptr %t\d+, ptr null acq_rel, align 8");
        InOrder(Runtime("ReplyState"), @"load atomic i32, ptr %t\d+ acquire, align 4");
        InOrder(Runtime("Replied"), @"store ptr %t\d+, ptr %v\.waiter\.\d+", @"store atomic i32 1, ptr %t\d+ release, align 4", @"call void @""rt\.common\.Wake\.\d+""");
        InOrder(Runtime("Unanswered"), @"store ptr %t\d+, ptr %v\.waiter\.\d+", @"store atomic i32 %t\d+, ptr %t\d+ release, align 4", @"call void @""rt\.common\.Wake\.\d+""");
        InOrder(Runtime("Wake"), @"atomicrmw or ptr %t\d+, i32 2 acq_rel, align 4", @"call void @""rt\.common\.Queue\.\d+""");
        InOrder(Runtime("Exchanged"), @"cmpxchg ptr %t\d+, i32 %t\d+, i32 %t\d+ acq_rel acquire, align 4");
        foreach (var name in new[] { "Claimed", "LetGo", "ActorBuilt", "HeldAlone" })
        {
            InOrder(Runtime(name), @"load atomic i32, ptr %t\d+ acquire, align 4", @"call i32 @""rt\.common\.Exchanged\.\d+""");
        }

        InOrder(Runtime("HeldAlone"), @"call i32 @""rt\.common\.Exchanged\.\d+""", @"load atomic i32, ptr %t\d+ acquire, align 4");
        const string state = @"call i32 @""rt\.common\.ReplyState\.\d+""", taken = @"call ptr @""rt\.common\.ReplyTaken\.\d+""";
        InOrder(Runtime("Answer"), state, state);
        InOrder(Runtime("RootLoop"), state);
        InOrder(Runtime("Ready"), state);
        InOrder(Runtime("RunTake"), state);
        InOrder(Runtime("FallAnswering"), state, taken, state, taken); // `Fall`'s body, which `FellHeld` calls with the crash it writes (issue K685)
        InOrder(Runtime("EndActor"), @"call void @""rt\.common\.Drained\.\d+""");
        InOrder(Runtime("Drained"), taken);

        Ran(Toolchain.Run(toolchain.Build(program, "reply-orders")), 0, ["2"], string.Empty);
    }

    [Fact]
    public void The_queues_the_locks_and_the_slots_the_threads_share_are_taken_and_set_by_atomic_operations_of_their_orders()
    {
        // section 6, R19: a sender puts its message on the actor's queue by one swap of its end with acquire and release, after a
        // relaxed store of the message's link, and stores the link of the end it found with release, which the holder loads with
        // acquire (`Pushed`, `Popped`, an intrusive queue of many producers and one consumer, not checked at source); the lock of the shared words is of the shape of Rust's futex mutex (not checked at source), a compare-exchange from 0
        // to 1 with acquire, relaxed where it fails, relaxed loads in its spin, a swap of 2 with acquire, and its end a swap of 0 with
        // release before the wake (`LockTried`, `LockSpun`, `Lock`, `Unlock`); the count of the actors is one relaxed add (`ActorNew`); a
        // slot is set with release, its state before its number, cleared with release, its number before its link, and looked up with
        // no lock by three loads with acquire, the number, the state and the number again (`SlotTake`, `SlotFree`, `Lookup`); the orders
        // are what a thread of its own needs and one thread does not show; the end of a supervisor holds its child, then sets its ENDING bit by
        // one `or` with acquire and release, and the child's holder loads it with acquire (`EndChildren`, `Ending`)
        const string text = "actor Counter {\n    mut long count = 0\n\n    pub void Add(long n) {\n        count = count + n\n    }\n\n    pub long Get() => count\n}\n\n"
            + "c = spawn Counter()\nsend c.Add(2)\nprint(c.Get())\n";
        var program = Emit(text);
        var ir = program.Ir.ReplaceLineEndings("\n");
        string Runtime(string name)
        {
            var defined = Regex.Match(ir, $@"^define [^\n]*@""rt\.common\.{name}\.[0-9]+""\([^\n]*\n(.*?)\n\}}\n", RegexOptions.Multiline | RegexOptions.Singleline);
            Assert.True(defined.Success, $"no function {name}");
            return defined.Groups[1].Value;
        }

        void InOrder(string body, params string[] patterns)
        {
            var at = 0;
            foreach (var pattern in patterns)
            {
                var found = new Regex(pattern).Match(body, at);
                Assert.True(found.Success, $"no `{pattern}` after the place {at} of:\n{body}");
                at = found.Index + found.Length;
            }
        }

        InOrder(Runtime("Pushed"), @"store atomic ptr null, ptr %[\w.]+ monotonic, align 8", @"atomicrmw xchg ptr %[\w.]+, ptr %[\w.]+ acq_rel, align 8",
            @"store atomic ptr %[\w.]+, ptr %[\w.]+ release, align 8");
        InOrder(Runtime("Popped"), @"load atomic ptr, ptr %[\w.]+ acquire, align 8", @"load atomic ptr, ptr %[\w.]+ acquire, align 8",
            @"load atomic ptr, ptr %[\w.]+ acquire, align 8", @"call void @""rt\.common\.Pushed\.\d+""", @"load atomic ptr, ptr %[\w.]+ acquire, align 8");
        InOrder(Runtime("LockTried"), @"cmpxchg ptr %[\w.]+, i32 0, i32 1 acquire monotonic, align 4");
        InOrder(Runtime("LockSpun"), @"load atomic i32, ptr %[\w.]+ monotonic, align 4", @"load atomic i32, ptr %[\w.]+ monotonic, align 4");
        InOrder(Runtime("Lock"), @"call i32 @""rt\.common\.LockTried\.\d+""", @"call i32 @""rt\.common\.LockSpun\.\d+""",
            @"atomicrmw xchg ptr %[\w.]+, i32 2 acquire, align 4", @"call i64 @""?rt\.sys\.LockWait");
        InOrder(Runtime("Unlock"), @"atomicrmw xchg ptr %[\w.]+, i32 0 release, align 4", @"call i64 @""?rt\.sys\.LockWake");
        InOrder(Runtime("ActorNew"), @"atomicrmw add ptr %[\w.]+, i64 1 monotonic, align 8", @"call i64 @""rt\.common\.SlotTake\.\d+""");
        InOrder(Runtime("SlotTake"), @"call void @""rt\.common\.Lock\.\d+""", @"store atomic ptr %[\w.]+, ptr %[\w.]+ release, align 8",
            @"store atomic i64 %[\w.]+, ptr %[\w.]+ release, align 8", @"call void @""rt\.common\.Unlock\.\d+""");
        InOrder(Runtime("SlotFree"), @"call void @""rt\.common\.Lock\.\d+""", @"store atomic i64 0, ptr %[\w.]+ release, align 8",
            @"store atomic i64 %[\w.]+, ptr %[\w.]+ release, align 8", @"call void @""rt\.common\.Unlock\.\d+""");
        InOrder(Runtime("Lookup"), @"load atomic i64, ptr %[\w.]+ acquire, align 8", @"load atomic ptr, ptr %[\w.]+ acquire, align 8",
            @"load atomic i64, ptr %[\w.]+ acquire, align 8");
        InOrder(Runtime("EndChildren"), @"call void @""rt\.common\.HeldAlone\.\d+""", @"atomicrmw or ptr %[\w.]+, i32 16 acq_rel, align 4",
            @"call void @""rt\.common\.LetGo\.\d+""");
        InOrder(Runtime("Ending"), @"load atomic i32, ptr %[\w.]+ acquire, align 4");
        Ran(Toolchain.Run(toolchain.Build(program, "shared-orders")), 0, ["2"], string.Empty);
    }

    [Fact]
    public void An_atomic_order_a_copy_holds_as_its_constant_that_rust_refuses_raises_at_the_call()
    {
        // R19: an order no call writes, held as a constant by a copy of a function (T35), is no compile error; the copy that holds
        // one Rust refuses for a load raises `invalid-ordering-at-run-time` at the call's line, as Rust's `match` on the order panics
        const string text = "long Read<const MemoryOrder O>(AtomicLong a) {\n    mut long v = 0\n    raw {\n        v = a.Load(O)\n    }\n\n    return v\n}\n\n"
            + "mut long w = 70001\nview = AtomicLong.FromPtr(&w)\nprint(Read<MemoryOrder.Acquire>(view))\nprint(Read<MemoryOrder.Release>(view))\n";
        Ran(BuildAndRun(text, "atomic-order-copy", "raw"), 1, ["70001"], "error: invalid-ordering-at-run-time at program.kz:4\n");
    }

    [Fact]
    public void The_void_arm_of_else_loads_no_case_and_a_guarded_block_in_it_takes_none()
    {
        // O5 (issue K638): the `void` case has no payload, so its arm of `else` loads nothing from a slot, which `Test` makes for no `void`
        // case, as the `void` arm of a `match` holds nothing (issue K625), and a guarded block in the arm, a function of its own, takes no
        // case as a parameter; the program builds, and the arm beside it runs
        const string text = "data Circle(int R)\ndata NotFound\n\nCircle | void | NotFound Find(int id) {\n    if id == 1 {\n        return Circle(1)\n    }\n"
            + "    return NotFound\n}\n\nint R(int id) {\n    Circle c = Find(id) else {\n        void => {\n            if X86.Sse41.IsSupported {\n"
            + "                print(0)\n            }\n            return 0\n        }\n        NotFound => Circle(5)\n    }\n    return c.R\n}\n\n"
            + "print(R(1))\nprint(R(2))\n";
        var program = Emit(text);
        Assert.Contains(".guarded.", program.Ir, StringComparison.Ordinal);
        Assert.DoesNotContain("load void", program.Ir, StringComparison.Ordinal);
        Assert.DoesNotContain("void %case", program.Ir, StringComparison.Ordinal);
        Ran(Toolchain.Run(toolchain.Build(program, "else-void-arm-guarded")), 0, ["1", "5"], string.Empty);
    }

    [Fact]
    public void The_offset_of_the_clock_is_read_in_every_build_of_kurz_test_and_in_no_other()
    {
        // Y10 with D8: every build `kurz test` makes, the release build of `--release` among them, adds the runtime's offset (`Ahead`) to
        // each of the program's reads of the clock, here one of `instant.Now`, one of `Elapsed` and two of `timestamp.Now`, and `advance`
        // writes it; a build of `run`, `build` or `exec` reads the system's clock alone and stores to the offset nowhere, so that the read
        // of it in the runtime's `PauseClock` reads a global no code changes, which the optimiser folds to 0; Linux alone, where the
        // clock's reads are built (S25)
        if (Builder.HostTarget != Target.Linux)
        {
            return;
        }

        const string text = "instant start = instant.Now\nprint(start.Elapsed >= 0s)\n\ntest \"reads\" {\n    instant first = instant.Now\n    timestamp wall = timestamp.Now\n    advance 1s\n    check first.Elapsed >= 1s\n    check timestamp.Now - wall >= 1s\n}\n";
        var stores = new Regex(@"store i64 [^\n]*, ptr @""s\.rt\.common\.ahead""");
        foreach (var release in new[] { false, true })
        {
            var run = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: !release).Program?.Ir;
            var test = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: !release, tests: true).Program?.Ir;
            Assert.NotNull(run);
            Assert.NotNull(test);
            Assert.DoesNotContain("@\"rt.common.Ahead.", run, StringComparison.Ordinal);
            Assert.DoesNotMatch(stores, run);
            Assert.Contains("@\"s.rt.common.ahead\" = internal global i64 0", run, StringComparison.Ordinal); // the global the optimiser folds
            Assert.Equal(4, Regex.Count(test, @"call i64 @""rt\.common\.Ahead\.[^""]*""\(\)"));
            Assert.Matches(stores, test);
        }
    }

    [Fact]
    public void The_word_of_a_message_s_heap_of_its_own_is_stored_through_its_one_definition()
    {
        // U35, T17: the word at 48 of a message (field 6) has one meaning, which `Emitter.OwnHeapStored` states, so that no site stores
        // there a heap that the runtime's `Enqueue` and `Adopted` would take off the list of the heaps being built and free on worker
        // threads: the one line of the emitter's sources that names field 6 of a message is that helper's, and the four sites that build
        // a message (`EmitMessage`, `EmitMessageOf`, the `attempt`'s and a `parallel` block's statement's) call it; a store written in
        // another form is not seen here
        var sources = Path.Combine(CorpusTests.Root, "compiler", "Kurz.Compiler", "Emit");
        var lines = Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f).Select(line => (File: Path.GetFileName(f), Line: line)))
            .ToList();
        var store = Assert.Single(lines, x => Regex.IsMatch(x.Line, @"MessageField\([^()]*, 6\)"));
        Assert.Equal("Emitter.Actors.cs", store.File);
        Assert.Contains("private void OwnHeapStored(", store.Line, StringComparison.Ordinal);
        Assert.Equal(4, lines.Count(x => x.Line.Contains("OwnHeapStored(message, ", StringComparison.Ordinal)));
    }
}
