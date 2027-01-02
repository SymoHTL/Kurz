using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Emit;

namespace Kurz.Compiler.Build;

/// <summary> The clang of the one major release of LLVM the compiler accepts, which compiles and links
/// the emitted IR (design record, section 2). The search tries <c>clang-&lt;major&gt;</c> on the path,
/// then <c>clang</c> on the path, then on Windows <c>clang.exe</c> in <c>LLVM\bin</c> under the
/// directory the <c>ProgramFiles</c> variable names, where the LLVM installer puts it without adding it
/// to the path. The first place that holds such a file gives the clang taken, and its refusal ends the
/// search, so that of two installs the one ahead on the path wins (the record's reading).
/// Apple's clang numbers its own releases, so its answer names no LLVM release and it is refused. Each
/// name is resolved through the path's directories here and the file is run by its full path, so that
/// the places the operating system would search beside the path (on Windows the program's own directory,
/// the current directory and the system directories) play no part.
/// </summary>
public sealed partial class Clang
{
    /// <summary>
    /// The pinned major, the newest stable release of LLVM when it was pinned (design record, section
    /// 2). <c>tools/lint_ci.py</c> reads this line and holds the CI image and the Windows job to it.
    /// </summary>
    public const int PinnedMajor = 23;

    private Clang(string path, string version)
    {
        Path = path;
        Version = version;
    }

    /// <summary>Where the executable is.</summary>
    public string Path { get; }

    /// <summary>The release, as <c>clang --version</c> names it: major, minor and patch.</summary>
    public string Version { get; }

    /// <summary>The other machine this clang builds for (<see cref="Toward"/>), null for a build for the one it runs on.</summary>
    private Machine? Aim { get; init; }

    /// <summary>The files a link for <see cref="Aim"/> names beside the program.</summary>
    private IReadOnlyList<string> Beside { get; init; } = [];

    /// <summary>
    /// This clang as a build for the other machine <paramref name="machine"/> calls it (<see cref="CrossLink"/>): every call names the machine,
    /// and a link takes the <c>lld</c> of the release, no file the platform links by itself, and the files <paramref name="beside"/>.
    /// </summary>
    internal Clang Toward(Machine machine, IReadOnlyList<string> beside) => new(Path, Version) { Watch = Watch, Aim = machine, Beside = beside };

    /// <summary>
    /// The linker of this clang's release for <paramref name="machine"/>, by its full path as clang finds it, null where it finds none:
    /// <c>lld-link</c> for Windows and <c>ld.lld</c> for Linux. A clang without a linker beside it answers with the one the path holds, which can be
    /// of another release, so that the linker found is asked for its own.
    /// </summary>
    internal string? Linker(Machine machine)
    {
        var (code, output, _) = Processes.Capture(Path, [$"--target={machine.Triple}", $"-print-prog-name={LinkerName(machine)}"], null, TimeSpan.FromSeconds(30));
        var named = output.Trim();
        return code == 0 && System.IO.Path.IsPathRooted(named) && File.Exists(named) && LinksThisRelease(Ask(named)) ? named : null;
    }

    /// <summary>Whether a linker's answer to <c>--version</c> names the pinned release of LLVM, <c>LLD 23.1.8</c>, which the name of a distribution can stand in front of.</summary>
    private static bool LinksThisRelease(Processes.BoundedRun answer) =>
        answer.Code == 0 && answer.Output.Contains($"LLD {PinnedMajor}.", StringComparison.Ordinal);

    /// <summary>The name of <c>lld</c> that links for the machine.</summary>
    internal static string LinkerName(Machine machine) => machine.Target == Target.Windows ? "lld-link" : "ld.lld";

    /// <summary>Makes a shared library for Linux at <paramref name="outputPath"/> of the functions of <paramref name="ir"/>, which programs ask for as <paramref name="file"/>.</summary>
    internal void NamesOnly(string ir, string file, string outputPath) =>
        Run(["-O0", "-shared", "-nostdlib", "-fuse-ld=lld", $"-Wl,-soname,{file}", .. FromInput, StandardInput, "-o", outputPath], ir);

