using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>Issue 31: the programs that the tests of this suite build and run, run as the compiler written in Kurz builds them.</summary>
public sealed partial class SelfHostTests
{
    /// <summary>The fewest programs the files hold together: a file that lost its programs is no clean run.</summary>
    private const int RunsFloor = 859;

    private static readonly string RunsFolder = Path.Combine(CorpusTests.Root, "compiler", "runs");

    /// <summary>
    /// Each program of <c>compiler/runs/</c>, built by stage 1 in the build its line names, prints and ends as its header says: <c>stage1 runs</c> reads
    /// the files and runs them (<c>recorded.kz</c>, issue K1451). The headers hold what
    /// the programs did as <c>kurz</c> built them in a test of this suite, which holds it there, but for the programs of 06 and 07, which were written
    /// for stage 1 and stand in no test (issue K1448); a program whose output another run changes, by the
    /// order of a map, a time or an address, stands in none of the files. A program for the other system alone is left out, since its build may link C
    /// functions that this one has not, and one with an <c>asm</c> or an intrinsic (R11, R18) is left out on 64-bit Arm, since what it did was read on x86-64. A red run names the programs of all four builds.
    /// </summary>
    internal void Stage_1_runs_the_programs_this_suite_runs()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-runs");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            var (code, output, error) = Processes.Capture(stage1.Executable, ["runs", "--into", directory, .. Directory.GetFiles(RunsFolder).Order(StringComparer.Ordinal)],
                directory, TimeSpan.FromMinutes(20), new Dictionary<string, string?>
                {
                    [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache,
                    ["KURZ_LOG"] = null,
                    ["KURZ_TRACE"] = null,
                });
            var said = output.ReplaceLineEndings("\n");
            var counted = RunsCounted().Match(said);
            Assert.True(code == 0 && counted.Success, $"exit code {code}\n{Red(said)}{error}");
            var programs = int.Parse(counted.Groups[1].Value, CultureInfo.InvariantCulture) + int.Parse(counted.Groups[2].Value, CultureInfo.InvariantCulture);
            Assert.True(programs >= RunsFloor, $"{programs} programs, under the floor of {RunsFloor}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>The files of <c>compiler/runs/</c> that hold programs which count their blocks over a number of rounds, beside others.</summary>
    private static readonly string[] RunsInRounds = ["06.txt", "07.txt"];

    /// <summary>The fewest programs of <see cref="RunsInRounds"/> with rounds: one that lost them is compared with nothing.</summary>
    private const int RoundsFloor = 44;

    /// <summary>
    /// The programs of <see cref="RunsInRounds"/> that stand behind <c>//// counted</c> and have a loop of their own over a number of rounds, each by its
    /// file and the line it starts at, as <c>stage1 runs</c> names it, with that number times <c>args.Count</c> in its place.
    /// </summary>
    private static Dictionary<string, string> InRounds()
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in RunsInRounds)
        {
            var lines = File.ReadAllLines(Path.Combine(RunsFolder, file));
            for (var at = 0; at < lines.Length; at++)
            {
                if (lines[at] != "//// counted")
                {
                    continue;
                }

                var program = string.Concat(lines.Skip(at + 1).TakeWhile(l => !l.StartsWith("//// ", StringComparison.Ordinal)).Select(l => l + "\n"));
                var made = Rounds().Replace(program, "$1args.Count * $2 {");
                if (made != program)
                {
                    found.Add($"{file[..^".txt".Length]}-{at + 2}", made);
                }
            }
        }

