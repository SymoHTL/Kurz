using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>What <c>kurz test --mutate</c> reads of the command: the build of the program with a change made, and the samples of its documentation with it.</summary>
internal sealed record MutationBuild(Func<Mutant, Compilation> Compile, Action<EmittedProgram, string, string> Build, Func<Mutant?, string, DocSamples>? Samples);

/// <summary> The run of <c>kurz test --mutate</c> (chapter 20, Y21). The program runs its picked tests with no change first, in a copy of
/// the command's folder, and a run that would end with 1 ends the command before any change. Then each thread of <c>--jobs</c> takes one
/// change at a time: the checker reads it, clang builds it where the checker takes it, and its tests run one after another in the thread's
/// copy up to the first that fails, each for at most five times its time with no change, at least 20 s, and never more than its own bound;
/// the samples of documentation run where every <c>test</c> block passed.
/// </summary>
internal static class MutationRun
{
    /// <summary>The least time a test of a changed program has.</summary>
    private const long Least = 20_000_000_000;

    private enum End
    {
        Caught,
        Late, // caught by the bound of time
        Survived,
        Refused,
        Broken, // a failure that is not the tests'
        NotRun, // a signal ended the run
    }

    private sealed record Outcome(End End, string Words, long Ms);

    /// <summary>The time in nanoseconds a test with the bound <paramref name="bound"/>, which took <paramref name="ms"/> with no change, has against a change: five times that, at least 20 s, never more than its own bound.</summary>
    internal static long Within(long bound, long ms) => Math.Min(bound, Math.Max(Least, 5_000_000 * ms));