    /// <summary>
    /// The option that names <see cref="Aim"/>, none for a build for the machine this clang runs on, and for Arm the one that keeps an atomic an
    /// instruction: where clang finds a GCC of that machine, as on an Arm machine, it calls <c>libgcc</c>'s helpers, which no link for another machine holds.
    /// </summary>
    private string[] Aimed => Aim is not { } to ? [] : to.Arch == Arch.Arm64 ? [$"--target={to.Triple}", "-mno-outline-atomics"] : [$"--target={to.Triple}"];

    /// <summary>The versioned name the search tries first, without the extension Windows gives it.</summary>
    public static string VersionedName => $"clang-{PinnedMajor}";

    [GeneratedRegex(@"clang version (\d+)\.(\d+)\.(\d+)")]
    private static partial Regex VersionText();

    [GeneratedRegex(@"^Apple clang version ", RegexOptions.Multiline)]
    private static partial Regex AppleText();

    /// <summary>The search over the variables <c>PATH</c> and <c>ProgramFiles</c> of this process, asking each candidate itself.</summary>
    public static ClangSearch Find() =>
        Find(Environment.GetEnvironmentVariable("PATH"), Environment.GetEnvironmentVariable("ProgramFiles"), OperatingSystem.IsWindows(), Ask);

    /// <summary>
    /// The search over the path and the Program Files directory given, as those variables would name
    /// them (null for a variable that is not set), with the names and places of Windows or of the other
    /// systems; the path is split as this system splits it. <paramref name="ask"/> runs a
    /// file with <c>--version</c>. A run that did not start, did not end with 0 or passed its limit is no answer, and says
    /// nothing of the file's release (<see cref="ClangSearch.NoAnswer"/>, issue K1048).
    /// </summary>
    public static ClangSearch Find(string? path, string? programFiles, bool windows, Func<string, Processes.BoundedRun> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var looked = new List<string>();
        foreach (var (place, file) in Places(path, programFiles, windows))
        {
            looked.Add(place);
            if (file is null)
            {
                continue;
            }

            var run = ask(file);
            if (run.Code != 0)
            {
                return new ClangSearch(null, file, null, looked) { NoAnswer = run };
            }

            var version = ReadVersion(run.Output);
            return version is not null && Major(version) == PinnedMajor
                ? new ClangSearch(new Clang(file, version), file, version, looked)
                : new ClangSearch(null, file, version, looked, IsApple(run.Output));
        }

        return new ClangSearch(null, null, null, looked);
    }

    /// <summary>
    /// The LLVM release a <c>--version</c> answer names, <c>23.1.4</c>, or null where it names none, as
    /// Apple's clang does: the number in its answer is Apple's own (Apple clang 17 is built from LLVM 19).
    /// </summary>
    public static string? ReadVersion(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var match = VersionText().Match(answer);
        return match.Success && !IsApple(answer) ? $"{match.Groups[1].Value}.{match.Groups[2].Value}.{match.Groups[3].Value}" : null;
    }

    /// <summary>Whether the answer to <c>--version</c> is Apple's clang's, whose first line names it so.</summary>
    public static bool IsApple(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return AppleText().IsMatch(answer);
    }

    private static int Major(string version) => int.Parse(version.Split('.')[0], CultureInfo.InvariantCulture);

    /// <summary>
    /// Each place in the order of the search, with the file it holds or null: the versioned name in
    /// the first directory of the path that holds it, the bare name likewise, then on Windows the
    /// installer's directory. A place is named as the search looked at it, for the note of a search
    /// that found nothing.
    /// </summary>
    private static IEnumerable<(string Place, string? File)> Places(string? path, string? programFiles, bool windows)
    {
        var extension = windows ? ".exe" : string.Empty;
        var directories = (path ?? string.Empty)
            .Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .ToList();
        foreach (var name in new[] { VersionedName + extension, "clang" + extension })
        {
            var file = directories.Select(d => System.IO.Path.Combine(d, name)).FirstOrDefault(File.Exists);
            yield return ($"{name} on the path", file);
        }

        if (windows && !string.IsNullOrEmpty(programFiles))
        {
            var installed = System.IO.Path.Combine(programFiles, "LLVM", "bin", "clang.exe");
            yield return (installed, File.Exists(installed) ? installed : null);
        }
    }

