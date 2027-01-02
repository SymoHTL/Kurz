using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Corpus;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: Kurz.Compiler.Tests.ProgramsEndWithTheirTest]

namespace Kurz.Compiler.Tests;

/// <summary>
/// The clang of the pinned LLVM major, found as the command finds it, and the runtime of the machine's target, checked once, for
/// every program the suite builds. A machine without that clang fails every test that needs it, with the command's lines on the
/// search: a build that cannot run the corpus is red, never a pass by omission.
/// </summary>
public sealed class Toolchain : IDisposable
{
    public Toolchain()
    {
        var search = Compiler.Build.Clang.Find();
        Clang = search.Found ?? throw new InvalidOperationException(Command.Failure(search));
        var target = Builder.HostTarget ?? throw new InvalidOperationException("the runtime has no directory for this system");
        Runtime = Builder.CheckRuntime(target);
        x64 = new(() => Builder.CheckRuntime(target, Arch.X64));
        arm64 = new(() => Builder.CheckRuntime(target, Arch.Arm64));
        if (PlacesRefusal() is { } refusal)
        {
            throw new InvalidOperationException(refusal);
        }

        Place.RemoveLeft(Places);
        place = Place.Make(Places);
        Directory = place.Directory;
        stops = [.. Stops.Select(signal => PosixSignalRegistration.Create(signal, _ => Stop()))];
    }

    /// <summary>
    /// The directory of the toolchains' places, <c>kurz-tests</c> in the temp path, on Linux with the number of the account,
    /// <c>kurz-tests-1000</c>, so that each account where several share the temp path has one of its own (<see cref="PlacesRefusal"/>):
    /// each toolchain builds into a place of its own (<see cref="Place"/>), whose lock it holds while it lives, and a new one removes
    /// every place there whose lock is free, the place of a run killed outright, which no handler of its own removed.
    /// </summary>
    internal static string Places => Path.Combine(Path.GetTempPath(), OperatingSystem.IsLinux() ? $"kurz-tests-{Native.UserId()}" : "kurz-tests");

