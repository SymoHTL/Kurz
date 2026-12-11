using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Emit;

namespace Kurz.Compiler.Build;

/// <summary>
/// The clang of the one major release of LLVM the compiler accepts, which compiles and links the
/// emitted IR (design record, section 2). The search tries <c>clang-&lt;major&gt;</c> on the path, then
/// <c>clang</c> on the path, then on Windows <c>clang.exe</c> in <c>LLVM\bin</c> under the directory the
/// <c>ProgramFiles</c> variable names, where the LLVM installer puts it without adding it to the path.
/// The first place that holds such a file gives the clang taken, and its refusal ends the search, so
/// that of two installs the one ahead on the path wins (the record's reading of round 20). Apple's
/// clang numbers its own releases, so its answer names no LLVM release and it is refused (the owner,
/// 2026-10-23). Each name is
/// resolved through the path's directories here and the file is run by its full path, so that the
/// places the operating system would search beside the path (on Windows the program's own directory,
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
    /// file with <c>--version</c> and gives what it wrote on standard output, or null where it did not
    /// start or did not exit with 0.
    /// </summary>
    public static ClangSearch Find(string? path, string? programFiles, bool windows, Func<string, string?> ask)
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

            var answer = ask(file);
            var version = answer is null ? null : ReadVersion(answer);
            return version is not null && Major(version) == PinnedMajor
                ? new ClangSearch(new Clang(file, version), file, version, looked)
                : new ClangSearch(null, file, version, looked, answer is not null && IsApple(answer));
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

    /// <summary>
    /// Compiles the IR <paramref name="ir"/>, which clang reads from its standard input (<see cref="FromInput"/>), so that the text reaches
    /// no file, and links it into the executable at <paramref name="outputPath"/>, with the
    /// C library as the platform links it, on Linux its math library <c>libm</c> with it, as Rust's standard library links it through
    /// its <c>libc</c> crate, which the calls of an unoptimised build reach (<c>fmod</c> for a <c>%</c> of a <c>double</c>), and the
    /// libraries the program's C functions come from (R16); on Windows with the linker of the same release where the installer put
    /// one beside this clang. A release build is optimised and a test build is not, as Rust's release and dev profiles (the owner,
    /// 2026-10-29, "As Rust's dev profile, -O0"); IR with line tables is built with <c>-g</c>, which on Windows has the linker write
    /// them into the PDB. The failure, with what clang wrote, where it
    /// does not exit with 0.
    /// </summary>
    public void Build(string ir, string outputPath, IReadOnlyList<string> libraries, bool release, bool lines, string? cpuFlag = null)
    {
        var arguments = Arguments(StandardInput, outputPath, libraries, release, lines, cpuFlag);
        arguments.InsertRange(arguments.IndexOf(StandardInput), FromInput);
        Run(arguments, ir);
    }

    /// <summary>
    /// The first of the two calls of a build that <c>kurz build --timings</c> times apart (design record, section 2, the owner, 2026-12-11,
    /// issue 760, comment 7624032298, Q2, "Split only under --timings"): compiles the IR <paramref name="ir"/>, read from clang's standard
    /// input, with the options <see cref="Build"/> compiles it with, into the object at <paramref name="objectPath"/>, and links nothing.
    /// </summary>
    internal void Compile(string ir, string objectPath, bool release, bool lines, string? cpuFlag) =>
        Run([.. Optimisation(release), "-c", .. FromInput, StandardInput, "-o", objectPath, .. Code(lines, cpuFlag)], ir);

    /// <summary>
    /// The second (<see cref="Compile"/>): links the object at <paramref name="objectPath"/> into the executable at
    /// <paramref name="outputPath"/> as <see cref="Build"/> links, with <c>-g</c> where the IR has line tables, which on Windows has the
    /// linker write the PDB.
    /// </summary>
    internal void Link(string objectPath, string outputPath, IReadOnlyList<string> libraries, bool lines) =>
        Run([objectPath, "-o", outputPath, .. lines ? ["-g"] : Array.Empty<string>(), .. Linked(libraries)], null);

    /// <summary>
    /// The suite's watch on the calls of a build (<see cref="Watched"/>), which <see cref="Run"/> gives the arguments of each call before
    /// it runs it; null in every build of the command.
    /// </summary>
    private Action<IReadOnlyList<string>>? Watch { get; init; }

    /// <summary>This clang, whose builds give <paramref name="watch"/> the arguments of each call of clang before it runs: the suite counts a build's calls so.</summary>
    internal Clang Watched(Action<IReadOnlyList<string>> watch) => new(Path, Version) { Watch = watch };

    /// <summary>
    /// Runs this clang for a build with <paramref name="arguments"/>, the IR <paramref name="ir"/> on its standard input where it is
    /// given; the failure, with what clang wrote, where it does not exit with 0.
    /// </summary>
    private void Run(List<string> arguments, string? ir)
    {
        Watch?.Invoke(arguments);
        var (code, _, error) = Processes.Capture(Path, arguments, null, TimeSpan.FromMinutes(2), input: ir);
        if (code != 0)
        {
            throw new ToolchainException($"{Path} exited with {code.ToString(CultureInfo.InvariantCulture)} and wrote:\n{error.TrimEnd()}");
        }
    }

    /// <summary>
    /// R11, R12: compiles the IR at <paramref name="irPath"/> into an object at <paramref name="objectPath"/>, for the CPU of the build, as
    /// <see cref="Builder.Build"/> assembles an <c>asm</c> of the program alone; null, or what clang wrote where it does not exit with 0.
    /// </summary>
    internal string? Assemble(string irPath, string objectPath, string? cpuFlag)
    {
        var (code, _, error) = Processes.Capture(Path, ["-O0", "-c", irPath, "-o", objectPath, .. cpuFlag is null ? Array.Empty<string>() : [cpuFlag]], null, TimeSpan.FromMinutes(2));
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
        var (code, _, error) = Processes.Capture(Path, [.. Release, "-S", "-mllvm", "-stop-after=block-placement", .. FromInput, StandardInput, "-o", outputPath, .. cpuFlag is null ? Array.Empty<string>() : [cpuFlag]], null, TimeSpan.FromMinutes(2), input: ir);
        return code == 0 ? null : error;
    }

    /// <summary>The options of a release build's optimiser and code generator (<see cref="Arguments"/>).</summary>
    private static readonly string[] Release = ["-O2", "-mllvm", "-align-all-functions=6", "-falign-loops=64"];

    /// <summary>
    /// The arguments <see cref="Build"/> gives this clang, the one list on every target, where it puts <see cref="FromInput"/> before the
    /// IR's place, its standard input. A release build aligns every function at
    /// 64 bytes, LLVM's <c>-align-all-functions=6</c>, where LLVM aligns a function at 16 bytes unless it is tiny, as rustc leaves
    /// it: the owner's choice of 2026-11-02 (issue 156, comment 6580739215), an exception to "no row slower beyond noise" taken
    /// for the rows it makes faster, against the 8 it makes slower. Of the sweep's 56 rows on Linux x86-64, 18 ran faster beyond
    /// their band and 8 slower: parsing doubles of 17 digits took 111.90 ms against 136.91, and of 5 digits 43.39 against 55.76,
    /// while setting and getting strings in a map took 77.35 against 71.07 and 69.96. The option goes to LLVM's code generator,
    /// which the IR is handed to: clang's <c>-falign-functions</c> is read by its front end, which IR does not pass through, and
    /// aligns nothing here. A release build aligns the head of every loop at 64 bytes as well, clang's <c>-falign-loops=64</c>, which
    /// reaches IR, where LLVM aligns a loop's head at 16 bytes on x86-64 and leaves it unaligned on 64-bit Arm: the owner's choice of
    /// 2026-11-20 (issue 157, comment 7051500158, S2), an exception to "no row slower beyond noise" as the alignment of functions is,
    /// taken against leaving the loops to LLVM. The Cyrillic rows of <c>ToLower</c> and <c>ToUpper</c>, whose walk's head stood at 48
    /// mod 64, ran 16.1% faster, and 42 of the 102 rows of that issue's sweep ran slower beyond the band of two copies of a build, by
    /// up to 12.2% (<c>sort-unstable-string</c>), in a larger binary. Measured with the build of the option, it alone keeps five
    /// rows slower beyond the noise of S3 in two runs of that sweep and adds 10.3% to 13.6% to the text of each of its programs.
    /// A test build keeps LLVM's alignment of both.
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
        [.. Optimisation(release), .. Code(lines, null), .. Linked(libraries)];

    /// <summary>The options of the optimiser and the code generator of <see cref="Arguments"/>: <see cref="Release"/>'s, or <c>-O0</c>.</summary>
    private static string[] Optimisation(bool release) => release ? Release : ["-O0"];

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

    /// <summary>The options of <see cref="Arguments"/> that link: the linker of this clang's release on Windows, and the libraries.</summary>
    private List<string> Linked(IReadOnlyList<string> libraries)
    {
        var arguments = new List<string>();
        if (OperatingSystem.IsWindows() && File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path) ?? string.Empty, "lld-link.exe")))
        {
            arguments.Add("-fuse-ld=lld");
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
            var classes = !x86 ? [] : Semantics.Intrinsics.Classes.Values
                .Where(c => c.IsX86 && (c.Base is null || (c.Macro is not null && defined.Contains(c.Macro))))
                .Select(c => c.Name)
                .ToList();
            var features = DriverText().Matches(driver).Where(m => m.Groups[1].Value == "feature").Select(m => m.Groups[2].Value).ToList();

            // the sets beyond the target's baseline, which the start check reads (section 2, the owner, 2026-11-02): x86-64's by the
            // macros that name a set, a 64-bit Arm CPU's by the lines of its `__ARM_` macros, their values among them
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

    /// <summary>Runs the file with <c>--version</c>; what it wrote, or null where it did not start or did not exit with 0.</summary>
    private static string? Ask(string file)
    {
        var (code, output, _) = Processes.Capture(file, ["--version"], null, TimeSpan.FromSeconds(30));
        return code == 0 ? output : null;
    }
}

/// <summary>
/// What the search found: <see cref="Found"/>, the clang of the pinned major; or at <see cref="Place"/>
/// a file it refused, with the release it named (<see cref="Version"/>), or none where it named none,
/// <see cref="Apple"/> where the file is Apple's clang; or no file at any place. <see cref="Looked"/>
/// names the places tried, in order.
/// </summary>
public sealed record ClangSearch(Clang? Found, string? Place, string? Version, IReadOnlyList<string> Looked, bool Apple = false);

/// <summary>A failure of clang on a build, saying what clang wrote: the program reached it accepted, so the failure is the toolchain's or the compiler's, never the program's.</summary>
public sealed class ToolchainException(string message) : Exception(message);