    /// <summary> Compiles the IR <paramref name="ir"/>, which clang reads from its standard input (<see cref="FromInput"/>), so that the
    /// text reaches no file, and links it into the executable at <paramref name="outputPath"/>, with the C library as the platform links
    /// it, on Linux its math library <c>libm</c> with it, as Rust's standard library links it through its <c>libc</c> crate, which the
    /// calls of an unoptimised build reach (<c>fmod</c> for a <c>%</c> of a <c>double</c>), and the libraries the program's C functions
    /// come from (R16); on Windows with the linker of the same release where the installer put one beside this clang. A release build is
    /// optimised and a test build is not, as Rust's release and dev profiles; IR with line tables is built with <c>-g</c>, which on Windows
    /// has the linker write them into the PDB. The failure, with what clang wrote, where it does not exit with 0.
    /// </summary>
    public void Build(string ir, string outputPath, IReadOnlyList<string> libraries, bool release, bool lines, string? cpuFlag = null, Counts counts = Counts.None)
    {
        var arguments = Arguments(StandardInput, outputPath, libraries, release, lines, cpuFlag);
        arguments.InsertRange(arguments.IndexOf(StandardInput), [.. Counting(counts, release), .. counts == Counts.Fuzz ? Unlinked : [], .. FromInput]);
        Run(arguments, ir);
    }

    /// <summary> The first of the two calls of a build that <c>kurz build --timings</c> times apart (design record, section 2): compiles the
    /// IR <paramref name="ir"/>, read from clang's standard input, with the options <see cref="Build"/> compiles it with, into the object at
    /// <paramref name="objectPath"/>, and links nothing. With <paramref name="sections"/>, which the object of <c>kurz runtime-ir</c> is
    /// compiled with, the optimiser runs in a test build too (<see cref="Library"/>), and each function and each constant stands in a section
    /// of its own, as rustc writes them, so that a linker leaves out those a program does not reach (issue K1051), and an object for Windows
    /// holds no time, so that the same IR gives the same object, byte for byte, as it does on Linux.
    /// </summary>
    internal void Compile(string ir, string objectPath, bool release, bool lines, string? cpuFlag, bool sections = false, Counts counts = Counts.None) =>
        Run([.. sections ? [.. Library(release), .. Sections] : Optimisation(release), .. Counting(counts, release), "-c", .. FromInput, StandardInput, "-o", objectPath, .. Code(lines, cpuFlag)], ir);

    /// <summary>
    /// The options that give each function and each constant a section of its own (<see cref="Compile"/>), and the one that leaves out of an
    /// object for Windows the second it was written in, which clang puts there for Microsoft's incremental link; on Linux it changes nothing.
    /// </summary>
    internal static readonly string[] Sections = ["-ffunction-sections", "-fdata-sections", "-mno-incremental-linker-compatible"];

    /// <summary>
    /// Y26: the options of a program that counts what of it runs: clang turns LLVM's counters in the IR into the program's own and links its
    /// profile runtime, and each counter is reached through the word the runtime's continuous mode moves, so that the counts stand in a file
    /// mapped into memory from the start and outlive a program that crashes, that leaves by <c>_exit</c>, as every program does, or that is ended.
    /// The link takes the same options and reads the first alone.
    /// </summary>
    internal static readonly string[] Instrumented = ["-fprofile-instr-generate", "-mllvm", "-runtime-counter-relocation"];

    /// <summary> Y26: those options where the IR is compiled. A release build counts by an atomic add, which LLVM neither keeps in a register inside
    /// a loop nor moves out of it, so that a loop that its test's bound ended shows that it ran: clang 23 moved a plain add out of none of the loops
    /// tried, and promises nothing of it. At <c>-O0</c> no count moves, and the atomic add would cost a loop that does nothing else more than twice
    /// its time.
    /// </summary>
    private static string[] Counted(bool release) => release ? [.. Instrumented, "-fprofile-update=atomic"] : Instrumented;

