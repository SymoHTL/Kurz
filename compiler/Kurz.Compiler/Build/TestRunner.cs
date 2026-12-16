using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y12, Y16: a test of the build of <c>kurz test</c>, in the order of its file: its name as written, its quotes included, which its result
/// line shows (Y3), its line, which the words of its end at its bound name, and its bound of time in nanoseconds, the one it writes after
/// <c>within</c>, else <see cref="TestRunner.DefaultBound"/>.
/// </summary>
public sealed record TestEntry(string Written, int Line, long Bound);

/// <summary>
/// Y3, Y12: what the process of one test gave: whether the test passed, the words under its <c>FAILED</c> line, without their indent, and
/// what the process wrote on standard output, its result line taken off, and on standard error.
/// </summary>
public sealed record TestResult(bool Passed, IReadOnlyList<string> Words, string Output, string Error);

/// <summary>
/// The runner of <c>kurz test</c> (chapter 20, Y2, Y3, Y12, Y16): it starts the built program once for each test, at most
/// <c>--jobs</c> at a time, the program running the test that <see cref="Variable"/> names by its index (the runtime's <c>RunTests</c>),
/// each process held to the test's bound of time and ended at it with the processes it started, in its process group on Linux and its
/// job object on Windows (<see cref="Processes.Bounded"/>), and writes a
/// block for each test in the order of the file, whatever order the processes end in (<see cref="Block"/>), then the counts
/// (<see cref="Summary"/>).
/// </summary>
public static class TestRunner
{
    /// <summary>Y16: a test's bound of time where it writes none, 60 s of real time, as ExUnit gives each test (§13, the owner, 2026-12-15, issue 833, TF7).</summary>
    public const long DefaultBound = 60_000_000_000;

    /// <summary>
    /// Y12: the variable of the environment that names the one test a process runs, by the index of the test in the order of the file,
    /// as the runtime reads <c>KURZ_THREADS</c> (assumed: a variable, where Rust's libtest and nextest name a test by its name on the
    /// command line, so that a test's process reads no argument, as a test reads no <c>args</c>, Y5).
    /// </summary>
    public const string Variable = "KURZ_TEST";

    /// <summary>
    /// Y11, Y12: the seed a test's process starts its generators from: the run's seed, its bits made exclusive-or with the 64-bit
    /// FNV-1a hash of the UTF-8 bytes of the test's name as its value, so that two names that are one value (Y1) draw alike, a test
    /// draws the same under a seed whatever tests stand beside it, and <c>--seed S</c> replays a failed test alone; SplitMix64 then
    /// starts the generators from it (assumed: taken at its default by the owner's instruction of issue 39, comment 7543506745, where
    /// proptest starts each test's generator from <c>PROPTEST_RNG_SEED</c> alone).
    /// </summary>
    public static ulong SeedOf(ulong seed, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(name))
        {
            hash = unchecked((hash ^ b) * 1099511628211UL);
        }

