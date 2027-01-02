using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> Y26: <c>kurz test --fuzz</c> (assumed there): what the search finds, the time it takes and the bound of each input, what
/// the run says, what it goes with, and the counters of its build.
/// </summary>
public sealed partial class FuzzTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-fuzz-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Written(string name, string text) => File.WriteAllText(Path.Combine(root, name), text.ReplaceLineEndings("\n"));

    private (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. arguments], root, TimeSpan.FromMinutes(5), new Dictionary<string, string?> { ["CI"] = null, ["KURZ_TRACE"] = "0" });
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    // a value none of the inputs of a plain run is, each behind comparisons a random draw does not pass
    private const string Hidden = """
        data Point(long X, byte B, string Name)

        int Depth(string s) {
            mut open = 0
            mut most = 0
            for c in s.Bytes {
                if c == 40 {
                    open = open + 1
                    most = open > most ? open : most
                } else if c == 41 && open > 0 {
                    open = open - 1
                }
            }

            return open == 0 ? most : 0
        }

        test "number" (int x) {
            check x != 1000003
        }

        test "near" (long x) {
            check !(x > -70000000000 && x < -69999999990)
        }

        test "tag" (List<byte> bs) {
            if bs.Count > 2 && bs[0] == 75 {
                if bs[1] == 85 {
                    check bs[2] != 82
                }
            }
        }

        test "word" (string s) {
            check s != "schön"
        }

        test "case" (string s, int n) {
            check match s {
                "first" => 1
                "second" => n == 77 ? 0 : 2
                else => 3
            } > 0
        }

        test "record" (Point p) {
            check !(p.X > 5000 && p.X < 5010 && p.B == 200)
        }

        test "nested" (string s) {
            check Depth(s) < 3
        }

        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_search_finds_values_that_only_its_counters_and_the_constants_of_the_program_lead_to(bool release)
    {
        Written("hidden.kz", Hidden);
        Assert.Equal((0, string.Concat("number near tag word case record nested".Split(' ').Select(t => $"test \"{t}\" ... ok (100 inputs)\n")) + "7 tests: 7 passed, 0 failed, 0 not run\n", ""), Kurz("--seed", "1", "hidden.kz"));
        string[] build = release ? ["--release"] : [];
        var (code, output, error) = Kurz([.. build, "--seed", "1", "--fuzz", "2min", "hidden.kz"]);
        Assert.Equal((1, ""), (code, error));
        Assert.Equal(
            ["(1000003)", "([75, 85, 82])", "(\"sch\\u00F6n\")", "(\"second\", 77)", "(Point(5001, 200, \"\"))", "(\"((()))\")"],
            Inputs().Matches(output).Select(m => m.Groups[1].Value).Where(i => !i.StartsWith("(-", StringComparison.Ordinal)));
        Assert.Matches("\n    input: \\(-69999999991\\), the smallest found, at input [0-9]+\n", output);
        Assert.EndsWith("\n7 tests: 0 passed, 7 failed, 0 not run\n", output, StringComparison.Ordinal);
    }

    [GeneratedRegex("^    input: (.*), the smallest found, at input [0-9]+$", RegexOptions.Multiline)]
    private static partial Regex Inputs();

    [Fact]
    public void The_sample_of_the_rule_passes_its_hundred_inputs_and_fails_the_search()
    {
        // the program and the lines that Y26 of the reference shows
        Written("quotes.kz", "// the text between two quotes, or the text as it is\nstring Unquoted(string text) {\n    if text.StartsWith(\"'\") && text.EndsWith(\"'\") {\n        return text.Substring(1, text.Bytes.Count - 2)\n    }\n\n    return text\n}\n\ntest \"unquoted\" (string text) {\n    check Unquoted(\"'{text}'\") == text\n    check Unquoted(text).Bytes.Count <= text.Bytes.Count\n}\n");
        Assert.Equal((0, "test \"unquoted\" ... ok (100 inputs)\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz("--seed", "1234", "quotes.kz"));
        Assert.Matches(
            "^test \"unquoted\" \\.\\.\\. FAILED \\(seed 1234\\)\n    index-out-of-range at quotes\\.kz:4\n    input: \\(\"'\"\\), the smallest found, at input [0-9]+\n    help: add `rows \\(\"'\"\\)` to the test\n"
                + "    help: `kurz test --fuzz 1min --seed 1234 --filter \"unquoted\" quotes\\.kz` searches again with this seed\n1 test: 0 passed, 1 failed, 0 not run\n$",
            Kurz("--fuzz", "1min", "--seed", "1234", "quotes.kz").Output);
    }

    [Fact]
    public void The_same_seed_finds_the_same_input_after_as_many()
    {
        Written("hidden.kz", Hidden);
        var help = "\n    help: add `rows (1000003)` to the test\n    help: `kurz test --fuzz \"1min 5s\" --seed 7 --filter \"number\" hidden.kz` searches again with this seed\n7 tests: 0 passed, 1 failed, 6 not run\n";
        var first = Kurz("--seed", "7", "--fuzz", "1min 5s", "--filter", "number", "hidden.kz");
        Assert.EndsWith(help, first.Output, StringComparison.Ordinal);
        Assert.Equal(first, Kurz("--fuzz", "1min 5s", "--seed", "7", "--filter", "number", "hidden.kz"));
        Assert.NotEqual(Count(first.Output), Count(Kurz("--fuzz", "1min 5s", "--seed", "8", "--filter", "number", "hidden.kz").Output));

        static string Count(string output) => Assert.Single(CountOf().Matches(output)).Groups[1].Value;
    }

    [GeneratedRegex(", the smallest found, at input ([0-9]+)\n")]
    private static partial Regex CountOf();

    private const string Mixed = """
        test "plain" {
            check 1 == 1
        }

        test "adds" (int a, int b) within 1s tags quick {
            check a +% b == b +% a
        }

        test "rows" (int a) rows (1), (2) {
            check a != 2
        }

        test "never" (int x) within 1s {
            mut long i = 0
            while x == 77 {
                i = i +% 1
            }
        }

        test "none" (Box b) rows (Box(1)) {
            check b.N() == 1
        }

        class Box(int n) {
            pub int N() => n
        }

        """;

    [Fact]
    public void The_time_is_the_test_s_and_its_bound_each_input_s()
    {
        Written("mixed.kz", Mixed);
        var clock = Stopwatch.StartNew();
        var (code, output, error) = Kurz("--seed", "1", "--fuzz", "3s", "--filter", "adds", "mixed.kz");
        Assert.True(clock.Elapsed > TimeSpan.FromSeconds(3), $"{clock.Elapsed}");
        Assert.Equal((0, ""), (code, error));
        Assert.Matches("^test \"adds\" \\.\\.\\. ok \\([0-9]{4,} inputs, [1-9][0-9]* reached new code\\)\n8 tests: 1 passed, 0 failed, 7 not run\n$", output);

        clock.Restart();
        output = Kurz("--seed", "1", "--fuzz", "2min", "--filter", "never", "mixed.kz").Output;
        Assert.True(clock.Elapsed < TimeSpan.FromMinutes(1.5), $"{clock.Elapsed}");
        Assert.Matches("^test \"never\" \\.\\.\\. FAILED \\(seed 1\\)\n    call-timeout \"timed out after 1s\" at mixed\\.kz:13\n    input: \\(77\\), at input [0-9]+\n    help: add `rows \\(77\\)` to the test\n", output);
    }

    [Fact]
    public void An_input_whose_smaller_ones_hang_is_shown_and_of_what_the_inputs_print_the_lines_of_the_one_that_failed()
    {
        // `int` begins with its edges, the greatest value among them, which fails; each smaller one between 2 and 50000 hangs
        Written("shrinks.kz", """
            test "shrinks" (int x) within 1s {
                mut long i = 0
                while x > 1 && x < 50000 {
                    i = i +% 1
                }

                check x < 50000
            }

            test "prints" (int x) {
                print("an input ran")
                if x == 1000003 {
                    for i in 0..<20000 {
                        print("line {i}")
                    }

                    check false
                }
            }

            """);
        var clock = Stopwatch.StartNew();
        var output = Kurz("--seed", "1", "--fuzz", "2min", "--filter", "shrinks", "shrinks.kz").Output;
        Assert.True(clock.Elapsed < TimeSpan.FromMinutes(1.5), $"{clock.Elapsed}");
        Assert.Matches("^test \"shrinks\" \\.\\.\\. FAILED \\(seed 1\\)\n    check-failed \"x < 50000 \\([0-9]+ < 50000\\)\" at shrinks\\.kz:7\n    input: \\([0-9]{5,}\\), ", output);

        output = Kurz("--seed", "1", "--fuzz", "2min", "--filter", "prints", "shrinks.kz").Output;
        Assert.Single(Regex.Matches(output, "an input ran\n")); // that input runs once more, alone, and nothing it printed is cut
        Assert.Equal(20000, Regex.Count(output, "^    line [0-9]+$", RegexOptions.Multiline));
    }

    [Fact]
    public void The_rows_run_as_ever_and_a_test_without_inputs_is_not_run()
    {
        Written("mixed.kz", Mixed);
        var (code, output, _) = Kurz("--seed", "1", "--fuzz", "100ms", "--filter", "rows", "mixed.kz");
        Assert.Equal(1, code);
        Assert.Matches("^test \"rows\" \\(1\\) \\.\\.\\. ok\ntest \"rows\" \\(2\\) \\.\\.\\. FAILED \\(seed 1\\)\n    check-failed \"a != 2 \\(2 != 2\\)\" at mixed\\.kz:10\n(.*\n)*test \"rows\" \\.\\.\\. FAILED \\(seed 1\\)\n(.*\n)*8 tests: 1 passed, 2 failed, 5 not run\n$", output);
        const string none = "error: no test to fuzz\n  note: --fuzz makes the inputs of a `test` with parameters, and this run picks none whose types it can make\n";
        Assert.Equal((1, "", none), Kurz("--fuzz", "1s", "--filter", "plain", "mixed.kz"));
        Assert.Equal((0, "test \"none\" (Box(1)) ... ok\ntest \"none\" ... no inputs (`Box` has no generator)\n8 tests: 1 passed, 0 failed, 7 not run\n", ""), Kurz("--seed", "1", "--fuzz", "1s", "--filter", "none", "mixed.kz"));
        Assert.Equal((1, "", "error: no test matches the filter (absent)\n"), Kurz("--fuzz", "1s", "--filter", "absent", "mixed.kz"));
    }

    [Fact]
    public void An_event_has_the_count_of_the_inputs_and_an_input_that_is_never_made_says_so()
    {
        Written("never.kz", "data Never(int N) {\n    pub int Bad = Fails(N)\n}\n\nint Fails(int n) {\n    check n != n\n    return n\n}\n\ntest \"never\" (Never n) {\n    check n.N == 0\n}\n\ntest \"says\" (int n) {\n    print(\"n is {n}\")\n}\n");
        var events = Kurz("--seed", "1", "--fuzz", "300ms", "--format", "json", "never.kz").Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, events.Length);
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"never\",\"result\":\"failed\",\"ms\":[0-9]+,\"seed\":\"1\",\"output\":\"no input was made for the test: each of [0-9]+ crashed while its values were made, the last with\\\\ncheck-failed .*\",\"inputs\":0\\}$", events[0]);
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"says\",\"result\":\"passed\",\"ms\":[0-9]+,\"seed\":\"1\",\"output\":\"\",\"inputs\":[0-9]+\\}$", events[1]);
    }

    // ---- the command line -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("30s", 30_000L)]
    [InlineData("5min", 300_000L)]
    [InlineData("1min 30s", 90_000L)]
    [InlineData("1500us", 2L)]
    [InlineData("30000000000ns", 30_000L)]
    [InlineData("1ms", 1L)]
    [InlineData("999us", null)]
    [InlineData("0s", null)]
    [InlineData("5", null)]
    [InlineData("5 min", null)]
    [InlineData("-5s", null)]
    [InlineData("1.5s", null)]
    [InlineData("5parsecs", null)]
    [InlineData("", null)]
    [InlineData("5s\n", null)]
    [InlineData("116d", null)]
    [InlineData("9999999999999999d", null)]
    public void A_time_is_written_as_a_duration_of_the_language(string written, long? milliseconds) =>
        Assert.Equal(milliseconds, FuzzTime.Of(written)?.Milliseconds);

    [Theory]
    [InlineData("inputs", "5")]
    [InlineData("seeds", "5")]
    [InlineData("explore")]
    [InlineData("schedule", "00000000")]
    [InlineData("mutate")]
    [InlineData("coverage")]
    [InlineData("watch")]
    [InlineData("changed")]
    [InlineData("accept")]
    public void An_option_that_runs_the_tests_in_another_way_is_refused_beside_it(string mode, string? value = null)
    {
        Written("mixed.kz", "no program");
        string[] other = value is null ? [$"--{mode}"] : [$"--{mode}", value];
        Assert.Equal((1, "", $"error: fuzz (not with --{mode})\n  note: --fuzz makes its own inputs for a bound of time\n  help: run the two one after the other\n"), Kurz(["--fuzz", "1s", .. other, "mixed.kz"]));
    }

    [Fact]
    public void A_time_that_is_none_and_case_files_are_refused_before_the_build()
    {
        Written("mixed.kz", "no program");
        Assert.Equal((1, "", "error: fuzz (5)\n  help: give the time for each test with parameters, as `30s` or `5min`\n"), Kurz("--fuzz", "5", "mixed.kz"));
        Assert.StartsWith("usage: ", Kurz("--fuzz", "1s", "--fuzz", "1s", "mixed.kz").Error, StringComparison.Ordinal);
        Written("case.kz", "// expect: runs\n// | 1\n\nprint(1)\n");
        Assert.Equal((1, "", "error: --fuzz takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n"), Kurz("--fuzz", "1s", "case.kz"));
    }

    // ---- the build ---------------------------------------------------------------------------------------------

    [Fact]
    public void Clang_counts_the_program_and_its_library_and_nothing_of_the_runtime_in_this_build_alone()
    {
        Written("hidden.kz", Hidden);
        var source = SourceText.FromString("hidden.kz", Hidden.ReplaceLineEndings("\n"));
        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            var runtime = Builder.CheckRuntime(target);
            var plain = Builder.Compile(source, [], runtime, testBuild: true, tests: true).Program!;
            Assert.DoesNotContain("sanitizer", plain.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain("nosanitize_coverage", plain.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain("optforfuzzing", plain.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain("kz.fuzz", plain.Ir, StringComparison.Ordinal);
            var fuzzed = Builder.Compile(source, [], runtime, testBuild: true, tests: true, fuzz: true).Program!;
            Assert.True(fuzzed.Fuzz);
            var functions = Defined().Matches(fuzzed.Ir).Select(m => (Name: m.Groups[1].Value, Uncounted: m.Groups[2].Value.Contains("nosanitize_coverage", StringComparison.Ordinal), Kept: m.Groups[2].Value.Contains("optforfuzzing", StringComparison.Ordinal))).ToList();
            Assert.All(functions, f => Assert.NotEqual(f.Uncounted, f.Kept)); // a function that counts keeps its conditions apart in a release build
            Assert.True(functions.Count(f => f.Name.StartsWith("\"rt.", StringComparison.Ordinal)) > 100, $"{functions.Count} functions");
            Assert.All(functions.Where(f => f.Name.StartsWith("\"rt.", StringComparison.Ordinal) || f.Name.StartsWith("__sanitizer_cov_", StringComparison.Ordinal)), f => Assert.True(f.Uncounted, f.Name));
            Assert.All(functions.Where(f => f.Name.StartsWith("\"std.", StringComparison.Ordinal) || f.Name.StartsWith("\"f.Depth", StringComparison.Ordinal)), f => Assert.False(f.Uncounted, f.Name));
            Assert.Contains(functions, f => f.Name.StartsWith("\"f.Depth", StringComparison.Ordinal));
            Assert.Contains(functions, f => f.Name.StartsWith("\"std.", StringComparison.Ordinal));
            Assert.Equal(target == Target.Windows, fuzzed.Ir.Contains(@"module asm "".section .SCOV$CA,\22dw\22""", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_constants_of_the_source_stand_in_a_table_the_program_s_before_those_of_std_and_none_of_the_runtime()
    {
        const string program = """
            class Limits {
                pub static int Most = 70001
            }

            string Plan(int n) => n > Limits.Most ? "gross" : n == -70002 ? "klein" : ""
            test "t" (int n, char c) {
                check Plan(n) != "gross" || c == 'ß' || n == 1 || n == 0
            }

            """;
        var ir = Builder.Compile(SourceText.FromString("a.kz", program.ReplaceLineEndings("\n")), [], Builder.CheckRuntime(Target.Linux), testBuild: true, tests: true, fuzz: true).Program!.Ir;
        var counts = Table().Match(ir);
        Assert.True(counts.Success, "no table");
        var listed = NumbersOf().Match(ir);
        Assert.True(listed.Success, "no numbers");
        var numbers = listed.Groups[1].Value.Split(", ").Select(n => long.Parse(n["i64 ".Length..], CultureInfo.InvariantCulture)).ToList();
        int own = int.Parse(counts.Groups[1].Value, CultureInfo.InvariantCulture), texts = int.Parse(counts.Groups[3].Value, CultureInfo.InvariantCulture);
        Assert.Equal((counts.Groups[2].Value, true), ($"{numbers.Count}", own < numbers.Count));
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        Assert.Superset(new HashSet<long> { 70001, 223 }, numbers.Take(own).ToHashSet());
        Assert.Contains(numbers.Take(own), n => n is 70002 or -70002);
        Assert.DoesNotContain(numbers, n => n is 0 or 1);
        const long Runtimes = 5460236245818027278; // a number of `runtime/common/runtime.kz` alone
        Assert.Contains($"=> {Runtimes}\n", File.ReadAllText(Path.Combine(CorpusTests.Root, "runtime", "common", "runtime.kz")).ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain(Runtimes, numbers);
        Assert.InRange(texts, 2, int.Parse(counts.Groups[4].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^@kz\.fuzz\.constants = internal constant \{ i64, i64, ptr, i64, i64, ptr \} \{ i64 (\d+), i64 (\d+), ptr @kz\.fuzz\.constants\.numbers, i64 (\d+), i64 (\d+), ptr @kz\.fuzz\.constants\.texts \}", RegexOptions.Multiline)]
    private static partial Regex Table();

    [GeneratedRegex(@"^@kz\.fuzz\.constants\.numbers = internal constant \[\d+ x i64\] \[(.*)\], align 8\r?$", RegexOptions.Multiline)] // the IR ends its lines in CR LF on Windows
    private static partial Regex NumbersOf();

    [GeneratedRegex("^define (?:internal )?.*?@(\"[^\"]+\"|[A-Za-z_][A-Za-z0-9_.]*)\\(.*\\)(.*)\\{", RegexOptions.Multiline)]
    private static partial Regex Defined();
}
