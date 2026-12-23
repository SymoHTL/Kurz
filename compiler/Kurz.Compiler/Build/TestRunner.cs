using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y12, Y16, Y18: a test of the build of <c>kurz test</c>, in the order of its file: its name as written, its quotes included, which its
/// result line shows (Y3), its line, which the words of its end at its bound name, its bound of time in nanoseconds, the one it writes after
/// <c>within</c>, else <see cref="TestRunner.DefaultBound"/>, the value of its name, which <c>--filter</c> reads and its event names, its
/// tags, which <c>--only</c> and <c>--exclude</c> read, and the reason of its <c>skip</c>, null where it writes none. Two entries are equal
/// where each of these is, the tags in their order.
/// </summary>
public sealed record TestEntry(string Written, int Line, long Bound, string Name, IReadOnlyList<string> Tags, string? Skip)
{
    /// <summary>F10: the file of the test in a program of several files, as a compile error names it; null where it is the one the run names.</summary>
    public string? File { get; init; }

    public bool Equals(TestEntry? other) =>
        other is not null && (Written, Line, Bound, Name, Skip, File) == (other.Written, other.Line, other.Bound, other.Name, other.Skip, other.File) && Tags.SequenceEqual(other.Tags);

    public override int GetHashCode() => HashCode.Combine(Written, Line, Bound, Name, Skip, File, Tags.Count);
}

/// <summary>
/// Y3, Y12, Y18: what the process of one test gave: whether the test passed, the words under its <c>FAILED</c> line, without their indent,
/// what the process wrote on standard output, its result line taken off, and on standard error, and the whole milliseconds the process
/// took; a skipped test, which no process runs, has the reason of its <c>skip</c> in <paramref name="Skip"/>, did not pass, and took 0 ms.
/// </summary>
public sealed record TestResult(bool Passed, IReadOnlyList<string> Words, string Output, string Error, long Ms = 0, string? Skip = null);

/// <summary>
/// Y18: what a run of <c>kurz test</c> picks and how it writes: the part of <c>--filter</c>, the tags of <c>--only</c> and of
/// <c>--exclude</c> in the order the command line gave each, <c>--allow-skips</c>, and <c>--format json</c> in place of the text form.
/// </summary>
public sealed record TestOptions(string? Filter, IReadOnlyList<string> Only, IReadOnlyList<string> Exclude, bool AllowSkips, bool Json)
{
    /// <summary>A run with none of these options: every test, a skip failing the run, in the text form.</summary>
    public static TestOptions None { get; } = new(null, [], [], false, false);

    /// <summary>
    /// Y18: whether the run picks <paramref name="test"/>: the value of its name holds the part of <c>--filter</c>, case-sensitive, it
    /// carries a tag of <c>--only</c> where one is given, each given once or more a union, and none of <c>--exclude</c>, which wins over
    /// <c>--only</c> (§13, assumed: issue 833, comment 7772341891, which lists the defaults of the product pass of comment 7772358161).
    /// </summary>
    public bool Picks(TestEntry test)
    {
        ArgumentNullException.ThrowIfNull(test);
        return (Filter is null || test.Name.Contains(Filter, StringComparison.Ordinal)) && (Only.Count == 0 || test.Tags.Any(Only.Contains)) && !test.Tags.Any(Exclude.Contains);
    }
}

