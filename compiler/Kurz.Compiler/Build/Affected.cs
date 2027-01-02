using System.Globalization;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y23: which of the tests that the filter and the tags pick a run of <c>--changed</c> or <c>--watch</c> runs, by what each reaches
/// (<see cref="Reach"/>). <see cref="TestOptions.Picks"/> asks <see cref="Has"/>, every test before <see cref="Choose"/>.
/// </summary>
internal abstract class Affected
{
    private HashSet<TestEntry>? chosen;

    /// <summary>Whether the run has <paramref name="test"/>.</summary>
    public bool Has(TestEntry test) => chosen?.Contains(test) ?? true;

    /// <summary>
    /// Chooses among <paramref name="tests"/>, those of the program <paramref name="source"/>, once it compiled and before clang builds it;
    /// null where a test runs, else the exit code of the command, its line written. <paramref name="compile"/> builds another program as the
    /// command builds this one.
    /// </summary>
    public abstract int? Choose(SourceText source, IReadOnlyList<TestEntry> tests, TestOptions options, Func<SourceText, Compilation> compile, TextWriter output, TextWriter error);

    /// <summary>Takes the result of a test the run has, one at a time.</summary>
    public virtual void Ended(TestEntry test, TestResult result)
    {
    }

    protected void Set(IEnumerable<TestEntry>? tests) => chosen = tests?.ToHashSet<TestEntry>(ReferenceEqualityComparer.Instance);
}

/// <summary>What <c>--changed</c> reads of version control: whether <c>HEAD</c> holds a commit, the program there, null where it holds none, the other files of the program's folder that differ, and those Git was told not to compare.</summary>
internal sealed record HeadState(bool Commit, SourceText? Program, IReadOnlyList<string> Others, IReadOnlyList<string> Untold);

/// <summary>Y23: the tests of <c>--changed</c>: each that reaches another text than every test of the program at <c>HEAD</c> does, and every one where that cannot be told.</summary>
internal sealed class ChangedTests : Affected
{
    /// <summary>What Git gave, set before the build.</summary>
    public HeadState? Head { get; set; }

    public override int? Choose(SourceText source, IReadOnlyList<TestEntry> tests, TestOptions options, Func<SourceText, Compilation> compile, TextWriter output, TextWriter error)
    {
        var reached = tests.ToList();
        var why = Head is not { Commit: true } ? "HEAD holds no commit"
            : Head.Others is [var other, ..] ? $"{other}{(Head.Others.Count == 1 ? " differs" : string.Create(CultureInfo.InvariantCulture, $" and {Head.Others.Count - 1} more differ"))} from HEAD, and a test can read any file of the folder"
            : Head.Untold is [var quiet, ..] ? $"Git was told not to compare {quiet}{(Head.Untold.Count == 1 ? "" : string.Create(CultureInfo.InvariantCulture, $" and {Head.Untold.Count - 1} more"))}, and a test can read any file of the folder"
            : Head.Program is null ? "HEAD does not hold the program"
            : null;
        if (why is null)
        {
            if (AtHead(source, Head!.Program!, tests, compile) is { } before)
            {
                var now = new Reach(source);
                reached.RemoveAll(t => before.Contains(now.Of(t)));
            }
            else
            {
                why = "the program at HEAD does not compile";
            }
        }

        if (why is not null)
        {
            error.Write($"note: every test runs: {why}\n");
        }

        var picked = reached.Where(options.Picks).ToList();
        Set(picked);
        if (picked.Count > 0)
        {
            return null;
        }

        error.Write(reached.Count == 0 ? "error: no test reaches a change since HEAD\n  help: a checkout with nothing changed since its last commit has none; `kurz test` runs every test\n"
            : string.Create(CultureInfo.InvariantCulture, $"error: no picked test reaches a change since HEAD\n  note: {reached.Count} that --filter, --only and --exclude leave out {(reached.Count == 1 ? "does" : "do")}\n  help: run `kurz test --changed` without them\n"));
        return 1;
    }

    /// <summary>The texts of the tests at <c>HEAD</c>, null where the program there does not compile.</summary>
    private static HashSet<string>? AtHead(SourceText source, SourceText head, IReadOnlyList<TestEntry> tests, Func<SourceText, Compilation> compile)
    {
        if (head.Text != source.Text || !head.Files.Select(f => f.Name).SequenceEqual(source.Files.Select(f => f.Name)))
        {
            var made = compile(head);
            if (made.Program is null && !made.NoTest)
            {
                return null;
            }

            tests = [.. made.Program?.Tests ?? [], .. DocSamples.Of(head, head.Folder)];
        }

        var reach = new Reach(head);
        return tests.Select(reach.Of).ToHashSet(StringComparer.Ordinal);
    }
}

/// <summary>
/// Y23: the tests of <c>--watch</c>: each whose last run did not pass, or passed when it reached another text. What passed is kept here
/// alone, for as long as the command runs.
/// </summary>
internal sealed class WatchedTests(ulong seed) : Affected
{
    private readonly HashSet<string> settled = new(StringComparer.Ordinal); // the texts of the tests that passed, and of those that start nothing
    private Dictionary<TestEntry, string> texts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether the run came to its tests, so that the program compiled and the filter and the tags pick one.</summary>
    public bool Ran { get; private set; }

    /// <summary>How many picked tests did not pass when they ran last, those a run ended before among them.</summary>
    public int Failing => texts.Count(t => !t.Key.Idle && !settled.Contains(t.Value));

    /// <summary>How many picked tests write <c>skip</c>.</summary>
    public int Skipped => texts.Keys.Count(t => t.Skip is not null);

    /// <summary>Starts a run, of every test where <paramref name="all"/> holds.</summary>
    public void Begin(bool all)
    {
        Set(null);
        Ran = false;
        if (all)
        {
            settled.Clear();
        }
    }

    public override int? Choose(SourceText source, IReadOnlyList<TestEntry> tests, TestOptions options, Func<SourceText, Compilation> compile, TextWriter output, TextWriter error)
    {
        var reach = new Reach(source);
        texts = tests.Where(options.Picks).ToDictionary(t => t, reach.Of, (IEqualityComparer<TestEntry>)ReferenceEqualityComparer.Instance);
        settled.IntersectWith(texts.Values); // a test that passed, then failed, runs again when its first text is back
        Ran = true;
        var run = texts.Where(t => !settled.Contains(t.Value)).Select(t => t.Key).ToList();
        Set(run);
        if (run.Count > 0)
        {
            return null;
        }

        output.Write(options.Json
            ? TestRunner.Event("summary", source.Name, Code(options) == 0 ? "passed" : "failed", 0, seed, TestRunner.Summary(tests.Count, 0, 0)[..^1])
            : string.Create(CultureInfo.InvariantCulture, $"no test reaches this change: 0 of {tests.Count} run\n"));
        output.Flush();
        return Code(options);
    }

    public override void Ended(TestEntry test, TestResult result)
    {
        if (!result.Failed)
        {
            settled.Add(texts[test]);
        }
    }

    /// <summary>The exit code of a watch that ends now: 0 where the program's last build ran, no picked test fails and none is skipped, or <c>--allow-skips</c> is given.</summary>
    public int Code(TestOptions options) => Ran && Failing == 0 && (Skipped == 0 || options.AllowSkips) ? 0 : 1;
}
