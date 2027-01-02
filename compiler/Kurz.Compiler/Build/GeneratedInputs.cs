using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Kurz.Compiler.Build;

/// <summary> Y17: how a run of <c>kurz test</c> treats the generated inputs of a test with parameters: <paramref name="Count"/> inputs in one process,
/// the search, of which the first that fails is made smaller there where <paramref name="Smaller"/> holds, and then, but for one past the bound of the
/// test, run alone in a process of its own, whose output, error and words the failure shows, where <paramref name="Shown"/> holds (assumed: the
/// reading of the build). What the search itself prints, of every input it ran, is left out.
/// </summary>
public sealed record GeneratedInputs(int Count, bool Smaller = true, bool Shown = true)
{
    /// <summary>The count where <c>--inputs</c> names none, as FsCheck's.</summary>
    public const int Default = 100;

    /// <summary>Y17: 100 inputs, the first that fails made smaller.</summary>
    public static GeneratedInputs Plain { get; } = new(Default);

    /// <summary>Y26: the time <c>--fuzz</c> gives the search in place of a count, null without it.</summary>
    public FuzzTime? Fuzz { get; init; }

    /// <summary>Y26: takes the test, the seconds since the start and the count of the inputs now and then, for a person who waits; null where nobody reads it.</summary>
    internal Action<TestEntry, long, long>? Told { get; init; }

    /// <summary>
    /// The letter that asks a process for the search alone, for the search and the smallest input that fails, for that during a time in place of a
    /// count, and for the one input whose draws it is given (the runtime's <c>InputsStart</c>).
    /// </summary>
    private const string Search = "f", Lessen = "s", Fuzzing = "z", Given = "g1";

    /// <summary>What stands after the number of an input: how many the search was asked for, nothing under <c>--fuzz</c>.</summary>
    private string Of => Fuzz is null ? string.Create(CultureInfo.InvariantCulture, $" of {Count}") : string.Empty;

    /// <summary>
    /// The result of the inputs of <paramref name="test"/>: <paramref name="start"/> runs its process with what <see cref="TestRunner.InputsVariable"/>
    /// holds, and <paramref name="read"/> reads what a process gave as any test's (<see cref="TestRunner.Read"/>), <paramref name="place"/> the folder
    /// of the run's files. The process of the search ends with 0 whatever it found and writes that to its file; one that ended otherwise, or
    /// that its bound ended, ran the input the file names. Under <c>--fuzz</c> the bound of the test holds each input, which the run is told by the
    /// first word of that file (Y26).
    /// </summary>
    internal TestResult Run(TestEntry test, string place, Func<string, Func<long>?, Processes.BoundedRun> start, Func<Processes.BoundedRun, TestResult> read)
    {
        var path = RunFile.Make(place, "inputs");
        try
        {
            var run = Fuzz is { } time
                ? start(string.Create(CultureInfo.InvariantCulture, $"{Fuzzing}{time.Milliseconds}:{path}"), Watched())
                : start(string.Create(CultureInfo.InvariantCulture, $"{(Smaller ? Lessen : Search)}{Count}:{path}"), null);
            var found = InputRecord.Read(File.ReadAllBytes(path));
            var result = read(run) with { Output = string.Empty };
            if (found is null || result.Unread)
            {
                return result with { Output = run.Output }; // the process did not start, a file of the run stopped it, or a signal
            }

            if (result.Late)
            {
                result = result with { Error = string.Empty }; // no input runs again past the bound, so that what stands there is of them all
            }

            if (found.Kind == InputRecord.End)
            {
                return found.Number > 0
                    ? new TestResult(true, [], string.Empty, string.Empty) { Inputs = found.Number, Reached = Fuzz is null ? null : found.Draw }
                    : new TestResult(false, [string.Create(CultureInfo.InvariantCulture, $"no input was made for the test: each of {(Fuzz is null ? 10L * Count : found.Drawn)} crashed while its values were made, the last with"), found.Words], string.Empty, string.Empty) { Inputs = 0 };
            }

            if (found.Kind == InputRecord.Failed)
            {
                result = new TestResult(false, [found.Words], string.Empty, string.Empty);
            }
            else if (found.Kind == InputRecord.Begun)
            {
                return result with { Words = [.. result.Words, string.Create(CultureInfo.InvariantCulture, $"the values of input {found.Number}{Of} were being made")], Inputs = found.Number };
            }

            result = result with { Inputs = found.Number, Input = $"({found.Text})" };
            if (!Shown)
            {
                return result;
            }

            var smallest = Smaller && found.Kind == InputRecord.Failed && !found.Words.StartsWith("deadlock ", StringComparison.Ordinal) ? "the smallest found, " : string.Empty;
            List<string> input = [string.Create(CultureInfo.InvariantCulture, $"input: {OnOneLine(result.Input)}, {smallest}at input {found.Number}{Of}")];
            if (result.Late)
            {
                return result with { Words = [.. result.Words, .. input, .. Pasted(test, result.Input)] };
            }

            File.WriteAllBytes(path, found.Draws);
            var alone = read(start($"{Given}:{path}", null));
            if (alone.Unread)
            {
                return alone;
            }

            if (alone.Passed)
            {
                input.Add("note: run alone, this input passes: something outside the input decided it, such as a `static` or a file that an input before it left, or the time");
                return alone with { Passed = false, Words = [.. result.Words, .. input], Inputs = result.Inputs, Input = result.Input };
            }

            return alone with { Words = [.. alone.Words, .. input, .. Pasted(test, result.Input)], Inputs = result.Inputs, Input = result.Input };
        }
        finally
        {
            RunFile.Remove(path);
        }

        Func<long> Watched()
        {
            var clock = Stopwatch.StartNew();
            var told = 0L;
            return () =>
            {
                Span<byte> head = stackalloc byte[16];
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 0);
                if (file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length)
                {
                    return 0;
                }

                if (clock.ElapsedMilliseconds / Pause is var pauses && pauses > told)
                {
                    told = pauses;
                    Told?.Invoke(test, clock.ElapsedMilliseconds / 1000, BinaryPrimitives.ReadInt64LittleEndian(head[8..]) - 1);
                }

                return BinaryPrimitives.ReadInt64LittleEndian(head);
            };
        }
    }

    /// <summary>The milliseconds between two lines about a fuzzing that goes on, as a sweep of seeds has them (<see cref="SeedSweep.Pause"/>).</summary>
    private static readonly long Pause = (long)SeedSweep.Pause.TotalMilliseconds;

    /// <summary>The help that gives the input as a row of the test, on as many lines as its text has, a map's among them, which holds the lines of a function's block.</summary>
    private static string[] Pasted(TestEntry test, string input) =>
        (test.Index.EndsWith(".0", StringComparison.Ordinal) ? $"help: add `rows {input}` to the test" : $"help: add `{input}` to the rows of the test").Split('\n');

    private static string OnOneLine(string input) => input.Replace('\n', ' ');
}