    /// <summary>
    /// On Linux, makes the directory of the places where it is not there, readable, writable and searchable by the account alone, and
    /// reads it without following a link: a directory another account made or a link it put there in advance would have the suite build
    /// into what that account holds. The text that refuses the toolchain, or null where the directory is the account's own.
    /// </summary>
    private static string? PlacesRefusal()
    {
        if (!OperatingSystem.IsLinux())
        {
            return null; // the temp path of Windows is the account's own
        }

        System.IO.Directory.CreateDirectory(Places, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var status = new byte[256];
        if (Native.Statx(Native.CurrentDirectory, Places, Native.NoFollow, Native.TypeModeAndOwner, status) != 0)
        {
            return $"the directory of the places, {Places}, cannot be read: error {Marshal.GetLastPInvokeError()}";
        }

        return PlacesRefusal(Places, BitConverter.ToUInt32(status, 20), BitConverter.ToUInt16(status, 28), Native.UserId());
    }

    /// <summary>
    /// The refusal of the directory of the places, <paramref name="places"/>, from its owner and its mode as the system gave them and
    /// this account's number: one that is no directory, a link among them, one of another account, and one another account may read,
    /// write or search; null where it is a directory of this account's alone.
    /// </summary>
    internal static string? PlacesRefusal(string places, uint owner, int mode, uint account) =>
        (mode & 0xF000) != 0x4000 ? $"the directory of the places, {places}, is no directory: a link or a file stands under its name"
        : owner != account ? $"the directory of the places, {places}, belongs to the account {owner} and not to this one, {account}"
        : (mode & 0x3F) != 0 ? $"the directory of the places, {places}, is open to other accounts (mode {Convert.ToString(mode & 0x1FF, 8)}): it is the account's alone, 700"
        : null;

    /// <summary>
    /// The signals that end a run: <c>timeout</c>'s, which it sends to the run's whole process group, a terminal's interrupt and its
    /// quit. Each removes the place and ends the process as it would have without the handler.
    /// </summary>
    private static readonly PosixSignal[] Stops = [PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGQUIT];

    private readonly Place place;
    private readonly PosixSignalRegistration[] stops;
    private readonly ReaderWriterLockSlim building = new();
    private volatile bool stopped;

    /// <summary>
    /// Removes the place when a signal ends the run, once the builds under way ended, each of which holds <see cref="building"/> to read;
    /// a build that starts after it is refused, so that no build makes a directory in a place with no lock file, which no start would
    /// remove.
    /// </summary>
    internal void Stop()
    {
        building.EnterWriteLock();
        try
        {
            stopped = true;
            place.Dispose();
        }
        finally
        {
            building.ExitWriteLock();
        }
    }

    /// <summary>Called by a build once it found the run not stopped, before it makes anything: a test's stand-in for a signal that comes while a build is under way.</summary>
    internal Action? Building { get; set; }

    public Clang Clang { get; }

    /// <summary>The runtime of the target of this machine, which every program the suite builds is emitted with.</summary>
    public CheckedRuntime Runtime { get; }

    private readonly Lazy<CheckedRuntime> x64;
    private readonly Lazy<CheckedRuntime> arm64;

    /// <summary>
    /// The runtime of the target of this machine for the architecture of <paramref name="cpu"/>, which a program emitted for that CPU reads
    /// (design record, section 2): the IR of a build for 64-bit Arm on an x86-64 machine.
    /// </summary>
    public CheckedRuntime For(Cpu cpu) => cpu.X86 ? x64.Value : arm64.Value;

    /// <summary>
    /// The directory of this toolchain's builds, its place, removed with the fixture or by a signal that ends the run (<see cref="Stops"/>);
    /// the directory of a program a test built goes when its test ends (<see cref="ProgramsEndWithTheirTestAttribute"/>).
    /// </summary>
    public string Directory { get; }

    /// <summary>
    /// The directories of the programs the test that runs on this flow built, which <see cref="ProgramsEndWithTheirTestAttribute"/>
    /// gives each test and removes when it ends; null outside a test, in a fixture's or a class's constructor, where a program's
    /// directory stays to the fixture's end. A build kept across tests is so made outside a test, in a fixture's constructor, since
    /// xunit runs a class's constructor for each test: one that a test makes, the first build of a cache that
    /// the first test to ask for it makes among them, goes when that test ends.
    /// </summary>
    internal static readonly AsyncLocal<ConcurrentQueue<string>?> Built = new();

    /// <summary>
    /// Builds the program into an executable under a directory of its own, which goes at the end of the test that builds it; the
    /// executable's path. A test build whose functions take more than <paramref name="part"/> characters is compiled in parts (<see cref="IrParts"/>).
    /// </summary>
    public string Build(EmittedProgram program, string name, int part = IrParts.Size)
    {
        var directory = Path.Combine(Directory, name);
        var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
        Built.Value?.Enqueue(directory); // before the build, so that a build that fails leaves nothing behind either
        building.EnterReadLock(); // a signal's removal of the place waits for the build (Stop)
        try
        {
            if (stopped)
            {
                throw new InvalidOperationException("a signal ended the run, and the place of its builds is removed");
            }

            Building?.Invoke();
            Builder.Build(program, Clang, directory, executable, 1, null, part: part);
        }
        finally
        {
            building.ExitReadLock();
        }

        return executable;
    }

    /// <summary>
    /// Removes each of the <paramref name="directories"/> that is there; one the system still holds, an executable that still runs on
    /// Windows, or a name .NET cannot remove (knowledge/dotnet-cannot-remove-a-name-that-is-not-utf-8.md), stays for the fixture's end.
    /// </summary>
    internal static void Remove(IEnumerable<string> directories)
    {
        foreach (var directory in directories)
        {
            // Windows can hold the file of a program for a moment after the program ended, and refuses its removal until it lets go
            for (var tries = 1; !Removed(directory) && tries < 20; tries++)
            {
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>Whether a directory is gone after one try to remove it; the fixture's end tries again what is left.</summary>
    private static bool Removed(string directory)
    {
        try
        {
            if (System.IO.Directory.Exists(directory))
            {
                System.IO.Directory.Delete(directory, recursive: true);
            }

            return !System.IO.Directory.Exists(directory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether a built executable carries line tables: on Linux the DWARF section <c>.debug_line</c> in it, on Windows a PDB beside it.</summary>
    public static bool HasLineTables(string executable) =>
        OperatingSystem.IsWindows() ? File.Exists(Path.ChangeExtension(executable, ".pdb")) : Sections(executable).Contains(".debug_line");

    /// <summary>The names of the sections of an ELF file, little-endian and of 64 bits, read from its table of section headers.</summary>
    private static List<string> Sections(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var table = (int)BitConverter.ToInt64(bytes, 0x28);
        var size = BitConverter.ToUInt16(bytes, 0x3A);
        var names = (int)BitConverter.ToInt64(bytes, table + (BitConverter.ToUInt16(bytes, 0x3E) * size) + 0x18);
        return Enumerable.Range(0, BitConverter.ToUInt16(bytes, 0x3C)).Select(i =>
        {
            var start = names + BitConverter.ToInt32(bytes, table + (i * size));
            return System.Text.Encoding.ASCII.GetString(bytes, start, Array.IndexOf(bytes, (byte)0, start) - start);
        }).ToList();
    }

    /// <summary>
    /// Runs a built program with nothing on its input and the trace of the calls switched off, <c>KURZ_TRACE=0</c> (design record,
    /// section 6), so that an error stream holds the error line alone, in the directory of its build, so that a file it makes with a
    /// relative path (S2) lands there; its exit code, what it wrote on standard output as lines, and what it wrote on standard error.
    /// </summary>
    public static (int Code, IReadOnlyList<string> Output, string Error) Run(string executable) => Run(executable, "0");

    /// <summary>
    /// Runs a built program as <see cref="Run(string)"/> does, with <c>KURZ_TRACE</c> set to <paramref name="trace"/>, or taken away where
    /// it is null, and <c>KURZ_LOG</c> and <c>KURZ_THREADS</c> taken away, so that a case with a log call runs at the default level (P3)
    /// and a program on the count of threads its build gives (U35) wherever the suite runs.
    /// </summary>
    public static (int Code, IReadOnlyList<string> Output, string Error) Run(string executable, string? trace)
    {
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = trace, ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null });
        return (code, Lines(output), error);
    }

    /// <summary>Runs a built program as <see cref="Run(string, string?)"/> does, with <c>KURZ_THREADS</c> set to <paramref name="threads"/> (U35).</summary>
    public static (int Code, IReadOnlyList<string> Output, string Error) Run(string executable, string? trace, string threads)
    {
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = trace, ["KURZ_LOG"] = null, ["KURZ_THREADS"] = threads });
        return (code, Lines(output), error);
    }

    /// <summary>The lines of a program's output: each ends in a line feed, so the text's last piece is empty and dropped.</summary>
    public static IReadOnlyList<string> Lines(string text)
    {
        var pieces = text.Split('\n');
        return pieces[^1].Length == 0 ? pieces[..^1] : pieces;
    }

    public void Dispose()
    {
        foreach (var stop in stops)
        {
            stop.Dispose();
        }

        place.Dispose(); // a directory the system still holds is left to it, and to the next start
        building.Dispose();
    }

    /// <summary>The calls of the system that read the directory of the places on Linux.</summary>
    private static class Native
    {
        /// <summary><c>AT_FDCWD</c>.</summary>
        public const int CurrentDirectory = -100;

        /// <summary><c>AT_SYMLINK_NOFOLLOW</c>.</summary>
        public const int NoFollow = 0x100;

        /// <summary><c>STATX_TYPE | STATX_MODE | STATX_UID</c>: <c>stx_uid</c> stands at byte 20 of <c>struct statx</c>, <c>stx_mode</c> at byte 28, on every system.</summary>
        public const uint TypeModeAndOwner = 0x1 | 0x2 | 0x8;

        [DllImport("libc", EntryPoint = "getuid")]
        public static extern uint UserId();

        [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
        public static extern int Statx(int directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte[] status);
    }
}

/// <summary>
/// Gives every test of the assembly a list of the programs it builds (<see cref="Toolchain.Built"/>) and removes their directories
/// when the test ends, passed or failed, so that a run of the suite holds the programs of the tests that run at one moment and not
/// every program it built: a run built over 1700 and kept each to its end, while each class's fixture held its directory.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ProgramsEndWithTheirTestAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest) => Toolchain.Built.Value = new ConcurrentQueue<string>();

    public override void After(MethodInfo methodUnderTest)
    {
        var built = Toolchain.Built.Value;
        Toolchain.Built.Value = null;
        Toolchain.Remove(built ?? []);
    }
}

/// <summary> Every corpus case that expects a run (<c>output</c> or <c>throws</c>), built by the emitter and the pinned clang and run on this machine, an x86-64 one, as the gates image and the
/// Windows job are: on a 64-bit Arm machine the emitter says <c>not supported</c> to an <c>asm</c> and a <c>naked</c> function (R11, R12), whose cases this runs. A case the checker reads in full
/// and the emitter lays out prints exactly the header's lines on standard output; an <c>output</c> case then exits with 0 and writes nothing on standard error but the log line of an actor's
/// crash, a line in P7's layout at <c>Error</c> with the category <c>Kurz.Actor</c>, which the runner leaves out of standard error in a case whose <c>rules:</c> line names a rule of a crash, U19
/// to U34, and in no other, so that such a case can show an actor's restart, and every other line, the log line of a crash in another case among them, turns a case red (E3, U24; the taken
/// points, assumed there for a case that expects an exception, and the case of a crash alone assumed there too, the fix of T3 of the reading
/// of issue 39); a <c>throws</c> case exits with 1, and its error stream is the one line <c>error: &lt;id&gt; at &lt;file&gt;:&lt;n&gt;</c> of the design
/// record's section 6, with the header's id and line and the case's path under <c>corpus/</c> as the file, or for <c>thrown</c> that line ending in a colon with the thrown text below it, for
/// <c>not-char-boundary</c> that line ending in a colon with the position of the cut below it (X10), for the <c>index-out-of-range</c> of a <c>TextBuilder</c>, a list or a map of a negative
/// capacity that line ending in a colon with the capacity under it (X15, M9, <see cref="CapacityLines"/>), for the <c>invalid-input</c> of a function on a number type with what was wrong under
/// it (T43, T44, <see cref="RefusedLines"/>), and for a <c>deadlock</c> that names its loop, layer 3's or U18's, in a case whose <c>rules:</c> line names U63 or U64, that line ending in a colon
/// with the loop's text below it, each line's chain ID read as one placeholder (<see cref="LoopTexts"/>, <see cref="Chains"/>). A case that expects an error the build raises once clang refuses
/// the program (<see cref="CorpusTests.BuildIds"/>) is built, and its build ends with that error alone, at the header's line; it is no case run. A case the checker says <c>not supported</c> to
/// is held by the checker's theory in <see cref="CorpusTests"/> and is not built here; a case the checker reads and the emitter does not lay out is in <see cref="NotEmitted"/>, with the
/// construct the emitter names; and a case it lays out whose <c>system:</c> line names another system than this machine's is built and not run (<see cref="NotRun"/>, chapter 0). <see
/// cref="NotEmitted"/> holds no stale entry, and a <c>system:</c> line stands only on a case that expects a run and that the emitter lays out. A case is built with the grants of its
/// <c>allow:</c> line, and as its <c>build:</c> line says, else as the test build, the default. A floor holds the count of cases run. Every case that is run runs a second time under an allocator
/// that makes every block it frees inaccessible (<see cref="ListTests.Fenced"/>), so that a block the counting frees while a value still holds it ends that run with the system's signal; a case
/// that allocator cannot hold is in <see cref="NotFenced"/>, with why, and is built under it and not run.
/// </summary>
public sealed partial class RunTests(Toolchain toolchain, ITestOutputHelper output) : IClassFixture<Toolchain>
{
    /// <summary>U63: <see cref="CaseRunner.Chains"/>.</summary>
    internal static string Chains(string error) => CaseRunner.Chains(error);

    /// <summary>E3: <see cref="CaseRunner.LeftOut(string, IReadOnlyList{string}, bool)"/>.</summary>
    internal static string LeftOut(string written, IReadOnlyList<string> rules, bool cuts = false) => CaseRunner.LeftOut(written, rules, cuts);

    /// <summary>The cases built and run: fewer means the emitter refuses what it built before; Windows does not run the cases whose <c>system:</c> line names Linux, the stack overflows', nor build the cases of Linux's C library (<see cref="LinuxCCases"/>); of the cases whose <c>system:</c> line names Linux, those of running a program start programs of Linux, such as <c>sh</c>, <c>printf</c> and <c>mkfifo</c>. Each number is the last measured count plus the cases the changes since added, a lower bound that is exact only right after a count. The count for Linux is measured with no margin in an image built locally from <c>ci/Dockerfile</c>, whose clang is the point release of the day it was built and not always the one of the image the gates job pulls by its digest (knowledge/the-gates-job-runs-in-its-image.md), so that one case that stops being built there turns it red right after a count and can stay unseen between two; a change that adds a case to the run raises it (#K156). Each run of the part of the suite that holds this test prints the count beside this number, on Windows as on Linux, and that line is the count of the image the job runs in (issue K756; knowledge/the-run-floor-is-measured-not-merged.md).</summary>
    private static readonly int RunFloor = OperatingSystem.IsWindows() ? 1724 : 1780;

    /// <summary>The cases that call a function of Linux's C library through <c>extern "C"</c> (R16), which no library of Windows holds: built and run on Linux alone, the link of a build for Windows refusing the name. Each entry names the functions the link refuses.</summary>
    internal static readonly string[] LinuxCCases =
    [
        "parallel/deadline-fork.kz", // fork, waitpid
        "system/park-file-fork-done.kz", // mkfifo, fcntl, poll, usleep, __errno_location, fork, waitpid
        "system/park-file-fork-wait.kz", // fcntl, fork, waitpid
        "http/client-get.kz", "http/client-limits.kz", "http/client-malformed.kz", "http/client-redirects.kz", "http/client-response.kz", // fork, kill, waitpid
        "http/client-pool.kz", "http/client-timeout.kz", "http/client-timeout-body.kz", // fork, kill, waitpid, usleep
        "parallel/deadline-fork-no-thread.kz", // fork, waitpid, sigaction
        "system/park-file-fork.kz", // fork, waitpid, usleep
        "system/next-signal.kz", // getpid, kill
        "system/read-key.kz", // openpty, dup2, write, tcgetattr
        "actors/end-cuts-key.kz", // openpty, dup2, write, tcgetattr
    ];

    /// <summary>The cases that call a function of <c>kernel32</c> through <c>extern "C"</c> (R16), which no library of Linux holds: built and run on Windows alone, the link of a build for Linux refusing the name. Each entry names the functions the link refuses.</summary>
    internal static readonly string[] WindowsCCases =
    [
        "system/connect-crash-windows.kz", // GetHandleInformation
        "system/next-signal-windows.kz", // FreeConsole, AllocConsole, GetStdHandle, SetStdHandle, GenerateConsoleCtrlEvent
        "system/read-key-windows.kz", // FreeConsole, AllocConsole, GetStdHandle, SetStdHandle, CreateFileA, WriteConsoleInputW
        "system/read-all-crash-windows.kz", // GetHandleInformation, GetCurrentProcessId, CreateNamedPipeA, WriteFile, CloseHandle
    ];

    /// <summary> The cases whose output stands on what the system gives beside the language, each with what that is, which a failure
    /// of the case names: a system that does not give it turns the case red (the reading).
    /// </summary>
    private static readonly Dictionary<string, string> OnTheSystem = new(StringComparer.Ordinal)
    {
        ["parallel/deadline-fork-no-thread.kz"] = "`/proc/self/timers`, which a kernel built without `CONFIG_CHECKPOINT_RESTORE` does not write",
    };

    /// <summary>Whether the case is one of <see cref="LinuxCCases"/> on Windows or of <see cref="WindowsCCases"/> on another system, which the runner neither builds nor runs there.</summary>
    internal static bool NotBuiltHere(string relativePath) => (OperatingSystem.IsWindows() ? LinuxCCases : WindowsCCases).Contains(relativePath);

    /// <summary>Cases the checker reads in full and the emitter does not lay out, each with what the emitter says; none is left.</summary>
    private static readonly Dictionary<string, string> NotEmitted = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>
    /// Whether the case whose header is <paramref name="header"/> is built and not run on this machine: its <c>system:</c> line names a
    /// system other than this machine's (chapter 0), as the cases of a stack overflow name Linux, whose raise is the handler's of a fault
    /// (design record, section 6), which the runtime installs on Linux alone, an actor's overflow ending the process on Windows (U19,
    /// compiler/README.md).
    /// </summary>
    internal static bool NotRun(CaseHeader header) => NotRun(header, Host);

    /// <summary>Whether the case is built and not run on a machine whose system the <c>system:</c> line calls <paramref name="host"/>: on every system but the one it names, one the line has no name for, null, among them (chapter 0).</summary>
    private static bool NotRun(CaseHeader header, string? host) => header.RunsOn is { } system && system != host;

    /// <summary>This machine's system as a <c>system:</c> line names it, null where the line has no name for it (chapter 0).</summary>
    private static string? Host => CaseRunner.HostSystem;

    /// <summary>Cases run under the plain allocator alone, each with why the fenced one cannot hold them.</summary>
    private static readonly Dictionary<string, string> NotFenced = new(StringComparer.Ordinal)
    {
        ["memory/long-chain-freed.kz"] = "a million instances alive at once, each in pages of its own with an inaccessible page after them: " +
            "two million mappings, past the limit of a process on Linux (`vm.max_map_count`, 1048576 where the run was seen " +
            "ending with `allocation-failed`), and a page of memory each, about four gibibytes",
        ["memory/data-chain-freed.kz"] = "a million blocks of a data type alive at once, past the same limit of mappings as `memory/long-chain-freed.kz`",
        ["memory/data-chain-generic-freed.kz"] = "a million blocks of an instance of a generic data type alive at once, as in `memory/data-chain-freed.kz`",
        ["memory/data-chain-list-freed.kz"] = "a million blocks of lists alive at once, each in pages of its own: past the limit of " +
            "mappings, seen ending with `allocation-failed (32 bytes)`; `FileTests` lets go of chains through a list under the fence " +
            "(issue K824)",
        ["memory/data-chain-union-list-freed.kz"] = "a million blocks of lists alive at once, each in pages of its own, as in " +
            "`memory/data-chain-list-freed.kz`",
        ["memory/closure-chain-freed.kz"] = "a million environments of closures alive at once, each in pages of its own: past the limit " +
            "of mappings, seen ending with `allocation-failed (32 bytes)`; `memory/closure-chain-short-freed.kz` frees the same chain " +
            "of 100000 closures under the fence (issue K829)",
        ["memory/closure-field-chain-freed.kz"] = "a million environments of closures alive at once, each in pages of its own, as in " +
            "`memory/closure-chain-freed.kz`, seen ending with `allocation-failed (40 bytes)`; `memory/closure-field-chain-short-freed.kz` frees the same chain of 100000 under the fence",
        ["memory/closure-list-chain-long-freed.kz"] = "a million environments of closures and a million lists alive at once, past the limit of " +
            "mappings of `memory/closure-chain-freed.kz`; `memory/closure-list-chain-freed.kz` frees the same chain of 50000 under the fence",
        ["memory/closure-map-chain-long-freed.kz"] = "a million environments of closures and the blocks of a million maps alive at once, past " +
            "the limit of mappings of `memory/closure-chain-freed.kz`; `memory/closure-map-chain-freed.kz` frees the same chain of 25000 under the fence",
        ["memory/closure-parameter-chain-long-freed.kz"] = "a million environments of closures alive at once, past the limit of mappings " +
            "of `memory/closure-chain-freed.kz`; `memory/closure-parameter-chain-freed.kz` frees the same chain of 100000 under the fence",
        ["memory/closure-union-chain-long-freed.kz"] = "a million environments of closures alive at once, past the limit of mappings " +
            "of `memory/closure-chain-freed.kz`; `memory/closure-union-chain-freed.kz` frees the same chain of 100000 under the fence",
        ["memory/closure-instance-chain-long-freed.kz"] = "a million environments of closures and a million instances alive at once, past " +
            "the limit of mappings of `memory/closure-chain-freed.kz`; `memory/closure-instance-chain-freed.kz` frees the same chain of 50000 under the fence",
    };

    /// <summary> U25, U26, U29: the <c>throws</c> cases whose trace is no raise of the top-level code at the error line, each with the line
    /// of its first frame and the name of its last: a crash escalated to the root, by its policy or by its block, whose trace is the child's
    /// stack, from its raise to its message's method, but a <c>stack-overflow</c> that a block escalates, whose trace is the top-level
    /// code's (section 6; no case pins that trace's line), and the root's <c>restart-limit</c>, whose trace is
    /// the top-level code's where it waits, and not at the line of the <c>spawn</c> that its error line names (assumed readings of section
    /// 6, "Policy at <c>spawn</c>"), and a <c>deadlock</c> that names the call an actor's start keeps out, whose trace is the top-level
    /// code's where it waits, on a line that call does not stand on, so that the error line is held to be the call's and not the wait's
    /// (U22; section 6, the trace 1).
    /// </summary>
    private static readonly Dictionary<string, (int First, string Last)> OwnTraces = new(StringComparer.Ordinal)
    {
        ["actors/crash-escalate-root.kz"] = (7, "Worker.Fail"),
        ["actors/block-escalate-root.kz"] = (6, "Worker.Fail"),
        ["actors/block-escalate-twice.kz"] = (8, "Child.Fail"), // two blocks escalate it, the trace that of the actor that raised (section 6)
        ["actors/block-escalate-reason.kz"] = (13, "Child.Lose"),
        ["parallel/crash-escalate-root.kz"] = (13, "Reader.Read"), // Z7: a statement's crash is the crash of the code around the block
        ["actors/per-node-escalate.kz"] = (7, "Cache.Fail"), // U53: a `per node` actor's, whose supervisor is the root
        ["actors/crash-restart-limit.kz"] = (18, "main"),
        ["actors/restart-reentrant.kz"] = (44, "main"),
        ["actors/restart-reentrant-two.kz"] = (79, "main"),
        ["actors/restart-reentrant-places.kz"] = (58, "main"),
        ["actors/restart-reentrant-one-place.kz"] = (47, "main"),
        ["actors/restart-reentrant-cap.kz"] = (68, "main"),
        ["system/park-crash-deadlock.kz"] = (92, "main"),
        ["actors/timeout-chain-left.kz"] = (24, "Front.Ask"),
        ["actors/waitline-escalate.kz"] = (18, "Right.Ask"),
        ["actors/waitline-vouch.kz"] = (20, "Right.Ask"),
    };

    /// <summary> U22: the <c>deadlock</c> cases that more than one call an actor's start keeps out closes, each with the words of its
    /// error line after the place it names, the first in source order, before the colon that ends it, the count of the calls at that
    /// place where more than one, and the lines between the error line and the trace as the runtime writes them: one line <c>kept out
    /// at</c> each further place, in source order, with its count where more than one, at most 10, then <c>... and K more</c>, each
    /// call on a line nothing else of the case stands on (section 6, several 2, the form 1, the order 1, the same place 1 and the cap
    /// 1).
    /// </summary>
    internal static readonly Dictionary<string, (string Calls, string[] Under)> KeptOut = new(StringComparer.Ordinal)
    {
        ["actors/restart-reentrant-two.kz"] = ("", ["kept out at actors/restart-reentrant-two.kz:38"]),
        ["actors/restart-reentrant-places.kz"] = (" (2 calls)", ["kept out at actors/restart-reentrant-places.kz:25 (2 calls)", "kept out at actors/restart-reentrant-places.kz:26"]),
        ["actors/restart-reentrant-one-place.kz"] = (" (2 calls)", []),
        ["actors/restart-reentrant-cap.kz"] = ("",
        [
            "kept out at actors/restart-reentrant-cap.kz:25",
            "kept out at actors/restart-reentrant-cap.kz:26",
            "kept out at actors/restart-reentrant-cap.kz:27",
            "kept out at actors/restart-reentrant-cap.kz:28",
            "kept out at actors/restart-reentrant-cap.kz:29",
            "kept out at actors/restart-reentrant-cap.kz:30",
            "kept out at actors/restart-reentrant-cap.kz:31",
            "kept out at actors/restart-reentrant-cap.kz:32",
            "kept out at actors/restart-reentrant-cap.kz:33",
            "kept out at actors/restart-reentrant-cap.kz:34",
            "... and 2 more",
        ]),
    };

    /// <summary> U63, U25: the cases whose process ends with a <c>deadlock</c> that names its loop, layer 3's that a policy escalates
    /// to the top-level code, each with the loop's text below its error line, each line's chain ID as the placeholder of <see
    /// cref="Chains"/>. The walk at U18's end (U64) finds a loop in no case: the cases whose loop a crash closed raise <c>deadlock</c>
    /// at the supervisor's call since the crash follows the line too (U61).
    /// </summary>
    private static readonly Dictionary<string, string> LoopTexts = new(StringComparer.Ordinal)
    {
        ["actors/waitline-escalate.kz"] = "Right#2 waits at actors/waitline-escalate.kz:18 on Left#1 in chain <chain>\n" +
            "Left#1 waits at actors/waitline-escalate.kz:10 on Right#2 in chain <chain>",
        ["actors/waitline-vouch.kz"] = "Right#2 waits at actors/waitline-vouch.kz:20 on Left#1 in chain <chain>\n" +
            "Left#1 waits at actors/waitline-vouch.kz:12 on Right#2 in chain <chain>",
    };

    /// <summary> X15: the cases of a <c>TextBuilder</c> of a negative capacity, each with the line under its <c>index-out-of-range</c>
    /// line that names the capacity, as X10's line names a position (section 12; assumed: the words of the
    /// line), and of a negative count of a member, read as a negative capacity is, with the name C# gives the parameter (assumed: the
    /// reading and the name).
    /// </summary>
    internal static readonly Dictionary<string, string> CapacityLines = new(StringComparer.Ordinal)
    {
        ["strings/text-builder-negative-capacity.kz"] = "capacity -1 is negative",
        ["strings/text-builder-append-repeat-negative.kz"] = "repeatCount -1 is negative",
        ["strings/text-builder-insert-repeat-negative.kz"] = "count -1 is negative",
        ["strings/text-builder-ensure-capacity-negative.kz"] = "capacity -1 is negative",
        ["values/list-room-negative.kz"] = "capacity -1 is negative",
        ["values/map-room-negative.kz"] = "capacity -1 is negative",
    };

    /// <summary>T43, T44: the cases of a function on a number type that has no answer, each with the line under its <c>invalid-input</c> line that says what was wrong.</summary>
    internal static readonly Dictionary<string, string> RefusedLines = new(StringComparer.Ordinal)
    {
        ["types/math-clamp-bounds.kz"] = "the low bound 2 of `Clamp` is above its high bound 1",
        ["types/math-pow-negative.kz"] = "the exponent -1 of `Pow` is negative",
        ["types/math-root-negative.kz"] = "the number -4 of `Sqrt` is negative",
        ["types/math-round-digits.kz"] = "the digits 16 of `Round` are not from 0 to 15",
        ["types/math-sign-of-none.kz"] = "the number of `Sign` is NaN",
    };

    /// <summary>
    /// K20: the cases whose <c>static</c> field's initial value reads the field itself or waits, where only the run finds it, each with the line
    /// under its error line, which names the fields on the way or the field that is computed (issue K1299).
    /// </summary>
    internal static readonly Dictionary<string, string> FirstReadLines = new(StringComparer.Ordinal)
    {
        ["classes/static-first-read-reentry.kz"] = "`Bounds.Low` is read while its initial value is computed: Bounds.Low, Bounds.High, Bounds.Low",
        ["classes/static-first-read-waits-at-run-time.kz"] = "the initial value of `Start.At` only computes, and this code waits",
        ["actors/static-first-read-waits-behind-interface.kz"] = "the initial value of `Start.At` only computes, and this code waits",
    };

    /// <summary>U63, U64: a case whose <c>deadlock</c> names its loop below its error line, by its <c>rules:</c> line. A case of U64
    /// that names U22 too is U64's loop that a call an actor's start keeps out closes, whose error names that call's place and no
    /// loop (U22).</summary>
    internal static bool NamesALoop(CaseHeader header) => CaseRunner.NamesALoop(header);

    /// <summary>U72: a case whose call ended by <c>fail</c>, whose error says on the line below that the actor goes on (<see cref="GoesOn"/>).</summary>
    internal static bool EndedByFail(CaseHeader header) => header.ErrorId == "callee-crashed" && header.Rules.Contains("U72");

    internal const string GoesOn = "the code that ran for this call crashed, and the actor that ran it goes on";

    public static TheoryData<string> RunnableCases()
    {
        var data = new TheoryData<string>();
        foreach (var file in CorpusTests.CaseFiles().Where(IsBuilt))
        {
            data.Add(file);
        }

        return data;
    }

    /// <summary>Whether a build takes a case, by its header: one that runs, or whose error the build raises once clang refuses the program.</summary>
    internal static bool IsBuilt(string relativePath) =>
        Header(relativePath) is var header && (header.Expectation != Expectation.Error || CorpusTests.BuildIds.Contains(header.ErrorId!));

    private static CaseHeader Header(string relativePath, [CallerMemberName] string test = "") => CorpusTests.HeaderOf(relativePath, test);

    /// <summary>The program of a case the checker reads in full and the emitter lays out; else null, with what the emitter said, or null where the checker said <c>not supported</c>.</summary>
    private (EmittedProgram? Program, string? NotSupported) Emit(string relativePath, CaseHeader header, CheckedRuntime? runtime = null, bool release = false)
    {
        var path = Path.Combine(CorpusTests.Root, "corpus", relativePath);
        var source = SourceText.FromBytes(relativePath, File.ReadAllBytes(path), out _)!.From(path); // S43: the files a case takes in stand beside it
        // Y11, chapter 0: a case that runs its tests runs with the seed 0, and one marked `// threads: 1` with its ready actors first in,
        // first out, which the build gives, on Linux and on Windows alike
        var compilation = Builder.Compile(source, header.Grants, runtime ?? toolchain.Runtime, testBuild: !release && header.Build != BuildKind.Release, tests: header.Tests, ordered: header.OneThread);
        Assert.False(compilation.Diagnostics.HasErrors, $"{relativePath}: the compiler refuses a case that expects a run: {string.Join("; ", compilation.Diagnostics.Sorted)}");
        if (compilation.Program is { } program)
        {
            Assert.DoesNotContain(compilation.Diagnostics.Items, d => d.Kind != DiagnosticKind.Warning); // H5: a lint builds the program
            return (program, null);
        }

        if (CheckerSaysNotSupported(source, header))
        {
            return (null, null);
        }

        return (null, Assert.Single(compilation.Diagnostics.Items).Message); // the emitter says one
    }

    private static bool CheckerSaysNotSupported(SourceText source, CaseHeader header)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Syntax.Parser.Parse(source, diagnostics);
        Semantics.Checker.Check(tree, diagnostics, header.Grants, CorpusTests.StdChecker.Value); // W1: as a build reads it
        return diagnostics.HasNotSupported;
    }

    /// <summary>
    /// The built cases that this class runs, every second one of <see cref="RunnableCases"/>, while <see cref="RunTestsBeside"/> runs the others: a class runs its
    /// tests one after another and classes run beside one another, and all the cases in one class were 95 % of the time of its part of the suite
    /// (knowledge/a-suite-grows-into-its-timeout.md).
    /// </summary>
    public static TheoryData<string> CasesHere() => EverySecond(0);

    /// <summary>The built cases <see cref="RunTestsBeside"/> runs.</summary>
    public static TheoryData<string> CasesBeside() => EverySecond(1);

    private static TheoryData<string> EverySecond(int first)
    {
        var data = new TheoryData<string>();
        foreach (var file in CorpusTests.CaseFiles().Where(IsBuilt).Where((_, at) => at % 2 == first))
        {
            data.Add(file);
        }

        return data;
    }

    [Fact]
    public void The_two_classes_that_run_the_built_cases_run_each_of_them_once()
    {
        static List<string> Files(TheoryData<string> rows) => [.. rows.Cast<object[]>().Select(row => (string)row[0])];
        List<string> here = Files(CasesHere()), beside = Files(CasesBeside()), all = Files(RunnableCases());
        Assert.InRange(here.Count - beside.Count, 0, 1);
        Assert.True(all.Count >= RunFloor, $"only {all.Count} cases are built");
        Assert.Equal(all.Order(StringComparer.Ordinal), here.Concat(beside).Order(StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(CasesHere))]
    public void A_built_case_runs_as_its_header_says(string relativePath) => RunCase(relativePath, toolchain.Runtime, string.Empty);

    /// <summary> U35, section 6: the cases of a crash and its log line, its escalation, its restart after its pause, the end of a supervisor's children, the blocks
    /// of <c>on crash</c>, <c>attempt</c> and <c>per node</c> and the statements of a <c>parallel</c> block (Z1, Z6, Z7), those a <c>within</c> block's deadline
    /// stops among them (Z15), and the files whose heap a crash frees, which the thread that frees it closes (S5, issue K799), run on four worker threads, where a
    /// crash, an end, a restart and a block's decision hold only the actors they touch and a crash that passes up reaches its supervisor as a signal (the runtime's
    /// <c>HeldAlone</c>, <c>Signaled</c>), and held to their headers as on one thread; no case marked <c>// threads: 1</c> stands among them, since its header asks
    /// for one thread (chapter 0), so that <c>actors/restart-reentrant.kz</c>, whose loop the <c>deadlock</c> names, runs on one thread alone. The <c>deadlock</c>
    /// of the top-level code and of a loop on worker threads is <see cref="ThreadsTests"/>'s. A build for Windows runs them on four worker threads as a build for
    /// Linux does (U35; section 6).
    /// </summary>
    public static TheoryData<string> CrashPathCases => new(
        "actors/crash-log-line.kz", "actors/crash-restarts-fresh.kz", "actors/crash-restart-limit.kz",
        "actors/crash-escalate-root.kz", "actors/crash-stop.kz", "actors/crash-in-constructor-at-restart.kz",
        "actors/crash-waiter.kz", "actors/block-stop.kz", "actors/block-throw-root.kz",
        "actors/block-escalate-root.kz", "actors/block-escalate-twice.kz", "actors/block-escalate-reason.kz", "parallel/crash-escalate-root.kz", "actors/attempt-success.kz", "actors/attempt-crash.kz", "actors/attempt-nested.kz",
        "actors/per-node-child.kz", "actors/per-node-restart.kz", "actors/per-node-escalate.kz",
        "actors/block-reason.kz", "actors/block-type.kz", "actors/block-sample.kz", "actors/block-reason-atomic-order.kz",
        "parallel/crash.kz", "parallel/crash-in-attempt.kz", "parallel/leave-lets-go.kz", "parallel/spawn-ends.kz",
        "parallel/crash-before-case.kz", "parallel/deadline-loop.kz", "parallel/deadline-nested.kz",
        "system/crash-closes-file.kz", "system/parallel-file-crash.kz");

    [Theory]
    [MemberData(nameof(CrashPathCases))]
    public void A_case_of_a_crash_runs_as_its_header_says_on_four_worker_threads(string relativePath) =>
        RunCase(relativePath, toolchain.Runtime, "-threads", threads: "4");

    /// <summary>
    /// U35, section 2: the cases of <see cref="CrashPathCases"/> built for release, the runtime with them, and run on four worker threads, held
    /// to their headers but for the trace, whose frames a release build puts into one another. LLVM reads the address of a thread's storage once
    /// for a function, so that a function that a switch of stacks goes on in on another thread reads the storage of the first: the escalation of a
    /// block to the top-level code ended every released program so with the system's signal, and every test build as its header says (issue K1160).
    /// </summary>
    [Theory]
    [MemberData(nameof(CrashPathCases))]
    public void A_case_of_a_crash_built_for_release_runs_as_its_header_says_on_four_worker_threads(string relativePath) =>
        RunCase(relativePath, toolchain.Runtime, "-released", threads: "4", release: true);

    [Theory]
    [MemberData(nameof(CasesHere))]
    public void A_built_case_runs_as_its_header_says_where_no_freed_block_can_be_read(string relativePath) =>
        RunCase(relativePath, ListTests.Fenced, "-fenced", NotFenced.ContainsKey(relativePath), part: TwoParts);

    /// <summary>
    /// The characters of functions a part of the fenced builds holds, of about 2 MB that the smallest program has with the runtime and <c>std/</c>: two parts for most
    /// cases, so that the corpus runs compiled in one part and in several (section 2, issue K1233).
    /// </summary>
    private const int TwoParts = 1_200_000;

    private void RunCase(string relativePath, CheckedRuntime runtime, string suffix, bool buildOnly = false, string? threads = null, bool release = false, int part = IrParts.Size)
    {
        if (NotBuiltHere(relativePath))
        {
            return; // R16: the link of a build for Windows refuses the name of Linux's C library, and one for Linux a name of kernel32
        }

        var header = Header(relativePath);
        var (program, notSupported) = Emit(relativePath, header, runtime, release);
        if (program is null)
        {
            if (notSupported is not null)
            {
                Assert.True(NotEmitted.TryGetValue(relativePath, out var listed) && listed == notSupported, $"{relativePath}: the emitter says `{notSupported}`, and the case is not listed with those words");
            }

            return;
        }

        var name = relativePath.Replace('/', '_').Replace(".kz", "", StringComparison.Ordinal) + suffix;
        if (header.Expectation == Expectation.Error)
        {
            var refused = Assert.Throws<AsmRefusedException>(() => toolchain.Build(program, name)); // the build's error (CorpusTests.BuildIds)
            Assert.Equal([(header.ErrorId!, header.ErrorLine)], refused.Refused.Select(d => (d.Id, d.Line)).ToList());
            return;
        }

        var executable = toolchain.Build(program, name, part);
        if (buildOnly || NotRun(header))
        {
            return;
        }

        // the trace on, as a program runs where nobody set KURZ_TRACE; the log line of a crash left out in a case of a crash (E3); a case's
        // `threads: 1` line (chapter 0) asks for one thread, first in, first out (section 6), which `KURZ_THREADS` set to 1 gives (U35;
        // section 6), whatever count the run sets of its own (`CrashPathCases`), the header winning; every other case runs on the count the
        // run sets, or with `KURZ_THREADS` taken away, the runner's own among them, on the count the build gives
        threads = header.OneThread ? "1" : threads;
        if (header.Tests)
        {
            TestCase(relativePath, header, program, executable, threads);
            return;
        }

        var (code, output, written) = threads is null ? Toolchain.Run(executable, null) : Toolchain.Run(executable, null, threads);
        var all = CaseRunner.LeftOut(written, header);
        // U63, U64: in a case that names its loop, a chain's ID, which a thread draws at random (U17), stands in the header as `<chain>`
        var printed = NamesALoop(header) ? output.Select(l => Chains(l)).ToList() : output;
        Assert.True(!OnTheSystem.TryGetValue(relativePath, out var given) || header.OutputLines.SequenceEqual(printed), $"{relativePath} stands on {given}, and printed: {string.Join(" | ", printed)}");
        Assert.Equal(header.OutputLines, printed);
        // Y13: the verdict `kurz test` gives the case, which holds the header alone; what the suite holds beside the header stands under it
        Assert.Empty(CaseRunner.Ended(header, relativePath, code, string.Concat(output.Select(l => l + "\n")), all));
        if (header.Expectation == Expectation.Output)
        {
            return;
        }

        var (error, trace) = TraceTests.Split(all);
        var line = $"error: {header.ErrorId} at {relativePath}:{header.ErrorLine}";
        if (header.ErrorId is ErrorIds.Thrown or ErrorIds.CheckFailed or ErrorIds.ContractFailed)
        {
            Assert.StartsWith(line + ":\n", error, StringComparison.Ordinal);
            Assert.True(Toolchain.Lines(error).Count >= 2, $"{relativePath}: no text below the error line: {error}");
        }
        else if (header.ErrorId == ErrorIds.NotCharBoundary)
        {
            // the error lines alone: the trace was split off above and is held below
            Assert.Matches($"^{Regex.Escape(line)}:\nbyte [0-9]+ is inside a code point\n$", error);
        }
        else if (CapacityLines.TryGetValue(relativePath, out var capacity))
        {
            // X15: the capacity on the line under the error line, as X10's position stands
            Assert.Equal($"{line}:\n{capacity}\n", error);
        }
        else if (RefusedLines.TryGetValue(relativePath, out var refused))
        {
            Assert.Equal($"{line}:\n{refused}\n", error);
        }
        else if (FirstReadLines.TryGetValue(relativePath, out var way))
        {
            Assert.Equal($"{line}:\n{way}\n", error);
        }
        else if (EndedByFail(header))
        {
            Assert.Equal($"{line}:\n{GoesOn}\n", error);
        }
        else if (KeptOut.TryGetValue(relativePath, out var kept))
        {
            Assert.Equal(line + kept.Calls + ":\n" + string.Concat(kept.Under.Select(u => u + "\n")), error);
        }
        else if (header.ErrorId == ErrorIds.InvalidInput)
        {
            // U40, U41: the bound of zero or less on the line below, written as a duration's text is (assumed); J16, K1: a cache's
            // computed bound or time of zero or less, its name in the text
            Assert.Matches($"^{Regex.Escape(line)}:\n(the bound of `within` is -?[0-9a-z]+; a bound is positive|the bound of the cache `[A-Za-z0-9_]+` is -?[0-9]+; a bound is positive|the (time to live|idle time) of the cache `[A-Za-z0-9_]+` is -?[0-9a-z]+; a duration of a cache is positive)\n$", error);
        }
        else if (NamesALoop(header))
        {
            // U63, U64: the loop's text below the error line, each line's chain ID as one placeholder
            Assert.True(LoopTexts.TryGetValue(relativePath, out var loop), $"{relativePath}: a `deadlock` of U63 or U64 with no text of its loop listed");
            Assert.Equal($"{line}:\n{loop}\n", Chains(error));
        }
        else
        {
            Assert.Equal(line + "\n", error);
        }

        if (!release)
        {
            var (first, last) = OwnTraces.TryGetValue(relativePath, out var own) ? own : (header.ErrorLine, "main");
            TraceTests.AssertTrace(trace, $"{relativePath}:{first}", header.Build != BuildKind.Release, last);
        }

        Assert.Equal(1, code);
    }

    /// <summary>
    /// Y2, Y3, Y12, Y18, E3: a case under <c>kurz test</c>, its program's tests run as the command runs them with no option, each in a
    /// process of its own, a skipped one in none (<see cref="TestRunner.Write"/>), with the seed 0 and the trace on, the case's count of
    /// threads given each process, in the directory of its build: the header's lines hold the blocks and the counts, with the log line of
    /// each crash that a case of a crash leaves out (<see cref="LeftOut"/>) taken out of the standard error each test's block shows, and the
    /// run's exit code is 1 where a case throws or its header's output holds a skipped test's line, since a skip fails a run that has no
    /// <c>--allow-skips</c>, which no header names (Y3; chapter 12, assumed there), else 0; a case that throws names the id and the place of
    /// the words under the first <c>FAILED</c> line.
    /// </summary>
    private static void TestCase(string relativePath, CaseHeader header, EmittedProgram program, string executable, string? threads)
    {
        var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = null, ["KURZ_LOG"] = null, ["KURZ_THREADS"] = threads };
        using var text = new StringWriter();
        var code = TestRunner.Write(executable, program.Tests, relativePath, 0, Environment.ProcessorCount, Path.GetDirectoryName(executable), environment, TestOptions.None, text,
            result => result with { Error = CaseRunner.LeftOut(result.Error, header) }, values: program.RunValues);
        Assert.Empty(CaseRunner.Tested(header, relativePath, code, text.ToString()));
    }

    [Fact]
    public void At_least_the_floor_of_cases_are_built_and_run()
    {
        // the positive control of the theory: its run branch runs for at least this many cases
        var run = 0;
        foreach (var relativePath in CorpusTests.CaseFiles())
        {
            var header = Header(relativePath);
            if (!NotBuiltHere(relativePath) && header.Expectation != Expectation.Error && !NotRun(header) && Emit(relativePath, header).Program is not null)
            {
                run++;
            }
        }

        output.WriteLine($"{run} cases are built and run, the floor is {RunFloor}"); // the count, which a part of the suite in CI shows of a green run too (issue K756)
        Assert.True(run >= RunFloor, $"only {run} cases are built and run, the floor is {RunFloor}");
    }

    [Fact]
    public void Every_listed_case_exists_expects_a_run_and_is_where_its_list_says()
    {
        // a stale entry would excuse a case from its run: one the emitter lays out, or one the checker never hands it
        foreach (var (relativePath, construct) in NotEmitted)
        {
            var header = Header(relativePath);
            Assert.NotEqual(Expectation.Error, header.Expectation);
            var (program, notSupported) = Emit(relativePath, header);
            Assert.True(program is null && notSupported == construct, $"{relativePath}: listed as `{construct}`, and the emitter {(program is null ? notSupported is null ? "is never asked: the checker does not read the case" : $"says `{notSupported}`" : "lays it out")}");
        }

        // a case listed as one of Linux's C library expects a run, declares a function of the C library through `extern "C"` and is
        // laid out by a build for Windows, so that the list keeps from the link of Windows no case but one that link refuses (R16)
        Assert.NotEmpty(LinuxCCases);
        var windows = Builder.CheckRuntime(Target.Windows);
        foreach (var relativePath in LinuxCCases)
        {
            var header = Header(relativePath);
            var declares = File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", relativePath)).Contains("extern \"C\" {", StringComparison.Ordinal);
            Assert.True(header.Expectation != Expectation.Error && header.RunsOn == "linux" && declares && Emit(relativePath, header, windows).Program is not null, $"{relativePath}: listed as a case of Linux's C library, and it expects no run, names no Linux, declares no function of the C library or is not laid out for Windows");
        }

        // and one listed as a case of kernel32 the same the other way round, its `system:` line naming Windows
        Assert.NotEmpty(WindowsCCases);
        var linux = Builder.CheckRuntime(Target.Linux);
        foreach (var relativePath in WindowsCCases)
        {
            var header = Header(relativePath);
            var declares = File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", relativePath)).Contains("extern \"C\" {", StringComparison.Ordinal);
            Assert.True(header.Expectation != Expectation.Error && header.RunsOn == "windows" && declares && Emit(relativePath, header, linux).Program is not null, $"{relativePath}: listed as a case of kernel32, and it expects no run, names no Windows, declares no function through `extern \"C\"` or is not laid out for Linux");
        }

        // a case listed with a trace of its own is a `throws` case the run runs, but on a system whose build says
        // `not supported` to it, as the list of cases not emitted holds it (the loop of that list checks the refusal)
        Assert.NotEmpty(OwnTraces);
        foreach (var (relativePath, _) in OwnTraces)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation == Expectation.Throws, $"{relativePath}: listed with a trace of its own, and it is no `throws` case");
            if (NotEmitted.ContainsKey(relativePath))
            {
                continue;
            }

