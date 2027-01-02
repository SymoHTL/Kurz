using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.ExceptionServices;

namespace Kurz.Compiler.Build;

/// <summary>
/// The runs of <c>kurz test --seeds N</c> (chapter 20, Y22): each picked test under the N seeds from the run's on, a process for each, up to
/// its first failing seed. <paramref name="again"/> is what the command line named after the options of its build, and
/// <paramref name="progress"/> takes a line about a long sweep, null where nobody reads one.
/// </summary>
internal sealed class SeedSweep(int seeds, ulong first, string again, string picking, Action<string>? progress = null)
{
    /// <summary>The time between two lines of progress.</summary>
    internal static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);

    private sealed class Test
    {
        public int Next; // the first seed no thread took
        public int Limit; // the seeds before it run
        public int Running;
        public int Ended;
        public int Failed = -1; // the lowest seed that failed
        public long Ms;
        public TestResult? Kept; // the lowest failing seed's, else the first seed's
    }

    /// <summary>How many seeds a test runs under.</summary>
    public int Seeds => seeds;

    /// <summary>The seed of the run <paramref name="k"/>, past the greatest <c>ulong</c> from 0 on.</summary>
    public ulong SeedOf(int k) => unchecked(first + (ulong)k);

    /// <summary>
    /// Runs the <paramref name="tests"/> by <paramref name="run"/>, which takes a test's index and its seed's, at most
    /// <paramref name="jobs"/> at a time, the seeds of one test beside one another, and hands each test's result to
    /// <paramref name="ready"/> in the order of the tests: the one of its lowest failing seed, whatever order the processes end in, so that
    /// what a run writes does not hang on its jobs, or that of its first seed. A test left unfinished by a signal
    /// (<see cref="Processes.Signalled"/>) gets none.
    /// </summary>
    public void Run(IReadOnlyList<TestEntry> tests, int jobs, Func<int, int, TestResult> run, Action<int, TestResult> ready)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(jobs, 1);
        var states = tests.Select(_ => new Test { Limit = seeds }).ToArray();
        var gate = new object();
        var taking = 0;
        var shown = 0;
        ExceptionDispatchInfo? failed = null;
        var working = (int)Math.Min(jobs, (long)tests.Count * seeds);
        var threads = Enumerable.Range(0, working).Select(_ => new Thread(() =>
        {
            while (Taken() is var (test, k))
            {
                try
                {
                    var result = run(test, k);
                    lock (gate)
                    {
                        Ended(states[test], k, result);
                    }
                }
                catch (Exception e)
                {
                    Interlocked.CompareExchange(ref failed, ExceptionDispatchInfo.Capture(e), null);
                }
            }
        })
        { IsBackground = true }).ToList();
        using (progress is null ? null : new Timer(_ => Told(), null, Pause, Pause))
        {
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
        }

        failed?.Throw();

        (int Test, int Seed)? Taken()
        {
            lock (gate)
            {
                while (taking < states.Length && states[taking].Next >= states[taking].Limit)
                {
                    taking++; // a limit only falls
                }

                if (taking == states.Length || Processes.Signalled != 0 || Volatile.Read(ref failed) is not null)
                {
                    return null;
                }

                states[taking].Running++;
                return (taking, states[taking].Next++);
            }
        }

        void Ended(Test test, int k, TestResult result)
        {
            if (Processes.Signalled != 0)
            {
                return; // the signal may have ended the process, so that the test stays unfinished
            }

            test.Running--;
            test.Ended++;
            test.Ms += result.Ms;
            if (!result.Passed && (test.Failed < 0 || k < test.Failed))
            {
                (test.Failed, test.Kept, test.Limit) = (k, result, Math.Min(test.Limit, k));
            }
            else if (k == 0 && test.Kept is null)
            {
                test.Kept = result;
            }

            if (result.Still)
            {
                test.Limit = Math.Min(test.Limit, 1); // no process ran, and none does under another seed
            }

            while (shown < states.Length && states[shown] is { Running: 0, Kept: { } kept } done && done.Next >= done.Limit)
            {
                ready(shown, Shown(tests[shown], kept, done));
                shown++;
            }
        }

        void Told()
        {
            lock (gate)
            {
                if (shown < states.Length && states[shown].Ended > 0)
                {
                    progress!(string.Create(CultureInfo.InvariantCulture, $"test {tests[shown].Written}: {states[shown].Ended} of {seeds} seeds\n"));
                }
            }
        }
    }

    /// <summary>A test's result: the seed and the count of the seeds up to it, and under a failure the command that repeats that run alone.</summary>
    private TestResult Shown(TestEntry test, TestResult result, Test done)
    {
        if (result.Skip is not null || result.Still)
        {
            return result;
        }

        var seed = SeedOf(Math.Max(done.Failed, 0));
        return result with
        {
            Seed = seed,
            Runs = result.Passed ? seeds : done.Failed + 1,
            Ms = done.Ms,
            Words = result.Passed ? result.Words : [.. result.Words, string.Create(CultureInfo.InvariantCulture, $"help: `kurz test --seed {seed} {Picked(test.Name, picking)}{again}` repeats this run")],
        };
    }

    /// <summary>
    /// The options that pick the test in the command that repeats its run: <c>--filter</c> with its name between quotes, which picks each
    /// test whose name holds it, or, for a name with a character a shell reads between quotes, those this run was given.
    /// </summary>
    internal static string Picked(string name, string picking) => name.Any(c => "\"$`\\!%".Contains(c, StringComparison.Ordinal) || char.IsControl(c)) ? picking : $"--filter \"{name}\" ";
}

/// <summary>
/// The values for the run (Y15) of each seed of a sweep (Y22), computed once for each seed by the first test that runs under it, so that
/// <c>--seed</c> repeats a failing run with the values it had; <paramref name="start"/> computes those of a seed.
/// </summary>
internal sealed class SweepValues(Func<ulong, ValuesStart?> start) : IDisposable
{
    private readonly ConcurrentDictionary<ulong, Lazy<ValuesStart?>> starts = new();

    public ValuesStart? Of(ulong seed) => starts.GetOrAdd(seed, s => new Lazy<ValuesStart?>(() => start(s))).Value;

    public void Dispose()
    {
        foreach (var made in starts.Values.Where(s => s.IsValueCreated))
        {
            made.Value?.Dispose();
        }
    }
}
