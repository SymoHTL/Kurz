using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// The command <c>kurz</c> (design record, section 2). <c>kurz --version</c> writes on standard output
/// one line, the compiler's version, the major release of LLVM it pins and the clang it found with
/// that clang's release, as <c>rustc -V</c> writes one; <c>kurz --version --verbose</c> writes them on
/// lines of their own, as <c>rustc -vV</c> does (the owner, 2026-10-23). Both exit with 0; where the
/// search refused the clang it found, or found none, they write what they know before the clang, the
/// failure on standard error in the form of the record's failures of the command (<c>error:</c>, then
/// indented <c>note:</c> and <c>help:</c> lines), and exit with 1.
/// <c>kurz build [--release] [--lines] [--cpu name] [--report] [--timings] [--fine-timers] file.kz [-o output]</c> builds the program for the machine that builds, the test build unless
/// <c>--release</c> says otherwise, a release build with the line tables a test build has where <c>--lines</c> says so (the owner,
/// 2026-10-29, "build, run and exec"), for the baseline of the machine's architecture, or for the CPU <c>--cpu</c> names as clang knows
/// it, <c>native</c> the machine's own, which clang gets as rustc passes <c>-C target-cpu</c> and whose sets make their tests constants
/// (section 2; R18; the owner, 2026-11-01, "--cpu on build, run and exec"; a CPU clang does not know is a failure of the command's own),
/// into the executable beside the source, named after it, <c>hello.exe</c> on Windows, or where
/// <c>-o</c> says, written over an executable that is there; it refuses to write over the source or a directory. A program the
/// compiler refuses gets its lines on standard error, <c>hello.kz:3: &lt;id&gt;: &lt;text&gt;</c> or
/// <c>hello.kz:3: not supported: &lt;text&gt;</c>, and no executable; that, and every failure of the command's own, exits with 1. With
/// <c>--report</c>, a build that succeeded writes the build report on standard output, a line for each <c>cache</c> declaration and
/// nothing more, the report's other contents being unbuilt (J16; record section 9, the owner, 2026-12-09, issue 713, comment 7544168498,
/// K3; assumed: the flag of <c>build</c> alone, standard output and the line's form). With <c>--timings</c>, a build that succeeded writes
/// on standard output, after the lines of <c>--report</c>, the wall time of each of its seven phases and their total (<see cref="Timings"/>),
/// for which clang is called twice, and a build that failed writes its error and no time (section 2, the owner, 2026-12-03, the flag and its
/// phases, and 2026-12-11, issue 760, comment 7624032298, Q1 to Q3; assumed there: the flag of <c>build</c> alone, once, where
/// <c>--release</c> stands, and a write of the times that fails ignored). With <c>--fine-timers</c>, a build for Windows makes a
/// program that asks the system for the finest period of its timer at its start, and a build for another target is the build without
/// the flag (section 6, the owner, 2026-12-12, issue 775, comment 7649853468, Q6a; assumed there: the flag of <c>build</c> alone, once,
/// where <c>--release</c> stands, and its spelling). The
/// command grants a program neither <c>raw</c> nor <c>native</c> (R7, R16). With <c>--warnings-as-errors</c>, on <c>build</c>, <c>run</c>,
/// <c>exec</c> and <c>test</c>, a lint no mark silences (E5) fails the build as an error does: its line is written as an error's,
/// <c>hello.kz:3: md5-insecure: &lt;text&gt;</c>, no program is built and the command exits with 1 (E8; section 12, the owner, 2026-12-04,
/// issue 736, comment 7407329705, "One flag for every lint" and "--warnings-as-errors"). <c>kurz run [--release] [--lines] [--cpu name] file.kz</c> builds the file
/// and runs it, and <c>kurz exec [--release] [--lines] [--cpu name] "program text"</c> builds its argument, whose lines are named <c>exec</c>, and runs
/// it, each in a place of its own (<see cref="Place"/>), which it removes after the run, with the places a run cut short left removed at its
/// start; the program takes the words after <c>--</c> and the command's streams (<see cref="Processes.Run"/>), and the command ends with the
/// program's exit code. <c>kurz test [--release] [--lines] [--cpu name] [--warnings-as-errors] [--seed N] [--jobs N] [--filter part]
/// [--only tag]... [--exclude tag]... [--allow-skips] [--format text|json] file.kz</c> builds the file's tests in place
/// of its top-level code once and starts the program once for each test the options pick that writes no <c>skip</c>, at most
/// <c>--jobs</c> at a time, with no words for it, under the seed <c>N</c> or a new one (Y11), each test held to its bound of time, writes a
/// block or an event of JSON for each picked test in the order of the file and the counts, and ends with 0 where no test failed and none
/// was skipped, or <c>--allow-skips</c> is given, else 1 (chapter 20, Y2 to Y5, Y11, Y12, Y16, Y18; <see cref="TestFile"/>,
/// <see cref="Tested"/>). <c>kurz runtime-ir [--release] -o file.ll</c> writes the IR of the runtime of
/// the machine's target and of <c>std/</c>, as a test build or a release build emits them, for the compiler written in Kurz, which joins its
/// own IR to them, and with <c>--object file.o</c> also an object of it, compiled once, which that compiler links its own module to
/// (<see cref="RuntimeIr"/>). A
/// command line it cannot read gets the usage on standard error and the exit code 1.
/// </summary>
public static partial class Command
{
    /// <summary>What the command prints for a command line it cannot read.</summary>
    public const string Usage = "usage: kurz --version [--verbose]\n       kurz build [--release] [--lines] [--cpu <name>] [--warnings-as-errors] [--report] [--timings] [--fine-timers] [<file.kz or folder>] [-o <output>]\n"
        + "       kurz run [--release] [--lines] [--cpu <name>] [--warnings-as-errors] [<file.kz or folder>] [-- <argument>...]\n"
        + "       kurz exec [--release] [--lines] [--cpu <name>] [--warnings-as-errors] \"<program text>\" [-- <argument>...]\n"
        + "       kurz test [--release] [--lines] [--cpu <name>] [--warnings-as-errors] [--seed <N>] [--jobs <N>] [--filter <part>] [--only <tag>]... [--exclude <tag>]... [--allow-skips] [--format text|json] [<file.kz or folder>]\n"
        + "       kurz runtime-ir [--release] -o <file.ll> [--object <file.o>]\n"
        + "       run and exec pass the words after -- to the program\n"
        + "       a folder that holds project.kz is one program of its .kz files, and the current folder is taken where none is named\n";

    private const string OnThePath = " on the path";