    /// <summary>
    /// Y26: the options of the program of <c>kurz test --fuzz</c>, where its IR is compiled: a counter of eight bits for each edge of a function,
    /// as cargo-fuzz has rustc put them in, and none of its calls at each comparison, <c>trace-cmp</c> (<see cref="Emitter"/>, <c>Emitter.Fuzz.cs</c>).
    /// </summary>
    private static readonly string[] Fuzzed = ["-fsanitize-coverage=inline-8bit-counters"];

    /// <summary>Y26: the option that keeps those out of the link, where they would add the runtime of a sanitizer with its handlers of signals.</summary>
    private static readonly string[] Unlinked = ["-fno-sanitize-link-runtime"];

    private static string[] Counting(Counts counts, bool release) => counts switch
    {
        Counts.Coverage => Counted(release),
        Counts.Fuzz => Fuzzed,
        _ => [],
    };

    /// <summary>
    /// The second (<see cref="Compile"/>): links the objects at <paramref name="objectPaths"/>, in their order, into the executable at
    /// <paramref name="outputPath"/> as <see cref="Build"/> links, with <c>-g</c> where the IR has line tables, which on Windows has the
    /// linker write the PDB. A program compiled in parts (<see cref="IrParts"/>) is linked so too.
    /// </summary>
    internal void Link(IReadOnlyList<string> objectPaths, string outputPath, IReadOnlyList<string> libraries, bool lines, Counts counts = Counts.None) =>
        Run([.. counts == Counts.Coverage ? Instrumented : [], .. objectPaths, "-o", outputPath, .. lines ? ["-g"] : Array.Empty<string>(), .. Linked(libraries)], null);

    /// <summary>
    /// The suite's watch on the calls of a build (<see cref="Watched"/>), which <see cref="Run"/> gives the arguments of each call before
    /// it runs it; null in every build of the command.
    /// </summary>
    private Action<IReadOnlyList<string>>? Watch { get; init; }

    /// <summary>This clang, whose builds give <paramref name="watch"/> the arguments of each call of clang before it runs: the suite counts a build's calls so.</summary>
    internal Clang Watched(Action<IReadOnlyList<string>> watch) => new(Path, Version) { Watch = watch, Aim = Aim, Beside = Beside };

    /// <summary>
    /// How long one call of clang may take for IR of <paramref name="ir"/> bytes, 0 where it reads none (issue K1290): two minutes, and
    /// fifteen seconds more for each MiB, since the time of the optimiser grows with the IR. The bound ends a clang that hangs and measures no
    /// speed: two minutes alone refused a program for its size, the tests of <c>kurzdb</c> with 28 MiB, on a slow runner.
    /// </summary>
    internal static TimeSpan LimitFor(long ir) => TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(15 * (ir / (double)(1 << 20)));

    /// <summary>
    /// Runs this clang for a build with <paramref name="arguments"/>, the IR <paramref name="ir"/> on its standard input where it is
    /// given; the failure, with what clang wrote, where it does not exit with 0, or that the system killed it.
    /// </summary>
    private void Run(List<string> arguments, string? ir)
    {
        arguments = [.. Aimed, .. arguments];
        Watch?.Invoke(arguments);
        var (code, _, error) = Processes.Capture(Path, arguments, null, LimitFor(ir?.Length ?? 0), input: ir);
        if (!OperatingSystem.IsWindows() && (code == Killed || error.Contains(ChildKilled, StringComparison.Ordinal)))
        {
            throw new ToolchainException($"{Path} was killed, as the system ends a process where memory runs out") { Killed = true };
        }

        if (code != 0)
        {
            throw new ToolchainException($"{Path} exited with {code.ToString(CultureInfo.InvariantCulture)} and wrote:\n{error.TrimEnd()}");
        }
    }

    /// <summary>The exit code of a process that <c>SIGKILL</c> ended, 128 and the signal's number, as .NET gives it.</summary>
    private const int Killed = 128 + 9;