        return seed ^ hash;
    }

    /// <summary>
    /// Runs each of <paramref name="tests"/> in a process of its own, <paramref name="executable"/> started in
    /// <paramref name="workingDirectory"/>, the caller's where it is null, with <paramref name="environment"/> beside
    /// <see cref="Variable"/>, at most <paramref name="jobs"/> at a time, and hands each result to <paramref name="ready"/> in the order of
    /// the file, once every test before it has its own; the results in that order. <paramref name="file"/> is the file the words of a
    /// test's end name and <paramref name="seed"/> the seed of the run, which a failed test's line names (Y11).
    /// </summary>
    public static IReadOnlyList<TestResult> Run(string executable, IReadOnlyList<TestEntry> tests, string file, ulong seed, int jobs, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, Action<int, TestResult> ready)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(environment);
        return Dispatch(tests.Count, jobs, i =>
        {
            var variables = new Dictionary<string, string?>(environment, StringComparer.Ordinal) { [Variable] = i.ToString(CultureInfo.InvariantCulture) };
            // a wait for a process takes at most int.MaxValue milliseconds, some 24 days, which a longer bound waits
            var run = Processes.Bounded(executable, [], workingDirectory, TimeSpan.FromTicks(Math.Min(tests[i].Bound / 100, int.MaxValue * TimeSpan.TicksPerMillisecond)), variables, whole: true);
            return Read(run, tests[i], file, seed);
        }, ready);
    }

    /// <summary>
    /// Y12: runs <paramref name="run"/> for each index from 0 to one less than <paramref name="count"/> on <paramref name="jobs"/> threads of their own, each
    /// taking the first index no thread took once its run ended, so that at most that many run at once, and hands each result to <paramref name="ready"/>
    /// in the order of the indexes, each once every index before it has its result, under one lock, so that the blocks a caller writes
    /// stand whole and in order; the results in that order. A run that throws ends the others' turns and its exception is thrown here.
    /// </summary>
    internal static IReadOnlyList<T> Dispatch<T>(int count, int jobs, Func<int, T> run, Action<int, T> ready)
        where T : class
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(jobs, 1);
        var results = new T?[count];
        var taken = -1;
        var shown = 0;
        var gate = new object();
        ExceptionDispatchInfo? failed = null;
        var threads = Enumerable.Range(0, Math.Min(jobs, count)).Select(_ => new Thread(() =>
        {
            int i;
            while (Volatile.Read(ref failed) is null && (i = Interlocked.Increment(ref taken)) < count)
            {
                try
                {
                    var result = run(i);
                    lock (gate)
                    {
                        results[i] = result;
                        while (shown < count && results[shown] is { } done)
                        {
                            ready(shown, done);
                            shown++;
                        }
                    }
                }
                catch (Exception e)
                {
                    Interlocked.CompareExchange(ref failed, ExceptionDispatchInfo.Capture(e), null);
                }
            }
        })
        { IsBackground = true }).ToList();
        foreach (var thread in threads)
        {
            thread.Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        failed?.Throw();
        return results.Select(r => r!).ToList();
    }

    /// <summary>
    /// Y3, Y12, Y16: the result of a test's process. The process writes its result line last, <c>test "name" ... ok</c> or
    /// <c>test "name" ... FAILED (seed N)</c> with its words under it, each indented by four spaces, and ends with 0 where the test passed
    /// and 1 where it failed (the runtime's <c>RunTests</c>): that line and its words are taken off the end of its output, wherever the line
    /// starts, so that output with no line feed at its end, which a program the test started or a write through <c>extern "C"</c> leaves
    /// (S17, R16), stands before it as the test's own. A process past the test's bound, which the run ended with every process it
    /// started, fails it with <c>call-timeout</c> at the test's line and the words
    /// <c>timed out after</c> and the bound (Y16; §13, assumed there: the error of U40's bound read as that error, and the words in the
    /// shape of a crash's log line); any other end, a crash that ends the process, a stack overflow on Windows and
    /// <c>allocation-failed</c> among them, fails it with <c>callee-crashed</c> at the test's line, the runner's call of the test having
    /// found its process ended, and the words naming its exit code, on Linux 128 and the signal's number where a signal ended it, as .NET
    /// reports it (Y12; assumed: the error and its words, the reading of the build).
    /// </summary>
    internal static TestResult Read(Processes.BoundedRun run, TestEntry test, string file, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(test);
        var output = run.Output;
        var ok = $"test {test.Written} ... ok\n";
        var failed = string.Create(CultureInfo.InvariantCulture, $"test {test.Written} ... FAILED (seed {seed})\n");
        bool? passed = null;
        List<string> words = [];
        if (output.EndsWith(ok, StringComparison.Ordinal))
        {
            passed = true;
            output = output[..^ok.Length];
        }
        else if (FailedAt(output, failed) is var at and >= 0)
        {
            passed = false;
            words = Lines(output[(at + failed.Length)..]).Select(l => l[4..]).ToList();
            output = output[..at];
        }

        if (!run.Answered)
        {
            return new TestResult(false, [$"call-timeout \"timed out after {DurationText(test.Bound)}\" at {file}:{test.Line.ToString(CultureInfo.InvariantCulture)}"], output, run.Error);
        }

        return (passed, run.Code) switch
        {
            (true, 0) => new TestResult(true, [], output, run.Error + run.Note),
            (false, 1) => new TestResult(false, words, output, run.Error + run.Note),
            _ => new TestResult(false, [string.Create(CultureInfo.InvariantCulture, $"callee-crashed \"the test's process ended with exit code {run.Code}\" at {file}:{test.Line}")], output, run.Error + run.Note),
        };
    }

    /// <summary>
    /// Where the line <paramref name="failed"/> starts the last block of <paramref name="output"/>, wherever it starts, after output with
    /// no line feed at its end among it, with nothing after it but lines indented by four spaces, each ended; -1 where it stands nowhere so.
    /// </summary>
    private static int FailedAt(string output, string failed)
    {
        var at = output.LastIndexOf(failed, StringComparison.Ordinal);
        if (at < 0)
        {
            return -1;
        }

        var rest = output[(at + failed.Length)..];
        return (rest.Length == 0 || rest.EndsWith('\n')) && Lines(rest).All(l => l.StartsWith("    ", StringComparison.Ordinal)) ? at : -1;
    }

    /// <summary>
    /// Y3: the block of a test: its result line, <c>test "name" ... ok</c> or <c>test "name" ... FAILED (seed N)</c>, and under it the
    /// words of a failed test, then each line its process wrote on standard output and then on standard error, each indented by four
    /// spaces as the words are, an empty line left empty (Y12; assumed: the order, the indent and both streams under every test's line,
    /// as <c>go test</c> writes a test's log indented under its result).
    /// </summary>
    public static string Block(TestEntry test, TestResult result, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(result);
        var text = new StringBuilder(result.Passed ? $"test {test.Written} ... ok\n" : string.Create(CultureInfo.InvariantCulture, $"test {test.Written} ... FAILED (seed {seed})\n"));
        foreach (var line in result.Words.Concat(Lines(result.Output)).Concat(Lines(result.Error)))
        {
            text.Append(line.Length == 0 ? "\n" : "    " + line + "\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// Y3: the counts after the last block, <c>3 tests: 1 passed, 2 failed, 0 not run</c>, <c>test</c> in place of <c>tests</c> for one,
    /// each count written, a zero among them, the tests not run 0, since this build leaves no test out (Y18).
    /// </summary>
    public static string Summary(int count, int passed) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "test" : "tests")}: {passed} passed, {count - passed} failed, 0 not run\n");

    /// <summary>The lines of a text: each line ended by a line feed, a last piece with no line feed a line too, so an ended text's empty end is none.</summary>
    private static List<string> Lines(string text)
    {
        var pieces = text.Split('\n');
        return (pieces[^1].Length == 0 ? pieces[..^1] : pieces).ToList();
    }

    /// <summary>
    /// The text of a duration of <paramref name="nanoseconds"/> of more than 0, as a Kurz program writes it (A12, the runtime's
    /// <c>TextOfDuration</c>): days, <c>h</c>, <c>min</c>, <c>s</c>, <c>ms</c>, <c>us</c> and <c>ns</c>, from the largest down, a zero count
    /// left out, <c>1min</c> for 60 s and <c>1min30s</c> for 90 s.
    /// </summary>
    internal static string DurationText(long nanoseconds)
    {
        var text = new StringBuilder();
        var left = nanoseconds;
        foreach (var (unit, size) in Units)
        {
            if (left / size is var count and > 0)
            {
                text.Append(count.ToString(CultureInfo.InvariantCulture)).Append(unit);
                left -= count * size;
            }
        }

        return text.Length == 0 ? "0ms" : text.ToString();
    }

    private static readonly (string Unit, long Size)[] Units =
    [
        ("days", 86_400_000_000_000), ("h", 3_600_000_000_000), ("min", 60_000_000_000), ("s", 1_000_000_000), ("ms", 1_000_000), ("us", 1_000), ("ns", 1),
    ];
}