/// <summary>
/// The runner of <c>kurz test</c> (chapter 20, Y2, Y3, Y12, Y16, Y18): it starts the built program once for each test the run picks
/// (<see cref="TestOptions.Picks"/>) that writes no <c>skip</c>, at most
/// <c>--jobs</c> at a time, the program running the test that <see cref="Variable"/> names by its index (the runtime's <c>RunTests</c>),
/// each process held to the test's bound of time and ended at it with the processes it started, in its process group on Linux and its
/// job object on Windows (<see cref="Processes.Bounded"/>), and writes a
/// block for each picked test in the order of the file, whatever order the processes end in (<see cref="Block"/>), or an event of JSON,
/// then the counts (<see cref="Summary"/>).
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
    /// Runs each of <paramref name="tests"/> that <paramref name="picks"/> picks, every one where it is null, in a process of its own,
    /// <paramref name="executable"/> started in <paramref name="workingDirectory"/>, the caller's where it is null, with
    /// <paramref name="environment"/> beside <see cref="Variable"/>, at most <paramref name="jobs"/> at a time, and hands each result to
    /// <paramref name="ready"/> with the test's index in the order of the file, once every picked test before it has its own; the results in
    /// that order. A picked test that writes <c>skip</c> starts no process, and its result is skipped, with its reason (Y18); a test left
    /// out gets no result. <paramref name="file"/> is the file the words of a test's end name and <paramref name="seed"/> the seed of the
    /// run, which a failed test's line names (Y11).
    /// </summary>
    public static IReadOnlyList<TestResult> Run(string executable, IReadOnlyList<TestEntry> tests, string file, ulong seed, int jobs, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, Action<int, TestResult> ready, Func<TestEntry, bool>? picks = null)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(ready);
        var picked = Enumerable.Range(0, tests.Count).Where(i => picks?.Invoke(tests[i]) ?? true).ToList();
        return Dispatch(picked.Count, jobs, k =>
        {
            var i = picked[k];
            if (tests[i].Skip is { } reason)
            {
                return new TestResult(false, [], string.Empty, string.Empty, Skip: reason);
            }

            var variables = new Dictionary<string, string?>(environment, StringComparer.Ordinal) { [Variable] = i.ToString(CultureInfo.InvariantCulture) };
            var clock = Stopwatch.StartNew();
            // a wait for a process takes at most int.MaxValue milliseconds, some 24 days, which a longer bound waits
            var run = Processes.Bounded(executable, [], workingDirectory, TimeSpan.FromTicks(Math.Min(tests[i].Bound / 100, int.MaxValue * TimeSpan.TicksPerMillisecond)), variables, whole: true);
            return Read(run, tests[i], tests[i].File ?? file, seed) with { Ms = clock.ElapsedMilliseconds };
        }, (k, result) => ready(picked[k], result));
    }

    /// <summary>
    /// Y3, Y18: runs the tests <paramref name="options"/> picks (<see cref="Run"/>) and writes on <paramref name="output"/>, in the order
    /// of the file, each one's block (<see cref="Block"/>), or its event under <c>--format json</c> (<see cref="Event(TestEntry, TestResult, ulong)"/>),
    /// then the counts (<see cref="Summary"/>) or the summary's event, which names <paramref name="file"/>, the whole milliseconds of the
    /// run and the counts' line; each result passes through <paramref name="shown"/> first where it is given, as the corpus's runner takes
    /// a crash's log line off. The exit code: 0 where no test failed and none was skipped, or <c>--allow-skips</c> is given, else 1 (Y3,
    /// Q4; §13, assumed: issue 833, comment 7772341891, which lists the defaults of the product pass of comment 7772358161, that of a
    /// skip among them). Where <paramref name="error"/> is given, a
    /// failure of the run itself, which ends its schedule, is the command's own: its error on <paramref name="error"/> in the form the
    /// command writes its own failures in, the counts of the tests whose blocks stand, a test it did not reach counted in none of them, or
    /// the summary's event of those counts with the result <c>failed</c>, and the exit code 1 (Y3, Y18; the reading of issue 39, comment
    /// 7762969548; assumed: the words, and the event, the reading of the build); where it is null, the failure is thrown, as the corpus's
    /// runner reads it.
    /// </summary>
    public static int Write(string executable, IReadOnlyList<TestEntry> tests, string file, ulong seed, int jobs, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, TestOptions options, TextWriter output, Func<TestResult, TestResult>? shown = null,
        TextWriter? error = null)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        var clock = Stopwatch.StartNew();
        var passed = 0;
        var failed = 0;
        var skipped = 0;
        try
        {
            Run(executable, tests, file, seed, jobs, workingDirectory, environment, (i, result) =>
            {
                var seen = shown is null ? result : shown(result);
                output.Write(options.Json ? Event(tests[i], seen, seed) : Block(tests[i], seen, seed));
                output.Flush();
                skipped += seen.Skip is null ? 0 : 1;
                passed += seen.Passed ? 1 : 0;
                failed += seen.Skip is null && !seen.Passed ? 1 : 0;
            }, options.Picks);
        }
        catch (Exception e) when (error is not null)
        {
            error.Write($"error: the run of the tests ended before its last test\n  note: {e.Message.Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: the counts are those of the tests run before it\n");
            var reached = Summary(passed + failed + skipped, passed, failed);
            output.Write(options.Json ? Event("summary", file, "failed", clock.ElapsedMilliseconds, seed, reached[..^1]) : reached);
            output.Flush();
            return 1;
        }

        var code = failed == 0 && (skipped == 0 || options.AllowSkips) ? 0 : 1;
        var summary = Summary(tests.Count, passed, failed);
        output.Write(options.Json ? Event("summary", file, code == 0 ? "passed" : "failed", clock.ElapsedMilliseconds, seed, summary[..^1]) : summary);
        output.Flush();
        return code;
    }

    /// <summary>
    /// Y18: the line that ends a run whose <c>--filter</c> or tags leave every test of the file out, or one of whose tags no test of the
    /// file carries, naming what the command line gave, with its line feed: <c>error: no test matches the filter (part)</c>,
    /// <c>error: no test matches the tags (--only a --exclude b)</c>, the tags of <c>--only</c> first, each in the order given, or
    /// <c>error: no test matches the filter (part) and the tags (...)</c> where both are given; null where the run picks a test and every
    /// tag given is a test's, and where neither is given (§13, assumed: issue 833, comment 7772341891, which lists the defaults of the
    /// product pass of comment 7772358161, and the words of both and of the tags, the reading of the build).
    /// </summary>
    public static string? Unmatched(IReadOnlyList<TestEntry> tests, TestOptions options)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(options);
        var given = options.Only.Concat(options.Exclude).ToList();
        if ((options.Filter is null && given.Count == 0) || (tests.Any(options.Picks) && given.All(tag => tests.Any(t => t.Tags.Contains(tag)))))
        {
            return null;
        }

        var filter = options.Filter is { } part ? $"the filter ({part})" : null;
        var tags = given.Count > 0 ? $"the tags ({string.Join(' ', options.Only.Select(t => $"--only {t}").Concat(options.Exclude.Select(t => $"--exclude {t}")))})" : null;
        return $"error: no test matches {string.Join(" and ", new[] { filter, tags }.OfType<string>())}\n";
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
    /// as <c>go test</c> writes a test's log indented under its result). Y18: a skipped test's block is its line alone,
    /// <c>test "name" ... skipped (reason)</c> (§13, assumed: issue 833, comment 7772341891, which lists the defaults of the product pass
    /// of comment 7772358161).
    /// </summary>
    public static string Block(TestEntry test, TestResult result, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(result);
        if (result.Skip is { } reason)
        {
            return $"test {test.Written} ... skipped ({reason})\n";
        }

        var text = new StringBuilder(result.Passed ? $"test {test.Written} ... ok\n" : string.Create(CultureInfo.InvariantCulture, $"test {test.Written} ... FAILED (seed {seed})\n"));
        foreach (var line in Under(result))
        {
            text.Append(line.Length == 0 ? "\n" : "    " + line + "\n");
        }

        return text.ToString();
    }

    /// <summary>Y3: the lines under a test's result line, unindented: the words of its failure, then its standard output, then its standard error.</summary>
    private static IEnumerable<string> Under(TestResult result) => result.Words.Concat(Lines(result.Output)).Concat(Lines(result.Error));

    /// <summary>
    /// Y3: the counts after the last block, <c>3 tests: 1 passed, 0 failed, 2 not run</c>, <c>test</c> in place of <c>tests</c> for one,
    /// each count written, a zero among them; <paramref name="count"/> is every test of the file, and those neither passed nor failed, left
    /// out or skipped, are not run (Y18).
    /// </summary>
    public static string Summary(int count, int passed, int failed) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "test" : "tests")}: {passed} passed, {failed} failed, {count - passed - failed} not run\n");

    /// <summary>
    /// Y18: the event of a test under <c>--format json</c>: the type <c>test</c>, the value of its name, the result <c>passed</c>,
    /// <c>failed</c> or <c>skipped</c>, the whole milliseconds its process took, 0 for a skipped test, the run's seed as a string, and as its output the
    /// lines its block writes under its line, unindented, each ended by a line feed, or a skipped test's reason (§13, the owner, 2026-12-16,
    /// issue 833, comment 7772341891, "passed/failed/skipped (Recommended)"; assumed: the name's value, the output's lines, a passed test's
    /// among them, the run's seed on every event and the milliseconds cut to a whole number, the reading of the build, among the
    /// defaults of issue 39, comment 7782813364).
    /// </summary>
    public static string Event(TestEntry test, TestResult result, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(result);
        return Event("test", test.Name, result.Skip is not null ? "skipped" : result.Passed ? "passed" : "failed", result.Ms, seed,
            result.Skip ?? string.Concat(Under(result).Select(l => l + "\n")));
    }

    /// <summary>
    /// Y18: an event of <c>--format json</c>, one object on a line of its own, with the six fields in this order, written by
    /// System.Text.Json's <see cref="Utf8JsonWriter"/>, each string through <see cref="Quoted"/>, since the writer's encoders escape more
    /// than the control characters, a character outside the BMP and U+2028 among it (§13, assumed: the six fields as round 3 of
    /// issue 833 gives them, their values as issue 833, comment 7772341891, gives them, and the escapes of <see cref="Quoted"/>,
    /// the reading of the build, which the fix of the bullet on the escapes of Y18's events of the reading of issue 39, comment 7782813364, names). The seed is a string of its decimal digits, <c>"seed":"7"</c>, since
    /// RFC 8259 (section 6) names integers beyond 2^53 as not interoperable, JavaScript's <c>JSON.parse</c> rounds such a seed, and a seed
    /// is given back to <c>--seed</c> (assumed: the default of pull request 859, in its description, for RFC 8259 section 6).
    /// </summary>
    internal static string Event(string type, string name, string result, long ms, ulong seed, string output)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WritePropertyName("type");
            json.WriteRawValue(Quoted(type));
            json.WritePropertyName("name");
            json.WriteRawValue(Quoted(name));
            json.WritePropertyName("result");
            json.WriteRawValue(Quoted(result));
            json.WriteNumber("ms", ms);
            json.WritePropertyName("seed");
            json.WriteRawValue(Quoted(seed.ToString(CultureInfo.InvariantCulture)));
            json.WritePropertyName("output");
            json.WriteRawValue(Quoted(output));
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>
    /// Y18: a string as JSON writes it, between quotes, <c>"</c> and <c>\</c> after a backslash, each control character, Unicode's Cc,
    /// U+0000 to U+001F and U+007F to U+009F, as <c>\b</c>, <c>\t</c>, <c>\n</c>, <c>\f</c>, <c>\r</c> or <c>\u</c> and four hexadecimal
    /// digits, upper-case, as System.Text.Json writes them, and every other character as it is.
    /// </summary>
    internal static string Quoted(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in text)
        {
            switch (c)
            {
                case '"' or '\\':
                    quoted.Append('\\').Append(c);
                    break;
                case '\b':
                    quoted.Append("\\b");
                    break;
                case '\t':
                    quoted.Append("\\t");
                    break;
                case '\n':
                    quoted.Append("\\n");
                    break;
                case '\f':
                    quoted.Append("\\f");
                    break;
                case '\r':
                    quoted.Append("\\r");
                    break;
                case var control when char.IsControl(control):
                    quoted.Append(CultureInfo.InvariantCulture, $"\\u{(int)control:X4}");
                    break;
                default:
                    quoted.Append(c);
                    break;
            }
        }

        return quoted.Append('"').ToString();
    }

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