    /// <summary>What clang writes where the system killed the process it compiles in, which it starts for a call that links too.</summary>
    private const string ChildKilled = "unable to execute command: Killed";

    /// <summary>
    /// R11, R12: compiles the IR at <paramref name="irPath"/> into an object at <paramref name="objectPath"/>, for the CPU of the build, as
    /// <see cref="Builder.Build"/> assembles an <c>asm</c> of the program alone; null, or what clang wrote where it does not exit with 0.
    /// </summary>
    internal string? Assemble(string irPath, string objectPath, string? cpuFlag)
    {
        var (code, _, error) = Processes.Capture(Path, [.. Aimed, "-O0", "-c", irPath, "-o", objectPath, .. cpuFlag is null ? Array.Empty<string>() : [cpuFlag]], null, LimitFor(new FileInfo(irPath).Length));
        return code == 0 ? null : error;
    }

    /// <summary>
    /// The name that stands for clang's standard input among its files, which <see cref="Build"/> and <see cref="Generate"/> hand the IR
    /// on, as C's tools name it.
    /// </summary>
    private const string StandardInput = "-";

    /// <summary>
    /// The options before <see cref="StandardInput"/> that make clang read it as LLVM's IR in text, the language a file's extension
    /// <c>.ll</c> names, which standard input has none of; they name the language of the files after them, and the libraries a build
    /// links are named by <c>-l</c>, which is no file.
    /// </summary>
    private static readonly string[] FromInput = ["-x", "ir"];

    /// <summary>
    /// R11: writes the code a release build hands the assembler, the IR <paramref name="ir"/>, read from clang's standard input as
    /// <see cref="Build"/> reads it, optimised and turned into machine code
    /// as <see cref="Build"/> does it, in LLVM's text of machine IR as the code generator holds it once it placed the blocks
    /// (<c>-stop-after=block-placement</c>), into <paramref name="outputPath"/>, for the CPU of the build, where <see cref="Builder.Build"/>
    /// reads which calls of inline assembly the optimiser left and which the code generator copied: its tail duplication, which block
    /// placement runs too, copies a block that holds such a call into the blocks before it, as its <c>shouldTailDuplicate</c> refuses a
    /// block, of the instructions it holds, for one that cannot be duplicated, a convergent one, an <c>asm goto</c> (<c>INLINEASM_BR</c>),
    /// or before register allocation a return or a call, and an <c>INLINEASM</c> the emitter writes is none of these
    /// (<c>llvm/lib/CodeGen/TailDuplicator.cpp</c>, LLVM 23.1.4), and no pass after it copies a block (clang 23); null, or what clang wrote
    /// where it does not exit with 0.
    /// </summary>
    internal string? Generate(string ir, string outputPath, string? cpuFlag)
    {
        var (code, _, error) = Processes.Capture(Path, [.. Aimed, .. Release, "-S", "-mllvm", "-stop-after=block-placement", .. FromInput, StandardInput, "-o", outputPath, .. cpuFlag is null ? Array.Empty<string>() : [cpuFlag]], null, LimitFor(ir.Length), input: ir);
        return code == 0 ? null : error;
    }

    /// <summary>The options of a release build's optimiser and code generator (<see cref="Arguments"/>) for the machine the build is for.</summary>
    private string[] Release => ReleaseFor(Aim is { } to ? to is { Target: Target.Windows, Arch: Arch.Arm64 } : OperatingSystem.IsWindows() && Builder.HostArch == Arch.Arm64);

    /// <summary>
    /// <see cref="Release"/> for a machine: on Windows on 64-bit Arm without the alignment of loops, since LLVM 23 ends there in an error
    /// of its own on a function that holds an aligned loop, where it computes the length of the function's unwind data (issue K1053).
    /// </summary>
    internal static string[] ReleaseFor(bool windowsOnArm) =>
        ["-O2", "-mllvm", "-align-all-functions=6", .. windowsOnArm ? Array.Empty<string>() : ["-falign-loops=64"]];

