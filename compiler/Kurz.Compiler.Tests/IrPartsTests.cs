using System.Runtime.InteropServices;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The parts of a test build's machine code (design record, section 2; issue K1233): what each part of a module holds, which builds are compiled in
/// parts, and that a program built so does what it does built whole. <c>RunTests</c> runs the corpus in one part and in two.
/// </summary>
public sealed class IrPartsTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-parts-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>
    /// A module with one of each kind of line. The quote and the <c>@</c> of its text and the <c>!3</c> of its file's name are no names, and
    /// <c>@bare.other</c>, which <c>First.1</c> and <c>main</c> call, is not the <c>@bare</c> its name starts with; stage 1's own tests hold
    /// the same module to the same parts (<c>tests-ir-parts.kz</c>).
    /// </summary>
    private const string Module = """
        target triple = "x86_64-unknown-linux-gnu"
        %"Pair" = type { i64, ptr }
        @"text" = private unnamed_addr constant [4 x i8] c"a\22@b", align 1
        @"table" = private unnamed_addr constant { i64, ptr } { i64 1, ptr @"text" }
        @"count" = internal global i64 0
        @"held" = internal thread_local(localexec) global i64 0
        @"unread" = internal global ptr @"Second.2"
        module asm ".type bare, @function"
        module asm ".symver puts, puts@GLIBC_2.2.5"
        declare dso_local void @bare()
        declare i32 @puts(ptr)
        declare void @bare.other()
        define internal i64 @"First.1"(ptr %a0) uwtable !dbg !5 {
          %t0 = load i64, ptr @"count", !dbg !7
          %t1 = call i64 @"Small.3"(ptr @"table"), !dbg !7
          call void @bare.other()
          ret i64 %t1
        }
        define internal i64 @"Second.2"(ptr byval({ i64 }) %a0, i64 %a1) uwtable {
          %t0 = load i64, ptr @"count"
          store i64 %t0, ptr @"held"
          %t1 = call i64 @"Small.3"(ptr @"text")
          ret i64 %t1
        }
        define internal i64 @"Small.3"(ptr %a0) alwaysinline {
          %t0 = call i32 @puts(ptr %a0)
          ret i64 0
        }
        define internal void @"Bare.4"() uwtable {
          call void @bare()
          ret void
        }
        define i32 @main(i32 %a0, ptr %a1) uwtable {
          %t0 = call i64 @"First.1"(ptr @"held")
          call void @bare.other()
          call void @"Bare.4"()
          ret i32 0
        }
        !llvm.dbg.cu = !{!0}
        !llvm.module.flags = !{!2}
        !0 = distinct !DICompileUnit(language: DW_LANG_C, file: !1)
        !1 = !DIFile(filename: "a@b!3.kz", directory: ".")
        !2 = !{i32 2, !"Debug Info Version", i32 3}
        !3 = !DIFile(filename: "unread.kz", directory: ".")
        !5 = distinct !DISubprogram(name: "First", file: !6, type: !8, unit: !0)
        !6 = !DIFile(filename: "first.kz", directory: ".")
        !7 = !DILocation(line: 1, column: 0, scope: !5)
        !8 = !DISubroutineType(types: !{null})

        """;

    /// <summary>
    /// The first of two parts: the first functions, <c>Bare.4</c> too, which calls what the assembly defines, the globals they name, each
    /// one that another part names <c>hidden</c>, and the global that no function names.
    /// </summary>
    private const string First = """
        target triple = "x86_64-unknown-linux-gnu"
        %"Pair" = type { i64, ptr }
        @"text" = private unnamed_addr constant [4 x i8] c"a\22@b", align 1
        @"table" = private unnamed_addr constant { i64, ptr } { i64 1, ptr @"text" }
        @"count" = internal global i64 0
        @"held" = hidden thread_local(localexec) global i64 0
        @"unread" = internal global ptr @"Second.2"
        module asm ".type bare, @function"
        module asm ".symver puts, puts@GLIBC_2.2.5"
        declare dso_local void @bare()
        declare i32 @puts(ptr)
        declare void @bare.other()
        define hidden i64 @"First.1"(ptr %a0) uwtable !dbg !5 {
          %t0 = load i64, ptr @"count", !dbg !7
          %t1 = call i64 @"Small.3"(ptr @"table"), !dbg !7
          call void @bare.other()
          ret i64 %t1
        }
        define internal i64 @"Second.2"(ptr byval({ i64 }) %a0, i64 %a1) uwtable {
          %t0 = load i64, ptr @"count"
          store i64 %t0, ptr @"held"
          %t1 = call i64 @"Small.3"(ptr @"text")
          ret i64 %t1
        }
        define internal i64 @"Small.3"(ptr %a0) alwaysinline {
          %t0 = call i32 @puts(ptr %a0)
          ret i64 0
        }
        define hidden void @"Bare.4"() uwtable {
          call void @bare()
          ret void
        }
        !llvm.dbg.cu = !{!0}
        !llvm.module.flags = !{!2}
        !0 = distinct !DICompileUnit(language: DW_LANG_C, file: !1)
        !1 = !DIFile(filename: "a@b!3.kz", directory: ".")
        !2 = !{i32 2, !"Debug Info Version", i32 3}
        !5 = distinct !DISubprogram(name: "First", file: !6, type: !8, unit: !0)
        !6 = !DIFile(filename: "first.kz", directory: ".")
        !7 = !DILocation(line: 1, column: 0, scope: !5)
        !8 = !DISubroutineType(types: !{null})

        """;

    /// <summary>The second: <c>main</c>, with what it names declared.</summary>
    private const string Second = """
        target triple = "x86_64-unknown-linux-gnu"
        %"Pair" = type { i64, ptr }
        @"held" = external dso_local thread_local(localexec) global i8
        module asm ".symver puts, puts@GLIBC_2.2.5"
        declare void @bare.other()
        declare dso_local i64 @"First.1"(ptr %a0)
        declare dso_local void @"Bare.4"()
        define i32 @main(i32 %a0, ptr %a1) uwtable {
          %t0 = call i64 @"First.1"(ptr @"held")
          call void @bare.other()
          call void @"Bare.4"()
          ret i32 0
        }
        !llvm.dbg.cu = !{!0}
        !llvm.module.flags = !{!2}
        !0 = distinct !DICompileUnit(language: DW_LANG_C, file: !1)
        !1 = !DIFile(filename: "a@b!3.kz", directory: ".")
        !2 = !{i32 2, !"Debug Info Version", i32 3}

        """;

    private static List<string> Parts(string ir, int size) => [.. IrParts.Of(ir, size).Select(p => p())];

    [Fact]
    public void Each_part_holds_a_run_of_the_functions_and_declares_what_it_names_of_another()
    {
        var module = Module.ReplaceLineEndings("\n");
        Assert.Equal([First.ReplaceLineEndings("\n"), Second.ReplaceLineEndings("\n")], Parts(module, 500));

        // a module whose functions fit into one part, and one that is smaller than a part, stay the text they were
        Assert.Equal([module], Parts(module, 1000));
        Assert.Equal([module], Parts(module, module.Length));

        // a function `alwaysinline` and a string's bytes stand in each part that names them, and in no other
        var four = Parts(module, 200);
        Assert.Equal(4, four.Count);
        Assert.Equal([true, true, false, false], four.Select(p => p.Contains("define internal i64 @\"Small.3\"(ptr %a0) alwaysinline {\n", StringComparison.Ordinal)));
        Assert.Equal([true, true, false, false], four.Select(p => p.Contains("@\"text\" = private unnamed_addr constant [4 x i8]", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(0, new[] { true, true, false, false })]
    [InlineData(1, new[] { true, false, false, false })]
    public void A_text_whose_line_is_longer_than_the_limit_stands_in_one_part(int more, bool[] held)
    {
        const string Before = "@\"text\" = private unnamed_addr constant [4 x i8] c\"a\\22@b";
        const string After = "\", align 1\n";
        var line = Before + new string('x', IrParts.CopiedText - Before.Length - After.Length + more) + After;
        Assert.Equal(IrParts.CopiedText + more, line.Length);
        var parts = Parts(Module.ReplaceLineEndings("\n").Replace(Before + After, line, StringComparison.Ordinal), 200);
        var stands = more == 0 ? line : line.Replace("private", "hidden", StringComparison.Ordinal); // a name that other parts read is `hidden` where it stands
        Assert.Equal(held, parts.Select(p => p.Contains(stands, StringComparison.Ordinal)));
    }

    [Fact]
    public void Each_part_that_counts_for_a_function_holds_the_name_it_counts_under()
    {
        // LLVM reads the text of the name where it counts, and ended clang with a signal where a part declared it (issue K1358)
        const string name = "@__profn_7 = private constant [4 x i8] c\"Same\"\n";
        var module = Module.ReplaceLineEndings("\n").Replace("module asm \".type", $"{name}module asm \".type", StringComparison.Ordinal)
            .Replace("  call void @bare.other()\n", "  call void @llvm.instrprof.increment(ptr @__profn_7, i64 1, i32 1, i32 0)\n", StringComparison.Ordinal);
        var two = Parts(module, 550);
        Assert.Equal(2, two.Count);
        Assert.All(two, p => Assert.Contains($"\n{name}", p, StringComparison.Ordinal));
        Assert.All(two, p => Assert.Contains("(ptr @__profn_7, i64 1, i32 1, i32 0)", p, StringComparison.Ordinal)); // both count
    }

    private EmittedProgram Compiled(string text, bool release = false, bool tests = false, bool coverage = false, bool fuzz = false, params string[] grants) =>
        Builder.Compile(SourceText.FromString("program.kz", text.ReplaceLineEndings("\n")), grants, toolchain.Runtime, testBuild: !release, tests: tests, coverage: coverage, fuzz: fuzz).Program!;

    /// <summary>Builds the program in parts of this size and gives the arguments of clang's calls, in the order they started.</summary>
    private List<List<string>> Calls(EmittedProgram program, string name, int part, out string executable, int jobs = 1)
    {
        var calls = new List<List<string>>();
        var folder = Path.Combine(root, name);
        executable = Path.Combine(folder, OperatingSystem.IsWindows() ? "program.exe" : "program");
        Directory.CreateDirectory(folder);
        Builder.Build(program, toolchain.Clang.Watched(a => { lock (calls) { calls.Add([.. a]); } }), folder, executable, jobs, null, part: part);
        return calls;
    }

    /// <summary>A program that prints, reads a thread's storage in an actor, loops over a range and a map, reads a list by an index and ends in an error with a trace over three functions.</summary>
    private const string Shop = """
        data Item(string Name, int Price)

        actor Till() {
            mut int sum = 0
            pub int Take(Item item) {
                sum = sum + item.Price
                return sum
            }
        }

        int Third(List<int> all, int at) => all[at]
        int Second(List<int> all) => Third(all, all.Count)
        int First(List<int> all) => Second(all) + 1

        till = spawn Till()
        mut prices = Map<string, int>()
        for i in 0..<3 {
            prices["item {i}"] = till.Take(Item("item {i}", i * 7))
        }

        for name, sum in prices {
            print("{name}: {sum}")
        }

        print(First([1, 2]))
        """;

    /// <summary>The bytes of an object, on Windows with none of the time clang writes at byte 4 of its header.</summary>
    private static byte[] Object(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (OperatingSystem.IsWindows())
        {
            bytes.AsSpan(4, 4).Clear();
        }

        return bytes;
    }

    [Fact]
    public void A_program_in_parts_is_compiled_by_a_call_for_each_and_linked_by_one_and_does_what_it_does_built_whole()
    {
        var program = Compiled(Shop);
        var whole = Assert.Single(Calls(program, "whole", IrParts.Size, out var first)); // a small program keeps its one call
        Assert.Contains(" -x ir - ", $" {string.Join(' ', whole)} ", StringComparison.Ordinal);
        Assert.DoesNotContain("-c", whole);

        var calls = Calls(program, "parts", 300_000, out var second);
        Assert.InRange(calls.Count, 4, 20);
        Assert.All(calls.SkipLast(1), c => Assert.Contains(" -c -x ir - ", $" {string.Join(' ', c)} ", StringComparison.Ordinal));
        var objects = calls.SkipLast(1).Select(c => c[c.IndexOf("-o") + 1]).ToList();
        Assert.Equal(objects, calls[^1].Take(objects.Count)); // in the order of the parts
        Assert.Equal(second, calls[^1][calls[^1].IndexOf("-o") + 1]);

        // what it prints, its exit code, and the error with its line and, on Linux, the file and the line of each frame: Windows writes no trace
        var ran = Processes.Capture(first, [], root, TimeSpan.FromSeconds(30));
        Assert.Contains("item 2: 21", ran.Output, StringComparison.Ordinal);
        Assert.StartsWith("error: index-out-of-range at program.kz:11", ran.Error, StringComparison.Ordinal);
        Assert.Equal(OperatingSystem.IsLinux(), ran.Error.Contains("program.kz:12", StringComparison.Ordinal));

        // as many processors as there are give the same objects: the split reads the program alone. Both builds stand in one folder, since an
        // object for Windows names its own path, and the program runs once, linked from the second build's
        var alone = objects.Select(Object).ToList();
        objects.ForEach(File.Delete);
        var beside = Calls(program, "parts", 300_000, out _, jobs: 4);
        Assert.Equal(calls[^1], beside[^1]);
        Assert.Equal(calls.Count, beside.Count);
        Assert.All(objects.Zip(alone), pair => Assert.Equal(pair.Second, Object(pair.First)));
        Assert.Equal(ran, Processes.Capture(second, [], root, TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void A_release_build_and_a_program_with_an_asm_or_a_naked_function_stay_one_part()
    {
        // section 2; the test build of the first, the control, is made in parts
        const string plain = "print(1)\n";
        Assert.NotEmpty(Calls(Compiled(plain), "plain", 300_000, out _).Skip(1));
        Assert.Single(Calls(Compiled(plain, release: true), "release", 300_000, out _));
        if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            Assert.Single(Calls(Compiled("mut long n = 1\nraw {\n    asm(\"add {r}, 1\", r = inout(reg) n)\n}\n\nprint(n)\n", grants: "raw"), "asm", 300_000, out _));
            Assert.Single(Calls(Compiled("naked long Seven() {\n    asm(\"mov eax, 7\", \"ret\")\n}\n\nprint(Seven())\n", grants: "raw"), "naked", 300_000, out _));
        }
    }

    [Fact]
    public void A_program_that_counts_what_a_fuzzer_reads_is_built_in_parts_too()
    {
        // section 2 (assumed, question 6): the sections that LLVM fills for each object are read as one by the program
        var program = Compiled("int F(int x) => x > 3 ? x : 3\n\ntest \"a\" (int n) {\n    check F(n) >= 3\n}\n", tests: true, fuzz: true);
        Assert.Single(Calls(program, "whole", IrParts.Size, out var whole));
        Assert.InRange(Calls(program, "parts", 300_000, out var parts).Count, 4, 20);
        var environment = new Dictionary<string, string?> { [TestRunner.Variable] = "0.0", [TestRunner.SeedVariable] = "5" };
        var ran = Processes.Capture(whole, [], root, TimeSpan.FromSeconds(30), environment);
        Assert.Equal((0, "test \"a\" ... ok\n", ""), (ran.Code, ran.Output.ReplaceLineEndings("\n"), ran.Error));
        Assert.Equal(ran, Processes.Capture(parts, [], root, TimeSpan.FromSeconds(30), environment));
    }

    [Fact]
    public void A_clang_the_system_killed_fails_the_build_with_the_way_to_less_memory()
    {
        // section 2 (assumed, question 4)
        if (OperatingSystem.IsWindows())
        {
            return; // no signal ends a process there
        }

        var clang = Path.Combine(root, "clang-23");
        var source = Path.Combine(root, "a.kz");
        File.WriteAllText(source, "print(1)\n");
        foreach (var ending in (string[])["kill -9 $$", "echo 'clang-23: error: unable to execute command: Killed' >&2; exit 254"])
        {
            var script = Path.Combine(root, "script");
            File.WriteAllText(script, $"#!/bin/sh\n{ending}\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Assert.Equal((0, "", ""), Processes.Capture("cp", [script, clang], null, TimeSpan.FromSeconds(30))); // a file this process wrote does not start beside a fork
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.Equal(1, Command.Run(["build", source], output, error, () => Clang.Find(root, null, windows: false, _ => new Processes.BoundedRun(0, "clang version 23.1.4\n", string.Empty, true, string.Empty))));
            Assert.Equal(
                $"error: clang did not build the program\n  note: {clang} was killed, as the system ends a process where memory runs out\n  help: give the build more memory, or fewer processors, or a lower `--jobs` where it takes one, since it runs at most one clang for each\n",
                error.ToString().ReplaceLineEndings("\n"));
        }
    }
}
