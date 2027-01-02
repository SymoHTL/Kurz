using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The runtime's Kurz under <c>runtime/</c> and the standard library's under <c>std/</c> (design record, section 2): what the compiler
/// carries is the files of the repository, every target's check is clean, and every target's directory gives the functions <c>common/</c> and
/// <c>std/</c> call with the same parameters and result; and the checker's reading of a folder that a `use` brings in, <c>sys</c> (F9, F10, and
/// for the qualified call the design record's section 2).
/// </summary>
public sealed class RuntimeTests
{
    private static string RuntimeDirectory => Path.Combine(CorpusTests.Root, "runtime");

    private static string StdDirectory => Path.Combine(CorpusTests.Root, "std");

    private static RuntimeFile File(string path, string text) => new(path, Encoding.UTF8.GetBytes(text));

    [Fact]
    public void The_compiler_carries_every_file_of_the_runtime_and_std_directories_as_it_is()
    {
        var onDisk = new[] { ("runtime/", RuntimeDirectory), ("std/", StdDirectory) }
            .SelectMany(d => Directory.EnumerateFiles(d.Item2, "*", SearchOption.AllDirectories)
                .Select(f => new RuntimeFile(d.Item1 + Path.GetRelativePath(d.Item2, f).Replace('\\', '/'), System.IO.File.ReadAllBytes(f))))
            .OrderBy(f => f.Path, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            [
                "runtime/common/runtime.kz",
                "runtime/linux/arm64/arm64.kz",
                "runtime/linux/linux.kz",
                "runtime/linux/x86-64/x86-64.kz",
                "runtime/windows/arm64/arm64.kz",
                "runtime/windows/windows.kz",
                "runtime/windows/x86-64/x86-64.kz",
                "std/std.kz",
            ],
            onDisk.Select(f => f.Path));
        Assert.Equal(onDisk.Select(f => f.Path), Runtime.Files.Select(f => f.Path));
        foreach (var (disk, carried) in onDisk.Zip(Runtime.Files))
        {
            Assert.True(disk.Bytes.SequenceEqual(carried.Bytes), $"{disk.Path}: the compiler carries other bytes than the file holds");
        }
    }

    [Fact]
    public void The_runtime_checks_clean_for_every_target_and_common_calls_its_target()
    {
        Assert.Empty(Runtime.CheckEveryTarget());
        foreach (var (target, arch) in Enum.GetValues<Target>().SelectMany(t => Enum.GetValues<Arch>().Select(a => (t, a))))
        {
            var errors = new List<string>();
            var checkedRuntime = Runtime.Check(target, arch, errors);
            Assert.Empty(errors);
            Assert.Equal($"runtime/{Runtime.Directory(target)}/{Runtime.ArchDirectory(arch)}/{Runtime.ArchDirectory(arch)}.kz", checkedRuntime.ArchPath);
            Assert.Contains(checkedRuntime.CommonChecker.FolderCalls, f => f.Name == "Switch" && checkedRuntime.ArchTree.Statements.Contains(f.Declaration)); // common reaches the architecture's switch through sys
            Assert.NotEmpty(checkedRuntime.CommonChecker.FolderCalls); // the rule of the same functions compares something
            Assert.Contains(checkedRuntime.StdChecker.FolderCalls, f => f.Name == "Memory"); // and of std's, the allocator's memory
            Assert.Contains(checkedRuntime.CommonChecker.FolderCalls, f => f.Name == "Allocate" && checkedRuntime.Std.Statements.Contains(f.Declaration)); // common reaches std's entry
            Assert.NotEmpty(checkedRuntime.Common.Statements);
            Assert.NotEmpty(checkedRuntime.Sys.Statements);
            Assert.NotEmpty(checkedRuntime.Std.Statements);
        }
    }

    [Fact]
    public void No_two_results_of_the_runtime_that_a_function_names_are_one_number_on_a_system()
    {
        // S22, S32 (issue K1017): `common/` and each `sys` name results by functions that give one negative number. A number of `common/` that one system's `sys`
        // gives too is another result there alone: a wait for a reader's lock and Windows' answer to a lock another opening holds were both -4104, so
        // that each `TryLock` of a held file would have been a `deadlock` on Windows, and nothing on Linux showed it
        foreach (var system in new[] { "linux", "windows" })
        {
            var named = new[] { "runtime/common/runtime.kz", $"runtime/{system}/{system}.kz" }
                .SelectMany(path => Regex.Matches(
                    Encoding.UTF8.GetString(Runtime.Files.Single(f => f.Path == path).Bytes),
                    @"^(?:pub )?(?:long|int) (\w+)\(\) => (-\d+)\r?$",
                    RegexOptions.Multiline))
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            Assert.Superset(new HashSet<string> { "ReaderLooped", "DeadlineCut", "JobUnmade", "LockHeld" }, named.Keys.ToHashSet());
            Assert.Empty(named.GroupBy(n => n.Value).Where(g => g.Count() > 1).Select(g => $"{system}: {string.Join(", ", g.Select(n => n.Key))} are all {g.Key}"));
        }
    }