    /// <summary> The arguments <see cref="Build"/> gives this clang, the one list on every target but Windows on 64-bit Arm, where a
    /// release build leaves <c>-falign-loops=64</c> out (<see cref="ReleaseFor"/>). <see cref="Build"/> puts <see cref="FromInput"/>
    /// before the IR's place, its standard input. A release build aligns every function at 64 bytes, LLVM's
    /// <c>-align-all-functions=6</c>, where LLVM aligns a function at 16 bytes unless it is tiny, as rustc leaves it: an exception
    /// to the rule that no row gets slower beyond the noise, taken for the rows it makes faster, against the 8 it makes slower. Of
    /// the sweep's 56 rows on Linux x86-64, 18 ran faster beyond their band and 8 slower: parsing doubles of 17 digits took 111.90 ms
    /// against 136.91, and of 5 digits 43.39 against 55.76, while setting and getting strings in a map took 77.35 against 71.07 and
    /// 69.96. The option goes to LLVM's code generator, which the IR is handed to: clang's <c>-falign-functions</c> is read by its front
    /// end, which IR does not pass through, and aligns nothing here. A release build aligns the head of every loop at 64 bytes as well,
    /// clang's <c>-falign-loops=64</c>, which reaches IR, where LLVM aligns a loop's head at 16 bytes on x86-64 and leaves it unaligned
    /// on 64-bit Arm: an exception to the rule that no row gets slower beyond the noise, as the alignment of functions
    /// is, taken against leaving the loops to LLVM. The Cyrillic rows of <c>ToLower</c> and <c>ToUpper</c>, whose walk's head stood at 48
    /// mod 64, ran 16.1% faster, and 42 of the 102 rows of that issue's sweep ran slower beyond the band of two copies of a build, by up
    /// to 12.2% (<c>sort-unstable-string</c>), in a larger binary. Measured with the build of the option, it alone keeps five rows
    /// slower beyond the noise of S3 in two runs of that sweep and adds 10.3% to 13.6% to the text of each of its programs. A test build
    /// keeps LLVM's alignment of both.
    /// </summary>
    internal List<string> Arguments(string irPath, string outputPath, IReadOnlyList<string> libraries, bool release, bool lines, string? cpuFlag = null)
    {
        ArgumentNullException.ThrowIfNull(libraries);
        return [.. Optimisation(release), irPath, "-o", outputPath, .. Code(lines, cpuFlag), .. Linked(libraries)];
    }

    /// <summary>
    /// The options <see cref="Build"/> gives this clang beside its input and its output, for the baseline CPU: the optimiser's, the line
    /// tables' and the link's, which <c>kurz runtime-ir</c> writes for a compiler that hands clang IR of its own.
    /// </summary>
    internal List<string> Options(IReadOnlyList<string> libraries, bool release, bool lines) =>
        [.. Aimed, .. Optimisation(release), .. Code(lines, null), .. Linked(libraries)];

    /// <summary>The options of the optimiser and the code generator of <see cref="Arguments"/>: <see cref="Release"/>'s, or <c>-O0</c>.</summary>
    private string[] Optimisation(bool release) => release ? Release : ["-O0"];

    /// <summary> The options of the optimiser and the code generator for the object of <c>kurz runtime-ir</c>, the runtime and the standard
    /// library: <see cref="Release"/>'s, and in a test build <c>-O2</c>, where the program itself is compiled at <c>-O0</c> (design record,
    /// section 2), as Rust's dev profile links an optimised <c>std</c>.
    /// </summary>
    private string[] Library(bool release) => release ? Release : ["-O2"];

    /// <summary>The options of <see cref="Arguments"/> after the output that compile the IR: the CPU and the line tables.</summary>
    private static List<string> Code(bool lines, string? cpuFlag)
    {
        var arguments = new List<string>();
        if (cpuFlag is not null)
        {
            arguments.Add(cpuFlag); // section 2: the CPU the build names, as rustc passes `-C target-cpu`
        }

        if (lines)
        {
            arguments.Add("-g");
        }

        return arguments;
    }