            Assert.True(!NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed with a trace of its own, and the run does not run it as a `throws` case");
        }

        // a case listed as one that stands on the system expects an output and reads the file its entry names
        Assert.NotEmpty(OnTheSystem);
        foreach (var (relativePath, given) in OnTheSystem)
        {
            var read = given[1..given.IndexOf('`', 1)];
            Assert.True(Header(relativePath).Expectation == Expectation.Output && File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", relativePath)).Contains(read, StringComparison.Ordinal), $"{relativePath}: listed as a case that stands on {given}, and it expects no output or reads no `{read}`");
        }

        // a case listed with calls kept out is a `throws` case of `deadlock` the run runs
        Assert.NotEmpty(KeptOut);
        foreach (var (relativePath, _) in KeptOut)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation == Expectation.Throws && header.ErrorId == "deadlock" && !NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed with calls kept out, and the run does not run it as a `throws` case of `deadlock`");
        }

        // a case listed with its capacity line is a `throws` case of `index-out-of-range` the run runs
        Assert.NotEmpty(CapacityLines);
        foreach (var (relativePath, _) in CapacityLines)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation == Expectation.Throws && header.ErrorId == ErrorIds.IndexOutOfRange && !NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed with its capacity line, and the run does not run it as a `throws` case of `index-out-of-range`");
        }

        // a case listed with the line that says what was wrong is a `throws` case of `invalid-input` the run runs
        Assert.NotEmpty(RefusedLines);
        foreach (var (relativePath, _) in RefusedLines)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation == Expectation.Throws && header.ErrorId == ErrorIds.InvalidInput && !NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed with the line under its error, and it is no case of `invalid-input` that the run runs");
        }

        // a case listed with the line of a field's first read is a `throws` case of one of its two errors the run runs
        Assert.NotEmpty(FirstReadLines);
        foreach (var (relativePath, _) in FirstReadLines)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation == Expectation.Throws && header.ErrorId is "static-reentry" or "static-wait-at-run-time" && !NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed with the line of a field's first read, and the run does not run it as a `throws static-reentry` or `throws static-wait-at-run-time` case");
        }

        // a case listed with the text of its loop is a `throws deadlock` case of U63 or U64 the run runs, where the build
        // builds it (`NotEmitted`)
        Assert.NotEmpty(LoopTexts);
        foreach (var (relativePath, _) in LoopTexts)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation == Expectation.Throws && NamesALoop(header), $"{relativePath}: listed with the text of its loop, and it is no `throws deadlock` case of U63 or U64");
            if (NotEmitted.ContainsKey(relativePath))
            {
                continue;
            }

            Assert.True(!NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed with the text of its loop, and the run does not run it as a `throws deadlock` case of U63 or U64");
        }

        // a case listed as run under the plain allocator alone is one the plain run runs
        Assert.NotEmpty(NotFenced);
        foreach (var (relativePath, why) in NotFenced)
        {
            var header = Header(relativePath);
            Assert.True(header.Expectation != Expectation.Error && !NotRun(header) && Emit(relativePath, header).Program is not null, $"{relativePath}: listed as run under the plain allocator alone ({why}), and the plain run does not run it");
        }

        // a `system:` line stands on a case that expects a run and that the emitter lays out, where it keeps a run from the other system
        var named = 0;
        foreach (var relativePath in CorpusTests.CaseFiles())
        {
            var header = Header(relativePath);
            if (header.RunsOn is { } system)
            {
                named++;
                Assert.True(header.Expectation != Expectation.Error && Emit(relativePath, header).Program is not null, $"{relativePath}: its `system:` line names {system}, and the case is no run the emitter lays out");
            }
        }

        Assert.True(named >= 2, $"only {named} cases name a system");
    }

    [Fact]
    public void The_runner_leaves_out_the_log_line_of_a_crash_alone_and_in_a_case_of_a_crash_alone()
    {
        // E3: a case that names a rule of a crash, U19 to U34, U46 to U50, U71, U72, Z7 or Z15, shows its output without the line of each
        // crash, and one that expects `call-timeout` without the line of a crash by it; a line of another category
        // or level stays, and so does the line of a crash in a case that names none of those rules, so that each turns its case red; the
        // crash's span of P8 holds its chain, or the type alone where the crash carries none, and a line an actor writes stays
        const string crash = "2026-11-16T10:00:00.000Z Error Shop{chain=4bf92f35a1b2c3d4e5f60718293a4b5c}: Kurz.Actor: Shop#1 crashed: thrown \"no stock\" at shop.kz:3\n";
        const string limit = "2026-11-16T10:00:00.000Z Error Boss: Kurz.Actor: Boss#1 crashed: restart-limit at shop.kz:9\n";
        const string other = "2026-11-16T10:00:00.000Z Error shop: paid order.Id=17\n";
        const string actor = "2026-11-16T10:00:00.000Z Error Shop{chain=4bf92f35a1b2c3d4e5f60718293a4b5c}: Shop: paid order.Id=17\n";
        const string warning = "2026-11-16T10:00:00.000Z Warning Shop{chain=4bf92f35a1b2c3d4e5f60718293a4b5c}: Kurz.Actor: Shop#1 crashed: thrown \"no stock\" at shop.kz:3\n";
        Assert.Equal(other + actor + warning, LeftOut(crash + other + limit + actor + crash + warning, ["U24"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["V1", "U19"]));
        Assert.Equal(string.Empty, LeftOut(crash.Replace("}: Kurz", " branch=0000000300000003}: Kurz", StringComparison.Ordinal), ["U19"]));
        Assert.NotEqual(string.Empty, LeftOut(crash.Replace("}: Kurz", " branch=3}: Kurz", StringComparison.Ordinal), ["U19"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["U34"]));
        Assert.Equal(crash, LeftOut(crash, ["U18"]));
        Assert.Equal(crash, LeftOut(crash, ["U35"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["U46"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["U50"]));
        // a case that expects `call-timeout` leaves out the line of a crash by it, whatever its rules name, since its deadline ends the callee's
        // wait too (U37), and no line of another crash, a thrown text that holds the same words among them (issue K1373)
        var cut = crash.Replace("thrown \"no stock\"", "call-timeout", StringComparison.Ordinal);
        var quoted = crash.Replace("no stock", "b: Kurz.Actor: c crashed: call-timeout at d", StringComparison.Ordinal);
        Assert.Equal(cut, LeftOut(cut, ["U37"]));
        Assert.Equal(cut, LeftOut(cut, ["S28"]));
        Assert.Equal(crash + limit + quoted, LeftOut(crash + cut + limit + cut + quoted, ["S28"], cuts: true));
        Assert.Equal(string.Empty, LeftOut(crash + cut, ["U20"], cuts: true));
        // a crash line of another thread that starts inside a line, as one did while the runtime wrote an error line in pieces (issue K765), is
        // left out there too, and the error line it split stands whole again
        Assert.Equal("error: call-timeout at shop.kz:15\n  at main in shop.kz:15\n",
            LeftOut("error: call-timeout at shop.kz:" + cut + "15\n  at main in shop.kz:15\n", ["U36"], cuts: true));
        Assert.Equal(crash, LeftOut(crash, ["U36"]));
        Assert.Equal(crash, LeftOut(crash, ["U45"]));
        Assert.Equal(crash, LeftOut(crash, ["U51"]));
        Assert.Equal(crash, LeftOut(crash, ["U70"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["U71"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["U72"]));
        Assert.Equal(crash, LeftOut(crash, ["U73"]));
        Assert.Equal(crash, LeftOut(crash, ["P3"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["Z7"]));
        Assert.Equal(string.Empty, LeftOut(crash, ["Z15"]));
        Assert.Equal(crash, LeftOut(crash, ["Z6"]));
        Assert.Equal(crash, LeftOut(crash, ["Z14"]));
    }

    [Fact]
    public void The_runner_reads_a_chain_ID_of_32_lowercase_hexadecimal_digits_at_a_line_end_alone_as_the_placeholder()
    {
        // U63: the ID of a chain differs on every run, so the runner holds the text of a `deadlock` with each line's ID as one
        // placeholder; an ID of 31 or 33 digits, with an uppercase digit, or with more on its line stays, so that its case turns red
        const string id = "0123456789abcdef0123456789abcdef";
        Assert.Equal("error: deadlock at a.kz:3:\nA#1 waits at a.kz:3 on B#2 in chain <chain>\nB#2 waits at a.kz:7 on A#1 in chain <chain>\n",
            Chains($"error: deadlock at a.kz:3:\nA#1 waits at a.kz:3 on B#2 in chain {id}\nB#2 waits at a.kz:7 on A#1 in chain {id}\n"));
        foreach (var other in new[] { id[1..], id + "0", "0123456789ABCDEF0123456789abcdef", id + " " })
        {
            Assert.Equal($"A#1 waits at a.kz:3 on B#2 in chain {other}\n", Chains($"A#1 waits at a.kz:3 on B#2 in chain {other}\n"));
        }

        // U17: a branch that is not the chain's first, 16 digits behind the ID, is read so too
        Assert.Equal("A#1 waits at a.kz:3 on B#2 in chain <chain> branch <branch>\n", Chains($"A#1 waits at a.kz:3 on B#2 in chain {id} branch {id[..16]}\n"));
        Assert.Equal($"A#1 waits at a.kz:3 on B#2 in chain {id} branch 12\n", Chains($"A#1 waits at a.kz:3 on B#2 in chain {id} branch 12\n"));
    }

    [Fact]
    public void A_case_whose_system_line_names_another_system_is_built_and_not_run()
    {
        // chapter 0: the `system:` line names the one system a case runs on, which the runner follows in place of a list of its own
        string[] linux = ["outcomes/stack-overflow.kz", "actors/crash-overflow-restarts.kz"];
        var here = OperatingSystem.IsWindows() ? "windows" : "linux";
        var there = OperatingSystem.IsWindows() ? "linux" : "windows";
        foreach (var relativePath in linux)
        {
            var header = Header(relativePath);
            Assert.Equal("linux", header.RunsOn);
            Assert.Equal(OperatingSystem.IsWindows(), NotRun(header));
            Assert.False(NotRun(header with { RunsOn = here }));
            Assert.True(NotRun(header with { RunsOn = there }));
            Assert.False(NotRun(header with { RunsOn = null }));
            Assert.True(NotRun(header, null)); // a machine of a system the line has no name for runs no case that names one
        }
    }
}