    [Fact]
    public void Every_name_of_the_prelude_is_a_pub_type_of_std()
    {
        // W1: the list the checker reads names `pub` types of std/, as Rust's prelude names public items of its std
        var file = Runtime.Files.Single(f => f.Path == "std/std.kz");
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromBytes(file.Path, file.Bytes, out _)!, diagnostics, std: true); // J14: the file that declares `retry`
        Assert.Empty(diagnostics.Items);
        var pub = tree.Statements.OfType<TypeDeclaration>().Where(t => (t.Modifiers & Modifiers.Pub) != 0).Select(t => t.Name).ToList();
        Assert.NotEmpty(Checker.Prelude);
        Assert.Equal(Checker.Prelude.Count, Checker.Prelude.Distinct().Count());
        Assert.All(Checker.Prelude, name => Assert.Contains(name, pub));
    }

    [Fact]
    public void A_template_of_std_is_checked_at_its_declaration_in_the_check_of_std()
    {
        // J2, J14: `retry`'s and `every`'s templates are checked once, where `std/` declares them, the check of `std/` reading the
        // `Crashed` that `std/` declares: clean as they stand, and an error in either is refused at its line in `std/`
        var clean = new List<string>();
        _ = Runtime.Check(Runtime.Files, Target.Linux, clean);
        Assert.Empty(clean);

        var std = Runtime.Files.Single(f => f.Path == "std/std.kz");
        var text = Encoding.UTF8.GetString(std.Bytes);
        foreach (var (written, broken) in new[] { ("\n    mut int n = 1\n", "\n    mut int n = \"one\"\n"), ("\n    EveryInterval(interval)\n", "\n    EveryInterval(true)\n") })
        {
            var at = text.IndexOf(written, StringComparison.Ordinal);
            Assert.True(at >= 0, written);
            var line = text[..at].Count(c => c == '\n') + 2;
            var errors = new List<string>();
            _ = Runtime.Check([.. Runtime.Files.Select(f => f.Path == std.Path ? File(f.Path, text.Replace(written, broken, StringComparison.Ordinal)) : f)], Target.Linux, errors);
            Assert.Contains(errors, e => e.StartsWith($"std/std.kz:{line}: type-mismatch:", StringComparison.Ordinal));
        }
    }

    private const string Std = "pub long Zero() => 0\n";

    private static List<RuntimeFile> Runtime3(string common, string linux, string windows, string std = Std) =>
    [
        File("runtime/common/a.kz", common),
        File("runtime/linux/a.kz", linux),
        File("runtime/windows/a.kz", windows),
        File("std/a.kz", std),
        File("runtime/linux/x86-64/a.kz", ArchText),
        File("runtime/linux/arm64/a.kz", ArchText),
        File("runtime/windows/x86-64/a.kz", ArchText),
        File("runtime/windows/arm64/a.kz", ArchText),
    ];

    private const string ArchText = "pub long Here() => 0\n";

    private const string Common = "use sys\n\npub long Out() => sys.Write(1)\n";

    [Fact]
    public void A_function_common_calls_with_other_parameters_on_one_target_is_named()
    {
        var same = Runtime.CheckEveryTarget(Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n"));
        Assert.Empty(same); // the positive control: the same signature on both targets

        var errors = Runtime.CheckEveryTarget(Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(long fd) => 0\n"));
        Assert.Contains(errors, e => e.Contains("runtime/windows/", StringComparison.Ordinal) && e.Contains("long Write(int)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("runtime/linux/", StringComparison.Ordinal) && e.Contains("long Write(long)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_function_common_calls_with_another_result_or_a_mut_parameter_on_one_target_is_named()
    {
        // the result: both targets' checks accept the call, and only the comparison tells them apart
        var result = Runtime.CheckEveryTarget(Runtime3(Common, "pub long Write(int fd) => 0\n", "pub int Write(int fd) => 0\n"));
        Assert.Equal(
            [
                "runtime/windows/x86-64/: `common/` calls `long Write(int)` of runtime/linux/x86-64/, which this directory does not give with the same parameters and result",
                "runtime/linux/x86-64/: `common/` calls `int Write(int)` of runtime/windows/x86-64/, which this directory does not give with the same parameters and result",
                "runtime/windows/arm64/: `common/` calls `long Write(int)` of runtime/linux/x86-64/, which this directory does not give with the same parameters and result",
                "runtime/linux/x86-64/: `common/` calls `int Write(int)` of runtime/windows/arm64/, which this directory does not give with the same parameters and result",
            ],
            result);

        // a `mut` parameter: the target without it refuses the call in its own check, and the comparison names the signature it lacks
        var mutated = Runtime.CheckEveryTarget(Runtime3(
            "use sys\n\npub long Out() {\n    mut n = 1\n    return sys.Write(mut n)\n}\n",
            "pub long Write(mut int fd) => 0\n",
            "pub long Write(int fd) => 0\n"));
        Assert.Contains("runtime/windows/x86-64/: `common/` calls `long Write(mut int)` of runtime/linux/x86-64/, which this directory does not give with the same parameters and result", mutated);
        Assert.Contains(mutated, e => e.StartsWith("runtime/common/a.kz:5: ", StringComparison.Ordinal) && e.EndsWith(" (in the check for windows)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_function_std_calls_with_another_result_on_one_target_is_named_as_stds()
    {
        const string common = "pub long One() => 1\n";
        const string std = "use sys\n\npub long Out() => sys.Write(1)\n";
        Assert.Empty(Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n", std))); // the positive control

        var errors = Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => 0\n", "pub int Write(int fd) => 0\n", std));
        Assert.Equal(
            [
                "runtime/windows/x86-64/: `std/` calls `long Write(int)` of runtime/linux/x86-64/, which this directory does not give with the same parameters and result",
                "runtime/linux/x86-64/: `std/` calls `int Write(int)` of runtime/windows/x86-64/, which this directory does not give with the same parameters and result",
                "runtime/windows/arm64/: `std/` calls `long Write(int)` of runtime/linux/x86-64/, which this directory does not give with the same parameters and result",
                "runtime/linux/x86-64/: `std/` calls `int Write(int)` of runtime/windows/arm64/, which this directory does not give with the same parameters and result",
            ],
            errors);
    }

    [Fact]
    public void Common_reaches_the_pub_functions_of_std_and_its_calls_of_std_are_no_target_function()
    {
        const string common = "use std\nuse sys\n\npub long Out() => std.Twice(sys.Write(1))\n";
        const string std = "pub long Twice(long n) => n * 2\n";
        Assert.Empty(Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n", std)));

        var errors = new List<string>();
        var checkedRuntime = Runtime.Check(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n", std), Target.Linux, errors);
        Assert.Empty(errors);
        Assert.Contains(checkedRuntime.CommonChecker.FolderCalls, f => f.Name == "Twice"); // the positive control: common calls std's `Twice`
        Assert.Equal(["long Write(int)"], Runtime.TargetCalls(checkedRuntime)["common/"]); // and the rule of the same functions does not count it

        var hidden = Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n", "long Twice(long n) => n * 2\n"));
        Assert.Single(hidden, e => e.StartsWith("runtime/common/a.kz:4: not-visible:", StringComparison.Ordinal) && !e.Contains("(in the check for", StringComparison.Ordinal));
    }

    [Fact]
    public void A_defect_of_std_that_one_target_reports_names_that_target()
    {
        var errors = Runtime.CheckEveryTarget(Runtime3(Common, "pub long Write(int fd) => 0\npub long Put() => 0\n", "pub long Write(int fd) => 0\n", "use sys\n\npub long P() => sys.Put()\n"));
        Assert.Contains(errors, e => e.StartsWith("std/a.kz:3: unknown-name:", StringComparison.Ordinal) && e.EndsWith(" (in the check for windows)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_helper_only_its_own_directory_calls_differs_between_targets_freely()
    {
        Assert.Empty(Runtime.CheckEveryTarget(Runtime3(
            Common,
            "pub long Write(int fd) => Twice(fd)\n\nlong Twice(int n) => long(n) * 2\n",
            "pub long Write(int fd) => 0\n")));
    }

    [Fact]
    public void A_function_a_target_lacks_is_named_at_the_call_of_common()
    {
        var errors = Runtime.CheckEveryTarget(Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Put(int fd) => 0\n"));
        Assert.Contains(errors, e => e.StartsWith("runtime/common/a.kz:3: unknown-name:", StringComparison.Ordinal) && e.EndsWith(" (in the check for windows)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_defect_of_common_that_every_target_reports_stands_once()
    {
        var errors = Runtime.CheckEveryTarget(Runtime3(Common + "print(q)\n", "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n"));
        Assert.Equal(errors.Distinct(), errors);
        Assert.Single(errors, e => e.StartsWith("runtime/common/a.kz:4: unknown-name:", StringComparison.Ordinal) && !e.Contains("(in the check for", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("runtime/common/b.kz", "runtime/common/: not supported: a directory of 2 files")] // two files in one directory, which section 8 makes one folder
    [InlineData("runtime/linux/x86-64/b.kz", "runtime/linux/x86-64/: not supported: a directory of 2 files")] // two files in the directory of an architecture
    [InlineData("runtime/linux/riscv64/a.kz", "runtime/linux/riscv64/a.kz: the runtime is")] // an architecture the compiler does not know
    [InlineData("runtime/linux/x86-64/v3/a.kz", "runtime/linux/x86-64/v3/a.kz: the runtime is")] // a directory inside an architecture's
    [InlineData("runtime/common/x86-64/a.kz", "runtime/common/x86-64/a.kz: the runtime is")] // a directory inside common/, which no round places
    [InlineData("runtime/macos/a.kz", "runtime/macos/a.kz: the runtime is")] // a target the compiler does not know
    [InlineData("runtime/a.kz", "runtime/a.kz: the runtime is")] // a file beside the directories
    [InlineData("std/b.kz", "std/: not supported: a directory of 2 files")] // two files in std/, which section 8 makes one folder
    [InlineData("std/alloc/a.kz", "std/alloc/a.kz: not supported: a directory inside std/")] // a folder of its own inside std/
    [InlineData("std/a.c", "std/a.c: the standard library is `std/<file>.kz`")] // a file of std/ that is no Kurz
    public void A_file_the_compiler_does_not_read_in_its_place_is_refused_or_not_supported(string path, string error)
    {
        var files = Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        Assert.Empty(Runtime.Layout(files)); // the positive control
        files.Add(File(path, "pub long Write(int fd) => 0\n"));
        Assert.Contains(Runtime.Layout(files), e => e.StartsWith(error, StringComparison.Ordinal));
        Assert.Equal(Runtime.Layout(files), Runtime.CheckEveryTarget(files));
    }

    [Fact]
    public void A_directory_without_a_file_is_refused()
    {
        var files = Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        files.RemoveAt(2);
        Assert.Contains("runtime/windows/ holds 0 files: the compiler reads one file in each directory of the runtime", Runtime.Layout(files));

        var withoutStd = Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        withoutStd.RemoveAt(3);
        Assert.Equal(["std/ holds 0 files: the compiler reads one file of the standard library"], Runtime.Layout(withoutStd));

        var withoutArch = Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        withoutArch.RemoveAll(f => f.Path == "runtime/windows/arm64/a.kz");
        Assert.Equal(["runtime/windows/arm64/ holds 0 files: the compiler reads one file in each directory of the runtime"], Runtime.Layout(withoutArch));
    }

    [Fact]
    public void The_architecture_s_file_is_read_into_sys_beside_the_target_s_and_every_pair_gives_what_common_calls()
    {
        // `sys.Here()` is the architecture's function, beside the target's `Write`
        const string common = "use sys\n\npub long Out() => sys.Write(1) + sys.Here()\n";
        var errors = new List<string>();
        var checkedRuntime = Runtime.Check(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n"), Target.Linux, Arch.Arm64, errors);
        Assert.Empty(errors);
        Assert.Equal("runtime/linux/arm64/a.kz", checkedRuntime.ArchPath);
        Assert.Contains(checkedRuntime.CommonChecker.FolderCalls, f => f.Name == "Here" && checkedRuntime.ArchTree.Statements.Contains(f.Declaration));
        Assert.Equal(["long Here()", "long Write(int)"], Runtime.TargetCalls(checkedRuntime)["common/"]);
        Assert.Empty(Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n"))); // the positive control

        // `std/` reaches the architecture's function as `common/` does, both being checked once `sys` reads the two files; neither of the
        // two calls a function of the other by its name alone, each being checked on its own
        Assert.Empty(Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n", "use sys\n\npub long P() => sys.Here()\n")));
        Assert.Contains(Runtime.CheckEveryTarget(Runtime3(common, "pub long Write(int fd) => Here()\n", "pub long Write(int fd) => 0\n")), e => e.StartsWith("runtime/linux/a.kz:1: unknown-name:", StringComparison.Ordinal));
        var calling = Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        calling[^4] = File("runtime/linux/x86-64/a.kz", "pub long Here() => Write(1)\n");
        Assert.Contains(Runtime.CheckEveryTarget(calling), e => e.StartsWith("runtime/linux/x86-64/a.kz:1: unknown-name:", StringComparison.Ordinal));

        // one architecture's file that gives `Here` with another result is named by its pair, against the first pair, linux/x86-64
        var files = Runtime3(common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        files[^1] = File("runtime/windows/arm64/a.kz", "pub int Here() => 0\n");
        Assert.Contains("runtime/windows/arm64/: `common/` calls `long Here()` of runtime/linux/x86-64/, which this directory does not give with the same parameters and result", Runtime.CheckEveryTarget(files));
        Assert.Contains("runtime/linux/x86-64/: `common/` calls `int Here()` of runtime/windows/arm64/, which this directory does not give with the same parameters and result", Runtime.CheckEveryTarget(files));
        Assert.DoesNotContain(Runtime.CheckEveryTarget(files), e => e.StartsWith("runtime/windows/x86-64/:", StringComparison.Ordinal) || e.StartsWith("runtime/linux/arm64/:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_name_the_target_s_file_and_the_architecture_s_both_declare_is_redeclared_in_the_architecture_s()
    {
        var files = Runtime3(Common, "pub long Write(int fd) => 0\n", "pub long Write(int fd) => 0\n");
        Assert.Empty(Runtime.CheckEveryTarget(files)); // the positive control
        files[^4] = File("runtime/linux/x86-64/a.kz", "pub long Write(long fd) => 0\n");
        Assert.Contains(Runtime.CheckEveryTarget(files), e => e.StartsWith("runtime/linux/x86-64/a.kz:1: redeclared:", StringComparison.Ordinal));
    }

    // ---- the checker's reading of `use sys` ------------------------------------------------------

    private static Checker Folder(string text, DiagnosticBag diagnostics)
    {
        var tree = Parser.Parse(SourceText.FromString("sys.kz", text), diagnostics);
        Assert.Empty(diagnostics.Items);
        return Checker.Check(tree, diagnostics, ["raw", "native"]);
    }

    private static (ProgramSyntax Tree, Checker Checker, List<Diagnostic> Diagnostics) WithSys(string sys, string text)
    {
        var sysDiagnostics = new DiagnosticBag();
        var folder = Folder(sys, sysDiagnostics);
        Assert.Empty(sysDiagnostics.Items);
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("common.kz", text), diagnostics);
        Assert.Empty(diagnostics.Items);
        var checker = Checker.Check(tree, diagnostics, ["raw", "native"], new Dictionary<string, Checker> { ["sys"] = folder });
        return (tree, checker, diagnostics.Items.ToList());
    }

    [Fact]
    public void A_call_qualified_by_a_folder_a_use_brought_in_picks_its_pub_function()
    {
        var (tree, checker, diagnostics) = WithSys(
            "pub long Write(int fd) => 0\npub long Write(string s) => 1\n",
            "use sys\n\nprint(sys.Write(\"a\"))\n");
        Assert.Empty(diagnostics);
        var call = Assert.IsType<CallExpression>(((CallExpression)((ExpressionStatement)tree.Statements[1]).Expression).Arguments[0].Value);
        var info = checker.Model.CallOf(call);
        Assert.Equal(CallKind.Function, info.Kind);
        Assert.Equal("long Write(string)", Runtime.Signature(info.Function!));
        Assert.Equal(["long Write(string)"], checker.FolderCalls.Select(Runtime.Signature));
    }

    [Theory]
    [InlineData("pub long Write(int fd) => 0\nlong Hidden() => 0\n", "use sys\n\nprint(sys.Hidden())\n", "not-visible", 3)] // F9: not `pub`
    [InlineData("pub long Write(int fd) => 0\n", "use sys\n\nprint(sys.Read())\n", "unknown-name", 3)] // no such function
    [InlineData("pub long Write(int fd) => 0\n", "print(sys.Write(1))\n", "unknown-name", 1)] // no `use`: `sys` is no name here
    public void A_call_of_a_folder_names_what_it_cannot_reach(string sys, string text, string id, int line)
    {
        var (_, _, diagnostics) = WithSys(sys, text);
        var d = Assert.Single(diagnostics);
        Assert.Equal((id, line), (d.Id, d.Line));
    }

    [Fact]
    public void A_ring_that_a_lambda_of_the_folder_closes_through_a_type_argument_of_the_file_is_reported_at_the_file_s_call()
    {
        // R9b with F10: the folder's checker does not see the file's calls, so a ring of the folder's classes alone, which a lambda of
        // the folder's generic function closes through the type argument a call of the file gives, is the file's, at that call; a
        // generic caller of the folder passes its own type parameter on, and the file's call gives that one
        const string sys = "pub class Button(mut () => int OnClick)\n\npub Button Make() => Button(() => 1)\n\npub int Count(Button b) => 1\n\npub T Hold<T>(T x) {\n    f = () => x\n    return f()\n}\n\npub U Wrap<U>(U y) => Hold(y)\n";
        var (_, _, ring) = WithSys(sys, "use sys\n\nb = sys.Make()\nprint(sys.Count(sys.Hold(b)))\n");
        Assert.Equal([(ErrorIds.ReferenceCycle, 4)], ring.Select(d => (d.Id, d.Line)));
        var (_, _, wrapped) = WithSys(sys, "use sys\n\nb = sys.Make()\nprint(sys.Count(sys.Wrap(b)))\n");
        Assert.Equal([(ErrorIds.ReferenceCycle, 4)], wrapped.Select(d => (d.Id, d.Line)));
        // a call counts only where a field of the ring counts a lambda it gives the class: the call before the file's lambda gives it
        // to an `(int) => void` lambda of the folder, which the `() => int` field does not count, so the ring is at the file's lambda
        const string touch = "pub class Button(mut () => int OnClick)\n\npub Button Make() => Button(() => 1)\n\npub void Keep<T>(T x) {\n}\n\npub int Touch<T>(T x) {\n    g = (int k) => Keep(x)\n    g(1)\n    return 1\n}\n";
        var (_, _, opened) = WithSys(touch, "use sys\n\nb = sys.Make()\nprint(sys.Touch(b))\nf = () => b.OnClick()\nprint(f())\n");
        Assert.Equal([(ErrorIds.ReferenceCycle, 5)], opened.Select(d => (d.Id, d.Line)));
        // the positive control: a type argument that holds no class
        Assert.Empty(WithSys(sys, "use sys\n\nprint(sys.Hold(1))\n").Diagnostics);
    }

    [Fact]
    public void A_borrow_through_a_class_of_the_folder_derived_from_the_held_class_is_changed_while_held()
    {
        // M7 with K6 and F10: a value of the folder's `Shape` can be the folder's `Timed`, whose field holds the lambda that reads
        // `ss` while `Add` changes it; the classes derived from a class are read from the folders the file uses too, every class
        // that has it as its base
        const string shape = "pub class Shape {\n    pub virtual int Area() => 0\n}\n\npub Shape Plain() => Shape()\n\n";
        const string file = "use sys\n\nmut ss = [sys.Plain()]\nss.Add(sys.Keep(() => ss.Count))\nprint(ss.Count)\n";
        var (_, _, held) = WithSys(shape + "pub class Timed(() => int Run) : Shape()\n\npub Shape Keep(() => int g) => Timed(g)\n", file);
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 4)], held.Select(d => (d.Id, d.Line)));
        // the positive control: the folder's derived class holds no function value, and its lambda is called, not kept
        Assert.Empty(WithSys(shape + "pub class Square(int Side) : Shape()\n\npub Shape Keep(() => int g) => Square(g())\n", file).Diagnostics);
    }

    [Fact]
    public void A_use_of_a_folder_the_checker_is_not_given_is_not_supported()
    {
        var (_, _, diagnostics) = WithSys("pub long Write(int fd) => 0\n", "use other\n\nprint(1)\n");
        var d = Assert.Single(diagnostics);
        Assert.Equal((DiagnosticKind.NotSupported, 1), (d.Kind, d.Line));
    }

    [Fact]
    public void A_variable_of_the_folders_name_is_the_variable()
    {
        var (_, _, diagnostics) = WithSys("pub long Write(int fd) => 0\n", "use sys\n\nmut sys = List<int>()\nsys.Add(1)\nprint(sys.Count)\n");
        Assert.Empty(diagnostics);
    }
}