    /// <summary>The compiler's version, from the assembly: the <c>Version</c> of <c>compiler/Directory.Build.props</c>.</summary>
    public static string CompilerVersion =>
        typeof(Command).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <summary>Runs the command line over the clang search of this process; the exit code.</summary>
    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error) =>
        Run(arguments, output, error, Clang.Find);

    /// <summary>Runs the command line with the clang search given; the exit code.</summary>
    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find) =>
        Run(arguments, output, error, find, Builder.HostTarget);

    /// <summary>As above, building for <paramref name="host"/>, the target of the machine, null where the runtime has none for it.</summary>
    internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host) =>
        Run(arguments, output, error, find, host, Place.Root);

    /// <summary>As above, with the directory of the places <paramref name="places"/> gives, null where there is none.</summary>
    internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places) =>
        Run(arguments, output, error, find, host, places, NewSeed);

    /// <summary>As above, with the new seed of <c>test</c> that <paramref name="draw"/> draws, null where the system's generator refused it.</summary>
    internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places, Func<ulong?> draw)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(draw);
        switch (arguments)
        {
            case ["build", ..]:
                return Build(arguments.Skip(1).ToList(), output, error, find, host);
            case ["run", ..]:
                return RunFile(arguments.Skip(1).ToList(), error, find, host, places);
            case ["exec", ..]:
                return Exec(arguments.Skip(1).ToList(), error, find, host, places);
            case ["test", ..]:
                return TestFile(arguments.Skip(1).ToList(), output, error, find, host, places, draw);
            case ["runtime-ir", ..]:
                return RuntimeIr(arguments.Skip(1).ToList(), error, find, host);
        }

        bool verbose;
        switch (arguments)
        {
            case ["--version"]:
                verbose = false;
                break;
            case ["--version", "--verbose"] or ["--verbose", "--version"]:
                verbose = true;
                break;
            default:
                error.Write(Usage);
                return 1;
        }

        var search = find();
        var clang = search.Found;
        output.Write(verbose
            ? $"kurz {CompilerVersion}\nLLVM version: {Clang.PinnedMajor}\n" + (clang is null ? string.Empty : $"clang: {clang.Path}\nclang version: {clang.Version}\n")
            : $"kurz {CompilerVersion} (LLVM {Clang.PinnedMajor}" + (clang is null ? string.Empty : $", clang {clang.Version} at {clang.Path}") + ")\n");
        if (clang is not null)
        {
            return 0;
        }

        error.Write(Failure(search));
        return 1;
    }

    private static int Build(List<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host)
    {
        var release = false;
        var lines = false;
        var fatal = false;
        var report = false;
        var timed = false;
        var fine = false;
        string? cpu = null;
        string? sourcePath = null;
        string? outputPath = null;
        for (var i = 0; i < arguments.Count; i++)
        {
            switch (arguments[i])
            {
                case "--release" when !release:
                    release = true;
                    break;
                case "--lines" when !lines:
                    lines = true;
                    break;
                case "--warnings-as-errors" when !fatal:
                    fatal = true;
                    break;
                case "--report" when !report:
                    report = true; // J16, K3
                    break;
                case "--timings" when !timed:
                    timed = true; // section 2, the owner, 2026-12-03
                    break;
                case "--fine-timers" when !fine:
                    fine = true; // section 6, the owner, 2026-12-12, Q6a
                    break;
                case "--cpu" when cpu is null && i + 1 < arguments.Count:
                    cpu = arguments[++i];
                    break;
                case "-o" when outputPath is null && i + 1 < arguments.Count:
                    outputPath = arguments[++i];
                    break;
                case var a when sourcePath is null && !a.StartsWith('-'):
                    sourcePath = a;
                    break;
                default:
                    error.Write(Usage);
                    return 1;
            }
        }

        if (ProgramPath.Of(sourcePath) is not { } program)
        {
            error.Write(Usage);
            return 1;
        }

        outputPath ??= program.Executable;
        if (program.Holds(outputPath))
        {
            error.Write($"error: the executable would be written over its source\n  note: both are {outputPath}\n  help: name another output with -o\n");
            return 1;
        }

        if (Directory.Exists(outputPath))
        {
            error.Write($"error: the output is a directory\n  note: {outputPath} is a directory\n  help: name a file with -o\n");
            return 1;
        }

        var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (outputDirectory is not null && !Directory.Exists(outputDirectory))
        {
            error.Write($"error: the output's directory does not exist\n  note: {outputDirectory} is not there\n  help: name a file in a directory that exists with -o\n");
            return 1;
        }

        if (host is not { } target)
        {
            error.Write(NoRuntime);
            return 1;
        }

        var reported = new List<string>();
        var timings = timed ? new Timings() : null;
        using var timing = Timings.On(timings);
        if (program.Read(error) is not { } source || Compile(source, target, release, lines, CpuOf(cpu, find, error), fatal, error, report: reported, fineTimers: fine) is not { } emitted)
        {
            return 1;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return 1;
        }

        var work = Directory.CreateTempSubdirectory("kurz-build-");
        try
        {
            if (!Built(emitted, clang, work.FullName, outputPath, source, error, split: timed))
            {
                return 1;
            }

            if (report)
            {
                output.Write(string.Concat(reported.Select(l => l + "\n"))); // J16, K3: after a build that succeeded
            }

            if (timings is not null)
            {
                WriteTimes(timings, output); // section 2: after a build that succeeded, after the lines of --report
            }

            return 0;
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    private static int RunFile(List<string> arguments, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places)
    {
        var release = false;
        var lines = false;
        var fatal = false;
        string? cpu = null;
        string? sourcePath = null;
        var (own, program) = AtDashes(arguments);
        for (var i = 0; i < own.Count; i++)
        {
            switch (own[i])
            {
                case "--release" when !release:
                    release = true;
                    break;
                case "--lines" when !lines:
                    lines = true;
                    break;
                case "--warnings-as-errors" when !fatal:
                    fatal = true;
                    break;
                case "--cpu" when cpu is null && i + 1 < own.Count:
                    cpu = own[++i];
                    break;
                case var p when sourcePath is null && !p.StartsWith('-'):
                    sourcePath = p;
                    break;
                default:
                    return Usage1(error);
            }
        }

        return ProgramPath.Of(sourcePath) is not { } named ? Usage1(error) : BuildAndRun(() => named.Read(error), program, release, lines, cpu, fatal, error, find, host, places);
    }

    /// <summary>
    /// <c>test</c>'s options, each once, before its file, as Y2 has them, with no word for the program: a test reads no <c>args</c>, so
    /// <c>--</c>, an argument and an option after the file are the usage's (Y2, F17, Y11). The build runs the program's tests and the command
    /// ends with its exit code, 0 where every test passed, else 1 (Y3, Q4). <c>--seed</c> takes a <c>ulong</c> in digits alone, any
    /// other value ending the command before its build with <c>error: seed (&lt;the value&gt;)</c> and the exit code 1 (section 2, the owner,
    /// 2026-11-27, issue 657, comment 7215317771, Q1 and Q2 of comment 7205593463), its value the word after it, whatever it is (section 2,
    /// assumed there), and where it is
    /// not given the run takes a new seed from the system's randomness, which the line of a failed test names (Y11; section 2, the owner,
    /// 2026-11-26, comment 7189038775, Q2 a and Q3 a; the rest assumed there), a refusal of that draw ending the command before its build
    /// with <c>error: seed (the system gave no random number)</c> and the exit code 1 (section 2, the owner, 2026-11-28, issue 39, comment
    /// 7236862019, Q4 of comment 7228411861). <c>--jobs N</c> runs at most N tests' processes at a time, N by default the logical CPUs the
    /// system reports (Y12; §13, the owner, 2026-12-15, issue 833, TF18), a whole number of 1 or more in digits alone, its value the word after
    /// it, any other value ending the command before its build with <c>error: jobs (&lt;the value&gt;)</c> and the exit code 1, as
    /// <c>--seed</c> refuses one (Y12; assumed: the reading of the build). Y18: <c>--filter</c> takes the word after it as its part, once;
    /// <c>--only</c> and <c>--exclude</c> each take the word after them as a tag, as often as given; <c>--allow-skips</c> stands once; and
    /// <c>--format</c> takes <c>text</c>, the form without it, or <c>json</c>, once, any other value ending the command before its build with
    /// <c>error: format (&lt;the value&gt;)</c> and the exit code 1, as <c>--seed</c> refuses one (§13, assumed: issue 833, comment
    /// 7772341891, for the union of <c>--only</c> and of <c>--exclude</c>; item 5 of the product pass, comment 7772358161, for the refusal
    /// of a format's value and the usage of an option with no value; and the usage of a second <c>--filter</c>, <c>--format</c> or
    /// <c>--allow-skips</c>, the reading of the build, as of <c>--jobs</c>).
    /// </summary>
    private static int TestFile(List<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places, Func<ulong?> draw)
    {
        var release = false;
        var lines = false;
        var fatal = false;
        string? cpu = null;
        ulong? seed = null;
        int? jobs = null;
        string? filter = null;
        List<string> only = [];
        List<string> exclude = [];
        var allowSkips = false;
        string? format = null;
        string? sourcePath = null;
        for (var i = 0; i < arguments.Count; i++)
        {
            switch (arguments[i])
            {
                case "--release" when !release && sourcePath is null:
                    release = true;
                    break;
                case "--lines" when !lines && sourcePath is null:
                    lines = true;
                    break;
                case "--warnings-as-errors" when !fatal && sourcePath is null:
                    fatal = true;
                    break;
                case "--cpu" when cpu is null && sourcePath is null && i + 1 < arguments.Count:
                    cpu = arguments[++i];
                    break;
                case "--seed" when seed is null && sourcePath is null && i + 1 < arguments.Count:
                    var written = arguments[++i];
                    if (!ulong.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                    {
                        error.Write($"error: seed ({written})\n");
                        return 1;
                    }

                    seed = value;
                    break;
                case "--jobs" when jobs is null && sourcePath is null && i + 1 < arguments.Count:
                    var count = arguments[++i];
                    if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1)
                    {
                        error.Write($"error: jobs ({count})\n");
                        return 1;
                    }

                    jobs = n;
                    break;
                case "--filter" when filter is null && sourcePath is null && i + 1 < arguments.Count:
                    filter = arguments[++i];
                    break;
                case "--only" when sourcePath is null && i + 1 < arguments.Count:
                    only.Add(arguments[++i]);
                    break;
                case "--exclude" when sourcePath is null && i + 1 < arguments.Count:
                    exclude.Add(arguments[++i]);
                    break;
                case "--allow-skips" when !allowSkips && sourcePath is null:
                    allowSkips = true;
                    break;
                case "--format" when format is null && sourcePath is null && i + 1 < arguments.Count:
                    format = arguments[++i];
                    if (format is not ("text" or "json"))
                    {
                        error.Write($"error: format ({format})\n");
                        return 1;
                    }

                    break;
                case var p when sourcePath is null && !p.StartsWith('-'):
                    sourcePath = p;
                    break;
                default:
                    return Usage1(error);
            }
        }

        if (ProgramPath.Of(sourcePath) is not { } program)
        {
            return Usage1(error);
        }

        if ((seed ?? draw()) is not { } drawn)
        {
            error.Write("error: seed (the system gave no random number)\n");
            return 1;
        }

        var options = new TestOptions(filter, only, exclude, allowSkips, format == "json");
        return BuildAndRun(() => program.Read(error), [], release, lines, cpu, fatal, error, find, host, places, tests: true, drawn, (jobs ?? Environment.ProcessorCount, output, options));
    }

    /// <summary>
    /// A new seed for a run of <c>kurz test</c> that names none, 8 bytes of the system's randomness, drawn before the build (Y11, assumed
    /// in section 2), null where .NET's generator refuses them, which <c>test</c> ends with its own line (Y11; section 2, the owner,
    /// 2026-11-28, issue 39, comment 7236862019, Q4 of comment 7228411861).
    /// </summary>
    private static ulong? NewSeed()
    {
        try
        {
            return BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary><c>exec</c>'s options, each once, before its text, which is the last argument before <c>--</c> and no option.</summary>
    private static int Exec(List<string> arguments, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places)
    {
        var release = false;
        var lines = false;
        var fatal = false;
        string? cpu = null;
        var (own, program) = AtDashes(arguments);
        for (var i = 0; i < own.Count; i++)
        {
            switch (own[i])
            {
                case "--release" when !release:
                    release = true;
                    break;
                case "--lines" when !lines:
                    lines = true;
                    break;
                case "--warnings-as-errors" when !fatal:
                    fatal = true;
                    break;
                case "--cpu" when cpu is null && i + 2 < own.Count:
                    cpu = own[++i];
                    break;
                case var text when i == own.Count - 1 && text is not ("--release" or "--lines" or "--cpu" or "--warnings-as-errors"):
                    return BuildAndRun(() => SourceText.FromString("exec", text), program, release, lines, cpu, fatal, error, find, host, places);
                default:
                    return Usage1(error);
            }
        }

        return Usage1(error);
    }

    /// <summary>
    /// The command's own words of <c>run</c> or <c>exec</c>, those before the first <c>--</c>, and the program's, every word after it as
    /// it was given, a further <c>--</c> among them, as <c>cargo run</c> splits them (the owner, 2026-10-30, "After <c>--</c>, as cargo").
    /// </summary>
    private static (List<string> Own, List<string> Program) AtDashes(List<string> arguments) =>
        arguments.IndexOf("--") is var at and >= 0 ? (arguments[..at], arguments[(at + 1)..]) : (arguments, []);

    /// <summary>
    /// Builds the program <paramref name="read"/> reads, a file or <c>exec</c>'s text, into a place of its own and runs it with
    /// <paramref name="program"/> as its arguments; the program's exit code, or 1 where it was refused or the command failed. The
    /// places a run cut short left are removed at the start, before the build. Where <paramref name="tests"/> holds, the build runs the
    /// program's tests (<c>kurz test</c>) under the seed <paramref name="seed"/> (Y11), each in a process of its own, at most
    /// <paramref name="runner"/>'s count at a time, those its options pick, their blocks and counts on its writer (<see cref="Tested"/>),
    /// and a run whose options leave every test out ends before clang builds it, with its line (Y18, <see cref="TestRunner.Unmatched"/>);
    /// where <paramref name="fatal"/> holds, a lint fails the build as an error does (E8).
    /// </summary>
    private static int BuildAndRun(Func<SourceText?> read, IReadOnlyList<string> program, bool release, bool lines, string? cpu, bool fatal, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places, bool tests = false, ulong seed = 0, (int Jobs, TextWriter Output, TestOptions Options)? runner = null)
    {
        if (host is not { } target)
        {
            error.Write(NoRuntime);
            return 1;
        }

        if (places() is not { } root)
        {
            error.Write(OperatingSystem.IsWindows()
                ? "error: no directory for the command's places\n  note: Windows names no LocalAppData folder for this user\n  help: run the command as a user with a profile\n"
                : "error: no directory for the command's places\n  note: XDG_CACHE_HOME is not set to an absolute path, and no home directory is found in HOME or the user database\n  help: set HOME, or XDG_CACHE_HOME to an absolute path\n");
            return 1;
        }

        Place.RemoveLeft(root);
        if (read() is not { } source || Compile(source, target, release, lines, CpuOf(cpu, find, error), fatal, error, tests, seed) is not { } emitted)
        {
            return 1;
        }

        if (runner is { } picking && TestRunner.Unmatched(emitted.Tests, picking.Options) is { } unmatched)
        {
            error.Write(unmatched);
            return 1;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return 1;
        }

        Place place;
        try
        {
            place = Place.Make(root);
        }
        catch (PlaceException e)
        {
            error.Write($"error: the place for the run cannot be made\n  note: {e.Message}\n  help: check that {root} can be written\n");
            return 1;
        }

        using (place)
        {
            var executable = Path.Combine(place.Directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            if (!Built(emitted, clang, place.Directory, executable, source, error))
            {
                return 1;
            }

            return runner is { } r ? Tested(emitted.Tests, executable, source.Name, seed, r.Jobs, r.Options, r.Output, error) : RunProgram(executable, program, root, error);
        }
    }

    /// <summary>
    /// <c>kurz test</c>'s run of the built program (Y2, Y3, Y12, Y16, Y18): the program once for each test <paramref name="options"/> picks
    /// that writes no <c>skip</c>, in the caller's directory, with the command's environment and an empty standard input, as chapter 0 runs
    /// a case, at most <paramref name="jobs"/> at a time; each picked test's block or event on <paramref name="output"/> in the order of the
    /// file, then the counts or the summary's event, named by <paramref name="file"/> as the command line gave it; the exit code
    /// <see cref="TestRunner.Write"/> gives. A failure of the run itself, which ends its schedule, is the command's own, its error on
    /// <paramref name="error"/> (<see cref="TestRunner.Write"/>).
    /// </summary>
    internal static int Tested(IReadOnlyList<TestEntry> tests, string executable, string file, ulong seed, int jobs, TestOptions options, TextWriter output, TextWriter error) =>
        TestRunner.Write(executable, tests, file, seed, jobs, null, new Dictionary<string, string?>(), options, output, error: error);

    /// <summary>
    /// Has clang build the program (<see cref="Builder.Build"/>); false with the failure written where it does not: each <c>asm</c> the
    /// assembler refuses as the command writes a compile error, <c>asm-refused</c> at its line of
    /// <paramref name="source"/> (R11, R12), and any other failure as clang's. Where <paramref name="split"/> holds, clang is called
    /// twice, as <c>--timings</c> times the calls.
    /// </summary>
    internal static bool Built(EmittedProgram program, Clang clang, string workingDirectory, string outputPath, SourceText source, TextWriter error, bool split = false)
    {
        try
        {
            Builder.Build(program, clang, workingDirectory, outputPath, split);
            return true;
        }
        catch (AsmRefusedException e)
        {
            foreach (var d in e.Refused)
            {
                error.Write(d.At(source) + "\n");
            }

            return false;
        }
        catch (ToolchainException e)
        {
            error.Write(ClangFailed(e));
            return false;
        }
    }

    /// <summary>Runs a built program as <see cref="Processes.Run"/> does; its exit code, or 1 where it does not start.</summary>
    internal static int RunProgram(string executable, IReadOnlyList<string> arguments, string root, TextWriter error)
    {
        try
        {
            return Processes.Run(executable, arguments);
        }
        catch (Win32Exception e)
        {
            error.Write($"error: the built program cannot be started\n  note: {e.Message}\n  help: check that programs may run from {root}\n");
            return 1;
        }
    }

    /// <summary>
    /// The program the compiler emits for the source and the CPU <paramref name="cpu"/> gives, or null where it refused it, with its lines
    /// written, each named by the file that holds it, or where the CPU failed; in the build of <c>kurz test</c> (<paramref name="tests"/>), null for a
    /// program with no test too, with the command's failure written, so that a run that checked nothing does not look like a pass (Y4, Q6).
    /// Where <paramref name="fatal"/> holds (<c>--warnings-as-errors</c>), each lint is written as an error with its id and its text, and a
    /// program with a lint is null as a program with an error is (E8). <paramref name="fineTimers"/> is <c>--fine-timers</c> (section 6).
    /// </summary>
    private static EmittedProgram? Compile(SourceText source, Target target, bool release, bool lines, Func<Cpu?> cpu, bool fatal, TextWriter error, bool tests = false, ulong seed = 0, List<string>? report = null, bool fineTimers = false)
    {
        var compilation = Builder.Compile(source, [], Builder.CheckRuntime(target), testBuild: !release, lines, cpu, tests, seed, fineTimers: fineTimers);
        report?.AddRange(compilation.Report);
        var linted = false;
        foreach (var d in compilation.Diagnostics.Sorted)
        {
            var failing = fatal && d.Kind == DiagnosticKind.Warning;
            linted |= failing;
            error.Write((failing ? Diagnostic.Error(d.Id, d.Line, d.Message) : d).At(source) + "\n");
        }

        if (compilation.NoTest)
        {
            error.Write($"error: no test in {source.Name}\n  help: write a test as `test \"name\" {{ ... }}` at the top level of {(source.Folder ? "a file of the folder" : "the file")}\n");
        }

        if (compilation.NoStart)
        {
            error.Write($"error: no top-level code in {source.Name}\n  note: the program starts at the statements at the top level of one of its files, and none has any\n  help: write them in one file of the folder\n");
        }

        return linted ? null : compilation.Program;
    }

    /// <summary>
    /// The CPU <c>--cpu</c> names, as the clang found knows it, once the checker accepted the program, or the machine's baseline without
    /// the option; null with the failure written where no clang is found, where clang knows no CPU of that name for the machine's
    /// architecture (the owner, 2026-11-01: the failure is the command's own, naming clang's list), or where clang fails on the question
    /// (the owner, 2026-11-01: "clang did not answer which CPU", with what it wrote).
    /// </summary>
    private static Func<Cpu?> CpuOf(string? name, Func<ClangSearch> find, TextWriter error) => CpuOf(name, find, error, Builder.HostCpu, null);

    /// <summary>
    /// <see cref="CpuOf(string?, Func{ClangSearch}, TextWriter)"/> on a machine whose baseline is <paramref name="host"/>, for the target
    /// <paramref name="target"/> names, the machine's where it is null; and where the CPU has a set beyond the baseline, the start check's
    /// refusals (section 2, the owner, 2026-11-02): an x86-64 set the check cannot read, named, and on 64-bit Arm any such set, whose
    /// check no machine here runs (`not supported`).
    /// </summary>
    internal static Func<Cpu?> CpuOf(string? name, Func<ClangSearch> find, TextWriter error, Cpu host, string? target) => () =>
    {
        if (name is null)
        {
            return host;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return null;
        }

        var x86 = host.X86;
        try
        {
            if (clang.DescribeCpu(name, x86, target, out var triple) is { } cpu)
            {
                if (!x86 && cpu.Sets.Count > 0)
                {
                    error.Write($"error: not supported: `{name}`, a 64-bit Arm CPU with sets beyond the baseline, which no start check reads (R18)\n  help: build without --cpu\n");
                    return null;
                }

                if (cpu.Sets.FirstOrDefault(m => !CpuSets.All.ContainsKey(m)) is { } unread)
                {
                    error.Write($"error: clang {clang.Version} gives the x86-64 CPU `{name}` a set the start check cannot read, `{unread}`\n  help: name a CPU without it, or none\n");
                    return null;
                }

                return cpu;
            }

            error.Write($"error: clang {clang.Version} knows no {(x86 ? "x86-64" : "64-bit Arm")} CPU named `{name}`\n  note: `clang --target={triple} --print-supported-cpus` lists the ones it knows\n  help: name one of those, or native\n");
            return null;
        }
        catch (ToolchainException e)
        {
            error.Write($"error: clang did not answer which CPU `{name}` is\n  note: {e.Message.Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: check that the clang found runs\n");
            return null;
        }
    };

    /// <summary>
    /// The program whose module, without its function <c>kz.main</c>, is the IR <c>kurz runtime-ir</c> writes: it reaches every function of
    /// the runtime a program of the compiler written in Kurz calls, each called by <c>kz.main</c> itself or by a helper of the emitter's that
    /// <c>kz.main</c> reaches, the release of a list, its text and the room of an item added among them, as <c>CommandTests</c> holds them,
    /// so that the emitter writes them into the module: <c>rt.common.Print.</c>, the print of a text that every print ends in,
    /// <c>rt.common.TextOfLong.</c>, the text of a number, and <c>rt.common.TextOfULong.</c>, of a <c>ulong</c> (T3),
    /// <c>rt.common.Raise.</c>, the raise of an exception, <c>rt.common.Same.</c>, the
    /// comparison of two strings, and the four that write an interpolation's pieces in one block, <c>rt.common.AllocateString.</c>, the
    /// room of a string, <c>rt.common.DigitCount.</c> and <c>rt.common.WriteDigits.</c>, the digits of a number counted and written, and
    /// <c>std.StringTakeOver.</c>, the block taken over as a string's; <c>retain.string</c> and <c>release.string</c>, the count of a
    /// string's block raised and lowered (R1); <c>rt.common.FormatHex.</c> and <c>rt.common.FormatLong.</c>, the text of an integer with
    /// its format (X13); <c>rt.common.Order.</c>, the order of two strings (T32); <c>std.Find.</c> and <c>std.BytesAt.</c>, a string's
    /// search (X1); <c>std.SubstringCut.</c>, <c>rt.common.NotCharBoundary.</c> and <c>piece.string</c>, a part of a string checked, its
    /// refusal written and the part made (X2); <c>std.TrimStart.</c> and <c>std.TrimEnd.</c>, the ends of a trim (X4); the block of a
    /// list (M9, M11): <c>std.ListAllocate.</c>, <c>std.ListTakeOver.</c> and <c>std.ListOf.</c>, a block made, <c>std.ListCount.</c> and
    /// <c>std.ListItems.</c>, its count and its items read, <c>std.ListRetain.</c>, <c>std.ListRelease.</c> and <c>std.ListFree.</c>, its
    /// count raised and lowered and the block freed (R1), <c>std.ListShared.</c> and <c>std.ListCopy.</c>, a block other values hold
    /// copied before it changes (M3), <c>std.ListHasRoom.</c>, <c>std.ListGrow.</c>, <c>std.ListPush.</c>, <c>std.ListShorten.</c> and
    /// <c>std.ListClear.</c>, its items added, taken and cleared, and <c>rt.common.AllocationFailed.</c>, an allocation refused; the text
    /// of a list (A4), <c>rt.common.Allocate.</c>, <c>rt.common.ListText.</c> and <c>std.Free.</c>; and the bytes of a string and the
    /// string of bytes (T15), <c>std.StringList.</c>, <c>std.ListString.</c>, <c>rt.common.Utf8Invalid.</c> and
    /// <c>rt.common.Utf8Lossy.</c>; the program's arguments (S13), <c>rt.sys.Arguments.</c> and <c>rt.common.InvalidArgument.</c>, their
    /// refusal; the end of a top-level <c>return</c> with a value (F17), <c>rt.sys.Exit.</c>; and the block of a map (M9), of a key that
    /// keeps its hash and of one that does not: <c>std.MapKeys.</c> and <c>rt.common.RandomFailed.</c>, the keys of its hash and their
    /// refusal, <c>std.MapNew.</c>, a block made, <c>std.MapHash.</c>, a key's hash, <c>std.HashStart.</c>, <c>std.HashWord.</c> and
    /// <c>std.HashEnd.</c>, the hash of a key made of words, which a list as a key reaches, <c>std.MapFastHash.</c>, <c>std.MapRoom.</c>,
    /// <c>std.MapControl.</c> and <c>std.MapSlots.</c>, its probe, <c>std.MapLongLookup.</c>, <c>std.MapRehashMark.</c> and
    /// <c>std.MapRehashPlace.</c>, a probe past its bound and the rehash in place, <c>std.MapEmpty.</c>, <c>std.MapAdded.</c>,
    /// <c>std.MapTripped.</c>, <c>std.MapSwitched.</c>, <c>std.MapGrow.</c> and <c>std.MapGrown.</c>, an entry added and the block switched or
    /// grown, <c>std.MapCount.</c>, its count, <c>std.MapRetain.</c>, <c>std.MapRelease.</c> and <c>std.MapFree.</c>, its count raised and
    /// lowered and the block freed (R1), <c>std.MapShared.</c> and <c>std.MapCopy.</c>, a block other values hold copied (M3),
    /// <c>std.MapErase.</c> and <c>std.MapClear.</c>, its entries taken, and <c>std.MapWalk.</c>, the hold of a loop over it and of its text
    /// (M10, A6); and the reading of the monotonic clock (S25), <c>rt.sys.MonotonicNow.</c>; and a file read whole (S6), <c>rt.common.CPath.</c>
    /// and <c>rt.common.FreePath.</c>, its path as C reads it, the emitter's <c>file.read.all</c>, the read, <c>rt.sys.ErrorKind.</c> and
    /// <c>rt.sys.ErrorCode.</c>, the kind and the number of its failure (S1), and <c>rt.common.WaitCut.</c>, a call a deadline cut; and the
    /// SHA-256 of bytes and their hexadecimal digits (H1, H2), <c>std.Sha256Hash.</c> and <c>std.HexEncode.</c>; a command run (S17, S18),
    /// <c>rt.common.CommandNew.</c>, the functions that append its members, <c>rt.common.CommandAdd.</c> and <c>rt.common.CommandArgs.</c>
    /// among them, and <c>rt.sys.CommandOutput.</c> and <c>rt.sys.CommandStatus.</c>, which each give a union of the runtime's types, and a child beside
    /// the program (S19), <c>rt.sys.CommandSpawn.</c>, <c>rt.sys.SpawnFailure.</c>, <c>rt.sys.ChildWait.</c>, <c>rt.sys.ChildWaitWithOutput.</c>,
    /// <c>rt.sys.ChildKill.</c>, <c>try.reader</c> and <c>release.ChildProcess</c>; a file written whole (S6), <c>rt.sys.OpenFile.</c>, <c>rt.sys.WriteFile.</c>, on Windows <c>rt.sys.WriteHandle.</c>, and
    /// <c>rt.sys.CloseFile.</c>;
    /// and the strings of a list joined (X6), <c>std.Join.</c>; a string split (X5), <c>std.Split.</c>;
    /// and a part of a string replaced (X5), <c>std.Replace.</c>; and a string appended to in place (X16), <c>std.ListHasRoomFor.</c>,
    /// <c>std.ListReserve.</c>, <c>std.BytesEnd.</c> and <c>std.BytesAdded.</c>; and the text of a <c>double</c> and of a <c>float</c> (A8, A14),
    /// <c>rt.common.TextOfDouble.</c> and <c>rt.common.TextOfFloat.</c>, and with a format (X13), <c>rt.common.FormatDouble.</c> and
    /// <c>rt.common.FormatFloat.</c>; and the text of a duration (A12), <c>rt.common.TextOfDuration.</c>; and the reading of the wall clock
    /// (S15), <c>rt.sys.Now.</c>, and the text of a timestamp (A16), <c>rt.common.TextOfTimestamp.</c>; and the text of a <c>char</c> (A8),
    /// <c>rt.common.TextOfChar.</c>, its bytes in UTF-8, <c>std.Utf8.</c>, and the ends of a trim of one (X4), <c>std.RunStart.</c> and
    /// <c>std.RunEnd.</c>; and a string's change of case in ASCII (X3), <c>std.AsciiCase.</c>, and the size of a file (S6),
    /// <c>rt.sys.FileSize.</c>; and a file and a socket as values (S2 to S5, S9, S24, S27), the functions of a handle's count, of its calls in
    /// flight, of its close and of its reader's lock, the calls of the system on it and the list of the handles of a heap (issue 799); and the
    /// options of a socket and its bounded write that <c>std/</c> alone calls (W10, W11), <c>rt.sys.SetNoDelay.</c> and
    /// <c>rt.sys.WriteWithin.</c>, which this program does not call (<see cref="Emitter.LibraryCalls"/>); and the
    /// lines of a file and standard input (S16, S22), <c>lines.pull</c>, <c>stdin.pull</c>, <c>read.rest</c> and the heap of standard input; and
    /// a variable of the environment, a sleep and the bytes of hexadecimal digits (S14, S28, H7), <c>rt.sys.Variable.</c>,
    /// <c>rt.common.Slept.</c> and <c>std.HexDecode.</c>; and
    /// a number read from a string (X7), <c>std.ParseInteger.</c>, <c>parse.double</c> and <c>parse.float</c>; and
    /// a file or a directory removed, renamed, asked for, made and listed, and a file's lines at once (S7, S8, S15, S29),
    /// <c>rt.sys.DeleteFile.</c>, <c>rt.sys.ListDirectory.</c> and <c>std.FileReadAllLines.</c> among them; and
    /// a text builder (X15), its room, a text written a number of times or replaced within a part, and the end of a negative count,
    /// <c>std.ListRoom.</c>, <c>std.BytesRoom.</c>, <c>std.CopyRepeated.</c>, <c>std.ReplaceWithin.</c> and <c>rt.common.NegativeCount.</c>; and
    /// an actor made, called, sent a message and shown (U2, U4, U6, U10), its heap, its record, its messages and their replies, the copies that
    /// cross to it and the settings read at the start of a program with one, <c>rt.common.ActorNew.</c>, <c>rt.common.Enqueue.</c>,
    /// <c>rt.common.CopyPush.</c>, <c>rt.common.LogFilter.</c> and their siblings; the one actor of a <c>per node</c> type, found or started at a
    /// message to its name (U51, U52), <c>rt.common.PerFind.</c>, <c>rt.common.PerStarted.</c> and <c>rt.common.PerBuilt.</c>; the heap
    /// of the root's jobs, which a use of <c>every</c> takes (J15), <c>rt.common.JobSideHeap.</c>; a block of
    /// <c>on crash</c> (U28 to U30), the thrown value kept, the decision and the texts of the crash, <c>rt.common.Thrown.</c>,
    /// <c>rt.common.Decide.</c>, <c>rt.common.TextAt.</c> and <c>rt.common.ChainText.</c>; the block of an <c>attempt</c> (U46), its child made, its reply read
    /// and the end of its children and of the message of its crash, <c>rt.common.AttemptNew.</c>, <c>rt.common.Attempted.</c>,
    /// <c>rt.common.ChildrenEnded.</c> and <c>rt.common.PendingLeft.</c>; the block <c>parallel</c> (Z1), its clock and its deadline read, a
    /// statement's heap and child made, its message queued and waited for, its crash raised, and the test of its flag at a turn of a loop (Z15),
    /// <c>rt.common.ParallelNow.</c> to <c>rt.common.TimedOut.</c>, and <c>std.HeapTake.</c>; and a block of <c>within</c> (U38, U40), its deadline set and
    /// put back and a bound of zero or less refused, <c>rt.common.BlockEnter.</c>, <c>rt.common.BlockExit.</c> and <c>rt.common.InvalidBound.</c>; and
    /// a cache (J16), its opening, a use of it, a fill whose body passes on a case, its entries dropped and a time or a bound of zero or
    /// less refused, <c>rt.common.CacheMade.</c> and its siblings; and
    /// the end of a <c>throw</c> (O6), <c>rt.common.Throw.</c>.
    /// </summary>
    internal const string RuntimeHarness = "n = 1\ns = \"x\"\nprint(n / n)\nprint(ulong(n))\nprint(s == s)\nprint(\"{n}{s}\")\nt = \"{n}{s}\"\nu = t\n"
        + "print(u.Contains(s) || u.StartsWith(s))\nprint(u.Substring(0, 1))\nprint(u.Trim())\nprint(s < u)\nprint(\"{n:X}{n:D}\")\n"
        + "mut xs = [n]\nxs.Add(n)\nxs[0] = n\nxs.Insert(0, n)\nprint(xs.RemoveAt(0))\nprint(xs[0..<1])\nprint(xs.Contains(n))\nzs = xs\n"
        + "xs.Clear()\nprint(zs)\nys = [s]\nprint(ys)\nb = s.Bytes\nprint(string.FromUtf8Lossy(b))\n"
        + "mut m = Map<string, int>()\nm[s] = n\nprint(m[s] ?? n)\nprint(m.ContainsKey(s))\nfor k, v in m {\n    print(\"{k}{v}\")\n}\n"
        + "print(m)\nw = m\nprint(m.Remove(s) ?? n)\nm.Clear()\nprint(w.Count)\nmut q = Map<int, int>()\nq[n] = n\nprint(q.Count)\n"
        + "mut h = Map<List<int>, int>()\nh[xs] = n\nprint(h.Count)\n"
        + "i = instant.Now\nprint(i.Elapsed < 1s)\nprint(i.Elapsed)\nclock = timestamp.Now\nprint(clock)\n"
        + "match File.ReadAll(s) {\n    Bytes r => print(r.Count)\n    IoError x => print(x.Code)\n}\n"
        + "match File.Open(s) {\n    File g => {\n        mut into = Bytes()\n        print(g.Read(mut into, n) else { IoError x => x.Code })\n"
        + "        print(g.Fill(mut into) else { IoError x => x.Code })\n        g.Consume(n) else { IoError x => print(x.Code) }\n"
        + "        g.Seek(0) else { IoError x => print(x.Code) }\n        g.Write(b) else { IoError x => print(x.Code) }\n"
        + "        for line in g.Lines() {\n            print(line)\n        } else {\n            IoError x => print(x.Code)\n            InvalidUtf8 x => print(x.At)\n        }\n"
        + "        g.Close() else { IoError x => print(x.Code) }\n    }\n    IoError x => print(x.Code)\n}\n"
        + "for line in Stdin.Lines() {\n    print(line)\n} else {\n    IoError x => print(x.Code)\n    InvalidUtf8 x => print(x.At)\n}\n"
        + "match Stdin.ReadAll() {\n    Bytes r => print(r.Count)\n    IoError x => print(x.Code)\n}\n"
        + "match TcpListener.Bind(s) {\n    TcpListener g => {\n        print(g.Port)\n        g.SetAcceptTimeout(1s) else { IoError x => print(x.Code) }\n"
        + "        match g.Accept() {\n            TcpStream a => {\n                mut into = Bytes()\n"
        + "                print(a.Read(mut into, n) else { IoError x => x.Code })\n                a.ShutdownWrite() else { IoError x => print(x.Code) }\n"
        + "            }\n            IoError x => print(x.Code)\n        }\n    }\n    IoError x => print(x.Code)\n}\n"
        + "match TcpStream.Connect(s) {\n    TcpStream g => print(0)\n    IoError x => print(x.Code)\n}\n"
        + "match TcpStream.Connect(s, 1s) {\n    TcpStream g => print(0)\n    IoError x => print(x.Code)\n}\n"
        + "print(Hex.Encode(Sha256.Hash(b)))\n"
        + "print(string.Join(s, ys))\n"
        + "mut built = TextBuilder(n)\nbuilt.Append('x', n)\nbuilt.Replace(s, s, 0, n)\nprint(built.EnsureCapacity(n))\nprint(built)\n"
        + "print(u.Split(s))\n"
        + "print(u.Replace(s, t))\n"
        + "c = 'x'\nprint(c)\nprint(u.Trim(c))\nprint(u.ToLowerAscii())\n"
        + "match File.Size(s) {\n    long r => print(r)\n    IoError x => print(x.Code)\n}\n"
        + "File.Delete(s) else { IoError x => print(x.Code) }\nFile.Rename(s, t) else { IoError x => print(x.Code) }\n"
        + "print(File.Exists(s) else { IoError x => false })\nDirectory.Create(s) else { IoError x => print(x.Code) }\n"
        + "Directory.Delete(s) else { IoError x => print(x.Code) }\n"
        + "match File.Modified(s) {\n    timestamp r => print(r)\n    IoError x => print(x.Code)\n}\n"
        + "match Directory.List(s) {\n    List<string> r => print(r.Count)\n    IoError x => print(x.Code)\n}\n"
        + "match File.ReadAllLines(s) {\n    List<string> r => print(r.Count)\n    IoError x => print(x.Code)\n    InvalidUtf8 x => print(x.At)\n}\n"
        + "match Environment.Variable(s) {\n    string r => print(r)\n    EnvError x => print(x)\n}\n"
        + "match Hex.Decode(s) {\n    Bytes r => print(r.Count)\n    HexError x => print(x)\n}\nEnvironment.Sleep(0ms)\n"
        + "match long.Parse(s) {\n    long r => print(r)\n    ParseError x => print(x)\n}\n"
        + "match double.Parse(s) {\n    double r => print(r)\n    ParseError x => print(x)\n}\n"
        + "match float.Parse(s) {\n    float r => print(r)\n    ParseError x => print(x)\n}\n"
        + "mut grows = s\ngrows = \"{grows}{n}\"\nprint(grows)\n"
        + "d = n / 2.0\nf = float(d)\nprint(d)\nprint(f)\nprint(\"{d:F1}{f:F1}\")\n"
        + "match File.WriteAll(s, b) {\n    IoError x => print(x.Code)\n    else => print(0)\n}\n"
        + "match Command.New(s).Args(ys).Input(b).Input(s).Stdout(Stdio.Null).Timeout(1s).Output() {\n    ProcessOutput o => print(o.Status.Code)\n    IoError x => print(x.Code)\n    ExitError x => print(x.Program)\n}\n"
        + "Command.New(s).Arg(s).Status() else {\n    IoError x => print(x.Code)\n    ExitError x => print(x.Program)\n}\n"
        + "match Command.New(s).Spawn() {\n    ChildProcess p => {\n        p.Kill() else { IoError x => print(x.Code) }\n"
        + "        p.Wait() else {\n            IoError x => print(x.Code)\n            ExitError x => print(x.Program)\n        }\n"
        + "        match p.WaitWithOutput() {\n            ProcessOutput o => print(o.Status.Code)\n            IoError x => print(x.Code)\n            ExitError x => print(x.Program)\n        }\n    }\n    IoError x => print(x.Code)\n}\n"
        + "class RuntimeIrNode(int N, mut weak RuntimeIrNode? Up)\n"
        + "actor RuntimeIrActor(string S) {\n    pub void Give(List<string> texts, Map<string, int> counts) {\n        print(S)\n    }\n\n    pub List<string> Take() => [S]\n\n    pub int Keep(RuntimeIrNode node) => node.N\n\n    pub void Fall() {\n        throw S\n    }\n}\n"
        + "cell = spawn RuntimeIrActor(s)\ncell.Give(ys, m)\nsend cell.Give(ys, m)\nprint(cell.Take())\nprint(cell.Keep(copy RuntimeIrNode(n, null)))\nprint(cell)\n"
        + "actor RuntimeIrOne per node {\n    pub int One() => 1\n}\n"
        + "print(RuntimeIrOne.One())\n"
        + "within i.Elapsed {\n    print(n)\n}\n"
        + "guarded = spawn RuntimeIrActor(s) on crash (e) {\n    print(e.Chain)\n    restart\n}\nprint(guarded.Take())\n"
        + "tried = attempt { n } else {\n    Crashed => 0\n}\nprint(tried)\n"
        + "every 1h {\n    print(n)\n}\n"
        + "parallel {\n    sum = n + n\n    for turn in 0..<n {\n        print(turn)\n    }\n}\nprint(sum)\n"
        + "duration RuntimeIrLife() => 1h\n\nint RuntimeIrBound() => 9\n\ncache runtimeIrCache<string, long> for RuntimeIrLife() max RuntimeIrBound()\n"
        + "long | IoError RuntimeIrRead(() => long | IoError read) => read()\n"
        + "print(cached runtimeIrCache[s] { n })\nprint(runtimeIrCache.Remove(s))\nruntimeIrCache.Clear()\n"
        + "print(RuntimeIrRead(() => cached runtimeIrCache[s] { File.Size(s) }) else { IoError x => x.Code })\n"
        + "if args.Count > n {\n    eprint(s)\n    return n\n}\n"
        + "if args.Count < n {\n    throw s\n}\n";

    /// <summary>
    /// <c>kurz runtime-ir [--release] -o file.ll</c>: writes to the file the IR of the runtime of the machine's target and of <c>std/</c>, as
    /// a test build, or a release build where <c>--release</c> says so, emits them, for a compiler that joins its own IR to them and hands
    /// the whole to clang, the compiler written in Kurz (<c>compiler/kz/</c>; design record, section 2, the owner, 2026-12-11, issue 763,
    /// "New kurz flag"; assumed there: the command's spelling). The text is the module the emitter writes for <see cref="RuntimeHarness"/>,
    /// with the definition of <c>kz.main</c> taken out, which that compiler writes, and four lines before it: <c>; build: test</c> or
    /// <c>; build: release</c>; <c>; clang:</c> and the path of the clang of the pinned major this command finds; and <c>; options:</c> with
    /// the options this command's build gives that clang beside the input and the output (<see cref="Clang.Options"/>), so that the joined
    /// IR is built by the clang and with the options a build of this command takes; and <c>; names:</c> with the names every file sees,
    /// which a file's own function cannot take (<see cref="Checker.NamesEveryFileSees"/>); then <c>; types:</c>, after the line
    /// <c>; object:</c> of the second form, with each type the module numbered as <c>Name=Number</c> (<see cref="EmittedProgram.Types"/>),
    /// so that the other compiler gives the runtime's types the numbers the runtime's unions hold (section 2, issue 763; assumed there:
    /// the line, its place and its spelling). The names of the runtime's
    /// functions carry the line of their declaration, and the other compiler reads them from the text.
    /// <para>
    /// The second form, <c>kurz runtime-ir [--release] -o file.ll --object file.o</c> (<c>.obj</c> on Windows), writes the runtime compiled
    /// once into that object, as Rust links a <c>std</c> it compiled once (section 2, the owner, 2026-12-13, issue 763, comment 7682210617,
    /// "Compile once, link", and for a release build as for a test build, 2026-12-14, issue 39, comment 7690979429, "Link in both, as Rust";
    /// assumed there: the spelling of the flag and of the line that names the object, and no global of the runtime made linkable): the text
    /// is the module the object is compiled from, of each function its first line alone (<see cref="WithoutBodies"/>), in which the functions the top-level code of <see cref="RuntimeHarness"/> calls, itself or through the
    /// emitter's helpers, those a program of the compiler written in Kurz calls, are defined without <c>internal</c>, so that a module of
    /// its own links to them under the same names (<see cref="Linkable"/>), and <c>kz.main</c> is declared where its definition stood, after a fifth line, <c>; object:</c>, the SHA-256
    /// of the object's bytes in 64 lowercase hexadecimal digits and the object's full path, the digest stage 1 compares with the object's
    /// bytes before each link, as rustc refuses a crate another release of it built (E0514; assumed there: the digest and its check, Q2
    /// of the reading of pull request 816's round at its default, issue 39, comment 7689935930, which the owner's answer to its Q1,
    /// comment 7690979429, did not decide); the object is the module compiled by
    /// the clang and with the options a build of this command compiles with (<see cref="Clang.Compile"/>). The first form writes every function whole and <c>internal</c>, those of <see cref="Emitter.LibraryCalls"/> among them, and a build
    /// emits the IR it emitted, its functions all <c>internal</c>.
    /// </para>
    /// Exit code 0; 1 with the failure written where no clang of the pinned major is found, where an output is a directory or the object's
    /// directory does not exist, where the text cannot be written, where clang does not build the object, or where the runtime has no
    /// directory for the machine.
    /// </summary>
    private static int RuntimeIr(List<string> arguments, TextWriter error, Func<ClangSearch> find, Target? host)
    {
        var release = false;
        string? outputPath = null;
        string? objectPath = null;
        for (var i = 0; i < arguments.Count; i++)
        {
            switch (arguments[i])
            {
                case "--release" when !release:
                    release = true;
                    break;
                case "-o" when outputPath is null && i + 1 < arguments.Count:
                    outputPath = arguments[++i];
                    break;
                case "--object" when objectPath is null && i + 1 < arguments.Count:
                    objectPath = arguments[++i];
                    break;
                default:
                    return Usage1(error);
            }
        }

        if (outputPath is null)
        {
            return Usage1(error);
        }

        if (Directory.Exists(outputPath))
        {
            error.Write($"error: the output is a directory\n  note: {outputPath} is a directory\n  help: name a file with -o\n");
            return 1;
        }

        if (objectPath is not null && Directory.Exists(objectPath))
        {
            error.Write($"error: the output is a directory\n  note: {objectPath} is a directory\n  help: name a file with --object\n");
            return 1;
        }

        var objectDirectory = objectPath is null ? null : Path.GetDirectoryName(Path.GetFullPath(objectPath));
        if (objectDirectory is not null && !Directory.Exists(objectDirectory))
        {
            error.Write($"error: the output's directory does not exist\n  note: {objectDirectory} is not there\n  help: name a file in a directory that exists with --object\n");
            return 1;
        }

        if (host is not { } target)
        {
            error.Write(NoRuntime);
            return 1;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return 1;
        }

        var program = Harness(Builder.CheckRuntime(target), testBuild: !release).Program
            ?? throw new InvalidOperationException("the compiler refused the program of runtime-ir");
        var ir = program.Ir;
        var newline = ir.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n"; // the IR ends its lines in CRLF on Windows
        var head = $"; build: {(release ? "release" : "test")}{newline}; clang: {clang.Path}{newline}; options: {string.Join(' ', clang.Options(program.Libraries, release, program.Lines))}{newline}"
            + $"; names: {string.Join(' ', Checker.NamesEveryFileSees.Distinct().Order(StringComparer.Ordinal))}{newline}";
        var types = $"; types: {string.Join(' ', program.Types)}{newline}";
        var text = head + types + WithoutMain(ir);
        if (objectPath is not null)
        {
            var (start, stop) = MainAt(ir);
            var module = Linkable(ir, start, stop, newline);
            try
            {
                clang.Compile(module, objectPath, release, program.Lines, null);
            }
            catch (ToolchainException e)
            {
                error.Write(ClangFailed(e));
                return 1;
            }

            var digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(objectPath))); // of the bytes clang wrote
            text = head + $"; object: {digest} {Path.GetFullPath(objectPath)}{newline}" + types + WithoutBodies(module, newline);
        }

        try
        {
            File.WriteAllText(outputPath, text);
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (objectPath is not null)
            {
                File.Delete(objectPath); // a command that fails leaves no object that a text of an earlier run names
            }

            error.Write($"error: the IR cannot be written\n  note: {e.Message}\n  help: name a file that can be written with -o\n");
            return 1;
        }
    }

    /// <summary>
    /// <see cref="RuntimeHarness"/> compiled as <c>kurz runtime-ir</c> compiles it, its module with the functions <c>std/</c> alone calls
    /// (<see cref="Emitter.LibraryCalls"/>).
    /// </summary>
    internal static Compilation Harness(CheckedRuntime runtime, bool testBuild) =>
        Builder.Compile(SourceText.FromString("runtime-ir", RuntimeHarness), [], runtime, testBuild, libraryCalls: true);

    /// <summary>
    /// The module of <see cref="RuntimeHarness"/> with the definition of <c>kz.main</c> taken out, which the compiler written in Kurz writes
    /// (<see cref="RuntimeIr"/>), its lines ended as the module ends them.
    /// </summary>
    internal static string WithoutMain(string ir)
    {
        var (start, stop) = MainAt(ir);
        return ir[..start] + ir[stop..];
    }

    /// <summary>
    /// Where the definition of <c>kz.main</c> stands in the module of <see cref="RuntimeHarness"/>: from its <c>define</c> to the end of the
    /// line of its closing brace, its lines ended as the module ends them; <see cref="WithoutMain"/> takes it out, and <see cref="Linkable"/>
    /// makes it a declaration.
    /// </summary>
    private static (int Start, int Stop) MainAt(string ir)
    {
        var newline = ir.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n"; // the IR ends its lines in CRLF on Windows
        var start = ir.IndexOf("\ndefine internal void @kz.main(", StringComparison.Ordinal) + 1;
        var close = newline + "}" + newline;
        var end = start > 0 ? ir.IndexOf(close, start, StringComparison.Ordinal) : -1;
        if (end < 0)
        {
            throw new InvalidOperationException("the module of runtime-ir holds no definition of kz.main");
        }

        return (start, end + close.Length);
    }

    /// <summary>
    /// A module's text with the first line alone of each function it defines, up to its <c>{</c>: what the text of the second form of
    /// <c>kurz runtime-ir</c> holds of the functions whose bodies the object holds, since the compiler written in Kurz reads that text for
    /// every program it reads and takes nothing from a body (issue 961).
    /// </summary>
    internal static string WithoutBodies(string ir, string newline)
    {
        var text = new System.Text.StringBuilder(ir.Length / 4);
        var close = newline + "}" + newline;
        var from = 0;
        while (ir.IndexOf("\ndefine ", Math.Max(from - 1, 0), StringComparison.Ordinal) is var start && start >= 0)
        {
            var body = ir.IndexOf('\n', start + 1) + 1;
            var end = ir.IndexOf(close, body - newline.Length, StringComparison.Ordinal);
            if (end < 0)
            {
                throw new InvalidOperationException("the module of runtime-ir holds a function without its closing brace");
            }

            text.Append(ir, from, body - from);
            from = end + close.Length;
        }

        return text.Append(ir, from, ir.Length - from).ToString();
    }

    private static int Usage1(TextWriter error)
    {
        error.Write(Usage);
        return 1;
    }

    /// <summary>
    /// The module of <c>kurz runtime-ir --object</c> (section 2, the owner, 2026-12-13, "Compile once, link"): <paramref name="ir"/>, the module
    /// a build emits for <see cref="RuntimeHarness"/>, with the definition of <c>kz.main</c>, from <paramref name="start"/> to
    /// <paramref name="stop"/>, made a declaration, which the module linked to the object defines, and each function that definition calls,
    /// each helper it hands on by its address,
    /// and each function a helper of the emitter's that it reaches through such helpers calls (<see cref="IsHelper"/>), and those of
    /// <see cref="Emitter.LibraryCalls"/>, defined without
    /// <c>internal</c>, so that the other module links to it by its name, which carries the line of its declaration. Every
    /// other function and global keeps its linkage, so that the optimiser of a release build drops and inlines them inside the object as a
    /// build does, but for <c>@kz.cpu</c>, the word of the CPU's features (R18), which the test of an intrinsic's class in a program of the
    /// compiler written in Kurz loads, and <c>@kz.log.lowest</c>, the lowest level the runtime logs (U24), which the start of such a program
    /// with an actor stores: the two globals of the runtime such a program names.
    /// </summary>
    internal static string Linkable(string ir, int start, int stop, string newline)
    {
        ArgumentNullException.ThrowIfNull(ir);
        var called = Callee().Matches(ir[start..stop]).Select(m => m.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        // a function that kz.main reaches through a helper of the emitter's, the release of a list, its text or the room of an item
        // added, is one a program of the compiler written in Kurz calls itself: each helper reached is walked for what it calls
        var definitions = InternalDefinition().Matches(ir).ToDictionary(m => m.Groups["name"].Value, m => m.Index, StringComparer.Ordinal);
        called.UnionWith(definitions.Keys.Where(d => Emitter.LibraryCalls.Any(n => d.StartsWith($"\"rt.sys.{n}.", StringComparison.Ordinal))));
        // a helper it hands to a function of the runtime, as the wait for a child's output takes the one that tries a reader's lock (S19)
        called.UnionWith(Handed().Matches(ir[start..stop]).Select(m => m.Groups["name"].Value).Where(n => IsHelper(n) && definitions.ContainsKey(n)));
        // and the functions of a message and of a restart, which the runtime calls through a table (U4, U22), and those that fill a copy that
        // crosses, which its work list holds (U12), the function that runs a block of `on crash` and the one that copies a thrown value (U30),
        // the functions of the message of an `attempt` (U46) and of a statement of a `parallel` block, with that statement's own (Z1), and a lambda of the program, as the block is one (U29), so that no call names them: they are walked and keep their linkage
        var helpers = new Queue<string>(called.Where(IsHelper).Concat(definitions.Keys.Where(d => d.StartsWith("\"message.", StringComparison.Ordinal) || d.StartsWith("\"actor.restart.", StringComparison.Ordinal) || d.StartsWith("\"fill.", StringComparison.Ordinal)
            || d.StartsWith("\"actor.block.", StringComparison.Ordinal) || d.StartsWith("\"thrown.copy.", StringComparison.Ordinal) || d.StartsWith("\"attempt.", StringComparison.Ordinal)
            || d.StartsWith("\"parallel.", StringComparison.Ordinal)
            || (d.StartsWith("\"f.", StringComparison.Ordinal) && (d.Contains(".lambda.", StringComparison.Ordinal) || d.Contains(".parallel.", StringComparison.Ordinal))))));
        while (helpers.TryDequeue(out var helper))
        {
            if (definitions.TryGetValue(helper, out var at))
            {
                foreach (var name in Callee().Matches(ir[at..ir.IndexOf(newline + "}", at, StringComparison.Ordinal)]).Select(m => m.Groups["name"].Value))
                {
                    if (called.Add(name) && IsHelper(name))
                    {
                        helpers.Enqueue(name);
                    }
                }
            }
        }

        var rest = (ir[..start] + "declare void @kz.main()" + newline + ir[stop..])
            .Replace(newline + "@kz.cpu = internal global ", newline + "@kz.cpu = global ", StringComparison.Ordinal)
            .Replace(newline + "@kz.log.lowest = internal global ", newline + "@kz.log.lowest = global ", StringComparison.Ordinal);
        return InternalDefinition().Replace(rest, m => called.Contains(m.Groups["name"].Value) ? "define " + m.Groups["rest"].Value : m.Value);
    }

    /// <summary>
    /// Whether a function of the IR, by its name as <see cref="Callee"/> reads it, is a helper the emitter writes: a quoted name of none of
    /// the units a build compiles, the program's <c>f.</c>, the runtime's <c>rt.</c> and <c>std/</c>'s <c>std.</c>.
    /// </summary>
    private static bool IsHelper(string name) =>
        name.StartsWith('"') && !name.StartsWith("\"f.", StringComparison.Ordinal) && !name.StartsWith("\"rt.", StringComparison.Ordinal)
        && !name.StartsWith("\"std.", StringComparison.Ordinal);

    /// <summary>The function a <c>call</c> of the IR calls by its name: <c>call void @"rt.common.Print.292"(</c>.</summary>
    [GeneratedRegex(@"\bcall [^@\n]*@(?<name>""[^""\n]+""|[\w.$]+)\(")]
    private static partial Regex Callee();

    /// <summary>A function or a global of the IR an argument names by its address: <c>ptr @"try.reader"</c>.</summary>
    [GeneratedRegex(@"\bptr @(?<name>""[^""\n]+""|[\w.$]+)")]
    private static partial Regex Handed();

    /// <summary>The definition of a function with internal linkage, at the start of its line, and its name.</summary>
    [GeneratedRegex(@"^define internal (?<rest>[^@\n]*@(?<name>""[^""\n]+""|[\w.$]+)\()", RegexOptions.Multiline)]
    private static partial Regex InternalDefinition();

    /// <summary>Writes the lines of <c>--timings</c>; a write that fails is ignored, and the build keeps its exit code (section 2, assumed there).</summary>
    private static void WriteTimes(Timings timings, TextWriter output)
    {
        try
        {
            output.Write(string.Concat(timings.Lines().Select(l => l + "\n")));
        }
        catch (IOException)
        {
            // ignored: the program is built, and the times are no part of it
        }
    }

    private const string NoRuntime = "error: no runtime for this system\n  note: the runtime has a directory for 64-bit Linux and one for 64-bit Windows\n  help: build on 64-bit Linux or Windows\n";

    private static string ClangFailed(ToolchainException e) =>
        $"error: clang did not build the program\n  note: {e.Message.Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: check that the clang found runs; the compiler accepted the program, so a clang that runs and fails on it is the compiler's defect\n";

    /// <summary>Whether the two paths name one file, as the file system compares names: without regard to case on Windows.</summary>
    internal static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>The lines of a search that refused the clang it found, or found none.</summary>
    public static string Failure(ClangSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        var help = $"  help: install LLVM {Clang.PinnedMajor}";
        if (search.Place is null)
        {
            var names = search.Looked.Where(l => l.EndsWith(OnThePath, StringComparison.Ordinal)).Select(l => l[..^OnThePath.Length]);
            var installer = search.Looked.Where(l => !l.EndsWith(OnThePath, StringComparison.Ordinal)).ToList();
            var note = $"looked for {string.Join(" and ", names)}{OnThePath}"
                + (installer.Count > 0 ? $" and in the LLVM installer directory, {string.Join(", ", installer.Select(Path.GetDirectoryName))}" : string.Empty);
            return $"error: no clang found\n  note: {note}\n{help}\n";
        }

        var onPath = search.Looked[^1].EndsWith(OnThePath, StringComparison.Ordinal);
        var what = search.Apple
            ? "the clang found is Apple clang, whose version names no LLVM release"
            : search.Version is null
                ? "the clang found names no release in its answer to `--version`"
                : $"clang {search.Version} is not LLVM {Clang.PinnedMajor}";
        return $"error: {what}\n  note: found at {search.Place}\n{help}{(onPath ? ", ahead of this clang on the path" : string.Empty)}\n";
    }
}
