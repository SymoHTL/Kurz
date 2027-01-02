using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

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

    /// <summary>Y12: what <see cref="TestRunner.Variable"/> holds for the test's process: its index among the program's tests, <c>3</c>, and for a row the row's after it, <c>3.2</c>.</summary>
    public string Index { get; init; } = "0";

    /// <summary>Y17: the row as written, <c>(1, 2)</c>, which <see cref="Written"/> holds after the test's name; null for a test without rows.</summary>
    public string? Row { get; init; }

    /// <summary>Y9: which program runs the test: 0 for the one with the real types, and from 1 on the one of its set of <c>mock</c>s (<see cref="Emit.EmittedProgram.Swaps"/>).</summary>
    public int Program { get; init; }

    /// <summary>Y19: the block of a comment of documentation the entry is, which is built as a program of its own; null for a test of the program.</summary>
    public DocSample? Sample { get; init; }

    /// <summary>Y17: whether the entry is the generated inputs of a test with parameters, one test whose index is the one after its rows' (<see cref="GeneratedInputs"/>).</summary>
    public bool Inputs { get; init; }

    /// <summary>Y17: the type for which no input is made, as a compile error writes it, so that the generated inputs of a test that runs its rows alone are none; null for any other entry.</summary>
    public string? Ungenerated { get; init; }

    /// <summary>Whether the run starts nothing for the entry, whatever its options: it writes <c>skip</c> (Y18), or no input is made for it (Y17).</summary>
    internal bool Idle => Skip is not null || Ungenerated is not null;

    public bool Equals(TestEntry? other) =>
        other is not null && (Written, Line, Bound, Name, Skip, File, Index) == (other.Written, other.Line, other.Bound, other.Name, other.Skip, other.File, other.Index)
        && (Row, Sample, Inputs, Ungenerated) == (other.Row, other.Sample, other.Inputs, other.Ungenerated) && Tags.SequenceEqual(other.Tags);

    public override int GetHashCode() => HashCode.Combine(Written, Line, Bound, Name, Skip, File, Tags.Count);
}

/// <summary>
/// Y3, Y12, Y18: what the process of one test gave: whether the test passed, the words under its <c>FAILED</c> line, without their indent,
/// what the process wrote on standard output, its result line taken off, and on standard error, and the whole milliseconds the process
/// took; a skipped test, which no process runs, has the reason of its <c>skip</c> in <paramref name="Skip"/>, did not pass, and took 0 ms.
/// </summary>
public sealed record TestResult(bool Passed, IReadOnlyList<string> Words, string Output, string Error, long Ms = 0, string? Skip = null)
{
    /// <summary>Y21: the test failed at its bound of time.</summary>
    internal bool Late { get; init; }

    /// <summary>Y21: no test's failure: its process did not start or could not use a file of the run, or a sample could not be built.</summary>
    internal bool Unread { get; init; }

    /// <summary>Y21: a sample the checker refused with the change made, so that none of its checks ran.</summary>
    internal bool Refused { get; init; }

    /// <summary>
    /// Y22: the result is the one of every seed or order asked: no process ran for it, a skipped test's, one of inputs that none is made for (Y17) or a
    /// sample's that its build decides, or the generated inputs ran once under <c>--explore</c>, in the plain order.
    /// </summary>
    internal bool Still { get; init; }

    /// <summary>Y22: the seed of the run the result is of, null outside a sweep, where it is the seed of the whole run.</summary>
    internal ulong? Seed { get; init; }

    /// <summary>Y22: the count of the seeds of <c>--seeds</c> the test passed under, or up to its first failing one, that one among them, or of the orders <c>--explore</c> ran it in (<see cref="Explored"/>); null without either.</summary>
    internal int? Runs { get; init; }

    /// <summary>Y22: whether <see cref="Runs"/> counts the orders of <c>--explore</c>.</summary>
    internal bool Explored { get; init; }

    /// <summary>Y22: the text by which <c>--schedule</c> repeats the order that failed, null for none.</summary>
    internal string? Schedule { get; init; }

    /// <summary>Y17: of generated inputs, the count of those that ran, or the number of the one that failed; null for any other test.</summary>
    internal long? Inputs { get; init; }

    /// <summary>Y26: how many generated inputs of a run of <c>--fuzz</c> reached new code, null for any other test.</summary>
    internal long? Reached { get; init; }

    /// <summary>Y17: the generated input that failed as a row of the test, <c>([0])</c>, null for none.</summary>
    internal string? Input { get; init; }

    /// <summary>Y17: what the line of a test that runs its rows alone says in place of a result, <c>no inputs (`Cart` has no generator)</c>, null for any other; it did not pass, and is no failure.</summary>
    internal string? Ungenerated { get; init; }

    /// <summary>Y3: whether the summary counts the test as failed: it did not pass, was not skipped (Y18), and is not the generated inputs of a test that has none (Y17).</summary>
    internal bool Failed => !Passed && Skip is null && Ungenerated is null;
}