    /// <summary>
    /// The option that keeps the table of the thread's storage in a program for Windows. The C library brings the table with <c>_tls_index</c>, which
    /// code that reaches a thread's variable by its distance alone (<c>thread_local(localexec)</c>) does not name, and without the table Windows
    /// gives no thread its storage: the program ends at its first read.
    /// </summary>
    internal const string ThreadTable = "-Wl,/include:_tls_used";

    /// <summary>
    /// The options of <see cref="Arguments"/> that link: the linker of this clang's release and the thread's table on Windows, and the libraries; for another
    /// machine that linker, what tells it the start (<see cref="CrossLink"/>), whose IR holds the thread's table, and the files beside the program, whose
    /// IR or whose files name every function that <paramref name="libraries"/> has.
    /// </summary>
    private List<string> Linked(IReadOnlyList<string> libraries)
    {
        if (Aim is { } to)
        {
            return
            [
                "-fuse-ld=lld", "-nostdlib",
                .. to.Target == Target.Windows ? [$"-Wl,/entry:{CrossLink.WindowsEntry}", "-Wl,/subsystem:console"] : Array.Empty<string>(),
                .. Beside.Count > 0 ? ["-x", "none", .. Beside] : Array.Empty<string>(),
            ];
        }

        var arguments = new List<string>();
        if (OperatingSystem.IsWindows() && File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path) ?? string.Empty, "lld-link.exe")))
        {
            arguments.Add("-fuse-ld=lld");
        }

        if (OperatingSystem.IsWindows())
        {
            arguments.Add(ThreadTable);
        }
        arguments.AddRange(libraries.Select(l => "-l" + l));
        if (OperatingSystem.IsLinux())
        {
            arguments.Add("-lm");
        }

        return arguments;
    }

    /// <summary>The option that names the CPU to clang, as rustc's <c>-C target-cpu</c> reaches LLVM: <c>-march</c> on x86-64, <c>-mcpu</c> on Arm.</summary>
    public static string CpuFlag(string name, bool x86) => (x86 ? "-march=" : "-mcpu=") + name;

    [GeneratedRegex(@"^Target: (\S+)", RegexOptions.Multiline)]
    private static partial Regex TargetText();

    [GeneratedRegex(@"""-target-(cpu|feature)"" ""([^""]*)""")]
    private static partial Regex DriverText();

    [GeneratedRegex(@"^#define (\w+) ", RegexOptions.Multiline)]
    private static partial Regex MacroText();

    [GeneratedRegex(@"^#define __ARM_\w* .*$", RegexOptions.Multiline)]
    private static partial Regex ArmText();

    /// <summary>
    /// The CPU clang knows by <paramref name="name"/>, <c>native</c> among them, as a build that names it compiles for (design record,
    /// section 2): the classes of intrinsics it has, from the macros clang defines for it (R18), and the features clang's driver passes
    /// for it, which a function compiled for more sets carries in front of theirs. Null where clang knows no CPU of that name for the
    /// machine's architecture, with the target clang builds for in <paramref name="target"/>; a <see cref="ToolchainException"/> where
    /// clang fails otherwise.
    /// </summary>
    public Cpu? DescribeCpu(string name, bool x86, out string target) => DescribeCpu(name, x86, null, out target);

    /// <summary>
    /// <see cref="DescribeCpu(string, bool, out string)"/> for the target <paramref name="triple"/> names, the machine's where it is null:
    /// on a 64-bit Arm machine clang's driver refuses a CPU it does not know already in the run that shows its target, where on x86-64
    /// the run of the macros refuses it.
    /// </summary>
    internal Cpu? DescribeCpu(string name, bool x86, string? triple, out string target)
    {
        var work = Directory.CreateTempSubdirectory("kurz-cpu-");
        try
        {
            var empty = System.IO.Path.Combine(work.FullName, "cpu.c");
            File.WriteAllText(empty, string.Empty);
            string[] flags = triple is null ? [CpuFlag(name, x86)] : [$"--target={triple}", CpuFlag(name, x86)];
            var (driverCode, _, driver) = Processes.Capture(Path, [.. flags, "-###", "-c", empty], work.FullName, TimeSpan.FromSeconds(30));
            target = TargetText().Match(driver) is { Success: true } t ? t.Groups[1].Value : "the default target";
            if (driverCode != 0 && driver.Contains($"unsupported argument '{name}' to option '-mcpu='", StringComparison.Ordinal))
            {
                return null;
            }

            if (driverCode != 0)
            {
                throw new ToolchainException($"{Path} exited with {driverCode.ToString(CultureInfo.InvariantCulture)} and wrote:\n{driver.TrimEnd()}");
            }

            var (code, macros, error) = Processes.Capture(Path, [.. flags, "-E", "-dM", empty], work.FullName, TimeSpan.FromSeconds(30));
            if (code != 0 && error.Contains("unknown target CPU", StringComparison.Ordinal))
            {
                return null;
            }

            if (code != 0)
            {
                throw new ToolchainException($"{Path} exited with {code.ToString(CultureInfo.InvariantCulture)} and wrote:\n{error.TrimEnd()}");
            }

            var defined = MacroText().Matches(macros).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            var classes = Semantics.Intrinsics.Classes.Values
                .Where(c => c.IsX86 == x86 && (c.Base is null || (c.Macro is not null && defined.Contains(c.Macro))))
                .Select(c => c.Name)
                .ToList();
            var features = DriverText().Matches(driver).Where(m => m.Groups[1].Value == "feature").Select(m => m.Groups[2].Value).ToList();

            // the sets beyond the target's baseline, which the start check reads (section 2): x86-64's by the macros that name a
            // set, a 64-bit Arm CPU's by the lines of its `__ARM_` macros, their values among them
            string[] baselineFlags = [.. flags.SkipLast(1), .. x86 ? [CpuFlag("x86-64", x86: true)] : Array.Empty<string>()];
            var (baselineCode, baseline, baselineError) = Processes.Capture(Path, [.. baselineFlags, "-E", "-dM", empty], work.FullName, TimeSpan.FromSeconds(30));
            if (baselineCode != 0)
            {
                throw new ToolchainException($"{Path} exited with {baselineCode.ToString(CultureInfo.InvariantCulture)} and wrote:\n{baselineError.TrimEnd()}");
            }

            var sets = x86
                ? defined.Where(CpuSets.NamesASet).Except(MacroText().Matches(baseline).Select(m => m.Groups[1].Value), StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList()
                : ArmText().Matches(macros).Select(m => m.Value.TrimEnd()).Except(ArmText().Matches(baseline).Select(m => m.Value.TrimEnd()), StringComparer.Ordinal).ToList();
            return new Cpu(name, classes, features, x86) { Sets = sets };
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    /// <summary>Runs the file with <c>--version</c>, for at most 30 s.</summary>
    private static Processes.BoundedRun Ask(string file) => Processes.Bounded(file, ["--version"], null, TimeSpan.FromSeconds(30));
}

/// <summary>
/// What the search found: <see cref="Found"/>, the clang of the pinned major; or at <see cref="Place"/>
/// a file it refused, with the release it named (<see cref="Version"/>), or none where it named none,
/// <see cref="Apple"/> where the file is Apple's clang; or no file at any place. <see cref="Looked"/>
/// names the places tried, in order.
/// </summary>
public sealed record ClangSearch(Clang? Found, string? Place, string? Version, IReadOnlyList<string> Looked, bool Apple = false)
{
    /// <summary>
    /// The run of the file at <see cref="Place"/> with <c>--version</c> where it gave no answer: it did not start, did not end within
    /// its limit or with 0, or left a process that held its output. Null where the file answered, whatever it named.
    /// </summary>
    public Processes.BoundedRun? NoAnswer { get; init; }
}

/// <summary>A failure of clang on a build, saying what clang wrote: the program reached it accepted, so the failure is the toolchain's or the compiler's, never the program's.</summary>
public sealed class ToolchainException(string message) : Exception(message)
{
    /// <summary>Whether the system killed clang, as Linux does where memory runs out.</summary>
    internal bool Killed { get; init; }
}
