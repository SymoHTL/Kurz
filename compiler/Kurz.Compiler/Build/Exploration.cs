using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.ExceptionServices;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y22: a choice a run made: how many could go on, a sender that would go on among them, whether another than the first takes the turn from
/// such a sender, and a hash of the numbers of those actors in the order of the choices, by which a run that has others is told.
/// </summary>
internal readonly record struct ChoicePoint(long Ready, bool Preempts, ulong Who = 0)
{
    /// <summary>The bytes of a choice: the count times 2 and whether it preempts, then the hash.</summary>
    private const int Size = 16;

    /// <summary>The choices of the file a process wrote (the runtime's <c>Chosen</c>), 16 bytes each; a last one cut short, of a process that ended in its write, is none.</summary>
    public static IReadOnlyList<ChoicePoint> Read(ReadOnlySpan<byte> bytes)
    {
        var read = new ChoicePoint[bytes.Length / Size];
        for (var i = 0; i < read.Length; i++)
        {
            var word = BinaryPrimitives.ReadInt64LittleEndian(bytes[(i * Size)..]);
            read[i] = new ChoicePoint(word / 2, word % 2 != 0, BinaryPrimitives.ReadUInt64LittleEndian(bytes[((i * Size) + 8)..]));
        }

        return read;
    }
}

/// <summary>
/// Y22: an order of a test's actors, named by the choices that differ from the plain run's, each its number in the run, from 1 on, and the
/// index it takes, so that the plain run, which takes 0 at each, is the empty list; <paramref name="Preemptions"/> counts those that take
/// the turn from a sender that could go on.
/// </summary>
internal sealed record ActorOrder(IReadOnlyList<(long Choice, long Index)> Differs, int Preemptions = 0)
{
    /// <summary>The plain run: first in, first out, and each sender goes on.</summary>
    public static ActorOrder Plain { get; } = new([]);

    /// <summary>What the process of the run reads (<see cref="TestRunner.ScheduleVariable"/>), <c>4.1-9.2</c>, empty for the plain run.</summary>
    public string Choices => string.Join('-', Differs.Select(d => string.Create(CultureInfo.InvariantCulture, $"{d.Choice}.{d.Index}")));

    /// <summary>The text <c>--schedule</c> takes: the first half of the hash of the test's name, and the choices.</summary>
    public string Text(TestEntry test) => Text(NameOf(test));

    /// <summary>As above, for the digits <paramref name="name"/> of a test.</summary>
    public string Text(string name) => name + (Differs.Count == 0 ? string.Empty : "-" + Choices);

    /// <summary>The eight digits a text of <c>--schedule</c> names its test by, a row's of its own.</summary>
    public static string NameOf(TestEntry test) =>
        (TestRunner.SeedOf(0, test.Row is { } row ? $"{test.Name} {row}" : test.Name) >> 32).ToString("x8", CultureInfo.InvariantCulture);

    /// <summary>The digits of the test and the order that <paramref name="text"/> names, null where it is no such text.</summary>
    public static (string Name, ActorOrder Order)? Parse(string text)
    {
        var parts = text.Split('-');
        if (parts[0].Length != 8 || !parts[0].All(char.IsAsciiHexDigitLower))
        {
            return null;
        }

        var differs = new List<(long Choice, long Index)>();
        foreach (var part in parts.Skip(1))
        {
            var words = part.Split('.');
            if (words.Length != 2 || !Number(words[0], out var choice) || !Number(words[1], out var index) || (differs.Count > 0 && choice <= differs[^1].Choice))
            {
                return null;
            }

            differs.Add((choice, index));
        }

        return (parts[0], new ActorOrder(differs));

        // the runtime reads 18 digits at most
        static bool Number(string digits, out long value) =>
            long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0 && digits.Length <= 18;
    }