/// <summary>
/// Y18: what a run of <c>kurz test</c> picks and how it writes: the part of <c>--filter</c>, the tags of <c>--only</c> and of
/// <c>--exclude</c> in the order the command line gave each, <c>--allow-skips</c>, and <c>--format json</c> in place of the text form.
/// </summary>
public sealed record TestOptions(string? Filter, IReadOnlyList<string> Only, IReadOnlyList<string> Exclude, bool AllowSkips, bool Json)
{
    /// <summary>A run with none of these options: every test, a skip failing the run, in the text form.</summary>
    public static TestOptions None { get; } = new(null, [], [], false, false);

    /// <summary>Y20: <c>--accept</c>, under which the texts of the snapshots that differ are stored (<see cref="Snapshots"/>).</summary>
    public bool Accept { get; init; }

    /// <summary>Y21: whether the run changes the program and holds its tests to each change.</summary>
    public bool Mutate { get; init; }

    /// <summary>Y22: the count of <c>--seeds</c>, null where the run has one seed.</summary>
    public int? Seeds { get; init; }

    /// <summary>Y22: the most preemptions of an order <c>--explore</c> walks, null where the run explores none.</summary>
    public int? Explore { get; init; }

    /// <summary>Y22: whether the run walks the orders of each test's actors.</summary>
    internal bool Walks => Explore is not null;

    /// <summary>Y22: the most orders of a test <c>--explore</c> runs, those of <c>--max-schedules</c>.</summary>
    public int MaxSchedules { get; init; } = Exploration.Most;

    /// <summary>Y22: the test and the order that <c>--schedule</c> names, null where the run has none.</summary>
    internal (string Name, ActorOrder Order)? Schedule { get; init; }

    /// <summary>Y17: the count of the generated inputs of a test with parameters, that of <c>--inputs</c>.</summary>
    public int Inputs { get; init; } = GeneratedInputs.Default;

    /// <summary>Y26: the time of <c>--fuzz</c> for each picked test with parameters, null where the run fuzzes none.</summary>
    public FuzzTime? Fuzz { get; init; }

    /// <summary>Y26: the files <c>--coverage</c> writes beside its report, null where the run counts nothing.</summary>
    public CoverageOptions? Coverage { get; init; }

    /// <summary>The options of the command that change what its build computes, each before a space, which the help line of a snapshot repeats (Y20).</summary>
    public string Built { get; init; } = string.Empty;

    /// <summary>Y23: which of the picked tests <c>--changed</c> or <c>--watch</c> runs, null without them.</summary>
    internal Affected? Affected { get; init; }

    /// <summary>The options that pick the tests, each before a space, which the help line of <c>--mutate</c> repeats (Y21).</summary>
    internal string Picking => string.Concat([
        .. Filter is null ? Array.Empty<string>() : [$"--filter {Quoted(Filter)} "], .. Only.Select(t => $"--only {t} "), .. Exclude.Select(t => $"--exclude {t} "), .. AllowSkips ? ["--allow-skips "] : Array.Empty<string>()]);

