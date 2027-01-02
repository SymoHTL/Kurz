using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The command <c>kurz</c>, run as a process from the suite's output directory, where the command's
/// project is built beside the suite, and in this process with the clang search given: what
/// <c>--version</c> and <c>--version --verbose</c> write where and exit with (design record, section 2),
/// what <c>build</c> writes, where, and what it refuses, and the usage. Every expected text is written
/// out here, the compiler's version 0.1.0 and the pinned major 23 among it, and not taken from the code
/// under test.
/// </summary>
public sealed class CommandTests : IDisposable
{
    internal static readonly string Dll = Path.Combine(AppContext.BaseDirectory, "kurz.dll");

    internal static readonly string Host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet";

    private readonly string root = Directory.CreateTempSubdirectory("kurz-command-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>Runs <c>kurz</c> with the arguments given; its exit code and both streams.</summary>
    internal static (int Code, string Output, string Error) Kurz(params string[] arguments) => KurzWithin(TimeSpan.FromMinutes(2), null, arguments);

    /// <summary>As above, in the directory given, the suite's own where it is null, and ended where it gave no answer within the limit given.</summary>
    internal static (int Code, string Output, string Error) KurzWithin(TimeSpan limit, string? directory, params string[] arguments)
    {
        Assert.True(File.Exists(Dll), $"the command is not built beside the suite: {Dll}");
        return Processes.Capture(Host, [Dll, .. arguments], directory, limit);
    }

    /// <summary>Runs the command line in this process with the search given; its exit code and both streams.</summary>
    private static (int Code, string Output, string Error) Run(Func<ClangSearch> find, params string[] arguments) =>
        RunFor(Builder.HostTarget, find, arguments);

    /// <summary>As above, on a machine of the target given, null for one the runtime has none for.</summary>
    private static (int Code, string Output, string Error) RunFor(Target? host, Func<ClangSearch> find, params string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = Command.Run(arguments, output, error, find, host);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>What a clang 23.1.4 answers to <c>--version</c>.</summary>
    private static readonly Processes.BoundedRun Answer = new(0, "clang version 23.1.4\n", string.Empty, true, string.Empty);

    /// <summary>A search that finds a clang 23.1.4 the test made, named <c>clang-23</c> on a path of its own.</summary>
    private (Func<ClangSearch> Find, string Path) Found()
    {
        var directory = Path.Combine(root, "bin");
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "clang-23");
        File.WriteAllBytes(file, []);
        return (() => Clang.Find(directory, null, windows: false, _ => Answer), file);
    }

    [Fact]
    public void Version_writes_one_line_with_the_compiler_the_pinned_major_and_the_clang_found()
    {
        var (code, output, error) = Kurz("--version");
        Assert.Equal((0, ""), (code, error));
        var line = Assert.Single(output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        var match = Regex.Match(line, @"^kurz 0\.1\.0 \(LLVM 23, clang 23\.\d+\.\d+ at (?<path>.+)\)$");
        Assert.True(match.Success, line);
        Assert.True(File.Exists(match.Groups["path"].Value), line);
        Assert.EndsWith("\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Version_verbose_writes_the_same_on_lines_of_their_own()
    {
        var (code, output, error) = Kurz("--version", "--verbose");
        Assert.Equal((0, ""), (code, error));
        var match = Regex.Match(output, @"^kurz 0\.1\.0\nLLVM version: 23\nclang: (?<path>.+)\nclang version: 23\.\d+\.\d+\n$");
        Assert.True(match.Success, output);
        Assert.True(File.Exists(match.Groups["path"].Value), output);
    }

    [Fact]
    public void Both_forms_name_the_clang_found_in_the_words_the_owner_chose()
    {
        var (find, path) = Found();
        Assert.Equal((0, $"kurz 0.1.0 (LLVM 23, clang 23.1.4 at {path})\n", ""), Run(find, "--version"));
        var verbose = (0, $"kurz 0.1.0\nLLVM version: 23\nclang: {path}\nclang version: 23.1.4\n", "");
        Assert.Equal(verbose, Run(find, "--version", "--verbose"));
        Assert.Equal(verbose, Run(find, "--verbose", "--version"));
    }

    /// <summary>
    /// In this process, with the search over an empty directory given: on the Windows runner a child
    /// process read <c>ProgramFiles</c> as the system's folder whatever its parent set, so on Windows
    /// no environment of a child empties the search
    /// (knowledge/a-windows-child-gets-its-own-program-files.md).
    /// </summary>
    [Fact]
    public void Version_with_no_clang_found_writes_what_it_knows_the_places_looked_at_and_exits_1()
    {
        var empty = Path.Combine(root, "empty");
        Directory.CreateDirectory(empty);
        var note = OperatingSystem.IsWindows()
            ? $"looked for clang-23.exe and clang.exe on the path and in the LLVM installer directory, {Path.Combine(empty, "LLVM", "bin")}"
            : "looked for clang-23 and clang on the path";
        var failure = $"error: no clang found\n  note: {note}\n  help: install LLVM 23\n";
        ClangSearch Find() => Clang.Find(empty, empty, OperatingSystem.IsWindows(), file => throw new InvalidOperationException($"asked {file}"));
        Assert.Equal((1, "kurz 0.1.0 (LLVM 23)\n", failure), Run(Find, "--version"));
        Assert.Equal((1, "kurz 0.1.0\nLLVM version: 23\n", failure), Run(Find, "--version", "--verbose"));
    }

    [Fact]
    public void A_refused_clang_ends_the_command_with_1_and_its_three_lines()
    {
        var search = new ClangSearch(null, Path.Combine(root, "clang"), "20.1.2", ["clang-23 on the path", "clang on the path"]);
        Assert.Equal(
            (1, "kurz 0.1.0 (LLVM 23)\n", $"error: clang 20.1.2 is not LLVM 23\n  note: found at {Path.Combine(root, "clang")}\n  help: install LLVM 23, ahead of this clang on the path\n"),
            Run(() => search, "--version"));
    }

    [Fact]
    public void Build_writes_the_executable_beside_the_source_named_after_it_and_says_nothing()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(\"hello\")\n");
        Assert.Equal((0, "", ""), Kurz("build", source));
        Assert.Equal(OperatingSystem.IsWindows() ? "program.exe" : "program", Builder.ExecutableBeside(".kz")); // nothing is left of the name
        var executable = Path.Combine(root, OperatingSystem.IsWindows() ? "hello.exe" : "hello");
        Assert.Equal((0, "hello\n", ""), Processes.Capture(executable, [], null, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void Build_writes_where_o_says_over_a_file_that_is_there_the_test_build_unless_release_says_otherwise()
    {
        var source = Path.Combine(root, "add.kz");
        File.WriteAllText(source, "int Next(int n) => n + 1\n\nprint(Next(2147483647))\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "out.exe" : "out"); // the Windows linker names an executable without an extension with one
        File.WriteAllText(output, "a file the build writes over");
        Assert.Equal((0, "", ""), Kurz("build", source, "-o", output));
        Assert.Equal((1, "", $"error: overflow at {source}:1\n"), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }));
        Assert.Equal((0, "", ""), Kurz("build", "--release", "-o", output, source));
        Assert.Equal((0, "-2147483648\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void Build_ends_for_a_default_that_builds_its_own_class_and_its_run_ends_in_stack_overflow()
    {
        // K7: the defaults of a class's body are one function per class that each construction calls, so a default that builds its own
        // class, and two classes whose defaults build each other, end the build, where the emitter built them into each construction
        // without end and the compiler's own stack ran out; the run recurses into `stack-overflow`, as C#'s initializer does. Where the
        // stack runs out, in the allocator of `std/` or in a default, decides the error line, so the trace's frames at the defaults are
        // held, each named by its class
        (string Name, string Text, (string Class, int Line)[] Frames)[] programs =
        [
            ("self", "class A(int N) {\n    int d = A(N - 1).d\n\n    pub int D() => d\n}\n\nprint(A(1).D())\n", [("A", 2)]),
            ("each-other", "class A(int N) {\n    int d = B(N).e\n\n    pub int D() => d\n}\n\nclass B(int M) {\n    pub int e = A(M).D()\n}\n\nprint(A(1).D())\n", [("A", 2), ("B", 8)]),
        ];
        foreach (var (name, text, frames) in programs)
        {
            var source = Path.Combine(root, $"{name}.kz");
            File.WriteAllText(source, text);
            var output = Path.Combine(root, OperatingSystem.IsWindows() ? $"{name}.exe" : name);
            Assert.Equal((0, "", ""), Kurz("build", source, "-o", output));
            var (code, printed, error) = Processes.Capture(output, [], null, TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["KURZ_TRACE"] = "1" });
            Assert.Equal("", printed);
            Assert.NotEqual(0, code);
            if (OperatingSystem.IsLinux())
            {
                Assert.StartsWith("error: stack-overflow at ", error, StringComparison.Ordinal); // on Windows the system ends it (section 6)
                Assert.All(frames, f => Assert.Contains($"\n  at {f.Class} in {source}:{f.Line}\n", error, StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void Build_writes_the_line_tables_into_a_test_build_and_into_a_release_build_where_lines_says_so()
    {
        // `--lines` keeps them in a release build of `build`, `run` and `exec` and changes nothing in a test build
        var source = Path.Combine(root, "lines.kz");
        File.WriteAllText(source, "print(1)\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "lines.exe" : "lines");
        (string[] Options, bool Tables)[] builds = [([], true), (["--lines"], true), (["--release"], false), (["--release", "--lines"], true), (["--lines", "--release"], true)];
        foreach (var (options, tables) in builds)
        {
            File.Delete(Path.ChangeExtension(output, ".pdb")); // the PDB of the build before
            Assert.Equal((0, "", ""), Kurz(["build", .. options, source, "-o", output]));
            Assert.Equal((string.Join(' ', options), tables), (string.Join(' ', options), Toolchain.HasLineTables(output)));
            Assert.Equal((0, "1\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
        }
    }

    [Theory]
    [InlineData("allocator (plain)", "--allocator", "plain")]
    [InlineData("allocator (Fenced)", "--allocator", "Fenced")]
    [InlineData("allocator ()", "--allocator", "")]
    [InlineData("allocator (heap)", "--allocator", "heap", "--limit", "x")] // the allocator's word is read first
    [InlineData("limit (0)", "--allocator", "counted", "--limit", "0")]
    [InlineData("limit (-1)", "--allocator", "counted", "--limit", "-1")]
    [InlineData("limit (+1)", "--limit", "+1", "--allocator", "counted")]
    [InlineData("limit ( 1)", "--allocator", "counted", "--limit", " 1")]
    [InlineData("limit (64k)", "--allocator", "counted", "--limit", "64k")]
    [InlineData("limit (18446744073709551616)", "--allocator", "counted", "--limit", "18446744073709551616")]
    public void An_allocator_or_a_limit_a_build_does_not_have_ends_each_command_before_its_build(string named, params string[] options)
    {
        // Y12, Y14: the value of the failing option in its line, and no search for a clang, which a build starts with
        var source = Path.Combine(root, "limits.kz");
        File.WriteAllText(source, "print(1)\n");
        foreach (var command in new[] { "build", "run", "test", "exec" })
        {
            Assert.Equal((1, "", $"error: {named}\n"), Run(() => throw new InvalidOperationException("the search ran"), [command, .. options, command == "exec" ? "print(1)" : source]));
        }
    }

    [Fact]
    public void Each_command_that_builds_takes_the_counted_allocator_and_its_limit()
    {
        // Y14: a list of 1000 numbers held against a limit it passes and one it does not, in each command and in a release build
        const string text = "mut xs = List<long>()\nfor i in 0..<1000 {\n    xs.Add(1)\n}\n\nprint(xs.Count)\n";
        var source = Path.Combine(root, "held.kz");
        File.WriteAllText(source, text);
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "held.exe" : "held");
        const string refused = "error: allocation-failed (";
        foreach (var release in new string[][] { [], ["--release"] })
        {
            Assert.Equal((0, "1000\n", ""), KurzWithPlaces(["run", .. release, "--allocator", "counted", source]));
            Assert.Equal((0, "1000\n", ""), KurzWithPlaces(["exec", .. release, "--allocator", "counted", "--limit", "18446744073709551615", text]));
            var (code, printed, error) = KurzWithPlaces(["exec", .. release, "--limit", "4000", "--allocator", "counted", text]);
            Assert.Equal((1, ""), (code, printed));
            Assert.StartsWith(refused, error, StringComparison.Ordinal);

            Assert.Equal((0, "", ""), Kurz(["build", .. release, "--allocator", "counted", "--limit", "4000", source, "-o", output]));
            var ran = Processes.Capture(output, [], null, TimeSpan.FromSeconds(30));
            Assert.Equal((1, ""), (ran.Code, ran.Output));
            Assert.StartsWith(refused, ran.Error, StringComparison.Ordinal);
        }

        // under `kurz test` the limit is each test's, whose process it ends, and the test beside it passes
        var tests = Path.Combine(root, "tests.kz");
        File.WriteAllText(tests, """
            int Fill(int n) {
                mut xs = List<long>()
                for i in 0..<n {
                    xs.Add(1)
                }

                return xs.Count
            }

            test "within" {
                Fill(10)
                before = Allocator.Held()
                check Fill(1000) == 1000
                check Allocator.Held() == before
                mut xs = List<long>()
                for i in 0..<1000 {
                    xs.Add(1)
                }

                check Allocator.Held() - before >= 8000
                check xs.Count == 1000
            }

            test "past" {
                check Fill(1000000) == 1000000
            }

            """);
        foreach (var release in new string[][] { [], ["--release"] })
        {
            var tested = KurzWithPlaces(["test", .. release, "--seed", "1", "--allocator", "counted", "--limit", "1000000", tests]);
            Assert.Equal(1, tested.Code);
            Assert.Contains("error: allocation-failed (", tested.Output + tested.Error, StringComparison.Ordinal);
            Assert.Contains("1 passed, 1 failed", tested.Output, StringComparison.Ordinal);
            Assert.Equal(0, KurzWithPlaces(["test", .. release, "--seed", "1", "--allocator", "counted", tests]).Code); // the control: with no limit both pass
        }

        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Each_command_that_builds_takes_the_fenced_allocator()
    {
        // Y14: 200 live lists, each a block with an inaccessible page after it in a fenced build alone, which Linux names in the process's
        // mappings; on Windows, whose processes have no such file, the program prints what a plain build of it prints
        const string guards = """
            int Guards() {
                bytes = File.ReadAll("/proc/self/maps") else {
                    IoError => List<byte>()
                }
                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => ""
                }
                return text.Split(" ---p ").Count - 1
            }

            """;
        const string lists = """
            mut lists = List<List<int>>()
            for i in 0..<200 {
                lists.Add([i])
            }

            print(Guards() >= 200)
            print(lists.Count)

            """;
        var text = guards + lists;
        var source = Path.Combine(root, "guards.kz");
        File.WriteAllText(source, text);
        var tests = Path.Combine(root, "guards-test.kz");
        File.WriteAllText(tests, guards + "test \"fenced\" {\n" + lists + "}\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "guards.exe" : "guards");
        foreach (var release in new string[][] { [], ["--release"] })
        {
            foreach (var fenced in new[] { true, false })
            {
                string[] options = fenced ? [.. release, "--allocator", "fenced"] : release;
                var lines = (fenced && OperatingSystem.IsLinux() ? "true" : "false") + "\n200\n";
                Assert.Equal((0, lines, ""), KurzWithPlaces(["run", .. options, source]));
                Assert.Equal((0, lines, ""), KurzWithPlaces(["exec", .. options, text]));
                Assert.Equal((0, "", ""), Kurz(["build", .. options, source, "-o", output]));
                Assert.Equal((0, lines, ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
                var tested = KurzWithPlaces(["test", .. options, tests]);
                Assert.Equal((0, ""), (tested.Code, tested.Error));
                Assert.Contains("    " + lines.Replace("\n200", "\n    200", StringComparison.Ordinal), tested.Output, StringComparison.Ordinal);
            }
        }

        NoPlaceLeft(made: true);
    }

    [Fact]
    public void A_test_writes_each_of_its_log_lines_itself_and_drops_none()
    {
        // P9 (issue K1247): the buffer of a program's thread holds 2500 lines and drops the rest; a test runs every actor on one thread, where
        // its lines can wait for nobody, so that all of them stand below its verdict
        var tests = Path.Combine(root, "logs-test.kz");
        File.WriteAllText(tests, """
            actor Teller {
                pub int Tell(int lines) {
                    for i in 0..<lines {
                        Log.Information("paid order {i}")
                    }

                    return lines
                }
            }

            test "many lines" {
                t = spawn Teller()
                check t.Tell(9000) == 9000
            }

            """);
        var (code, output, error) = KurzWithPlaces(["test", tests]);
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(Enumerable.Range(0, 9000).Select(i => string.Create(CultureInfo.InvariantCulture, $"i={i}")), Toolchain.Lines(output).Where(l => l.StartsWith("    ", StringComparison.Ordinal)).Select(l => l[(l.LastIndexOf(' ') + 1)..]));
    }

    [Fact]
    public void Build_run_and_exec_build_for_the_cpu_that_cpu_names_native_among_them()
    {
        // section 2 and R18: a test the named CPU answers is a constant, one it does not answer reads the machine's word, and either
        // way the block runs on a machine that has the set, as this one must
        Assert.True(System.Runtime.Intrinsics.X86.Sse41.IsSupported, "this machine lacks SSE4.1, so the guarded block is not run here");
        const string text = "v = Vector128.Create(1, 2, 3, 4)\nif X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 2))\n} else {\n    print(\"plain\")\n}\n";
        var source = Path.Combine(root, "lanes.kz");
        File.WriteAllText(source, text);
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "lanes.exe" : "lanes");
        foreach (var cpu in new[] { "native", "x86-64", "x86-64-v2" })
        {
            var built = Kurz("build", "--cpu", cpu, source, "-o", output);
            Assert.Equal((cpu, 0, "", ""), (cpu, built.Code, built.Output, built.Error));
            Assert.Equal((0, "3\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
        }

        Assert.Equal((0, "3\n", ""), KurzWithPlaces("run", "--cpu", "native", source));
        Assert.Equal((0, "3\n", ""), KurzWithPlaces("exec", "--release", "--cpu", "x86-64-v2", text));
        NoPlaceLeft(made: true);
    }

    [Fact]
    public void A_cpu_clang_does_not_know_is_the_commands_own_failure_naming_clangs_list_once_the_program_was_accepted()
    {
        // #39: Kurz's own text, with clang's release, the triple clang builds for and the command that lists its CPUs
        var clang = Clang.Find().Found ?? throw new InvalidOperationException("no clang of the pinned major is found");
        var source = Path.Combine(root, "cpu.kz");
        File.WriteAllText(source, "print(1)\n");
        var (code, output, error) = Kurz("build", "--cpu", "pentium9", source);
        var (printed, printedTriple, _) = Processes.Capture(clang.Path, ["-print-target-triple"], null, TimeSpan.FromSeconds(30));
        Assert.Equal(0, printed);
        var triple = printedTriple.Trim(); // the triple clang builds for, as clang itself prints it, not as the text under test names it
        Assert.StartsWith("x86_64-", triple, StringComparison.Ordinal);
        Assert.Equal(
            (1, "", $"error: clang {clang.Version} knows no x86-64 CPU named `pentium9`\n  note: `clang --target={triple} --print-supported-cpus` lists the ones it knows\n  help: name one of those, or native\n"),
            (code, output, error));
        Assert.False(File.Exists(Path.Combine(root, OperatingSystem.IsWindows() ? "cpu.exe" : "cpu")));
        Assert.Equal((1, "", error), KurzWithPlaces("run", "--cpu", "pentium9", source));
        Assert.Equal((1, "", error), KurzWithPlaces("exec", "--cpu", "pentium9", "print(1)"));

        // a CPU of another architecture than the target's, `cortex-a72` on x86-64, fails as one clang does not know (section 2)
        Assert.Equal((1, "", error.Replace("`pentium9`", "`cortex-a72`", StringComparison.Ordinal)), Kurz("build", "--cpu", "cortex-a72", source));

        // the note's command does list the CPUs, on standard error as clang writes it, with one the build takes among them
        var (listed, listOut, listError) = Processes.Capture(clang.Path, [$"--target={triple}", "--print-supported-cpus"], null, TimeSpan.FromSeconds(30));
        Assert.Equal(0, listed);
        Assert.Contains("\tx86-64-v2\n", (listOut + listError).ReplaceLineEndings("\n"), StringComparison.Ordinal);

        // a program the compiler refuses gets its lines and no question to clang
        File.WriteAllText(source, "print(y)\n");
        var refused = Run(() => throw new InvalidOperationException("the search ran"), "build", "--cpu", "pentium9", source);
        Assert.Equal((1, ""), (refused.Code, refused.Output));
        Assert.StartsWith($"{source}:1: unknown-name: ", refused.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("pentium9", refused.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void For_a_64_bit_arm_machine_a_cpu_clang_does_not_know_is_unknown_and_one_with_sets_beyond_the_baseline_is_not_supported()
    {
        // clang's driver for a 64-bit Arm target refuses a CPU it does not know in the run that shows the target, which reads as a CPU
        // clang does not know (section 2); a CPU with sets beyond the baseline has no start check that reads them there (`not
        // supported`), and the baseline's CPU is taken
        var clang = Clang.Find().Found ?? throw new InvalidOperationException("no clang of the pinned major is found");
        Assert.Null(clang.DescribeCpu("pentium9", x86: false, "aarch64-linux-gnu", out var target));
        Assert.Equal("aarch64-unknown-linux-gnu", target);
        string Refusal(string name)
        {
            using var error = new StringWriter();
            Assert.Null(Command.CpuOf(name, Clang.Find, error, Cpu.ArmBaseline, "aarch64-linux-gnu")());
            return error.ToString();
        }

        var native = Builder.HostArch == Arch.Arm64 ? ", or native" : string.Empty; // the CPU of the machine that builds, one of these on an Arm machine alone
        Assert.Equal($"error: clang {clang.Version} knows no 64-bit Arm CPU named `pentium9`\n  note: `clang --target=aarch64-unknown-linux-gnu --print-supported-cpus` lists the ones it knows\n  help: name one of those{native}\n", Refusal("pentium9"));
        Assert.Equal("error: not supported: `neoverse-v2`, a 64-bit Arm CPU with sets beyond the baseline, which no start check reads (R18)\n  help: build without --cpu\n", Refusal("neoverse-v2"));
        using var none = new StringWriter();
        var generic = Command.CpuOf("generic", Clang.Find, none, Cpu.ArmBaseline, "aarch64-linux-gnu")();
        Assert.Equal("", none.ToString());
        Assert.Equal(("generic", false), (generic!.Name, generic.X86));
        Assert.Empty(generic.Sets);
        Assert.Equal(Cpu.ArmBaseline.Classes, generic.Classes); // R18: the vectors of the baseline are clang's too, whose tests a named build answers alike
        Assert.NotEmpty(clang.DescribeCpu("neoverse-v2", x86: false, "aarch64-linux-gnu", out _)!.Sets); // the refusal reads the sets, not the name
    }

    [Fact]
    public void A_cpu_clang_gives_a_set_the_start_check_cannot_read_is_refused_naming_the_set()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the clang that answers so is a shell script, which Windows does not start: nothing checks the refusal there
        }

        // #39: a set the table lacks fails the build with a text that names it; no clang of the pinned release
        // gives one (`IntrinsicTests.Every_x86_64_cpu_clang_knows_has_only_sets_the_start_check_reads`), so a script answers as a later one could
        var directory = Path.Combine(root, "bin");
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "clang-23");
        File.WriteAllText(file, """
            #!/bin/sh
            for a in "$@"; do
                if [ "$a" = "-###" ]; then echo 'Target: x86_64-unknown-linux-gnu' >&2; exit 0; fi
            done
            printf '#define __SSE__ 1\n#define __SSE2__ 1\n'
            for a in "$@"; do
                if [ "$a" = "-march=later" ]; then printf '#define __AVX2__ 1\n#define __AVX512NEXT__ 1\n'; fi
                if [ "$a" = "-march=known" ]; then printf '#define __AVX2__ 1\n'; fi
            done

            """);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        ClangSearch Find() => Clang.Find(directory, null, windows: false, _ => Answer);
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        Assert.Equal(
            (1, "", "error: clang 23.1.4 gives the x86-64 CPU `later` a set the start check cannot read, `__AVX512NEXT__`\n  help: name a CPU without it, or none\n"),
            Run(Find, "build", "--cpu", "later", source));
        Assert.False(File.Exists(Path.Combine(root, "hello")));

        // the positive control: the same clang's CPU without that set is taken, with the set the table reads
        using var error = new StringWriter();
        var known = Command.CpuOf("known", Find, error, Builder.HostCpu, null)();
        Assert.Equal("", error.ToString());
        Assert.Equal(["__AVX2__"], known!.Sets);
    }

    [Fact]
    public void A_clang_that_fails_on_the_question_of_the_cpu_writes_what_it_wrote_and_exits_1()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        var (find, path) = Found(); // an empty file named clang-23, which does not start
        var (code, output, error) = Run(find, "build", "--cpu", "native", source);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith($"error: clang did not answer which CPU `native` is\n  note: {path} exited with -1 and wrote:\n    ", error, StringComparison.Ordinal);
        Assert.EndsWith("\n  help: check that the clang found runs\n", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cpu_with_no_clang_found_writes_the_search_once_the_program_was_accepted_and_exits_1()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        var search = new ClangSearch(null, Path.Combine(root, "clang"), "20.1.2", ["clang-23 on the path", "clang on the path"]);
        Assert.Equal(
            (1, "", $"error: clang 20.1.2 is not LLVM 23\n  note: found at {Path.Combine(root, "clang")}\n  help: install LLVM 23, ahead of this clang on the path\n"),
            Run(() => search, "build", "--cpu", "native", source));
    }

    [Theory]
    [InlineData("print(1)\nprint(y)\n", ":2: unknown-name: ")] // a compile error, in the record's form
    [InlineData("mut xs = [1]\nxs.SortBy((mut int x) => x)\n", ":2: not supported: a `mut` parameter of a lambda (M7)\n")] // the emitter's not supported
    [InlineData("string s = \"\"\nraw {\n    print(s.Pointer != null)\n}\n", ":2: raw-not-allowed: ")] // the command grants no `raw`
    [InlineData("extern \"C\" {\n    int abs(int n)\n}\n\nprint(1)\n", ":1: native-not-allowed: ")] // nor `native`
    public void Build_of_a_program_the_compiler_refuses_writes_its_lines_and_no_executable_and_exits_1(string text, string line)
    {
        var source = Path.Combine(root, "refused.kz");
        File.WriteAllText(source, text);
        var (code, output, error) = Kurz("build", source);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith(source + line, error, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(root, OperatingSystem.IsWindows() ? "refused.exe" : "refused")));
    }

    [Fact]
    public void A_nullable_unchecked_error_says_how_to_check_on_the_line_below_and_no_other_error_does()
    {
        // section 4, indented as the command's own `help:` (an assumption there)
        var source = Path.Combine(root, "refused.kz");
        File.WriteAllText(source, "string? Name() => null\n\nprint(Name().Bytes.Count)\nprint(y)\n");
        var (code, output, error) = Kurz("build", source);
        Assert.Equal((1, ""), (code, output));
        var lines = error.Split('\n');
        Assert.StartsWith($"{source}:3: nullable-unchecked: ", lines[0], StringComparison.Ordinal);
        Assert.Equal("  help: check it with `!= null`, or give a value for null with `??`", lines[1]);
        Assert.StartsWith($"{source}:4: unknown-name: ", lines[2], StringComparison.Ordinal);
        Assert.Equal([""], lines[3..]);
    }

    [Fact]
    public void Build_refuses_to_write_over_its_source_or_a_directory()
    {
        var source = Path.Combine(root, "hello");
        File.WriteAllText(source, "print(1)\n");
        var overSource = $"error: the executable would be written over its source\n  note: both are {source}\n  help: name another output with -o\n";
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal((1, "", overSource), Kurz("build", source)); // beside a source with no extension: its own name
        }

        Assert.Equal((1, "", overSource), Kurz("build", source, "-o", source));
        Assert.Equal("print(1)\n", File.ReadAllText(source));
        var directory = Path.Combine(root, "dir");
        Directory.CreateDirectory(directory);
        Assert.Equal((1, "", $"error: the output is a directory\n  note: {directory} is a directory\n  help: name a file with -o\n"), Kurz("build", source, "-o", directory));
        var missing = Path.Combine(root, "missing");
        Assert.Equal(
            (1, "", $"error: the output's directory does not exist\n  note: {missing} is not there\n  help: name a file in a directory that exists with -o\n"),
            Kurz("build", source, "-o", Path.Combine(missing, "out")));
    }

    /// <summary>What the functions on a number type call (T43 to T45).</summary>
    private static readonly string[] Mathematics =
    [
        "rt.common.ClampRefused.", "rt.common.DecimalRound.", "rt.common.MathRefused.", "std.MathDivisor.", "std.MathRoot.", "std.MathPowerFits.", "std.MathPower.", "std.MathRounded.", "std.MathRoundedAt.", "std.MathRoundedSingle.",
        "std.MathCbrt.", "std.MathHypot.", "std.MathPow.", "std.MathExp.", "std.MathExp2.", "std.MathExp10.", "std.MathExpM1.", "std.MathLog.", "std.MathLog2.", "std.MathLog10.",
        "std.MathLogP1.", "std.MathSin.", "std.MathCos.", "std.MathTan.", "std.MathAsin.", "std.MathAcos.", "std.MathAtan.", "std.MathAtan2.", "std.MathSinh.", "std.MathCosh.",
        "std.MathTanh.", "std.MathAsinh.", "std.MathAcosh.", "std.MathAtanh.",
    ];

    /// <summary>H1, H3, H4, H11: the functions of the hashes, the hashers, HMAC, the comparison in fixed time and the random bytes that the harness of <c>kurz runtime-ir</c> calls, beside <c>std.Sha256Hash.</c> and <c>std.HexEncode.</c>.</summary>
    private static readonly string[] Hashes =
    [
        "std.Sha256New.", "std.Sha256Update.", "std.Sha256Finish.", "std.Md5Hash.", "std.Md5New.", "std.Md5Update.", "std.Md5Finish.",
        "std.Crc32Hash.", "std.Crc32New.", "std.Crc32Update.", "std.Crc32Finish.", "std.HmacSha256.", "std.HmacVerifySha256.", "std.HmacNew.",
        "std.HmacUpdate.", "std.HmacFinish.", "std.HasherOwned.", "std.FixedTimeEqual.", "std.SecureBytes.",
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Runtime_ir_writes_the_module_of_the_runtime_without_kz_main_after_the_lines_of_its_build_its_clang_its_options_and_the_names_every_file_sees(bool release)
    {
        // section 2 (issue 31): the module a build emits, without the function the compiler written in Kurz writes, which `main`
        // calls. The test runs the command in this process with a search of clang of its own, so that the `; clang:` line is held to
        // the path that search found and not to the path of a search the command also runs
        var path = Path.Combine(root, "rt.ll");
        var (find, clang) = Found();
        Assert.Equal((0, "", ""), release ? Run(find, "runtime-ir", "--release", "-o", path) : Run(find, "runtime-ir", "-o", path));
        var lines = File.ReadAllLines(path);
        Assert.Equal(release ? "; build: release" : "; build: test", lines[0]);
        Assert.Equal($"; clang: {clang}", lines[1]);
        Assert.StartsWith(release ? "; options: -O2 -mllvm -align-all-functions=6 -falign-loops=64" : "; options: -O0 -g", lines[2], StringComparison.Ordinal);
        Assert.Equal(OperatingSystem.IsLinux(), lines[2].EndsWith(" -lm", StringComparison.Ordinal));
        // V9, W1: the names every file sees, a type of the prelude, a built-in name and a built-in type among them, each of which the
        // checker refuses as the name of a file's own function, which the compiler written in Kurz reads from this line
        Assert.StartsWith("; names: ", lines[3], StringComparison.Ordinal);
        var names = lines[3]["; names: ".Length..].Split(' ');
        Assert.Subset(names.ToHashSet(), new HashSet<string> { "HttpError", "List", "Command", "Sha256", "Fence", "InvalidUtf8" });
        var functions = names.Where(n => char.IsUpper(n[0])).ToList();
        var probe = string.Concat(functions.Select(n => $"int {n}() => 1\n")) + "print(1)\n";
        var runtime = Builder.CheckRuntime(Builder.HostTarget ?? throw new InvalidOperationException("the runtime has no directory for this system"));
        var refused = Builder.Compile(SourceText.FromString("names", probe), [], runtime, testBuild: true).Diagnostics.Sorted.Select(d => (d.Id, d.Line));
        Assert.Equal(functions.Select((_, i) => ("redeclared", i + 1)), refused);
        // the probe of the stack inline on every system but Windows (IrModule.InlineProbe)
        Assert.Contains(OperatingSystem.IsWindows() ? "define i32 @main(i32 %argc, ptr %argv) uwtable {"
            : "define i32 @main(i32 %argc, ptr %argv) uwtable \"probe-stack\"=\"inline-asm\" {", lines);
        Assert.Contains("  call void @kz.main()", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("define internal void @kz.main(", StringComparison.Ordinal));
        foreach (var name in new[]
        {
            "rt.common.Print.", "rt.common.TextOfLong.", "rt.common.TextOfULong.", "rt.common.Raise.", "rt.common.Same.", "rt.common.AllocateString.", "rt.common.DigitCount.",
            "rt.common.WriteDigits.", "std.StringTakeOver.", "retain.string\"", "release.string\"", "rt.common.FormatHex.", "rt.common.FormatLong.", "rt.common.FormatULong.",
            "rt.common.Order.", "std.Find.", "std.FindShort.", "std.FindInt.", "std.FindLong.", "std.BytesAt.", "std.SubstringCut.", "rt.common.NotCharBoundary.", "piece.string\"", "std.TrimStart.",
            "rt.common.TextOfChar.", "std.Utf8.", "std.RunStart.", "std.RunEnd.", "std.AsciiCase.", "rt.sys.FileSize.",
            "std.TrimEnd.", "rt.common.Allocate.", "rt.common.AllocationFailed.", "rt.common.ListText.", "rt.common.Utf8Invalid.",
            "rt.common.Utf8Lossy.", "std.Free.", "std.ListCount.", "std.ListItems.", "std.ListRetain.", "std.ListRelease.", "std.ListFree.",
            "std.ListHasRoom.", "std.ListShared.", "std.ListGrow.", "std.ListCopy.", "std.ListPush.", "std.ListShorten.", "std.ListClear.",
            "std.TextsAlike.", "std.TextHeads.", "std.TextsPlaced.", "std.TextsTied.", "std.KeySpan.", "std.PlacedByKey.", "std.KeyHeads.", "std.HeadsTied.", "std.PlacesByBits.", "std.HeadsToTexts.",
            "std.ListOf.", "std.ListAllocate.", "std.ListTakeOver.", "std.ListString.", "std.ListStringCount.", "std.StringList.", "rt.sys.Arguments.",
            "rt.common.InvalidArgument.", "rt.sys.Exit.", "rt.sys.MonotonicNow.", "rt.common.CPath.", "rt.common.FreePath.", "file.read.all\"",
            "retain.File\"", "release.File\"", "enter.handle\"", "leave.handle\"", "close.handle\"", "woken.socket\"", "lock.reader\"", "unlock.reader\"",
            "rt.sys.SocketErrorKind.", OperatingSystem.IsWindows() ? "rt.sys.ReadHandle." : "rt.sys.ReadFile.", "rt.sys.Seek.", "rt.sys.Listen.", "rt.sys.Accept.", "rt.sys.Connect.", "rt.sys.ConnectWithin.",
            "rt.sys.SetTimeout.", "rt.sys.ShutdownWrite.", "rt.common.HandleMoved.", "rt.common.StreamSplit.", "rt.common.InputStarts.", "rt.common.HandleListed.", "std.HandleUnlisted.", "std.PlacesHeld.", "std.PlaceKept.", "std.PlaceLeft.", "std.BytesReserve.",
            "lines.pull\"", "stdin.pull\"", "read.rest\"", "rt.common.StdinAllocate.", "rt.common.StdinFree.", "rt.common.StdinWaits.", "rt.common.StdinWaited.", "std.ParseInteger.", "parse.double\"", "parse.float\"",
            "rt.sys.DeleteFile.", "rt.sys.RenameFile.", "rt.sys.FileExists.", "rt.sys.FileModified.", "rt.sys.EntryKind.", "rt.sys.LinkTarget.", "rt.sys.CreateLink.", "rt.sys.ModeOf.", "rt.sys.SetMode.", "rt.sys.StatModeAt.", "rt.sys.CreateDirectories.", "rt.sys.CreateDirectory.", "rt.sys.ListDirectory.", "rt.sys.DeleteDirectory.", "std.FileReadAllLines.", "rt.sys.Variable.", "rt.common.Slept.", "rt.common.SignalNext.", "rt.common.KeyTaken.", "rt.sys.IsTerminal.", "rt.common.ScreenClear.", "std.HexDecode.",
            "std.HexDecodeHidden.", "rt.sys.OpenOrCreateFile.", "rt.sys.CreateNewFile.", "rt.sys.FlushFile.", "rt.sys.FlushDirectory.", "rt.common.FileLocked.",
            "rt.sys.ErrorKind.", "rt.sys.ErrorCode.", "rt.common.WaitCut.", "std.Sha256Hash.", "std.HexEncode.", "std.Join.", "std.Split.", "std.Replace.", "std.ListHasRoomFor.", "std.ListReserve.", "std.BytesEnd.", "std.BytesAdded.", "rt.common.CommandNew.", "rt.common.CommandArgs.", "rt.common.CommandInput.", "rt.common.CommandInputText.", "rt.common.CommandAdd.", "rt.common.CommandStream.", "rt.common.CommandTimeout.", "rt.sys.CommandOutput.", "rt.sys.CommandStatus.", "rt.sys.CommandSpawn.", "rt.sys.SpawnFailure.", "rt.sys.ChildWait.", "rt.sys.ChildWaitWithOutput.", "rt.sys.ChildKill.", "try.reader\"", "release.ChildProcess\"", "rt.sys.OpenFile.", OperatingSystem.IsWindows() ? "rt.sys.WriteHandle." : "rt.sys.WriteFile.", "rt.sys.CloseFile.",
            "std.MapKeys.", "rt.common.RandomFailed.", "std.MapNew.", "std.MapHash.", "std.MapFastHash.", "std.MapRoom.", "std.MapControl.",
            "std.MapSlots.", "std.MapFull.", "std.MapLongLookup.", "std.MapRehashMark.", "std.MapRehashPlace.", "std.MapEmpty.", "std.MapAdded.", "std.MapTripped.",
            "std.MapSwitched.", "std.MapGrow.", "std.MapGrown.", "std.MapCount.", "std.MapRetain.", "std.MapRelease.", "std.MapFree.",
            "std.MapShared.", "std.MapCopy.", "std.MapErase.", "std.MapClear.", "std.MapWalk.", "std.HashStart.", "std.HashWord.", "std.HashEnd.",
            "rt.common.TextOfDouble.", "rt.common.TextOfFloat.", "rt.common.FormatDouble.", "rt.common.FormatFloat.", "rt.common.TextOfDuration.",
            "rt.common.DecimalAdd.", "rt.common.DecimalMultiply.", "rt.common.DecimalDivide.", "rt.common.DecimalRemainder.", "rt.common.DecimalCompare.",
            "rt.common.DecimalFromDouble.", "rt.common.DecimalToDouble.", "rt.common.DecimalTruncate.", "rt.common.TextOfDecimal.", "std.ParseTimestamp.", "rt.common.FormatDecimal.", "std.ParseDecimal.",
            "rt.sys.Now.", "rt.sys.Cores.", "rt.sys.CurrentDirectory.", "rt.sys.ProcessPath.", "std.PathFolder.", "std.PathName.", "std.PathExtension.", "std.PathCombined.", "rt.common.TextOfTimestamp.", "rt.common.Throw.", "rt.common.LogEnabled.", "rt.common.LogQuoted.", "rt.common.LogLine.",
            "rt.common.LayoutWritten.", "rt.common.LayoutRead.", "std.MapSized.",
        }.Concat(Hashes).Concat(Mathematics))
        {
            // a copy of a function for a set of features (R18), `.for.` in its name, which the hashes of H1 reach, is no second definition
            Assert.Single(lines, l => l.StartsWith("define internal ", StringComparison.Ordinal) && l.Contains($"@\"{name}", StringComparison.Ordinal)
                && !l.Contains(".for.", StringComparison.Ordinal));
        }

        Assert.Equal(!release, lines.Any(l => l.Contains("!dbg", StringComparison.Ordinal)));

        // section 2 (issue 31): the fifth line names each type the module numbered with its number, the cases of the union the
        // runtime's `CommandOutput` gives among them, each number once, as the build of the harness numbers them
        Assert.StartsWith("; types: ", lines[4], StringComparison.Ordinal);
        var types = lines[4]["; types: ".Length..].Split(' ');
        Assert.Equal(Command.Harness(runtime, testBuild: !release).Program!.Types, types);
        // the number after the last `=` of each word, since a function type's name holds `=>`
        var numbered = types.ToDictionary(t => t[..t.LastIndexOf('=')], t => int.Parse(t[(t.LastIndexOf('=') + 1)..], CultureInfo.InvariantCulture));
        Assert.Subset(numbered.Keys.ToHashSet(), new HashSet<string> { "ProcessOutput", "IoError", "ExitError" });
        // in the order of the numbers, each once, and no name with a space, which would split it
        Assert.Equal(Enumerable.Range(0, types.Length), numbered.Values);
        Assert.DoesNotContain(types, t => t.LastIndexOf('=') < 1);
        // the number the line gives each case of the union `CommandOutput` gives is the tag the runtime's IR stores for that case: in
        // the body of `rt.sys.CommandOutput.`, the `store i8` into a union's slot right before the case's value goes into its payload
        var body = string.Join('\n', lines.SkipWhile(l => !(l.StartsWith("define internal ", StringComparison.Ordinal) && l.Contains("@\"rt.sys.CommandOutput.", StringComparison.Ordinal)))
            .TakeWhile(l => l != "}"));
        var tags = Regex.Matches(body, @"store i8 ([0-9]+), ptr (%[\w.]+)(?:, !dbg ![0-9]+)?\n\s+(%[\w.]+) = getelementptr \{ i8, [^}\n]+\}, ptr \2, i32 0, i32 1(?:, !dbg ![0-9]+)?\n\s+store %""d\.(\w+)"" %[\w.]+, ptr \3\b")
            .Select(m => (Case: m.Groups[4].Value, Tag: int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))).Distinct().OrderBy(t => t.Case, StringComparer.Ordinal);
        List<string> union = ["ExitError", "IoError", "ProcessOutput"];
        Assert.Equal(union.Select(c => (c, numbered[c])), tags);
        // the runtime of Windows numbers function types, `Ptr<extern"C"()=>int>` among them, whose names hold `=`: each word still
        // gives its number after its last `=`, in the order of the numbers, which stage 1 reads so on Windows (ReadRuntime)
        var windows = Command.Harness(Builder.CheckRuntime(Target.Windows), testBuild: true).Program!.Types;
        Assert.Contains(windows, t => t.Contains("=>", StringComparison.Ordinal));
        Assert.Equal(Enumerable.Range(0, windows.Count), windows.Select(t => int.Parse(t[(t.LastIndexOf('=') + 1)..], CultureInfo.InvariantCulture)));
        // a name the IR writes with a space, a map's type among a union's cases, is written without it
        var spaced = Builder.Compile(SourceText.FromString("types", "Map<string, int> | IoError Made() => Map<string, int>()\nmatch Made() {\n"
            + "    Map<string, int> m => print(m.Count)\n    IoError x => print(x)\n}\n"), [], runtime, testBuild: true);
        Assert.True(spaced.Program is not null, string.Join(", ", spaced.Diagnostics.Sorted.Select(d => $"{d.Id} at {d.Line}")));
        Assert.Contains(spaced.Program!.Types, t => t.StartsWith("Map<string,int>=", StringComparison.Ordinal));
    }

    [Fact]
    public void Runtime_ir_fails_as_build_does_where_it_finds_no_clang_no_runtime_or_no_place_for_its_file()
    {
        var path = Path.Combine(root, "rt.ll");
        var empty = Path.Combine(root, "empty");
        Directory.CreateDirectory(empty);
        var note = OperatingSystem.IsWindows()
            ? $"looked for clang-23.exe and clang.exe on the path and in the LLVM installer directory, {Path.Combine(empty, "LLVM", "bin")}"
            : "looked for clang-23 and clang on the path";
        Assert.Equal(
            (1, "", $"error: no clang found\n  note: {note}\n  help: install LLVM 23\n"),
            Run(() => Clang.Find(empty, empty, OperatingSystem.IsWindows(), file => throw new InvalidOperationException($"asked {file}")), "runtime-ir", "-o", path));
        Assert.Equal(
            (1, "", "error: no runtime for this system\n  note: the runtime has a directory for 64-bit Linux and one for 64-bit Windows\n  help: build on 64-bit Linux or Windows\n"),
            RunFor(null, () => throw new InvalidOperationException("the search ran"), "runtime-ir", "-o", path));
        Assert.Equal(
            (1, "", $"error: the output is a directory\n  note: {empty} is a directory\n  help: name a file with -o\n"),
            Kurz("runtime-ir", "-o", empty));
        Assert.False(File.Exists(path), "a refused command wrote its file");
        var (code, output, error) = Kurz("runtime-ir", "-o", Path.Combine(root, "missing", "rt.ll"));
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith("error: the IR cannot be written\n  note: ", error, StringComparison.Ordinal);
        Assert.EndsWith("\n  help: name a file that can be written with -o\n", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Runtime_ir_with_an_object_fails_as_build_does_where_its_object_has_no_place_or_clang_does_not_build_it()
    {
        // the second form (section 2, issue 31): an object that is a directory, or in a directory that is not
        // there, refused before anything is written, as build refuses its output; a clang that does not start, the object's own failure
        var path = Path.Combine(root, "rt.ll");
        var empty = Path.Combine(root, "empty");
        Directory.CreateDirectory(empty);
        Assert.Equal(
            (1, "", $"error: the output is a directory\n  note: {empty} is a directory\n  help: name a file with --object\n"),
            Kurz("runtime-ir", "-o", path, "--object", empty));
        Assert.Equal(
            (1, "", $"error: the object would be written over by the IR\n  note: both are {path}\n  help: name another file with --object\n"),
            Kurz("runtime-ir", "-o", path, "--object", path));
        var missing = Path.Combine(root, "missing");
        Assert.Equal(
            (1, "", $"error: the output's directory does not exist\n  note: {missing} is not there\n  help: name a file in a directory that exists with --object\n"),
            Kurz("runtime-ir", "-o", path, "--object", Path.Combine(missing, "rt.o")));
        var (find, clang) = Found(); // an empty file named clang-23, which does not start
        var (code, output, error) = Run(find, "runtime-ir", "-o", path, "--object", Path.Combine(root, "rt.o"));
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith($"error: clang did not build the program\n  note: {clang} exited with -1 and wrote:\n", error, StringComparison.Ordinal);
        Assert.False(File.Exists(path), "a refused command wrote its file");
    }

    [Fact]
    public void Runtime_ir_with_an_object_leaves_no_object_where_its_text_cannot_be_written()
    {
        // the batch of issue 39: the object is compiled before the text is written, and a text that cannot be written takes the object
        // away, so that a command that fails leaves no object that a text of an earlier run names; the positive control, the same command
        // with a text that can be written, leaves its object
        var objectPath = Path.Combine(root, OperatingSystem.IsWindows() ? "rt.obj" : "rt.o");
        Assert.Equal((0, "", ""), Kurz("runtime-ir", "-o", Path.Combine(root, "rt.ll"), "--object", objectPath));
        Assert.True(File.Exists(objectPath), "the control left no object");
        var (code, output, error) = Kurz("runtime-ir", "-o", Path.Combine(root, "missing", "rt.ll"), "--object", objectPath);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith("error: the IR cannot be written\n  note: ", error, StringComparison.Ordinal);
        Assert.False(File.Exists(objectPath), "a command whose text could not be written left its object");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Runtime_ir_with_an_object_compiles_it_once_and_makes_linkable_there_alone_the_functions_a_program_calls(bool release)
    {
        // section 2: the text the object is compiled from, after a fifth line that names it by the SHA-256 of its bytes and its path
        // (assumed: the digest and its check; issue
        // 39), with the functions the harness's top-level code calls defined without
        // `internal` and `kz.main` declared; and the first form's text and a build's IR keep those functions internal, so that only the
        // second form changes what a module links
        var path = Path.Combine(root, "rt.ll");
        var objectPath = Path.Combine(root, OperatingSystem.IsWindows() ? "rt.obj" : "rt.o");
        string[] build = release ? ["--release"] : [];
        Assert.Equal((0, "", ""), Kurz(["runtime-ir", .. build, "-o", path, "--object", objectPath]));
        Assert.True(new FileInfo(objectPath).Length > 0, "the object is empty");
        var lines = File.ReadAllLines(path);
        Assert.Equal(release ? "; build: release" : "; build: test", lines[0]);
        Assert.StartsWith("; names: ", lines[3], StringComparison.Ordinal);
        Assert.Equal($"; object: {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(objectPath)))} {objectPath}", lines[4]);
        var first = Path.Combine(root, "first.ll");
        Assert.Equal((0, "", ""), Kurz(["runtime-ir", .. build, "-o", first]));
        var joined = File.ReadAllLines(first);
        // section 2 (issue 31): the line `; types:` after the line `; object:`, as the first form writes it after `; names:`
        Assert.StartsWith("; types: ", lines[5], StringComparison.Ordinal);
        Assert.Equal(joined[4], lines[5]);
        var runtime = Builder.CheckRuntime(Builder.HostTarget ?? throw new InvalidOperationException("the runtime has no directory for this system"));
        var emitted = Toolchain.Lines(Command.Harness(runtime, testBuild: !release).Program!.Ir);
        foreach (var name in new[]
        {
            "rt.common.Print.", "rt.common.TextOfLong.", "rt.common.TextOfULong.", "rt.common.Raise.", "rt.common.Same.", "rt.common.AllocateString.", "rt.common.DigitCount.", "rt.common.WriteDigits.",
            "std.StringTakeOver.", "release.string\"", "retain.string\"", "rt.common.FormatHex.", "rt.common.FormatLong.", "rt.common.FormatULong.", "rt.common.Order.", "std.Find.",
            "std.FindShort.", "std.FindInt.", "std.FindLong.", "std.BytesAt.", "std.SubstringCut.", "rt.common.NotCharBoundary.", "piece.string\"", "std.TrimStart.", "std.TrimEnd.",
            "rt.common.TextOfChar.", "std.Utf8.", "std.RunStart.", "std.RunEnd.", "std.AsciiCase.", "rt.sys.FileSize.",
            "rt.common.Allocate.", "rt.common.AllocationFailed.", "rt.common.ListText.", "rt.common.Utf8Invalid.", "rt.common.Utf8Lossy.", "std.Free.",
            "std.ListCount.", "std.ListItems.", "std.ListRetain.", "std.ListRelease.", "std.ListFree.", "std.ListHasRoom.", "std.ListShared.",
            "std.ListGrow.", "std.ListCopy.", "std.ListPush.", "std.ListShorten.", "std.ListClear.", "std.ListOf.", "std.ListAllocate.",
            "std.TextsAlike.", "std.TextHeads.", "std.TextsPlaced.", "std.TextsTied.", "std.KeySpan.", "std.PlacedByKey.", "std.KeyHeads.", "std.HeadsTied.", "std.PlacesByBits.", "std.HeadsToTexts.",
            "std.ListTakeOver.", "std.ListString.", "std.ListStringCount.", "std.StringList.", "rt.sys.Arguments.", "rt.common.InvalidArgument.", "rt.sys.Exit.", "rt.sys.MonotonicNow.",
            "rt.common.CPath.", "rt.common.FreePath.", "file.read.all\"", "rt.sys.ErrorKind.", "rt.sys.ErrorCode.", "rt.common.WaitCut.",
            "retain.File\"", "release.File\"", "enter.handle\"", "leave.handle\"", "close.handle\"", "woken.socket\"", "lock.reader\"", "unlock.reader\"",
            "rt.sys.SocketErrorKind.", OperatingSystem.IsWindows() ? "rt.sys.ReadHandle." : "rt.sys.ReadFile.", "rt.sys.Seek.", "rt.sys.Listen.", "rt.sys.Accept.", "rt.sys.Connect.", "rt.sys.ConnectWithin.",
            "rt.sys.FirstNote.", "std.UnderTest.", "std.HeldBytes.", "rt.sys.SetTimeout.", "rt.sys.ShutdownWrite.", "std.PlacesHeld.", "std.PlaceKept.", "std.PlaceLeft.", "rt.common.HandleMoved.", "rt.common.StreamSplit.", "rt.common.InputStarts.", "rt.sys.SetNoDelay.", "rt.sys.WatchNew.", "rt.sys.WatchAdded.", "rt.sys.WatchTaken.", "rt.sys.WatchEnded.", "rt.sys.WatchErrorKind.", "rt.sys.WriteWithin.", "std.CodePointAt.", "std.CodePointList.", "std.CodePoints.", "std.CodePointStart.", "std.UnicodeCase.", "rt.common.CopyAfter.", "rt.common.RunTests.", "rt.common.HeldShown.", "rt.common.Advance.", "rt.common.Ahead.", "rt.common.HandleListed.", "std.HandleUnlisted.", "std.BytesReserve.",
            "lines.pull\"", "stdin.pull\"", "read.rest\"", "rt.common.StdinAllocate.", "rt.common.StdinFree.", "rt.common.StdinWaits.", "rt.common.StdinWaited.", "std.ParseInteger.", "parse.double\"", "parse.float\"",
            "rt.sys.DeleteFile.", "rt.sys.RenameFile.", "rt.sys.FileExists.", "rt.sys.FileModified.", "rt.sys.EntryKind.", "rt.sys.LinkTarget.", "rt.sys.CreateLink.", "rt.sys.ModeOf.", "rt.sys.SetMode.", "rt.sys.StatModeAt.", "rt.sys.CreateDirectories.", "rt.sys.CreateDirectory.", "rt.sys.ListDirectory.", "rt.sys.DeleteDirectory.", "std.FileReadAllLines.", "rt.sys.Variable.", "rt.common.Slept.", "rt.common.SignalNext.", "rt.common.KeyTaken.", "rt.sys.IsTerminal.", "rt.common.ScreenClear.", "std.HexDecode.",
            "std.HexDecodeHidden.", "rt.sys.OpenOrCreateFile.", "rt.sys.CreateNewFile.", "rt.sys.FlushFile.", "rt.sys.FlushDirectory.", "rt.common.FileLocked.",
            "std.Sha256Hash.", "std.HexEncode.", "std.Join.", "std.Split.", "std.Replace.", "std.ListHasRoomFor.", "std.ListReserve.", "std.BytesEnd.", "std.BytesAdded.", "rt.common.CommandNew.", "rt.common.CommandArgs.", "rt.common.CommandInput.", "rt.common.CommandInputText.", "rt.common.CommandAdd.", "rt.common.CommandStream.", "rt.common.CommandTimeout.", "rt.sys.CommandOutput.", "rt.sys.CommandStatus.", "rt.sys.CommandSpawn.", "rt.sys.SpawnFailure.", "rt.sys.ChildWait.", "rt.sys.ChildWaitWithOutput.", "rt.sys.ChildKill.", "try.reader\"", "release.ChildProcess\"", "rt.sys.OpenFile.", OperatingSystem.IsWindows() ? "rt.sys.WriteHandle." : "rt.sys.WriteFile.", "rt.sys.CloseFile.",
            "std.MapKeys.", "rt.common.RandomFailed.", "std.MapNew.", "std.MapHash.", "std.MapFastHash.", "std.MapRoom.", "std.MapControl.",
            "std.MapSlots.", "std.MapFull.", "std.MapLongLookup.", "std.MapRehashMark.", "std.MapRehashPlace.", "std.MapEmpty.", "std.MapAdded.", "std.MapTripped.",
            "std.MapSwitched.", "std.MapGrow.", "std.MapGrown.", "std.MapCount.", "std.MapRetain.", "std.MapRelease.", "std.MapFree.",
            "std.MapShared.", "std.MapCopy.", "std.MapErase.", "std.MapClear.", "std.MapWalk.", "std.HashStart.", "std.HashWord.", "std.HashEnd.",
            "rt.common.TextOfDouble.", "rt.common.TextOfFloat.", "rt.common.FormatDouble.", "rt.common.FormatFloat.", "rt.common.TextOfDuration.",
            "rt.common.DecimalAdd.", "rt.common.DecimalMultiply.", "rt.common.DecimalDivide.", "rt.common.DecimalRemainder.", "rt.common.DecimalCompare.",
            "rt.common.DecimalFromDouble.", "rt.common.DecimalToDouble.", "rt.common.DecimalTruncate.", "rt.common.TextOfDecimal.", "std.ParseTimestamp.", "rt.common.FormatDecimal.", "std.ParseDecimal.",
            "rt.sys.Now.", "rt.sys.Cores.", "rt.sys.CurrentDirectory.", "rt.sys.ProcessPath.", "std.PathFolder.", "std.PathName.", "std.PathExtension.", "std.PathCombined.", "rt.common.TextOfTimestamp.", "rt.common.Throw.", "rt.common.CopyWeak.", "rt.common.PerFind.", "rt.common.PerStarted.",
            "rt.common.PerBuilt.", "rt.common.Thrown.", "rt.common.Decide.", "rt.common.Escalates.", "rt.common.TextAt.", "rt.common.ChainText.",
            "rt.common.InputChar.", "rt.common.InputDecimal.", "rt.common.InputDrawn.", "rt.common.InputDuration.", "rt.common.InputEnter.", "rt.common.InputEntries.", "rt.common.InputEntry.", "rt.common.InputLeave.",
            "rt.common.InputMore.", "rt.common.InputNext.", "rt.common.InputPick.", "rt.common.InputReal.", "rt.common.InputsBegin.", "rt.common.InputsFailed.", "rt.common.InputsGiven.", "rt.common.InputsPath.",
            "rt.common.InputsRun.", "rt.common.InputsStart.", "rt.common.SeedRead.", "rt.common.FuzzCounted.", "rt.common.Explored.", "rt.common.ChoicesFailed.", "rt.common.Preempted.", "rt.common.InputString.", "rt.common.InputText.", "rt.common.InputTyped.", "rt.common.InputTypedEnd.", "rt.common.InputWhole.",
            "rt.common.AttemptNew.", "rt.common.Attempted.", "rt.common.ChildrenEnded.", "rt.common.PendingLeft.",
            "rt.common.LogEnabled.", "rt.common.LogQuoted.", "rt.common.LogLine.", "rt.common.LayoutWritten.", "rt.common.LayoutRead.",
            "rt.common.ValueBytes.", "rt.common.ValueDrain.", "rt.common.ValueEnd.", "rt.common.ValueLater.", "rt.common.ValueMark.", "rt.common.ValueNext.", "rt.common.ValuePart.", "rt.common.ValuePut.",
            "rt.common.ValuesFailed.", "rt.common.ValuesFrom.", "rt.common.ValuesMode.", "rt.common.ValueStart.", "rt.common.ValueTake.", "rt.common.Finish.", "rt.sys.OpenOwnFile.", "rt.sys.OwnGroup.",
        }.Concat(Hashes).Concat(Mathematics).Concat(OperatingSystem.IsWindows() ? ["rt.sys.FineTimers."] : Array.Empty<string>()))
        {
            bool Defines(string l) => l.StartsWith("define ", StringComparison.Ordinal) && l.Contains($"@\"{name}", StringComparison.Ordinal)
                && !l.Contains(".for.", StringComparison.Ordinal); // a copy for a set of features (R18) is no second definition
            Assert.DoesNotContain("define internal ", Assert.Single(lines, Defines), StringComparison.Ordinal);
            Assert.StartsWith("define internal ", Assert.Single(joined, Defines), StringComparison.Ordinal);
            Assert.StartsWith("define internal ", Assert.Single(emitted, Defines), StringComparison.Ordinal);
        }

        // R18: the word of the CPU's features, which the test of an intrinsic's class in the other module loads; 64-bit Arm has none
        var words = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 1 : 0;
        Assert.Equal(words, lines.Count(l => l == "@kz.cpu = global i64 0"));
        Assert.Equal(words, joined.Count(l => l == "@kz.cpu = internal global i64 0"));

        // U24: the lowest level the runtime logs, which the start of a program with an actor stores
        Assert.Equal(1, lines.Count(l => l == "@kz.log.lowest = global i32 6"));
        Assert.Equal(1, joined.Count(l => l == "@kz.log.lowest = internal global i32 6"));

        // nothing else differs: the second form's text is the first's with the object's line, those definitions, the words `@kz.cpu` and
        // `@kz.log.lowest` and kz.main's declaration, and of each function its first line alone (issue K961) and of the numbered metadata the nodes its two named lines name (issue K1008), without
        // the functions and globals that stay internal or private, which no other module can name (issue 31): stage 1 reads that text for every program, and nothing else of it
        static string? Node(string line) => Regex.Match(line, "^![0-9]+(?= = )") is { Success: true } node ? node.Value : null;
        static IEnumerable<string> Names(IEnumerable<string> of, string line) => of.Where(l => l.StartsWith(line, StringComparison.Ordinal)).SelectMany(l => Regex.Matches(l, "![0-9]+")).Select(m => m.Value);
        var flags = Names(joined, "!llvm.module.flags = ").ToList();
        var named = Names(joined, "!llvm.dbg.cu = ").Concat(flags).ToHashSet(StringComparer.Ordinal);
        Assert.Equal((!release, !release), (named.Count > 1, joined.Count(l => Node(l) is not null) > 1000)); // the runtime of a release build has no line tables
        Assert.Equal(named.Order(StringComparer.Ordinal), lines.Select(Node).OfType<string>().Order(StringComparer.Ordinal));
        Assert.All(flags, f => Assert.Equal([f], Names(lines, f + " = "))); // stage 1 copies a flag's node into its own module, so it names no other node
        var heads = new List<string>();
        var inside = false;
        foreach (var line in joined)
        {
            if (!inside && (Node(line) is not { } id || named.Contains(id)))
            {
                heads.Add(line);
            }

            inside = inside ? line != "}" : line.StartsWith("define ", StringComparison.Ordinal);
        }

        Assert.False(inside, "a function of the first form's text has no closing brace");
        Assert.True(heads.Count * 2 < joined.Length, "the first form's text holds no bodies");
        Assert.Equal(1, lines.Count(l => l == "declare void @kz.main()"));
        var linkable = lines.Where((l, i) => i != 4 && l != "declare void @kz.main()").Select(l => (l.StartsWith("define ", StringComparison.Ordinal) && !l.StartsWith("define i32 @main(", StringComparison.Ordinal) ? "define internal " + l["define ".Length..] : l)
            .Replace("@kz.cpu = global ", "@kz.cpu = internal global ", StringComparison.Ordinal)
            .Replace("@kz.log.lowest = global ", "@kz.log.lowest = internal global ", StringComparison.Ordinal)).ToList();
        var made = linkable.ToHashSet(StringComparer.Ordinal);
        static bool Own(string line) => Regex.IsMatch(line, "^(define internal |@(\"[^\"]+\"|[\\w.$]+) = (internal|private) )");
        Assert.Equal(heads.Where(l => !Own(l) || made.Contains(l)), linkable);
        Assert.DoesNotContain(lines, l => Own(l));
        Assert.True(heads.Count(l => Own(l) && !made.Contains(l)) > 100, "the object made more than the functions a program calls linkable");
    }

    [Fact]
    public void Build_on_a_machine_the_runtime_has_no_directory_for_is_the_commands_own_failure()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        Assert.Equal(
            (1, "", "error: no runtime for this system\n  note: the runtime has a directory for 64-bit Linux and one for 64-bit Windows\n  help: build on 64-bit Linux or Windows\n"),
            RunFor(null, () => throw new InvalidOperationException("the search ran"), "build", source));
    }

    [Theory]
    [InlineData(Architecture.X64, true, false, Target.Windows)]
    [InlineData(Architecture.Arm64, true, false, Target.Windows)]
    [InlineData(Architecture.X64, false, true, Target.Linux)]
    [InlineData(Architecture.Arm64, false, true, Target.Linux)]
    [InlineData(Architecture.X86, false, true, null)] // a 32-bit machine: a pointer is not 8 bytes, nor C's size_t a long
    [InlineData(Architecture.Arm, true, false, null)]
    [InlineData(Architecture.X64, false, false, null)] // a system the runtime has no directory for
    public void The_target_is_a_64_bit_Linux_or_Windows_machine(Architecture architecture, bool windows, bool linux, Target? target) =>
        Assert.Equal(target, Builder.TargetFor(architecture, windows, linux));

    [Fact]
    public void Build_with_a_clang_that_does_not_build_writes_what_it_wrote_and_exits_1()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        var (find, path) = Found(); // an empty file named clang-23, which does not start
        var (code, output, error) = Run(find, "build", source);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith($"error: clang did not build the program\n  note: {path} exited with -1 and wrote:\n    ", error, StringComparison.Ordinal);
        Assert.EndsWith("\n  help: check that the clang found runs; the compiler accepted the program, so a clang that runs and fails on it is the compiler's defect\n", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_of_a_source_that_is_not_there_is_the_commands_own_failure()
    {
        var (code, output, error) = Kurz("build", Path.Combine(root, "missing.kz"));
        Assert.Equal((1, ""), (code, output));
        Assert.Matches(@"^error: the source cannot be read\n  note: .+\n  help: name a Kurz source file that can be read\n$", error);
    }

    [Fact]
    public void Build_with_a_refused_clang_writes_the_search_once_the_program_was_accepted_and_exits_1()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        var search = new ClangSearch(null, Path.Combine(root, "clang"), "20.1.2", ["clang-23 on the path", "clang on the path"]);
        Assert.Equal(
            (1, "", $"error: clang 20.1.2 is not LLVM 23\n  note: found at {Path.Combine(root, "clang")}\n  help: install LLVM 23, ahead of this clang on the path\n"),
            Run(() => search, "build", source));

        // a program the compiler refuses gets its lines and no search
        File.WriteAllText(source, "print(y)\n");
        var (code, output, error) = Run(() => throw new InvalidOperationException("the search ran"), "build", source);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith($"{source}:1: unknown-name: ", error, StringComparison.Ordinal);
    }

    /// <summary>
    /// Holds what <c>--timings</c> wrote (section 2): a line for each of the seven phases in their order and a line of the total, each a
    /// time in milliseconds with one decimal and no sign, so at least 0, the total the sum of the seven as written: the shape, the minimum
    /// and the sum. No rule fixes the time of a phase, so the test names no window of it.
    /// </summary>
    private static void HoldTimes(string written)
    {
        Assert.EndsWith("\n", written, StringComparison.Ordinal);
        string[] names = ["read", "lex", "parse", "check", "emit", "compile", "link", "total"];
        var lines = written[..^1].Split('\n');
        Assert.Equal(names.Length, lines.Length);
        var tenths = lines.Zip(names, (line, name) =>
        {
            var match = Regex.Match(line, $@"^{name} (\d+)\.(\d) ms$");
            Assert.True(match.Success, written);
            return (long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * 10) + long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        }).ToList();
        Assert.Equal(tenths[^1], tenths.SkipLast(1).Sum());
    }

    /// <summary>A search that finds the clang of this machine, whose builds give <paramref name="watch"/> the arguments of each call of clang.</summary>
    private static Func<ClangSearch> Watched(Action<IReadOnlyList<string>> watch)
    {
        var clang = (Clang.Find().Found ?? throw new InvalidOperationException("no clang of the pinned major found")).Watched(watch);
        return () => new ClangSearch(clang, clang.Path, clang.Version, []);
    }

    [Fact]
    public void Build_with_timings_writes_the_time_of_each_of_its_seven_phases_and_their_total_after_the_lines_of_report()
    {
        // section 2 (the flag and its seven phases; assumed there: the words of the rows, milliseconds with one decimal, the
        // total the sum of the rows, the flag where `--release` stands); without the flag, the control, the report's line alone
        var source = Path.Combine(root, "timed.kz");
        File.WriteAllText(source, "cache users<int, string> for 5min\n\nprint(cached users[1] { \"a\" })\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "timed.exe" : "timed");
        const string report = "cache users (line 1): key int, value string, bound 10000 entries; a hit copies the value\n";
        Assert.Equal((0, report, ""), Kurz("build", "--report", source, "-o", output));
        var (code, written, error) = Kurz("build", "--timings", "--report", source, "-o", output);
        Assert.Equal((0, ""), (code, error));
        Assert.StartsWith(report, written, StringComparison.Ordinal);
        HoldTimes(written[report.Length..]);
        Assert.Equal((0, "a\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
        var (after, times, none) = Kurz("build", source, "-o", output, "--timings"); // after the file and its output, as `--release` stands
        Assert.Equal((0, ""), (after, none));
        HoldTimes(times);
    }

    [Fact]
    public void Build_with_timings_writes_no_time_for_a_build_that_failed()
    {
        // section 2: a program the compiler refuses and a clang that does not build get their error and no time; the program accepted and
        // built, the control, gets its times
        var source = Path.Combine(root, "failed.kz");
        File.WriteAllText(source, "print(y)\n");
        var (code, output, error) = Kurz("build", "--timings", source);
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith($"{source}:1: unknown-name: ", error, StringComparison.Ordinal);
        File.WriteAllText(source, "print(1)\n");
        var (find, path) = Found(); // an empty file named clang-23, which does not start
        var (failed, none, said) = Run(find, "build", "--timings", source);
        Assert.Equal((1, ""), (failed, none));
        Assert.StartsWith($"error: clang did not build the program\n  note: {path} exited with -1 and wrote:\n", said, StringComparison.Ordinal);
        var (built, times, quiet) = Run(Clang.Find, "build", "--timings", source);
        Assert.Equal((0, ""), (built, quiet));
        HoldTimes(times);
    }

    [Fact]
    public void Build_calls_clang_once_and_under_timings_twice_the_ir_to_an_object_then_the_link()
    {
        // section 2: without the flag the one call, the IR on clang's standard input to the executable, the control; with it the IR to an
        // object, then the object to the executable
        var source = Path.Combine(root, "calls.kz");
        File.WriteAllText(source, "print(\"called\")\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "calls.exe" : "calls");
        var calls = new List<List<string>>();
        var find = Watched(a => calls.Add([.. a]));
        Assert.Equal((0, "", ""), Run(find, "build", source, "-o", output));
        var once = Assert.Single(calls);
        Assert.Contains(" -x ir - ", $" {string.Join(' ', once)} ", StringComparison.Ordinal);
        Assert.DoesNotContain("-c", once);
        Assert.Equal(output, once[once.IndexOf("-o") + 1]);
        Assert.Equal((0, "called\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
        calls.Clear();
        File.Delete(output);
        var (code, times, error) = Run(find, "build", "--timings", source, "-o", output);
        Assert.Equal((0, ""), (code, error));
        HoldTimes(times);
        Assert.Equal(2, calls.Count);
        var (compile, link) = (calls[0], calls[1]);
        Assert.Contains(" -c -x ir - ", $" {string.Join(' ', compile)} ", StringComparison.Ordinal);
        Assert.Equal(compile[compile.IndexOf("-o") + 1], link[0]);
        Assert.DoesNotContain("-x", link);
        Assert.Equal(output, link[link.IndexOf("-o") + 1]);
        Assert.Equal((0, "called\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void The_object_of_a_build_under_timings_stands_in_the_builds_own_place_and_goes_with_it()
    {
        // section 2 (the object in the build's own place), so that no file of the build stays
        // (knowledge/a-run-of-the-suite-keeps-only-what-its-tests-run.md): the object is there when the link starts, the control, beside
        // neither the source nor the output, and neither it nor its directory is there once the command ended
        var source = Path.Combine(root, "object.kz");
        File.WriteAllText(source, "print(1)\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "object.exe" : "object");
        var links = new List<(string Object, bool There)>();
        var find = Watched(a =>
        {
            if (!a.Contains("-c"))
            {
                links.Add((a[0], File.Exists(a[0])));
            }
        });
        Assert.Equal(0, Run(find, "build", "--timings", source, "-o", output).Code);
        var (objectFile, there) = Assert.Single(links);
        Assert.True(there, objectFile);
        Assert.NotEqual(root, Path.GetDirectoryName(objectFile));
        Assert.False(File.Exists(objectFile), objectFile);
        Assert.False(Directory.Exists(Path.GetDirectoryName(objectFile)), objectFile);
    }

    [Fact]
    public void Build_with_fine_timers_links_winmm_on_windows_and_calls_clang_as_without_it_elsewhere()
    {
        // section 6 (assumed there: a flag of `build`, where `--release` stands): the program built under the flag runs as it does without
        // it; on Windows the link names `winmm`, whose `timeBeginPeriod` the program calls at its start, and the build without the flag,
        // the control, names none; on another system the call of clang is the call of the build without the flag
        var source = Path.Combine(root, "fine.kz");
        File.WriteAllText(source, "print(\"fine\")\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "fine.exe" : "fine");
        var calls = new List<List<string>>();
        var find = Watched(a => calls.Add([.. a]));
        Assert.Equal((0, "", ""), Run(find, "build", "--fine-timers", source, "-o", output));
        Assert.Equal((0, "fine\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
        Assert.Equal((0, "", ""), Run(find, "build", source, "-o", output, "--fine-timers")); // after the file and its output
        Assert.Equal((0, "", ""), Run(find, "build", source, "-o", output));
        Assert.Equal(3, calls.Count);
        Assert.Equal(OperatingSystem.IsWindows(), calls[0].Contains("-lwinmm"));
        Assert.Equal(calls[0], calls[1]);
        Assert.DoesNotContain("-lwinmm", calls[2]);
        Assert.Equal(OperatingSystem.IsWindows(), !calls[0].SequenceEqual(calls[2]));
    }

    [Fact]
    public void A_write_of_the_times_that_fails_is_ignored_and_the_build_keeps_its_exit_code()
    {
        // section 2 (assumed there): the write was tried, the control, and failed, and the
        // command ends with 0 and writes nothing about it
        var source = Path.Combine(root, "write.kz");
        File.WriteAllText(source, "print(1)\n");
        using var output = new Refusing();
        using var error = new StringWriter();
        Assert.Equal(0, Command.Run(["build", "--timings", source], output, error));
        Assert.Equal((1, ""), (output.Tried, error.ToString()));
    }

    /// <summary>A stream whose every write fails, as one on a full device does, with the exception given.</summary>
    private sealed class Refusing(Exception? with = null) : StringWriter
    {
        public int Tried { get; private set; }

        public override void Write(string? value)
        {
            Tried++;
            throw with ?? new IOException("the pipe is closed");
        }
    }

    /// <summary>What .NET throws at a write to a descriptor that is closed (<c>EBADF</c>), and, for another number, at one the process has no right to.</summary>
    private static UnauthorizedAccessException NoRight(int number, string said) => new("Access to the path is denied.", new IOException(said, number));

    [Fact]
    public void An_output_that_takes_no_bytes_ends_the_report_and_the_version_with_the_command_s_error_and_1_and_a_closed_one_counts_as_written()
    {
        // section 2 (assumed there), issue K1060: the report's write, after the program was built, and the version's; as `print`, whose write
        // the system refuses, is `print-failed` (section 6), while its error 9, a closed descriptor, counts as written (section 12)
        var source = Path.Combine(root, "report.kz");
        var built = Path.Combine(root, "report");
        File.WriteAllText(source, "cache users<int, string> for 5min\n\nprint(1)\n");
        static string Said(string note, string stands) => $"error: standard output takes no bytes\n  note: {note}\n  help: check where standard output is sent{stands}\n";
        (int Code, int Tried, string Error) Under(Exception? with, params string[] arguments)
        {
            using var output = new Refusing(with);
            using var error = new StringWriter();
            return (Command.Run(arguments, output, error), output.Tried, error.ToString());
        }

        Assert.Equal((1, 1, Said("the pipe is closed", "; the program was built")), Under(null, "build", "--report", "--timings", source, "-o", built));
        Assert.True(File.Exists(OperatingSystem.IsWindows() ? built + ".exe" : built) || File.Exists(built));
        Assert.Equal((1, 1, Said("the pipe is closed", "")), Under(null, "--version"));
        Assert.Equal((1, 1, Said("Operation not permitted", "")), Under(NoRight(1, "Operation not permitted"), "--version", "--verbose"));
        Assert.Equal((0, 1, ""), Under(NoRight(9, "Bad file descriptor"), "--version"));
        Assert.Equal((0, 2, ""), Under(NoRight(9, "Bad file descriptor"), "build", "--report", "--timings", source, "-o", built)); // the report's lines, then the times
        Assert.Equal((0, 1, ""), Under(NoRight(1, "Operation not permitted"), "build", "--timings", source, "-o", built)); // ignored, as section 2 has it
    }

    [Fact]
    public void A_standard_error_that_takes_no_bytes_loses_the_lines_alone_and_the_exit_code_stands()
    {
        var source = Path.Combine(root, "refused.kz");
        File.WriteAllText(source, "print(nope)\n");
        using var output = new StringWriter();
        using var error = new Refusing();
        Assert.Equal((1, ""), (Command.Run(["build", source], output, error), output.ToString()));
        Assert.Equal(1, error.Tried); // the control: the line of the error was written there
        using var closed = new Refusing(NoRight(9, "Bad file descriptor"));
        Assert.Equal((1, 1), (Command.Run(["frob"], output, closed), closed.Tried));
    }

    [Theory]
    [InlineData]
    [InlineData("build")]
    [InlineData("build", "a.kz", "b.kz")]
    [InlineData("build", "--release", "--release", "a.kz")]
    [InlineData("build", "--lines", "--lines", "a.kz")]
    [InlineData("build", "a.kz", "-o")]
    [InlineData("build", "--fast", "a.kz")]
    [InlineData("--version", "--release")]
    [InlineData("--Version")]
    [InlineData("--verbose")]
    [InlineData("--version", "--verbose", "--verbose")]
    [InlineData("run")]
    [InlineData("run", "a.kz", "b.kz")]
    [InlineData("run", "--release", "--release", "a.kz")]
    [InlineData("run", "--lines", "--lines", "a.kz")]
    [InlineData("run", "a.kz", "-o", "out")]
    [InlineData("run", "--", "a.kz")]
    [InlineData("run", "--release", "--", "a.kz")]
    [InlineData("exec")]
    [InlineData("exec", "--release")]
    [InlineData("exec", "print(1)", "print(2)")]
    [InlineData("exec", "print(1)", "--release")]
    [InlineData("exec", "--lines")]
    [InlineData("exec", "--release", "--lines")]
    [InlineData("exec", "--lines", "--lines", "print(1)")]
    [InlineData("exec", "print(1)", "--lines")]
    [InlineData("exec", "--", "print(1)")]
    [InlineData("exec", "print(1)", "a", "--", "b")]
    [InlineData("build", "--cpu", "a.kz")] // the option takes the next word as its name
    [InlineData("build", "a.kz", "--cpu")]
    [InlineData("build", "--cpu", "native", "--cpu", "native", "a.kz")]
    [InlineData("run", "a.kz", "--cpu")]
    [InlineData("run", "--cpu", "native", "--cpu", "native", "a.kz")]
    [InlineData("run", "--cpu", "--", "a.kz")]
    [InlineData("exec", "--cpu", "print(1)")]
    [InlineData("exec", "--cpu", "native")]
    [InlineData("exec", "--cpu", "native", "--cpu", "native", "print(1)")]
    [InlineData("exec", "print(1)", "--cpu", "native")]
    [InlineData("build", "--allocator", "a.kz")]
    [InlineData("build", "a.kz", "--allocator")]
    [InlineData("build", "--allocator", "fenced", "--allocator", "counted", "a.kz")]
    [InlineData("build", "--allocator", "counted", "--limit", "1", "--limit", "2", "a.kz")]
    [InlineData("build", "a.kz", "--allocator", "counted", "--limit")]
    [InlineData("run", "a.kz", "--allocator")]
    [InlineData("run", "--allocator", "fenced", "--allocator", "fenced", "a.kz")]
    [InlineData("exec", "--allocator", "print(1)")]
    [InlineData("exec", "--allocator", "counted")]
    [InlineData("exec", "--limit", "9")]
    [InlineData("exec", "print(1)", "--allocator", "fenced")]
    [InlineData("test", "a.kz", "--allocator", "fenced")]
    [InlineData("test", "--allocator", "fenced")]
    [InlineData("build", "--limit", "1", "a.kz")] // Y12: a limit is of a counted build alone
    [InlineData("run", "--limit", "1", "a.kz")]
    [InlineData("exec", "--limit", "1", "print(1)")]
    [InlineData("test", "--limit", "1", "a.kz")]
    [InlineData("build", "--allocator", "fenced", "--limit", "1", "a.kz")]
    [InlineData("test", "--limit", "0", "a.kz")]
    [InlineData("test")]
    [InlineData("test", "a.kz", "--")] // Y2, F17: a test reads no `args`, so `test` takes no word for the program
    [InlineData("test", "a.kz", "--", "x")]
    [InlineData("test", "a.kz", "b.kz")]
    [InlineData("test", "--release", "--release", "a.kz")]
    [InlineData("test", "a.kz", "--cpu")]
    [InlineData("test", "--seed", "1", "--seed", "1", "a.kz")] // Y11: `--seed` once, and a value after it
    [InlineData("test", "--seed", "1", "--seed", "x", "a.kz")] // Y11: the words read left to right, the second `--seed` the usage's before its value
    [InlineData("test", "a.kz", "--seed")]
    [InlineData("test", "--seed")] // Y11: a `--seed` that is the last word, before any file
    [InlineData("test", "a.kz", "--seed", "1")] // Y2, Y11: an option after the file is the usage's
    [InlineData("test", "a.kz", "--release")]
    [InlineData("test", "--jobs", "1", "--jobs", "1", "a.kz")] // Y12: `--jobs` once, before the file, and a value after it
    [InlineData("test", "a.kz", "--jobs", "1")]
    [InlineData("test", "--jobs")]
    [InlineData("test", "--filter", "a", "--filter", "b", "a.kz")] // Y18: `--filter` and `--format` once, `--allow-skips` once, each before the file
    [InlineData("test", "--filter")]
    [InlineData("test", "a.kz", "--filter", "a")]
    [InlineData("test", "--only")]
    [InlineData("test", "a.kz", "--only", "slow")]
    [InlineData("test", "--exclude")]
    [InlineData("test", "a.kz", "--exclude", "slow")]
    [InlineData("test", "--allow-skips", "--allow-skips", "a.kz")]
    [InlineData("test", "--accept", "--accept", "a.kz")] // Y20: `--accept` once, before the file, and of `test` alone
    [InlineData("test", "a.kz", "--accept")]
    [InlineData("run", "--accept", "a.kz")]
    [InlineData("test", "a.kz", "--allow-skips")]
    [InlineData("test", "--format", "json", "--format", "json", "a.kz")]
    [InlineData("test", "--format")]
    [InlineData("test", "a.kz", "--format", "json")]
    [InlineData("run", "--filter", "a", "a.kz")] // Y18: the options that pick tests and their form are `test`'s alone
    [InlineData("run", "--allow-skips", "a.kz")]
    [InlineData("build", "--format", "json", "a.kz")]
    [InlineData("exec", "--only", "slow", "print(1)")]
    [InlineData("run", "--jobs", "1", "a.kz")] // Y12: the count of processes is `test`'s alone
    [InlineData("run", "--seed", "1", "a.kz")] // Y11: the seed is `test`'s alone
    [InlineData("build", "--seed", "1", "a.kz")]
    [InlineData("exec", "--seed", "1", "print(1)")]
    [InlineData("build", "--warnings-as-errors", "--warnings-as-errors", "a.kz")] // E8: the flag once, before the file or the text
    [InlineData("run", "--warnings-as-errors", "--warnings-as-errors", "a.kz")]
    [InlineData("exec", "--warnings-as-errors")]
    [InlineData("test", "a.kz", "--warnings-as-errors")]
    [InlineData("build", "--timings", "--timings", "a.kz")] // section 2: the flag once, where `--release` stands, and `build`'s alone
    [InlineData("build", "a.kz", "--timings", "--timings")]
    [InlineData("run", "--timings", "a.kz")]
    [InlineData("run", "a.kz", "--timings")]
    [InlineData("exec", "--timings", "print(1)")]
    [InlineData("exec", "print(1)", "--timings")]
    [InlineData("test", "--timings", "a.kz")]
    [InlineData("build", "--fine-timers", "--fine-timers", "a.kz")] // section 6: the flag once, and `build`'s alone
    [InlineData("run", "--fine-timers", "a.kz")]
    [InlineData("exec", "--fine-timers", "print(1)")]
    [InlineData("test", "--fine-timers", "a.kz")]
    [InlineData("runtime-ir")] // the output by -o alone, once, and no file to read
    [InlineData("runtime-ir", "-o")]
    [InlineData("runtime-ir", "--release")]
    [InlineData("runtime-ir", "--release", "--release", "-o", "rt.ll")]
    [InlineData("runtime-ir", "-o", "a.ll", "-o", "b.ll")]
    [InlineData("runtime-ir", "a.kz", "-o", "rt.ll")]
    [InlineData("runtime-ir", "--lines", "-o", "rt.ll")]
    [InlineData("runtime-ir", "-o", "rt.ll", "--object")] // the object by --object, once, beside -o
    [InlineData("runtime-ir", "--object", "rt.o")]
    [InlineData("runtime-ir", "-o", "rt.ll", "--object", "a.o", "--object", "b.o")]
    [InlineData("build", "a.kz", "--target")] // the machine by its name, once, of a build and of the runtime's object
    [InlineData("build", "--target", "linux-arm64", "--target", "linux-arm64", "a.kz")]
    [InlineData("run", "--target", "linux-arm64", "a.kz")]
    [InlineData("exec", "--target", "linux-arm64", "print(1)")]
    [InlineData("test", "--target", "linux-arm64", "a.kz")]
    [InlineData("runtime-ir", "-o", "rt.ll", "--target", "linux-arm64")]
    [InlineData("runtime-ir", "-o", "rt.ll", "--object", "a.o", "--target")]
    [InlineData("build", "--report", "copies", "--report", "copies", "a.kz")] // each report once, of a build alone (E10)
    [InlineData("build", "--report", "copies", "--report", "copies")] // and the second word is no folder
    [InlineData("run", "--report", "copies", "a.kz")]
    [InlineData("test", "--report", "copies", "a.kz")]
    [InlineData("exec", "--report", "copies", "print(1)")]
    public void A_command_line_the_command_cannot_read_gets_the_usage_and_exit_1(params string[] arguments) =>
        Assert.Equal(
            (1, "", "usage: kurz --version [--verbose]\n       kurz build [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--report] [--report copies] [--timings] [--fine-timers] [--target <name>] [<file.kz or folder>] [-o <output>]\n"
                + "       kurz run [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [<file.kz or folder>] [-- <argument>...]\n"
                + "       kurz exec [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] \"<program text>\" [-- <argument>...]\n"
                + "       kurz test [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--seed <N>] [--seeds <N>] [--inputs <N>] [--fuzz <time>] [--explore [<N>]] [--max-schedules <N>] [--schedule <text>] [--jobs <N>] [--filter <part>] [--only <tag>]... [--exclude <tag>]... [--allow-skips] [--accept] [--mutate] [--watch] [--changed] [--coverage [--lcov <file>] [--html <folder>]] [--format text|json] [<file.kz or folder>]\n"
                + "       kurz runtime-ir [--release] -o <file.ll> [--object <file.o> [--target <name>]]\n"
                + "       run and exec pass the words after -- to the program\n"
                + "       a folder that holds project.kz is one program of its .kz files, and the current folder is taken where none is named\n"
                + "       test reads any other folder as case files, and the header of a file that starts with // expect:\n"),
            Kurz(arguments));

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1.0")]
    [InlineData("18446744073709551616")]
    [InlineData("--release")] // Y11: the word after the flag is its value, whatever it is, an option or a file
    [InlineData("a.kz")]
    public void A_seed_that_is_no_ulong_in_digits_ends_the_command_before_its_build(string value) =>
        // Y11: the value of `--seed` in digits alone, 0 to the greatest `ulong`; any other ends the command with its line, before the
        // file is read, so that a file that is not there is not named
        Assert.Equal((1, "", $"error: seed ({value})\n"), Kurz("test", "--seed", value, "missing.kz"));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("x")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData(" 1")]
    [InlineData("1.0")]
    [InlineData("2147483648")]
    [InlineData("--release")]
    [InlineData("a.kz")]
    public void A_count_of_jobs_that_is_no_whole_number_of_1_or_more_ends_the_command_before_its_build(string value) =>
        // Y12 (assumed there): the value of `--jobs` in digits alone, 1 to the greatest `int`; any other ends the command with its line,
        // before the file is read, as a refused seed does (Y11)
        Assert.Equal((1, "", $"error: jobs ({value})\n"), Kurz("test", "--jobs", value, "missing.kz"));

    [Theory]
    [InlineData("")]
    [InlineData("JSON")]
    [InlineData("xml")]
    [InlineData(" json")]
    [InlineData("--release")]
    [InlineData("a.kz")]
    public void A_format_that_is_neither_text_nor_json_ends_the_command_before_its_build(string value) =>
        // Y18 (§13, assumed): the value of `--format` is the word after it, `text` or `json` as written; any other ends the
        // command with its line, before the file is read, as a refused seed does (Y11)
        Assert.Equal((1, "", $"error: format ({value})\n"), Kurz("test", "--format", value, "missing.kz"));

    [Theory]
    [InlineData("--only", "a", "--only", "b")]
    [InlineData("--exclude", "a", "--exclude", "b")]
    [InlineData("--allow-skips", "--filter", "a", "--format", "text", "--only", "a", "--exclude", "a")]
    public void Only_and_exclude_stand_as_often_as_given_and_each_option_of_a_test_once_before_the_file(params string[] options)
    {
        // Y18 (§13, assumed: the union of `--only` and of `--exclude`; and the usage of a second
        // `--filter`, `--format` or `--allow-skips`, the reading of the build): the command line is read, and the command ends on the file it
        // cannot read, where a second `--filter`, `--format` or `--allow-skips` gets the usage
        var (code, output, error) = Kurz(["test", .. options, "missing.kz"]);
        Assert.Equal((1, ""), (code, output));
        Assert.Matches(@"^error: the source cannot be read\n  note: .+\n  help: name a Kurz source file that can be read\n$", error);
    }

    [Fact]
    public void A_command_line_ends_at_the_first_word_that_breaks_a_rule() =>
        // Y11: the words are read left to right, and the first that breaks a rule ends the command with that rule's error, so that a
        // refused seed before an option after the file is the seed's error, where a second `--seed` before a refused value is the usage's
        Assert.Equal((1, "", "error: seed (x)\n"), Kurz("test", "--seed", "x", "missing.kz", "--release"));

    [Fact]
    public void A_refused_draw_of_a_new_seed_ends_the_command_before_its_build_with_its_own_line()
    {
        // Y11: where the system's generator refuses the new seed, the command ends with its own line and the exit code 1 before
        // its build, so that a file that is not there is not named; a seed given draws none, so that the same command line with `--seed`
        // reaches the read of the file
        using var output = new StringWriter();
        using var error = new StringWriter();
        var missing = Path.Combine(root, "missing.kz");
        var places = Path.Combine(root, "cache", "kurz");
        var code = Command.Run(["test", missing], output, error, Clang.Find, Builder.HostTarget, () => places, () => null);
        Assert.Equal((1, "", "error: seed (the system gave no random number)\n"), (code, output.ToString(), error.ToString()));
        using var given = new StringWriter();
        Assert.Equal(1, Command.Run(["test", "--seed", "1", missing], output, given, Clang.Find, Builder.HostTarget, () => places, () => throw new InvalidOperationException("a seed given draws none")));
        Assert.Matches(@"^error: the source cannot be read\n  note: .+\n  help: name a Kurz source file that can be read\n$", given.ToString());
    }

    [Fact]
    public void A_seed_with_leading_zeros_names_its_number()
    {
        // Y11 (§2, assumed there): `007` is the seed 7, which the failed line names as its number
        var source = Path.Combine(root, "zeros.kz");
        File.WriteAllText(source, "test \"fails\" {\n    n = 2\n    check n == 3\n}\n");
        Assert.Equal((1, $"test \"fails\" ... FAILED (seed 7)\n    check-failed \"n == 3 (2 == 3)\" at {source}:3\n1 test: 0 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "007", source));
    }

    [Fact]
    public void The_order_a_seed_draws_is_the_one_splitmix64_and_xoshiro256pp_give_by_the_take_of_Y11()
    {
        // Y11 (§2, assumed there), Y12: the order of the four speakers ready at one turn, worked out here apart from the runtime, from
        // SplitMix64 and xoshiro256++ as their authors give them, started from the test's seed (TestSeed); the seed 0's order is the
        // corpus case's, `c d b a`, under the test's line
        Assert.Equal("cdba", WorkedOrder(TestSeed(0, "speaks")));
        var source = Path.Combine(root, "worked.kz");
        File.WriteAllText(source, Speakers + "test \"speaks\" {\n" + Spawned + "}\n");
        foreach (var seed in new ulong[] { 0, 1, 2, 3, 4, 5, 18446744073709551615 })
        {
            var (code, output, error) = KurzWithPlaces("test", "--seed", seed.ToString(System.Globalization.CultureInfo.InvariantCulture), source);
            Assert.Equal((0, ""), (code, error));
            Assert.Equal(WorkedOrder(TestSeed(seed, "speaks")), string.Concat(output.Split('\n')[1..5].Select(l => l.Trim())));
        }
    }

    /// <summary>
    /// Y11, Y12: the seed a test's process starts its generators from, worked out here apart from the compiler: the run's seed made
    /// exclusive-or with the 64-bit FNV-1a hash of the UTF-8 bytes of the test's name, as Fowler, Noll and Vo give it.
    /// </summary>
    private static ulong TestSeed(ulong seed, string name)
    {
        var hash = 0xCBF29CE484222325UL;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(name))
        {
            hash = unchecked((hash ^ b) * 0x100000001B3UL);
        }

        return seed ^ hash;
    }

    /// <summary>
    /// The order in which the four speakers of <see cref="Spawned"/> print under <paramref name="seed"/>, as Y11 states it: SplitMix64's
    /// first eight words from the seed, the order's generator the four after the first four, xoshiro256++; the test's own actor, alone in
    /// its turn, takes the first word of the order, and each take of the speakers' turn is the one of those left at the word drawn for it
    /// modulo their count, those left keeping their order in the queue.
    /// </summary>
    private static string WorkedOrder(ulong seed)
    {
        var words = new ulong[8];
        var x = seed;
        for (var i = 0; i < 8; i++)
        {
            x = unchecked(x + 0x9E3779B97F4A7C15UL);
            var z = x;
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            words[i] = z ^ (z >> 31);
        }

        var s = words[4..];
        ulong Drawn()
        {
            var result = unchecked(System.Numerics.BitOperations.RotateLeft(unchecked(s[0] + s[3]), 23) + s[0]);
            var t = s[1] << 17;
            s[2] ^= s[0];
            s[3] ^= s[1];
            s[1] ^= s[2];
            s[0] ^= s[3];
            s[2] ^= t;
            s[3] = System.Numerics.BitOperations.RotateLeft(s[3], 45);
            return result;
        }

        _ = Drawn();
        var left = new List<char> { 'a', 'b', 'c', 'd' };
        var order = new System.Text.StringBuilder();
        while (left.Count > 0)
        {
            var index = (int)(Drawn() % (ulong)left.Count);
            order.Append(left[index]);
            left.RemoveAt(index);
        }

        return order.ToString();
    }

    [Fact]
    public void Test_with_no_seed_takes_a_new_one_which_the_failed_line_names_and_which_replays_the_run()
    {
        // Y11: with no `--seed` each run takes a new seed, two runs two seeds (the same one twice by a chance of one in 2 to
        // the 64th), the failed test's line names it in digits, and `--seed` with it writes the same lines, the order of the ready actors
        // among them
        var source = Path.Combine(root, "replays.kz");
        File.WriteAllText(source, Speakers + "test \"speaks\" {\n" + Spawned + "    check false\n}\n");
        var first = KurzWithPlaces("test", source);
        var seed = Regex.Match(first.Output, "^test \"speaks\" \\.\\.\\. FAILED \\(seed ([0-9]+)\\)$", RegexOptions.Multiline);
        Assert.True(seed.Success, first.Output);
        var second = KurzWithPlaces("test", source);
        var other = Regex.Match(second.Output, "^test \"speaks\" \\.\\.\\. FAILED \\(seed ([0-9]+)\\)$", RegexOptions.Multiline);
        Assert.True(other.Success, second.Output);
        Assert.NotEqual(seed.Groups[1].Value, other.Groups[1].Value);
        Assert.Equal(first, KurzWithPlaces("test", "--seed", seed.Groups[1].Value, source));
    }

    [Fact]
    public void A_seed_orders_the_actors_ready_at_a_turn_the_same_on_every_run_and_KURZ_THREADS_1_keeps_their_queue()
    {
        // Y11: the four actors woken at one turn print in an order their seed draws, every one once, the same for a seed on each run,
        // and more than one order across the seeds; on Linux and on Windows `KURZ_THREADS` set to 1 runs them first in, first out under any
        // seed (U35; on Windows, section 6)
        var source = Path.Combine(root, "orders.kz");
        File.WriteAllText(source, Speakers + "test \"speaks\" {\n" + Spawned + "}\n");
        var orders = new List<string>();
        for (var seed = 1; seed <= 6; seed++)
        {
            var (code, output, error) = KurzWithPlaces("test", "--seed", seed.ToString(System.Globalization.CultureInfo.InvariantCulture), source);
            Assert.Equal((0, ""), (code, error));
            var lines = output.Split('\n');
            Assert.Equal(["a", "b", "c", "d"], lines[1..5].Select(l => l.Trim()).Order().ToList());
            Assert.Equal(["test \"speaks\" ... ok", "1 test: 1 passed, 0 failed, 0 not run", ""], lines[..1].Concat(lines[5..]).ToList());
            orders.Add(string.Concat(lines[1..5].Select(l => l.Trim())));
        }

        Assert.True(orders.Distinct().Count() > 1, string.Join(" ", orders));
        Assert.Equal(orders[2], string.Concat(KurzWithPlaces("test", "--seed", "3", source).Output.Split('\n')[1..5].Select(l => l.Trim())));
        var drawn = orders.FindIndex(o => o != "abcd") + 1;
        var one = Processes.Capture(Host, [Dll, "test", "--seed", drawn.ToString(System.Globalization.CultureInfo.InvariantCulture), source], null, TimeSpan.FromMinutes(2),
            new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"), ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "1" });
        Assert.Equal((0, "test \"speaks\" ... ok\n    a\n    b\n    c\n    d\n1 test: 1 passed, 0 failed, 0 not run\n", ""), one);

        // Y11, U35: a process that may use one core and no `KURZ_THREADS` is a count of 1 too, first in, first out under the same
        // seed: on Linux, where `taskset` gives the process one core, and on Windows, where `start /affinity 1` gives its affinity one
        // processor, which the count there reads (section 6, against the processors of the group that `GetSystemInfo` counts); the CPU limit
        // of a job, which the count of Windows reads too, no test sets
        if (OperatingSystem.IsLinux())
        {
            // the lowest core this process may use, which a container need not give as 0
            // (`ProcessorAffinity` holds the cores 0 to 63 alone)
            const string listed = "Cpus_allowed_list:";
            var allowed = File.ReadLines("/proc/self/status").Single(l => l.StartsWith(listed, StringComparison.Ordinal))[listed.Length..].Trim().Split('-', ',')[0];
            var core = Processes.Capture("taskset", ["-c", allowed, Host, Dll, "test", "--seed", drawn.ToString(System.Globalization.CultureInfo.InvariantCulture), source], null, TimeSpan.FromMinutes(2),
                new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"), ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = null });
            Assert.Equal((0, "test \"speaks\" ... ok\n    a\n    b\n    c\n    d\n1 test: 1 passed, 0 failed, 0 not run\n", ""), core);
        }
        else if (OperatingSystem.IsWindows())
        {
            var core = Processes.Capture("cmd.exe", ["/c", "start", "", "/b", "/wait", "/affinity", "1", Host, Dll, "test", "--seed", drawn.ToString(System.Globalization.CultureInfo.InvariantCulture), source], null,
                TimeSpan.FromMinutes(2), new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"), ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = null });
            Assert.Equal((0, "test \"speaks\" ... ok\n    a\n    b\n    c\n    d\n1 test: 1 passed, 0 failed, 0 not run\n", ""), core);
        }

        // U35: `KURZ_THREADS` set to more than 1 leaves a test's actors on one thread, so the seed's order holds there too
        var four = Processes.Capture(Host, [Dll, "test", "--seed", drawn.ToString(System.Globalization.CultureInfo.InvariantCulture), source], null, TimeSpan.FromMinutes(2),
            new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"), ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "4" });
        Assert.Equal((0, "test \"speaks\" ... ok\n" + string.Concat(orders[drawn - 1].Select(c => $"    {c}\n")) + "1 test: 1 passed, 0 failed, 0 not run\n", ""), four);
    }

    /// <summary>The actor of the tests of the seed, which prints its name for <c>Say</c> (Y11).</summary>
    private const string Speakers = "actor Speaker(string Name) {\n    pub void Say() {\n        print(Name)\n    }\n\n    pub int Said() => 1\n}\n\n";

    /// <summary>A test's four speakers, each sent <c>Say</c> before the call that waits for all four, so that all four are ready at one turn.</summary>
    private const string Spawned = "    a = spawn Speaker(\"a\")\n    b = spawn Speaker(\"b\")\n    c = spawn Speaker(\"c\")\n    d = spawn Speaker(\"d\")\n"
        + "    send a.Say()\n    send b.Say()\n    send c.Say()\n    send d.Say()\n    check a.Said() + b.Said() + c.Said() + d.Said() == 4\n";

    /// <summary>
    /// Runs <c>kurz</c> with the places under the test's directory on Linux; on Windows the known folder is the system's answer and
    /// no variable of the child's moves it (knowledge/a-windows-child-gets-its-own-program-files.md), so the places are the user's.
    /// </summary>
    private (int Code, string Output, string Error) KurzWithPlaces(params string[] arguments) =>
        Processes.Capture(Host, [Dll, .. arguments], null, TimeSpan.FromMinutes(2), new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"), ["KURZ_TRACE"] = "0" }); // the program run inherits the switch: these tests hold the error line, TraceTests the trace

    /// <summary>
    /// The user's places on Windows before the test's first run, set aside by <see cref="NoPlaceLeft"/>: the places there are the user's,
    /// which another class's runs of <c>kurz</c> share (issue K850).
    /// </summary>
    private readonly HashSet<string> placesBefore = OperatingSystem.IsWindows() ? [.. PlacesIn(Place.Root()!)] : [];

    /// <summary>The places under <paramref name="places"/>, none where it is not there.</summary>
    private static IEnumerable<string> PlacesIn(string places) =>
        Directory.Exists(places) ? Directory.EnumerateFileSystemEntries(places, Place.Prefix + "*") : [];

    /// <summary>
    /// No place left once the runs ended: on Linux the directory of the places under the test's directory is the user's alone and
    /// empty, or not there where no run <paramref name="made"/> a place; on Windows the user's holds no place of this test's runs
    /// (<see cref="PlacesLeft"/>), where another class's run of <c>kurz</c> at the same moment holds one of its own (issue K850).
    /// </summary>
    private void NoPlaceLeft(bool made)
    {
        var places = OperatingSystem.IsWindows() ? Place.Root()! : Path.Combine(root, "cache", "kurz");
        if (OperatingSystem.IsWindows())
        {
            Assert.Empty(PlacesLeft(places, placesBefore, TimeSpan.FromMinutes(2)));
            return;
        }

        Assert.Equal(made, Directory.Exists(places));
        if (!made)
        {
            return;
        }

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(places));
        Assert.Empty(Directory.EnumerateFileSystemEntries(places));
    }

    /// <summary>
    /// The places under <paramref name="places"/> that a test's runs left, once they ended: each place but the ones
    /// <paramref name="before"/> holds, present before the test's first run, that is still there once <paramref name="wait"/> passed. A
    /// place of another class's run that started after the test's first one goes at that run's end, within the limit of a run of
    /// <c>kurz</c>, and one a run of the test left stays (issue K850).
    /// </summary>
    internal static List<string> PlacesLeft(string places, IReadOnlySet<string> before, TimeSpan wait)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            var left = PlacesIn(places).Where(p => !before.Contains(p)).ToList();
            if (left.Count == 0 || clock.Elapsed >= wait)
            {
                return left;
            }

            Thread.Sleep(100);
        }
    }

    [Fact]
    public void A_place_present_before_the_first_run_or_gone_within_the_wait_is_no_place_a_test_left()
    {
        // issue K850: on Windows the places are the user's, which another class's runs share; the check of a test's places sets aside
        // the ones present before its first run and waits for the others to go, so that a place of a run of another class at the same
        // moment is not read as one the test left, while one it left stays and is named
        var places = Path.Combine(root, "places");
        var before = Path.Combine(places, Place.Prefix + "before");
        var other = Path.Combine(places, Place.Prefix + "other");
        var left = Path.Combine(places, Place.Prefix + "left");
        Directory.CreateDirectory(before);
        Directory.CreateDirectory(other);
        var ends = new Thread(() =>
        {
            Thread.Sleep(300);
            Directory.Delete(other);
        });
        ends.Start();
        try
        {
            Assert.Empty(PlacesLeft(places, new HashSet<string> { before }, TimeSpan.FromSeconds(10)));
        }
        finally
        {
            ends.Join(); // a thread that outlived the test would delete in a place its end removed, and end the run with it
        }

        Directory.CreateDirectory(left);
        Assert.Equal([left], PlacesLeft(places, new HashSet<string> { before }, TimeSpan.FromMilliseconds(500)));
        Assert.Empty(PlacesLeft(Path.Combine(root, "none"), new HashSet<string>(), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Run_and_exec_build_the_program_run_it_with_the_commands_streams_and_end_with_its_exit_code()
    {
        var source = Path.Combine(root, "add.kz");
        File.WriteAllText(source, "int Next(int n) => n + 1\n\nprint(\"next\")\nprint(Next(2147483647))\n");
        Assert.Equal((1, "next\n", $"error: overflow at {source}:1\n"), KurzWithPlaces("run", source));
        Assert.Equal((0, "next\n-2147483648\n", ""), KurzWithPlaces("run", "--release", source));
        Assert.Equal((0, "1\n", ""), KurzWithPlaces("exec", "print(1)"));
        Assert.Equal((1, "2\n", "error: overflow at exec:2\n"), KurzWithPlaces("exec", "print(2)\nint Next(int n) => n + 1\nprint(Next(2147483647))"));
        Assert.Equal((0, "-2147483648\n", ""), KurzWithPlaces("exec", "--release", "int Next(int n) => n + 1\nprint(Next(2147483647))"));
        Assert.Equal((0, "", ""), KurzWithPlaces("exec", "")); // an empty text is an empty program, as an empty file is
        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Test_writes_a_line_for_each_test_the_words_under_a_failed_one_and_the_counts_and_exits_1_where_one_failed_else_0()
    {
        // Y3, F1, F21: `ok` or `FAILED` for each test, the words of the failed test's crash indented under its line, the counts,
        // `1 test:` for one, and the exit code 1 where a test failed, 0 where every test passed; Y11: the failed line names the seed, the
        // greatest `ulong` among the values `--seed` takes
        var source = Path.Combine(root, "adds.kz");
        File.WriteAllText(source, "test \"adds\" {\n    check 1 + 1 == 2\n}\n\ntest \"counts\" {\n    names = [\"a\", \"b\", \"c\"]\n    check names.Count == 2\n}\n");
        Assert.Equal((1, $"test \"adds\" ... ok\ntest \"counts\" ... FAILED (seed 18446744073709551615)\n    check-failed \"names.Count == 2 (3 == 2)\" at {source}:7\n2 tests: 1 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "18446744073709551615", source));
        var one = Path.Combine(root, "one.kz");
        File.WriteAllText(one, "test \"adds\" {\n    check 1 + 1 == 2\n}\n");
        Assert.Equal((0, "test \"adds\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), KurzWithPlaces("test", one));
        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Test_runs_no_top_level_code_and_the_tests_in_the_order_of_the_file()
    {
        // Y2, D1, Y3: the top-level code does not run, and the tests' lines stand in the order the file writes them, not by name, each
        // test's own output under its line
        var source = Path.Combine(root, "order.kz");
        File.WriteAllText(source, "print(\"top\")\n\ntest \"b\" {\n    print(\"in b\")\n}\n\nprint(\"middle\")\n\ntest \"a\" {\n    print(\"in a\")\n}\n");
        Assert.Equal((0, "test \"b\" ... ok\n    in b\ntest \"a\" ... ok\n    in a\n2 tests: 2 passed, 0 failed, 0 not run\n", ""), KurzWithPlaces("test", source));
    }

    [Fact]
    public void Test_writes_what_a_tests_process_wrote_as_it_wrote_it_whatever_the_locale()
    {
        // Y3: the lines of a test's process stand under its line as the UTF-8 it wrote, which the command writes on its standard output
        // as UTF-8 whatever the locale on Linux or the console's code page on Windows names, as the program's own write was before the
        // runner captured it; a locale of Latin-1 would turn the check mark into a question mark
        var source = Path.Combine(root, "utf8.kz");
        File.WriteAllText(source, "test \"grüßt\" {\n    print(\"größer ✓\")\n}\n");
        var run = Processes.Capture(Host, [Dll, "test", source], null, TimeSpan.FromMinutes(2),
            new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = Path.Combine(root, "cache"), ["KURZ_TRACE"] = "0", ["LANG"] = "en_US.ISO-8859-1", ["LC_ALL"] = "en_US.ISO-8859-1" });
        Assert.Equal((0, "test \"grüßt\" ... ok\n    größer ✓\n1 test: 1 passed, 0 failed, 0 not run\n", ""), run);
    }

    [Fact]
    public void An_error_names_its_file_as_UTF_8_whatever_the_locale()
    {
        // section 2: another program reads the standard error as the bytes of the name, where a locale of Latin-1 would turn the check
        // mark into a question mark, as the console's code page on Windows does
        var source = Path.Combine(root, "größe ✓.kz");
        File.WriteAllText(source, "print(1 + true)\n");
        var run = Processes.Capture(Host, [Dll, "build", source, "-o", Path.Combine(root, "none")], null, TimeSpan.FromMinutes(2),
            new Dictionary<string, string?> { ["LANG"] = "en_US.ISO-8859-1", ["LC_ALL"] = "en_US.ISO-8859-1" });
        Assert.Equal(1, run.Code);
        Assert.StartsWith($"{source}:1: ", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_test_that_crashes_fails_alone_and_the_run_goes_on_with_the_test_after_it()
    {
        // Y5, F3: the crash of a test's own actor fails that test, its words under its line and no line on standard error, and the
        // test after it runs
        var source = Path.Combine(root, "crash.kz");
        File.WriteAllText(source, "test \"throws\" {\n    throw \"down\"\n}\n\ntest \"passes\" {\n    print(\"ran\")\n}\n");
        Assert.Equal((1, $"test \"throws\" ... FAILED (seed 1)\n    thrown \"down\" at {source}:2\ntest \"passes\" ... ok\n    ran\n2 tests: 1 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "1", source));
    }

    [Fact]
    public void A_test_whose_wait_nothing_can_end_fails_with_deadlock_at_its_line_and_the_run_goes_on()
    {
        // Y5, F5: the test waits on its child, whose block of `on crash` runs in the test's actor once the test's message ends; the
        // child's crash closes that loop, at which the runtime follows the line from the test's wait, so that the test's call raises
        // `deadlock` at its line, the loop's waits in its words, each with its chain ID (U61, U63), and the test fails with that crash
        // of its actor, raises nothing, and runs the test after it; inside the crash's quoted words each `\` of the path stands after a
        // `\` (P7), as a path of Windows writes them
        var source = Path.Combine(root, "deadlock.kz");
        var quoted = source.Replace("\\", "\\\\");
        File.WriteAllText(source, "actor Worker {\n    pub void Fail() {\n        throw \"down\"\n    }\n\n    pub int Get() => 1\n}\n\n"
            + "test \"waits\" {\n    w = spawn Worker() on crash (c) {\n        restart\n    }\n\n    send w.Fail()\n    print(w.Get())\n}\n\n"
            + "test \"after\" {\n    print(\"after\")\n}\n");
        var run = KurzWithPlaces("test", "--seed", "1", source);
        Assert.Equal((1, $"test \"waits\" ... FAILED (seed 1)\n    deadlock \"test#1 waits at {quoted}:15 on Worker#2 in chain <chain>\\n"
            + $"Worker#2 waits for the decision of test#1 on its crash in chain <chain> branch <branch>\" at {source}:15\ntest \"after\" ... ok\n    after\n2 tests: 1 passed, 1 failed, 0 not run\n", ""),
            (run.Code, RunTests.Chains(run.Output), run.Error));
    }

    [Fact]
    public void Test_of_a_program_with_no_test_is_the_commands_own_failure_and_exits_1()
    {
        // Y4: a run that checked nothing does not look like a pass; the program is not built, and no place is made
        var source = Path.Combine(root, "none.kz");
        File.WriteAllText(source, "print(1)\n");
        Assert.Equal((1, "", $"error: no test in {source}\n  help: write a test as `test \"name\" {{ ... }}` at the top level of the file\n"), KurzWithPlaces("test", source));
        NoPlaceLeft(made: false);
    }

    /// <summary>Four tests: two that pass with tags, a skipped one whose check would fail, and one that fails with a tag (Y18, Y27).</summary>
    private const string Tagged = "test \"adds\" tags fast {\n    print(\"a\")\n}\n\ntest \"renames a user\" tags slow, db {\n    print(\"r\")\n}\n\n"
        + "test \"renames twice\" skip \"flaky\" {\n    n = 3\n    check n == 2\n}\n\ntest \"counts\" tags slow {\n    n = 3\n    check n == 2\n}\n";

    [Fact]
    public void Test_runs_the_tests_the_filter_and_the_tags_pick_writes_a_skipped_one_in_its_place_and_fails_on_a_skip_unless_skips_are_allowed()
    {
        // Y3, Y18 (§13, assumed): a test left out writes no line, a skipped test its line with its reason in
        // the order of the file and runs not, both counted not run; `--filter` a part of the name, case-sensitive; `--only` and `--exclude`
        // given more than once; the exit code 1 where a test failed or one was skipped, unless `--allow-skips`
        var source = Path.Combine(root, "picked.kz");
        File.WriteAllText(source, Tagged);
        var failed = $"test \"counts\" ... FAILED (seed 1)\n    check-failed \"n == 2 (3 == 2)\" at {source}:16\n";
        Assert.Equal((1, $"test \"adds\" ... ok\n    a\ntest \"renames a user\" ... ok\n    r\ntest \"renames twice\" ... skipped (flaky)\n{failed}4 tests: 2 passed, 1 failed, 1 not run\n", ""),
            KurzWithPlaces("test", "--seed", "1", source));
        const string renames = "test \"renames a user\" ... ok\n    r\ntest \"renames twice\" ... skipped (flaky)\n4 tests: 1 passed, 0 failed, 3 not run\n";
        Assert.Equal((1, renames, ""), KurzWithPlaces("test", "--filter", "renames", source));
        Assert.Equal((0, renames, ""), KurzWithPlaces("test", "--allow-skips", "--filter", "renames", "--format", "text", source));
        Assert.Equal((0, "test \"adds\" ... ok\n    a\ntest \"renames a user\" ... ok\n    r\n4 tests: 2 passed, 0 failed, 2 not run\n", ""),
            KurzWithPlaces("test", "--only", "fast", "--only", "db", source));
        Assert.Equal((1, $"{failed}4 tests: 0 passed, 1 failed, 3 not run\n", ""), KurzWithPlaces("test", "--seed", "1", "--only", "slow", "--exclude", "db", source));
        Assert.Equal((1, "test \"adds\" ... ok\n    a\ntest \"renames twice\" ... skipped (flaky)\n4 tests: 1 passed, 0 failed, 3 not run\n", ""),
            KurzWithPlaces("test", "--filter", "s", "--exclude", "slow", "--exclude", "db", source));
        Assert.Equal((1, "", "error: no test matches the filter (Renames)\n"), KurzWithPlaces("test", "--filter", "Renames", source)); // a part of the name in its own case
        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Test_writes_a_line_of_json_for_each_test_it_ran_or_skipped_and_one_for_the_summary_under_format_json()
    {
        // Y18 (assumed: the summary's fields, a test's output as the lines under its text line, unindented, the reading of the build): the six fields in their
        // order, the tests in the order of the file, a test left out none; the milliseconds of each are what the clock gave, set to 0 here
        var source = Path.Combine(root, "events.kz");
        File.WriteAllText(source, Tagged);
        var file = source.Replace("\\", "\\\\");
        (int, string, string) Json(params string[] options)
        {
            var (code, output, error) = KurzWithPlaces(["test", "--seed", "7", "--format", "json", .. options, source]);
            return (code, System.Text.RegularExpressions.Regex.Replace(output, "\"ms\":[0-9]+", "\"ms\":0"), error);
        }

        Assert.Equal((1, "{\"type\":\"test\",\"name\":\"renames a user\",\"result\":\"passed\",\"ms\":0,\"seed\":\"7\",\"output\":\"r\\n\"}\n"
            + "{\"type\":\"test\",\"name\":\"renames twice\",\"result\":\"skipped\",\"ms\":0,\"seed\":\"7\",\"output\":\"flaky\"}\n"
            + $"{{\"type\":\"test\",\"name\":\"counts\",\"result\":\"failed\",\"ms\":0,\"seed\":\"7\",\"output\":\"check-failed \\\"n == 2 (3 == 2)\\\" at {file}:16\\n\"}}\n"
            + $"{{\"type\":\"summary\",\"name\":\"{file}\",\"result\":\"failed\",\"ms\":0,\"seed\":\"7\",\"output\":\"4 tests: 1 passed, 1 failed, 2 not run\"}}\n", ""),
            Json("--exclude", "fast"));
        Assert.Equal((0, "{\"type\":\"test\",\"name\":\"adds\",\"result\":\"passed\",\"ms\":0,\"seed\":\"7\",\"output\":\"a\\n\"}\n"
            + $"{{\"type\":\"summary\",\"name\":\"{file}\",\"result\":\"passed\",\"ms\":0,\"seed\":\"7\",\"output\":\"4 tests: 1 passed, 0 failed, 3 not run\"}}\n", ""),
            Json("--only", "fast"));
    }

    [Fact]
    public void Test_whose_options_leave_every_test_out_or_name_a_tag_no_test_carries_ends_once_its_source_is_compiled_with_the_line_that_names_them()
    {
        // Y18 (§13, assumed): no test left, or a tag no test writes, is the command's own failure, as a
        // file with no test is (Y4); the program is not built and no place is made, under `--format json` too
        var source = Path.Combine(root, "unmatched.kz");
        File.WriteAllText(source, Tagged);
        Assert.Equal((1, "", "error: no test matches the filter (nothing)\n"), KurzWithPlaces("test", "--filter", "nothing", source));
        Assert.Equal((1, "", "error: no test matches the tags (--only net)\n"), KurzWithPlaces("test", "--only", "net", "--format", "json", source));
        Assert.Equal((1, "", "error: no test matches the tags (--only fast --exclude net)\n"), KurzWithPlaces("test", "--exclude", "net", "--only", "fast", source));
        Assert.Equal((1, "", "error: no test matches the filter (adds) and the tags (--exclude fast)\n"), KurzWithPlaces("test", "--filter", "adds", "--exclude", "fast", source));
        NoPlaceLeft(made: false);
    }

    [Fact]
    public void Run_and_exec_of_a_program_with_tests_run_none_of_them()
    {
        // Y7: a test block is checked by every command, and only `kurz test` runs it
        var source = Path.Combine(root, "both.kz");
        const string text = "print(\"top\")\n\ntest \"t\" {\n    print(\"in t\")\n}\n";
        File.WriteAllText(source, text);
        Assert.Equal((0, "top\n", ""), KurzWithPlaces("run", source));
        Assert.Equal((0, "top\n", ""), KurzWithPlaces("exec", text));
    }

    [Fact]
    public void Test_with_release_builds_the_release_build_whose_integers_wrap()
    {
        // section 2, T5: `kurz test` builds the test build unless `--release` says otherwise, as `run` does
        var source = Path.Combine(root, "wraps.kz");
        File.WriteAllText(source, "int Bump(int n) => n + 1\n\ntest \"wraps\" {\n    print(Bump(2147483647))\n}\n");
        Assert.Equal((1, $"test \"wraps\" ... FAILED (seed 1)\n    overflow at {source}:1\n1 test: 0 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "1", source));
        Assert.Equal((0, "test \"wraps\" ... ok\n    -2147483648\n1 test: 1 passed, 0 failed, 0 not run\n", ""), KurzWithPlaces("test", "--release", source));
    }

    [Fact]
    public void A_contract_a_test_breaks_stands_under_its_FAILED_line()
    {
        // I2, Y3: a `requires` that a call in a test breaks fails the test, the error's id and its words under its `FAILED` line, as a
        // failed `check` stands there; the call before it, which keeps the clause, passes
        var source = Path.Combine(root, "halves.kz");
        File.WriteAllText(source, "int Half(int n) requires n % 2 == 0 => n / 2\n\ntest \"halves\" {\n    check Half(4) == 2\n    print(Half(3))\n}\n");
        Assert.Equal((1, $"test \"halves\" ... FAILED (seed 1)\n    contract-failed \"requires of Half: n % 2 == 0 (1 == 0)\" at {source}:1\n1 test: 0 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "1", source));
    }

    [Fact]
    public void A_failed_check_evaluates_each_side_once_and_shows_the_left_side_first()
    {
        // Y6, F1: `Bump()` prints once, and the failure shows its value before the right side's; Y3: the words under the line, and
        // the test's own output under them
        var source = Path.Combine(root, "once.kz");
        File.WriteAllText(source, "int Bump() {\n    print(\"bump\")\n    return 2\n}\n\ntest \"bump is one\" {\n    check Bump() == 1\n}\n");
        Assert.Equal((1, $"test \"bump is one\" ... FAILED (seed 1)\n    check-failed \"Bump() == 1 (2 == 1)\" at {source}:7\n    bump\n1 test: 0 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "1", source));
    }

    [Fact]
    public void A_failed_check_of_the_top_level_code_writes_its_text_on_the_line_after_the_error_line()
    {
        // Y6, F10: at the top level the failed check ends the process (U19), its error line ending with a colon and the condition's
        // text, each side's value after it, on the line after it, as a thrown value's text stands after its error line (O6); a corpus
        // case pins the id and the line alone (E2)
        var source = Path.Combine(root, "top.kz");
        File.WriteAllText(source, "names = [\"a\", \"b\", \"c\"]\nprint(\"before\")\ncheck names.Count == 2\nprint(\"after\")\n");
        Assert.Equal((1, "before\n", $"error: check-failed at {source}:3:\nnames.Count == 2 (3 == 2)\n"), KurzWithPlaces("run", source));
    }

    [Fact]
    public void Test_takes_lines_as_run_does_so_that_a_release_build_names_the_line_of_a_tests_stack_overflow()
    {
        // D4, section 2: `--lines` is taken as `kurz run` takes it; on Linux, where an overflow of an actor's stack is its crash (U19), the
        // release build names the overflow's line only with the line tables, while on Windows that overflow ends the process
        var source = Path.Combine(root, "lines.kz");
        File.WriteAllText(source, "test \"adds\" {\n    check 1 + 1 == 2\n}\n");
        Assert.Equal((0, "test \"adds\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), KurzWithPlaces("test", "--lines", source));
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var deep = Path.Combine(root, "deep.kz");
        File.WriteAllText(deep, "int Down(int n) {\n    int deeper = Down(n + 1)\n    print(deeper)\n    return deeper\n}\n\ntest \"recurses\" {\n    print(Down(0))\n}\n");
        Assert.Equal((1, "test \"recurses\" ... FAILED (seed 1)\n    stack-overflow (no line tables: build with --lines)\n1 test: 0 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--release", "--seed", "1", deep));
        Assert.Equal((1, $"test \"recurses\" ... FAILED (seed 1)\n    stack-overflow at {deep}:2\n1 test: 0 passed, 1 failed, 0 not run\n", ""), KurzWithPlaces("test", "--seed", "1", "--release", "--lines", deep));
    }

    [Fact]
    public void Test_takes_cpu_as_run_does_and_refuses_a_name_clang_does_not_know_as_build_refuses_it()
    {
        // D4, section 2, R18: `--cpu` takes the word after it as the CPU's name, as `kurz run` takes it: `native`, which every host's clang
        // takes, builds the tests, and a name clang does not know is the command's own failure, the words of `kurz build`'s
        var source = Path.Combine(root, "cpu.kz");
        File.WriteAllText(source, "test \"adds\" {\n    check 1 + 1 == 2\n}\n");
        Assert.Equal((0, "test \"adds\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), KurzWithPlaces("test", "--cpu", "native", source));
        var (code, output, error) = Kurz("build", "--cpu", "pentium9", source);
        Assert.Equal((1, ""), (code, output));
        Assert.Contains("`pentium9`", error, StringComparison.Ordinal);
        Assert.Equal((1, "", error), KurzWithPlaces("test", "--cpu", "pentium9", source));
    }

    [Fact]
    public void Build_of_a_program_with_tests_writes_an_executable_that_runs_its_top_level_code_and_no_test()
    {
        // Y7: a test block is checked by every command, and only `kurz test` runs it: the executable `kurz build` writes prints the
        // lines of the top-level code alone
        var source = Path.Combine(root, "built.kz");
        File.WriteAllText(source, "print(\"top\")\n\ntest \"t\" {\n    print(\"in t\")\n}\n\nprint(\"after\")\n");
        var output = Path.Combine(root, OperatingSystem.IsWindows() ? "built.exe" : "built");
        Assert.Equal((0, "", ""), Kurz("build", source, "-o", output));
        Assert.Equal((0, "top\nafter\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void A_tests_process_numbers_its_actors_afresh_and_the_crash_lines_it_writes_stand_under_its_line()
    {
        // Y12, U2 (§13, assumed there): each test runs in a process of its own, whose runtime numbers its actors from 1, so that each
        // test's own actor is #1 and its child #2, which the log line of each child's crash names (U24); that line, on the standard error
        // of the test's process, stands under the test's line after its standard output (Y3)
        var source = Path.Combine(root, "numbers.kz");
        File.WriteAllText(source, "actor Flaky {\n    pub void Fail() {\n        throw \"flaky\"\n    }\n\n    pub int Ping() => 1\n}\n\n"
            + "test \"first\" {\n    f = spawn Flaky() on crash restart after 1ms\n    send f.Fail()\n    print(f.Ping())\n}\n\n"
            + "test \"second\" {\n    f = spawn Flaky() on crash restart after 1ms\n    send f.Fail()\n    print(f.Ping())\n}\n");
        var (code, output, error) = KurzWithPlaces("test", source);
        Assert.Equal((0, ""), (code, error));
        var lines = output.Split('\n');
        Assert.True(lines.Length == 8, output);
        Assert.Equal(["test \"first\" ... ok", "    1", "test \"second\" ... ok", "    1", "2 tests: 2 passed, 0 failed, 0 not run", ""], new[] { lines[0], lines[1], lines[3], lines[4], lines[6], lines[7] });
        var (crashes, rest) = ActorTests.Logged(lines[2][4..] + "\n" + lines[5][4..] + "\n");
        Assert.Equal("", rest);
        Assert.Equal([$"Flaky#2 crashed: thrown \"flaky\" at {source}:3", $"Flaky#2 crashed: thrown \"flaky\" at {source}:3"], crashes);
    }

    [Fact]
    public void A_test_whose_process_an_error_ends_or_its_bound_ends_fails_alone_and_the_lines_stand_in_the_order_of_the_file()
    {
        // Y3, Y12, Y16, U19, O11: `allocation-failed` ends the process wherever it is raised, a test's actor among them, and a test runs in
        // a process of its own, so that such an end fails that test alone, with its seed and the words `callee-crashed` at its line, which
        // name the process's exit code (assumed there); a test past its own bound fails with `call-timeout` at its line and the words
        // `timed out after` and its bound, the runner having ended its process; the third test passes; each test's output stands under its
        // line, the lines in the order of the file whatever order the processes end in, one process at a time or three, and the counts
        // with the tests not run, 0; the exit code 1, on Linux and on Windows
        var source = Path.Combine(root, "ends.kz");
        File.WriteAllText(source, "test \"grows past the limit\" {\n    print(\"before\")\n    mut s = \"a\"\n    mut i = 0\n    while i < 16 {\n"
            + "        s = \"{s}{s}\"\n        i = i + 1\n    }\n\n    t = s.Replace(\"a\", s)\n    print(t.Bytes.Count)\n}\n\n"
            + "test \"spins\" within 2s {\n    print(\"spinning\")\n    mut n = 0\n    while true {\n        n = n % 7 + 1\n    }\n}\n\n"
            + "test \"adds\" {\n    print(\"in adds\")\n    check 1 + 1 == 2\n}\n");
        var expected = (1, $"test \"grows past the limit\" ... FAILED (seed 1)\n    callee-crashed \"the test's process ended with exit code 1\" at {source}:1\n    before\n"
            + "    error: allocation-failed (4294967296 bytes)\n"
            + $"test \"spins\" ... FAILED (seed 1)\n    call-timeout \"timed out after 2s\" at {source}:14\n    spinning\n"
            + "test \"adds\" ... ok\n    in adds\n3 tests: 1 passed, 2 failed, 0 not run\n", "");
        Assert.Equal(expected, KurzWithPlaces("test", "--seed", "1", "--jobs", "3", source));
        Assert.Equal(expected, KurzWithPlaces("test", "--seed", "1", "--jobs", "1", source));
        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Run_and_exec_give_the_program_the_words_after_the_first_dashes_as_they_were_given()
    {
        // S13: a further `--`, a flag of the command and a word with a space are the program's, on Windows as the runtime splits the command
        // line .NET quoted them into, by the rules of Microsoft's C runtime (section 12)
        var source = Path.Combine(root, "words.kz");
        File.WriteAllText(source, "print(args)\nprint(Environment.Args().Count)\n");
        Assert.Equal((0, "[a, --, --release, b c]\n5\n", ""), KurzWithPlaces("run", source, "--", "a", "--", "--release", "b c"));
        Assert.Equal((0, "[]\n1\n", ""), KurzWithPlaces("run", "--release", source, "--"));
        Assert.Equal((0, "[]\n1\n", ""), KurzWithPlaces("run", source)); // the positive control of the split: no `--`, no word
        Assert.Equal((0, "[x]\n", ""), KurzWithPlaces("exec", "--lines", "print(args)", "--", "x"));

        // S13: the program's name is the executable in the command's place, as `cargo run` gives its program the path in `target`, on
        // Windows the user's places (`NoPlaceLeft`) and the executable's name with its extension
        var named = Path.Combine(root, "named.kz");
        File.WriteAllText(named, "print(Environment.Args()[0])\n");
        var places = OperatingSystem.IsWindows() ? Place.Root()! : Path.Combine(root, "cache", "kurz");
        var separator = Regex.Escape(Path.DirectorySeparatorChar.ToString());
        foreach (var (code, name, error) in new[] { KurzWithPlaces("run", named), KurzWithPlaces("exec", "print(Environment.Args()[0])") })
        {
            Assert.Equal((0, ""), (code, error));
            Assert.Matches($@"^{Regex.Escape(places)}{separator}place-[0-9a-f]+{separator}program{(OperatingSystem.IsWindows() ? @"\.exe" : "")}\n$", name);
        }
    }

    [Fact]
    public void A_program_run_or_exec_refuses_gets_its_lines_named_by_the_file_or_exec_and_exit_1()
    {
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(y)\n");
        foreach (var (refused, line) in new[] { (KurzWithPlaces("run", source), $"{source}:1: unknown-name: "), (KurzWithPlaces("exec", "print(1)\nprint(x)"), "exec:2: unknown-name: ") })
        {
            Assert.Equal((1, "", 1), (refused.Code, refused.Output, refused.Error.Count(c => c == '\n'))); // one line, whose words are the checker's
            Assert.StartsWith(line, refused.Error, StringComparison.Ordinal);
        }
        var (code, output, error) = KurzWithPlaces("run", Path.Combine(root, "missing.kz"));
        Assert.Equal((1, ""), (code, output));
        Assert.Matches(@"^error: the source cannot be read\n  note: .+\n  help: name a Kurz source file that can be read\n$", error);
        NoPlaceLeft(made: false); // a program refused, or not read, makes no place
    }

    [Fact]
    public void A_lint_is_written_as_an_error_is_with_warning_before_its_id_and_the_program_runs()
    {
        // H5's form, `<file>:<line>: warning: md5-insecure: <text>`, here at line 2, where `Md5.Hash` stands, on the command's error
        // stream, in every build, its text whole as `HashTests` holds it, so that the command is seen to write the checker's text and not
        // its id alone; `Sha256` gets none (the positive control)
        var source = Path.Combine(root, "digest.kz");
        File.WriteAllText(source, "print(Sha256.Hash(Bytes()).Count)\nprint(Md5.Hash(Bytes()).Count)\n");
        foreach (var (run, name) in new[] { (KurzWithPlaces("run", source), source), (KurzWithPlaces("run", "--release", source), source), (KurzWithPlaces("exec", "print(Sha256.Hash(Bytes()).Count)\nprint(Md5.Hash(Bytes()).Count)"), "exec") })
        {
            Assert.Equal((0, "32\n16\n"), (run.Code, run.Output));
            Assert.Equal($"{name}:2: warning: md5-insecure: two messages with one MD5 digest are made in seconds: a checksum may take it, a signature or a tag takes `Sha256` or `Hmac` (H5)\n", run.Error);
        }

        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Warnings_as_errors_writes_a_lint_no_mark_silences_as_an_error_builds_nothing_and_exits_1_on_every_command_that_builds()
    {
        // E8: `--warnings-as-errors` on build, run, exec and test writes each lint as an error is, `<file>:<line>: <id>: <text>`, builds
        // no program and exits with 1; the same command line without it builds with the warning (the positive control), and a mark at
        // the site still silences under it (E5)
        const string lint = "md5-insecure: two messages with one MD5 digest are made in seconds: a checksum may take it, a signature or a tag takes `Sha256` or `Hmac` (H5)\n";
        const string text = "allow md5-insecure print(Md5.Hash(Bytes()).Count)\nprint(Md5.Hash(Bytes()).Count)\n";
        var source = Path.Combine(root, "digest.kz");
        File.WriteAllText(source, text);
        var executable = Path.Combine(root, OperatingSystem.IsWindows() ? "digest.exe" : "digest");
        Assert.Equal((1, "", $"{source}:2: {lint}"), Kurz("build", "--warnings-as-errors", source));
        Assert.False(File.Exists(executable));
        Assert.Equal((0, "", $"{source}:2: warning: {lint}"), Kurz("build", source));
        Assert.True(File.Exists(executable));
        Assert.Equal((1, "", $"{source}:2: {lint}"), KurzWithPlaces("run", "--warnings-as-errors", source));
        Assert.Equal((0, "16\n16\n", $"{source}:2: warning: {lint}"), KurzWithPlaces("run", source));
        Assert.Equal((1, "", $"exec:2: {lint}"), KurzWithPlaces("exec", "--release", "--warnings-as-errors", text));
        Assert.Equal((0, "16\n16\n", $"exec:2: warning: {lint}"), KurzWithPlaces("exec", text));
        Assert.Equal((0, "16\n", ""), KurzWithPlaces("exec", "--warnings-as-errors", "allow md5-insecure print(Md5.Hash(Bytes()).Count)"));
        // E8, E6: `allow-unneeded` is a lint as the others are, so a mark that silences nothing fails the build under the flag, and warns without it
        const string stale = "allow-unneeded: `allow md5-insecure` silences nothing: no `md5-insecure` is raised in its statement; take the id out (E6)\n";
        Assert.Equal((1, "", $"exec:1: {stale}"), KurzWithPlaces("exec", "--warnings-as-errors", "allow md5-insecure print(1)"));
        Assert.Equal((0, "1\n", $"exec:1: warning: {stale}"), KurzWithPlaces("exec", "allow md5-insecure print(1)"));
        var tests = Path.Combine(root, "digests.kz");
        File.WriteAllText(tests, "test \"digest\" {\n    check Md5.Hash(Bytes()).Count == 16\n}\n");
        Assert.Equal((1, "", $"{tests}:2: {lint}"), KurzWithPlaces("test", "--warnings-as-errors", tests));
        Assert.Equal((0, "test \"digest\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", $"{tests}:2: warning: {lint}"), KurzWithPlaces("test", "--seed", "1", tests));
        NoPlaceLeft(made: true);
    }

    [Fact]
    public void Run_and_exec_without_a_directory_for_the_places_fail_with_the_owners_words()
    {
        var expected = OperatingSystem.IsWindows()
            ? "error: no directory for the command's places\n  note: Windows names no LocalAppData folder for this user\n  help: run the command as a user with a profile\n"
            : "error: no directory for the command's places\n  note: XDG_CACHE_HOME is not set to an absolute path, and no home directory is found in HOME or the user database\n  help: set HOME, or XDG_CACHE_HOME to an absolute path\n";
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        foreach (var arguments in new[] { new[] { "run", source }, ["exec", "print(1)"] })
        {
            Assert.Equal((1, "", expected), RunWithPlaces(Builder.HostTarget, () => null, Found().Find, arguments));
        }
    }

    [Fact]
    public void On_linux_a_home_directory_that_is_not_there_holds_the_places_as_dirs_takes_it()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // Windows' known folder is the system's answer, which no variable of a child moves
        }

        // .NET's folder of the user's profile, asked without DoNotVerify, is empty for a home that is not there; `dirs` takes HOME as it is
        var home = Path.Combine(root, "home-not-there");
        var environment = new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = "", ["HOME"] = home };
        Assert.Equal((0, "1\n", ""), Processes.Capture(Host, [Dll, "exec", "print(1)"], null, TimeSpan.FromMinutes(2), environment));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(home, ".cache", "kurz"))); // the place was made there, and removed
    }

    [Fact]
    public void Run_and_exec_without_a_runtime_or_a_clang_fail_as_build_does_and_leave_no_place()
    {
        var places = Path.Combine(root, "places", "kurz");
        var source = Path.Combine(root, "hello.kz");
        File.WriteAllText(source, "print(1)\n");
        var empty = Path.Combine(root, "empty");
        Directory.CreateDirectory(empty);
        var note = OperatingSystem.IsWindows()
            ? $"looked for clang-23.exe and clang.exe on the path and in the LLVM installer directory, {Path.Combine(empty, "LLVM", "bin")}"
            : "looked for clang-23 and clang on the path";
        var refused = new ClangSearch(null, Path.Combine(root, "clang"), "20.1.2", ["clang-23 on the path", "clang on the path"]);
        var (find, path) = Found(); // an empty file named clang-23, which does not start
        foreach (var arguments in new[] { new[] { "run", source }, ["exec", "print(1)"] })
        {
            Assert.Equal(
                (1, "", "error: no runtime for this system\n  note: the runtime has a directory for 64-bit Linux and one for 64-bit Windows\n  help: build on 64-bit Linux or Windows\n"),
                RunWithPlaces(null, () => places, () => throw new InvalidOperationException("the search ran"), arguments));
            Assert.Equal(
                (1, "", $"error: no clang found\n  note: {note}\n  help: install LLVM 23\n"),
                RunWithPlaces(Builder.HostTarget, () => places, () => Clang.Find(empty, empty, OperatingSystem.IsWindows(), file => throw new InvalidOperationException($"asked {file}")), arguments));
            Assert.Equal(
                (1, "", $"error: clang 20.1.2 is not LLVM 23\n  note: found at {Path.Combine(root, "clang")}\n  help: install LLVM 23, ahead of this clang on the path\n"),
                RunWithPlaces(Builder.HostTarget, () => places, () => refused, arguments));
            Assert.False(Directory.Exists(places), "a place was made before the clang was found");

            var (code, output, error) = RunWithPlaces(Builder.HostTarget, () => places, find, arguments); // the clang runs in the place
            Assert.Equal((1, ""), (code, output));
            Assert.StartsWith($"error: clang did not build the program\n  note: {path} exited with -1 and wrote:\n    ", error, StringComparison.Ordinal);
            Assert.EndsWith("\n  help: check that the clang found runs; the compiler accepted the program, so a clang that runs and fails on it is the compiler's defect\n", error, StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFileSystemEntries(places));
            Directory.Delete(places);
        }
    }

    [Fact]
    public void A_place_that_cannot_be_made_and_a_program_that_does_not_start_fail_with_the_owners_words()
    {
        var file = Path.Combine(root, "a-file");
        File.WriteAllText(file, "");
        var places = Path.Combine(file, "kurz"); // a directory under a file, which no system makes
        var (code, output, error) = RunWithPlaces(Builder.HostTarget, () => places, Found().Find, "exec", "print(1)");
        Assert.Equal((1, ""), (code, output));
        Assert.Matches($@"^error: the place for the run cannot be made\n  note: .+\n  help: check that {Regex.Escape(places)} can be written\n$", error);

        using var writer = new StringWriter();
        Assert.Equal(1, Command.RunProgram(file, [], root, writer)); // an empty file, which no system starts
        Assert.Matches($@"^error: the built program cannot be started\n  note: .+\n  help: check that programs may run from {Regex.Escape(root)}\n$", writer.ToString());
    }

    /// <summary>Runs the command line in this process for the machine, with the places and the search given.</summary>
    private static (int Code, string Output, string Error) RunWithPlaces(Target? host, Func<string?> places, Func<ClangSearch> find, params string[] arguments)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = Command.Run(arguments, output, error, find, host, places);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public void The_program_takes_the_commands_input_output_and_error_the_words_given_and_the_callers_directory()
    {
        // all three streams are inherited, nothing redirected; the words after `--`, as cargo takes them, as they were given
        var info = Processes.Inheriting("program", ["a", "b c", ""]);
        Assert.Equal(
            (false, false, false, false, ""),
            (info.UseShellExecute, info.RedirectStandardInput, info.RedirectStandardOutput, info.RedirectStandardError, info.WorkingDirectory));
        Assert.Equal(["a", "b c", ""], info.ArgumentList);
        Assert.Empty(Processes.Inheriting("program", []).ArgumentList);
    }

    [Fact]
    public void On_linux_an_interrupt_or_a_quit_ends_the_program_alone_and_the_command_ends_with_its_code()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // Windows sends Ctrl-C to every process of a console, the test's own among them: nothing checks it there
        }

        OutlivesAnInterrupt(Host, [Dll, "exec", "while true {\n}"], Path.Combine(root, "cache"));
        NoPlaceLeft(made: true);
    }

    /// <summary>
    /// A command waits its program out: one that runs an endless program outlives an interrupt and a quit, and ends with 128 + 2
    /// once the program got the interrupt. On Linux alone; <c>SelfHostTests</c> holds stage 1's command to it too.
    /// </summary>
    internal static void OutlivesAnInterrupt(string host, string[] words, string cache)
    {
        var info = new System.Diagnostics.ProcessStartInfo(host) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in words)
        {
            info.ArgumentList.Add(a);
        }

        info.Environment["XDG_CACHE_HOME"] = cache;
        using var command = System.Diagnostics.Process.Start(info)!;
        try
        {
            var program = ProgramOf(command.Id, TimeSpan.FromMinutes(2));
            Assert.Equal(0, Kill(command.Id, 2));
            Assert.Equal(0, Kill(command.Id, 3));
            Assert.False(command.WaitForExit(1000), "the command ended by the interrupt or the quit sent to it");
            Assert.Equal(0, Kill(program, 2));
            Assert.True(command.WaitForExit(30000), "the command did not end when its program did");
            Assert.Equal((130, "", ""), (command.ExitCode, command.StandardOutput.ReadToEnd(), command.StandardError.ReadToEnd()));
        }
        finally
        {
            if (!command.HasExited)
            {
                command.Kill(entireProcessTree: true);
            }
        }
    }

    /// <summary>The process number of the built program the command started, a child named <c>program</c> and not the clang of the build, read from <c>/proc</c>.</summary>
    private static int ProgramOf(int command, TimeSpan limit)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.Elapsed < limit)
        {
            foreach (var task in Directory.EnumerateDirectories($"/proc/{command}/task"))
            {
                string children;
                try
                {
                    children = File.ReadAllText(Path.Combine(task, "children"));
                }
                catch (IOException)
                {
                    continue; // a thread of the command that ended between the listing and the read
                }

                foreach (var child in children.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    try
                    {
                        if (File.ReadAllText($"/proc/{child}/cmdline").Split('\0')[0].EndsWith("/program", StringComparison.Ordinal))
                        {
                            return int.Parse(child, System.Globalization.CultureInfo.InvariantCulture);
                        }
                    }
                    catch (IOException)
                    {
                        // a clang that ended between the two reads
                    }
                }
            }

            Thread.Sleep(100);
        }

        throw new TimeoutException($"the command {command} started no program within {limit}");
    }

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int process, int signal);
}
