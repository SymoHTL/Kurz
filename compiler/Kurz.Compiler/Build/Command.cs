using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary> The command <c>kurz</c> (design record, section 2). <c>kurz --version</c> writes on standard output one line, the compiler's version, the major release of LLVM it pins and the clang it found with that clang's release, as <c>rustc -V</c> writes one; <c>kurz --version --verbose</c> writes them on lines of their own, as <c>rustc -vV</c> does. Both exit with 0; where the search refused the clang it found, or found none, they write what they know before the clang, the failure on standard error in the form of the record's failures of the command
/// (<c>error:</c>, then indented <c>note:</c> and <c>help:</c> lines), and exit with 1. <c>kurz build [--release] [--lines] [--cpu name] [--report] [--timings] [--fine-timers] file.kz [-o output]</c> builds the program for the machine that builds, the test build unless <c>--release</c> says otherwise, a release build with the line tables a test build has where <c>--lines</c> says so, for the baseline of the machine's architecture, or for the CPU <c>--cpu</c> names as clang knows it, <c>native</c> the machine's own, which clang gets as rustc passes <c>-C
/// target-cpu</c> and whose sets make their tests constants (section 2; R18; a CPU clang does not know is a failure of the command's own), into the executable beside the source, named after it, <c>hello.exe</c> on Windows, or where <c>-o</c> says, written over an executable that is there; it refuses to write over the source or a directory. A program the compiler refuses gets its lines on standard error, <c>hello.kz:3: &lt;id&gt;: &lt;text&gt;</c> or <c>hello.kz:3: not supported: &lt;text&gt;</c>, and no executable; that, and every failure of the command's own,
/// exits with 1. With <c>--report</c>, a build that succeeded writes the build report on standard output, a line for each <c>cache</c> declaration and nothing more, the report's other contents being unbuilt (J16; record section 9; assumed: the flag of <c>build</c> alone, standard output and the line's form). With <c>--timings</c>, a build that succeeded writes on standard output, after the lines of <c>--report</c>, the wall time of each of its seven phases and their total (<see cref="Timings"/>), for which clang is called twice, and a build that failed writes
/// its error and no time (section 2, the flag and its phases; assumed there: the flag of <c>build</c> alone, once, where <c>--release</c> stands, and a write of the times that fails ignored). With <c>--fine-timers</c>, a build for Windows makes a program that asks the system for the finest period of its timer at its start, and a build for another target is the build without the flag (section 6; assumed there: the flag of <c>build</c> alone, once, where <c>--release</c> stands, and its spelling). The command grants a program <c>raw</c>,
/// <c>native</c> and <c>keywords</c> where the <c>project.kz</c> of its folder says so, <c>allow raw</c> (R7, R16, J10). With <c>--warnings-as-errors</c>, on <c>build</c>, <c>run</c>, <c>exec</c> and <c>test</c>, a lint no mark silences (E5) fails the build as an error does: its line is written as an error's, <c>hello.kz:3: md5-insecure: &lt;text&gt;</c>, no program is built and the command exits with 1 (E8; section 12). With <c>--allocator fenced</c> or <c>--allocator counted</c>, on the same four commands, the program is built with that variant of the
/// allocator, and <c>--limit bytes</c> beside the second is the most bytes it gives (section 13; <see cref="AllocatorOf"/>). <c>kurz run [--release] [--lines] [--cpu name] file.kz</c> builds the file and runs it, and <c>kurz exec [--release] [--lines] [--cpu name] "program text"</c> builds its argument, whose lines are named <c>exec</c>, and runs it, each in a place of its own (<see cref="Place"/>), which it removes after the run, with the places a run cut short left removed at its start; the program takes the words after <c>--</c> and the command's streams
/// (<see cref="Processes.Run"/>), and the command ends with the program's exit code. <c>kurz test [--release] [--lines] [--cpu name] [--warnings-as-errors] [--seed N] [--jobs N] [--filter part] [--only tag]... [--exclude tag]... [--allow-skips] [--accept] [--mutate] [--seeds N] [--inputs N] [--fuzz time] [--explore [N]] [--max-schedules N] [--schedule text] [--watch] [--changed] [--coverage [--lcov file] [--html folder]] [--format text|json] file.kz</c> builds the file's tests in place of its top-level code once and starts the program once for each test the
/// options pick that writes no <c>skip</c>, at most <c>--jobs</c> at a time, with no words for it, under the seed <c>N</c> or a new one (Y11), each test held to its bound of time, writes a block or an event of JSON for each picked test in the order of the file and the counts, and ends with 0 where no test failed and none was skipped, or <c>--allow-skips</c> is given, else 1, stores the texts of the snapshots that differ under <c>--accept</c>, under <c>--seeds</c> and <c>--explore</c> starts it once for each seed and each order of a test (Y22), under
/// <c>--watch</c> runs again at each save, that and <c>--changed</c> the tests alone that reach a change (Y23), and under <c>--mutate</c> changes the program in one place at a time and ends with 1 where a change survives its tests (<see cref="MutationRun"/>; chapter 20, Y2 to Y5, Y11, Y12, Y16, Y18, Y20, Y21; <see cref="TestFile"/>, <see cref="Tested"/>); a folder of case files, or a file with a case header, it runs as Y13 says (<see cref="CaseRunner"/>). <c>kurz runtime-ir [--release] -o file.ll</c> writes the IR of the runtime of the machine's target and of
/// <c>std/</c>, as a test build or a release build emits them, for the compiler written in Kurz, which joins its own IR to them, and with <c>--object file.o</c> also an object of it, compiled once, which that compiler links its own module to (<see cref="RuntimeIr"/>). A command line it cannot read gets the usage on standard error and the exit code 1.
/// </summary>
public static partial class Command
{
    /// <summary>What the command prints for a command line it cannot read.</summary>
    public const string Usage = "usage: kurz --version [--verbose]\n       kurz build [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--report] [--report copies] [--timings] [--fine-timers] [--target <name>] [<file.kz or folder>] [-o <output>]\n"
        + "       kurz run [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [<file.kz or folder>] [-- <argument>...]\n"
        + "       kurz exec [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] \"<program text>\" [-- <argument>...]\n"
        + "       kurz test [--release] [--lines] [--cpu <name>] [--allocator fenced|counted] [--limit <bytes>] [--warnings-as-errors] [--seed <N>] [--seeds <N>] [--inputs <N>] [--fuzz <time>] [--explore [<N>]] [--max-schedules <N>] [--schedule <text>] [--jobs <N>] [--filter <part>] [--only <tag>]... [--exclude <tag>]... [--allow-skips] [--accept] [--mutate] [--watch] [--changed] [--coverage [--lcov <file>] [--html <folder>]] [--format text|json] [<file.kz or folder>]\n"
        + "       kurz runtime-ir [--release] -o <file.ll> [--object <file.o> [--target <name>]]\n"
        + "       run and exec pass the words after -- to the program\n"
        + "       a folder that holds project.kz is one program of its .kz files, and the current folder is taken where none is named\n"
        + "       test reads any other folder as case files, and the header of a file that starts with // expect:\n";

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