    /// <summary>What a command that repeats this one's build of <paramref name="path"/> ends with: the options, and the path, in quotes where a shell would cut it.</summary>
    internal string Again(string path) => Built + (Inputs == GeneratedInputs.Default ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"--inputs {Inputs} ")) + (path.All(c => char.IsAsciiLetterOrDigit(c) || "/._-:".Contains(c, StringComparison.Ordinal) || (c == '\\' && OperatingSystem.IsWindows())) ? path : Quoted(path));

    /// <summary>A word between quotes as the shell of the system reads it whole: in double quotes, and elsewhere than on Windows in single ones where it holds a character that double quotes leave a meaning.</summary>
    private static string Quoted(string word) => OperatingSystem.IsWindows() ? QuotedOnWindows(word)
        : word.Any(c => "\"$`\\!".Contains(c, StringComparison.Ordinal)) ? $"'{word.Replace("'", "'\\''", StringComparison.Ordinal)}'" : $"\"{word}\"";

    /// <summary>In double quotes, as a program on Windows reads its words: a backslash stands for itself but before a quote, the closing one among them, where each is written twice.</summary>
    internal static string QuotedOnWindows(string word) =>
        $"\"{Regex.Replace(Regex.Replace(word, @"(\\*)""", @"$1$1\"""), @"\\+\z", "$0$0")}\"";

    /// <summary> Y18: whether the run picks <paramref name="test"/>: the value of its name holds the part of <c>--filter</c>, case-sensitive,
    /// it carries a tag of <c>--only</c> where one is given, each given once or more a union, and none of <c>--exclude</c>, which wins over
    /// <c>--only</c> (§13, assumed). Under <c>--fuzz</c> it picks the tests with parameters alone, their
    /// rows among them (Y26).
    /// </summary>
    public bool Picks(TestEntry test)
    {
        ArgumentNullException.ThrowIfNull(test);
        return (Filter is null || test.Name.Contains(Filter, StringComparison.Ordinal)) && (Only.Count == 0 || test.Tags.Any(Only.Contains)) && !test.Tags.Any(Exclude.Contains)
            && (Schedule is not { } one || (one.Name == ActorOrder.NameOf(test) && !test.Inputs)) && (Affected?.Has(test) ?? true) && (Fuzz is null || test.Row is not null || test.Inputs || test.Ungenerated is not null);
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
    /// <summary>Y16: a test's bound of time where it writes none, 60 s of real time, as ExUnit gives each test (§13).</summary>
    public const long DefaultBound = 60_000_000_000;

    /// <summary>
    /// Y12: the variable of the environment that names the one test a process runs, by the index of the test in the order of the file,
    /// as the runtime reads <c>KURZ_THREADS</c> (assumed: a variable, where Rust's libtest and nextest name a test by its name on the
    /// command line, so that a test's process reads no argument, as a test reads no <c>args</c>, Y5).
    /// </summary>
    public const string Variable = "KURZ_TEST";

    /// <summary>
    /// Y15: the variable of the environment that names the file of the values for the run, which the start that computes them writes, the
    /// one <see cref="Variable"/> names <see cref="ValuesWord"/>, and each test's process reads (proposed: a variable and its name, Y15).
    /// </summary>
    public const string ValuesVariable = "KURZ_VALUES";

    /// <summary>
    /// Y20: the variable of the environment that names the file a test's process writes the texts of its snapshots to, after one of two words
    /// of <see cref="SnapshotsPrefix"/> letters: <c>compare:</c>, the texts that differ, and <c>accept::</c>, every text (proposed: a variable, its name and its form).
    /// </summary>
    public const string SnapshotsVariable = "KURZ_SNAPSHOTS";

    /// <summary>
    /// Y22: the variable of the environment that holds the seed of the run, in digits, which each process the runner starts reads in place of
    /// the build's, so that one build runs under each seed of <c>--seeds</c>; the runner always sets it, so that no other value of the
    /// caller's environment reaches a test (proposed: a variable and its name, Y22).
    /// </summary>
    public const string SeedVariable = "KURZ_SEED";

    /// <summary>
    /// Y22: the variable that holds the choices of a run of <c>--explore</c> or <c>--schedule</c> that differ from the plain run's
    /// (<see cref="ActorOrder.Choices"/>), empty for the plain run; in a process without it the seed draws the order (proposed: a variable and its name, Y22).
    /// </summary>
    public const string ScheduleVariable = "KURZ_SCHEDULE";

    /// <summary>Y22: the variable that names the file such a run writes each choice it makes to (<see cref="ChoicePoint"/>) (proposed: a variable and its name, Y22).</summary>
    public const string ChoicesVariable = "KURZ_CHOICES";

    /// <summary>
    /// Y17: the variable that says what the process of a test's generated inputs does with them, before the path of the run's file
    /// (<see cref="GeneratedInputs"/>); in a process without it, a program run by hand, they run one after the other (assumed: a variable, its name and its form).
    /// </summary>
    public const string InputsVariable = "KURZ_INPUTS";

    /// <summary>The exit code of a process that Windows ended for the console's Ctrl+C, which reaches a test beside this process.</summary>
    internal const int ControlC = unchecked((int)0xC000013A);

    /// <summary>The count of the letters before the path in <see cref="SnapshotsVariable"/>.</summary>
    internal const int SnapshotsPrefix = 8;

    /// <summary>Y15: what <see cref="Variable"/> holds for the start that computes the values for the run and runs no test.</summary>
    public const string ValuesWord = "values";

    /// <summary> Y11, Y12: the seed a test's process starts its generators from: the run's seed, its bits made exclusive-or with the
    /// 64-bit FNV-1a hash of the UTF-8 bytes of the test's name as its value, so that two names that are one value (Y1) draw alike, a
    /// test draws the same under a seed whatever tests stand beside it, and <c>--seed S</c> replays a failed test alone; SplitMix64
    /// then starts the generators from it (assumed: taken at its default, where proptest starts each test's generator from
    /// <c>PROPTEST_RNG_SEED</c> alone).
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
    /// that order. A test with a <c>mock</c> runs in the program of its set, beside <paramref name="executable"/>
    /// (<see cref="Builder.ExecutableOf"/>, Y9). A picked test that writes <c>skip</c> starts no process, and its result is skipped, with its reason (Y18); a test left
    /// out gets no result. <paramref name="file"/> is the file the words of a test's end name and <paramref name="seed"/> the seed of the
    /// run, which a failed test's line names (Y11). An entry that is a sample of documentation is built and run by
    /// <paramref name="samples"/> (Y19), and the texts of a test's snapshots are read by <paramref name="snapshots"/> (Y20). The generated inputs
    /// of a test run as <paramref name="inputs"/> says, <see cref="GeneratedInputs.Plain"/> where it is null (Y17).
    /// </summary>
    public static IReadOnlyList<TestResult> Run(string executable, IReadOnlyList<TestEntry> tests, string file, ulong seed, int jobs, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, Action<int, TestResult> ready, Func<TestEntry, bool>? picks = null, DocSamples? samples = null, Snapshots? snapshots = null, GeneratedInputs? inputs = null) =>
        Run(executable, tests, file, seed, jobs, workingDirectory, environment, ready, picks, samples, snapshots, inputs, null, null, null);

    /// <summary>As above, and where <paramref name="sweep"/> is given, each test under its seeds (Y22), with the values for the run of <paramref name="values"/> for each, and where <paramref name="exploration"/> is, in its orders; the results of these two go to <paramref name="ready"/> alone, and the list is empty.</summary>
    internal static IReadOnlyList<TestResult> Run(string executable, IReadOnlyList<TestEntry> tests, string file, ulong seed, int jobs, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, Action<int, TestResult> ready, Func<TestEntry, bool>? picks, DocSamples? samples, Snapshots? snapshots, GeneratedInputs? inputs, SeedSweep? sweep, SweepValues? values, Exploration? exploration, CoverageRun? coverage = null)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(ready);
        var picked = Enumerable.Range(0, tests.Count).Where(i => picks?.Invoke(tests[i]) ?? true).ToList();
        var built = picked.Where(_ => sweep is not null || exploration is not null).ToDictionary(i => i, i => new Lazy<DocSamples.Built>(() => samples!.Build(tests[i])));
        if (sweep is null && exploration is null)
        {
            return Dispatch(picked.Count, jobs, k => Once(picked[k], seed), (k, result) => ready(picked[k], result));
        }

        try
        {
            IReadOnlyList<TestEntry> those = [.. picked.Select(i => tests[i])];
            exploration?.Run(those, jobs, (k, order) => Once(picked[k], seed, order), Shown);
            sweep?.Run(those, jobs, (k, at) => Once(picked[k], sweep.SeedOf(at)), Shown);
        }
        finally
        {
            picked.ForEach(Left);
        }

        return [];

        void Shown(int k, TestResult result)
        {
            Left(picked[k]);
            ready(picked[k], result);
        }

        void Left(int i)
        {
            if (built[i].IsValueCreated)
            {
                built[i].Value.Dispose();
            }
        }

        TestResult Once(int i, ulong seed, IReadOnlyDictionary<string, string?>? order = null)
        {
            if (Processes.Signalled == Processes.Halted)
            {
                return new TestResult(false, [], string.Empty, string.Empty); // Y23: the run was ended, and nobody reads the rest of it
            }

            if (tests[i].Skip is { } reason)
            {
                return new TestResult(false, [], string.Empty, string.Empty, Skip: reason) { Still = true };
            }

            if (tests[i].Ungenerated is { } type)
            {
                return new TestResult(false, [], string.Empty, string.Empty) { Ungenerated = $"no inputs (`{type}` has no generator)", Inputs = 0, Still = true };
            }

            if (tests[i].Sample is not null)
            {
                return built.TryGetValue(i, out var sample) ? sample.Value.Run(seed, order) : (samples ?? throw new ArgumentNullException(nameof(samples))).Run(tests[i]);
            }

            var start = values?.Of(seed);
            if (start is { Failed: not null })
            {
                return new TestResult(false, [start.Missed, .. Lines(start.Said)], string.Empty, string.Empty);
            }

            return snapshots is null ? One(null) : snapshots.Around(seed, One, order is not null);

            TestResult One(string? kept)
            {
                var variables = new Dictionary<string, string?>(start?.Environment ?? environment, StringComparer.Ordinal) { [Variable] = tests[i].Index, [SnapshotsVariable] = kept, [SeedVariable] = seed.ToString(CultureInfo.InvariantCulture), [ScheduleVariable] = order?[ScheduleVariable], [ChoicesVariable] = order?[ChoicesVariable], [InputsVariable] = null };
                var clock = Stopwatch.StartNew();
                if (!tests[i].Inputs)
                {
                    return Read(Started(null)) with { Ms = clock.ElapsedMilliseconds };
                }

                var result = (inputs ?? GeneratedInputs.Plain).Run(tests[i], Path.GetDirectoryName(executable)!, (asked, at) =>
                {
                    variables[InputsVariable] = asked;
                    return Started(at);
                }, Read) with { Ms = clock.ElapsedMilliseconds };
                return order is null ? result : result with { Still = true, Words = [.. result.Words, "note: `--explore` runs the generated inputs in the plain order alone"] };

                // a wait for a process takes at most int.MaxValue milliseconds, some 24 days, which a longer bound waits
                Processes.BoundedRun Started(Func<long>? at) => coverage is null ? Within(variables, at) : coverage.Around(tests[i].Program, $"the test {Quoted(tests[i].Name)}", variables, v => Within(v, at));

                Processes.BoundedRun Within(IReadOnlyDictionary<string, string?> variables, Func<long>? at) =>
                    Processes.Bounded(Builder.ExecutableOf(executable, tests[i].Program), [], workingDirectory, TimeSpan.FromTicks(Math.Min(tests[i].Bound / 100, int.MaxValue * TimeSpan.TicksPerMillisecond)), variables, whole: true, at: at);

                TestResult Read(Processes.BoundedRun run) => TestRunner.Read(run, tests[i], tests[i].File ?? file, seed);
            }
        }
    }

    /// <summary>Y15: the start that computes <paramref name="values"/> (<see cref="ValuesStart.Of"/>), null where there is none or no test that <paramref name="picks"/> picks runs, each writing <c>skip</c> among them, or each a sample, which reads none (proposed, Y15, Y19).</summary>
    internal static ValuesStart? Computed(string executable, IReadOnlyList<RunValueEntry>? values, IReadOnlyList<TestEntry> tests, Func<TestEntry, bool> picks, string file, ulong seed, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, long bound = DefaultBound) =>
        values is { Count: > 0 } && tests.Any(t => !t.Idle && t.Sample is null && picks(t)) ? ValuesStart.Of(executable, values, file, workingDirectory, new Dictionary<string, string?>(environment, StringComparer.Ordinal) { [SeedVariable] = seed.ToString(CultureInfo.InvariantCulture) }, bound) : null;

    /// <summary> Y3, Y18: runs the tests <paramref name="options"/> picks (<see cref="Run"/>) and writes on <paramref name="output"/>, in the order of the file,
    /// each one's block (<see cref="Block"/>), or its event under <c>--format json</c> (<see cref="Event(TestEntry, TestResult, ulong)"/>), then the counts (<see
    /// cref="Summary"/>) or the summary's event, which names <paramref name="file"/>, the whole milliseconds of the run and the counts' line; each result passes
    /// through <paramref name="shown"/> first where it is given, as the corpus's runner takes a crash's log line off. The exit code: 0 where no test failed and
    /// none was skipped, or <c>--allow-skips</c> is given, else 1 (Y3; §13, assumed, a skip among them).
    /// Where <paramref name="error"/> is given, a failure of the run itself, which ends its schedule, is the command's own: its error on <paramref
    /// name="error"/> in the form the command writes its own failures in, the counts of the tests whose blocks stand, a test it did not reach counted in none of
    /// them, or the summary's event of those counts with the result <c>failed</c>, and the exit code 1 (Y3, Y18; assumed: the words, and the event, the reading
    /// of the build), and so is an output that takes the blocks and not the counts, whose error is the command's for its standard output (<see
    /// cref="Command.Written"/>); where it is null, the failure is thrown, as the corpus's runner reads it. Y15: where the program has <paramref name="values"/>
    /// for the run and a picked test runs, one start of the program computes them first (<see cref="ValuesStart"/>), what it wrote on either stream on <paramref
    /// name="error"/>; where one of them fails, no test runs, its error, with what failed and how to run it again, goes to <paramref name="error"/>, or to
    /// <paramref name="output"/> where that is null, so that a case's words show it, the counts have every test not run, and the exit code is 1 (proposed: the
    /// words, the streams and the counts, Y15). The samples of documentation among <paramref name="tests"/> are built and run by <paramref name="samples"/>
    /// (Y19). After the last test <paramref name="snapshots"/> stores the texts of <c>--accept</c>, its lines on <paramref name="error"/>, or on <paramref
    /// name="output"/> where that is null; a text it could not store makes the exit code 1 (Y20). The report of <paramref name="coverage"/> follows the counts,
    /// and its events stand before the summary's; what it says changes no exit code, and counts that are missing make it 1 (Y26).
    /// </summary>
    public static int Write(string executable, IReadOnlyList<TestEntry> tests, string file, ulong seed, int jobs, string? workingDirectory,
        IReadOnlyDictionary<string, string?> environment, TestOptions options, TextWriter output, Func<TestResult, TestResult>? shown = null,
        TextWriter? error = null, IReadOnlyList<RunValueEntry>? values = null, DocSamples? samples = null, Snapshots? snapshots = null, Action<string>? progress = null, CoverageRun? coverage = null)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        var clock = Stopwatch.StartNew();
        var passed = 0;
        var failed = 0;
        var skipped = 0;
        var reached = 0;
        try
        {
            ValuesStart? Values(IReadOnlyDictionary<string, string?> given) => Computed(executable, values, tests, options.Picks, file, seed, workingDirectory, given);
            using var start = coverage is null || values is not { Count: > 0 } ? Values(environment) : coverage.Around(0, "the values for the run", environment, Values);
            var cut = start?.Failed is null ? 0 : Stopped(); // Y22: the signal ended the process of the values, and none of them is blamed (issue K1368)
            (start?.Failed is null || cut != 0 ? error : error ?? output)?.Write(cut == 0 ? start?.Said : start!.Printed);
            if (start?.Failed is not null)
            {
                if (cut == 0)
                {
                    (error ?? output).Write(start.Notes("no test", options.Again(file), seed));
                }

                var unrun = Summary(tests.Count, 0, 0);
                Command.Write(output, options.Json ? Event("summary", file, "failed", clock.ElapsedMilliseconds, seed, unrun[..^1]) : unrun);
                return cut == 0 ? 1 : 128 + cut;
            }

            var exploration = options.Walks || options.Schedule is not null
                ? new Exploration(options.Walks ? () => new OrderWalk(options.Explore!.Value, options.MaxSchedules) : null, options.Schedule?.Order, seed, options.MaxSchedules, options.Again(file), Path.GetDirectoryName(executable)!, progress)
                : null;
            var sweep = options.Seeds is { } seeds ? new SeedSweep(seeds, seed, options.Again(file), options.Picking, progress) : null;
            using var others = sweep is null || start is null ? null : new SweepValues(s => s == seed ? null : Computed(executable, values, tests, options.Picks, file, s, workingDirectory, environment));
            Run(executable, tests, file, seed, jobs, workingDirectory, start?.Environment ?? environment, (i, result) =>
            {
                var seen = Repeated(shown is null ? result : shown(result), tests[i].Name, seed, options, file);
                options.Affected?.Ended(tests[i], seen);
                Command.Write(output, options.Json ? Event(tests[i], seen, seed) : Block(tests[i], seen, seed));
                reached++;
                skipped += seen.Skip is null ? 0 : 1;
                passed += seen.Passed ? 1 : 0;
                failed += seen.Failed ? 1 : 0;
            }, options.Picks, samples, snapshots, new GeneratedInputs(options.Inputs) { Fuzz = options.Fuzz, Told = progress is null ? null : Told }, sweep, others, exploration, coverage);
        }
        catch (Exception e) when (error is not null)
        {
            error.Write($"error: the run of the tests ended before its last test\n  note: {e.Message.Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: the counts are those of the tests run before it\n");
            var counted = Summary(reached, passed, failed);
            try
            {
                Command.Write(output, options.Json ? Event("summary", file, "failed", clock.ElapsedMilliseconds, seed, counted[..^1]) : counted);
            }
            catch (IOException)
            {
                // the output that took no block takes no counts either, and the error is written
            }

            return 1;
        }

        var (said, written, unstored) = snapshots?.Store() ?? (string.Empty, 0, false);
        (error ?? output).Write(said + (options.Accept ? Snapshots.Counted(written, seed) : string.Empty));
        var covered = coverage?.Report();
        (error ?? output).Write(covered?.Error);
        var code = Stopped() is not 0 and var signal ? 128 + signal : failed == 0 && !unstored && covered is not { Failed: true } && (skipped == 0 || options.AllowSkips) ? 0 : 1;
        var summary = Summary(tests.Count, passed, failed);
        var counts = options.Json ? covered?.Events + Event("summary", file, code == 0 ? "passed" : "failed", clock.ElapsedMilliseconds, seed, summary[..^1]) : summary + covered?.Text;
        if (error is null)
        {
            Command.Write(output, counts);
            return code;
        }

        return Command.Written(output, error, counts, "; the run of the tests had ended") ? code : 1; // true of a run that skipped a test or left one out too (Y18)

        // Y22: the number of the signal that ends this run with its counts, 0 before one and in a run that holds none off
        int Stopped() => options.Seeds is not null || options.Walks ? Processes.Signalled : 0;

        void Told(TestEntry test, long seconds, long ran) =>
            progress!(string.Create(CultureInfo.InvariantCulture, $"test {Quoted(test.Name)}: {ran} {(ran == 1 ? "input" : "inputs")} in {seconds} s\n"));
    }

    /// <summary> Y18: the line that ends a run whose <c>--filter</c> or tags leave every test of the file out, or one of whose tags no
    /// test of the file carries, naming what the command line gave, with its line feed: <c>error: no test matches the filter (part)</c>,
    /// <c>error: no test matches the tags (--only a --exclude b)</c>, the tags of <c>--only</c> first, each in the order given, or
    /// <c>error: no test matches the filter (part) and the tags (...)</c> where both are given; null where the run picks a test and every
    /// tag given is a test's, and where neither is given (§13, assumed: the
    /// words of both and of the tags, the reading of the build).
    /// </summary>
    public static string? Unmatched(IReadOnlyList<TestEntry> tests, TestOptions options)
    {
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(options);
        var given = options.Only.Concat(options.Exclude).ToList();
        if (options.Schedule is { } one && !tests.Any(options.Picks))
        {
            return $"error: schedule ({one.Order.Text(one.Name)})\n  note: no test this run picks has the name the text stands for\n  help: a text of `--schedule` names its test by the first eight digits, so a renamed test has another\n";
        }

        if (options.Fuzz is not null)
        {
            // the filter and the tags first, whatever a test takes (Y26)
            return Unmatched(tests, options with { Fuzz = null }) ?? (tests.Any(t => t.Inputs && options.Picks(t)) ? null
                : "error: no test to fuzz\n  note: --fuzz makes the inputs of a `test` with parameters, and this run picks none whose types it can make\n");
        }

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
            return new TestResult(false, [$"call-timeout \"timed out after {DurationText(test.Bound)}\" at {file}:{test.Line.ToString(CultureInfo.InvariantCulture)}"], output, run.Error) { Late = true };
        }

        return (passed, run.Code) switch
        {
            (true, 0) => new TestResult(true, [], output, run.Error + run.Note),
            (false, 1) => new TestResult(false, words, output, run.Error + run.Note),
            _ => new TestResult(false, [string.Create(CultureInfo.InvariantCulture, $"callee-crashed \"the test's process ended with exit code {run.Code}\" at {file}:{test.Line}")], output, run.Error + run.Note) { Unread = !run.Started || run.Code == ControlC || run.Code == 1 && ValuesStart.Refused(run.Error) },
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

    /// <summary> Y3: the block of a test: its result line, <c>test "name" ... ok</c> or <c>test "name" ... FAILED (seed N)</c>, and under it the words of a failed test,
    /// then each line its process wrote on standard output and then on standard error, each indented by four spaces as the words are, an empty line left empty (Y12;
    /// assumed: the order, the indent and both streams under every test's line, as <c>go test</c> writes a test's log indented under its result). Y18: a skipped test's
    /// block is its line alone, <c>test "name" ... skipped (reason)</c> (§13, assumed). Y17: so is that of a test that runs its rows
    /// alone, <c>test "total" ... no inputs (`Cart` has no generator)</c>, after those of its rows.
    /// </summary>
    public static string Block(TestEntry test, TestResult result, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(result);
        if (result.Skip is { } reason)
        {
            return $"test {test.Written} ... skipped ({reason})\n";
        }

        if (result.Ungenerated is { } none)
        {
            return $"test {test.Written} ... {none}\n";
        }

        var text = new StringBuilder(result.Passed
            ? string.Create(CultureInfo.InvariantCulture, $"test {test.Written} ... ok{Counted(result)}\n")
            : string.Create(CultureInfo.InvariantCulture, $"test {test.Written} ... FAILED (seed {result.Seed ?? seed})\n"));
        foreach (var line in Under(result))
        {
            text.Append(line.Length == 0 ? "\n" : "    " + line + "\n");
        }

        return text.ToString();
    }

    /// <summary>Y17: the result of generated inputs that failed, with the command that runs them again, that of the test named <paramref name="name"/> of <paramref name="path"/>, after its words; a sweep of seeds (Y22) names the command of the seed that failed itself.</summary>
    internal static TestResult Repeated(TestResult result, string name, ulong seed, TestOptions options, string path)
    {
        if (result.Input is null || options.Seeds is not null)
        {
            return result;
        }

        if (options.Fuzz is { Written: var time })
        {
            time = time.Contains(' ', StringComparison.Ordinal) ? $"\"{time}\"" : time;
            return result with { Words = [.. result.Words, string.Create(CultureInfo.InvariantCulture, $"help: `kurz test --fuzz {time} --seed {seed} {SeedSweep.Picked(name, options.Picking)}{options.Again(path)}` searches again with this seed")] };
        }

        var orders = options.Explore is { } most ? most == Exploration.Preemptions ? "--explore " : string.Create(CultureInfo.InvariantCulture, $"--explore {most} ") : string.Empty;
        return result with { Words = [.. result.Words, string.Create(CultureInfo.InvariantCulture, $"help: `kurz test {orders}--seed {seed} {SeedSweep.Picked(name, options.Picking)}{options.Again(path)}` repeats this run")] };
    }

    /// <summary>What a passed test ran on, in parentheses: the seeds or the orders of Y22, and the generated inputs of Y17, those of each seed; nothing for one run.</summary>
    private static string Counted(TestResult result)
    {
        var runs = result.Runs is { } count ? Count(count, result.Explored ? "schedule" : "seed") : null;
        var inputs = result.Inputs is { } made ? Count(made, "input") + (result.Reached is { } reached ? string.Create(CultureInfo.InvariantCulture, $", {reached} reached new code") : string.Empty) : null;
        return (runs, inputs) switch
        {
            (null, null) => string.Empty,
            (not null, not null) => $" ({runs} of {inputs})",
            _ => $" ({runs ?? inputs})",
        };

        static string Count(long count, string of) => string.Create(CultureInfo.InvariantCulture, $"{count} {of}{(count == 1 ? string.Empty : "s")}");
    }

    /// <summary>Y3: the lines under a test's result line, unindented: the words of its failure, then its standard output, then its standard error.</summary>
    private static IEnumerable<string> Under(TestResult result) => result.Words.Concat(Lines(result.Output)).Concat(Lines(result.Error));

    /// <summary>
    /// Y3: the counts after the last block, <c>3 tests: 1 passed, 0 failed, 2 not run</c>, <c>test</c> in place of <c>tests</c> for one,
    /// each count written, a zero among them; <paramref name="count"/> is every test of the file, each row one and the generated inputs of a
    /// test with parameters one (Y17), and those neither passed nor failed, left
    /// out or skipped (Y18) or without inputs (Y17), are not run.
    /// </summary>
    public static string Summary(int count, int passed, int failed) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? "test" : "tests")}: {passed} passed, {failed} failed, {count - passed - failed} not run\n");

    /// <summary> Y18: the event of a test under <c>--format json</c>: the type <c>test</c>, the value of its name, the result <c>passed</c>,
    /// <c>failed</c> or <c>skipped</c>, the whole milliseconds its process took, 0 for a skipped test, the run's seed as a string, and as its output the
    /// lines its block writes under its line, unindented, each ended by a line feed, or a skipped test's reason (§13; assumed: the name's value, the
    /// output's lines, a passed test's among them, the run's seed on every event and the milliseconds cut to a whole number, the reading of the build,
    /// among the defaults). The name of a row is the value of the test's name, a space and the row as written (proposed, Y17). The event of generated
    /// inputs ends with their count, or the number of the one that failed, and that one as a row (assumed, Y17); a test that runs its rows alone has the
    /// result <c>skipped</c>, the words of its line as its output and the count 0 (assumed, Y17).
    /// </summary>
    public static string Event(TestEntry test, TestResult result, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(result);
        return Event("test", test.Row is { } row ? $"{test.Name} {row}" : test.Name, result.Failed ? "failed" : result.Passed ? "passed" : "skipped", result.Ms, result.Seed ?? seed,
            result.Skip ?? result.Ungenerated ?? string.Concat(Under(result).Select(l => l + "\n")), result.Runs, result.Schedule, result.Inputs, result.Input);
    }

    /// <summary> Y18: an event of <c>--format json</c>, one object on a line of its own, with the six fields in this order, written by System.Text.Json's <see cref="Utf8JsonWriter"/>, each string through <see
    /// cref="Quoted"/>, since the writer's encoders escape more than the control characters, a character outside the BMP and U+2028 among it (§13, assumed: the six fields and their values as issue K833 gives them,
    /// and the escapes of <see cref="Quoted"/>, the reading of the build, which the fix of the bullet on the escapes of Y18's events, names). The seed is a string
    /// of its decimal digits, <c>"seed":"7"</c>, since RFC 8259 (section 6) names integers beyond 2^53 as not interoperable, JavaScript's <c>JSON.parse</c> rounds such a seed, and a seed is given back to
    /// <c>--seed</c> (assumed: the default of pull request K859, in its description, for RFC 8259 section 6).
    /// </summary>
    internal static string Event(string type, string name, string result, long ms, ulong seed, string output, int? runs = null, string? schedule = null, long? inputs = null, string? input = null)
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
            if (runs is { } count)
            {
                json.WriteNumber("runs", count);
            }

            if (schedule is not null)
            {
                json.WritePropertyName("schedule");
                json.WriteRawValue(Quoted(schedule));
            }

            if (inputs is { } made)
            {
                json.WriteNumber("inputs", made);
            }

            if (input is not null)
            {
                json.WritePropertyName("input");
                json.WriteRawValue(Quoted(input));
            }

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
    /// left out and a space between two units, <c>1min</c> for 60 s and <c>1min 30s</c> for 90 s.
    /// </summary>
    internal static string DurationText(long nanoseconds)
    {
        var text = new StringBuilder();
        var left = nanoseconds;
        foreach (var (unit, size) in Units)
        {
            if (left / size is var count and > 0)
            {
                text.Append(text.Length == 0 ? "" : " ").Append(count.ToString(CultureInfo.InvariantCulture)).Append(unit);
                left -= count * size;
            }
        }

        return text.Length == 0 ? "0ms" : text.ToString();
    }

    /// <summary>The nanoseconds of the unit <paramref name="name"/> of a duration, null for no unit.</summary>
    internal static long? UnitOf(string name) => Units.FirstOrDefault(u => u.Unit == name) is { Size: > 0 and var size } ? size : null;

    private static readonly (string Unit, long Size)[] Units =
    [
        ("days", 86_400_000_000_000), ("h", 3_600_000_000_000), ("min", 60_000_000_000), ("s", 1_000_000_000), ("ms", 1_000_000), ("us", 1_000), ("ns", 1),
    ];
}
