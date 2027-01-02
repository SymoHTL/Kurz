using System.Buffers.Binary;
using System.Globalization;

namespace Kurz.Compiler.Build;

/// <summary>Y15: a value for the run of the build of <c>kurz test</c>, in the order the run computes them: its name and its line, which the words of a failure name.</summary>
public sealed record RunValueEntry(string Name, int Line)
{
    /// <summary>F10: the file of the value in a program of several files, as a compile error names it; null where it is the one the run names.</summary>
    public string? File { get; init; }
}

/// <summary> Y15: the start of the built program that computes the values for the run, before the first test's, and runs no test (§13).
/// It writes each value's bytes to a file beside the program, in the run's own build directory, which the account alone reads and which
/// goes with this object, and each test's process reads them from it (§13; proposed: a file, Y15).
/// </summary>
internal sealed class ValuesStart : IDisposable
{
    private readonly string path;

    private ValuesStart(string path, IReadOnlyDictionary<string, string?> environment)
    {
        this.path = path;
        Environment = environment;
    }

    /// <summary>The environment of each test's process: the run's, with the variable that names the file.</summary>
    public IReadOnlyDictionary<string, string?> Environment { get; private init; }

    /// <summary>What the start wrote on its two streams, and the error of its end where the process wrote none, for the run's standard error.</summary>
    public string Said { get; private init; } = string.Empty;

    /// <summary>What the code of the values wrote itself, without the error of its end: what a run that a signal ended says of them (issue K1368).</summary>
    public string Printed { get; private init; } = string.Empty;

    /// <summary>The name of the value that failed, null where every value stands in the file.</summary>
    public string? Failed { get; private init; }

    /// <summary>Whether the start could not open or write its file, which ends it with <c>error: test-values (...)</c>: no value's code failed.</summary>
    internal bool Unwritten { get; private init; }

    /// <summary>Y21: no failure of a value: its process did not start, or could not write its file.</summary>
    internal bool Unread { get; private init; }

    /// <summary>Y21: the start ended at its bound of time.</summary>
    internal bool Late { get; private init; }

    /// <summary>
    /// Computes <paramref name="values"/>, all within <paramref name="bound"/>, as a test has it (Y16; proposed, Y15). A start past it
    /// fails with <c>call-timeout</c> and one that ended before every value stood in the file, with no error of its own on standard
    /// error, with <c>callee-crashed</c>, each at the line of the value that was running, the first the file does not hold whole
    /// (proposed, Y15).
    /// </summary>
    public static ValuesStart Of(string executable, IReadOnlyList<RunValueEntry> values, string file, string? workingDirectory, IReadOnlyDictionary<string, string?> environment, long bound = TestRunner.DefaultBound)
    {
        var path = RunFile.Make(Path.GetDirectoryName(Path.GetFullPath(executable))!, "values");
        try
        {
            var variables = new Dictionary<string, string?>(environment, StringComparer.Ordinal) { [TestRunner.ValuesVariable] = path };
            var run = Processes.Bounded(executable, [], workingDirectory, TimeSpan.FromTicks(bound / 100),
                new Dictionary<string, string?>(variables, StringComparer.Ordinal) { [TestRunner.Variable] = TestRunner.ValuesWord, [TestRunner.ScheduleVariable] = null, [TestRunner.ChoicesVariable] = null, [TestRunner.InputsVariable] = null }, whole: true);
            var whole = Whole(File.ReadAllBytes(path));
            var said = Ended(run.Output) + Ended(run.Answered ? run.Error + run.Note : run.Error); // past the bound the words below say it, as a test's do (Y16)
            if (run is { Answered: true, Code: 0 } && whole >= values.Count)
            {
                return new ValuesStart(path, variables) { Said = said };
            }

            var running = values[Math.Min(whole, values.Count - 1)];
            var words = !run.Answered ? $"call-timeout \"timed out after {TestRunner.DurationText(bound)}\""
                : run.Code == 1 && Ended(run.Error).Split('\n').Any(l => l.StartsWith("error: ", StringComparison.Ordinal)) ? null // the process said why
                : string.Create(CultureInfo.InvariantCulture, $"callee-crashed \"the process of the values for the run ended with exit code {run.Code}\"");
            return new ValuesStart(path, variables)
            {
                Said = words is null ? said : said + string.Create(CultureInfo.InvariantCulture, $"error: {words} at {running.File ?? file}:{running.Line}\n"),
                Printed = said,
                Failed = running.Name,
                Late = !run.Answered,
                Unread = !run.Started || run.Code == TestRunner.ControlC || run.Code == 1 && Refused(run.Error),
                Unwritten = words is null && Ended(run.Error).Split('\n').Any(l => l.StartsWith("error: test-values (", StringComparison.Ordinal)),
            };
        }
        catch
        {
            RunFile.Remove(path);
            throw;
        }
    }

    /// <summary>
    /// The lines a failed start adds under its error: which value failed and that <paramref name="unrun"/> ran, with the run's seed, and
    /// the command that computes it again with that seed; where the file could not be written, the directory it stands in, since no value
    /// failed (proposed: the words, Y15).
    /// </summary>
    public string Notes(string unrun, string named, ulong seed) => Unwritten
        ? $"  note: the values for the run could not be written to a file in {Path.GetDirectoryName(path)}, so {unrun} ran\n  help: free space there, or let this account write there\n"
        : string.Create(CultureInfo.InvariantCulture, $"  note: the value for the run `{Failed}` failed, so {unrun} ran (seed {seed})\n  help: `kurz test --seed {seed} {named}` computes it with the same seed\n");

    /// <summary>Y22: the line over the words of a start that failed under a seed of a sweep: the value that failed, or that no value did, since the file could not be written.</summary>
    internal string Missed => Unwritten
        ? $"the values for the run could not be written to a file in {Path.GetDirectoryName(path)}, so the test did not run; free space there, or let this account write there:"
        : $"the value for the run `{Failed}` failed under this seed, so the test did not run:";

    /// <summary>Y21: whether a process ended since it could not write or read a file of the run, the values', its snapshots', that of its generated inputs (Y17) or that of its choices (Y22), which its last line on standard error says.</summary>
    internal static bool Refused(string error) =>
        error.TrimEnd('\n').Split('\n')[^1] is var last && (last.StartsWith("error: test-values (", StringComparison.Ordinal) || last.StartsWith("error: test-snapshots (", StringComparison.Ordinal) || last.StartsWith("error: test-choices (", StringComparison.Ordinal) || last.StartsWith("error: test-inputs (", StringComparison.Ordinal));

    /// <summary>The values that stand whole in the file: each is the count of its bytes, eight bytes, the lowest first, and the bytes.</summary>
    internal static int Whole(ReadOnlySpan<byte> bytes)
    {
        var count = 0;
        while (bytes.Length >= 8 && BinaryPrimitives.ReadInt64LittleEndian(bytes) is var size && size >= 0 && size <= bytes.Length - 8)
        {
            bytes = bytes[(8 + (int)size)..];
            count++;
        }

        return count;
    }

    /// <summary>A stream's text with its last line ended, so that the line after it starts its own.</summary>
    private static string Ended(string text) => text.Length == 0 || text.EndsWith('\n') ? text : text + "\n";

    public void Dispose() => RunFile.Remove(path);
}
