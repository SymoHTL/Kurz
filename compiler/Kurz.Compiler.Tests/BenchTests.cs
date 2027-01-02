using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> <c>Bench.Run</c> (Y28; record section 13): the line of a call, its unit and its columns, the samples of a lambda that is long,
/// the notes of a build that is no release build and of a lambda whose time is an empty loop's, and the builds whose allocator is refused.
/// The library's 3 s of warm-up and its 5 s of samples are edited to 30 ms and 50 ms, so that a call takes a tenth of a second; an edit
/// holds that the two numbers stand in the library. What a lambda does under <c>kurz test</c> is held by <c>corpus/tests/bench-once.kz</c>.
/// </summary>
public sealed partial class BenchTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Measured = "BenchRounds(3_000_000_000, 5_000_000_000)";
    private const string Times = "times = rounds.Times()";
    private const string Fib = "int Fib(int n) => n < 2 ? n : Fib(n - 1) + Fib(n - 2)\n";
    private const string NoRelease = "note: built without --release, so the times are not those of a release build";

    private const string Empty = "empty = BenchEmpty()";

    private static CheckedRuntime Short { get; } = ListTests.Edited(("std/std.kz", Measured, "BenchRounds(30_000_000, 50_000_000)"));

    /// <summary>The library whose benchmark prints <paramref name="times"/>, an expression, after rounds of a few nanoseconds, with <paramref name="more"/> edits.</summary>
    private static CheckedRuntime Answered(string times, params (string Path, string Old, string New)[] more) =>
        ListTests.Edited([("std/std.kz", Measured, "BenchRounds(1, 1)"), ("std/std.kz", Times, $"times = {times}"), .. more]);

    [GeneratedRegex(@"^(?<name>.{24,}) (?<median>[ 0-9.]{7,}) (?<unit>ns|us|ms|s )  \+- (?<spread>[ 0-9.]{7,}) \k<unit>   \((?<samples>\d+) samples, (?<runs>\d+) runs\)$")]
    private static partial Regex Line { get; }

    private (int Code, IReadOnlyList<string> Output, string Error) Run(string program, CheckedRuntime runtime, string name, bool release = true)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), [], runtime, testBuild: !release);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name));
    }

    /// <summary>The time of a line in nanoseconds.</summary>
    private static double Nanoseconds(Match line) =>
        double.Parse(line.Groups["median"].Value, NumberStyles.Float, CultureInfo.InvariantCulture)
        * line.Groups["unit"].Value switch { "ns" => 1, "us" => 1e3, "ms" => 1e6, _ => 1e9 };

    [Fact]
    public void Each_call_prints_a_line_with_the_time_of_its_lambda()
    {
        // `Fib(20)` calls itself 21891 times and `Fib(10)` 177 times; the lambda of the third gives no value, and it runs
        var run = Run($$"""
            {{Fib}}
            Bench.Run("fib 10", () => Fib(Hint.BlackBox(10)))
            Bench.Run("fib 20", () => Fib(Hint.BlackBox(20)))
            Bench.Run("fib 20, no value", () => {
                Hint.BlackBox(Fib(Hint.BlackBox(20)))
            })
            """, Short, "bench-lines");
        Assert.Equal((0, ""), (run.Code, run.Error));
        var lines = run.Output.Select(l => Line.Match(l)).ToList();
        Assert.All(lines, l => Assert.True(l.Success, string.Join('|', run.Output)));
        Assert.Equal(["fib 10", "fib 20", "fib 20, no value"], lines.Select(l => l.Groups["name"].Value.TrimEnd()));
        Assert.All(lines, l => Assert.Equal("100", l.Groups["samples"].Value));
        Assert.True(Nanoseconds(lines[1]) > 20 * Nanoseconds(lines[0]), string.Join('|', run.Output));
        Assert.True(Nanoseconds(lines[2]) > 20 * Nanoseconds(lines[0]), string.Join('|', run.Output));
    }

    [Fact]
    public void A_lambda_too_long_for_a_hundred_samples_takes_fewer_and_at_least_ten()
    {
        // 50 ms hold two runs of 20 ms, and about 25 of 2 ms, fewer where the machine sleeps longer than it is asked to
        var run = Run("""
            Bench.Run("20 ms", () => {
                Environment.Sleep(20ms)
            })
            Bench.Run("2 ms", () => {
                Environment.Sleep(2ms)
            })
            """, Short, "bench-long");
        Assert.Equal((0, ""), (run.Code, run.Error));
        Assert.EndsWith("   (10 samples, 10 runs)", run.Output[0], StringComparison.Ordinal);
        var line = Line.Match(run.Output[1]);
        Assert.InRange(int.Parse(line.Groups["samples"].Value, CultureInfo.InvariantCulture), 10, 25);
        Assert.Equal(line.Groups["samples"].Value, line.Groups["runs"].Value);
        Assert.Equal("ms", line.Groups["unit"].Value);
    }

    [Theory]
    [InlineData("0.754, 0.0049, 100, 6630000000", "x                           0.75 ns  +-    0.00 ns   (100 samples, 6630000000 runs)")]
    [InlineData("999.99, 12.0, 100, 5000000", "x                         999.99 ns  +-   12.00 ns   (100 samples, 5000000 runs)")]
    [InlineData("24313.2, 312.6, 100, 202000", "x                          24.31 us  +-    0.31 us   (100 samples, 202000 runs)")]
    [InlineData("1500000.0, 1004.0, 100, 3300", "x                           1.50 ms  +-    0.00 ms   (100 samples, 3300 runs)")]
    [InlineData("1020000000.0, 14900000.0, 10, 10", "x                           1.02 s   +-    0.01 s    (10 samples, 10 runs)")]
    [InlineData("75000000000.0, 0.0, 10, 10", "x                          75.00 s   +-    0.00 s    (10 samples, 10 runs)")]
    public void A_line_names_its_time_in_the_unit_that_fits_it(string times, string expected)
    {
        var run = Run("Bench.Run(\"x\", () => 1)\n", Answered($"BenchTimes({times})"), "bench-units");
        Assert.Equal((0, expected), (run.Code, string.Join('|', run.Output)));
    }

    [Theory]
    [InlineData("[31.0, 10.0, 20.0], 7", "x                          20.00 ns  +-   14.83 ns   (3 samples, 21 runs)")]
    [InlineData("[1000.0, 5000.0, 2000.0, 100000.0], 3", "x                           3.50 us  +-    2.97 us   (4 samples, 12 runs)")]
    public void The_time_is_the_median_of_the_samples_and_the_spread_their_median_absolute_deviation(string samples, string expected)
    {
        // of 1000, 5000, 2000 and 100000 the median is 3500, and of 2500, 1500, 1500 and 96500 it is 2000, which 1.4826 makes 2965
        var run = Run("Bench.Run(\"x\", () => 1)\n", Answered($"BenchSummary({samples})"), "bench-median");
        Assert.Equal((0, expected), (run.Code, string.Join('|', run.Output)));
    }

    [Theory]
    [InlineData("1.59, 0.0", "1.0, 0.1", true)]
    [InlineData("1.61, 0.0", "1.0, 0.1", false)]
    [InlineData("1.69, 0.1", "1.0, 0.1", true)]
    [InlineData("4.99, 0.0", "5.0, 0.0", true)]
    [InlineData("5.0, 0.0", "5.0, 0.0", false)]
    public void A_time_under_5_ns_and_within_a_half_and_both_spreads_of_an_empty_loop_s_is_named(string times, string empty, bool named)
    {
        var run = Run("Bench.Run(\"x\", () => 1)\n", Answered($"BenchTimes({times}, 100, 100)", ("std/std.kz", Empty, $"empty = BenchTimes({empty}, 100, 100)")), "bench-margin");
        Assert.Equal((0, 1), (run.Code, run.Output.Count));
        Assert.Equal(named ? "note: \"x\": its time cannot be told from an empty loop's; pass its inputs through Hint.BlackBox" : "", run.Error.TrimEnd('\n'));
    }

    [Fact]
    public void A_name_longer_than_its_column_moves_its_own_line_alone()
    {
        var run = Run("""
            Bench.Run("a name that is longer than its column", () => 1)
            Bench.Run("äöü", () => 1)
            """, Answered("BenchTimes(24313.2, 312.6, 100, 202000)"), "bench-names");
        Assert.Equal(
            ["a name that is longer than its column   24.31 us  +-    0.31 us   (100 samples, 202000 runs)",
             "äöü                        24.31 us  +-    0.31 us   (100 samples, 202000 runs)"],
            run.Output);
        Assert.Equal((0, ""), (run.Code, run.Error));
    }

    [Fact]
    public void A_build_without_release_says_once_that_its_times_are_no_release_build_s()
    {
        var run = Run($$"""
            {{Fib}}
            Bench.Run("a", () => Fib(Hint.BlackBox(15)))
            Bench.Run("b", () => Fib(Hint.BlackBox(15)))
            """, Short, "bench-note", release: false);
        Assert.Equal((0, 2, NoRelease), (run.Code, run.Output.Count, run.Error.TrimEnd('\n')));
    }

    [Fact]
    public void A_lambda_whose_time_is_an_empty_loop_s_is_named_in_a_note()
    {
        // the call of the third has a constant for its input, so that the optimiser runs it once, before the loop; the margin is wider here,
        // since the clock of a busy machine moves between the two loops, and `fib 15` stays far above it
        var wide = ListTests.Edited(("std/std.kz", Measured, "BenchRounds(30_000_000, 50_000_000)"), ("std/std.kz", "empty.Median * 1.5", "empty.Median * 3.0"));
        var run = Run($$"""
            {{Fib}}
            Bench.Run("empty", () => 0)
            Bench.Run("nothing", () => {})
            Bench.Run("a \"fib\"", () => Fib(1))
            Bench.Run("fib 15", () => Fib(Hint.BlackBox(15)))
            """, wide, "bench-empty");
        Assert.Equal((0, 4), (run.Code, run.Output.Count));
        Assert.Equal(
            ["note: \"empty\": its time cannot be told from an empty loop's; pass its inputs through Hint.BlackBox",
             "note: \"nothing\": its time cannot be told from an empty loop's; pass its inputs through Hint.BlackBox",
             "note: \"a \"fib\"\": its time cannot be told from an empty loop's; pass its inputs through Hint.BlackBox"],
            run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData(Allocator.Fenced, "Bench.Run times no build with --allocator fenced, whose every block has pages of its own; build the program without --allocator")]
    [InlineData(Allocator.Counted, "Bench.Run times no build with --allocator counted, which counts every block; build the program without --allocator")]
    public void A_build_whose_allocator_is_a_checked_one_is_refused(object allocator, string reason)
    {
        var run = Run("print(1)\nBench.Run(\"x\", () => {\n    print(2)\n})\n", toolchain.Runtime with { Allocator = (Allocator)allocator }, "bench-allocator");
        Assert.Equal((1, "1"), (run.Code, string.Join('|', run.Output)));
        Assert.Contains(reason, run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_crash_in_a_lambda_ends_the_program_and_the_lines_before_it_stay()
    {
        var run = Run("""
            Bench.Run("a", () => 1)
            Bench.Run("b", () => {
                throw "the lambda ends"
            })
            print("not reached")
            """, ListTests.Edited(("std/std.kz", Measured, "BenchRounds(1, 1)")), "bench-crash");
        Assert.Equal((1, 1), (run.Code, run.Output.Count));
        Assert.StartsWith("a ", run.Output[0], StringComparison.Ordinal);
        Assert.Contains("the lambda ends", run.Error, StringComparison.Ordinal);
    }
}