    /// <summary>Why a run that made <paramref name="met"/> is not this order, null where it is: a choice it never came to, or one with fewer actors.</summary>
    public string? Misfit(IReadOnlyList<ChoicePoint> met)
    {
        foreach (var (choice, index) in Differs)
        {
            if (choice > met.Count)
            {
                return string.Create(CultureInfo.InvariantCulture, $"it names choice {choice}, and this run made {met.Count}");
            }

            if (index >= met[(int)choice - 1].Ready)
            {
                return string.Create(CultureInfo.InvariantCulture, $"at choice {choice} it takes {index}, and this run had 0 to {met[(int)choice - 1].Ready - 1}");
            }
        }

        return null;
    }
}

/// <summary>
/// The orders of one test's actors that <c>kurz test --explore</c> runs (chapter 20, Y22), each once: an order's followers differ from it at
/// one choice more, after its last. Those with fewer preemptions come first, as CHESS's iterative context bounding takes them, and those of
/// one count in the order they were found, so that the first that fails has the fewest. Runs go beside one another, and their results are
/// taken in the order they were given out, so that what the walk finds does not hang on how many run at once.
/// </summary>
internal sealed class OrderWalk
{
    private sealed record Given(ActorOrder Order, IReadOnlyList<ChoicePoint> Before)
    {
        public TestResult? Result { get; set; }

        public IReadOnlyList<ChoicePoint> Met { get; set; } = [];
    }

    private readonly int bound;
    private readonly int most;
    private readonly SortedDictionary<int, Queue<IEnumerator<Given>>> found = [];
    private readonly Queue<Given> given = new(); // the orders given out whose result was not taken
    private readonly Dictionary<ActorOrder, Given> running = new(ReferenceEqualityComparer.Instance);
    private int handed;

    public OrderWalk(int bound, int most)
    {
        (this.bound, this.most) = (bound, most);
        Add(0, new[] { new Given(ActorOrder.Plain, []) });
    }

    /// <summary>The orders whose result was taken.</summary>
    public int Ran { get; private set; }

    /// <summary>Whether the walk ended: each order passed, one failed, or it ran as many as it may.</summary>
    public bool Ended { get; private set; }

    /// <summary>Whether the walk ended with orders it did not run, none of those before them having failed.</summary>
    public bool Cut { get; private set; }

    /// <summary>The order that failed, null for none.</summary>
    public ActorOrder? Failed { get; private set; }

    /// <summary>Whether the walk ended at a run that did not repeat the one it follows, so that no text repeats it.</summary>
    public bool Strayed { get; private set; }

    /// <summary>The result the walk shows: the one that failed, else the plain run's.</summary>
    public TestResult? Kept { get; private set; }

    /// <summary>The milliseconds of the orders whose result was taken.</summary>
    public long Ms { get; private set; }

    /// <summary>The order to run now, null where the walk ended or a result under way decides which it is.</summary>
    public ActorOrder? Next()
    {
        if (Ended || handed == most)
        {
            return null;
        }

        foreach (var (preemptions, those) in found)
        {
            if (given.Any(g => g.Order.Preemptions < preemptions))
            {
                return null; // its followers with as few preemptions come before these
            }

            if (those.TryPeek(out var followers))
            {
                var next = followers.Current;
                if (!followers.MoveNext())
                {
                    those.Dequeue().Dispose();
                }

                given.Enqueue(next);
                running.Add(next.Order, next);
                handed++;
                return next.Order;
            }
        }

        return null;
    }

    /// <summary>The run of <paramref name="order"/> gave <paramref name="result"/> and made the choices <paramref name="met"/>.</summary>
    public void Took(ActorOrder order, TestResult result, IReadOnlyList<ChoicePoint> met)
    {
        running.Remove(order, out var one);
        (one!.Result, one.Met) = (result, met);
        while (!Ended && given.TryPeek(out var first) && first.Result is not null)
        {
            given.Dequeue();
            Take(first);
        }
    }

    private void Take(Given run)
    {
        Ran++;
        Ms += run.Result!.Ms;
        Kept ??= run.Result;
        var result = Repeated(run);
        if (!result.Passed)
        {
            (Kept, Failed, Ended, Strayed) = (result, run.Order, true, !ReferenceEquals(result, run.Result));
            return;
        }

        if (result.Still)
        {
            Ended = true; // no process ran, and none does in another order
            return;
        }

        Add(run.Order.Preemptions, Followers(run, preempts: false));
        if (run.Order.Preemptions < bound)
        {
            Add(run.Order.Preemptions + 1, Followers(run, preempts: true));
        }

        var left = found.Values.Any(those => those.Count > 0);
        (Ended, Cut) = (Ran == most || (given.Count == 0 && !left), Ran == most && left);
    }

