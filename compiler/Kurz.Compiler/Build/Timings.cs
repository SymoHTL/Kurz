using System.Diagnostics;
using System.Globalization;

namespace Kurz.Compiler.Build;

/// <summary>The phases of a build that <c>kurz build --timings</c> times, in the order it writes them (<see cref="Timings"/>).</summary>
public enum Phase
{
    Read,
    Lex,
    Parse,
    Check,
    Emit,
    Compile,
    Link,
}

/// <summary>
/// The wall time of each phase of one build, which <c>kurz build --timings</c> writes after a build that succeeded (design record,
/// section 2; the owner, 2026-12-03, the flag and its seven phases): reading the source, lexing, parsing, checking, emitting the LLVM IR,
/// clang's compile of the IR and linking, the runtime and the standard library in the rows of the program (section 2, assumed there). A
/// phase is timed where its work is done, by <see cref="In"/>, on the thread whose build <see cref="On"/> times, and nothing is timed on
/// any other; a phase inside another, the lexing of a hole inside the parse, counts in its own row alone, so that no time counts twice.
/// </summary>
public sealed class Timings
{
    [ThreadStatic]
    private static Timings? current;

    private readonly long[] spent = new long[Names.Count];
    private Phase? phase;
    private long since;

    /// <summary>The word each phase's line starts with, in the order of <see cref="Phase"/> (section 2, assumed there).</summary>
    public static IReadOnlyList<string> Names { get; } = ["read", "lex", "parse", "check", "emit", "compile", "link"];

    /// <summary>Times the phases of this thread with <paramref name="timings"/> while the scope lasts, and none where it is null.</summary>
    internal static IDisposable On(Timings? timings)
    {
        var outer = current;
        current = timings;
        return new Restore(outer);
    }

    /// <summary>Counts the time the scope lasts in <paramref name="phase"/>'s row, on a thread whose build is timed.</summary>
    internal static Span In(Phase phase) => current is { } timings ? new Span(timings, timings.Switch(phase)) : default;

    /// <summary>
    /// The lines of <c>--timings</c>: one for each phase, in the order of <see cref="Phase"/>, its word and its time in milliseconds with one
    /// decimal, <c>parse 4.2 ms</c>, then <c>total</c> with the sum of the seven as written, so that the rows add up to it (section 2,
    /// assumed there).
    /// </summary>
    public IReadOnlyList<string> Lines()
    {
        var tenths = spent.Select(t => (long)Math.Round(t * 10_000.0 / Stopwatch.Frequency, MidpointRounding.AwayFromZero)).ToList();
        return [.. Names.Select((name, i) => Line(name, tenths[i])), Line("total", tenths.Sum())];
    }

    private static string Line(string name, long tenths) =>
        string.Create(CultureInfo.InvariantCulture, $"{name} {tenths / 10}.{tenths % 10} ms");

    /// <summary>Counts the time since the last switch in the row of the phase that ran, and goes on in <paramref name="to"/>; the phase that ran.</summary>
    private Phase? Switch(Phase? to)
    {
        var now = Stopwatch.GetTimestamp();
        if (phase is { } ran)
        {
            spent[(int)ran] += now - since;
        }

        since = now;
        var before = phase;
        phase = to;
        return before;
    }

    /// <summary>A phase's scope (<see cref="In"/>): its end goes back to the phase around it.</summary>
    internal readonly struct Span : IDisposable
    {
        private readonly Timings? timings;
        private readonly Phase? outer;

        internal Span(Timings timings, Phase? outer)
        {
            this.timings = timings;
            this.outer = outer;
        }

        public void Dispose() => timings?.Switch(outer);
    }

    private sealed class Restore(Timings? outer) : IDisposable
    {
        public void Dispose() => current = outer;
    }
}
