using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The clang search over a path and a Program Files directory the test makes, with the
/// answers to <c>--version</c> given, and the lines of the command's failure for each outcome
/// (design record, section 2: the places, the pinned major, its refusal and the refusal of Apple's
/// clang, and the words of the failures, shown); and the search over this machine's own
/// environment, which finds the pinned major or fails, on every machine.
/// </summary>
public sealed class ClangTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-clang-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>A directory under the test's own, holding an empty file of each name given.</summary>
    private string Dir(string name, params string[] files)
    {
        var directory = Path.Combine(root, name);
        Directory.CreateDirectory(directory);
        foreach (var file in files)
        {
            var path = Path.Combine(directory, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);
        }

        return directory;
    }

    private static string PathOf(params string[] directories) => string.Join(Path.PathSeparator, directories);

    /// <summary>The answer given for each file, as a clang that ended with 0 writes it; no other file is asked.</summary>
    private static Func<string, Processes.BoundedRun> Answers(params (string File, string Answer)[] answers) =>
        file => new Processes.BoundedRun(0, answers.Single(a => a.File == file).Answer, string.Empty, true, string.Empty);

    [Fact]
    public void The_versioned_name_anywhere_on_the_path_comes_before_the_bare_name()
    {
        var a = Dir("a", "clang");
        var b = Dir("b", "clang-23");
        var search = Clang.Find(PathOf(a, b), null, windows: false, Answers(
            (Path.Combine(a, "clang"), "clang version 20.1.2\n"),
            (Path.Combine(b, "clang-23"), "Ubuntu clang version 23.1.4 (++20261020091207+0123456789ab-1~exp1~20261020091224.17)\nTarget: x86_64-pc-linux-gnu\n")));
        Assert.Equal((Path.Combine(b, "clang-23"), "23.1.4"), (search.Found?.Path, search.Found?.Version));
        Assert.Equal(["clang-23 on the path"], search.Looked);
    }

    [Fact]
    public void The_bare_name_is_taken_where_no_directory_of_the_path_holds_the_versioned_one()
    {
        var a = Dir("a", "clang.exe");
        var search = Clang.Find(PathOf(Dir("empty"), a), null, windows: true, Answers((Path.Combine(a, "clang.exe"), "clang version 23.1.4\nTarget: x86_64-pc-windows-msvc\n")));
        Assert.Equal((Path.Combine(a, "clang.exe"), "23.1.4"), (search.Found?.Path, search.Found?.Version));
        Assert.Equal(["clang-23.exe on the path", "clang.exe on the path"], search.Looked);
    }

    [Theory]
    [InlineData(0, 120)]
    [InlineData(1 << 20, 135)]
    [InlineData(28 << 20, 540)]
    public void The_bound_on_a_clang_grows_with_the_ir_it_reads(long ir, int seconds) => Assert.Equal(TimeSpan.FromSeconds(seconds), Clang.LimitFor(ir));

    [Fact]
    public void Every_call_of_the_clang_of_a_build_is_bound_by_its_ir()
    {
        var calls = File.ReadAllLines(Path.Combine(CorpusTests.Root, "compiler", "Kurz.Compiler", "Build", "Clang.cs")).Where(l => l.Contains("Processes.Capture(Path", StringComparison.Ordinal)).ToList();
        // a question about the processor reads an empty file, and the one for the place of the linker no file: no IR
        var questions = calls.Where(l => l.Contains(" empty], work.FullName, TimeSpan.FromSeconds(30))", StringComparison.Ordinal)
            || l.Contains("-print-prog-name={LinkerName(machine)}\"], null, TimeSpan.FromSeconds(30))", StringComparison.Ordinal)).ToList();
        Assert.Equal((7, 4), (calls.Count, questions.Count));
        Assert.All(calls.Except(questions), l => Assert.Contains("LimitFor(", l, StringComparison.Ordinal));
    }

    [Fact]
    public void The_first_place_that_holds_a_clang_decides_and_its_refusal_ends_the_search()
    {
        var a = Dir("a", "clang-23");
        var b = Dir("b", "clang-23");
        var refused = Path.Combine(a, "clang-23");
        var search = Clang.Find(PathOf(a, b), null, windows: false, Answers((refused, "clang version 20.1.2\n"), (Path.Combine(b, "clang-23"), "clang version 23.1.4\n")));
        Assert.Equal((null, refused, "20.1.2"), (search.Found, search.Place, search.Version));
        Assert.Equal(
            $"error: clang 20.1.2 is not LLVM 23\n  note: found at {refused}\n  help: install LLVM 23, ahead of this clang on the path\n",
            Command.Failure(search));
    }

    [Theory]
    [InlineData(-1, "", "", true, "`clang` did not start: Permission denied", "`clang` did not start: Permission denied")]
    [InlineData(-1, "", "waits\n", false, "\n`clang` gave no answer within 30 s and was ended", "`clang` gave no answer within 30 s and was ended and wrote:\n    waits")]
    [InlineData(127, "", "clang: error while loading shared libraries: libLLVM.so.23\nsecond\n", true, "", "it ended with the exit code 127 and wrote:\n    clang: error while loading shared libraries: libLLVM.so.23\n    second")]
    [InlineData(1, "clang version 23.1.4\n", "", true, "", "it ended with the exit code 1 and wrote:\n    clang version 23.1.4")]
    [InlineData(1, "", "", true, "", "it ended with the exit code 1")]
    public void A_file_that_gives_no_answer_is_refused_with_what_stopped_it_and_no_word_on_its_release(int code, string output, string wrote, bool answered, string note, string said)
    {
        // issue K1048: the search ends there, and the clang of the pinned major behind it is not asked, as for every refusal
        var a = Dir("a", "clang-23");
        var file = Path.Combine(a, "clang-23");
        var asked = new List<string>();
        var search = Clang.Find(PathOf(a, Dir("b", "clang-23")), null, windows: false, f =>
        {
            asked.Add(f);
            return new Processes.BoundedRun(code, output, wrote, answered, note);
        });
        Assert.Equal([file], asked);
        Assert.Equal((null, file, null, code), (search.Found, search.Place, search.Version, search.NoAnswer?.Code));
        Assert.Equal($"error: the clang found gave no answer to `--version`\n  note: found at {file}\n  note: {said}\n  help: check that `{file} --version` runs\n", Command.Failure(search));
    }

    [Fact]
    public void A_file_that_does_not_run_is_named_with_the_reason_the_system_gives()
    {
        // an empty file, which Linux gives no right to run and which is no program on Windows
        var name = OperatingSystem.IsWindows() ? "clang.exe" : "clang";
        var a = Dir("a", name);
        var file = Path.Combine(a, name);
        var search = Clang.Find(a, null, OperatingSystem.IsWindows(), f => Processes.Bounded(f, ["--version"], null, TimeSpan.FromSeconds(30)));
        Assert.Equal((null, file, -1), (search.Found, search.Place, search.NoAnswer?.Code));
        Assert.StartsWith($"error: the clang found gave no answer to `--version`\n  note: found at {file}\n  note: `{file}` did not start: ", Command.Failure(search), StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_whose_answer_names_no_clang_release_is_refused()
    {
        const string answer = "gcc (GCC) 13.2.0\n";
        var a = Dir("a", "clang");
        var search = Clang.Find(PathOf(a), null, windows: false, Answers((Path.Combine(a, "clang"), answer)));
        Assert.Equal((null, Path.Combine(a, "clang"), null), (search.Found, search.Place, search.Version));
        Assert.Equal(
            $"error: the clang found names no release in its answer to `--version`\n  note: found at {Path.Combine(a, "clang")}\n  help: install LLVM 23, ahead of this clang on the path\n",
            Command.Failure(search));
    }

    [Fact]
    public void Apple_clang_is_refused_whatever_number_its_answer_names()
    {
        var a = Dir("a", "clang");
        var file = Path.Combine(a, "clang");
        var search = Clang.Find(PathOf(a), null, windows: false, Answers((file, "Apple clang version 23.0.0 (clang-2300.0.13.3)\nTarget: arm64-apple-darwin25.0.0\n")));
        Assert.Equal((null, file, null, true), (search.Found, search.Place, search.Version, search.Apple));
        Assert.Equal(
            $"error: the clang found is Apple clang, whose version names no LLVM release\n  note: found at {file}\n  help: install LLVM 23, ahead of this clang on the path\n",
            Command.Failure(search));
    }

    [Fact]
    public void A_search_that_finds_nothing_names_every_place_it_looked_at()
    {
        var empty = Dir("empty");
        var programFiles = Dir("program-files");
        var elsewhere = Clang.Find(PathOf(empty), programFiles, windows: false, Answers());
        Assert.Equal((null, null), (elsewhere.Found, elsewhere.Place));
        Assert.Equal("error: no clang found\n  note: looked for clang-23 and clang on the path\n  help: install LLVM 23\n", Command.Failure(elsewhere));
        var windows = Clang.Find(PathOf(empty), programFiles, windows: true, Answers());
        Assert.Equal(["clang-23.exe on the path", "clang.exe on the path", Path.Combine(programFiles, "LLVM", "bin", "clang.exe")], windows.Looked);
        Assert.Equal(
            $"error: no clang found\n  note: looked for clang-23.exe and clang.exe on the path and in the LLVM installer directory, {Path.Combine(programFiles, "LLVM", "bin")}\n  help: install LLVM 23\n",
            Command.Failure(windows));
    }

    [Fact]
    public void On_Windows_the_installer_directory_is_tried_after_the_path_and_elsewhere_never()
    {
        var programFiles = Dir("program-files", Path.Combine("LLVM", "bin", "clang.exe"));
        var installed = Path.Combine(programFiles, "LLVM", "bin", "clang.exe");
        var windows = Clang.Find(PathOf(Dir("empty")), programFiles, windows: true, Answers((installed, "clang version 23.1.4\n")));
        Assert.Equal(installed, windows.Found?.Path);
        var elsewhere = Clang.Find(PathOf(Dir("empty")), programFiles, windows: false, Answers((installed, "clang version 23.1.4\n")));
        Assert.Equal((null, null), (elsewhere.Found, elsewhere.Place));
        var refused = Clang.Find(PathOf(Dir("empty")), programFiles, windows: true, Answers((installed, "clang version 22.1.0\n")));
        Assert.Equal(
            $"error: clang 22.1.0 is not LLVM 23\n  note: found at {installed}\n  help: install LLVM 23\n",
            Command.Failure(refused));
    }

    [Theory]
    [InlineData("clang version 23.1.4\nTarget: x86_64-pc-windows-msvc\n", "23.1.4")]
    [InlineData("Ubuntu clang version 23.1.4 (++20261020091207+0123456789ab-1~exp1~20261020091224.17)\n", "23.1.4")]
    [InlineData("Apple clang version 17.0.0 (clang-1700.0.13.3)\n", null)] // Apple's own number, built from LLVM 19
    [InlineData("gcc (GCC) 13.2.0\n", null)]
    [InlineData("", null)]
    public void The_release_is_read_from_the_answer_as_each_distribution_words_it(string answer, string? release) =>
        Assert.Equal(release, Clang.ReadVersion(answer));

    [Fact]
    public void A_cpu_is_described_by_the_classes_whose_macros_clang_defines_for_it_and_the_features_its_driver_passes()
    {
        // section 2 and R18: x86-64 has the baseline's classes, x86-64-v2 adds SSE3 to SSE4.2 and no SHA, goldmont SHA and AES and no
        // AVX, native this machine's, with the features the driver passes for it; a CPU clang does not know is null, with the target
        // clang builds for
        var clang = Clang.Find().Found ?? throw new InvalidOperationException("no clang of the pinned major is found");
        var baseline = clang.DescribeCpu("x86-64", x86: true, out var target)!;
        Assert.Equal(["X86.X86Base", "X86.Sse", "X86.Sse2"], baseline.Classes); // as clang names them, not as the compiler's own table does
        Assert.Equal("x86-64", baseline.Name);
        Assert.StartsWith("x86_64-", target, StringComparison.Ordinal);
        var v2 = clang.DescribeCpu("x86-64-v2", x86: true, out _)!;
        Assert.Equal(["X86.X86Base", "X86.Sse", "X86.Sse2", "X86.Sse3", "X86.Ssse3", "X86.Sse41", "X86.Sse42", "X86.Popcnt"], v2.Classes);
        Assert.Empty(v2.Features); // the driver passes the CPU's name alone, which carries its features to LLVM
        var goldmont = clang.DescribeCpu("goldmont", x86: true, out _)!;
        Assert.Contains("X86.Sha", goldmont.Classes);
        Assert.Contains("X86.Aes", goldmont.Classes);
        Assert.DoesNotContain("X86.Avx", goldmont.Classes);
        var native = clang.DescribeCpu("native", x86: true, out _)!;
        var sha = (System.Runtime.Intrinsics.X86.X86Base.CpuId(7, 0).Ebx & (1 << 29)) != 0;
        Assert.Equal(
            (System.Runtime.Intrinsics.X86.Sse41.IsSupported, System.Runtime.Intrinsics.X86.Aes.IsSupported, sha),
            (native.Classes.Contains("X86.Sse41"), native.Classes.Contains("X86.Aes"), native.Classes.Contains("X86.Sha")));
        Assert.Equal(sha, native.Features.Contains("+sha")); // for `native` the driver passes the machine's features, each by its name
        Assert.Null(clang.DescribeCpu("pentium9", x86: true, out var unknown));
        Assert.Equal(target, unknown);
        Assert.Null(clang.DescribeCpu("cortex-a72", x86: true, out var other)); // a CPU of another architecture, unknown for x86-64 (section 2)
        Assert.Equal(target, other);
    }

    [Fact]
    public void This_machine_has_the_clang_of_the_pinned_major()
    {
        // the record's requirement on every machine that builds: a machine without it fails here, with the command's own lines
        var search = Clang.Find();
        Assert.True(search.Found is not null, Command.Failure(search));
        Assert.StartsWith("23.", search.Found!.Version, StringComparison.Ordinal);
    }

    [Fact]
    public void A_release_build_aligns_every_function_at_64_bytes_and_a_test_build_leaves_llvms_alignment()
    {
        // section 2: the arguments `Build` gives clang, with `-S`, compile three functions of IR to assembly; in a release build
        // the directive that aligns each function is `.p2align 6`, 64 bytes, and in a test build each is the one clang writes
        // with no option of alignment, LLVM's own for the target (16 bytes on x86-64, `.prefalign 4` on ELF and `.p2align 4` on
        // COFF). The functions are read as ELF names them (`.type f,@function`) and as COFF does (`.def f;` with `.type 32;`),
        // with a floor of three and every label found, so that a reading that finds no function, or no label, fails
        var clang = Clang.Find().Found;
        Assert.True(clang is not null, "no clang");
        var ir = Path.Combine(root, "align.ll");
        File.WriteAllText(ir, """
            define i64 @first(i64 %x) noinline {
              %y = mul i64 %x, 3
              ret i64 %y
            }

            define i64 @second(i64 %x) noinline {
              %y = call i64 @first(i64 %x)
              %z = add i64 %y, 1
              ret i64 %z
            }

            define i32 @main() {
              %r = call i64 @second(i64 2)
              %t = trunc i64 %r to i32
              ret i32 %t
            }

            """);
        foreach (var release in new[] { true, false })
        {
            var assembly = Path.Combine(root, release ? "release.s" : "test.s");
            var (code, _, error) = Processes.Capture(clang!.Path, [.. clang.Arguments(ir, assembly, [], release, lines: false), "-S"], null, TimeSpan.FromMinutes(1));
            Assert.True(code == 0, error);
            var aligned = Alignments(File.ReadAllLines(assembly));
            Assert.True(aligned.Count >= 3, string.Join("\n", aligned));
            if (release)
            {
                Assert.All(aligned, f => Assert.Matches(@"^\t\.p2align\t6(,|$)", f.Directive));
            }
            else
            {
                var plain = Path.Combine(root, "plain.s");
                var (plainCode, _, plainError) = Processes.Capture(clang.Path, ["-O0", ir, "-o", plain, "-S"], null, TimeSpan.FromMinutes(1));
                Assert.True(plainCode == 0, plainError);
                var own = Alignments(File.ReadAllLines(plain));
                Assert.All(own, f => Assert.StartsWith("\t.", f.Directive, StringComparison.Ordinal));
                Assert.Equal(own, aligned);
            }
        }
    }

    [Fact]
    public void A_release_build_aligns_every_loop_at_64_bytes_and_a_test_build_leaves_llvms_alignment()
    {
        // section 2: the arguments `Build` gives clang, with `-S`, compile a function with a loop to assembly; in a release build the
        // directive that aligns the head of each loop, the block LLVM's comment below its label calls a loop's header, is `.p2align 6`,
        // 64 bytes, where LLVM aligns it at 16 bytes on x86-64 and not at all on 64-bit Arm, and in a test build each is the one clang
        // writes with no option at `-O0`. The heads are read with a floor of one, so that a reading that finds no loop fails
        var clang = Clang.Find().Found;
        Assert.True(clang is not null, "no clang");
        var ir = Path.Combine(root, "loops.ll");
        File.WriteAllText(ir, """
            define i64 @fold(ptr %p, i64 %n) noinline {
            entry:
              br label %loop

            loop:
              %i = phi i64 [ 0, %entry ], [ %next, %loop ]
              %acc = phi i64 [ 0, %entry ], [ %acc2, %loop ]
              %at = getelementptr i64, ptr %p, i64 %i
              %v = load volatile i64, ptr %at
              %acc2 = xor i64 %acc, %v
              %next = add i64 %i, 1
              %done = icmp eq i64 %next, %n
              br i1 %done, label %exit, label %loop

            exit:
              ret i64 %acc2
            }

            define i32 @main() {
              %a = alloca [4 x i64]
              store [4 x i64] [i64 1, i64 2, i64 3, i64 4], ptr %a
              %r = call i64 @fold(ptr %a, i64 4)
              %t = trunc i64 %r to i32
              ret i32 %t
            }

            """);
        foreach (var release in new[] { true, false })
        {
            var assembly = Path.Combine(root, release ? "loops-release.s" : "loops-test.s");
            var (code, _, error) = Processes.Capture(clang!.Path, [.. clang.Arguments(ir, assembly, [], release, lines: false), "-S"], null, TimeSpan.FromMinutes(1));
            Assert.True(code == 0, error);
            var heads = LoopHeads(File.ReadAllLines(assembly));
            Assert.NotEmpty(heads);
            if (release)
            {
                Assert.All(heads, d => Assert.Matches(@"^\t\.p2align\t6(,|$)", d));
            }
            else
            {
                var plain = Path.Combine(root, "loops-plain.s");
                var (plainCode, _, plainError) = Processes.Capture(clang.Path, ["-O0", ir, "-o", plain, "-S"], null, TimeSpan.FromMinutes(1));
                Assert.True(plainCode == 0, plainError);
                Assert.Equal(LoopHeads(File.ReadAllLines(plain)), heads);
            }
        }
    }

    [Fact]
    public void A_release_build_for_windows_on_arm_leaves_llvms_alignment_of_loops_whose_unwind_data_llvm_cannot_write()
    {
        // section 2 (issue K1053): LLVM 23 ends in an error of its own where a function of Windows on 64-bit Arm that has unwind data holds an aligned loop, so
        // that a release build has no alignment of loops there; the object of such a function is written with the options of that system
        Assert.Equal(["-O2", "-mllvm", "-align-all-functions=6"], Clang.ReleaseFor(windowsOnArm: true));
        Assert.Equal(["-O2", "-mllvm", "-align-all-functions=6", "-falign-loops=64"], Clang.ReleaseFor(windowsOnArm: false));
        var clang = Clang.Find().Found;
        Assert.True(clang is not null, "no clang");
        var (ir, made) = (Path.Combine(root, "unwound.ll"), Path.Combine(root, "unwound.o"));
        File.WriteAllText(ir, """
            declare void @other(i64)

            define void @fold(i64 %n) uwtable {
            entry:
              br label %loop

            loop:
              %i = phi i64 [ 0, %entry ], [ %next, %loop ]
              call void @other(i64 %i)
              %next = add i64 %i, 1
              %done = icmp eq i64 %next, %n
              br i1 %done, label %exit, label %loop

            exit:
              ret void
            }

            """);
        var (code, _, error) = Processes.Capture(clang!.Path, ["--target=aarch64-pc-windows-msvc", .. Clang.ReleaseFor(windowsOnArm: true), "-c", ir, "-o", made], null, TimeSpan.FromMinutes(1));
        Assert.True(code == 0, error);
        Assert.Equal(0xAA64, BitConverter.ToUInt16(File.ReadAllBytes(made), 0));
    }

    [Fact]
    public void The_object_of_the_runtime_for_windows_holds_no_time_of_its_build()
    {
        // section 2: `kurz runtime-ir` names its object by its SHA-256, so that the same sources give the same object on Windows too, where
        // clang writes the second of the build at byte 4 of the file's header; the control: without the options that second stands there
        var clang = Clang.Find().Found;
        Assert.True(clang is not null, "no clang");
        var ir = Path.Combine(root, "timed.ll");
        File.WriteAllText(ir, "define i32 @one() {\n  ret i32 1\n}\n");
        uint Time(string[] options)
        {
            var made = Path.Combine(root, "timed.o");
            var (code, _, error) = Processes.Capture(clang!.Path, ["--target=x86_64-pc-windows-msvc", .. options, "-c", ir, "-o", made], null, TimeSpan.FromMinutes(1));
            Assert.True(code == 0, error);
            return BitConverter.ToUInt32(File.ReadAllBytes(made), 4);
        }

        Assert.NotEqual(0u, Time([]));
        Assert.Equal(0u, Time(Clang.Sections));
    }

    /// <summary>
    /// The directive of alignment nearest above the label of each loop's head in an assembly listing, <c>none</c> where none stands
    /// there: the head is the block whose label LLVM follows with the comment <c>Loop Header: Depth=</c>, after <c>#</c> on x86-64 and
    /// <c>//</c> on 64-bit Arm.
    /// </summary>
    private static List<string> LoopHeads(string[] lines) =>
        [.. Enumerable.Range(1, Math.Max(0, lines.Length - 1)).Where(i => lines[i].Contains("Loop Header: Depth=", StringComparison.Ordinal)).Select(i =>
        {
            var directive = System.Text.RegularExpressions.Regex.IsMatch(lines[i - 1], @"^[.\w]+:") ? "none" : "no label";
            for (var j = i - 2; directive == "none" && j >= 0 && lines[j].StartsWith("\t.", StringComparison.Ordinal); j--)
            {
                if (lines[j].StartsWith("\t.p2align", StringComparison.Ordinal) || lines[j].StartsWith("\t.prefalign", StringComparison.Ordinal))
                {
                    directive = lines[j];
                    break;
                }
            }

            return directive;
        })];

    /// <summary>Each function of an assembly listing, ELF's or COFF's, with the directive of alignment nearest above its label.</summary>
    private static List<(string Name, string Directive)> Alignments(string[] lines)
    {
        var names = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var elf = System.Text.RegularExpressions.Regex.Match(lines[i], @"^\t\.type\t([^,]+),@function$");
            var coff = System.Text.RegularExpressions.Regex.Match(lines[i], @"^\t\.def\t([^;]+);");
            if (elf.Success)
            {
                names.Add(elf.Groups[1].Value);
            }
            else if (coff.Success && lines.Skip(i + 1).Take(3).Any(l => l.StartsWith("\t.type\t32;", StringComparison.Ordinal)))
            {
                names.Add(coff.Groups[1].Value);
            }
        }

        return [.. names.Select(name =>
        {
            var at = Array.FindIndex(lines, l => l.StartsWith(name + ":", StringComparison.Ordinal));
            var directive = at < 0 ? "no label" : "none";
            for (var i = at - 1; at > 0 && i >= 0 && lines[i].StartsWith("\t.", StringComparison.Ordinal); i--)
            {
                if (lines[i].StartsWith("\t.p2align", StringComparison.Ordinal) || lines[i].StartsWith("\t.prefalign", StringComparison.Ordinal))
                {
                    directive = lines[i];
                    break;
                }
            }

            return (name, directive);
        })];
    }
}