    /// <summary>As above, with the new seed of <c>test</c> that <paramref name="draw"/> draws, null where the system's generator refused it, and the variable <c>CI</c> of the environment, which <paramref name="ci"/> reads.</summary>
    internal static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places, Func<ulong?> draw, Func<string?>? ci = null)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(draw);
        error = new Lossy(error);
        switch (arguments)
        {
            case ["build", ..]:
                return Build(arguments.Skip(1).ToList(), output, error, find, host);
            case ["run", ..]:
                return RunFile(arguments.Skip(1).ToList(), error, find, host, places);
            case ["exec", ..]:
                return Exec(arguments.Skip(1).ToList(), error, find, host, places);
            case ["test", ..]:
                return TestFile(arguments.Skip(1).ToList(), output, error, find, host, places, draw, ci ?? (() => Environment.GetEnvironmentVariable("CI")));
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
        var written = Written(output, error, verbose
            ? $"kurz {CompilerVersion}\nLLVM version: {Clang.PinnedMajor}\n" + (clang is null ? string.Empty : $"clang: {clang.Path}\nclang version: {clang.Version}\n")
            : $"kurz {CompilerVersion} (LLVM {Clang.PinnedMajor}" + (clang is null ? string.Empty : $", clang {clang.Version} at {clang.Path}") + ")\n");
        if (clang is not null)
        {
            return written ? 0 : 1;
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
        var copies = false;
        var timed = false;
        var fine = false;
        string? named = null;
        string? cpu = null;
        string? allocator = null;
        string? limit = null;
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
                case "--report" when i + 1 < arguments.Count && arguments[i + 1] == "copies":
                    if (copies)
                    {
                        goto default; // once, as each option is
                    }

                    copies = true; // section 3: the word names the report, and `./copies` a folder of that name
                    i++;
                    break;
                case "--report" when !report:
                    report = true; // J16, K3
                    break;
                case "--timings" when !timed:
                    timed = true; // section 2
                    break;
                case "--fine-timers" when !fine:
                    fine = true; // section 6
                    break;
                case "--target" when named is null && i + 1 < arguments.Count:
                    named = arguments[++i]; // section 2
                    break;
                case "--cpu" when cpu is null && i + 1 < arguments.Count:
                    cpu = arguments[++i];
                    break;
                case "--allocator" when allocator is null && i + 1 < arguments.Count:
                    allocator = arguments[++i];
                    break;
                case "--limit" when limit is null && i + 1 < arguments.Count:
                    limit = arguments[++i];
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

        if (!AllocatorOf(allocator, limit, error, out var variant))
        {
            return 1;
        }

        Machine? other = null;
        if (host is { } here && !MachineOf(named, here, find, error, out other))
        {
            return 1;
        }

        outputPath ??= other is { } its ? program.ExecutableFor(its.Target == Target.Windows) : program.Executable;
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
        var known = other is not { } to ? CpuOf(cpu, find, error)
            : cpu == "native" && to.Arch != Builder.HostArch ? () => NoNative(to, error)
            : CpuOf(cpu, find, error, to.Baseline, to.Triple);
        if (program.Read(error) is not { } source || Compile(source, target, release, lines, known, variant, fatal, error, report: reported, fineTimers: fine, other: other) is not { } emitted)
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
            if (!Built(emitted, clang, work.FullName, outputPath, source, error, split: timed, jobs: Environment.ProcessorCount))
            {
                return 1;
            }

            // J16, K3, section 3: after a build that succeeded, the caches first
            var told = (report ? reported : []).Concat(copies ? emitted.Sites.Select(s => s.At(source)) : []).ToList();
            if ((report || copies) && !Written(output, error, string.Concat(told.Select(l => l + "\n")), "; the program was built"))
            {
                return 1;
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

    /// <summary> The machine <c>--target</c> names (<paramref name="named"/>), null in <paramref name="other"/> where that is the one that
    /// builds, whose system is <paramref name="host"/>, or where the option is not given; false with the failure written, before anything is
    /// compiled, where no machine has that name, where the suite links no program for it on this one, and where the clang found has no linker for
    /// it (design record, section 2; the texts assumed there).
    /// </summary>
    private static bool MachineOf(string? named, Target host, Func<ClangSearch> find, TextWriter error, out Machine? other)
    {
        other = null;
        if (named is null)
        {
            return true;
        }

        var own = new Machine(host, Builder.HostArch);
        if (Machine.Named(named) is not { } to)
        {
            error.Write($"error: no target named `{named}`\n  note: the targets are {string.Join(", ", Machine.All.SkipLast(1).Select(m => m.Name))} and {Machine.All[^1].Name}\n  help: name one of them, or leave --target out for this machine\n");
            return false;
        }

        if (to == own)
        {
            return true;
        }

        if (!CrossLink.Offered(own, to))
        {
            error.Write($"error: not supported: a build for {to.Name} on {own.Name}\n  note: linux-x86-64 alone builds for another machine, for windows-x86-64 and for linux-arm64\n  help: build on a machine that is {to.Name}\n");
            return false;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return false;
        }

        if (clang.Linker(to) is null)
        {
            error.Write($"error: this machine cannot link for {to.Name}\n  note: the clang found, {clang.Path}, finds no {Clang.LinkerName(to)}, the linker of its release\n  help: install the linker of LLVM {Clang.PinnedMajor}, the package lld-{Clang.PinnedMajor} on Debian and Ubuntu\n");
            return false;
        }

        other = to;
        return true;
    }

    private static int RunFile(List<string> arguments, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places)
    {
        var release = false;
        var lines = false;
        var fatal = false;
        string? cpu = null;
        string? allocator = null;
        string? limit = null;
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
                case "--allocator" when allocator is null && i + 1 < own.Count:
                    allocator = own[++i];
                    break;
                case "--limit" when limit is null && i + 1 < own.Count:
                    limit = own[++i];
                    break;
                case var p when sourcePath is null && !p.StartsWith('-'):
                    sourcePath = p;
                    break;
                default:
                    return Usage1(error);
            }
        }

        if (ProgramPath.Of(sourcePath) is not { } named)
        {
            return Usage1(error);
        }

        if (!AllocatorOf(allocator, limit, error, out var variant))
        {
            return 1;
        }

        return BuildAndRun(() => named.Read(error), program, release, lines, cpu, variant, fatal, error, find, host, places);
    }

    /// <summary> <c>test</c>'s options, each once, before its file, as Y2 has them, with no word for the program: a test reads no <c>args</c>,
    /// so <c>--</c>, an argument and an option after the file are the usage's (Y2, F17, Y11). The build runs the program's tests and the
    /// command ends with its exit code, 0 where every test passed, else 1 (Y3). <c>--seed</c> takes a <c>ulong</c> in digits alone, any
    /// other value ending the command before its build with <c>error: seed (&lt;the value&gt;)</c> and the exit code 1 (section 2), its value
    /// the word after it, whatever it is (section 2, assumed there), and where it is not given the run takes a new seed from the system's
    /// randomness, which the line of a failed test names (Y11; section 2; the rest assumed there), a refusal of that draw ending
    /// the command before its build with <c>error: seed (the system gave no random number)</c> and the exit code 1 (section 2). <c>--jobs N</c>
    /// runs at most N tests' processes at a time, N by default the logical CPUs the system reports (Y12; §13), a whole number of 1 or more in
    /// digits alone, its value the word after it, any other value ending the command before its build with <c>error: jobs (&lt;the
    /// value&gt;)</c> and the exit code 1, as <c>--seed</c> refuses one (Y12; assumed: the reading of the build). Y18: <c>--filter</c> takes
    /// the word after it as its part, once; <c>--only</c> and <c>--exclude</c> each take the word after them as a tag, as often as given;
    /// <c>--allow-skips</c> stands once; and <c>--format</c> takes <c>text</c>, the form without it, or <c>json</c>, once, any other value
    /// ending the command before its build with <c>error: format (&lt;the value&gt;)</c> and the exit code 1, as <c>--seed</c> refuses one
    /// (§13, assumed: the union of <c>--only</c> and of <c>--exclude</c>, the refusal of a format's value and the usage of an option with no value; and the usage
    /// of a second <c>--filter</c>, <c>--format</c> or <c>--allow-skips</c>, the
    /// reading of the build, as of <c>--jobs</c>).
    /// </summary>
    private static int TestFile(List<string> arguments, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places, Func<ulong?> draw, Func<string?> ci)
    {
        var release = false;
        var lines = false;
        var fatal = false;
        string? cpu = null;
        string? allocator = null;
        string? limit = null;
        ulong? seed = null;
        int? seeds = null;
        int? inputs = null;
        FuzzTime? fuzz = null;
        int? explore = null;
        int? most = null;
        (string Name, ActorOrder Order)? schedule = null;
        int? jobs = null;
        string? filter = null;
        List<string> only = [];
        List<string> exclude = [];
        var allowSkips = false;
        var accept = false;
        var mutate = false;
        var watch = false;
        var changed = false;
        var coverage = false;
        string? lcov = null;
        string? html = null;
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
                case "--allocator" when allocator is null && sourcePath is null && i + 1 < arguments.Count:
                    allocator = arguments[++i];
                    break;
                case "--limit" when limit is null && sourcePath is null && i + 1 < arguments.Count:
                    limit = arguments[++i];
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
                case "--seeds" when seeds is null && sourcePath is null && i + 1 < arguments.Count:
                    var under = arguments[++i];
                    if (!int.TryParse(under, NumberStyles.None, CultureInfo.InvariantCulture, out var runs) || runs < 1)
                    {
                        error.Write($"error: seeds ({under})\n");
                        return 1;
                    }

                    seeds = runs;
                    break;
                case "--inputs" when inputs is null && sourcePath is null && i + 1 < arguments.Count:
                    var made = arguments[++i];
                    if (!int.TryParse(made, NumberStyles.None, CultureInfo.InvariantCulture, out var asked) || asked is < 1 or > 1_000_000_000)
                    {
                        error.Write($"error: inputs ({made})\n  help: give the count of the generated inputs of a test with parameters, 1 to 1000000000\n");
                        return 1;
                    }

                    inputs = asked;
                    break;
                case "--fuzz" when fuzz is null && sourcePath is null && i + 1 < arguments.Count:
                    var during = arguments[++i];
                    fuzz = FuzzTime.Of(during);
                    if (fuzz is null)
                    {
                        error.Write($"error: fuzz ({during})\n  help: give the time for each test with parameters, as `30s` or `5min`\n");
                        return 1;
                    }

                    break;
                case "--explore" when explore is null && sourcePath is null:
                    // the word after it is its value only where it is digits, so that `--explore users.kz` names a file (Y22)
                    explore = Exploration.Preemptions;
                    if (i + 1 < arguments.Count && arguments[i + 1].Length > 0 && arguments[i + 1].All(char.IsAsciiDigit))
                    {
                        var within = arguments[++i];
                        if (!int.TryParse(within, NumberStyles.None, CultureInfo.InvariantCulture, out var preemptions))
                        {
                            error.Write($"error: explore ({within})\n  help: give the most preemptions of an order, 0 to 2147483647, or none for 2\n");
                            return 1;
                        }

                        explore = preemptions;
                    }

                    break;
                case "--max-schedules" when most is null && sourcePath is null && i + 1 < arguments.Count:
                    var limited = arguments[++i];
                    if (!int.TryParse(limited, NumberStyles.None, CultureInfo.InvariantCulture, out var walked) || walked < 1)
                    {
                        error.Write($"error: max-schedules ({limited})\n  help: give the most orders of a test to run, 1 to 2147483647\n");
                        return 1;
                    }

                    most = walked;
                    break;
                case "--schedule" when schedule is null && sourcePath is null && i + 1 < arguments.Count:
                    var order = arguments[++i];
                    schedule = ActorOrder.Parse(order);
                    if (schedule is null)
                    {
                        error.Write($"error: schedule ({order})\n  note: the text is one that a failure of --explore printed, as 7f3a9c21-4.1-9.2\n");
                        return 1;
                    }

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
                case "--accept" when !accept && sourcePath is null:
                    accept = true;
                    break;
                case "--mutate" when !mutate && sourcePath is null:
                    mutate = true;
                    break;
                case "--watch" when !watch && sourcePath is null:
                    watch = true;
                    break;
                case "--changed" when !changed && sourcePath is null:
                    changed = true;
                    break;
                case "--coverage" when !coverage && sourcePath is null:
                    coverage = true;
                    break;
                case "--lcov" when lcov is null && sourcePath is null && i + 1 < arguments.Count:
                    lcov = arguments[++i];
                    break;
                case "--html" when html is null && sourcePath is null && i + 1 < arguments.Count:
                    html = arguments[++i];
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

        if (!AllocatorOf(allocator, limit, error, out var variant))
        {
            return 1;
        }

        if ((seed ?? draw()) is not { } drawn)
        {
            error.Write("error: seed (the system gave no random number)\n");
            return 1;
        }

        var options = new TestOptions(filter, only, exclude, allowSkips, format == "json") { Accept = accept, Mutate = mutate, Seeds = seeds, Inputs = inputs ?? GeneratedInputs.Default, Fuzz = fuzz, Explore = explore, MaxSchedules = most ?? Exploration.Most, Schedule = schedule, Coverage = coverage ? new CoverageOptions(lcov, html) : null, Built = string.Concat(new[] { release ? "--release " : null, cpu is null ? null : $"--cpu {cpu} ", allocator is null ? null : $"--allocator {allocator} ", limit is null ? null : $"--limit {limit} " }) };
        if (Uncovered(coverage, lcov, html, mutate ? "mutate" : seeds is not null ? "seeds" : explore is not null ? "explore" : schedule is not null ? "schedule" : watch ? "watch" : changed ? "changed" : null) is { } alone)
        {
            error.Write(alone);
            return 1;
        }

        if (fuzz is not null && Unfuzzed(inputs is not null ? "inputs" : mutate ? "mutate" : seeds is not null ? "seeds" : explore is not null ? "explore" : schedule is not null ? "schedule" : coverage ? "coverage" : watch ? "watch" : changed ? "changed" : accept ? "accept" : null) is { } single)
        {
            error.Write(single);
            return 1;
        }

        if (accept && mutate)
        {
            error.Write("error: accept (not with --mutate)\n  note: the text of a changed program is never stored\n  help: store the texts with --accept first, then run --mutate\n");
            return 1;
        }

        if (seeds is not null && mutate)
        {
            error.Write("error: seeds (not with --mutate)\n  note: a sweep holds the program as it is to many seeds, and --mutate holds changed programs to one\n  help: run the two one after the other\n");
            return 1;
        }

        if (accept && seeds is not null)
        {
            error.Write("error: accept (not with --seeds)\n  note: a snapshot stores one text, and a test can give another under each seed\n  help: store the texts under one seed with --accept, and run --seeds against them\n");
            return 1;
        }

        if (Together(explore is not null, schedule is not null, seeds is not null, mutate, accept, most is not null) is { } refused)
        {
            error.Write(refused);
            return 1;
        }

        if (accept && !string.IsNullOrEmpty(ci()))
        {
            error.Write("error: accept (CI is set)\n  note: a run that stores what its tests gave checks no snapshot\n  help: run the tests with --accept on your machine and commit the texts it writes\n");
            return 1;
        }

        if (Unpaired(watch, changed, mutate, accept, ci) is { } unpaired)
        {
            error.Write(unpaired);
            return 1;
        }

        if (sourcePath is not null && CaseRunner.Reads(program))
        {
            if (mutate)
            {
                error.Write("error: --mutate takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n");
                return 1;
            }

            if (seeds is not null)
            {
                error.Write("error: --seeds takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n");
                return 1;
            }

            if (explore is not null || schedule is not null)
            {
                error.Write($"error: --{(explore is not null ? "explore" : "schedule")} takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n");
                return 1;
            }

            if (coverage)
            {
                error.Write("error: --coverage takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n");
                return 1;
            }

            if (fuzz is not null)
            {
                error.Write("error: --fuzz takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n");
                return 1;
            }

            if (watch || changed)
            {
                error.Write($"error: --{(watch ? "watch" : "changed")} takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n");
                return 1;
            }

            return Cases(program, release, lines, cpu, variant, fatal, drawn, jobs ?? Environment.ProcessorCount, options, output, error, find, host, places);
        }

        if (watch)
        {
            var watched = new WatchedTests(drawn);
            var shown = format != "json" && OnConsole(error) && !Console.IsOutputRedirected ? Terminal.OfConsole() : null;
            return Watch.Run(program, watched, options, shown, output, error, (o, e) => Once(() => program.Read(e), options with { Affected = watched }, o, e));
        }

        if (changed)
        {
            var affected = new ChangedTests();
            return Once(() => program.Read(error) is { } source && (affected.Head = Git.Read(program, source, Environment.GetEnvironmentVariable("PATH"), error)) is not null ? source : null, options with { Affected = affected }, output, error);
        }

        return Once(() => program.Read(error), options, output, error);

        int Once(Func<SourceText?> read, TestOptions options, TextWriter output, TextWriter error) =>
            BuildAndRun(read, [], release, lines, cpu, variant, fatal, error, find, host, places, tests: true, drawn, (jobs ?? Environment.ProcessorCount, output, options));
    }

    /// <summary>Y22: the refusal of an option that does not go with <c>--explore</c> or <c>--schedule</c>, the same whatever their order; null where each goes with the others (proposed: the words).</summary>
    private static string? Together(bool explore, bool schedule, bool seeds, bool mutate, bool accept, bool most) => (explore, schedule) switch
    {
        (true, true) => "error: explore (not with --schedule)\n  note: --schedule repeats one order, and --explore walks them all\n  help: give the one you mean\n",
        (true, _) when seeds => "error: explore (not with --seeds)\n  note: --explore holds a test to each order of its actors under one seed\n  help: run the two one after the other\n",
        (_, true) when seeds => "error: schedule (not with --seeds)\n  note: --schedule repeats one order under one seed\n  help: give the seed with --seed\n",
        (true, _) when mutate => "error: explore (not with --mutate)\n  note: --explore holds the program as it is to many orders, and --mutate holds changed programs to one\n  help: run the two one after the other\n",
        (_, true) when mutate => "error: schedule (not with --mutate)\n  note: the text names an order of the program as it is\n  help: run the two one after the other\n",
        (true, _) when accept => "error: accept (not with --explore)\n  note: a snapshot stores one text, and a test can give another in each order\n  help: store the texts with --accept alone, and run --explore against them\n",
        (_, true) when accept => "error: accept (not with --schedule)\n  note: a snapshot stores one text, and a test can give another in each order\n  help: store the texts with --accept alone, and run --schedule against them\n",
        (false, _) when most => "error: max-schedules (only with --explore)\n  note: it limits the orders --explore runs\n",
        _ => null,
    };

    /// <summary>
    /// Y26: the refusal of <c>--coverage</c> beside <paramref name="mode"/>, an option that runs the tests more than once, on other programs or on a part of them, null where none is
    /// given, and of the files of its report without it (proposed: the words).
    /// </summary>
    private static string? Uncovered(bool coverage, string? lcov, string? html, string? mode) => coverage
        ? mode is null ? null : $"error: coverage (not with --{mode})\n  note: --coverage reports one run of the program as it is\n  help: run the two one after the other\n"
        : lcov is null && html is null ? null : $"error: {(lcov is null ? "html" : "lcov")} (only with --coverage)\n  note: it writes the report of --coverage\n";

    /// <summary>Y26: the refusal of <c>--fuzz</c> beside <paramref name="mode"/>, null where none is given (proposed: the words).</summary>
    private static string? Unfuzzed(string? mode) =>
        mode is null ? null : $"error: fuzz (not with --{mode})\n  note: --fuzz makes its own inputs for a bound of time\n  help: run the two one after the other\n";

    /// <summary>Y23: the failure of <c>--watch</c> or <c>--changed</c> beside an option it does not go with, null where it stands alone.</summary>
    private static string? Unpaired(bool watch, bool changed, bool mutate, bool accept, Func<string?> ci) => (watch, changed) switch
    {
        (true, true) => "error: watch (not with --changed)\n  note: --watch runs what a save reaches, and --changed what differs from HEAD\n  help: give one of the two\n",
        (true, _) when mutate => "error: watch (not with --mutate)\n  note: --mutate changes the program itself, and runs every test against each change\n  help: run --mutate alone\n",
        (true, _) when accept => "error: watch (not with --accept)\n  note: a watch stores no text, since each save would accept what its tests gave\n  help: store the texts with --accept once, beside the watch\n",
        (true, _) when !string.IsNullOrEmpty(ci()) => "error: watch (CI is set)\n  note: a watch ends when a person ends it\n  help: run `kurz test` without --watch\n",
        (_, true) when mutate => "error: changed (not with --mutate)\n  note: --mutate runs every test against each change it makes\n  help: run the two one after the other\n",
        _ => null,
    };

    /// <summary>
    /// Y13: <c>kurz test</c> of a folder of case files or of one file with a case header (<see cref="CaseRunner"/>), with the clang, the CPU
    /// and the place asked for once, before the first case, so that a machine without one says so once.
    /// </summary>
    private static int Cases(ProgramPath program, bool release, bool lines, string? cpu, (Allocator Allocator, ulong Limit) variant, bool fatal, ulong seed, int jobs, TestOptions options, TextWriter output, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places)
    {
        if (Ready(error, host, places) is not var (target, root))
        {
            return 1;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return 1;
        }

        if (CpuOf(cpu, () => search, error)() is not { } named || Placed(root, error) is not { } place)
        {
            return 1;
        }

        using (place)
        {
            var runtime = Builder.CheckRuntime(target) with { Allocator = variant.Allocator, Limit = variant.Limit };
            return CaseRunner.Write(program, new CaseOptions(release, lines, named, fatal, seed, jobs, options), runtime, clang, place.Directory, output, error);
        }
    }

    /// <summary>The machine's target and the directory of the command's places, whose left ones it removes; null with the failure written where there is none.</summary>
    private static (Target Target, string Root)? Ready(TextWriter error, Target? host, Func<string?> places)
    {
        if (host is not { } target)
        {
            error.Write(NoRuntime);
            return null;
        }

        if (places() is not { } root)
        {
            error.Write(OperatingSystem.IsWindows()
                ? "error: no directory for the command's places\n  note: Windows names no LocalAppData folder for this user\n  help: run the command as a user with a profile\n"
                : "error: no directory for the command's places\n  note: XDG_CACHE_HOME is not set to an absolute path, and no home directory is found in HOME or the user database\n  help: set HOME, or XDG_CACHE_HOME to an absolute path\n");
            return null;
        }

        Place.RemoveLeft(root);
        return (target, root);
    }

    /// <summary>A place for a run, or null with the failure written.</summary>
    private static Place? Placed(string root, TextWriter error)
    {
        try
        {
            return Place.Make(root);
        }
        catch (PlaceException e)
        {
            error.Write($"error: the place for the run cannot be made\n  note: {e.Message}\n  help: check that {root} can be written\n");
            return null;
        }
    }

    /// <summary> A new seed for a run of <c>kurz test</c> that names none, 8 bytes of the system's randomness, drawn before the build
    /// (Y11, assumed in section 2), null where .NET's generator refuses them, which <c>test</c> ends with its own line (Y11; section 2).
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
        string? allocator = null;
        string? limit = null;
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
                case "--allocator" when allocator is null && i + 2 < own.Count:
                    allocator = own[++i];
                    break;
                case "--limit" when limit is null && i + 2 < own.Count:
                    limit = own[++i];
                    break;
                case var text when i == own.Count - 1 && text is not ("--release" or "--lines" or "--cpu" or "--warnings-as-errors" or "--allocator" or "--limit"):
                    return !AllocatorOf(allocator, limit, error, out var variant) ? 1 : BuildAndRun(() => SourceText.FromString("exec", text), program, release, lines, cpu, variant, fatal, error, find, host, places);
                default:
                    return Usage1(error);
            }
        }

        return Usage1(error);
    }

    /// <summary>
    /// The allocator and the limit of a command that builds (Y14, Y12): the word of <c>--allocator</c>, null without it, and the bytes of
    /// <c>--limit</c>, null without it, decimal digits alone from 1 to the greatest <c>ulong</c>. False with the failure written for another
    /// word, <c>error: allocator (word)</c>, for another number, <c>error: limit (number)</c>, and the usage for a limit of a build that is not
    /// counted.
    /// </summary>
    private static bool AllocatorOf(string? allocator, string? limit, TextWriter error, out (Allocator Allocator, ulong Limit) variant)
    {
        variant = (allocator switch { "fenced" => Allocator.Fenced, "counted" => Allocator.Counted, _ => Allocator.Plain }, ulong.MaxValue);
        if (allocator is not (null or "fenced" or "counted"))
        {
            error.Write($"error: allocator ({allocator})\n");
            return false;
        }

        if (limit is null)
        {
            return true;
        }

        if (variant.Allocator != Allocator.Counted)
        {
            error.Write(Usage);
            return false;
        }

        if (!ulong.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) || bytes == 0)
        {
            error.Write($"error: limit ({limit})\n");
            return false;
        }

        variant.Limit = bytes;
        return true;
    }

    /// <summary> The command's own words of <c>run</c> or <c>exec</c>, those before the first <c>--</c>, and the program's, every word
    /// after it as it was given, a further <c>--</c> among them, as <c>cargo run</c> splits them.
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
    private static int BuildAndRun(Func<SourceText?> read, IReadOnlyList<string> program, bool release, bool lines, string? cpu, (Allocator Allocator, ulong Limit) variant, bool fatal, TextWriter error, Func<ClangSearch> find, Target? host, Func<string?> places, bool tests = false, ulong seed = 0, (int Jobs, TextWriter Output, TestOptions Options)? runner = null)
    {
        if (Ready(error, host, places) is not var (target, root))
        {
            return 1;
        }

        if (read() is not { } source)
        {
            return 1;
        }

        var samples = tests ? DocSamples.Of(source, source.Folder) : [];
        var untested = false;
        var emitted = Compile(source, target, release, lines, CpuOf(cpu, find, error), variant, fatal, error, tests, seed, samples: samples.Count > 0 ? () => untested = true : null, coverage: runner?.Options.Coverage is not null, fuzz: runner?.Options.Fuzz is not null);
        if (emitted is null && !untested)
        {
            return 1;
        }

        List<TestEntry> entries = [.. emitted?.Tests ?? [], .. samples];
        if (runner is { } picking && TestRunner.Unmatched(entries, picking.Options) is { } unmatched)
        {
            error.Write(unmatched);
            return 1;
        }

        if (runner is { Options.Affected: { } affected } choosing && affected.Choose(source, entries, choosing.Options, Rebuilt, choosing.Output, error) is { } none)
        {
            return none;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return 1;
        }

        CoverageTools? counters = null;
        if (runner?.Options.Coverage is not null)
        {
            if (emitted?.Coverage is not { Functions.Count: > 0 })
            {
                error.Write($"error: coverage (nothing to count in {source.Name})\n  note: --coverage counts what `test` blocks run of the code outside them, and nothing that a sample of documentation runs\n");
                return 1;
            }

            counters = CoverageTools.Find(clang, Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows(), CoverageTools.Ask, error);
            if (counters is null)
            {
                return 1;
            }
        }

        if (Placed(root, error) is not { } place)
        {
            return 1;
        }

        using (place)
        {
            var executable = Path.Combine(place.Directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            if (emitted is not null && !Built(emitted, clang, place.Directory, executable, source, error, jobs: runner?.Jobs ?? Environment.ProcessorCount, picks: runner is { } picker ? picker.Options.Picks : null))
            {
                return 1;
            }

            if (runner is not { } r)
            {
                return RunProgram(executable, program, root, error);
            }

            if (r.Options.Mutate)
            {
                return Mutated(r);
            }

            using var stops = r.Options.Seeds is null && !r.Options.Walks ? null : Processes.Stops();
            var covered = emitted?.Coverage is { } counted && counters is { } tools ? new CoverageRun(counted, tools, r.Options.Coverage!, executable, place.Directory) : null;
            var snapshots = new Snapshots(source, emitted?.Snapshots ?? [], r.Options.Accept, r.Options.Again(source.Name), place.Directory);
            if (samples.Count == 0)
            {
                return Tested(entries, emitted?.RunValues, executable, source.Name, seed, r.Jobs, r.Options, r.Output, error, snapshots: snapshots, coverage: covered);
            }

            if (CpuOf(cpu, () => search, error)() is not { } named)
            {
                return 1;
            }

            var runtime = Builder.CheckRuntime(target) with { Allocator = variant.Allocator, Limit = variant.Limit };
            return Tested(entries, emitted?.RunValues, executable, source.Name, seed, r.Jobs, r.Options, r.Output, error, new DocSamples(source, runtime, clang, new CaseOptions(release, lines, named, fatal, seed, r.Jobs, r.Options), place.Directory), snapshots, covered);

            // Y21: the program of every change is built as this one was, but for its lints, which are the unchanged program's to report
            int Mutated((int Jobs, TextWriter Output, TestOptions Options) r)
            {
                if (CpuOf(cpu, () => search, error)() is not { } named)
                {
                    return 1;
                }

                var runtime = Builder.CheckRuntime(target) with { Allocator = variant.Allocator, Limit = variant.Limit };
                Func<ProgramSyntax, ProgramSyntax>? Change(Mutant? mutant) => mutant is null ? null : tree => Mutants.With(tree, mutant);
                var build = new MutationBuild(
                    m => Builder.Compile(source, source.Grants, runtime, testBuild: !release, lines, () => named, tests: true, seed, change: Change(m)),
                    (made, directory, path) => Builder.Build(made, clang, directory, path, 1, r.Options.Picks),
                    samples.Count == 0 ? null : (m, folder) => new DocSamples(source, runtime, clang, new CaseOptions(release, lines, named, fatal && m is null, seed, r.Jobs, r.Options), place.Directory, Change(m), folder));
                using var ends = Processes.Stops();
                return MutationRun.Write(source, entries, emitted?.RunValues, emitted?.Snapshots ?? [], build, executable, Environment.CurrentDirectory, place.Directory, root, seed, r.Jobs, r.Options, r.Options.Picking + r.Options.Again(source.Name), r.Output, error);
            }
        }

        // Y23: the program at `HEAD`, built as this one, its lints and its errors said nowhere
        Compilation Rebuilt(SourceText other) =>
            Builder.Compile(other, other.Grants, Builder.CheckRuntime(target) with { Allocator = variant.Allocator, Limit = variant.Limit }, testBuild: !release, lines, CpuOf(cpu, find, error), tests: true, seed);
    }

    /// <summary>
    /// <c>kurz test</c>'s run of the built program (Y2, Y3, Y12, Y15, Y16, Y18): the program once for its values for the run, where it has any, and once for each test <paramref name="options"/> picks
    /// that writes no <c>skip</c>, in the caller's directory, with the command's environment and an empty standard input, as chapter 0 runs
    /// a case, at most <paramref name="jobs"/> at a time; each picked test's block or event on <paramref name="output"/> in the order of the
    /// file, then the counts or the summary's event, named by <paramref name="file"/> as the command line gave it; the exit code
    /// <see cref="TestRunner.Write"/> gives. A failure of the run itself, which ends its schedule, is the command's own, its error on
    /// <paramref name="error"/> (<see cref="TestRunner.Write"/>). The samples of documentation among <paramref name="tests"/> are built and run by
    /// <paramref name="samples"/> (Y19).
    /// </summary>
    internal static int Tested(IReadOnlyList<TestEntry> tests, IReadOnlyList<RunValueEntry>? values, string executable, string file, ulong seed, int jobs, TestOptions options, TextWriter output, TextWriter error, DocSamples? samples = null, Snapshots? snapshots = null, CoverageRun? coverage = null) =>
        TestRunner.Write(executable, tests, file, seed, jobs, null, new Dictionary<string, string?>(), options, output, error: error, values: values, samples: samples, snapshots: snapshots,
            progress: OnConsole(error) && !Console.IsErrorRedirected ? error.Write : null, coverage: coverage);

    /// <summary>
    /// Has clang build the program (<see cref="Builder.Build"/>); false with the failure written where it does not: each <c>asm</c> the
    /// assembler refuses as the command writes a compile error, <c>asm-refused</c> at its line of
    /// <paramref name="source"/> (R11, R12), and any other failure as clang's. Where <paramref name="split"/> holds, clang is called
    /// twice, as <c>--timings</c> times the calls. The programs of the <c>mock</c>s of the tests <paramref name="picks"/> picks are built
    /// beside it, <paramref name="jobs"/> at a time (Y9).
    /// </summary>
    internal static bool Built(EmittedProgram program, Clang clang, string workingDirectory, string outputPath, SourceText source, TextWriter error, bool split = false, int jobs = 1, Func<TestEntry, bool>? picks = null)
    {
        try
        {
            Builder.Build(program, clang, workingDirectory, outputPath, jobs, picks, split);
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
    /// program with no test too, with the command's failure written, so that a run that checked nothing does not look like a pass (Y4).
    /// Where <paramref name="fatal"/> holds (<c>--warnings-as-errors</c>), each lint is written as an error with its id and its text, and a
    /// program with a lint is null as a program with an error is (E8). <paramref name="fineTimers"/> is <c>--fine-timers</c> (section 6).
    /// Where <paramref name="samples"/> is given, the documentation of the program holds samples (Y19), so that a program with no
    /// <c>test</c> has tests: it is called for one, null too, that nothing else refuses.
    /// </summary>
    private static EmittedProgram? Compile(SourceText source, Target target, bool release, bool lines, Func<Cpu?> cpu, (Allocator Allocator, ulong Limit) variant, bool fatal, TextWriter error, bool tests = false, ulong seed = 0, List<string>? report = null, bool fineTimers = false, Action? samples = null, bool coverage = false, bool fuzz = false, Machine? other = null)
    {
        var runtime = other is { } to ? Builder.CheckRuntime(to.Target, to.Arch) with { Elsewhere = true } : Builder.CheckRuntime(target);
        var compilation = Builder.Compile(source, source.Grants, runtime with { Allocator = variant.Allocator, Limit = variant.Limit }, testBuild: !release, lines, cpu, tests, seed, fineTimers: fineTimers, coverage: coverage, fuzz: fuzz);
        report?.AddRange(compilation.Report);
        var linted = false;
        foreach (var d in compilation.Diagnostics.Sorted)
        {
            var failing = fatal && d.Kind == DiagnosticKind.Warning;
            linted |= failing;
            error.Write((failing ? Diagnostic.Error(d.Id, d.Line, d.Message) : d).At(source) + "\n");
        }

        if (compilation.NoTest && samples is not null)
        {
            if (!linted)
            {
                samples();
            }
        }
        else if (compilation.NoTest)
        {
            error.Write($"error: no test in {source.Name}\n  help: write a test as `test \"name\" {{ ... }}` at the top level of {(source.Folder ? "a file of the folder" : "the file")}\n");
        }

        if (compilation.NoStart)
        {
            error.Write($"error: no top-level code in {source.Name}\n  note: the program starts at the statements at the top level of one of its files, and none has any\n  help: write them in one file of the folder\n");
        }

        return linted ? null : compilation.Program;
    }

    /// <summary> The CPU <c>--cpu</c> names, as the clang found knows it, once the checker accepted the program, or the machine's
    /// baseline without the option; null with the failure written where no clang is found, where clang knows no CPU of that name for the
    /// machine's architecture (the failure is the command's own, naming clang's list), or where clang fails on the question (with what
    /// it wrote).
    /// </summary>
    private static Func<Cpu?> CpuOf(string? name, Func<ClangSearch> find, TextWriter error) => CpuOf(name, find, error, Builder.HostCpu, null);

    /// <summary>The refusal of the CPU <c>native</c>, this machine's own, in a build for another architecture (section 2, issue K1256): no CPU, with the failure written.</summary>
    private static Cpu? NoNative(Machine to, TextWriter error)
    {
        error.Write($"error: a build for {to.Name} cannot be for the CPU `native`\n  note: it is the CPU of the machine that builds, {(Builder.HostArch == Arch.X64 ? "an x86-64" : "a 64-bit Arm")} one\n  help: name a CPU of {to.Name}, or leave --cpu out\n");
        return null;
    }

    /// <summary> <see cref="CpuOf(string?, Func{ClangSearch}, TextWriter)"/> on a machine whose baseline is <paramref name="host"/>, for
    /// the target <paramref name="target"/> names, the machine's where it is null; and where the CPU has a set beyond the baseline, the
    /// start check's refusals (section 2): an x86-64 set the check cannot read, named, and on 64-bit Arm any such set, whose check no
    /// machine here runs (`not supported`).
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

            error.Write($"error: clang {clang.Version} knows no {(x86 ? "x86-64" : "64-bit Arm")} CPU named `{name}`\n  note: `clang --target={triple} --print-supported-cpus` lists the ones it knows\n  help: name one of those{(x86 == (Builder.HostArch == Arch.X64) ? ", or native" : string.Empty)}\n");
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
    /// string's block raised and lowered (R1); <c>rt.common.FormatHex.</c>, <c>rt.common.FormatLong.</c> and <c>rt.common.FormatULong.</c>, the text of an integer with
    /// its format (X13); <c>rt.common.Order.</c>, the order of two strings (T32); <c>std.Find.</c> and <c>std.BytesAt.</c>, a string's
    /// search (X1), and <c>std.FindShort.</c>, <c>std.FindInt.</c> and <c>std.FindLong.</c>, that of a list of numbers (X9); <c>std.SubstringCut.</c>, <c>rt.common.NotCharBoundary.</c> and <c>piece.string</c>, a part of a string checked, its
    /// refusal written and the part made (X2); <c>std.TrimStart.</c> and <c>std.TrimEnd.</c>, the ends of a trim (X4); the block of a
    /// list (M9, M11): <c>std.ListAllocate.</c>, <c>std.ListTakeOver.</c> and <c>std.ListOf.</c>, a block made, <c>std.ListCount.</c> and
    /// <c>std.ListItems.</c>, its count and its items read, <c>std.ListRetain.</c>, <c>std.ListRelease.</c> and <c>std.ListFree.</c>, its
    /// count raised and lowered and the block freed (R1), <c>std.ListShared.</c> and <c>std.ListCopy.</c>, a block other values hold
    /// copied before it changes (M3), <c>std.ListHasRoom.</c>, <c>std.ListGrow.</c>, <c>std.ListPush.</c>, <c>std.ListShorten.</c> and
    /// <c>std.ListClear.</c>, its items added, taken and cleared, and <c>rt.common.AllocationFailed.</c>, an allocation refused; the text
    /// of a list (A4), <c>rt.common.Allocate.</c>, <c>rt.common.ListText.</c> and <c>std.Free.</c>; the sort of a list of strings (X8),
    /// <c>std.TextsAlike.</c>, <c>std.TextHeads.</c>, <c>std.TextsPlaced.</c> and <c>std.TextsTied.</c>, and the one by counted keys,
    /// <c>std.KeySpan.</c> and <c>std.PlacedByKey.</c>, and the one by string keys, <c>std.KeyHeads.</c>, <c>std.HeadsTied.</c>,
    /// <c>std.PlacesByBits.</c> and <c>std.HeadsToTexts.</c>; and the bytes of a string and the
    /// string of bytes (T15), <c>std.StringList.</c>, <c>std.ListString.</c>, <c>rt.common.Utf8Invalid.</c> and
    /// <c>rt.common.Utf8Lossy.</c>; the program's arguments (S13), <c>rt.sys.Arguments.</c> and <c>rt.common.InvalidArgument.</c>, their
    /// refusal; the end of a top-level <c>return</c> with a value (F17), <c>rt.sys.Exit.</c>; and the block of a map (M9), of a key that
    /// keeps its hash and of one that does not: <c>std.MapKeys.</c> and <c>rt.common.RandomFailed.</c>, the keys of its hash and their
    /// refusal, <c>std.MapNew.</c>, a block made, <c>std.MapHash.</c>, a key's hash, <c>std.HashStart.</c>, <c>std.HashWord.</c> and
    /// <c>std.HashEnd.</c>, the hash of a key made of words, which a list as a key reaches, <c>std.MapFastHash.</c>, <c>std.MapRoom.</c>,
    /// <c>std.MapControl.</c> and <c>std.MapSlots.</c>, its probe, <c>std.MapFull.</c>, its walk, <c>std.MapLongLookup.</c>, <c>std.MapRehashMark.</c> and
    /// <c>std.MapRehashPlace.</c>, a probe past its bound and the rehash in place, <c>std.MapEmpty.</c>, <c>std.MapAdded.</c>,
    /// <c>std.MapTripped.</c>, <c>std.MapSwitched.</c>, <c>std.MapGrow.</c> and <c>std.MapGrown.</c>, an entry added and the block switched or
    /// grown, <c>std.MapCount.</c>, its count, <c>std.MapRetain.</c>, <c>std.MapRelease.</c> and <c>std.MapFree.</c>, its count raised and
    /// lowered and the block freed (R1), <c>std.MapShared.</c> and <c>std.MapCopy.</c>, a block other values hold copied (M3),
    /// <c>std.MapErase.</c> and <c>std.MapClear.</c>, its entries taken, and <c>std.MapWalk.</c>, the hold of a loop over it and of its text
    /// (M10, A6), and of a method that works in one of its entries; the nullable places methods work in (D16), <c>std.PlacesHeld.</c>,
    /// <c>std.PlaceKept.</c> and <c>std.PlaceLeft.</c>; and the reading of the monotonic clock (S25), <c>rt.sys.MonotonicNow.</c>; and a file read whole (S6), <c>rt.common.CPath.</c>
    /// and <c>rt.common.FreePath.</c>, its path as C reads it, the emitter's <c>file.read.all</c>, the read, <c>rt.sys.ErrorKind.</c> and
    /// <c>rt.sys.ErrorCode.</c>, the kind and the number of its failure (S1), and <c>rt.common.WaitCut.</c>, a call a deadline cut; and the
    /// SHA-256 of bytes and their hexadecimal digits (H1, H2), <c>std.Sha256Hash.</c> and <c>std.HexEncode.</c>, the other hashes, the hashers and the comparisons in fixed time (H1, H3, H4), <c>std.Md5Hash.</c>, <c>std.HasherOwned.</c> and their siblings, and random bytes (H11), <c>std.SecureBytes.</c>; a command run (S17, S18),
    /// <c>rt.common.CommandNew.</c>, the functions that append its members, <c>rt.common.CommandAdd.</c> and <c>rt.common.CommandArgs.</c>
    /// among them, and <c>rt.sys.CommandOutput.</c> and <c>rt.sys.CommandStatus.</c>, which each give a union of the runtime's types, and a child beside
    /// the program (S19), <c>rt.sys.CommandSpawn.</c>, <c>rt.sys.SpawnFailure.</c>, <c>rt.sys.ChildWait.</c>, <c>rt.sys.ChildWaitWithOutput.</c>,
    /// <c>rt.sys.ChildKill.</c>, <c>try.reader</c> and <c>release.ChildProcess</c>; a file written whole (S6), <c>rt.sys.OpenFile.</c>, <c>rt.sys.WriteFile.</c>, on Windows <c>rt.sys.WriteHandle.</c>, and
    /// <c>rt.sys.CloseFile.</c>;
    /// and the strings of a list joined (X6), <c>std.Join.</c>; a string split (X5), <c>std.Split.</c>;
    /// and a part of a string replaced (X5), <c>std.Replace.</c>; and a string appended to in place (X16), <c>std.ListHasRoomFor.</c>,
    /// <c>std.ListReserve.</c>, <c>std.BytesEnd.</c> and <c>std.BytesAdded.</c>; and the text of a <c>double</c> and of a <c>float</c> (A8, A14),
    /// <c>rt.common.TextOfDouble.</c> and <c>rt.common.TextOfFloat.</c>, and with a format (X13), <c>rt.common.FormatDouble.</c> and
    /// <c>rt.common.FormatFloat.</c>; and the operations, the conversions, the text and the format of a <c>decimal</c> (T30, T26, A8, X13),
    /// <c>rt.common.DecimalAdd.</c> and its siblings, and one read from a string (X7), <c>std.ParseDecimal.</c>; and the text of a duration (A12), <c>rt.common.TextOfDuration.</c>; and the reading of the wall clock
    /// (S15), <c>rt.sys.Now.</c>, and the text of a timestamp (A16), <c>rt.common.TextOfTimestamp.</c>; and the text of a <c>char</c> (A8),
    /// <c>rt.common.TextOfChar.</c>, its bytes in UTF-8, <c>std.Utf8.</c>, and the ends of a trim of one (X4), <c>std.RunStart.</c> and
    /// <c>std.RunEnd.</c>; and a string's change of case in ASCII (X3), <c>std.AsciiCase.</c>, and by Unicode's mapping, <c>std.UnicodeCase.</c>,
    /// which this program does not call either, since the module would hold a case table, nor the characters of a text (T16, X15),
    /// <c>std.CodePointAt.</c>, <c>std.CodePointList.</c>, <c>std.CodePoints.</c> and <c>std.CodePointStart.</c>; and the size of a file (S6),
    /// <c>rt.sys.FileSize.</c>; and a file and a socket as values (S2 to S5, S9, S24, S27), the functions of a handle's count, of its calls in
    /// flight, of its close and of its reader's lock, the calls of the system on it and the list of the handles of a heap (issue K799); a file opened to read
    /// and to write, a file and a directory forced to the disk, the lock of a file and its length set (S30 to S33), <c>rt.sys.OpenOrCreateFile.</c>, <c>rt.sys.CreateNewFile.</c>,
    /// <c>rt.sys.FlushFile.</c>, <c>rt.sys.FlushDirectory.</c>, <c>rt.common.FileLocked.</c> and <c>rt.sys.SetFileLength.</c>; and the
    /// options of a socket and its bounded write that <c>std/</c> alone calls (W10, W11), <c>rt.sys.SetNoDelay.</c> and
    /// <c>rt.sys.WriteWithin.</c>, which this program does not call (<see cref="Emitter.LibraryCalls"/>), nor the placing again of a copied
    /// map whose keys reach an instance (U12), <c>rt.common.CopyAfter.</c>; and the
    /// lines of a file and standard input (S16, S22), <c>lines.pull</c>, <c>stdin.pull</c>, <c>read.rest</c>, the heap of standard input and the two calls a read of it waits between, <c>rt.common.StdinWaits.</c> and <c>rt.common.StdinWaited.</c>; and
    /// a variable of the environment, a sleep, a signal and the bytes of hexadecimal digits (S14, S28, S37, H7), <c>rt.sys.Variable.</c>,
    /// <c>rt.common.Slept.</c>, <c>rt.common.SignalNext.</c> and <c>std.HexDecode.</c>, and of the digits a secret string holds (H8), <c>std.HexDecodeHidden.</c>; and
    /// a number read from a string (X7), <c>std.ParseInteger.</c>, <c>parse.double</c> and <c>parse.float</c>; and
    /// a file or a directory removed, renamed, asked for, made and listed, and a file's lines at once (S7, S8, S15, S29),
    /// <c>rt.sys.DeleteFile.</c>, <c>rt.sys.ListDirectory.</c> and <c>std.FileReadAllLines.</c> among them; and
    /// a text builder (X15), its room, a text written a number of times or replaced within a part, and the end of a negative count,
    /// <c>std.ListRoom.</c>, <c>std.BytesRoom.</c>, <c>std.CopyRepeated.</c>, <c>std.ReplaceWithin.</c> and <c>rt.common.NegativeCount.</c>; and
    /// an actor made, called, sent a message and shown (U2, U4, U6, U10), its heap, its record, its messages and their replies, the copies that
    /// cross to it and the settings read at the start of a program with one, <c>rt.common.ActorNew.</c>, <c>rt.common.Enqueue.</c>,
    /// <c>rt.common.CopyPush.</c>, <c>rt.common.LogFilter.</c> and their siblings; the one actor of a <c>per node</c> type, found or started at a
    /// message to its name (U51, U52), <c>rt.common.PerFind.</c>, <c>rt.common.PerStarted.</c> and <c>rt.common.PerBuilt.</c>; the heap
    /// of the root's jobs, which a use of <c>every</c> takes (J15), <c>rt.common.JobSideHeap.</c>; a message that waits for its <c>when</c>
    /// (U67), set aside and looked at again, <c>rt.common.NotYet.</c>, <c>rt.common.SetAside.</c> and <c>rt.common.LookAgain.</c>; a block of
    /// <c>on crash</c> (U28 to U30), the thrown value kept, the decision and the texts of the crash, <c>rt.common.Thrown.</c>,
    /// <c>rt.common.Decide.</c>, <c>rt.common.Escalates.</c>, <c>rt.common.TextAt.</c> and <c>rt.common.ChainText.</c>; the block of an <c>attempt</c> (U46), its child made, its reply read
    /// and the end of its children and of the message of its crash, <c>rt.common.AttemptNew.</c>, <c>rt.common.Attempted.</c>,
    /// <c>rt.common.ChildrenEnded.</c> and <c>rt.common.PendingLeft.</c>; the block that is lent a field (U71), in the heap of its value, which
    /// goes back at its end and is freed where the field is given <c>null</c>, <c>rt.common.LendNew.</c> to <c>rt.common.LendFreed.</c>; the end
    /// of a call by <c>fail</c> (U72), <c>rt.common.CallFails.</c> and its siblings; the block <c>parallel</c> (Z1), its clock and its deadline read, a
    /// statement's heap and child made, its message queued and waited for, its crash raised, and the test of its flag at a turn of a loop (Z15),
    /// <c>rt.common.ParallelNow.</c> to <c>rt.common.TimedOut.</c>, and <c>std.HeapTake.</c>; and a block of <c>within</c> (U38, U40), its deadline set and
    /// put back and a bound of zero or less refused, <c>rt.common.BlockEnter.</c>, <c>rt.common.BlockExit.</c> and <c>rt.common.InvalidBound.</c>, and
    /// one of <c>without deadline</c> (U70), <c>rt.common.BlockFree.</c> and <c>rt.common.BlockBound.</c>; and
    /// a cache (J16), its opening, a use of it, a fill whose body passes on a case, its entries dropped and a time or a bound of zero or
    /// less refused, <c>rt.common.CacheMade.</c> and its siblings; the end of a <c>check</c> (Y6) and of a contract (I2) whose condition is false,
    /// <c>rt.common.CheckFailed.</c> and <c>rt.common.ContractFailed.</c>; a <c>static</c> field computed at its first read (K20), its entry, its heap and the
    /// test before each wait, <c>rt.common.StaticEntered.</c>, <c>rt.common.StaticHeapNew.</c>, <c>rt.common.StaticLanded.</c> and
    /// <c>rt.common.StaticWaits.</c>; a value written as the bytes of this build and read back (H13),
    /// <c>rt.common.LayoutWritten.</c> and <c>rt.common.LayoutRead.</c>; and
    /// a log call (P3, P7), its level read against the filter, a field of a text in quotes and its line written, <c>rt.common.LogEnabled.</c>,
    /// <c>rt.common.LogQuoted.</c> and <c>rt.common.LogLine.</c>; and
    /// the end of a <c>throw</c> (O6), <c>rt.common.Throw.</c>.
    /// </summary>
    internal const string RuntimeHarness = "n = 1\ns = \"x\"\nprint(n / n)\nprint(ulong(n))\nprint(s == s)\nprint(\"{n}{s}\")\nt = \"{n}{s}\"\nu = t\n"
        + "print(u.Contains(s) || u.StartsWith(s))\nprint(u.Substring(0, 1))\nprint(u.Trim())\nprint(s < u)\nprint(\"{n:X}{n:D}{ulong(n):D}\")\n"
        + "mut xs = [n]\nxs.Add(n)\nxs[0] = n\nxs.Insert(0, n)\nprint(xs.RemoveAt(0))\nprint(xs[0..<1])\nprint(xs.Contains(n))\nzs = xs\n"
        + "print([long(n)].Contains(long(n)))\nprint([short(n)].Contains(short(n)))\n"
        + "xs.Clear()\nprint(zs)\nmut ys = [s]\nprint(ys)\nb = s.Bytes\nprint(string.FromUtf8Lossy(b))\n"
        + "mut m = Map<string, int>()\nm[s] = n\nprint(m[s] ?? n)\nprint(m.ContainsKey(s))\nfor k, v in m {\n    print(\"{k}{v}\")\n}\n"
        + "print(m)\nw = m\nprint(m.Remove(s) ?? n)\nm.Clear()\nprint(w.Count)\nmut q = Map<int, int>(n)\nq[n] = n\nprint(q.Count)\n"
        + "mut h = Map<List<int>, int>()\nh[xs] = n\nprint(h.Count)\n"
        + "i = instant.Now\nprint(i.Elapsed < 1s)\nprint(i.Elapsed)\nclock = timestamp.Now\nprint(clock)\n"
        + "match File.ReadAll(s) {\n    Bytes r => print(r.Count)\n    IoError x => print(x.Code)\n}\n"
        + "match File.Open(s) {\n    File g => {\n        mut into = Bytes()\n        print(g.Read(mut into, n) else { IoError x => x.Code })\n"
        + "        print(g.Fill(mut into) else { IoError x => x.Code })\n        g.Consume(n) else { IoError x => print(x.Code) }\n"
        + "        g.Seek(0) else { IoError x => print(x.Code) }\n        g.Write(b) else { IoError x => print(x.Code) }\n"
        + "        g.SetLength(n) else { IoError x => print(x.Code) }\n"
        + "        for line in g.Lines() {\n            print(line)\n        } else {\n            IoError x => print(x.Code)\n            InvalidUtf8 x => print(x.At)\n        }\n"
        + "        g.FlushToDisk() else { IoError x => print(x.Code) }\n        g.Lock() else { IoError x => print(x.Code) }\n        g.TryLock() else { IoError x => print(x.Code) }\n"
        + "        g.Close() else { IoError x => print(x.Code) }\n    }\n    IoError x => print(x.Code)\n}\n"
        + "match File.OpenOrCreate(s) {\n    File g => print(0)\n    IoError x => print(x.Code)\n}\nDirectory.FlushToDisk(s) else { IoError x => print(x.Code) }\n"
        + "match File.CreateNew(s) {\n    File g => print(0)\n    IoError x => print(x.Code)\n}\n"
        + "for line in Stdin.Lines() {\n    print(line)\n} else {\n    IoError x => print(x.Code)\n    InvalidUtf8 x => print(x.At)\n}\n"
        + "match Stdin.ReadAll() {\n    Bytes r => print(r.Count)\n    IoError x => print(x.Code)\n}\n"
        + "match TcpListener.Bind(s) {\n    TcpListener g => {\n        print(g.Port)\n        g.SetAcceptTimeout(1s) else { IoError x => print(x.Code) }\n"
        + "        match g.Accept() {\n            TcpStream a => {\n                mut into = Bytes()\n"
        + "                print(a.Read(mut into, n) else { IoError x => x.Code })\n                a.ShutdownWrite() else { IoError x => print(x.Code) }\n"
        + "            }\n            IoError x => print(x.Code)\n        }\n    }\n    IoError x => print(x.Code)\n}\n"
        + "match TcpStream.Connect(s) {\n    TcpStream g => print(0)\n    IoError x => print(x.Code)\n}\n"
        + "int RuntimeIrReads(TcpReader reads) => 0\n"
        + "match TcpStream.Connect(s, 1s) {\n    TcpStream g => match g.Split() {\n        TcpHalves v => {\n            reads = v.Reader\n"
        + "            print(attempt { RuntimeIrReads(move reads) } else { Crashed => 0 })\n        }\n        IoError x => print(x.Code)\n    }\n    IoError x => print(x.Code)\n}\n"
        + "print(Hex.Encode(Sha256.Hash(b)))\nmut h1 = Sha256.New()\nh1.Update(b)\nprint(h1.Finish())\n"
        + "allow md5-insecure print(Md5.Hash(b))\nallow md5-insecure mut h2 = Md5.New()\nh2.Update(b)\nprint(h2.Finish())\n"
        + "print(Crc32.Hash(b))\nmut h3 = Crc32.New()\nh3.Update(b)\nprint(h3.Finish())\n"
        + "print(Hmac.Sha256(b, b))\nprint(Hmac.VerifySha256(b, b, b))\nprint(FixedTime.Equal(b, b))\nprint(SecureRandom.Bytes(2).Count)\nmut h4 = Hmac.NewSha256(b)\nh4.Update(b)\nprint(h4.Finish())\n"
        + "print(string.Join(s, ys))\nys.Sort()\nys.SortBy(y => y.Bytes.Count)\nys.SortBy(y => y)\n"
        + "mut built = TextBuilder(n)\nbuilt.Append('x', n)\nbuilt.Replace(s, s, 0, n)\nprint(built.EnsureCapacity(n))\nprint(built)\n"
        + "print(u.Split(s))\n"
        + "print(u.Replace(s, t))\n"
        + "c = 'x'\nprint(c)\nprint(u.Trim(c))\nprint(u.ToLowerAscii())\n"
        + "match File.Size(s) {\n    long r => print(r)\n    IoError x => print(x.Code)\n}\n"
        + "File.Delete(s) else { IoError x => print(x.Code) }\nFile.Rename(s, t) else { IoError x => print(x.Code) }\n"
        + "print(File.Exists(s) else { IoError x => false })\nDirectory.Create(s) else { IoError x => print(x.Code) }\n"
        + "Directory.CreateNew(s) else { IoError x => print(x.Code) }\nDirectory.Delete(s) else { IoError x => print(x.Code) }\n"
        + "match File.Modified(s) {\n    timestamp r => print(r)\n    IoError x => print(x.Code)\n}\n"
        + "match File.Kind(s) {\n    FileKind r => print(r == FileKind.Link)\n    IoError x => print(x.Code)\n}\n"
        + "match File.LinkTarget(s) {\n    string r => print(r)\n    null => print(0)\n    IoError x => print(x.Code)\n}\n"
        + "File.CreateSymbolicLink(s, t) else { IoError x => print(x.Code) }\n"
        + "File.SetUnixFileMode(s, File.GetUnixFileMode(s) else { IoError x => UnixFileMode.None }) else { IoError x => print(x.Code) }\n"
        + "match Directory.List(s) {\n    List<string> r => print(r.Count)\n    IoError x => print(x.Code)\n}\n"
        + "match File.ReadAllLines(s) {\n    List<string> r => print(r.Count)\n    IoError x => print(x.Code)\n    InvalidUtf8 x => print(x.At)\n}\n"
        + "match Environment.Variable(s) {\n    string r => print(r)\n    EnvError x => print(x)\n}\n"
        + "match Hex.Decode(s) {\n    Bytes r => print(r.Count)\n    HexError x => print(x)\n}\nmatch Hex.Decode(Secret(s)) {\n    Secret<Bytes> r => print(r.Count)\n    HexError x => print(x)\n}\nEnvironment.Sleep(0ms)\nprint(Environment.NextSignal().Number)\nprint(Environment.ProcessorCount)\n"
        + "match Stdin.ReadKey() {\n    KeyPress r => print(r.Kind == KeyKind.Enter)\n    IoError x => print(x.Code)\n}\nif Stdout.IsTerminal {\n    Stdout.ClearScreen()\n}\n"
        + "match Environment.CurrentDirectory {\n    string r => print(r)\n    IoError x => print(x.Code)\n}\n"
        + "match Environment.ProcessPath() {\n    string r => print(r)\n    IoError x => print(x.Code)\n}\n"
        + "print(Path.Combine(Path.GetDirectoryName(s), Path.GetFileName(s)))\nprint(Path.GetExtension(s))\n"
        + "match long.Parse(s) {\n    long r => print(r)\n    ParseError x => print(x)\n}\n"
        + "match double.Parse(s) {\n    double r => print(r)\n    ParseError x => print(x)\n}\n"
        + "match float.Parse(s) {\n    float r => print(r)\n    ParseError x => print(x)\n}\n"
        + "mut grows = s\ngrows = \"{grows}{n}\"\nprint(grows)\n"
        + "d = n / 2.0\nf = float(d)\nprint(d)\nprint(f)\nprint(\"{d:F1}{f:F1}\")\n"
        + "exact = decimal(d)\nprint(exact + exact * exact / exact % exact)\nprint(\"{exact:F1}\")\nprint(exact < n)\nprint(double(exact))\nprint(int(exact))\n"
        + "match decimal.Parse(s) {\n    decimal r => print(r)\n    ParseError x => print(x)\n}\n"
        + "match timestamp.Parse(s) {\n    timestamp r => print(r)\n    ParseError x => print(x)\n}\n"
        + "match File.WriteAll(s, b) {\n    IoError x => print(x.Code)\n    else => print(0)\n}\n"
        + "match Command.New(s).Args(ys).Input(b).Input(s).Stdout(Stdio.Null).Timeout(1s).Output() {\n    ProcessOutput o => print(o.Status.Code)\n    IoError x => print(x.Code)\n    ExitError x => print(x.Program)\n}\n"
        + "Command.New(s).Arg(s).Status() else {\n    IoError x => print(x.Code)\n    ExitError x => print(x.Program)\n}\n"
        + "match Command.New(s).Spawn() {\n    ChildProcess p => {\n        p.Kill() else { IoError x => print(x.Code) }\n"
        + "        p.Wait() else {\n            IoError x => print(x.Code)\n            ExitError x => print(x.Program)\n        }\n"
        + "        match p.WaitWithOutput() {\n            ProcessOutput o => print(o.Status.Code)\n            IoError x => print(x.Code)\n            ExitError x => print(x.Program)\n        }\n    }\n    IoError x => print(x.Code)\n}\n"
        + "class RuntimeIrNode(int N, mut weak RuntimeIrNode? Up)\n"
        + "actor RuntimeIrActor(string S) {\n    pub void Give(List<string> texts, Map<string, int> counts) {\n        print(S)\n    }\n\n    pub List<string> Take() => [S]\n\n    pub int Room(int asked) when asked > 0 => asked\n\n    mut List<string>? lent = null\n\n    pub int Lend(int asked) {\n        return attempt lend lent {\n            lent = [S]\n            return 10 / asked\n        } else {\n            Crashed fallen => fail fallen\n        }\n    }\n\n    pub int Lends(int asked) => Lend(asked)\n\n    pub void Close() {\n        lent = null\n    }\n\n    pub int Keep(RuntimeIrNode node) => node.N\n\n    pub void Fall() {\n        throw S\n    }\n}\n"
        + "cell = spawn RuntimeIrActor(s)\ncell.Give(ys, m)\nsend cell.Give(ys, m)\nprint(cell.Take())\nprint(cell.Keep(copy RuntimeIrNode(n, null)))\nprint(cell)\n"
        + "actor RuntimeIrOne per node {\n    pub int One() => 1\n}\n"
        + "print(RuntimeIrOne.One())\n"
        + "within i.Elapsed {\n    print(n)\n}\nwithout deadline {\n    print(cell.Room(n))\n}\nprint(cell.Lend(n) + cell.Lends(n))\ncell.Close()\n"
        + "guarded = spawn RuntimeIrActor(s) on crash (e) {\n    print(e.Chain)\n    restart\n}\nprint(guarded.Take())\n"
        + "tried = attempt { n } else {\n    Crashed => 0\n}\nprint(tried)\n"
        + "data RuntimeIrStep(int N) {\n    pub mut void Go(RuntimeIrSteps at) {\n        at.One = null\n        N = 1\n    }\n}\nclass RuntimeIrSteps(mut RuntimeIrStep? One)\n"
        + "stepping = RuntimeIrSteps(RuntimeIrStep(n))\nstepping.One?.Go(stepping)\nprint(stepping.One == null)\n"
        + "every 1h {\n    print(n)\n}\n"
        + "match SameBuild.Read<int>(SameBuild.Write(n)) {\n    OtherBuild => print(0)\n    Invalid => print(1)\n    else => print(n)\n}\n"
        + "parallel {\n    sum = n + n\n    for turn in 0..<n {\n        print(turn)\n    }\n}\nprint(sum)\n"
        + "duration RuntimeIrLife() => 1h\n\nint RuntimeIrBound() => 9\n\ncache runtimeIrCache<string, long> for RuntimeIrLife() max RuntimeIrBound()\n"
        + "long | IoError RuntimeIrRead(() => long | IoError read) => read()\n"
        + "print(cached runtimeIrCache[s] { n })\nprint(runtimeIrCache.Remove(s))\nruntimeIrCache.Clear()\n"
        + "print(RuntimeIrRead(() => cached runtimeIrCache[s] { File.Size(s) }) else { IoError x => x.Code })\n"
        + "int RuntimeIrOwed(int owed) requires owed > 0 => owed\nprint(RuntimeIrOwed(n))\ncheck n > 0\n"
        + "Log.Information(\"{s}\")\n"
        + "class RuntimeIrStatics {\n    pub static List<string> Kept = [\"{1}\"]\n}\nprint(RuntimeIrStatics.Kept)\n"
        + "if args.Count > n {\n    eprint(s)\n    return n\n}\n"
        + "if args.Count < n {\n    throw s\n}\n";

    /// <summary> <c>kurz runtime-ir [--release] -o file.ll</c>: writes to the file the IR of the runtime of the machine's target and of
    /// <c>std/</c>, as a test build, or a release build where <c>--release</c> says so, emits them, for a compiler that joins its own IR to
    /// them and hands the whole to clang, the compiler written in Kurz (<c>compiler/kz/</c>; design record, section 2; assumed there: the
    /// command's spelling). The text is the module the emitter writes for <see cref="RuntimeHarness"/>, with the definition of <c>kz.main</c>
    /// taken out, which that compiler writes, and four lines before it: <c>; build: test</c> or <c>; build: release</c>; <c>; clang:</c> and
    /// the path of the clang of the pinned major this command finds; and <c>; options:</c> with the options this command's build gives that
    /// clang beside the input and the output (<see cref="Clang.Options"/>), so that the joined IR is built by the clang and with the options
    /// a build of this command takes; and <c>; names:</c> with the names every file sees, which a file's own function cannot take (<see
    /// cref="Checker.NamesEveryFileSees"/>); then <c>; types:</c>, after the line <c>; object:</c> of the second form, with each type the
    /// module numbered as <c>Name=Number</c> (<see cref="EmittedProgram.Types"/>), so that the other compiler gives the runtime's types the
    /// numbers the runtime's unions hold (section 2, issue 31; assumed there: the line, its place and its spelling). The names of the
    /// runtime's functions carry the line of their declaration, and the other compiler reads them from the text.
    /// <para> The second form, <c>kurz runtime-ir [--release] -o file.ll --object file.o</c> (<c>.obj</c> on Windows), writes the runtime compiled once into that object, as Rust links a <c>std</c> it compiled once (section 2, and for a release build as for a test build, 2026-12-14; assumed there: the spelling of the flag and of the line that names the object, and no global of the runtime
    /// made linkable): the text is the module the object is compiled from, without the functions and globals no other module can name (<see cref="WithoutInternals"/>), of each function its first line alone (<see cref="WithoutBodies"/>) and of its metadata the nodes its named lines name (<see cref="WithoutNodes"/>), in which the functions the top-level code of <see cref="RuntimeHarness"/>
    /// calls, itself or through the emitter's helpers, those a program of the compiler written in Kurz calls, are defined without <c>internal</c>, so that a module of its own links to them under the same names (<see cref="Linkable"/>), and <c>kz.main</c> is declared where its definition stood, after a fifth line, <c>; object:</c>, the SHA-256 of the object's bytes in 64 lowercase hexadecimal
    /// digits and the object's full path, the digest stage 1 compares with the object's bytes before each link, as rustc refuses a crate another release of it built (E0514; assumed there: the digest and its check; issue 39); the object is the module compiled
    /// by the clang and with the options a build of this command compiles with (<see cref="Clang.Compile"/>). The first form writes every function whole and <c>internal</c>, those of <see cref="Emitter.LibraryCalls"/> among them, and a build emits the IR it emitted, its functions all <c>internal</c>.
    /// </para>
    /// Exit code 0; 1 with the failure written where no clang of the pinned major is found, where an output is a directory or the object's
    /// directory does not exist, where the text cannot be written, where clang does not build the object, or where the runtime has no
    /// directory for the machine.
    /// </summary>
    private static int RuntimeIr(List<string> arguments, TextWriter error, Func<ClangSearch> find, Target? host)
    {
        var release = false;
        string? named = null;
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
                case "--target" when named is null && i + 1 < arguments.Count:
                    named = arguments[++i];
                    break;
                default:
                    return Usage1(error);
            }
        }

        if (outputPath is null || (named is not null && objectPath is null))
        {
            return Usage1(error); // the start of a program for another machine stands in the object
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

        if (objectPath is not null && SamePath(outputPath, objectPath))
        {
            error.Write($"error: the object would be written over by the IR\n  note: both are {outputPath}\n  help: name another file with --object\n");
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

        if (!MachineOf(named, target, find, error, out var other))
        {
            return 1;
        }

        var search = find();
        if (search.Found is not { } clang)
        {
            error.Write(Failure(search));
            return 1;
        }

        var runtime = other is { } to ? Builder.CheckRuntime(to.Target, to.Arch) : Builder.CheckRuntime(target);
        var program = Harness(runtime, testBuild: !release).Program
            ?? throw new InvalidOperationException("the compiler refused the program of runtime-ir");
        var ir = program.Ir;
        var link = other is null ? null : CrossLink.Of(runtime, ir, any: true);
        var aimed = other is { } machine ? clang.Toward(machine, []) : clang;
        var newline = ir.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n"; // the IR ends its lines in CRLF on Windows
        var head = $"; build: {(release ? "release" : "test")}{newline}; clang: {clang.Path}{newline}; options: {string.Join(' ', aimed.Options(program.Libraries, release, program.Lines))}{newline}"
            + $"; names: {string.Join(' ', Checker.NamesEveryFileSees.Distinct().Order(StringComparer.Ordinal))}{newline}";
        var types = $"; types: {string.Join(' ', program.Types)}{newline}";
        var text = head + types + WithoutMain(ir);
        if (objectPath is not null)
        {
            var (start, stop) = MainAt(ir);
            var module = Linkable(ir, start, stop, newline);
            try
            {
                aimed.Compile(module + link?.Start, objectPath, release, program.Lines, null, sections: true);
                _ = link?.Toward(clang, objectPath + "."); // the libraries of names stand beside the object, `file.o.libc.so`
            }
            catch (ToolchainException e)
            {
                File.Delete(objectPath);
                link?.Remove(objectPath + ".");
                error.Write(ClangFailed(e));
                return 1;
            }

            var digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(objectPath))); // of the bytes clang wrote
            text = head + $"; object: {digest} {Path.GetFullPath(objectPath)}{newline}" + types + WithoutInternals(WithoutNodes(WithoutBodies(module, newline), newline), newline);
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
                link?.Remove(objectPath + ".");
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
        Builder.Compile(SourceText.FromString("runtime-ir", RuntimeHarness), [], runtime, testBuild, cpu: () => new Machine(runtime.Target, runtime.Arch).Baseline, libraryCalls: true);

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
    /// every program it reads and takes nothing from a body (issue K961).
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

    /// <summary>
    /// A module's text without the lines that define a function or a global <c>internal</c> or <c>private</c>, which no other module can name:
    /// the compiler written in Kurz walks that text for every program and takes nothing from them (issue 31). The text holds each function in
    /// one line (<see cref="WithoutBodies"/>).
    /// </summary>
    internal static string WithoutInternals(string ir, string newline) =>
        string.Join(newline, ir.Split(newline).Where(l => !Internal().IsMatch(l)));

    /// <summary>
    /// A module's text without its numbered nodes of metadata but those its lines <c>!llvm.dbg.cu</c> and <c>!llvm.module.flags</c> name: the
    /// others are the line tables of the functions the object holds, four fifths of what the second form of <c>kurz runtime-ir</c> wrote, and
    /// the compiler written in Kurz, which reads that text for every program, takes nothing from them (issue K1008).
    /// </summary>
    internal static string WithoutNodes(string ir, string newline)
    {
        var lines = ir.Split(newline);
        var named = lines.Where(l => l.StartsWith("!llvm.dbg.cu = ", StringComparison.Ordinal) || l.StartsWith("!llvm.module.flags = ", StringComparison.Ordinal))
            .SelectMany(l => Node().Matches(l)).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        return string.Join(newline, lines.Where(l => Node().Match(l) is not { Success: true, Index: 0 } node || named.Contains(node.Value)));
    }

    private static int Usage1(TextWriter error)
    {
        error.Write(Usage);
        return 1;
    }

    /// <summary> The module of <c>kurz runtime-ir --object</c> (section 2): <paramref name="ir"/>, the module a build emits for <see
    /// cref="RuntimeHarness"/>, with the definition of <c>kz.main</c>, from <paramref name="start"/> to <paramref name="stop"/>, made a
    /// declaration, which the module linked to the object defines, and each function that definition calls, each helper it hands on by its
    /// address, and each function a helper of the emitter's that it reaches through such helpers calls (<see cref="IsHelper"/>), and those of
    /// <see cref="Emitter.LibraryCalls"/>, defined without <c>internal</c>, so that the other module links to it by its name, which carries the
    /// line of its declaration. Every other function and global keeps its linkage, so that the optimiser of a release build drops and inlines
    /// them inside the object as a build does, but for <c>@kz.cpu</c>, the word of the CPU's features (R18), which the test of an intrinsic's
    /// class in a program of the compiler written in Kurz loads, and <c>@kz.log.lowest</c>, the lowest level the runtime logs (U24), which the
    /// start of such a program with an actor stores: the two globals of the runtime such a program names.
    /// </summary>
    internal static string Linkable(string ir, int start, int stop, string newline)
    {
        ArgumentNullException.ThrowIfNull(ir);
        var called = Callee().Matches(ir[start..stop]).Select(m => m.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        // a function that kz.main reaches through a helper of the emitter's, the release of a list, its text or the room of an item
        // added, is one a program of the compiler written in Kurz calls itself: each helper reached is walked for what it calls
        var definitions = InternalDefinition().Matches(ir).ToDictionary(m => m.Groups["name"].Value, m => m.Index, StringComparer.Ordinal);
        called.UnionWith(definitions.Keys.Where(d => Emitter.LibraryCalls.Any(n => d.StartsWith($"\"{n}.", StringComparison.Ordinal))));
        // a helper it hands to a function of the runtime, as the wait for a child's output takes the one that tries a reader's lock (S19)
        called.UnionWith(Handed().Matches(ir[start..stop]).Select(m => m.Groups["name"].Value).Where(n => IsHelper(n) && definitions.ContainsKey(n)));
        // and the functions of a message and of a restart, which the runtime calls through a table (U4, U22), and those that fill a copy that
        // crosses, which its work list holds (U12), the function that runs a block of `on crash` and the one that copies a thrown value (U30),
        // the functions of the message of an `attempt` (U46) and of a statement of a `parallel` block, with that statement's own (Z1), and a lambda of the program, as the block is one (U29), so that no call names them: they are walked and keep their linkage;
        // and a function of the program, whose contract ends in the runtime's function where it does not hold (I2)
        var helpers = new Queue<string>(called.Where(IsHelper).Concat(definitions.Keys.Where(d => d.StartsWith("\"message.", StringComparison.Ordinal) || d.StartsWith("\"actor.restart.", StringComparison.Ordinal) || d.StartsWith("\"fill.", StringComparison.Ordinal)
            || d.StartsWith("\"actor.block.", StringComparison.Ordinal) || d.StartsWith("\"thrown.copy.", StringComparison.Ordinal) || d.StartsWith("\"attempt.", StringComparison.Ordinal)
            || d.StartsWith("\"parallel.", StringComparison.Ordinal)
            || d.StartsWith("\"f.", StringComparison.Ordinal))));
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

    /// <summary>The name of a numbered node of metadata: <c>!3</c>.</summary>
    [GeneratedRegex("![0-9]+")]
    private static partial Regex Node();

    /// <summary>The start of a line that defines a function or a global of the module's own.</summary>
    [GeneratedRegex(@"^(define internal |@(""[^""\n]+""|[\w.$]+) = (internal|private) )")]
    private static partial Regex Internal();

    /// <summary>The definition of a function with internal linkage, at the start of its line, and its name.</summary>
    [GeneratedRegex(@"^define internal (?<rest>[^@\n]*@(?<name>""[^""\n]+""|[\w.$]+)\()", RegexOptions.Multiline)]
    private static partial Regex InternalDefinition();

    /// <summary>Writes the lines of <c>--timings</c>; a write that fails is ignored, and the build keeps its exit code (section 2, assumed there).</summary>
    private static void WriteTimes(Timings timings, TextWriter output)
    {
        try
        {
            Write(output, string.Concat(timings.Lines().Select(l => l + "\n")));
        }
        catch (IOException)
        {
            // ignored: the program is built, and the times are no part of it
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> on standard output for the command; false where the output takes no bytes, a full device among the
    /// causes, with the command's own error for it written, <paramref name="stands"/> being what its help says of the work done (section 2,
    /// assumed there: an error, as a program's <c>print</c> there is <c>print-failed</c>).
    /// </summary>
    internal static bool Written(TextWriter output, TextWriter error, string text, string stands = "")
    {
        try
        {
            Write(output, text);
            return true;
        }
        catch (IOException e)
        {
            error.Write($"error: standard output takes no bytes\n  note: {e.Message}\n  help: check where standard output is sent{stands}\n");
            return false;
        }
    }

    /// <summary> Writes <paramref name="text"/> on standard output, whose refusal is an <see cref="IOException"/>, but for the system's
    /// error 9, a descriptor that is closed or open for reading alone, under which the bytes count as written, as those of a program's
    /// <c>print</c> do (section 12); .NET gives that error and those of a missing right as an <see cref="UnauthorizedAccessException"/>
    /// around the system's.
    /// </summary>
    internal static void Write(TextWriter output, string text)
    {
        try
        {
            output.Write(text);
            output.Flush();
        }
        catch (UnauthorizedAccessException e)
        {
            if (e.InnerException is not IOException { HResult: 9 } refused)
            {
                throw new IOException((e.InnerException ?? e).Message, e);
            }
        }
    }

    /// <summary>
    /// The command's standard error: a write it does not take is lost, since nothing is left to say so on, and the exit code stands, as the
    /// runtime drops the report of an error of an <c>eprint</c> whose write failed (A17).
    /// </summary>
    private sealed class Lossy(TextWriter inner) : TextWriter
    {
        public TextWriter Inner => inner;

        public override Encoding Encoding => inner.Encoding;

        public override void Write(char value) => Write(value.ToString());

        public override void Write(string? value)
        {
            try
            {
                inner.Write(value);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // lost
            }
        }
    }

    /// <summary>Whether the command's standard error is the process's own, which a terminal can stand behind, and no writer a caller gave.</summary>
    private static bool OnConsole(TextWriter error) => error is Lossy { Inner: var inner } && ReferenceEquals(inner, Console.Error);

    private const string NoRuntime = "error: no runtime for this system\n  note: the runtime has a directory for 64-bit Linux and one for 64-bit Windows\n  help: build on 64-bit Linux or Windows\n";

    private static string ClangFailed(ToolchainException e) =>
        $"error: clang did not build the program\n  note: {e.Message.Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: {(e.Killed ? "give the build more memory, or fewer processors, or a lower `--jobs` where it takes one, since it runs at most one clang for each" : "check that the clang found runs; the compiler accepted the program, so a clang that runs and fails on it is the compiler's defect")}\n";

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

        if (search.NoAnswer is { } run)
        {
            // what stopped it says nothing of its release, so the help names no other clang (issue K1048)
            var wrote = (run.Error.Length > 0 ? run.Error : run.Output).TrimEnd();
            var said = run.Note.Length > 0 ? run.Note.Trim() : $"it ended with the exit code {run.Code.ToString(CultureInfo.InvariantCulture)}";
            var text = wrote.Length == 0 ? said : $"{said} and wrote:\n{wrote}";
            return $"error: the clang found gave no answer to `--version`\n  note: found at {search.Place}\n  note: {text.ReplaceLineEndings("\n    ")}\n  help: check that `{search.Place} --version` runs\n";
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