    /// <summary>
    /// Runs the changes of <paramref name="source"/> and writes a line for each on <paramref name="output"/>, or its event under
    /// <c>--format json</c>, in the order of the source, then the counts. <paramref name="again"/> is the rest of the command
    /// that repeats the run: the options that pick the tests, those of the build, and the path.
    /// </summary>
    /// <returns>0 where every change that ran was caught, one ran and none failed to run; 128 and a signal's number where one ended the run; else 1.</returns>
    public static int Write(SourceText source, IReadOnlyList<TestEntry> tests, IReadOnlyList<RunValueEntry>? values, IReadOnlyList<SnapshotEntry> stored, MutationBuild build, string executable, string folder, string place, string places,
        ulong seed, int jobs, TestOptions options, string again, TextWriter output, TextWriter error)
    {
        var clock = Stopwatch.StartNew();
        var mutants = Mutants.Of(Parser.Parse(source, new DiagnosticBag()), source);
        if (mutants.Count == 0)
        {
            error.Write($"error: nothing to mutate in {source.Name}\n  note: a run that checked nothing is no pass (Y4, Y21)\n");
            return 1;
        }

        var picked = tests.Where(options.Picks).ToList();
        if (picked.All(t => t.Idle))
        {
            error.Write("error: every picked test is skipped, so no mutant ran\n");
            return 1;
        }

        var counts = new int[Enum.GetValues<End>().Length];
        var working = Math.Min(jobs, mutants.Count);
        FolderCopy copies;
        try
        {
            copies = FolderCopy.Of(folder, place, places);
            for (var job = 0; job < working; job++)
            {
                _ = copies.Fresh(job); // each before the first test, so that a full disk ends the command and no mutant
            }
        }
        catch (OperationCanceledException)
        {
            return Stopped();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.Write($"error: the folder cannot be copied for --mutate\n  note: {e.Message}\n  help: each of the {working} jobs runs in a copy of {folder}, and one copy more is kept in {places}; free space there, run the command in a smaller folder, or give a lower --jobs\n");
            return 1;
        }

        foreach (var link in copies.Out)
        {
            error.Write($"note: the link {link} leads out of the folder, and no copy holds it\n");
        }

        var (valuesMs, testsMs) = (0L, 0L);
        var times = new ConcurrentDictionary<TestEntry, long>(ReferenceEqualityComparer.Instance);
        try
        {
            if (!Unchanged(copies.Fresh(0)))
            {
                return 1;
            }
        }
        catch (OperationCanceledException)
        {
            return Stopped();
        }

        var free = new ConcurrentBag<int>(Enumerable.Range(0, working));
        error.Write(string.Create(CultureInfo.InvariantCulture, $"{mutants.Count} {(mutants.Count == 1 ? "mutant" : "mutants")}; the tests took {testsMs} ms with no change\n"));
        error.Flush();
        try
        {
            _ = TestRunner.Dispatch(mutants.Count, jobs, i =>
            {
                var own = Stopwatch.StartNew();
                if (Processes.Signalled != 0 || !free.TryTake(out var job))
                {
                    return new Outcome(End.NotRun, string.Empty, 0);
                }

                try
                {
                    var (end, words) = One(mutants[i], i, job);
                    return Processes.Signalled != 0 ? new Outcome(End.NotRun, string.Empty, 0) : new Outcome(end, words, own.ElapsedMilliseconds); // a test the signal ended caught nothing
                }
                finally
                {
                    free.Add(job);
                }
            }, (i, outcome) => Show(mutants[i], outcome));
        }
        catch (IOException e) // the output refused a line, and it takes no counts either
        {
            error.Write($"error: the run of the mutants ended before its last mutant\n  note: {e.Message}\n  help: check where standard output is sent\n");
            return 1;
        }

        return Counted();

        // a signal before the first mutant: the counts say that none ran
        int Stopped()
        {
            foreach (var mutant in mutants)
            {
                Show(mutant, new Outcome(End.NotRun, string.Empty, 0));
            }

            return Counted();
        }

        int Counted()
        {
            var survived = counts[(int)End.Survived];
            var ran = counts[(int)End.Caught] + counts[(int)End.Late] + survived;
            if (Processes.Signalled == 0 && ran + counts[(int)End.Broken] == 0)
            {
                error.Write($"error: no mutant ran in {source.Name}, the checker refused all {counts[(int)End.Refused]}\n");
            }

            if (survived > 0)
            {
                var able = tests.Count(t => t.Ungenerated is null); // inputs that no option makes catch nothing (Y17)
                if (able - picked.Count(t => !t.Idle) is > 0 and var left)
                {
                    error.Write(string.Create(CultureInfo.InvariantCulture, $"note: {left} of the {able} tests did not run, and one of them may catch a mutant that survived\n"));
                }

                error.Write(string.Create(CultureInfo.InvariantCulture, $"help: `kurz test --mutate --seed {seed} {again}` repeats this run\n"));
            }

            var code = Processes.Signalled is not 0 and var signal ? 128 + signal : survived > 0 || counts[(int)End.Broken] > 0 || ran == 0 ? 1 : 0;
            var line = string.Create(CultureInfo.InvariantCulture, $"{mutants.Count} {(mutants.Count == 1 ? "mutant" : "mutants")}: {counts[(int)End.Caught] + counts[(int)End.Late]} caught{(counts[(int)End.Late] > 0 ? $" ({counts[(int)End.Late]} by the bound of time)" : string.Empty)}, {survived} survived, {counts[(int)End.Refused]} refused, {counts[(int)End.Broken]} failed to run, {counts[(int)End.NotRun]} not run (seed {seed})");
            var said = options.Json ? TestRunner.Event("summary", source.Name, code == 0 ? "passed" : "failed", clock.ElapsedMilliseconds, seed, line) : line + "\n";
            return Command.Written(output, error, said, "; the run of the mutants had ended") || code != 0 ? code : 1;
        }

        // the picked tests with no change, each one's time kept; their blocks are written where one fails
        bool Unchanged(string copy)
        {
            var said = new StringBuilder();
            var own = Stopwatch.StartNew();
            using var start = TestRunner.Computed(executable, values, tests, options.Picks, source.Name, seed, copy, new Dictionary<string, string?>());
            valuesMs = own.ElapsedMilliseconds;
            FolderCopy.Go();
            if (start?.Failed is not null)
            {
                error.Write($"error: a value for the run fails with no change made, so no mutant ran\n{start.Said}");
                return false;
            }

            var (failed, skipped) = (false, false);
            var snapshots = new Snapshots(source, stored, false, null, place);
            _ = TestRunner.Run(executable, tests, source.Name, seed, jobs, copy, start?.Environment ?? new Dictionary<string, string?>(), (i, result) =>
            {
                FolderCopy.Go(); // a test the signal ended failed nothing, and none starts after it
                times[tests[i]] = result.Ms;
                if (result.Failed || (result.Skip is not null && !options.AllowSkips))
                {
                    (failed, skipped) = (failed || result.Failed, skipped || result.Skip is not null);
                    said.Append(TestRunner.Block(tests[i], result, seed));
                }
            }, options.Picks, build.Samples?.Invoke(null, copy), snapshots, new GeneratedInputs(options.Inputs, Smaller: false));
            testsMs = own.ElapsedMilliseconds;
            if (failed)
            {
                error.Write($"error: a test fails with no change made, so no mutant ran\n{said}");
            }
            else if (skipped)
            {
                error.Write($"error: a picked test is skipped, so no mutant ran\n{said}  help: --allow-skips runs the mutants against the other tests\n");
            }

            return !failed && !skipped;
        }

        (End End, string Words) One(Mutant mutant, int number, int job)
        {
            var directory = Path.Combine(place, string.Create(CultureInfo.InvariantCulture, $"mutant-{number}"));
            try
            {
                var compilation = build.Compile(mutant);
                if (compilation.Diagnostics.Sorted.FirstOrDefault(d => d.Kind != DiagnosticKind.Warning) is { } refused)
                {
                    return (End.Refused, refused.At(source));
                }

                Directory.CreateDirectory(directory);
                var made = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
                if (compilation.Program is { } program)
                {
                    build.Build(program, directory, made);
                }
                else if (!compilation.NoTest) // a program whose tests are all samples
                {
                    return (End.Broken, "the compiler gave no program and no reason");
                }

                var copy = copies.Fresh(job);
                using var start = TestRunner.Computed(made, values, tests, options.Picks, source.Name, seed, copy, new Dictionary<string, string?>(), Within(TestRunner.DefaultBound, valuesMs));
                if (start?.Failed is { } value)
                {
                    return start.Unread ? (End.Broken, start.Said) : (start.Late ? End.Late : End.Caught, $"the value for the run `{value}`");
                }

                var snapshots = new Snapshots(source, compilation.Program?.Snapshots ?? [], false, null, place);
                string? refusal = null; // of a sample
                foreach (var test in picked.Where(t => !t.Idle).OrderBy(t => t.Sample is null ? 0 : 1)) // stable: the samples after every test
                {
                    var result = TestRunner.Run(made, [test with { Bound = Within(test.Bound, times[test]) }], source.Name, seed, 1, copy, start?.Environment ?? new Dictionary<string, string?>(), (_, _) => { },
                        samples: test.Sample is null ? null : build.Samples!(mutant, copy), snapshots: snapshots, inputs: new GeneratedInputs(options.Inputs, Smaller: false, Shown: false))[0];
                    if (result.Unread)
                    {
                        return (End.Broken, string.Join("; ", result.Words) + result.Error);
                    }

                    if (result.Refused)
                    {
                        refusal ??= $"in the sample of test {test.Written}: " + result.Words[1].Trim(); // no check of it ran, and a sample after it may catch the change
                    }
                    else if (!result.Passed)
                    {
                        return (result.Late ? End.Late : End.Caught, $"test {test.Written}");
                    }

                    if (Processes.Signalled != 0)
                    {
                        break;
                    }
                }

                return refusal is null ? (End.Survived, string.Empty) : (End.Refused, refusal);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException or ToolchainException or Win32Exception or InvalidOperationException)
            {
                return (End.Broken, e.Message);
            }
            finally
            {
                CaseRunner.Removed(directory);
            }
        }

        void Show(Mutant mutant, Outcome outcome)
        {
            counts[(int)outcome.End]++;
            if (outcome.End == End.NotRun && !options.Json)
            {
                return; // the counts say how many
            }

            var from = source.Text.LastIndexOf('\n', Math.Max(mutant.Offset - 1, 0)) is >= 0 and var feed && mutant.Offset > 0 ? feed + 1 : 0;
            var to = source.Text.IndexOf('\n', mutant.Offset) is >= 0 and var next ? next : source.Text.Length;
            var (file, line) = source.Place(source.Text.AsSpan(0, mutant.Offset).Count('\n') + 1);
            var name = string.Create(CultureInfo.InvariantCulture, $"{file}:{line}:{mutant.Offset - from + 1}");
            var written = source.Text[from..to].Trim();
            var (result, text) = outcome.End switch
            {
                End.Caught => ("caught", $"mutant {name} caught by {outcome.Words}: {mutant.Words}\n"),
                End.Late => ("caught", $"mutant {name} caught by the bound of time of {outcome.Words}: {mutant.Words}\n"),
                End.Survived => ("survived", $"mutant {name} survived: {mutant.Words}\n    {(written.Length > 160 ? written[..160] + " ..." : written)}\n    no test failed\n"),
                End.Refused => ("refused", $"mutant {name} refused: {mutant.Words}\n    {outcome.Words}\n"),
                End.Broken => ("failed to run", $"mutant {name} failed to run: {mutant.Words}\n    {outcome.Words.TrimEnd('\n').Replace("\n", "\n    ", StringComparison.Ordinal)}\n"),
                _ => ("not run", string.Empty),
            };
            Command.Write(output, options.Json ? TestRunner.Event("mutant", $"{name}: {mutant.Words}", result, outcome.Ms, seed, text) : text);
        }
    }
}
