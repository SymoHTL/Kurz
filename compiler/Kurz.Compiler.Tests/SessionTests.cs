using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>Issue K1436: the command written in Kurz says and leaves what <c>kurz</c> does, start by start, where the two do not differ on purpose.</summary>
public sealed class SessionTests(Stage1 stage1) : IClassFixture<Stage1>
{
    /// <summary>The fewest sessions the files hold together: a file that lost its sessions is no clean run.</summary>
    private const int SessionsFloor = 598;

    /// <summary>How many processes replay the files beside one another: each start builds and runs a program of its own.</summary>
    private static readonly int Parts = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);

    private static readonly string Folder = Path.Combine(CorpusTests.Root, "compiler", "sessions");

    /// <summary>
    /// Each session of <c>compiler/sessions/</c>, replayed by <c>stage1 sessions</c> with stage 1 as the command, says and leaves what its file says: that
    /// is what <c>kurz</c> did in a test of this suite, which holds it there, but for the ten sessions where the two commands differ on purpose, which hold
    /// what the one written in Kurz does (<c>compiler/README.md</c> names them). What another run or machine changes, a time, a hash, a drawn seed, is a word
    /// in the files (<c>SteadyText</c>). Recorded on Linux, whose paths and system errors they hold, in the image of the gates job, which has <c>lld</c> and
    /// <c>llvm-profdata</c>, and run on Linux alone. <c>CI</c> is set here as it is there: a start that means it says so itself, and <c>--accept</c> is refused under it.
    /// </summary>
    [Fact]
    public async Task The_command_written_in_Kurz_answers_the_sessions()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("kurz-sessions-").FullName;
        try
        {
            var files = Directory.GetFiles(Folder).Order(StringComparer.Ordinal).ToArray();
            var cache = new Dictionary<string, string?>(StringComparer.Ordinal) { ["XDG_CACHE_HOME"] = Path.Combine(directory, "cache"), ["CI"] = "true" };
            var ran = await Task.WhenAll(Enumerable.Range(0, Parts).Select(part => Task.Run(() => Processes.Capture(
                stage1.Executable,
                ["sessions", "--part", $"{part}/{Parts}", "--into", Path.Combine(directory, $"{part}"), .. files, "--", stage1.Executable],
                CorpusTests.Root, TimeSpan.FromMinutes(20), cache))));
            Assert.All(ran, r => Assert.True(r.Code == 0, r.Output + r.Error));
            var held = ran.Sum(r => int.Parse(r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)[^1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(held >= SessionsFloor, $"{held} sessions, under the floor of {SessionsFloor}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