/// <summary>
/// Y17: what the search of a test's generated inputs told the runner (the runtime's <c>InputKept</c>): the kind, the number of the input among
/// those that ran, from 1, or for the end their count, the draws that name the input, its text as the arguments of a row, and the words of its failure.
/// </summary>
internal sealed record InputRecord(char Kind, long Number, byte[] Draws, string Text, string Words)
{
    /// <summary>An input was begun; its values are made and it runs; it failed, or a smaller one did; the search ended with no failure.</summary>
    public const char Begun = 'b', Runs = 'i', Failed = 'f', End = 'e';

    private const int Head = 40;

    /// <summary>The count of the inputs begun, those whose values crashed while they were made among them.</summary>
    public long Drawn { get; private init; }

    /// <summary>Its first draw, at the end of a fuzzing the count of the inputs that reached new code (Y26).</summary>
    public long Draw => Draws.Length < 8 ? 0 : BinaryPrimitives.ReadInt64LittleEndian(Draws);

    /// <summary>
    /// The record of the file, which the process writes over the one before it, so that the end of a longer one can stand behind it; null where
    /// none was written, and for one that its last word, the first again, does not close, of a process that ended in its write.
    /// </summary>
    public static InputRecord? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < Head)
        {
            return null;
        }

        var (draws, text, words) = (Word(bytes, 2) * 8, Word(bytes, 3), Word(bytes, 4));
        var rest = bytes[Head..];
        if (draws + text + words > rest.Length - 8 || Word(rest[(int)(draws + text + words)..], 0) != Word(bytes, 0))
        {
            return null;
        }

        return new InputRecord((char)(Word(bytes, 0) & 0xFF), Word(bytes, 1), rest.Slice((int)text, (int)draws).ToArray(), Encoding.UTF8.GetString(rest[..(int)text]), Encoding.UTF8.GetString(rest.Slice((int)(text + draws), (int)words))) { Drawn = Word(bytes, 0) >> 20 };

        static long Word(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadInt64LittleEndian(bytes[(at * 8)..]);
    }
}
