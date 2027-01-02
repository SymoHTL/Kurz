using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The case each thread of the test host reads and the test that reads it, written into a file of the thread's own in <paramref name="folder"/>
/// before the case is read: .NET ends the process on a stack overflow with no handler run, and what the runner knows of the tests that ran
/// is behind them, so that it named another case (issue K832). <c>tools/compiler_gate.py</c> names the folder and reads the files of a run
/// that ended so. A line is a number that rises with each case, the test and the case, filled to one length, so that a shorter line leaves
/// nothing of the longer one before it; it is written without a flush, since the system keeps what a process wrote before it ended.
/// A file is named by its thread's number, which .NET gives to another thread once the first ended, while the file stays open to the end of the
/// notes: it is opened for more than one writer, which Windows refuses otherwise, and the later thread writes over what the ended one read.
/// </summary>
internal sealed class CaseNotes(string folder) : IDisposable
{
    /// <summary>More bytes than the longest name of a test and of a case take, and one length for every line.</summary>
    private const int Line = 400;

    /// <summary>The notes of this run, where the gate asked for them.</summary>
    internal static readonly CaseNotes? OfTheRun = Environment.GetEnvironmentVariable("KURZ_CASES_READ") is { Length: > 0 } folder ? new CaseNotes(folder) : null;

    private readonly ThreadLocal<SafeFileHandle> files = new(() => File.OpenHandle(Path.Combine(folder, $"{Environment.CurrentManagedThreadId}.txt"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite), trackAllValues: true);
    private int read;

    internal void Reads(string test, string relativePath) =>
        RandomAccess.Write(files.Value!, Encoding.UTF8.GetBytes($"{Interlocked.Increment(ref read):D9} {test} {relativePath}".PadRight(Line - 1) + "\n"), 0);

    public void Dispose()
    {
        foreach (var file in files.Values)
        {
            file.Dispose();
        }

        files.Dispose();
    }
}