    private void Add(int preemptions, IEnumerable<Given> orders)
    {
        if (!found.TryGetValue(preemptions, out var those))
        {
            found[preemptions] = those = new Queue<IEnumerator<Given>>();
        }

        var followers = orders.GetEnumerator();
        if (followers.MoveNext()) // each that stands in a queue has one to give out
        {
            those.Enqueue(followers);
        }
    }

    // the orders one choice longer, made as they are asked for, since a long run has more than a walk runs
    private static IEnumerable<Given> Followers(Given run, bool preempts)
    {
        var last = run.Order.Differs.Count == 0 ? 0 : run.Order.Differs[^1].Choice;
        for (var choice = last + 1; choice <= run.Met.Count; choice++)
        {
            var point = run.Met[(int)choice - 1];
            for (long index = 1; point.Preempts == preempts && index < point.Ready; index++)
            {
                yield return new Given(new ActorOrder([.. run.Order.Differs, (choice, index)], run.Order.Preemptions + (preempts ? 1 : 0)), run.Met);
            }
        }
    }

    /// <summary>The result of a run, failed where it did not repeat the run it follows up to the choice it differs at.</summary>
    private static TestResult Repeated(Given run)
    {
        var shared = run.Order.Differs.Count == 0 ? 0 : (int)run.Order.Differs[^1].Choice;
        var same = 0;
        while (same < shared && same < run.Met.Count && run.Met[same] == run.Before[same])
        {
            same++;
        }

        if (same == shared || run.Result!.Unread)
        {
            return run.Result!;
        }

        string[] words =
        [
            string.Create(CultureInfo.InvariantCulture, $"the test does not repeat: after the same choices, other actors stood ready at choice {same + 1}"),
            "help: a clock, a file, a socket or a sleep decides what its actors do; `advance` moves the clock with no wait",
        ];
        // a run cut off at a choice it does not have ended by that alone, and one that failed has its own words first
        return run.Result with { Passed = false, Words = run.Met.Count == same + 1 && run.Result.Words is [var ended, ..] && ended.StartsWith("callee-crashed", StringComparison.Ordinal) ? words : [.. run.Result.Passed ? [] : run.Result.Words, .. words] };
    }
}

/// <summary>
/// The runs of <c>kurz test --explore</c> and <c>--schedule</c> (chapter 20, Y22), a process for each order of a test's actors:
/// <paramref name="walk"/> makes the walk of a test, null for the one order <paramref name="only"/>. <paramref name="again"/> is what the
/// command line named after the options of its build, <paramref name="place"/> the folder of the run's files, and
/// <paramref name="progress"/> takes a line about a long walk, null where nobody reads one.
/// </summary>
internal sealed class Exploration(Func<OrderWalk>? walk, ActorOrder? only, ulong seed, int most, string again, string place, Action<string>? progress = null)
{
    /// <summary>The most orders of a test a walk runs where <c>--max-schedules</c> names none.</summary>
    public const int Most = 10_000;

    /// <summary>The most preemptions of an order where <c>--explore</c> names none.</summary>
    public const int Preemptions = 2;

    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Runs the <paramref name="tests"/> by <paramref name="run"/>, which takes a test's index and the variables of its process, at most
    /// <paramref name="jobs"/> processes at a time, and hands each test's result to <paramref name="ready"/> in the order of the tests. A
    /// test left unfinished by a signal (<see cref="Processes.Signalled"/>) gets none.
    /// </summary>
    public void Run(IReadOnlyList<TestEntry> tests, int jobs, Func<int, IReadOnlyDictionary<string, string?>, TestResult> run, Action<int, TestResult> ready)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(jobs, 1);
        if (walk is null)
        {
            TestRunner.Dispatch(tests.Count, jobs, i => Replayed(() => Made(only!, v => run(i, v))), ready);
            return;
        }