        return found;
    }

    /// <summary>The names of <see cref="InRounds"/>.</summary>
    public static TheoryData<string> NamesInRounds => [.. InRounds().Keys];

    /// <summary>
    /// A recorded program with rounds prints what its header says, built by stage 1 and by this compiler, and holds as many bytes at its end after twice
    /// its rounds (issue K1046): <see cref="HeldAlike(List{string}, string, string, string[])"/> sees a block of 16 bytes kept in each round, where the
    /// count's limit, which <see cref="Stage_1_runs_the_programs_this_suite_runs"/> runs it under, sees one from some 220000 bytes a round on.
    /// </summary>
    [Theory]
    [MemberData(nameof(NamesInRounds))]
    public void A_recorded_program_holds_as_many_bytes_after_twice_its_rounds(string name)
    {
        var program = InRounds()[name];
        var header = program.Split('\n').TakeWhile(l => l.StartsWith("// ", StringComparison.Ordinal)).ToList();
        Assert.Contains("// expect: output", header);
        string[] grants = [.. header.Where(l => l.StartsWith("// allow: ", StringComparison.Ordinal)).SelectMany(l => l["// allow: ".Length..].Split(' '))];
        HeldAlike(["exit 0", .. header.Where(l => l.StartsWith("// | ", StringComparison.Ordinal)).Select(l => "out: " + l["// | ".Length..])], program, "rounds-" + name, [.. Std, .. grants.SelectMany(g => new[] { "--allow", g })]);
    }

    [Fact]
    public void The_recorded_programs_with_rounds_are_as_many_as_they_were() =>
        Assert.True(InRounds().Count >= RoundsFloor, $"{InRounds().Count} programs with rounds, under the floor of {RoundsFloor}");

    /// <summary>A loop over a number of rounds at the start of a line, one of the top-level code.</summary>
    [GeneratedRegex("^((?:while [a-z]+ < |for [a-z]+ in 0\\.\\.<))([0-9]+) \\{$", RegexOptions.Multiline)]
    private static partial Regex Rounds();

    /// <summary>
    /// The word <c>corpus</c> of stage 1 (<c>recorded.kz</c>): every case of a folder is built with the grants its own header names, so that one that
    /// holds that a grant is missing (R7) stands beside one that has it. The folder is <c>corpus/memory</c>, which holds both; the cases of every folder are held
    /// by <see cref="Every_case_stage_1_reads_gets_the_verdict_of_this_compiler_and_of_its_header"/>. Of a folder with a case that is wrong it ends with 1, and
    /// a case of the other system whose C function this system's library has not is not run.
    /// </summary>
    internal void Stage_1_runs_a_folder_of_the_corpus_with_the_grants_its_headers_name()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-corpus");
        var wrong = Path.Combine(directory, "wrong");
        var environment = new Dictionary<string, string?>
        {
            [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = Path.Combine(directory, "cache"),
            ["KURZ_LOG"] = null,
            ["KURZ_TRACE"] = null,
        };
        Directory.CreateDirectory(wrong);
        Directory.CreateDirectory(environment.Values.First()!);
        try
        {
            (int Code, string Output, string Error) Ran(params string[] words)
            {
                var (code, output, error) = Processes.Capture(stage1.Executable, ["corpus", .. words], directory, TimeSpan.FromMinutes(10), environment);
                return (code, output.ReplaceLineEndings("\n"), error);
            }

            var memory = Path.Combine(CorpusTests.Root, "corpus", "memory");
            var (code, output, error) = Ran(memory);
            Assert.True(code == 0, $"exit code {code}\n{Red(output)}{error}");
            Assert.Contains("test \"raw-not-allowed.kz\" ... ok\n", output, StringComparison.Ordinal);
            Assert.Contains($"{Directory.GetFiles(memory, "*.kz").Length} tests: ", output, StringComparison.Ordinal);

            var other = OperatingSystem.IsWindows() ? "linux" : "windows";
            File.WriteAllText(Path.Combine(wrong, "elsewhere.kz"), $"// expect: output\n// allow: raw native\n// system: {other}\n\nextern \"C\" {{\n    int of_no_library(int n)\n}}\n\nraw {{\n    print(of_no_library(1))\n}}\n");
            File.WriteAllText(Path.Combine(wrong, "released.kz"), "// expect: output\n// | 2\n// build: release\n\nprint(2)\n");
            File.WriteAllText(Path.Combine(wrong, "wrong.kz"), "// expect: output\n// | 2\n\nprint(1)\n");
            (code, output, _) = Ran(wrong);
            Assert.Equal(1, code);
            Assert.Contains($"test \"elsewhere.kz\" ... not run (system: {other})\n", output, StringComparison.Ordinal);
            Assert.Contains("test \"released.kz\" ... not run (build: release)\n", output, StringComparison.Ordinal);
            Assert.Contains("test \"wrong.kz\" ... FAILED\n", output, StringComparison.Ordinal);
            (code, output, _) = Ran("--release", wrong);
            Assert.Equal(1, code);
            Assert.Contains("test \"released.kz\" ... ok\n", output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [GeneratedRegex("^([0-9]+) programs run, ([0-9]+) for another machine; 0 builds red$", RegexOptions.Multiline)]
    private static partial Regex RunsCounted();

    /// <summary>What failed in a run: a line for each red program with its name and how it ended otherwise, cut so that the gate's log holds them all.</summary>
    private static string Red(string output)
    {
        var lines = output.Split('\n');
        return string.Concat(lines.Select((l, i) => (l, i)).Where(e => e.l.EndsWith("... FAILED", StringComparison.Ordinal))
            .Select(e => $"{e.l["test ".Length..^" ... FAILED".Length]}{(e.i + 1 < lines.Length && lines[e.i + 1].Length > 3 ? lines[e.i + 1][3..Math.Min(lines[e.i + 1].Length, 80)] : "")}\n"));
    }
}