        var walks = tests.Select(_ => walk()).ToArray();
        var gate = new object();
        var shown = 0;
        ExceptionDispatchInfo? failed = null;
        var working = (int)Math.Min(jobs, (long)tests.Count * most);
        var threads = Enumerable.Range(0, working).Select(_ => new Thread(() =>
        {
            while (Taken() is var (test, order))
            {
                try
                {
                    var (result, met) = Made(order, v => run(test, v));
                    lock (gate)
                    {
                        if (Processes.Signalled == 0) // else the signal may have ended the process, so that the test stays unfinished
                        {
                            walks[test].Took(order, result, met);
                            while (shown < walks.Length && walks[shown].Ended)
                            {
                                ready(shown, Shown(tests[shown], walks[shown]));
                                shown++;
                            }
                        }

                        Monitor.PulseAll(gate);
                    }
                }
                catch (Exception e)
                {
                    lock (gate)
                    {
                        failed ??= ExceptionDispatchInfo.Capture(e);
                        Monitor.PulseAll(gate);
                    }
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

        (int Test, ActorOrder Order)? Taken()
        {
            lock (gate)
            {
                while (true)
                {
                    if (failed is not null || Processes.Signalled != 0 || shown == walks.Length)
                    {
                        return null;
                    }

                    for (var i = shown; i < walks.Length; i++)
                    {
                        if (walks[i].Next() is { } order)
                        {
                            return (i, order);
                        }
                    }

                    Monitor.Wait(gate); // each result, a signal's ended process among them, wakes it
                }
            }
        }

        void Told()
        {
            lock (gate)
            {
                if (shown < walks.Length && walks[shown].Ran > 0)
                {
                    progress!(string.Create(CultureInfo.InvariantCulture, $"test {tests[shown].Written}: {walks[shown].Ran} schedules\n"));
                }
            }
        }
    }

    /// <summary>One run in the order <paramref name="order"/>, and the choices its process made.</summary>
    private (TestResult Result, IReadOnlyList<ChoicePoint> Met) Made(ActorOrder order, Func<IReadOnlyDictionary<string, string?>, TestResult> run)
    {
        var path = RunFile.Make(place, "choices");
        try
        {
            var result = run(new Dictionary<string, string?> { [TestRunner.ScheduleVariable] = order.Choices, [TestRunner.ChoicesVariable] = path });
            return (result, ChoicePoint.Read(File.ReadAllBytes(path)));
        }
        finally
        {
            RunFile.Remove(path);
        }
    }

    /// <summary>The result of a run of <c>--schedule</c>, failed where the program does not have its order.</summary>
    private TestResult Replayed(Func<(TestResult Result, IReadOnlyList<ChoicePoint> Met)> made)
    {
        var (result, met) = made();
        return result.Unread || result.Skip is not null || result.Still || only!.Misfit(met) is not { } misfit
            ? result
            : result with { Passed = false, Words = [$"this program does not have the order of `--schedule`: {misfit}", "help: a change of the program can change its orders; run `--explore` again"] };
    }

    /// <summary>A test's result: the count of its orders, and under a failure the command that repeats that run alone, none for a run that does not repeat.</summary>
    private TestResult Shown(TestEntry test, OrderWalk done)
    {
        var result = done.Kept!;
        if (result.Skip is not null || result.Still)
        {
            return result;
        }

        result = result with { Runs = done.Ran, Explored = true, Ms = done.Ms };
        if (done.Failed is { } order)
        {
            if (done.Strayed)
            {
                return result;
            }
            var text = order.Text(test);
            return result with
            {
                Schedule = text,
                Words = [.. result.Words, string.Create(CultureInfo.InvariantCulture, $"help: `kurz test --seed {seed} --schedule {text} {again}` repeats this run")],
            };
        }

        return !done.Cut ? result : result with
        {
            Passed = false,
            Words = [string.Create(CultureInfo.InvariantCulture, $"exploration cut after {most} schedules, none of them failed"), "help: `--max-schedules <N>` raises the limit, and `--explore <N>` with fewer preemptions has fewer schedules"],
        };
    }
}
