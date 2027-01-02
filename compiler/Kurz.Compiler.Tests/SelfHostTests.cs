using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Corpus;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;
using Xunit.Abstractions;

namespace Kurz.Compiler.Tests;

/// <summary> Stage 1, the compiler written in Kurz (<c>compiler/kz/</c>; compiler/README.md, "The compiler written in Kurz"), built once with this compiler as a test build, and
/// the IR of the runtime and of <c>std/</c> that <c>kurz runtime-ir --object</c> writes for a test build and for a release build, each with its object, compiled once, which stage
/// 1 links its own module to. A machine without the clang of the pinned major fails every test that needs it with the command's lines on the search (<see cref="Toolchain"/>).
/// </summary>
public sealed class Stage1 : IDisposable
{
    /// <summary>Held while a stage 1 is built, so that the classes that take one, which run beside one another, need the memory of one build at a time.</summary>
    private static readonly Lock Building = new();

    public Stage1()
    {
        Toolchain = new Toolchain();
        lock (Building)
        {
            Executable = Built();
            TestIr = RuntimeIr(release: false);
            ReleaseIr = RuntimeIr(release: true);
        }
    }

    private string Built()
    {
        var compilation = Builder.Compile(Source(), [], Toolchain.Runtime, testBuild: true);
        if (compilation.Program is not { } program)
        {
            throw new InvalidOperationException($"the compiler refuses stage 1: {string.Join("; ", compilation.Diagnostics.Sorted)}");
        }

        return Toolchain.Build(program, "stage1");
    }

    /// <summary>The folder of stage 1's source, whose files are one program (F10), relative to the repository's root.</summary>
    internal const string SourcePath = "compiler/kz";

    /// <summary>The whole path of that folder, as the tests name it on stage 1's own command line: its <c>project.kz</c> names the folders of the library and the runtime, which stage 1 takes in (S43).</summary>
    internal static string Folder => Path.Combine(CorpusTests.Root, "compiler", "kz");

    /// <summary>The files of stage 1's source by their whole paths, every one but <c>project.kz</c>, which holds no code.</summary>
    internal static IReadOnlyList<string> Files() => [.. new ProgramPath(Folder, true).Files().Skip(1)];

    internal static SourceText Source()
    {
        using var error = new StringWriter();
        return new ProgramPath(Folder, true) { Shown = SourcePath }.Read(error) ?? throw new InvalidOperationException(error.ToString());
    }

    public Toolchain Toolchain { get; }

    /// <summary>The executable of stage 1.</summary>
    public string Executable { get; } = "";

    /// <summary>The file <c>kurz runtime-ir --object</c> wrote for a test build, which names <see cref="TestObject"/>.</summary>
    public string TestIr { get; } = "";

    /// <summary>The file <c>kurz runtime-ir --release --object</c> wrote, which names <see cref="ReleaseObject"/>.</summary>
    public string ReleaseIr { get; } = "";

    /// <summary>The object of the runtime of a test build, which the toolchain's place holds and which goes with it.</summary>
    public string TestObject => Object(release: false);

    /// <summary>The object of the runtime of a release build.</summary>
    public string ReleaseObject => Object(release: true);

    private string Object(bool release) =>
        Path.Combine(Toolchain.Directory, (release ? "runtime-release" : "runtime-test") + (OperatingSystem.IsWindows() ? ".obj" : ".o"));

    /// <summary>
    /// The text of the runtime of a build and its object, which the second form of <c>kurz runtime-ir</c> writes once for each build kind, so
    /// that stage 1 builds every case by linking its own module to that object.
    /// </summary>
    private string RuntimeIr(bool release)
    {
        var file = Path.Combine(Toolchain.Directory, release ? "runtime-release.ll" : "runtime-test.ll");
        using var error = new StringWriter();
        string[] build = release ? ["--release"] : [];
        string[] arguments = ["runtime-ir", .. build, "-o", file, "--object", Object(release)];
        return Command.Run(arguments, TextWriter.Null, error) == 0 ? file : throw new InvalidOperationException(error.ToString());
    }

    public void Dispose() => Toolchain.Dispose();
}

/// <summary> The gate of stage 1: every corpus case goes through stage 1's <c>check</c> and through this compiler's front end and checker.
/// Where stage 1 reads a case, its verdict, an error's id and line or a program that builds, equals this compiler's and the header's; every
/// case of an error is held so, and then, in the order of their paths, as many cases of a run as <see cref="Budget"/> lets stage 1 build and
/// run, each in the build its header names held to its header's output, exit code and error line, which <see cref="RunTests"/> holds this
/// compiler's program to in the same suite, and in the other build held to this compiler's program of that build, built from the same file,
/// their output, exit code and error line equal (<see cref="BothBuilds"/>). The count of the cases stage 1 reads has one floor, held on
/// every system, which only rises; the constructs it does not read go to the test's log by name, with their counts.
/// </summary>
public sealed partial class SelfHostTests(Stage1 stage1, ITestOutputHelper output) : IClassFixture<Stage1>
{
    /// <summary>
    /// the floor of the cases stage 1 reads, one held on every system, where <c>RunFloor</c> is <see cref="RunTests"/>' per system: the
    /// count measured in the image the <c>gates</c> job runs in, which the jobs <c>compiler-arm</c> and <c>compiler-windows</c> hold on
    /// 64-bit Arm and on Windows too, since every system checks the corpus out with LF line ends (<c>.gitattributes</c>, <c>eol=lf</c>) and
    /// stage 1's check of a case reads no machine (assumed) but for the intrinsics (<see cref="FloorHere"/>).
    /// </summary>
    private static readonly int Floor = 3024;

    /// <summary>
    /// R18: the floor on this machine, on 64-bit Arm one less: one case calls an intrinsic of x86-64's baseline outside a test, to which both
    /// compilers say <c>not supported</c> there.
    /// </summary>
    private static readonly int FloorHere = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? Floor - 1 : Floor;

    /// <summary>
    /// Whether a program of the case is built and run on this machine, for every test that takes its cases from the corpus: not where the
    /// case names another system (chapter 0) or calls Linux's C library on Windows, and not on 64-bit Arm where it holds an <c>asm</c>. R11:
    /// neither compiler builds one in a <c>raw</c> block there, though both check it; R12: each builds a <c>naked</c> function there, and
    /// those of the corpus hold x86-64's instructions.
    /// </summary>
    private static bool RunsHere(string relativePath, CaseHeader header) =>
        !RunTests.NotRun(header) && !RunTests.NotBuiltHere(relativePath)
        && !(RuntimeInformation.ProcessArchitecture == Architecture.Arm64 && File.ReadAllText(Path.Combine(CorpusDirectory, relativePath)).Contains("asm(", StringComparison.Ordinal));

    /// <summary>
    /// the time the cases of a run get in both builds, in seconds, measured from the first one's build (assumed: its value). Every
    /// case of an error is held whatever the time; the first case of a run is built and run whatever the clock says, in the build its
    /// header names and in the other build, so that no branch of the run is ever left untried, and each further one starts only while
    /// the time is not spent (<see cref="BothBuilds"/>). The cases run on as many threads as the machine has processors, as the compare of the
    /// stages does: one after another they met the budget with 13 of the 520 cases of the other build run (issue K934).
    /// </summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(60);

    /// <summary> Section 2 (issue 31): how many times as long as the writing of the runtime by stage 1 in the same run the compare of <c>stage2 ir</c> with <c>stage1 ir</c>
    /// may take, from the build of stage 2 to the last case, every case compared whatever the clock says. A runner that is slow is slow for both, so that the number holds
    /// the compiler and not the machine. On x86-64 Linux it is 4 (in place of 75 s, which two runs of pull request K1396 passed by on a slow runner alone): nine runs of the
    /// job <c>suite (stages)</c> took 2.6 to 3.0 times, and run 53106471522, whose compiler read a program more than once, 5.3. On Windows and on Arm it is 6: five runs of
    /// <c>windows (stages)</c> gave 3.8 to 4.6, and the compiler of that run 7.8 (run 53106471511) and 9.9 on Arm (run 53106471509); a run that passes on Arm prints no time.
    /// The compare runs while no other test does (<see cref="SelfHostTestsAlone"/>, issue K933), and stage 1 writes its IRs and its runtime before the clock starts (issue
    /// K1232), so that the clock holds stage 2 alone. Both times are the compiler's own, so what shows is work done more often over the compiler's source than over the
    /// runtime, and a stage 2 slower than stage 1, which is the same code; a compiler that gets slower in everything raises both, and passes: the gate <c>compiler-speed</c>
    /// holds that one (issue K1427).
    /// </summary>
    internal static int CompareTimes(bool linux, Architecture machine) => linux && machine == Architecture.X64 ? 4 : 6;

    /// <summary>The time the compare gets where stage 1 wrote its runtime in <paramref name="runtime"/> (<see cref="CompareTimes"/>).</summary>
    internal static TimeSpan CompareBudget(TimeSpan runtime, bool linux, Architecture machine) => runtime * CompareTimes(linux, machine);

    /// <summary>How many paths one <c>stage1 check</c> gets, so that its command line stays short on every system.</summary>
    private const int Chunk = 100;

    private static readonly TimeSpan CheckLimit = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan BuildLimit = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Section 2 (issue 31): the limit of <c>kurz test</c> on stage 1's own tests, which builds stage 1 with them and runs each in a process
    /// of its own, so that its time grows with every test block: it met 2 minutes in run 51806346536 of <c>compiler-windows</c>, beside the
    /// suite's other tests. The limit ends a hang and measures no speed.
    /// </summary>
    private static readonly TimeSpan OwnTestsLimit = TimeSpan.FromMinutes(10);

    private static string CorpusDirectory => Path.Combine(CorpusTests.Root, "corpus");

    /// <summary>the form of a line for a construct a compiler does not read, stage 1's and this compiler's alike.</summary>
    internal const string NotSupportedForm = "^(?<file>[^:\n]+):(?<line>[1-9][0-9]*): not supported: (?<text>[^\n]+)$";

    /// <summary>The form of a line of an error of stage 1, this compiler's <c>file:line: id: message</c>.</summary>
    private const string ErrorForm = "^(?<file>[^:\n]+):(?<line>[1-9][0-9]*): (?<id>[a-z][a-z0-9-]*): (?<text>[^\n]+)$";

    /// <summary>What a help line begins with, the line under an error that says what to do about it (N2, N9, T39).</summary>
    private const string HelpForm = "  help: ";

    /// <summary>The form of a line of a lint of stage 1 (H5), whose <c>file:line: warning: id: message</c> <see cref="ErrorForm"/> would read as an error.</summary>
    private const string LintForm = "^(?<file>[^:\n]+):[1-9][0-9]*: warning: [a-z][a-z0-9-]*: [^\n]+$";

    /// <summary>
    /// What stage 1's <c>check</c> says of a case: its first error's id and line, the first construct it does not read where it has no error, or
    /// neither, everything it says by its lines (E1, as <see cref="CSharpVerdict"/> writes them), and the lines of its lints.
    /// </summary>
    private sealed record Checked(string? Id, int Line, string? Construct)
    {
        public IReadOnlyList<string> Said { get; init; } = [];
        public IReadOnlyList<string> Lints { get; init; } = [];
    }

    [Fact]
    public void Every_case_stage_1_reads_gets_the_verdict_of_this_compiler_and_of_its_header()
    {
        var cases = CorpusTests.CaseFiles();
        var headers = cases.ToDictionary(c => c, c => CorpusTests.ReadCase(c).Header, StringComparer.Ordinal);
        var asTests = cases.Where(c => headers[c].Tests).ToList(); // Y2: run as tests (Stage_1_runs_the_cases_of_the_command_test_as_their_headers_say)
        var failures = new List<string?>();
        var verdicts = Check(cases.Where(c => !headers[c].Tests).ToList(), failures);
        var handled = verdicts.Where(v => v.Value.Construct is null).Select(v => v.Key).Order(StringComparer.Ordinal).ToList();
        foreach (var relativePath in handled)
        {
            var (own, theirs) = (Of(verdicts[relativePath]), CSharpVerdict(relativePath));
            if (OtherWords.ContainsKey(relativePath))
            {
                failures.Add(own.SequenceEqual(theirs) ? $"{relativePath}: both compilers say the same words, so it stands in `OtherWords` for nothing" : null);
                (own, theirs) = (Places(own), Places(theirs));
            }

            failures.Add(Mismatch(relativePath, "this compiler", own, theirs));
            failures.Add(Mismatch(relativePath, "the header", Places([own[0]]), HeaderVerdict(headers[relativePath]))); // which names no lint
        }

        failures.AddRange(OtherWords.Keys.Except(handled, StringComparer.Ordinal).Select(c => $"{c}: stands in `OtherWords` and is no case stage 1 reads"));

        var runs = handled.Where(c => verdicts[c].Id is null && headers[c].Expectation != Expectation.Error && RunsHere(c, headers[c])).ToList();
        // a case that expects a stack-overflow keeps the build its header names alone, since a release build need not keep its recursion
        // as calls (reference/12-errors.md, the row of `stack-overflow`), and both compilers' programs of it can run to the limit of a run (assumed)
        var others = runs.Where(c => headers[c].ErrorId != "stack-overflow").ToList();
        bool Release(string c) => headers[c].Build == BuildKind.Release;
        void Failed(string? difference)
        {
            lock (failures)
            {
                failures.Add(difference);
            }
        }

        var clock = Stopwatch.StartNew();
        var (ran, other) = BothBuilds(runs, others, Budget, () => clock.Elapsed,
            c =>
            {
                var own = Run(c, headers[c], Release(c));
                Failed(Mismatch(c, "the header", Cuts(own), RunVerdict(c, headers[c])));
                // O6, U40, U63: the lines under the error line of a thrown value, a bound of zero or less or a loop of waits, which no
                // header names, held whole to this compiler's program of the same build, for every such case, whether the other build of it
                // runs within the budget or not
                if (TextAt(own) >= 0)
                {
                    Failed(Mismatch($"{c}, the text under its error line", "this compiler", own, ThisCompilersRun(c, headers[c], Release(c))));
                }
            },
            c => Failed(Mismatch($"{c}, a {(Release(c) ? "test" : "release")} build", "this compiler", Run(c, headers[c], !Release(c)),
                ThisCompilersRun(c, headers[c], !Release(c)))), Environment.ProcessorCount);
        clock.Stop();

        var unread = verdicts.Values.Where(v => v.Construct is not null).GroupBy(v => v.Construct!, StringComparer.Ordinal)
            .Select(g => (Construct: g.Key, Count: g.Count())).OrderByDescending(g => g.Count).ThenBy(g => g.Construct, StringComparer.Ordinal).ToList();
        output.WriteLine($"{cases.Count} corpus cases, {asTests.Count} of them run as tests, by a test of their own; stage 1 reads {handled.Count}, "
            + $"{handled.Count - runs.Count} of them held by their check alone, and says not supported to {verdicts.Count - handled.Count}; "
            + $"{ran} of the {runs.Count} cases of a run it reads built and run in the build their header names, and {other} of the {others.Count} of them "
            + $"that expect no stack-overflow in the other build too, held to this compiler's program of that build, in {clock.Elapsed.TotalSeconds:F1} s, "
            + $"each case after the first started within a budget of {Budget.TotalSeconds:F0} s");
        output.WriteLine("the constructs stage 1 does not read, by the count of the cases that stop at them:");
        foreach (var (construct, count) in unread)
        {
            output.WriteLine($"{count,6}  {construct}");
        }

        var found = failures.OfType<string>().ToList();
        Assert.True(found.Count == 0, $"{found.Count} verdicts of stage 1 differ:\n{string.Join("\n", found.Take(30))}");
        if (BelowFloor(handled.Count, FloorHere, cases.Count) is { } low)
        {
            Assert.Fail(low);
        }

        Assert.True(ran >= 1 && other >= 1, $"of the {runs.Count} cases of a run that stage 1 reads, {ran} were built and run in the build their "
            + $"header names and {other} in the other build: a build no case ran in is untried");
    }

    /// <summary>
    /// The folders whose cases <see cref="A_case_of_an_actor_stage_1_builds_for_release_runs_as_its_header_says_on_four_worker_threads"/>
    /// builds: those of the actors and of the blocks of <c>parallel</c>, whose code runs on worker threads.
    /// </summary>
    private static readonly string[] ReleasedFolders = ["actors/", "parallel/"];

    /// <summary>The cases of a run in <see cref="ReleasedFolders"/>, but for those of tests (`command: test`), whose program is their runner's, and those whose header asks for a test build (`build: test`, chapter 0), which show a check that a release build does not make, or a recursion without an end, which it need not keep as calls (the row of `stack-overflow`, chapter 12).</summary>
    private static IEnumerable<string> ReleasedRuns() =>
        CorpusTests.CaseFiles().Where(c => ReleasedFolders.Any(f => c.StartsWith(f, StringComparison.Ordinal))
            && CorpusTests.HeaderOf(c) is { Tests: false, Build: not BuildKind.Test } header && header.Expectation != Expectation.Error);

    /// <summary>The cases of a run in <see cref="ReleasedFolders"/> that run on this machine.</summary>
    public static TheoryData<string> ReleasedCases()
    {
        var data = new TheoryData<string>();
        foreach (var relativePath in ReleasedRuns().Where(c => !RunTests.NotBuiltHere(c) && !RunTests.NotRun(CorpusTests.HeaderOf(c))))
        {
            data.Add(relativePath);
        }

        return data;
    }

    /// <summary>
    /// U35, section 2: a case of an actor or of a <c>parallel</c> block that stage 1 builds for release, linked to the released runtime every
    /// case of this class is linked to, runs on four worker threads, or on the one its header asks for, as the header says. It is held to the
    /// header and not to this compiler's program, as the other build in the run over the corpus is, since both programs link one runtime: what
    /// the runtime does wrong both do, as every released program that handed a crash to the top-level code ended with the system's signal
    /// while the two were equal (issue K1160).
    /// </summary>
    internal void A_case_of_an_actor_stage_1_builds_for_release_runs_as_its_header_says_on_four_worker_threads(string relativePath)
    {
        var header = CorpusTests.ReadCase(relativePath).Header;
        if (Mismatch($"{relativePath}, a release build", "the header", Cuts(Run(relativePath, header, release: true, threads: "4")), RunVerdict(relativePath, header)) is { } differs)
        {
            Assert.Fail(differs);
        }
    }

    [Fact]
    public void Stage_1_and_this_compiler_write_a_construct_they_do_not_read_in_one_form()
    {
        // a `static` field of a generic class whose initial value is no constant, which neither compiler reads and no case holds
        const string name = "first-read-of-a-generic-class.kz";
        const string program = "class Box<T>(T Value) {\n    pub static List<int> Sizes = [1, 2]\n}\n\nprint(Box(3).Value)\n";
        var theirs = Builder.Compile(SourceText.FromString(name, program), [], stage1.Toolchain.Runtime, testBuild: true).Diagnostics.Sorted.First(d => d.Kind == DiagnosticKind.NotSupported).At(name);
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-not-supported");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, name), program);
            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--runtime", stage1.TestIr, name], directory, CheckLimit);
            Assert.Equal((1, ""), (code, written));
            var own = Assert.Single(Toolchain.Lines(error));
            foreach (var line in new[] { theirs, own })
            {
                var match = Regex.Match(line, NotSupportedForm);
                Assert.True(match.Success, $"`{line}` is not in the form `file:line: not supported: text`");
                Assert.Equal((name, "2"), (match.Groups["file"].Value, match.Groups["line"].Value));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// U69: stage 1 finds in the condition of a message what this compiler finds, over the one table of both
    /// (<see cref="WhenTests.Rows"/>): <c>when-effect</c> at the <c>when</c> of each program whose condition does more than read, and
    /// no word on the others. One call of <c>stage1 check</c> reads them all.
    /// </summary>
    [Fact]
    public void Stage_1_finds_what_a_condition_does_beside_reading()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-when");
        try
        {
            Directory.CreateDirectory(directory);
            var files = new List<string>();
            var expected = new List<string>();
            foreach (var (what, at) in WhenTests.Rows.Select((row, at) => (row, at)))
            {
                var (program, line, does) = WhenTests.ConditionOf(what);
                files.Add($"{at:00}.kz");
                File.WriteAllText(Path.Combine(directory, files[^1]), program);
                if (does)
                {
                    expected.Add($"{files[^1]}:{line}: when-effect ({what})");
                }
            }

            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--allow", "raw", "--allow", "native", "--runtime", stage1.TestIr, .. files], directory, CheckLimit);
            Assert.Equal((1, ""), (code, written));
            var found = Toolchain.Lines(error).Select(l => l.Split(": ")).Select(p => $"{p[0]}: {p[1]} ({WhenTests.Rows[int.Parse(p[0][..2], System.Globalization.CultureInfo.InvariantCulture)]})");
            Assert.Equal(expected, found);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// R18: stage 1's table of intrinsics has every function of this compiler's, with the same types, which
    /// <see cref="IntrinsicTests.Each_function_of_the_table_has_the_parameters_and_the_result_dotnets_has"/> holds to .NET's. One program calls each
    /// with parameters of its types; a name of the result's type and a variable of the call's own type take each other's value, so that neither
    /// is the wider one.
    /// </summary>
    [Fact]
    public void Stage_1_gives_every_intrinsic_the_types_this_compiler_gives_it()
    {
        var functions = Intrinsics.Functions.Values.SelectMany(f => f).Where(f => f.Class is not null).ToList();
        Assert.True(functions.Count > 300, $"{functions.Count} functions were read");
        var program = string.Concat(functions.Select((function, at) =>
        {
            var parameters = function.Parameters.Select((p, i) => (p.Type, p.Immediate, Name: $"a{i}")).ToList();
            var call = $"{function.Owner}.{function.Name}({string.Join(", ", parameters.Select(p => p.Immediate ? "0" : p.Name))})";
            var taken = string.Join(", ", parameters.Where(p => !p.Immediate).Select(p => $"{p.Type} {p.Name}"));
            var body = function.Result is VoidType
                ? call
                : $"{function.Result} named = {call}\nmut given = {call}\ngiven = named\nprint(given{(function.Result is VectorType ? ".GetElement(0)" : "")})";
            return $"void Calls{at}({taken}) {{\nif {function.Owner}.IsSupported {{\nraw {{\n{body}\n}}\n}}\n}}\n";
        }));
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-intrinsics");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "table.kz"), program + "print(1)\n");
            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--allow", "raw", "--runtime", stage1.TestIr, "table.kz"], directory, CheckLimit);
            Assert.Equal((0, "", ""), (code, written, error));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>U71, U72: stage 1 finds the first error of each program of <see cref="LendTests"/> where this compiler finds it, and none in the others.</summary>
    [Fact]
    public void Stage_1_finds_the_errors_of_a_lent_field_and_of_fail() => FirstErrors("stage1-lend", LendTests.Rows, LendTests.ProgramOf);

    /// <summary>
    /// V9, W1: a file takes no name every file sees for a declaration of its own, and the runtime's text of stage 1 carries a list of its own
    /// of them (<c>NamesSeen</c>): a name this compiler has and that list lacks is one a program linked to that text may declare.
    /// </summary>
    [Fact]
    public void Stage_1_writes_the_names_this_compiler_writes_for_every_file_into_its_runtime()
    {
        const string opens = "string NamesSeen() => \"";
        var line = File.ReadLines(Path.Combine(CorpusTests.Root, "compiler", "kz", "runtime-text.kz")).Single(l => l.StartsWith(opens, StringComparison.Ordinal));
        Assert.Equal(Checker.NamesEveryFileSees.Distinct().Order(StringComparer.Ordinal), line[opens.Length..^1].Split(' '));
    }

    /// <summary>U12, S9 (issue K1177): the same for each program of <see cref="MovedHandleTests"/>.</summary>
    [Fact]
    public void Stage_1_finds_the_errors_of_a_moved_handle_and_of_its_halves() => FirstErrors("stage1-moved-handles", MovedHandleTests.Rows, MovedHandleTests.ProgramOf);

    /// <summary>K18, K20 (issue K1299): the same for each program of <see cref="StaticsTests"/>.</summary>
    [Fact]
    public void Stage_1_finds_the_errors_of_a_static_field_computed_at_its_first_read() => FirstErrors("stage1-statics", StaticsTests.Rows, StaticsTests.ProgramOf);
    private void FirstErrors(string name, IReadOnlyList<string> rows, Func<string, (string Program, List<(string Id, int Line)> Errors)> programOf)
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, name);
        try
        {
            Directory.CreateDirectory(directory);
            var files = new List<string>();
            var expected = new List<string>();
            foreach (var (what, at) in rows.Select((row, at) => (row, at)))
            {
                var (program, errors) = programOf(what);
                files.Add($"{at:00}.kz");
                File.WriteAllText(Path.Combine(directory, files[^1]), program);
                if (errors.Count > 0)
                {
                    expected.Add($"{files[^1]}:{errors[0].Line}: {errors[0].Id} ({what})");
                }
            }

            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", .. Std, "--runtime", stage1.TestIr, .. files], directory, CheckLimit);
            Assert.Equal((1, ""), (code, written));
            var found = Toolchain.Lines(error).Where(l => !l.StartsWith(' ')) // the help under an error
                .Select(l => l.Split(": ")).Select(p => $"{p[0]}: {p[1]} ({rows[int.Parse(p[0][..2], System.Globalization.CultureInfo.InvariantCulture)]})");
            Assert.Equal(expected, found);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// M4, M5, M9 with K2 (issue K1279): a program stage 1 builds changes a value in an item of a list, past it and in a field of an instance as
    /// this compiler's program does (<see cref="ListTests.A_change_past_an_item_or_into_a_value_of_an_instance_keeps_every_copy_and_every_count"/>),
    /// each list and each block another value holds copied first, and lets go of every one once: under the fenced allocator, and behind the count
    /// for 4000 rounds within 65536 bytes, where a block of 17 bytes or more that a round leaves held ends it with <c>allocation-failed</c>.
    /// Stage 1 does not read <c>Allocator.Held()</c>, the program's own count, which is 0 here.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_changes_a_value_past_an_item_or_in_an_instance_with_every_copy_and_every_count_kept()
    {
        List<string> printed = ["exit 0", .. ListTests.PastItemsPrinted.Select(l => $"out: {l}")];
        foreach (var (name, runtime, rounds) in new[] { ("past-items-fenced", ListTests.Fenced, 12), ("past-items-counted", ListTests.Bytes() with { Limit = 65536 }, 4000) })
        {
            Assert.Contains("0..<12", ListTests.PastItems, StringComparison.Ordinal);
            var program = ListTests.PastItems.Replace("BytesHeld", "0L", StringComparison.Ordinal).Replace("0..<12", $"0..<{rounds}", StringComparison.Ordinal);
            Assert.Equal(printed, BuiltByStage1(program, name, runtime));
        }
    }

    /// <summary>
    /// M5, D16 (issue K1304): a program stage 1 builds writes a change of a list, a map, a builder or a hasher into the instance its call took, as this
    /// compiler's program does (<see cref="ListTests.A_change_of_what_an_instance_holds_writes_into_the_instance_its_call_took"/>), and lets go of
    /// each instance once: under the fenced allocator, and behind the count for 1000 rounds within 65536 bytes, as
    /// <see cref="A_program_stage_1_builds_changes_a_value_past_an_item_or_in_an_instance_with_every_copy_and_every_count_kept"/> has it.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_changes_what_an_instance_holds_in_the_instance_its_call_took()
    {
        List<string> printed = ["exit 0", .. ListTests.InstancesTakenPrinted.Select(l => $"out: {l}")];
        foreach (var (name, runtime, rounds) in new[] { ("instances-taken-fenced", ListTests.Fenced, 12), ("instances-taken-counted", ListTests.Bytes() with { Limit = 65536 }, 1000) })
        {
            Assert.Contains("0..<12", ListTests.InstancesTaken, StringComparison.Ordinal);
            var program = ListTests.InstancesTaken.Replace("BytesHeld", "0L", StringComparison.Ordinal).Replace("0..<12", $"0..<{rounds}", StringComparison.Ordinal);
            Assert.Equal(printed, BuiltByStage1(program, name, runtime));
        }
    }

    /// <summary>
    /// N3 (issues K639 and K1311): a program stage 1 builds writes through a value a test shows not <c>null</c> as this compiler's program does
    /// (<see cref="ListTests.A_write_through_a_value_known_not_null_keeps_every_copy_and_every_count"/>), and lets go of every copy once: under the
    /// fenced allocator, and behind the count for 1000 rounds within 65536 bytes.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_writes_through_a_value_known_not_null_with_every_copy_and_every_count_kept()
    {
        List<string> printed = ["exit 0", .. ListTests.ThroughNullPrinted.Select(l => $"out: {l}")];
        foreach (var (name, runtime, rounds) in new[] { ("through-null-fenced", ListTests.Fenced, 12), ("through-null-counted", ListTests.Bytes() with { Limit = 65536 }, 1000) })
        {
            Assert.Contains("0..<12", ListTests.ThroughNull, StringComparison.Ordinal);
            var program = ListTests.ThroughNull.Replace("BytesHeld", "0L", StringComparison.Ordinal).Replace("0..<12", $"0..<{rounds}", StringComparison.Ordinal);
            Assert.Equal(printed, BuiltByStage1(program, name, runtime));
        }
    }

    /// <summary>
    /// N5 (issue K1303): a program stage 1 builds changes a value past an item, or in a value an instance holds, after <c>?.</c> as this compiler's
    /// program does (<see cref="ListTests.A_mut_call_after_a_question_mark_changes_a_value_past_an_item_with_every_copy_and_every_count_kept"/>),
    /// and lets go of every copy once: under the fenced allocator, and behind the count for 1000 rounds within 65536 bytes, as
    /// <see cref="A_program_stage_1_builds_changes_a_value_past_an_item_or_in_an_instance_with_every_copy_and_every_count_kept"/> has it.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_changes_a_value_past_an_item_after_a_question_mark_with_every_count_kept()
    {
        List<string> printed = ["exit 0", .. ListTests.ChainsPastPrinted.Select(l => $"out: {l}")];
        foreach (var (name, runtime, rounds) in new[] { ("chains-past-fenced", ListTests.Fenced, 12), ("chains-past-counted", ListTests.Bytes() with { Limit = 65536 }, 1000) })
        {
            Assert.Contains("0..<12", ListTests.ChainsPast, StringComparison.Ordinal);
            var program = ListTests.ChainsPast.Replace("BytesHeld", "0L", StringComparison.Ordinal).Replace("0..<12", $"0..<{rounds}", StringComparison.Ordinal);
            Assert.Equal(printed, BuiltByStage1(program, name, runtime));
        }
    }

    /// <summary>
    /// U46 to U50, J14, U12, R1: a program stage 1 builds whose code runs in the blocks of <c>attempt</c> and of <c>retry</c> reads and writes no block after it is freed
    /// and none twice, under the fenced allocator, and lets go of what the blocks took, gave back and threw, behind the count: strings and lists
    /// taken from the code around, from an actor's field and from a loop, a block in another one's, values that come back, a <c>data</c> value, a
    /// <c>string</c> and the runtime's error as what a block fell with, and arms that recover, go on with a loop and end with a value. Thirty
    /// rounds under the fence and three hundred behind the count, and this compiler's program of it prints the same line. Each line on standard
    /// error is one that the crash of a block writes (U24).
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_what_its_attempts_took_gave_and_threw_once()
    {
        Held(BuiltByStage1(Attempts("30"), "attempts-fenced", ListTests.Fenced, Std), 3606);
        HeldAlike(ran => Held(ran, 36060), Attempts("args.Count * 300"), "attempts", Std);

        static void Held(List<string> ran, int kept)
        {
            var fell = new Regex(@"^err: \S+ Error attempt\{chain=[0-9a-f]+\}: Kurz\.Actor: attempt#\d+ crashed: ", RegexOptions.CultureInvariant);
            Assert.Equal(["exit 0", $"out: {kept}"], ran.Where(l => !fell.IsMatch(l)));
            Assert.True(ran.Count > 2, "no block of an `attempt` crashed");
        }
    }

    private static string Attempts(string rounds) => $$"""
        data Lost(string Text, List<string> Parts)

        string Grown(string seed) => "{seed}{seed}{seed}{seed}"

        List<string> Rows(int id) => [Grown("r{id}"), "s", Grown("t{id}")]

        string Way(int id) {
            if id % 4 == 1 {
                throw Lost(Grown("l{id}"), Rows(id))
            }

            if id % 4 == 2 {
                throw Grown("w{id}")
            }

            return "{Grown("y{id}")}{12 / (id % 4)}"
        }

        void Read(string way) {
            if way == "" {
                print("none")
            }
        }

        int Told(int id, string seen, List<string> held) {
            mut sum = 0
            got = attempt {
                rows = Rows(id)
                way = Way(id)
                return "{way}{seen}{held.Count + rows.Count}"
            } else {
                Crashed c => {
                    match c.Reason {
                        Lost l => sum = sum + l.Text.Bytes.Count + l.Parts.Count
                        string s => sum = sum + s.Bytes.Count
                        RuntimeError e => sum = sum + 1
                    }

                    sum = sum + held.Count
                    Grown(seen)
                }
            }
            return sum + got.Bytes.Count + seen.Bytes.Count
        }

        actor Keeper(string first) {
            mut List<string> names = [first]

            pub int Add(int id) {
                names.Add(Grown("n{id}"))
                all = attempt {
                    mut more = names
                    more.Add(Way(id))
                    return more
                } else {
                    Crashed => [first]
                }
                if names.Count > 5 {
                    names = [Grown("m{id}")]
                }

                return all.Count + names.Count
            }
        }

        class Basket(mut List<string> Items)

        int Filled(move Basket b, int id) {
            b.Items.Add(Way(id))
            return b.Items.Count
        }

        int Length(string text) => text.Bytes.Count

        int Round(Keeper store, int id) {
            text = Grown("g{id}")
            rows = Rows(id)
            mut sum = Told(id, text, rows) + store.Add(id)
            list = attempt { Rows(id + 1) } else {
                Crashed => rows
            }
            sum = sum + list.Count
            deep = attempt {
                inner = attempt { Way(id + 1) } else {
                    Crashed => text
                }
                return "{inner}{Way(id)}"
            } else {
                Crashed c => c.Place.File
            }
            sum = sum + (deep == "" ? 1 : 2)
            for part in rows {
                some = attempt { "{part}{Way(id)}" } else {
                    Crashed => continue
                }
                sum = sum + some.Bytes.Count
            }

            attempt { Read(Way(id)) } else {
                Crashed => {
                    sum = sum + 1
                }
            }

            basket = Basket(Rows(id))
            word = Grown("x{id}")
            sum = sum + attempt {
                more = attempt { Filled(move basket, id) } else {
                    Crashed => 0
                }
                return more + Length(move word)
            } else {
                Crashed => 0
            }

            pack = Basket(Rows(id))
            line = Grown("p{id}")
            filled = retry 3 as run {
                Filled(copy pack, id + run) + Length(move line)
            } else {
                pack.Items.Count
            }
            tried = retry 2 as run {
                "{Way(id + run)}{text}{rows.Count}"
            } else {
                last = Grown(line)
                "{last}{rows.Count}"
            }
            retry 2 {
                Read(Way(id))
            } else {
                Read(tried)
            }
            return sum + filled + tried.Bytes.Count + text.Bytes.Count + rows.Count
        }

        keeper = spawn Keeper(Grown("k"))
        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(keeper, round % 10)
            round = round + 1
        }

        print(total)
        """;

    private static string Actors(string rounds) => $$"""
        data Note(string Text, List<string> Parts)

        union Item(Note, string, int)

        string Grown(string seed) => "{seed}{seed}{seed}{seed}"

        int Size(string s) => s.Bytes.Count

        actor Store(string first, Note note) {
            mut List<string> names = [first]
            mut Map<string, Note> notes = Map<string, Note>()
            mut Item last = note

            pub void Put(string name, Note given) {
                names.Add(name)
                notes[name] = given
                last = given
            }

            pub void Keep(Item item, List<string> more) {
                last = item
                names = more
            }

            pub List<string> Names() => names

            pub Note? Find(string name) => notes[name]

            pub Item Last() => last

            pub string | int Either(bool text) {
                if text {
                    return Grown(names[0])
                }

                return names.Count
            }

            pub void Clear() {
                Emptied()
                send this.Put("cleared", Note("c", []))
            }

            void Emptied() {
                notes.Clear()
                names = [Grown("n")]
            }
        }

        actor Fragile(string name) {
            mut List<string> held = [name]

            pub int Broken(int n) {
                held.Add(Grown(name))
                return 10 / n
            }

            pub string Name() => held[held.Count - 1]
        }

        class Box(mut int V, string Name)

        data Held(weak Box? Seen, List<Box> Beside)

        int Raised(Box x) {
            x.V = x.V + 1
            return x.V
        }

        class Reader(Box B) {
            pub int Up => Raised(B)
        }

        actor Taker(int s) {
            pub int Shown(Box shown, int n) => shown.V * 100 + n + s

            pub int Sees(Held given, Box other) {
                seen = given.Seen
                if seen != null && seen == other && given.Beside[0] == other {
                    return s
                }

                return 1000
            }
        }

        int Round(Store s, Fragile f, Taker t, int n) {
            mut kept = 0
            box = Box(n, Grown("box{n}"))
            reader = Reader(box)
            kept = kept + t.Shown(copy box, reader.Up)
            kept = kept + t.Sees(copy Held(box, [box]), copy box)
            note = Note(Grown("note{n}"), ["a{n}", Grown("b{n}")])
            s.Put("k{n}", note)
            send s.Put(Grown("sent{n}"), Note("m{n}", [note.Text]))
            s.Keep(Grown("item{n}"), ["x{n}", note.Text])
            found = s.Find("k{n}")
            if found != null {
                kept = kept + found.Parts.Count
            }

            if s.Find("none") == null {
                kept = kept + 1
            }

            match s.Last() {
                Note x => kept = kept + x.Parts.Count
                string x => kept = kept + Size(x)
                int x => kept = kept + x
            }

            match s.Either(n % 2 == 0) {
                string x => kept = kept + Size(x)
                int x => kept = kept + x
            }

            all = s.Names()
            kept = kept + all.Count + Size("{all}")
            held = [s, s]
            kept = kept + held.Count + Size(f.Name()) + f.Broken(1 + n)
            send s.Clear()
            s.Names()
            return kept + s.Names().Count
        }

        store = spawn Store(Grown("s"), Note("n", ["p{1}"]))
        fragile = spawn Fragile(Grown("f"))
        taker = spawn Taker(1)
        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(store, fragile, taker, round % 10)
            round = round + 1
        }

        print(total)
        """;

    private static string Children(string rounds) => $$"""
        class Job(ChildProcess Child, int Id)

        data Held(ChildProcess Child, string Name)

        ChildProcess | IoError Started(string word) => Command.New("sort").Stdin(Stdio.Piped).Stdout(Stdio.Piped).Env("NAME", word).Spawn()

        int | IoError Fed(ChildProcess child, string text) {
            match child.Stdin {
                File input => {
                    input.Write(text.Bytes)
                    input.Close()
                    return 1
                }
                null => return 0
            }
        }

        int | IoError | ExitError Round(int n) {
            mut kept = 0
            first = Started("one{n}")
            kept = kept + Fed(first, "b{n}")
            job = Job(first, n)
            held = Held(job.Child, "p{n}")
            out = held.Child.WaitWithOutput()
            if out.Stdout.Count > 1 {
                kept = kept + 1
            }

            mut ChildProcess? maybe = null
            if n % 2 == 0 {
                maybe = Started("two{n}")
            }

            if maybe != null {
                end = maybe.Stdin
                id = () => maybe.Id > 0
                maybe.Kill()
                maybe.Wait() else {
                    IoError x => print(x)
                    ExitError x => kept = kept + 1
                }
                if id() && end != null {
                    kept = kept + 1
                }
            }

            match Command.New("no-such-program-{n}").Arg("x").Spawn() {
                ChildProcess c => print(c.Id)
                IoError x => {
                    if x.Kind == IoKind.NotFound {
                        kept = kept + 1
                    }
                }
            }

            mut cs = [first]
            third = Started("three{n}")
            cs.Add(third)
            cs[0] = third
            for c in cs {
                c.Wait()
                kept = kept + 1
            }

            return kept
        }

        int Failed(string why) {
            print(why)
            return 0
        }

        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(round) else {
                IoError x => Failed("{x}")
                ExitError x => Failed("{x}")
            }
            round = round + 1
        }

        print(total)
        """;

    /// <summary>
    /// R1: a program stage 1 builds closes its files in the order this compiler's program does, <see cref="FileTests.EndsPrint"/>: the handles
    /// that the items of a list, the entries of a map and the variables of a function value hold close before the instances beside them end,
    /// and a list that two fields hold ends once. On the fenced allocator, where a block that one of the three walks of such a release freed
    /// and another read ends the program.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_closes_its_files_in_the_order_of_this_compiler_s()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // the runtime that shows each close is Linux's (FileTests.Closing)
        }

        Assert.Equal(["exit 0", .. FileTests.EndsPrint.Select(l => $"out: {l}")], BuiltByStage1(FileTests.Ends, "ends-in-order", ListTests.FencedWith([FileTests.Closing])));
    }

    /// <summary>
    /// X8: the sorts of a program stage 1 builds, over lists of thirteen lengths and seven shapes, runs that rise and that fall among them, of
    /// items of one, four, eight, sixteen and more bytes, give what the C# compiler's program gives, which <see cref="SortTests"/> holds to
    /// .NET's; and the lists McIlroy's adversary builds against the two quicksorts, which reach the heapsort and driftsort's eager form in a
    /// copy of the two, are sorted.
    /// </summary>
    [Fact]
    public void The_sorts_of_a_program_stage_1_builds_give_what_the_csharp_compiler_s_give()
    {
        var compilation = Builder.Compile(SourceText.FromString("sorts.kz", Sorts), [], stage1.Toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var expected = Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program, "kurz-sorts")));
        Assert.Equal(1 + (13 * 7 * 3), expected.Count);
        Assert.Equal(expected, BuiltByStage1(Sorts, "sorts", stage1.Toolchain.Runtime));

        const int count = 1000;
        var starts = Enumerable.Range(0, count / 64).Select(i => i * 64).Where(s => count - s >= 64).Select(s => s + 1).ToArray();
        foreach (var (sort, least) in new[] { ("SortUnstable", new[] { 1 }), ("Sort", starts) })
        {
            var (adversary, values) = SortTests.McIlroy(count, least);
            var falls = 0;
            if (sort == "Sort")
            {
                SortTests.Stable(Enumerable.Range(0, count).ToArray(), adversary, ref falls);
            }
            else
            {
                SortTests.Unstable(Enumerable.Range(0, count).ToArray(), adversary, ref falls);
            }

            Assert.True(falls > 0, $"the adversary's list of {sort} does not reach the form it falls back on");
            var program = $"mut xs = [{string.Join(", ", values)}]\nxs.{sort}()\nprint(xs)\n";
            Assert.Equal(["exit 0", $"out: [{string.Join(", ", values.Order())}]"], BuiltByStage1(program, $"adversary-{sort}", stage1.Toolchain.Runtime));
        }
    }

    private const string Sorts = """
        List<int> Made(int n, int kind) {
            mut out = List<int>()
            mut long s = n * 31 + kind
            for i in 0..<n {
                s = (s * 1103515245 + 12345) % 2147483648
                r = int(s / 65536)
                if kind == 0 {
                    out.Add(r)
                } else if kind == 1 {
                    out.Add(r % 4)
                } else if kind == 2 {
                    out.Add(i)
                } else if kind == 3 {
                    out.Add(n - i)
                } else if kind == 4 {
                    out.Add(i % 70)
                } else if kind == 5 {
                    if i % 100 == 99 {
                        out.Add(r)
                    } else {
                        out.Add(i)
                    }
                } else {
                    out.Add((i * 2 - n) * (i * 2 - n) / 7)
                }
            }

            return out
        }

        int? Maybe(int x) {
            if x % 5 == 0 {
                return null
            }

            return x
        }

        string? Wide(string x) {
            if x == "s3" {
                return null
            }

            return x
        }

        long Hash(List<string> xs) {
            mut h = 7L
            for x in xs {
                for b in x.Bytes {
                    h = (h * 31 + int(b)) % 1000000007
                }

                h = (h * 31 + 1) % 1000000007
            }

            return h
        }

        for n in [3, 19, 21, 31, 33, 50, 63, 65, 90, 129, 300, 1100, 4200] {
            for kind in 0..<7 {
                xs = Made(n, kind)
                mut bytes = from x in xs select byte(x % 251)
                mut doubles = from x in xs select double(x % 1000) / 3.0
                mut strings = from x in xs select "s{x % 1500}"
                mut maybes = from x in xs select Maybe(x)
                mut wide = from x in strings select Wide(x)
                mut longs = from x in xs select long(x) * 100000
                mut ints = from x in xs select x
                ints.Sort()
                bytes.Sort()
                doubles.Sort()
                strings.Sort()
                maybes.Sort()
                wide.Sort()
                longs.Sort()
                a = "{Hash(from x in bytes select "{x}")} {Hash(from x in doubles select "{x}")} {Hash(strings)} {Hash(from x in maybes select "{x ?? -1}")} {Hash(from x in wide select x ?? "none")} {Hash(from x in longs select "{x}")} {Hash(from x in ints select "{x}")}"
                ints = from x in xs select x
                bytes = from x in xs select byte(x % 251)
                doubles = from x in xs select double(x % 1000) / 3.0
                strings = from x in xs select "s{x % 1500}"
                maybes = from x in xs select Maybe(x)
                wide = from x in strings select Wide(x)
                longs = from x in xs select long(x) * 100000
                bytes.SortUnstable()
                doubles.SortUnstable()
                strings.SortUnstable()
                maybes.SortBy(x => x ?? 7)
                wide.SortUnstable()
                longs.SortUnstable()
                ints.SortUnstable()
                b = "{Hash(from x in bytes select "{x}")} {Hash(from x in doubles select "{x}")} {Hash(strings)} {Hash(from x in maybes select "{x ?? -1}")} {Hash(from x in wide select x ?? "none")} {Hash(from x in longs select "{x}")} {Hash(from x in ints select "{x}")}"
                c = "{Hash(from x in xs order by x % 10 select "{x}")} {Hash(from x in xs order by "{x % 100}" select "{x}")} {Hash(from x in strings order by x.Bytes.Count)} {Hash(from x in xs order by double(x % 9) select "{x}")}"
                print("{n} {kind} {a}")
                print("{b}")
                print("{c}")
            }
        }
        """;

    /// <summary>
    /// P1 to P7, R1: the lines a program stage 1 builds writes to standard error are the lines the C# compiler's program of it writes, but
    /// for their times and the chains of an actor's messages, which are cut off: at the default level, with every level on, with levels by
    /// category, and with a filter that is none, which ends the start. The call sites stand in a function, a method of a class, of a
    /// <c>data</c> type and of an actor, a lambda and a copy of a generic function, with holes of a <c>string</c> with a quote and a line
    /// feed, of a format, of an interpolation, of a list and of a <c>data</c> value, and with holes that count how often they run. Thirty
    /// rounds under the fenced allocator and two hundred behind the count, whose 2000 lines with every level on fit into the 2500 a thread's
    /// buffer holds, so that a writer that starts late drops none (P9, issue 104).
    /// </summary>
    [Fact]
    public void The_lines_the_log_calls_of_a_program_stage_1_builds_write_are_those_of_the_csharp_compiler_s()
    {
        foreach (var (name, runtime, rounds) in new[] { ("notes-fenced", ListTests.Fenced, "30"), ("notes-counted", ListTests.Bytes(), "200") })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", Notes(rounds)), [], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var expected = Noted(stage1.Toolchain.Build(compilation.Program, "kurz-" + name));
            Assert.Contains("err: Information Orders: paid 3 of a \"b\"\\nc n=3 name=\"a \\\"b\\\"\\nc\"", expected);
            Assert.Contains("err: Error program: half 2.50 [1, 3] half=2.5 [1, n]=[1, 3]", expected);
            Assert.Contains("err: Debug Orders: own 1 Counted()=1", expected);
            Assert.Equal(["exit 1", "err: error: log-filter (Loud)"], expected[^2..]);
            Assert.Equal(expected, BuiltAndRun(Notes(rounds), name, runtime, Noted, []));
        }

        HeldAlike(ran => Assert.Equal("exit 0", ran[0]), Notes("args.Count * 300"), "notes-held");
    }

    /// <summary>
    /// The exit code and the lines of both streams of a program at each of four filters, the time cut off each log line and the digits of the
    /// chain and of its branch out of its span, which still shows that it names them.
    /// </summary>
    private static List<string> Noted(string executable)
    {
        List<string> lines = [];
        foreach (var filter in new[] { null, "Trace", "Error,Orders=Debug,Keeper=None", "Loud" })
        {
            var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = filter, ["KURZ_THREADS"] = null };
            var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment);
            lines.AddRange(Ran((code, Toolchain.Lines(output), error)).Select(l => Regex.Replace(l, "(?<=^err: )[0-9-]{10}T[0-9:]{8}\\.[0-9]{3}Z |(?<=[{ ](?:chain|branch)=)[0-9a-f]{16,32}(?=[ }])", "")));
        }

        return lines;
    }

    private static string Notes(string rounds) => $$"""
        data Price(int Cents) {
            pub int Show(string name) {
                Log.Warning("price {this} for {name}")
                return Cents
            }
        }

        class Orders(mut int Counts) {
            int Counted() {
                Counts = Counts + 1
                return 1
            }

            pub int Pay(int n, string name) {
                Log.Information("paid {n} of {name}")
                Log.Debug("own {Counted()}")
                Log.Trace("deep {Counted()}")
                return n
            }
        }

        actor Keeper {
            mut int total = 0

            pub int Add(int n) {
                total = total + n
                Log.Information("kept {total}")
                return total
            }
        }

        T Same<T>(T x, string name) {
            Log.Critical("same {"<{name}>"}")
            return x
        }

        void Run((() => void) f) {
            f()
        }

        string Joined(string a, int n) => "{a} \"b\"\n{(n > 0 ? "c" : "d")}"

        int Round(Orders orders, Keeper keeper) {
            n = 3
            half = 2.5
            name = Joined("a", n)
            Log.Error("half {half:F2} {[1, n]}")
            Log.Information("")
            Log.Information("{name}")
            Run(() => Log.Warning("in a lambda {name}"))
            return orders.Pay(n, name) + Price(4).Show(name) + Same(5, name) + keeper.Add(1)
        }

        own = Orders(0)
        kept = spawn Keeper()
        mut sum = 0
        for round in 0..<{{rounds}} {
            sum = sum + Round(own, kept)
        }

        print(sum)
        print(own.Counts)
        """;

    private static string Digests(string rounds) => $$"""
        data Part(string Name, Sha256 State)

        class Meter(mut Hmac Tag, mut List<Sha256> Kept)

        Bytes Text(string s) => s.Bytes

        int Fed(mut Md5 to, string s) {
            to.Update(Text(s))
            to.Update([1, 2, 3])
            return to.Finish().Count
        }

        string Tail(Sha256 from, string s) {
            mut own = from
            own.Update(Text(s))
            return Hex.Encode(own.Finish())
        }

        int Round(Meter m, int id) {
            word = "w{id}w{id}"
            mut whole = Sha256.New()
            whole.Update(Text(word))
            first = whole
            whole.Update(Text("more{word}"))
            part = Part(word, whole)
            mut sum = Tail(first, word).Bytes.Count + Tail(part.State, word).Bytes.Count
            if Tail(first, "x") == Tail(first, "x") && Tail(first, "x") != Tail(part.State, "x") {
                sum = sum + 1
            }

            mut md = Md5.New()
            mut fresh = md
            sum = sum + Fed(mut md, word)
            made = md.Finish()
            md.Update(Text(word))
            if md.Finish() != made && fresh.Finish() == Md5.Hash(Bytes()) {
                sum = sum + 1
            }

            mut crc = Crc32.New()
            crc.Update(Text(word))
            was = crc
            crc.Update(Text("z"))
            if crc.Finish() != Crc32.Hash(Text(word)) {
                sum = sum + 1
            }

            mut again = was
            if again.Finish() == Crc32.Hash(Text(word)) {
                sum = sum + 1
            }

            m.Tag.Update(Text(word))
            held = m.Tag
            m.Tag.Update(Text("y"))
            mut left = held
            tag = Hmac.Sha256(Text("key"), Text(word))
            if id == 0 && FixedTime.Equal(left.Finish(), tag) {
                sum = sum + 1
            }

            m.Tag = Hmac.NewSha256(Text("key{id}"))
            m.Kept.Add(whole)
            m.Kept.Add(m.Kept[0])
            mut item = m.Kept[0]
            item.Update(Text("i"))
            m.Kept[0] = item
            mut other = m.Kept[m.Kept.Count - 1]
            if item.Finish() != other.Finish() {
                sum = sum + 1
            }

            if m.Kept.Count > 6 {
                m.Kept.Clear()
            }

            if Hmac.VerifySha256(Text("key"), Text(word), tag) {
                sum = sum + 1
            }

            mut Sha256? maybe = id % 2 == 0 ? null : first
            if maybe != null {
                maybe.Update(Text("q"))
                sum = sum + maybe.Finish().Count
            }

            back = Hex.Decode(Hex.Encode(tag)) else {
                HexError e => [byte(0)]
            }
            return sum + back.Count + "{whole} {md}".Bytes.Count
        }

        meter = Meter(Hmac.NewSha256(Text("key")), [])
        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(meter, round % 10)
            round = round + 1
        }

        print(total)
        """;

    /// <summary>
    /// U1, R1: a program stage 1 builds lets go once of every block that holds an actor's reference behind an interface, and of every value its
    /// calls bring or take, under the fenced allocator and behind the count, as
    /// one of <c>compiler/runs/</c> holds it for calls through a reference: a
    /// value in a variable, a field, a list, a map's keys and values, a <c>data</c> value, a union and a value that may be
    /// <c>null</c>, one given back, compared, read by an arm of the actor and of another interface, a parameter written <c>move</c>, a success
    /// beside an error case, and a call that raises in its caller; this compiler's program of it prints the same line. Each line on standard
    /// error is one that a crash writes (U24). Each round spawns actors, which live as long as the program, so that the bytes it holds grow
    /// with its rounds and the count's limit alone holds them, not <see cref="HeldAlike(List{string}, string, string, string[])"/>.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_reference_behind_an_interface_once()
    {
        Held(BuiltByStage1(Fronts("30"), "fenced", ListTests.Fenced, Std), 6687);
        Held(BuiltByStage1(Fronts("300"), "fronts", ListTests.Bytes(), Std), 66870);
        Held(BuiltByCSharp(Fronts("300"), "fronts", ListTests.Bytes()), 66870);

        static void Held(List<string> ran, int kept)
        {
            var fell = new Regex(@"^err: \S+ Error \S+: Kurz\.Actor: \S+#\d+ crashed: ", RegexOptions.CultureInvariant);
            Assert.Equal(["exit 0", $"out: {kept}"], ran.Where(l => !fell.IsMatch(l)));
            Assert.True(ran.Count > 2, "no call through the interface raised");
        }
    }

    private static string Fronts(string rounds) => $$"""
        data Bad(string Why)

        class Cart(mut int N, string Name)

        interface Store {
            string Put(string key, List<string> parts)
            int | Bad Find(string key)
            int Take(move Cart c)
            int Broken(int n)
            string Text()
        }

        interface Sized {
            int Size()
        }

        string Grown(string seed) => "{seed}{seed}{seed}{seed}"

        actor Cache(string first) : Store, Sized {
            mut List<string> held = [first]

            pub string Put(string key, List<string> parts) {
                held = parts
                held.Add(key)
                return "{key}:{held.Count}"
            }

            pub int | Bad Find(string key) {
                if held.Count > 3 {
                    return Bad(Grown(key))
                }

                return held.Count
            }

            pub int Take(move Cart c) {
                c.N = c.N + 1
                return c.N + c.Name.Bytes.Count
            }

            pub int Broken(int n) => 10 / n

            pub string Text() => "cache {held.Count}"

            pub int Size() => held.Count
        }

        class Fixed(string Name) : Store {
            pub string Put(string key, List<string> parts) => "{Name}{key}{parts.Count}"

            pub int | Bad Find(string key) => key.Bytes.Count

            pub int Take(move Cart c) => c.N

            pub int Broken(int n) => n

            pub string Text() => Name
        }

        class Shelf(mut Store Front, mut Store? Back)

        data Pair(Store A, string Name)

        Store Made(int n) => n % 2 == 0 ? spawn Cache(Grown("m{n}")) : Fixed("f{n}")

        Store Back(Store s) => s

        int Kind(Store s) => match s {
            Sized x => x.Size()
            else => 50
        }

        int Told(Store | string u) => match u {
            Cache c => c.Size() + 10
            Store s => s.Text().Bytes.Count
            string t => t.Bytes.Count
        }

        int Raised(Store s) {
            x = attempt { Back(spawn Cache("r")).Broken(0) } else {
                Crashed => 3
            }
            return x + Kind(s)
        }

        int Round(Cache kept, int n) {
            mut sum = 0
            Store front = kept
            other = Made(n)
            mut List<Store> all = [front, other, spawn Cache(Grown("l{n}"))]
            all[1] = kept
            all.Add(Made(n + 1))
            mut parts = ["a{n}", Grown("b{n}")]
            if n % 3 == 0 {
                parts.Add(Grown("e{n}"))
            }

            for s in all {
                sum = sum + s.Put(Grown("k{n}"), parts).Bytes.Count + "{s}".Bytes.Count + Kind(s)
                found = s.Find(Grown("q{n}")) else {
                    Bad b => b.Why.Bytes.Count
                }
                sum = sum + found
            }

            cart = Cart(n, Grown("c{n}"))
            sum = sum + front.Take(move cart) + other.Take(move Cart(n, Grown("d{n}")))

            mut Map<Store, Store> named = Map<Store, Store>()
            named[front] = other
            named[kept] = all[2]
            named[other] = front
            sum = sum + named.Count + (named[front]?.Text() ?? "none").Bytes.Count
            shelf = Shelf(kept, null)
            shelf.Front = Made(n)
            shelf.Back = spawn Cache("s{n}")
            shelf.Back = Back(shelf.Front)
            sum = sum + (shelf.Back?.Text() ?? "").Bytes.Count
            pair = Pair(kept, Grown("p{n}"))
            turned = pair with { A = Back(other) }
            if pair.A == front && turned.A != front {
                sum = sum + 1
            }

            sum = sum + Told(kept) + Told(other) + Told(Grown("t"))
            mut Store? last = null
            last = kept
            last = null
            return sum + Raised(last ?? spawn Cache("z"))
        }

        store = spawn Cache(Grown("s"))
        mut total = 0
        for round in 0..<{{rounds}} {
            total = total + Round(store, round % 10)
        }

        print(total)
        """;

    /// <summary>
    /// D16, N5 (issues K1202, K1203 and K1208): a change that keeps the length stands beside what a method writes in the same list or map, and a
    /// <c>null</c> in the method's place, or a lookup that moves the map's entries, takes nothing from it, in the programs of
    /// <see cref="ListTests.A_change_made_while_a_method_works_beside_it_stands_and_a_null_there_leaves_the_method_its_value"/> and of
    /// <see cref="ListTests.A_read_inside_a_method_on_the_value_of_an_entry_rehashes_no_block_the_method_works_in"/>, which hold this compiler's build of them to the same.
    /// Behind the count a thousand rounds more run in 16384 bytes, and a program that keeps one short string of each round does not.
    /// </summary>
    internal void A_program_stage_1_builds_keeps_the_writes_of_a_method_and_of_the_code_it_calls()
    {
        foreach (var (name, text, printed) in ListTests.PlacesUnderCalls)
        {
            Assert.Equal(["exit 0", .. printed.Select(l => "out: " + l)], BuiltByStage1(text, $"places-{name}-fenced", ListTests.Fenced));
            Assert.Equal(["exit 0", .. Enumerable.Repeat(printed, 1001).SelectMany(l => l).Select(l => "out: " + l)],
                BuiltByStage1(text + ListTests.ThousandRounds, $"places-{name}-counted", ListTests.SmallRounds()));
        }

        var keeps = "mut kept = List<string>()\n" + ListTests.PlacesUnderCalls[0].Text + ListTests.ThousandRounds.Replace("    All()\n", "    All()\n    kept.Add(\"k{kept.Count}\")\n", StringComparison.Ordinal);
        var kept = BuiltByStage1(keeps, "places-kept", ListTests.SmallRounds()); // the positive control
        Assert.Equal("exit 1", kept[0]);
        Assert.Contains(kept, l => l.Contains("allocation-failed (", StringComparison.Ordinal));

        Assert.Equal(["exit 0", .. ListTests.PlacesAcrossWaitsPrinted.Select(l => "out: " + l)], BuiltByStage1(ListTests.PlacesAcrossWaits, "places-waits", ListTests.Fenced));
        Assert.Equal(["exit 0", "out: 1 5 4 999999 1000000"], BuiltByStage1(ListTests.ItemsWritten, "items-written", ListTests.Bytes()));
        var entry = BuiltByStage1(ListTests.EntryUnderRead(), "map-read-in-method", ListTests.Fenced);
        Assert.Equal(["exit 0", "out: 0", "out: 11", "out: true", "out: 0"], new[] { entry[0], entry[1], entry[2], entry[4], entry[6] });
    }

    /// <summary>
    /// M3, R15 (issue K1211): a read of a part lets go of the list, the map or the text at once, and what it keeps stays alive, in the programs of
    /// <see cref="ListTests.A_write_under_a_read_of_a_part_copies_nothing"/> and
    /// <see cref="ListTests.A_part_read_through_an_instance_outlives_what_it_was_read_from"/> and
    /// <see cref="ListTests.What_an_address_that_a_branch_gives_leads_into_lives_to_the_end_of_the_statement"/> and
    /// <see cref="ListTests.What_an_address_in_a_slot_of_a_keyword_leads_into_lives_as_an_argument_s"/>, which hold this compiler's build of them to the same.
    /// </summary>
    internal void A_program_stage_1_builds_holds_a_list_no_longer_than_the_read_of_its_part()
    {
        foreach (var (name, limit, text, printed) in ListTests.WritesUnderReads)
        {
            Assert.Equal(["exit 0", .. printed.Select(l => "out: " + l)], BuiltByStage1(text, "write-under-" + name, ListTests.Bytes() with { Limit = limit }));
        }

        Assert.Equal(["exit 0", .. ListTests.PartsKeptPrinted.Select(l => "out: " + l)], BuiltByStage1(ListTests.PartsKept, "parts-kept", ListTests.Fenced));
        Assert.Equal(["exit 0", "out: 4", "out: [7, 8]"], BuiltByStage1(ListTests.PointerHeld, "pointer-held", ListTests.Fenced, "--allow", "raw"));
        Assert.Equal(["exit 0", .. ListTests.PointerKeptPrinted.Select(l => "out: " + l)], BuiltByStage1(ListTests.PointerKept, "pointer-kept", ListTests.Fenced, "--allow", "raw"));
        Assert.Equal(["exit 0", .. ListTests.PointerGivenPrinted.Select(l => "out: " + l)], BuiltByStage1(ListTests.PointerGiven, "pointer-given", ListTests.Fenced, "--allow", "raw", "--allow", "keywords"));
        Assert.Equal(["exit 0", "out: 7763"], BuiltByStage1(ListTests.PointerTurns, "pointer-turns", ListTests.Bytes() with { Limit = 200_000 }, "--allow", "raw"));
        Assert.Equal(["exit 0", .. ListTests.SlotsGivenPrinted.Select(l => "out: " + l)], BuiltByStage1(ListTests.SlotsGiven, "slots-given", ListTests.Fenced, "--allow", "raw", "--allow", "keywords"));
        Assert.Equal(["exit 0", "out: 4900"], BuiltByStage1(ListTests.SlotTurns, "slot-turns", ListTests.Bytes() with { Limit = 200_000 }, "--allow", "raw", "--allow", "keywords"));
    }

    /// <summary>
    /// R1, R18: each way out of a guarded block in a program stage 1 builds lets go of what the block and the code around it hold, once,
    /// under the fenced allocator and behind the count of <see cref="ListTests.Bytes"/>: a <c>continue</c>, a <c>break</c>, a
    /// <c>return</c> of a string and of a case, a case a call in the block gives and the function passes on, and the block's end; this
    /// compiler's program of it prints the same lines. The trace of a crash in such a block of a program stage 1 builds names its function,
    /// <c>Pick.guarded</c>, on Linux on x86-64, where the test of the class guards the block.
    /// </summary>
    [Fact]
    public void Each_way_out_of_a_guarded_block_stage_1_builds_lets_go_of_what_is_held_once()
    {
        List<string> printed = ["exit 0", "out: skip 40965", "out: stop 40965", "out: back 81929", "out: return 81931", "out: pass 81931", "out: go 40965", "out: 38605800"];
        foreach (var (name, runtime) in new[] { ("guarded-fenced", ListTests.Fenced), ("guarded-counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(GuardedWays, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("guarded.kz", GuardedWays), [], ListTests.Bytes(), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program, "kurz-guarded"))));

        const string crash = "int Pick(Vector128<int> lanes, List<int> items, int at) {\n    if X86.Sse41.IsSupported {\n        first = X86.Sse41.Extract(lanes, 1)\n        return items[at] + first\n    }\n\n    return items[at] + 2\n}\n\nprint(Pick(Vector128.Create(1, 2, 3, 4), [5, 6], 2))\n";
        var crashed = BuiltByStage1(crash, "guarded-trace", ListTests.Fenced, null, []);
        var guarded = RuntimeInformation.ProcessArchitecture == Architecture.X64;
        var line = guarded ? 4 : 7;
        string[] frames = !OperatingSystem.IsLinux() ? []
            : guarded ? ["err:   at Pick.guarded in program.kz:4", "err:   at Pick in program.kz:2", "err:   at main in program.kz:10"]
            : ["err:   at Pick in program.kz:7", "err:   at main in program.kz:10"];
        Assert.Equal(["exit 1", $"err: error: index-out-of-range at program.kz:{line}", .. frames], crashed);
    }

    /// <summary>R18, T40: the right side of `&amp;&amp;` and `||` and a side of `c ? a : b` that a test of a class guards, and the functions they call,
    /// which stage 1 compiles once more for the class. What they make is let go of once, on a way out of the side too, and a trace names each
    /// function as the program does. Where the class is none of the machine's architecture, no such side runs.</summary>
    [Fact]
    public void A_guarded_side_and_the_functions_it_calls_let_go_of_what_is_held_once_and_a_trace_has_their_own_names()
    {
        var guarded = RuntimeInformation.ProcessArchitecture == Architecture.X64;
        List<string> printed = guarded
            ? ["exit 0", "out: 0 163851", "out: 1 204813", "out: 2 40963", "out: 3 204810", "out: 122887400"]
            : ["exit 0", "out: 0 204815", "out: 1 204815", "out: 2 204815", "out: 3 204810", "out: 163851000"];
        foreach (var (name, runtime) in new[] { ("guarded-side-fenced", ListTests.Fenced), ("guarded-side-counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(GuardedSides, name, runtime));
        }

        const string crash = "int At(List<int> items, int at) {\n    return items[at]\n}\n\nint Through(List<int> items, int at) {\n    return At(items, at) + 1\n}\n\nv = Vector128.Create(1, 2, 3, 4)\nprint(X86.Sse41.IsSupported && Through([5, 6], X86.Sse41.Extract(v, 1)) > 0)\n";
        string[] frames = OperatingSystem.IsLinux()
            ? ["err:   at At in program.kz:2", "err:   at Through in program.kz:6", "err:   at main.guarded in program.kz:10", "err:   at main in program.kz:10"]
            : [];
        List<string> ended = guarded ? ["exit 1", "err: error: index-out-of-range at program.kz:2", .. frames] : ["exit 0", "out: false"];
        Assert.Equal(ended, BuiltByStage1(crash, "guarded-side-trace", ListTests.Fenced, null, []));
    }

    /// <summary>The program of <see cref="A_guarded_side_and_the_functions_it_calls_let_go_of_what_is_held_once_and_a_trace_has_their_own_names"/>.</summary>
    private const string GuardedSides = """
        data Bad(string Why)

        string Word(string big, int n) => "{big}{n}"

        int Long(string text) => X86.Sse41.IsSupported ? text.Bytes.Count : "{text}".Bytes.Count

        string | Bad Most(string text, int n) {
            if n > 2 {
                return Bad("{text}!")
            }

            return "{text}{n}"
        }

        int Sides(Vector128<int> lanes, string big, int way) {
            mut total = 0
            for n in 0..<5 {
                text = X86.Sse41.IsSupported ? Word(big, X86.Sse41.Extract(lanes, 1)) : Word(big, 2)
                if !X86.Sse41.IsSupported || Long(Word(text, X86.Sse41.Extract(lanes, 2))) > n {
                    total = total + Long(Word(text, n))
                }

                if way == 0 && (!X86.Sse41.IsSupported || (Most(Word(text, n), n) else { Bad => break }).Bytes.Count > X86.Sse41.Extract(lanes, 3)) {
                    total = total + 1
                }

                if way == 1 && (!X86.Sse41.IsSupported || (Most(Word(text, n), n) else { Bad => continue }).Bytes.Count > X86.Sse41.Extract(lanes, 3)) {
                    total = total + 1
                }

                if way == 2 && (!X86.Sse41.IsSupported || (Most(Word(text, n), n) else { Bad b => return b.Why.Bytes.Count }).Bytes.Count > X86.Sse41.Extract(lanes, 3)) {
                    total = total + 1
                }
            }

            return total
        }

        mut large = "0123456789"
        while large.Bytes.Count < 40000 {
            large = "{large}{large}"
        }

        v = Vector128.Create(1, 2, 3, 4)
        for way in 0..<4 {
            print("{way} {Sides(v, large, way)}")
        }

        mut long sum = 0
        for round in 0..<200 {
            for way in 0..<4 {
                sum = sum + Sides(v, large, way)
            }
        }

        print(sum)
        """;

    /// <summary>The program of <see cref="Each_way_out_of_a_guarded_block_stage_1_builds_lets_go_of_what_is_held_once"/>.</summary>
    private const string GuardedWays = """
        data Bad(string Why)

        string | Bad Inner(string text) {
            if text.Bytes.Count > 70000 {
                return Bad("{text}!")
            }

            return text
        }

        string | Bad Ways(Vector128<int> lanes, List<string> words, string big) {
            mut seen = big
            for word in words {
                joined = "{big}{word}"
                if X86.Sse41.IsSupported {
                    at = "{joined}{X86.Sse41.Extract(lanes, 1)}"
                    if word == "skip" {
                        continue
                    }

                    if word == "stop" {
                        break
                    }

                    if word == "back" {
                        return "{seen}{at}"
                    }

                    if word == "return" {
                        return Bad("{seen}{at}")
                    }

                    if word == "pass" {
                        seen = Inner("{at}{at}")
                    }

                    seen = "{at}+"
                } else {
                    at = "{joined}{lanes.GetElement(1)}"
                    if word == "skip" {
                        continue
                    }

                    if word == "stop" {
                        break
                    }

                    if word == "back" {
                        return "{seen}{at}"
                    }

                    if word == "return" {
                        return Bad("{seen}{at}")
                    }

                    if word == "pass" {
                        seen = Inner("{at}{at}")
                    }

                    seen = "{at}+"
                }
            }

            return "{seen}."
        }

        int Count(Vector128<int> lanes, string word, string big) {
            ended = Ways(lanes, ["go", word, "go"], big) else {
                Bad b => return b.Why.Bytes.Count
            }

            return ended.Bytes.Count
        }

        mut large = "0123456789"
        while large.Bytes.Count < 40000 {
            large = "{large}{large}"
        }

        v = Vector128.Create(1, 2, 3, 4)
        for word in ["skip", "stop", "back", "return", "pass", "go"] {
            print("{word} {Count(v, word, large)}")
        }

        mut total = 0
        for round in 0..<300 {
            for word in ["skip", "stop", "back", "return", "pass", "go"] {
                total = total + Count(v, word, large) - 40000
            }
        }

        print(total)
        """;

    /// <summary>A program that reaches one `asm` through a class's table, one through a lambda and two by calls, and one from nowhere.</summary>
    private const string ReachedAsms = """
        naked long One() {
            asm("mov eax, 1", "ret")
        }

        naked long Two() {
            asm("mov eax, 2", "ret")
        }

        long Up(long x) {
            mut long n = x
            raw {
                asm("add {r}, 1", r = inout(reg) n)
            }
            return n
        }

        long Gone(long x) {
            mut long n = x
            raw {
                asm("frobnicate {r}", r = inout(reg) n)
            }
            return n
        }

        class Shape {
            pub virtual long Size() => 1
        }

        class Square : Shape {
            pub override long Size() {
                mut long n = 6
                raw {
                    asm("add {r}, 2", r = inout(reg) n)
                }
                return n
            }
        }

        long Apply((long) => long f, long x) => f(x)

        Shape s = Square()
        print(s.Size())
        print(Apply(x => Up(x) + Two(), 40))
        print(Apply(x => Up(x), 1) + One())
        """;

    [Fact]
    public void Stage_1_refuses_the_asms_a_program_reaches_in_the_order_of_their_first_uses_and_no_other()
    {
        // R11, R12: each program as this compiler reads it, whose own tests hold the same orders (EmitterTests): the function used first is met first,
        // whichever is declared first, and a `naked` one before every function; one that no code of the program reaches is none of the module, nor one
        // behind a test that the processor the build is for answers (R18)
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return; // the instructions are x86-64's, and an `asm` in a function that is not `naked` is `not supported` elsewhere (R11)
        }

        const string twice = "naked long One() {\n    asm(\"twice:\", \"mov eax, 1\", \"ret\")\n}\nnaked long Two() {\n    asm(\"twice:\", \"mov eax, 2\", \"ret\")\n}\n";
        const string set = "void Second() {\n    raw { asm(\".equiv k, 1\") }\n    print(2)\n}\nvoid First() {\n    raw { asm(\".equiv k, 2\") }\n    print(1)\n}\n";
        const string behind = "long Up(long x) {\n    mut long n = x\n    if Arm.Crc32.IsSupported {\n        n = OfArm(n)\n    } else {\n        n = OfIntel(n)\n    }\n    return n\n}\n"
            + "long OfArm(long x) {\n    mut long n = x\n    raw { asm(\"add {r}, {r}, #1\", r = inout(reg) n) }\n    return n\n}\n"
            + "long OfIntel(long x) {\n    mut long n = x\n    raw { asm(\"add {r}, 1\", r = inout(reg) n) }\n    return n\n}\nprint(Up(1))\n";
        Assert.Equal(["program.kz:5: asm-refused"], Refused(twice + "print(One() + Two())\n"));
        Assert.Equal(["program.kz:2: asm-refused"], Refused(twice + "print(Two() + One())\n"));
        Assert.Equal(["program.kz:2: asm-refused"], Refused(set + "First()\nSecond()\n"));
        Assert.Equal(["program.kz:6: asm-refused"], Refused(set + "Second()\nFirst()\n"));
        Assert.Equal(["exit 0", "out: 1"], BuiltByStage1(set + "First()\n", "asm-once", ListTests.Fenced, "--allow", "raw"));
        Assert.Equal(["exit 0", "out: 2"], BuiltByStage1(behind, "asm-behind", ListTests.Fenced, "--allow", "raw"));
        Assert.Equal(["exit 0", "out: 8", "out: 43", "out: 3"], BuiltByStage1(ReachedAsms, "asm-reached", ListTests.Fenced, "--allow", "raw"));

        List<string> Refused(string text) => BuiltByStage1(text, "asm-order", ListTests.Fenced, "--allow", "raw")
            .Where(l => l.Contains("asm-refused", StringComparison.Ordinal)).Select(l => l[..(l.IndexOf("asm-refused", StringComparison.Ordinal) + "asm-refused".Length)]).ToList();
    }

    /// <summary>
    /// Stage 1's build of a program, with the runtime given, a test build, and its run as <see cref="Run"/> runs a case: its exit code
    /// and the lines of both its streams, or stage 1's failure to build it. The runtime's IR is the module of
    /// <see cref="Command.RuntimeHarness"/> built with that runtime, as <c>kurz runtime-ir</c> writes it, under the head of its file.
    /// </summary>
    private List<string> BuiltByStage1(string text, string name, CheckedRuntime runtime, params string[] allow) => BuiltByStage1(text, name, runtime, "0", allow);

    /// <summary>As the form without it, the program run with <c>KURZ_TRACE</c> set to <paramref name="trace"/>, or taken away where it is null, so that the trace is on.</summary>
    private List<string> BuiltByStage1(string text, string name, CheckedRuntime runtime, string? trace, string[] allow) =>
        BuiltAndRun(text, name, runtime, executable => Ran(Toolchain.Run(executable, trace)), allow);

    /// <summary>As <see cref="BuiltByStage1(string, string, CheckedRuntime, string[])"/>, the program run by <paramref name="run"/>, given the path of its executable.</summary>
    private List<string> BuiltAndRun(string text, string name, CheckedRuntime runtime, Func<string, List<string>> run, string[] allow)
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-" + name);
        Directory.CreateDirectory(directory);
        try
        {
            var runtimeIr = RuntimeText(runtime, Path.Combine(directory, "runtime.ll"));
            File.WriteAllText(Path.Combine(directory, "program.kz"), text);
            var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", "program.kz", "--runtime", runtimeIr, .. allow, "-o", executable], directory, BuildLimit);
            if (built != 0)
            {
                return [$"stage 1 did not build it: exit {built}", .. Toolchain.Lines(refused)];
            }

            return run(executable);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>The text of the runtime, a test build's, under the head of its file, at <paramref name="path"/>, which it gives back.</summary>
    private string RuntimeText(CheckedRuntime runtime, string path)
    {
        var harness = Command.Harness(runtime, testBuild: true).Program!;
        var newline = harness.Ir.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var head = string.Concat(File.ReadAllLines(stage1.TestIr).Take(4).Select(l => l + newline)) + $"; types: {string.Join(' ', harness.Types)}{newline}";
        File.WriteAllText(path, head + Command.WithoutMain(harness.Ir));
        return path;
    }

    /// <summary>
    /// The runtime of <see cref="ListTests.Bytes"/> whose program writes, once it ended and its actors are gone, the bytes the process still
    /// holds of its allocator (<c>Allocator.Held</c>, issue K833) as the last line of its error stream.
    /// </summary>
    private static readonly Lazy<CheckedRuntime> TellsHeld = new(() => TellingHeld());

    /// <summary><see cref="TellsHeld"/> with the edits <paramref name="more"/>.</summary>
    private static CheckedRuntime TellingHeld(params (string Path, string Old, string New)[] more) => ListTests.Bytes([
        ("std/std.kz", "pub class Allocator {\n", "pub long HeldAtEnd() => Allocator.Held()\n\npub class Allocator {\n"),
        ("runtime/common/runtime.kz", "    EndActors()\n    sys.Exit(0)\n", """
            EndActors()
            mut said = ErrorLineNew()
            raw {
                byte* out = Ptr<byte>(&said)
                ErrorPut(out, "held ")
                ErrorNumber(out, ulong(std.HeldAtEnd()))
                ErrorPut(out, " bytes\n")
                ErrorSent(out)
            }

            sys.Exit(0)

        """),
        .. more]);

    /// <summary>
    /// Holds a program that takes its rounds from <c>args.Count</c>, built by stage 1 and by this compiler behind the count, to what it prints
    /// with one argument, <paramref name="printed"/>, and to as many bytes held at its end after twice the rounds (issue K1046): a block of 16
    /// bytes kept in each round is seen, which the count's limit shows from some 220000 bytes a round on. <paramref name="allow"/> is stage 1's
    /// arguments, whose grants go to this compiler too.
    /// </summary>
    private void HeldAlike(List<string> printed, string text, string name, params string[] allow) => HeldAlike(ran => Assert.Equal(printed, ran), text, name, allow);

    /// <summary>As the form with the lines, what the program printed held to what is expected of it by <paramref name="check"/>, for each compiler's program.</summary>
    private void HeldAlike(Action<List<string>> check, string text, string name, params string[] allow)
    {
        check(BuiltAndRun(text, name, TellsHeld.Value, Twice, allow));
        string[] grants = [.. allow.Zip(allow.Skip(1)).Where(p => p.First == "--allow").Select(p => p.Second)];
        check(BuiltByCSharp(text, name, TellsHeld.Value, Twice, grants));
    }

    /// <summary>A program whose loop runs 300 rounds with the rounds of <see cref="HeldAlike(List{string}, string, string, string[])"/> in their place.</summary>
    private static string OfRounds(string text)
    {
        var made = text.Replace("while round < 300 {", "while round < args.Count * 300 {", StringComparison.Ordinal);
        Assert.NotEqual(text, made);
        return made;
    }

    /// <summary>
    /// What a program of <see cref="TellsHeld"/> printed with one argument on the threads its build gives, and behind it the bytes it holds with
    /// one argument and with two where they differ or one of them is missing, both on one thread, where the number is the same from run to run:
    /// on more, which thread kept what for its reuse moves it by some thousand bytes.
    /// </summary>
    private static List<string> Twice(string executable)
    {
        var (printed, _) = Told(executable, null, "x");
        var (_, once) = Told(executable, "1", "x");
        var (_, twice) = Told(executable, "1", "x", "x");
        return once == twice && once != Missing ? printed : [.. printed, $"after its rounds {once}, after twice as many {twice}"];

        static (List<string> Printed, string Held) Told(string executable, string? threads, params string[] given)
        {
            var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = threads };
            var (code, output, error) = Processes.Capture(executable, given, Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment);
            var lines = Ran((code, Toolchain.Lines(output), error));
            const string held = "err: held ";
            return lines[^1].StartsWith(held, StringComparison.Ordinal) ? (lines[..^1], lines[^1][held.Length..]) : (lines, Missing);
        }
    }

    /// <summary>What <see cref="Twice"/> says of a run whose error stream does not end in the bytes held.</summary>
    private const string Missing = "no number";

    /// <summary>
    /// The comparison of <see cref="HeldAlike(List{string}, string, string, string[])"/> can fail (issue K1046): where the allocator keeps each
    /// block of more than 2000 bytes, a program that makes and drops a list of 600 numbers in each round holds more after twice the rounds,
    /// though it prints the same and stays far below the count's limit, and a program that writes no number is told too.
    /// </summary>
    [Fact]
    public void A_block_kept_in_each_round_shows_in_the_bytes_held_after_twice_the_rounds()
    {
        const string text = """
            mut total = 0
            mut round = 0
            while round < args.Count * 300 {
                mut xs = List<int>()
                for i in 0..<600 {
                    xs.Add(i)
                }

                total = total + xs.Count
                round = round + 1
            }

            print(total)

            """;
        List<string> printed = ["exit 0", "out: 180000"];
        HeldAlike(printed, text, "held-alike");
        const string free = "pub void Free(byte* p, long size) {\n";
        var keeps = TellingHeld(("std/std.kz", free, free + "    if size > 2000 {\n        return\n    }\n\n"));
        foreach (var ran in new[] { BuiltAndRun(text, "held-kept", keeps, Twice, []), BuiltByCSharp(text, "held-kept", keeps, Twice, []) })
        {
            Assert.Equal(printed, ran[..^1]);
            var numbers = Regex.Match(ran[^1], "^after its rounds ([0-9]+) bytes, after twice as many ([0-9]+) bytes$");
            Assert.True(numbers.Success && long.Parse(numbers.Groups[2].Value, CultureInfo.InvariantCulture) - long.Parse(numbers.Groups[1].Value, CultureInfo.InvariantCulture) >= 300 * 2000, ran[^1]);
        }

        Assert.Equal([.. printed, $"after its rounds {Missing}, after twice as many {Missing}"], BuiltByCSharp(text, "held-untold", ListTests.Bytes(), Twice, []));
    }

    /// <summary>This compiler's program, a test build with the runtime given, and its run as <see cref="Run"/> runs a case.</summary>
    private List<string> BuiltByCSharp(string text, string name, CheckedRuntime runtime) => BuiltByCSharp(text, name, runtime, executable => Ran(Toolchain.Run(executable)), []);

    /// <summary>As the form without it, the program run by <paramref name="run"/>, given the path of its executable, with the grants given.</summary>
    private List<string> BuiltByCSharp(string text, string name, CheckedRuntime runtime, Func<string, List<string>> run, string[] grants)
    {
        var compilation = Builder.Compile(SourceText.FromString(name + ".kz", text), grants, runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return run(stage1.Toolchain.Build(compilation.Program, "kurz-" + name));
    }

    /// <summary> Stage 1 joins its module to a runtime's text that names no object, the first form of <c>kurz runtime-ir</c> and its own, and links it to
    /// the object a text names, the second form's (section 2): both programs of one file run as this compiler's program of it, the trace below the error
    /// line included, which on Linux names the frames of the program's function and of <c>main</c> at their lines, read from the line tables of stage 1's
    /// module (section 6).
    /// </summary>
    [Fact]
    public void Stage_1_joins_a_runtime_text_without_an_object_and_links_the_object_a_text_names_and_both_run_as_this_compiler_s_program()
    {
        const string source = "data P(int X, string Y)\nprint(P(-1, \"b\"))\nprint(\"a\" == \"a\")\n\nint Down(int n) {\n    if n == 0 {\n        return 1 / n\n    }\n\n"
            + "    return Down(n - 1) + 1\n}\n\nprint(Down(3))\n";
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-joined-linked");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "program.kz"), source);
            var joined = Path.Combine(directory, "runtime-joined.ll");
            using (var error = new StringWriter())
            {
                Assert.True(Command.Run(["runtime-ir", "-o", joined], TextWriter.Null, error) == 0, error.ToString());
            }

            Assert.DoesNotContain(Toolchain.Lines(File.ReadAllText(joined)).Take(5), l => l.StartsWith("; object: ", StringComparison.Ordinal));
            Assert.Equal($"; object: {Digest(stage1.TestObject)} {stage1.TestObject}", File.ReadAllLines(stage1.TestIr)[4]); // a line without its CR: the IR ends its lines in CRLF on Windows
            var compilation = Builder.Compile(SourceText.FromString("program.kz", source), [], stage1.Toolchain.Runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var executable = stage1.Toolchain.Build(compilation.Program, "kurz-joined-linked");
            var theirs = Ran(Toolchain.Run(executable, null));
            Toolchain.Remove([Path.GetDirectoryName(executable)!]);
            List<string> Stage1Run(string runtime, string name)
            {
                var program = Path.Combine(directory, OperatingSystem.IsWindows() ? name + ".exe" : name);
                var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", "program.kz", "--runtime", runtime, "-o", program], directory, BuildLimit);
                return built != 0 ? [$"stage 1 did not build it: exit {built}", .. Toolchain.Lines(refused)] : Ran(Toolchain.Run(program, null));
            }

            Assert.Equal(theirs, Stage1Run(joined, "joined"));
            // the text that stage 1 writes without an object holds every function whole, and none but the system's `main` under a name another module sees
            var own = Path.Combine(directory, "runtime-own.ll");
            var ended = Narrowly(stage1.Executable, ["runtime-ir", "-o", own], directory, BuildLimit);
            Assert.True(ended == (0, "", ""), $"exit {ended.Code}, {ended.Output}{ended.Error}");
            var lines = File.ReadAllLines(own);
            Assert.Equal(File.ReadAllLines(joined)[..4].Select(l => l.Split(' ')[1]), lines[..4].Select(l => l.Split(' ')[1]));
            Assert.StartsWith("define i32 @main(", Assert.Single(lines, l => l.StartsWith("define ", StringComparison.Ordinal) && !l.StartsWith("define internal ", StringComparison.Ordinal)), StringComparison.Ordinal);
            Assert.Equal(theirs, Stage1Run(own, "own"));
            Assert.Equal(theirs, Stage1Run(stage1.TestIr, "linked"));
            Assert.Equal("err: error: divide-by-zero at program.kz:7", theirs.Single(l => l.StartsWith("err: error: ", StringComparison.Ordinal)));
            Assert.Equal(OperatingSystem.IsLinux(), theirs.Contains("err:   at Down in program.kz:7") && theirs.Contains("err:   at main in program.kz:13"));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary> Stage 1 refuses, before clang links it, an object that is not the one the runtime's text names: the line <c>; object:</c>
    /// names the SHA-256 of the object's bytes, which stage 1 compares before each link, as rustc refuses a crate another release of it built
    /// (E0514; assumed: the digest and its check; issue
    /// 39). A release build's object written to the path a test build's text names is refused
    /// so, and an object that is gone; the positive control, the text's own object, builds the program.
    /// </summary>
    [Fact]
    public void Stage_1_refuses_an_object_that_is_not_the_one_the_runtime_s_text_names()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-object-named");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "program.kz"), "print(1)\n");
            var text = Path.Combine(directory, "runtime-test.ll");
            var objectPath = Path.Combine(directory, OperatingSystem.IsWindows() ? "runtime-test.obj" : "runtime-test.o");
            using (var error = new StringWriter())
            {
                Assert.True(Command.Run(["runtime-ir", "-o", text, "--object", objectPath], TextWriter.Null, error) == 0, error.ToString());
            }

            var program = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            List<string> Build()
            {
                var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", "program.kz", "--runtime", text, "-o", program], directory, BuildLimit);
                return built != 0 ? [$"stage 1 did not build it: exit {built}", .. Toolchain.Lines(refused)] : Ran(Toolchain.Run(program));
            }

            Assert.Equal(["exit 0", "out: 1"], Build());
            const string refusal = "error: the runtime's object is not the one its IR names";
            const string help = "  help: write the runtime's IR and its object again with kurz runtime-ir --object";
            File.Copy(stage1.ReleaseObject, objectPath, overwrite: true);
            Assert.Equal(["stage 1 did not build it: exit 1", refusal, $"  note: {objectPath} is not the object whose SHA-256 the IR names", help], Build());
            File.Delete(objectPath);
            var gone = Build();
            Assert.Equal(["stage 1 did not build it: exit 1", refusal], gone.Take(2));
            Assert.StartsWith($"  note: {objectPath} cannot be read: ", gone[2], StringComparison.Ordinal);
            Assert.Equal(help, gone[^1]);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    [Fact]
    public void Stage_1_s_own_tests_pass_under_kurz_test()
    {
        // from the root, where the tests of the gathered programs find `compiler/programs/` and the library
        var (code, written, error) = CommandTests.KurzWithin(OwnTestsLimit, CorpusTests.Root, "test", Path.Combine(CorpusTests.Root, Stage1.SourcePath));
        var lines = Toolchain.Lines(written);
        Assert.Equal("", error);
        Assert.True(code == 0, PackageTests.FailedTests(written)); // names the test that failed, among a thousand
        Assert.NotEmpty(lines);
        Assert.Matches("^([1-9][0-9]*) tests: \\1 passed, 0 failed, 0 not run$", lines[^1]);
    }

    /// <summary>
    /// Section 2 (issue 31): <c>stage1 ir</c> writes the IR of the module stage 1 makes of a program, nothing joined or linked to it,
    /// which is what <c>stage1 build</c> hands clang where the runtime's text names an object; it refuses a command line without a file,
    /// with <c>--std</c> and no <c>--runtime</c> or with <c>--target</c> beside one, without <c>-o</c> or with a <c>--folder</c> that has no name or a <c>--std</c> that names no file with its usage, and a text <c>kurz runtime-ir</c> did not write with the lines of
    /// the failure, as <c>stage1 build</c> does (the command and its spelling <i>(assumed)</i>).
    /// </summary>
    [Fact]
    public void Stage_1_ir_writes_the_ir_of_its_module_and_refuses_a_command_line_or_a_text_it_cannot_take()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-ir");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "program.kz"), "print(1)\n");
            var output = Path.Combine(directory, "program.ll");
            Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, ["ir", "program.kz", "--runtime", stage1.TestIr, "-o", output], directory, CheckLimit));
            var ir = Toolchain.Lines(File.ReadAllText(output));
            Assert.Contains(ir, l => l.StartsWith("define void @kz.main() ", StringComparison.Ordinal));
            Assert.Contains(ir, l => l.StartsWith("declare void @\"rt.common.Print.", StringComparison.Ordinal));
            Assert.DoesNotContain(ir, l => l.StartsWith("; build: ", StringComparison.Ordinal) || l.StartsWith("define i32 @main(", StringComparison.Ordinal));
            string[][] lacking = [["ir", "--runtime", stage1.TestIr, "-o", output], ["ir", "program.kz", "--target", "linux-arm64", "--runtime", stage1.TestIr, "-o", output], ["ir", "program.kz", .. Std, "-o", output], ["ir", "program.kz", "--runtime", stage1.TestIr], ["ir", "--folder", "=program.kz", "program.kz", "--runtime", stage1.TestIr, "-o", output], ["ir", "program.kz", "--runtime", stage1.TestIr, "-o", output, "--std"]];
            foreach (var words in lacking)
            {
                var (code, written, error) = Processes.Capture(stage1.Executable, words, directory, CheckLimit);
                Assert.Equal((1, ""), (code, written));
                Assert.Equal(Command.Usage, error);
            }

            File.WriteAllText(Path.Combine(directory, "other.ll"), "define void @f() {\n}\n");
            var (refusedCode, refusedOut, refused) = Processes.Capture(stage1.Executable, ["ir", "program.kz", "--runtime", "other.ll", "-o", output], directory, CheckLimit);
            Assert.Equal((1, ""), (refusedCode, refusedOut));
            Assert.Equal(
                ["error: the runtime's IR is not what kurz runtime-ir writes", "  note: its first lines are not `; build:`, `; clang:`, `; options:` and `; names:`", "  help: write it with kurz runtime-ir"],
                Toolchain.Lines(refused));
            var (overCode, _, over) = Processes.Capture(stage1.Executable, ["ir", "program.kz", "--runtime", stage1.TestIr, "-o", "program.kz"], directory, CheckLimit);
            Assert.Equal(1, overCode);
            Assert.Equal("error: the IR would be written over its source", Toolchain.Lines(over)[0]);
            Assert.Equal("print(1)\n", File.ReadAllText(Path.Combine(directory, "program.kz")));
            File.WriteAllText(Path.Combine(directory, "library.kz"), "pub class Uri\n");
            var (libraryCode, _, library) = Processes.Capture(stage1.Executable, ["ir", "program.kz", "--std", "library.kz", "--runtime", stage1.TestIr, "-o", "library.kz"], directory, CheckLimit);
            Assert.Equal(1, libraryCode);
            Assert.Equal("error: the IR would be written over its source", Toolchain.Lines(library)[0]);
            Assert.Equal("pub class Uri\n", File.ReadAllText(Path.Combine(directory, "library.kz")));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// F5, F10 (issue K904): the files <c>stage1 build</c> is given are one program: a function stands in another file than its call, the
    /// line of a raise and each frame of its trace name their own file, an error names the file it stands in, and a second file with
    /// top-level code is <c>second-top-level</c>; an output that is any of the sources is refused, and that source stays as it was.
    /// </summary>
    [Fact]
    public void Stage_1_builds_the_files_it_is_given_into_one_program()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-files");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "half.kz"), "// a line\nint Half(int n) {\n    return 8 / n\n}\n");
            File.WriteAllText(Path.Combine(directory, "start.kz"), "\n\n\n\n\nprint(Half(2))\nprint(Half(0))\n");
            File.WriteAllText(Path.Combine(directory, "second.kz"), "\nprint(1)\n");
            File.WriteAllText(Path.Combine(directory, "wrong.kz"), "int Wrong() {\n    return missing\n}\n");
            var program = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            string[] Words(params string[] files) => ["build", .. files, "--runtime", stage1.TestIr, "-o", program];
            Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, Words("half.kz", "start.kz"), directory, CheckLimit));
            var (code, written, error) = Processes.Capture(program, [], directory, CheckLimit);
            Assert.Equal((1, "4"), (code, written.Trim()));
            string[] frames = OperatingSystem.IsLinux() ? ["  at Half in half.kz:3", "  at main in start.kz:7"] : [];
            Assert.Equal(["error: divide-by-zero at half.kz:3", .. frames], Toolchain.Lines(error));

            var (secondCode, _, second) = Processes.Capture(stage1.Executable, Words("half.kz", "start.kz", "second.kz"), directory, CheckLimit);
            Assert.Equal(1, secondCode);
            Assert.StartsWith("second.kz:2: second-top-level: the program starts at line 6 of start.kz, ", second, StringComparison.Ordinal);
            var (wrongCode, _, wrong) = Processes.Capture(stage1.Executable, Words("half.kz", "start.kz", "wrong.kz"), directory, CheckLimit);
            Assert.Equal(1, wrongCode);
            Assert.StartsWith("wrong.kz:2: unknown-name: ", wrong, StringComparison.Ordinal);

            var (overCode, _, over) = Processes.Capture(stage1.Executable, ["build", "half.kz", "start.kz", "--runtime", stage1.TestIr, "-o", "start.kz"], directory, CheckLimit);
            Assert.Equal(1, overCode);
            Assert.Equal("error: the executable would be written over its source", Toolchain.Lines(over)[0]);
            Assert.Equal("\n\n\n\n\nprint(Half(2))\nprint(Half(0))\n", File.ReadAllText(Path.Combine(directory, "start.kz")));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Section 2 (issue 31): stage 1 reads its own source whole, so that it can build itself; a construct its source takes up that
    /// stage 1 does not read, or an error it finds there, fails this test with the line where stage 1 stopped, and work on the main thread's own
    /// stack ends it (Narrowly).
    /// </summary>
    [Fact]
    public void Stage_1_reads_its_own_source_whole()
    {
        // `ir` and not `check`, which reads each file it is given as a program of its own
        var output = Path.Combine(stage1.Toolchain.Directory, "stage1-source.ll");
        try
        {
            var (code, written, error) = Narrowly(stage1.Executable, ["ir", .. Std, Stage1.Folder, "--runtime", stage1.TestIr, "-o", output], CorpusDirectory, CheckLimit);
            Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not read its own source whole: exit {code}, {written}{error}");
        }
        finally
        {
            File.Delete(output);
        }
    }

    /// <summary>
    /// Issue K958: stage 1 checks 500 of a construct inside one another, or in a chain, each a level of its recursion, on the stack its command
    /// has for itself (<c>CompilerRun</c>), whatever the main thread's is (Narrowly). A call took the most, some 55 KiB a level on x86-64 Linux,
    /// so that 500 take less than half of the 64 MiB there and leave the rest to a system whose frames are larger.
    /// </summary>
    [Theory]
    [InlineData("a chain of `else if`", "if n == # {\n    print(#)\n} else ", "{\n    n = n + 1\n}\n", "")]
    [InlineData("`if`", "if n < 100 + # {\n", "n = n + 1\n", "}\n")]
    [InlineData("`else`", "if n > 100 + # {\n} else {\n", "n = n + 1\n", "}\n")]
    [InlineData("`while`", "while n < 100 + # {\n", "n = n + 1\n", "}\n")]
    [InlineData("`for`", "for i# in 0..<1 {\n", "n = n + 1\n", "}\n")]
    [InlineData("`match`", "match n {\n# => {\n", "n = n + 1\n", "}\nelse => {}\n}\n")]
    [InlineData("`raw`", "raw {\n", "n = n + 1\n", "}\n")]
    [InlineData("sums in parentheses", "(n + ", "n", ")", "n = ", "\n")]
    [InlineData("calls", "Next(", "n", ")", "n = ", "\n")]
    [InlineData("generic calls", "Same(", "n", ")", "n = ", "\n")]
    [InlineData("calls of a member", ".Up()", ".Get()", "", "n = Climb(n)", "\n")]
    [InlineData("list literals", "[", "n", "]", "n = ", ".Count\n")]
    public void Stage_1_checks_500_of_a_construct_inside_one_another_on_a_stack_of_its_own(string construct, string open, string inner, string close, string before = "", string after = "")
    {
        const int Levels = 500;
        const string Head = "int Next(int one) => one + 1\n\nT Same<T>(T one) => one\n\nclass Climb(int N) {\n    pub Climb Up() => Climb(N + 1)\n\n    pub int Get() => N\n}\n\nmut n = args.Count\n";
        var file = Path.Combine(stage1.Toolchain.Directory, "nested.kz");
        try
        {
            var opened = string.Concat(Enumerable.Range(0, Levels).Select(i => open.Replace("#", $"{i}", StringComparison.Ordinal)));
            File.WriteAllText(file, $"{Head}{before}{opened}{inner}{string.Concat(Enumerable.Repeat(close, Levels))}{after}print(n)\n");
            var (code, written, error) = Narrowly(stage1.Executable, ["check", "--allow", "raw", "--runtime", stage1.TestIr, .. Std, file], CorpusDirectory, CheckLimit);
            Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not check {Levels} of {construct}: exit {code}, {written}{error}");
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Issue K958 and U25: a crash of stage 1 ends the command with the crash's own line and the trace of the code that crashed, though that code runs in an
    /// actor (<c>CompilerRun</c>): here a <c>stack-overflow</c>, by more calls inside one another than its stack holds. On Linux alone, since Windows
    /// ends a process whose stack overflows with no line.
    /// </summary>
    [Fact]
    public void A_crash_of_stage_1_ends_it_with_its_own_line_and_trace()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        const int Levels = 8000;
        var file = Path.Combine(stage1.Toolchain.Directory, "overflow.kz");
        try
        {
            File.WriteAllText(file, $"int Next(int n) => n + 1\n\nprint({string.Concat(Enumerable.Repeat("Next(", Levels))}0{string.Concat(Enumerable.Repeat(")", Levels))})\n");
            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", "--runtime", stage1.TestIr, .. Std, file], CorpusDirectory, CheckLimit);
            Assert.Equal((1, ""), (code, written));
            Assert.Matches("^error: stack-overflow at compiler/kz/[a-z-]+[.]kz:[0-9]+\n  at [A-Z][A-Za-z]+ in compiler/kz/[a-z-]+[.]kz:[0-9]+\n", error);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Issue K958: what reads code in an actor of its own, the maker of the case files (<c>CaseMaker</c>) and that of the samples of documentation
    /// (<c>SampleMaker</c>), has a stack as large as the command's: a case and a sample with 256 calls inside one another pass, which overflow the
    /// 2 MiB of an actor without the clause (U1). The file of the sample stands alone, since a folder's files are read by the maker of cases.
    /// </summary>
    [Fact]
    public void Stage_1_tests_a_case_and_a_sample_with_256_calls_inside_one_another()
    {
        var calls = $"{string.Concat(Enumerable.Repeat("Next(", 256))}0{string.Concat(Enumerable.Repeat(")", 256))}";
        var directory = Directory.CreateTempSubdirectory("kurz-stage1-deep-").FullName;
        try
        {
            var cases = Directory.CreateDirectory(Path.Combine(directory, "cases")).FullName;
            File.WriteAllText(Path.Combine(cases, "deep.kz"), $"// expect: output\n// | 256\n\nint Next(int n) => n + 1\n\nprint({calls})\n");
            File.WriteAllText(Path.Combine(directory, "sample.kz"), $"/// ```\n/// check {calls} == 256\n/// ```\npub int Next(int n) => n + 1\n");
            foreach (var (path, line) in new[] { (cases, "test \"deep.kz\" ... ok\n"), (Path.Combine(directory, "sample.kz"), "test \"Next (line 1)\" ... ok\n") })
            {
                var (code, written, error) = Tested(Path.Combine(directory, "cache"), null, [path], directory);
                Assert.Equal((0, line + "1 test: 1 passed, 0 failed, 0 not run\n", ""), (code, written.ReplaceLineEndings("\n"), error));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Issue K1159: an argument of a generic call is asked for its type once, and so are the operand of <c>-</c>, <c>~</c> and <c>*</c> and the
    /// left side of <c>??</c>, and the way before an index of a <c>mut</c> call (M4), since the answer asks the same of what stands inside. Asked twice at each level, 40 inside one another have no
    /// end; asked once they take some 30 ms, and the window is <see cref="CheckLimit"/>.
    /// </summary>
    [Theory]
    [InlineData("Same(", "n", ")", "", "")]
    [InlineData("Same(Box(", "n", ").Item)", "", "")]
    [InlineData("Same(Holder(", "n", ").Item)", "", "")]
    [InlineData("Same(-", "n", ")", "", "")]
    [InlineData("Same(~", "hidden", ")", "", "")]
    [InlineData("(", "end", ".Up() ?? end)", "Same(", ")")]
    [InlineData("(*", "first", ").Next", "Same((*", ").Id)")]
    [InlineData("", "tree", ".Kids[0]", "", ".Up()")]
    public void Stage_1_asks_each_of_40_levels_of_an_expression_for_its_type_once(string open, string inner, string close, string before, string after)
    {
        const string Head = "T Same<T>(T one) => one\n\ndata Box<T>(T Item)\n\nclass Holder<T>(T Item)\n\ndata Node(int Id, Node* Next)\n\n"
            + "data Way(int Left) {\n    pub Way? Up() => Left > 0 ? Way(Left - 1) : null\n}\n\n"
            + "data Tree(int N, List<Tree> Kids) {\n    pub mut int Up() {\n        N = N + 1\n        return N\n    }\n}\n\n"
            + "n = args.Count\nhidden = Secret(n)\nend = Way(n)\nmut tree = Tree(n, [])\n"
            + "raw {\n    mut node = Node(n, null)\n    node.Next = &node\n    first = &node\n";
        const int Levels = 40;
        var file = Path.Combine(stage1.Toolchain.Directory, "asked-once.kz");
        try
        {
            var nest = $"{before}{string.Concat(Enumerable.Repeat(open, Levels))}{inner}{string.Concat(Enumerable.Repeat(close, Levels))}{after}";
            File.WriteAllText(file, $"{Head}    kept = [{nest}]\n    print(kept.Count + node.Id + (*first).Id)\n}}\nprint([hidden].Count + Same(n) + end.Left + tree.Up())\n");
            string[] words = ["check", "--allow", "raw", "--runtime", stage1.TestIr, .. Std, file];
            var (code, written, error) = Processes.Capture(stage1.Executable, words, CorpusDirectory, CheckLimit);
            Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not check {Levels} of `{open}{inner}{close}`: exit {code}, {written}{error}");
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// T33: stage 1 answers <c>T.Fields.Count(...)</c> of a type once, and reads the condition of a count once for each field. A condition holds
    /// a count of its own here, 14 inside one another over a type of one field: read twice at each level, they take some 45 s and twice that
    /// with each level more; read once, some 10 ms.
    /// </summary>
    [Fact]
    public void Stage_1_reads_the_condition_of_a_count_of_fields_once()
    {
        const int Levels = 14;
        var file = Path.Combine(stage1.Toolchain.Directory, "counted-once.kz");
        try
        {
            var open = string.Concat(Enumerable.Range(1, Levels).Select(i => $"T.Fields.Count(f{i} => "));
            File.WriteAllText(file, $"data One(int A)\n\nint Deep<T>(T x) {{\n    return {open}f{Levels}.Name == \"A\"{string.Concat(Enumerable.Repeat(") == 1", Levels - 1))})\n}}\n\nprint(Deep(One(1)))\n");
            var clock = Stopwatch.StartNew();
            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", "--runtime", stage1.TestIr, .. Std, file], CorpusDirectory, CheckLimit);
            Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not check {Levels} counts inside one another: exit {code}, {written}{error}");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"stage 1 took {clock.Elapsed.TotalSeconds:F1} s for {Levels} counts inside one another");
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Issue K1391: the time of a check grows as the program does. Each new type asked every type before it for its number, each class and actor went
    /// over all functions of the program for its own, each call of a method over all types, and each query over the text of the function around it, so
    /// that this program of 8,000 classes, 2,000 actors and 1,000 queries took 27 s, where it takes 1.5 now. Windows checks an eighth of it, which
    /// says that such a program is read there and not how long it takes.
    /// </summary>
    [Fact]
    public void Stage_1_checks_a_program_of_many_classes_actors_and_queries_in_a_time_that_grows_as_it_does()
    {
        var classes = OperatingSystem.IsWindows() ? 1000 : 8000;
        var file = Path.Combine(stage1.Toolchain.Directory, "many-declarations.kz");
        const string Body = "(int start) {\n    mut int count = start\n    pub int Next() {\n        count = count + 1\n        return count\n    }\n}\n";
        try
        {
            var declared = string.Concat(Enumerable.Range(0, classes).Select(i => $"class C{i}{Body}print(C{i}({i}).Next())\n"))
                + string.Concat(Enumerable.Range(0, classes / 4).Select(i => $"actor A{i}{Body}"));
            var asked = string.Concat(Enumerable.Range(0, classes / 8).Select(i => $"    print(from x in xs where x > {i} count)\n"));
            File.WriteAllText(file, $"{declared}void Asked(List<int> xs) {{\n{asked}}}\nAsked([1, 2, 3])\n");
            var clock = Stopwatch.StartNew();
            var (code, written, error) = Processes.Capture(stage1.Executable, ["check", "--runtime", stage1.TestIr, .. Std, file], CorpusDirectory, CheckLimit);
            Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not check {classes} classes: exit {code}, {written}{error}");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"stage 1 took {clock.Elapsed.TotalSeconds:F1} s for a program of {classes} classes");
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// F10 (issue 31): stage 1 reads each file of <c>runtime/</c> whole, <c>runtime/common/</c> with the files of each target as its folder
    /// <c>sys</c> and <c>std/std.kz</c> as its folder <c>std</c>; a construct a file takes up that stage 1 does not read fails this test with the
    /// line where it stopped.
    /// </summary>
    [Fact]
    public void Stage_1_reads_every_file_of_the_runtime_with_the_folders_it_uses()
    {
        string Runtime(params string[] parts) => Path.Combine([CorpusTests.Root, "runtime", .. parts]);
        string[] grants = ["--allow", "raw", "--allow", "native"];
        foreach (var system in (string[])["linux", "windows"])
        {
            foreach (var processor in (string[])["x86-64", "arm64"])
            {
                string[] sys = [Runtime(system, $"{system}.kz"), Runtime(system, processor, $"{processor}.kz")];
                string[] folders = [.. sys.SelectMany(f => (string[])["--folder", $"sys={f}"]), "--folder", $"std={Path.Combine(CorpusTests.Root, "std", "std.kz")}"];
                foreach (var file in (string[])[.. sys, Runtime("common", "runtime.kz")])
                {
                    string[] words = ["check", .. grants, .. file.EndsWith("runtime.kz", StringComparison.Ordinal) ? folders : [], "--runtime", stage1.TestIr, file];
                    var (code, written, error) = Processes.Capture(stage1.Executable, words, CorpusDirectory, CheckLimit);
                    Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not read {file} for {system} on {processor}: exit {code}, {written}{error}");
                }
            }
        }
    }

    /// <summary>
    /// F9 and F10 (issue 47): stage 1 reads the folders inside a project as namespaces, whose names a file reaches by its <c>use</c> lines and as
    /// <c>util.Trim</c>, in a hole of a string too, two folders of one name apart by <c>as</c>; a text of the running program and its trace name a
    /// declaration without its folder; and neither a folder with a <c>project.kz</c> of its own nor one whose name starts with a dot is read.
    /// </summary>
    [Fact]
    public void Stage_1_reads_the_folders_inside_a_project_as_namespaces()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-inner");
        var shop = Path.Combine(directory, "shop");
        try
        {
            foreach (var (name, text) in new[]
            {
                ("project.kz", ""),
                ("main.kz", """
                    use shapes as s
                    use text
                    use a/util
                    use b/util as other

                    data Row(Word Of, int Count)

                    string Trim(string one) => "own {one}"

                    double Area(s.Any a) => match a {
                        s.Circle c => c.R
                        s.Square => 1.0
                    }

                    string Found(int n) {
                        c = s.Find(n) else {
                            s.NotThere e => return "nothing: {e}"
                        }
                        return "{c.R}"
                    }

                    class Round(double r) : s.Base {
                        pub override double Area() => r * 2.0
                    }

                    Word w = text.Word("one")
                    print(Row(w, 2))
                    print("{Trim(" x ")} {text.Trim(" x ")} {util.Trim(" x ")} {other.Trim(" x ")}")
                    print(text.Word("a") == Word("a"))
                    print("{Area(s.Circle(3.0)) + Area(s.Square(3.0))} {Found(0)} {Found(1)} {s.Told(s.Colour.Red)}")
                    print([s.Circle(1.0)])
                    print(Round(2.0).Told())
                    print("a::b")

                    string Reason(int which) {
                        v = attempt { text.Tears(which) } else {
                            Crashed c => return "{c.Reason}"
                        }
                        return "{v}"
                    }

                    print("{Reason(0)} {Reason(1)}")
                    print(Reason(2))
                    print(text.Trim(""))
                    """),
                ("text/words.kz", """
                    pub data Word(string Text)

                    string Mark() => "!"

                    pub string Trim(string s) {
                        if s == "" {
                            throw "no text"
                        }

                        return "{s.Trim()}{Mark()}"
                    }

                    data Worn(int Page)

                    int Below(int n) requires n < 1 => n

                    actor Counter {
                        pub int Next() {
                            throw "no number"
                        }
                    }

                    pub int Tears(int which) {
                        if which == 0 {
                            throw Worn(3)
                        }

                        return which == 1 ? (spawn Counter()).Next() : Below(which)
                    }
                    """),
                ("a/util/trim.kz", "use text\n\npub string Trim(string s) => \"a {text.Trim(s)}\"\n"),
                ("b/util/more.kz", "string Mark() => \"mark of b\"\n"),
                ("b/util/trim.kz", "pub string Trim(string s) => \"b {Mark()}\"\n"),
                ("shapes/shapes.kz", """
                    pub union Any(Circle, Square)

                    pub data Circle(double R)

                    pub data Square(double A)

                    pub enum Colour { Red, Green }

                    pub data NotThere

                    pub Circle | NotThere Find(int n) {
                        if n == 0 {
                            return NotThere
                        }

                        return Circle(2.0)
                    }

                    pub string Told(Colour c) => "{c}"

                    pub class Base() {
                        pub virtual double Area() => 1.0

                        pub string Told() => "told {Area()}"
                    }
                    """),
                (".kept/x.kz", "no source"),
                ("other/project.kz", ""),
                ("other/x.kz", "no source"),
                ("other/deep/x.kz", "no source"),
            })
            {
                var path = Path.Combine(shop, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }

            FolderTests.Link(shop);
            var (code, output, error) = Processes.Capture(stage1.Executable, ["run", "--runtime", stage1.TestIr, "--std", Path.Combine(CorpusTests.Root, "std", "std.kz"), "shop"], directory, BuildLimit,
                new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = Path.Combine(directory, "cache"), ["HOME"] = "" });
            Assert.Equal((1, "Row { Of = Word { Text = one }, Count = 2 }\nown  x  x! a x! b mark of b\ntrue\n4 nothing: NotThere 2 Red\n[Circle { R = 1 }]\ntold 4\na::b\n"
                + "Worn { Page = 3 } RuntimeError { Kind = CalleeCrashed, Detail =  }\nRuntimeError { Kind = ContractFailed, Detail = requires of Below: n < 1 (2 < 1) }\n"), (code, output));
            Assert.EndsWith("error: thrown at shop/text/words.kz:7:\nno text\n" + (OperatingSystem.IsLinux() ? "  at Trim in shop/text/words.kz:7\n  at main in shop/main.kz:44\n" : ""), error, StringComparison.Ordinal);
            Assert.Contains(" Error Counter{", error, StringComparison.Ordinal); // a log entry's category, and what crashed
            Assert.DoesNotContain("\u0001", error, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// F10, J1 (issue K1384): stage 1 reads the programs of <see cref="FolderTests.KeywordsOfOtherFiles"/>, whose files use the keywords that others
    /// of them declare, as this compiler does: each prints the same, its test passes, and each error stands at the same line with the same id. A use in a
    /// folder inside the project that names a variable of the template for its block, where the template reads a declaration of the project's own folder without
    /// <c>pub</c> or uses another keyword, is <c>not supported</c> in stage 1.
    /// </summary>
    [Fact]
    public void Stage_1_uses_the_keywords_of_the_other_files_of_a_program_as_this_compiler_does() => InPlaceOfFolders("stage1-keywords", "allow keywords\n", ran => HoldsToTable(ran, FolderTests.KeywordsOfOtherFiles));

    /// <summary>
    /// F9, F10 (issues K1390 and K1392): stage 1 reads the programs of <see cref="FolderTests.FormsInFolders"/> as this compiler does: what a folder inside the
    /// project declares, and what the files of another folder see of it.
    /// </summary>
    [Fact]
    public void Stage_1_reads_what_a_folder_inside_a_project_declares_as_this_compiler_does() =>
        InPlaceOfFolders("stage1-forms", "allow raw\nallow native\n", ran => HoldsToTable(ran, FolderTests.FormsInFolders));

    /// <summary>
    /// F20 (issue K1385): stage 1 gives each program of <see cref="InnerFunctionTests.Programs"/> the errors its lines name, of those in templates the
    /// first, since an error in one is told alone (issue 97), and what it builds of <see cref="InnerFunctionTests.Runs"/> prints what this compiler prints of it.
    /// </summary>
    [Fact]
    public void Stage_1_reads_a_function_a_block_declares_as_this_compiler_does() => InPlaceOfFolders("stage1-inner", "allow keywords\n", ran =>
    {
        foreach (var (name, text) in InnerFunctionTests.Programs)
        {
            var asked = InnerFunctionTests.Marked(text);
            var (code, _, error) = ran("check", [("main.kz", text)]);
            var said = Toolchain.Lines(error).Where(l => l.StartsWith("main.kz:", StringComparison.Ordinal)).Select(l => l.Split(": ")).Select(p => $"{p[0]}: {p[1]}");
            Assert.Equal((name, asked.Count == 0 ? 0 : 1, string.Join("\n", asked.Take(name == "templates" ? 1 : asked.Count).Select(a => $"main.kz:{a.Line}: {a.Id}"))), (name, code, string.Join("\n", said)));
        }

        foreach (var (name, text, prints) in InnerFunctionTests.Runs)
        {
            Assert.Equal((name, (0, prints + "\n", "")), (name, ran("run", [("main.kz", text)])));
        }
    });

    private delegate (int Code, string Output, string Error) RanFolder(string word, (string Name, string Text)[] files);

    /// <summary>Gives <paramref name="holds"/> a run of stage 1's command on a folder of these files with a <c>project.kz</c> of the grants, each in a folder of its own that goes at the end.</summary>
    private void InPlaceOfFolders(string name, string grants, Action<RanFolder> holds)
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, name);
        try
        {
            string[] own = ["--runtime", stage1.TestIr, "--std", Path.Combine(CorpusTests.Root, "std", "std.kz")];
            var variables = new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = Path.Combine(directory, "cache"), ["HOME"] = "" };
            var made = 0;
            holds((word, files) =>
            {
                var folder = Directory.CreateDirectory(Path.Combine(directory, $"p{made++}")).FullName;
                foreach (var (file, text) in files.Prepend(("project.kz", grants)))
                {
                    var path = Path.Combine(folder, file);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, text);
                }

                var (code, output, error) = Processes.Capture(stage1.Executable, [word, .. own], folder, BuildLimit, variables);
                return (code, output, error.Replace("./", "", StringComparison.Ordinal));
            });
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Holds stage 1 to a table of programs of several files: what each prints and that its tests pass, or its one error by its line, its id and its first words.</summary>
    private static void HoldsToTable(RanFolder ran, (string What, string Expected, (string Name, string Text)[] Files)[] table)
    {
        foreach (var (what, expected, files) in table)
        {
            if (!expected.EndsWith('\n'))
            {
                var refused = ran("check", files);
                Assert.True(refused.Code == 1 && Toolchain.Lines(refused.Error) is [var line] && line.StartsWith(expected, StringComparison.Ordinal), $"{what}: {refused}");
                continue;
            }

            Assert.Equal((0, expected, ""), ran("run", files));
            if (FolderTests.TestsIn(files) is > 0 and var tests)
            {
                var tested = ran("test", files);
                Assert.Equal((0, FolderTests.AllPassed(tests)), (tested.Code, tested.Output.TrimEnd().Split('\n')[^1]));
            }
        }
    }

    /// <summary>
    /// F10, S13 and S23 (issue 31): stage 1's command takes a folder that holds <c>project.kz</c> as one program of its <c>.kz</c> files, by the
    /// folder, by that file and by no name in it; <c>run</c> starts what it builds with every word after the first <c>--</c>, the command's
    /// streams and its exit code, outlives an interrupt, and leaves nothing in the cache folder; <c>exec</c> takes the program from the command line; <c>build</c>
    /// without <c>-o</c> writes the executable into the folder or beside the file; no command writes over a file it reads; and
    /// <c>--version</c>, which after <c>--</c> is a word of the program's, names the version and the clang <c>kurz --version</c> names.
    /// </summary>
    [Fact]
    public void Stage_1_builds_and_runs_a_folder_a_file_and_a_text_as_this_command_does()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-run");
        var shop = Path.Combine(directory, "shop");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(shop);
        try
        {
            var places = OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME";
            string[] own = ["--runtime", stage1.TestIr, "--std", Path.Combine(CorpusTests.Root, "std", "std.kz")];
            (int Code, string Output, string Error) Ran(string[] words, string? from = null, string? kept = null) =>
                Processes.Capture(stage1.Executable, words, from ?? directory, BuildLimit, new Dictionary<string, string?> { [places] = kept ?? cache, ["HOME"] = "" }, "in\n");
            File.WriteAllText(Path.Combine(shop, "project.kz"), "// the shop\n");
            File.WriteAllText(Path.Combine(shop, "b.kz"), "int Twice(int n) => n * 2\n");
            const string Start = "void | IoError | InvalidUtf8 Echo() {\n    for line in Stdin.Lines() {\n        print(\"[{line}]\")\n    }\n}\n\nprint(Twice(21))\nfor a in args {\n    print(a)\n}\n\nEcho() else { else => print(\"no\") }\neprint(\"told\")\nreturn 7\n";
            File.WriteAllText(Path.Combine(shop, "a.kz"), Start);
            var told = (7, "42\none\n--\ntwo words\n--version\n[in]\n", "told\n");
            string[] given = ["--", "one", "--", "two words", "--version"];
            Assert.Equal(told, Ran(["run", .. own, "shop", .. given]));
            Assert.Equal(told, Ran(["run", .. own, "shop/project.kz", .. given]));
            Assert.Equal(told, Ran(["run", .. own, .. given], shop));
            Assert.Equal((0, "3\n[a]\n", ""), Ran(["exec", .. own, "print(1 + 2)\nprint(args)", "--", "a"]));
            // the command is a message of an actor (CompilerRun), and one without a bound of its own ends after 5 seconds (U36), whatever it waits for
            Assert.Equal((0, "late\n", ""), Ran(["exec", .. own, "Environment.Sleep(5500ms)\nprint(\"late\")"]));
            if (OperatingSystem.IsLinux())
            {
                CommandTests.OutlivesAnInterrupt(stage1.Executable, ["exec", .. own, "while true {\n}"], cache);
            }

            Assert.True(Directory.Exists(Path.Combine(cache, "kurz"))); // where the runs had their places, none of which is left
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, "kurz")));

            // the places of both commands are of one kind: each removes one that the other left and keeps one that the other holds
            var root = Path.Combine(cache, "kurz");
            var separator = Regex.Escape(Path.DirectorySeparatorChar.ToString()) + "|/";
            var left = Directory.CreateDirectory(Path.Combine(root, "place-left")).FullName;
            File.WriteAllText(Path.Combine(left, Build.Place.LockName), Build.Place.Mark);
            Directory.CreateDirectory(Path.Combine(left, "inner", "deep"));
            File.WriteAllText(Path.Combine(left, "inner", "deep", "a"), "x");
            using (var held = Build.Place.Make(root))
            {
                var (code, written, error) = Ran(["exec", .. own, "print(Environment.Args()[0])\nnames = Directory.List(Path.GetDirectoryName(Environment.Args()[0])) else {\n    IoError => List<string>()\n}\nprint(names.Contains(\"lock\"))"]);
                Assert.Equal((0, ""), (code, error));
                var lines = Toolchain.Lines(written);
                Assert.Matches($"^{Regex.Escape(cache)}({separator})kurz({separator})place-[0-9a-f]{{32}}({separator})program", lines[0]);
                Assert.Equal("true", lines[1]);
                Assert.Equal([held.Directory], Directory.GetFileSystemEntries(root));
            }

            var start = new ProcessStartInfo(stage1.Executable) { WorkingDirectory = directory, RedirectStandardOutput = true };
            foreach (var word in (string[])["exec", .. own, "print(\"here\")\nEnvironment.Sleep(1h)"])
            {
                start.ArgumentList.Add(word);
            }

            start.Environment[places] = cache;
            using (var run = Process.Start(start)!)
            {
                Assert.Equal("here", run.StandardOutput.ReadLine());
                Build.Place.RemoveLeft(root);
                Assert.Single(Directory.GetFileSystemEntries(root)); // held
                run.Kill(entireProcessTree: true);
                run.WaitForExit();
            }

            Build.Place.RemoveLeft(root);
            Assert.Empty(Directory.GetFileSystemEntries(root));

            var end = OperatingSystem.IsWindows() ? ".exe" : "";
            Assert.Equal((0, "", ""), Ran(["build", .. own, "shop"]));
            Assert.Equal((7, "42\n", "told\n"), Processes.Capture(Path.Combine(shop, "shop" + end), [], directory, CheckLimit));
            File.WriteAllText(Path.Combine(directory, "one.two.kz"), "print(1)\n");
            Assert.Equal((0, "", ""), Ran(["build", .. own, "one.two.kz"]));
            Assert.Equal((0, "1\n", ""), Processes.Capture(Path.Combine(directory, "one.two" + end), [], directory, CheckLimit));

            void Refused(string[] words, string line, string? kept = null)
            {
                var (code, written, error) = Ran(words, kept: kept);
                Assert.Equal((1, ""), (code, written));
                Assert.Equal(line, Toolchain.Lines(error)[0]);
            }

            Refused(["build", .. own, "shop", "-o", "shop/./x/../a.kz"], "error: the executable would be written over its source");
            var climbing = $"../{Path.GetFileName(directory)}/shop/a.kz"; // out of the folder the command stands in and back
            Refused(["build", .. own, "shop", "-o", climbing], "error: the executable would be written over its source");
            Assert.Equal(Start, File.ReadAllText(Path.Combine(shop, "a.kz")));
            File.WriteAllText(Path.Combine(directory, "used.kz"), "pub int Two() => 2\n");
            Refused(["ir", .. own, "--folder", "used=./used.kz", "one.two.kz", "-o", "used.kz"], "error: the IR would be written over its source");
            Refused(["build", .. own, "one.two.kz", "-o", stage1.TestIr], "error: the executable would be written over the runtime's IR");
            Refused(["build", .. own, "one.two.kz", "-o", ""], "usage: kurz --version [--verbose]");
            var plain = Directory.CreateDirectory(Path.Combine(directory, "plain")).FullName;
            File.WriteAllText(Path.Combine(plain, "a.kz"), "int F() => 1\n");
            Refused(["run", .. own, "plain"], "error: no project.kz in the folder");
            File.WriteAllText(Path.Combine(plain, "project.kz"), "");
            Refused(["run", .. own, "plain"], "error: no top-level code in plain");
            var bare = Directory.CreateDirectory(Path.Combine(directory, "bare")).FullName;
            File.WriteAllText(Path.Combine(bare, "project.kz"), "");
            Refused(["check", .. own, "bare"], "error: no source in the folder");
            Refused(["build", .. own, "shop", "-o", "bare"], "error: the output is a directory");
            Refused(["build", .. own, "shop", "-o", "gone/shop"], "error: the output's directory does not exist");
            Refused(["--verbose"], "usage: kurz --version [--verbose]");
            Assert.Equal((0, "", ""), Ran(["check", .. own, "shop"]));
            Assert.Equal((0, "", ""), Ran(["ir", .. own, "shop", "-o", "shop.ll"]));
            Assert.Contains("@kz.main", File.ReadAllText(Path.Combine(directory, "shop.ll")), StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(plain, "project.kz"), "// a name\nname = \"plain\"\n");
            Refused(["run", .. own, "plain"], "plain/project.kz:2: not supported: a line of `project.kz`: the build reads `allow raw`, `allow native`, `allow keywords` and `embed \"folder\" as \"name\"` alone (F10)");
            // R7, R16, J10: a line for each grant, beside those of `--allow`, and what lacks one names its line; a file named alone has none
            const string Asks = "extern \"C\" {\n    int abs(int n)\n}\n\nkeyword twice <block body> {\n    body\n    body\n}\n\ntwice {\n    raw {\n        print(abs(-3))\n    }\n}\n";
            File.WriteAllText(Path.Combine(plain, "a.kz"), Asks);
            File.WriteAllText(Path.Combine(plain, "project.kz"), "allow keywords\nallow native // the C library\nallow raw\nallow native\n");
            Assert.Equal((0, "3\n3\n", ""), Ran(["run", .. own, "plain"]));
            Refused(["run", .. own, "plain/a.kz"], "plain/a.kz:1: native-not-allowed: a block of C functions needs the grant `allow native`, a line of `project.kz` in a folder built as one program (R16)");
            File.WriteAllText(Path.Combine(plain, "project.kz"), "allow native\nallow keywords\n");
            Refused(["run", .. own, "plain"], "plain/a.kz:11: raw-not-allowed: a `raw` block needs the grant `allow raw`, a line of `project.kz` in a folder built as one program (R7)");
            Assert.Equal((0, "3\n3\n", ""), Ran(["run", .. own, "--allow", "raw", "plain"]));
            File.WriteAllText(Path.Combine(plain, "a.kz"), Asks.Replace("    raw {\n        print(abs(-3))\n    }\n", "    print(abs(-3))\n", StringComparison.Ordinal));
            Refused(["run", .. own, "plain"], "plain/a.kz:11: raw-required: a call of the C function `abs` stands inside a `raw` block (R16)");
            File.WriteAllText(Path.Combine(plain, "project.kz"), "allow native\n");
            Refused(["run", .. own, "plain"], "plain/a.kz:5: keyword-grant: a `keyword` needs the grant `allow keywords`, a line of `project.kz` in a folder built as one program (J10)");
            Refused(["exec", .. own, "print(gone)"], "exec:1: unknown-name: no `gone` is visible here (V10)");
            Refused(["exec", .. own, "print(1)"], "error: the place for the run cannot be made", Path.Combine(plain, "a.kz")); // a file where the folder would stand
            Refused(["exec", .. own, "print(1)"], "error: no directory for the command's places", "");

            using var version = new StringWriter();
            Assert.Equal(0, Command.Run(["--version"], version, TextWriter.Null));
            Assert.Equal((0, version.ToString(), ""), Ran(["--version"]));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Issue 31: without <c>--runtime</c> stage 1 builds with the library it holds, compiled at the first command that asks for it into a folder beside the places of
    /// <c>run</c>: a second command takes the same one, another build has one of its own, another machine too, a place that a command left goes and a
    /// library stays, and another compiler at the same path makes its own, with which the folder of the older one goes. A library whose object was
    /// changed is refused with the folder's name.
    /// </summary>
    [Fact]
    public void Stage_1_builds_with_the_library_it_holds_and_compiles_it_once()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-library");
        var root = Path.Combine(directory, "cache", "kurz");
        Directory.CreateDirectory(directory);
        try
        {
            var command = Path.Combine(directory, OperatingSystem.IsWindows() ? "own.exe" : "own");
            File.Copy(stage1.Executable, command);
            var places = OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME";
            (int Code, string Output, string Error) Ran(params string[] words) =>
                Processes.Capture(command, words, directory, BuildLimit, new Dictionary<string, string?> { [places] = Path.Combine(directory, "cache") });
            string[] Kept() => [.. Directory.GetFileSystemEntries(root).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];

            // `Uri` is a class of `std/`, which the program reads without the word `--std`
            File.WriteAllText(Path.Combine(directory, "a.kz"), "print(match Uri.Parse(\"http://a/b\") {\n    Uri u => u.Path\n    else => \"none\"\n})\n");
            Assert.Equal((0, "/b\n", ""), Ran("run", "a.kz"));
            var first = Assert.Single(Kept());
            Assert.Matches("^library-[0-9a-f]{32}$", first);
            var written = File.GetLastWriteTimeUtc(Path.Combine(root, first, "runtime.ll"));
            Assert.Equal((0, "2\n", ""), Ran("exec", "print(1 + 1)"));
            Assert.Equal((0, "", ""), Ran("check", "a.kz"));
            Assert.Equal(first, Assert.Single(Kept()));
            Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(root, first, "runtime.ll")));

            Assert.Equal((0, "/b\n", ""), Ran("run", "--release", "a.kz"));
            Assert.Equal(2, Kept().Length);
            if (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
            {
                Assert.Equal((0, "", ""), Ran("ir", "--target", "windows-x86-64", "a.kz", "-o", "a.ll"));
                Assert.Equal(3, Kept().Length);
            }

            Assert.Equal("error: no target named `there`", Toolchain.Lines(Ran("build", "--target", "there", "a.kz").Error)[0]);
            Assert.DoesNotContain(Kept(), n => !n.StartsWith("library-", StringComparison.Ordinal)); // the place of a library that was not made went too

            File.SetLastWriteTimeUtc(command, File.GetLastWriteTimeUtc(command).AddSeconds(-5)); // another compiler at the same path
            var before = Kept();
            Assert.Equal((0, "2\n", ""), Ran("exec", "print(1 + 1)"));
            Assert.Equal(before.Length, Kept().Length);
            Assert.DoesNotContain(first, Kept());

            var fresh = Assert.Single(Kept().Except(before));
            File.WriteAllText(Path.Combine(root, fresh, "runtime.o"), "no object");
            var (code, _, refused) = Ran("exec", "print(1 + 1)");
            Assert.Equal(1, code);
            Assert.Equal("error: the runtime's object is not the one its IR names", Toolchain.Lines(refused)[0]);
            Assert.EndsWith($"{fresh}, which the next build makes anew", Toolchain.Lines(refused)[^1], StringComparison.Ordinal);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// E5 to E8 (issue 31): stage 1 writes the lints of a program that <c>kurz build</c> writes, with their lines, their words, their order
    /// and their number, builds the program, and under <c>--warnings-as-errors</c> writes them as errors, builds nothing and exits with 1; so
    /// do <c>run</c>, <c>exec</c> and <c>test</c>, and <c>check</c> writes them and exits with 0.
    /// </summary>
    [Fact]
    public void Stage_1_writes_the_lints_of_a_program_as_this_command_does_and_fails_on_them_where_they_are_errors()
    {
        const string Program = """"
            class Cart(mut int Items)

            data KeyAttribute : Attribute
            data IndexAttribute : Attribute
            data Rows<K, V>([Queried] int On)
            data Person([Key] int Id, [Index] int Age)
            data Home(Rows<int, Person> People)

            int Take(move Cart c) => c.Items

            T Same<T>(T x) {
                print(Md5.Hash("a".Bytes).Count + Md5.Hash("b".Bytes).Count)
                return x
            }

            class Animal(int N)
            class Dog(int N, List<int> Xs) : Animal(N)

            cache animals<int, Animal> for 1h
            cache names<int, string> for 1h

            actor Counter {
                pub int Get() => 3
            }

            actor First(Second Other) {
                pub int One(First me) => vouch Other.Two(me)

                pub int Last() => 1
            }

            actor Second {
                pub int Two(First f) => vouch f.One(f)
            }

            print(cached animals[1] { Animal(1) }.N + (cached names[1] { "a" }).Bytes.Count)
            print(Same(1))
            print(Same("a"))
            cart = Cart(1)
            print((retry 2 { Take(move cart) + Md5.Hash("a".Bytes).Count } else { 0 }) + cart.Items)
            n = attempt {
                m = retry 2 { Take(move cart) } else { 0 }
                return m
            } else {
                Crashed => 0
            }
            counter = spawn Counter()
            print(n + (vouch counter.Get()) + Md5.Hash("a".Bytes).Count)
            allow md5-insecure {
                allow cache-copies print(1)
                allow vouch-unneeded, md5-insecure print([
                    vouch counter.Get(),
                    Md5.Hash("a".Bytes).Count,
                ].Count)
                print(Md5.Hash("a".Bytes).Count)
            }
            chain = spawn First(spawn Second())
            print(chain.Last())
            "a ".Trim()
            left = 3
            """";
        const string Marked = "allow md5-insecure print(Md5.Hash(\"a\".Bytes).Count)\n";
        const string Stale = "allow md5-insecure print(1)\n";
        const string Tests = "test \"digest\" {\n    check Md5.Hash(\"a\".Bytes).Count == 16\n}\n";
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-lints");
        Directory.CreateDirectory(directory);
        try
        {
            var places = OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME";
            string[] own = ["--runtime", stage1.TestIr, "--std", Path.Combine(CorpusTests.Root, "std", "std.kz")];
            (int Code, string Output, string Error) Ran(params string[] words) =>
                Processes.Capture(stage1.Executable, [words[0], .. own, .. words[1..]], directory, BuildLimit, new Dictionary<string, string?> { [places] = Path.Combine(directory, "cache") });
            (int Code, string Error) This(params string[] words)
            {
                using var output = new StringWriter();
                using var error = new StringWriter();
                return (Command.Run(words, output, error), error.ToString());
            }

            string Written(string name, string text)
            {
                var path = Path.Combine(directory, name);
                File.WriteAllText(path, text);
                return path;
            }

            var end = OperatingSystem.IsWindows() ? ".exe" : "";
            var many = Written("many.kz", Program);
            foreach (var source in (string[])[many, Written("marked.kz", Marked), Written("stale.kz", Stale)])
            {
                var executable = Path.ChangeExtension(source, null) + end;
                var warned = This("build", source);
                Assert.True(warned.Code == 0, warned.Error); // a lint fails no build, and an error of the program would hide what is compared
                File.Delete(executable);
                Assert.Equal((0, "", warned.Error), Ran("build", source));
                Assert.True(File.Exists(executable));
                File.Delete(executable);
                Assert.Equal((0, "", warned.Error), Ran("check", source));
                var fatal = This("build", "--warnings-as-errors", source);
                File.Delete(executable); // the one this command built, so that what stands there after is stage 1's
                Assert.Equal((fatal.Code, "", fatal.Error), Ran("build", "--warnings-as-errors", source));
                Assert.Equal((warned.Error.Length == 0, fatal.Code == 0), (File.Exists(executable), warned.Error.Length == 0));
            }

            var lints = This("build", many).Error;
            foreach (var id in LintIds.All)
            {
                Assert.Contains($": warning: {id}: ", lints, StringComparison.Ordinal); // the program holds every lint there is
            }

            // J4, J14, T33: one for all the copies of a text, as AllowTests holds this compiler to
            var wrong = new List<string>();
            var copied = 0;
            foreach (var row in AllowTests.Copied)
            {
                var source = Written("copied.kz", (string)row[0]);
                var (code, _, error) = Ran("check", "--allow", "keywords", source);
                var given = Toolchain.Lines(error);
                var asked = ((int[])row[2]).Select(line => $"{source}:{line}: warning: {row[1]}: ").ToList();
                if (code != 0 || given.Count != asked.Count || given.Where((l, i) => !l.StartsWith(asked[i], StringComparison.Ordinal)).Any())
                {
                    wrong.Add($"{row[0]}\nasked for\n{string.Join("\n", asked)}\ngave {code}\n{error}");
                }

                copied++;
            }

            Assert.Equal(18, copied);
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));

            // E9: the calls whose value nobody takes, as UnusedValueTests holds this compiler to, but for the lines marked there as not in stage 1
            foreach (var program in UnusedValueTests.Programs)
            {
                var source = Written("unused.kz", program);
                var asked = UnusedValueTests.Asked(program, ofStage1: true).Select(l => $"{source}:{l.Line}: warning: unused-value: {l.Text}\n");
                Assert.Equal((0, "", string.Concat(asked)), Ran("check", "--allow", "raw", "--allow", "native", "--allow", "keywords", source));
            }

            // V5: the variables that nothing reads, as UnreadVariableTests holds this compiler to: each a warning, beside an error too, and the error with --release
            foreach (var (_, program, _) in UnreadVariableTests.Programs)
            {
                var source = Written("unread.kz", program);
                Assert.Equal((0, "", UnreadVariableTests.Said(program, source, stage1.Toolchain.Runtime)), Ran("check", "--allow", "keywords", source));
            }

            const string misspelt = "lenght = 3\nprint(length)\n";
            var beside = Written("beside.kz", misspelt);
            Assert.Equal((1, "", UnreadVariableTests.Said(misspelt, beside, stage1.Toolchain.Runtime)), Ran("check", beside));
            var left = Written("left.kz", "print(1)\nleft = 3\n");
            string[] released = ["ir", "--release", "--runtime", stage1.ReleaseIr, .. Std, "-o", Path.Combine(directory, "left.ll"), left];
            Assert.Equal((1, "", $"{left}:2: unused-variable: `left` is never read (V5)\n"), Processes.Capture(stage1.Executable, released, directory, BuildLimit));

            const string text = "print(Md5.Hash(\"a\".Bytes).Count)\n";
            var plain = Written("plain.kz", text);
            var line = This("build", plain).Error; // the lint's text is this compiler's: a case pins its id and its line (E2)
            Assert.StartsWith($"{plain}:1: warning: md5-insecure: ", line, StringComparison.Ordinal);
            var md5 = line[$"{plain}:1: warning: ".Length..];
            Assert.Equal((0, "16\n", $"{plain}:1: warning: {md5}"), Ran("run", plain));
            Assert.Equal((1, "", $"{plain}:1: {md5}"), Ran("run", "--warnings-as-errors", plain));
            Assert.Equal((0, "16\n", $"exec:1: warning: {md5}"), Ran("exec", text));
            Assert.Equal((1, "", $"exec:1: {md5}"), Ran("exec", "--warnings-as-errors", text));
            var tests = Written("tests.kz", Tests);
            Assert.Equal((0, "test \"digest\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", $"{tests}:2: warning: {md5}"), Ran("test", "--seed", "1", tests));
            Assert.Equal((1, "", $"{tests}:2: {md5}"), Ran("test", "--seed", "1", "--warnings-as-errors", tests));
            Assert.Equal((0, "", ""), Ran("ir", many, "-o", Path.Combine(directory, "many.ll")));

            // E8: the flag once, before the text of `exec` and the file of `test`, and on no command that builds nothing
            foreach (var words in (string[][])[["build", "--warnings-as-errors", "--warnings-as-errors", plain], ["run", "--warnings-as-errors", "--warnings-as-errors", plain], ["exec", "--warnings-as-errors"], ["test", tests, "--warnings-as-errors"], ["check", "--warnings-as-errors", plain], ["ir", "--warnings-as-errors", plain, "-o", Path.Combine(directory, "plain.ll")]])
            {
                var (code, written, error) = Ran(words);
                Assert.Equal((1, "", "usage: kurz --version [--verbose]"), (code, written, Toolchain.Lines(error)[0]));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// The four words of a build that stage 1 takes as <c>kurz</c> does (issue 31): under <c>--lines</c> a released program's trace names the
    /// lines the one of this compiler names (section 6), <c>--report</c> writes the lines of its caches (J16), <c>--report copies</c> those of its copies (E10), <c>--timings</c> a line a
    /// phase and their total after a build that succeeded and nothing after one that failed (section 2), and <c>--fine-timers</c> has a
    /// program for Windows, and no other, ask for the finest period of the timer (section 6).
    /// </summary>
    [Fact]
    public void Stage_1_takes_the_words_for_line_tables_the_report_the_times_and_the_timer_as_this_command_does()
    {
        const string Falls = """"
            class Thing(int N, List<int> Xs) {
                pub string Text() => "thing {Xs[N]}"
            }

            data Pair(Thing A, int B)

            string Shown(List<Pair> ps) => "all: {ps}"

            print(Shown([Pair(Thing(0, [1]), 1), Pair(Thing(4, [1]), 2)]))
            """";
        const string Caches = """"
            data User(int Id, string? Name)
            enum Kind { Small, Large }
            union Shape(User, Kind)

            int Most() => 7

            cache users<int, User?> for 5min
            cache pages<Kind, List<(int | string)?>> for 1h max 50 * 2
            cache shapes<string, Map<string, Shape?>> for 1h max Most()
            print(1)
            """";
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-options");
        Directory.CreateDirectory(directory);
        try
        {
            var places = OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME";
            var cache = Path.Combine(directory, "cache");
            (int Code, string Output, string Error) Own(string runtime, params string[] words) =>
                Processes.Capture(stage1.Executable, [words[0], .. Std, "--runtime", runtime, .. words[1..]], directory, BuildLimit, new Dictionary<string, string?> { [places] = cache });
            (int Code, string Output, string Error) This(params string[] words)
            {
                using var output = new StringWriter();
                using var error = new StringWriter();
                return (Command.Run(words, output, error), output.ToString(), error.ToString());
            }

            string Written(string name, string text)
            {
                var path = Path.Combine(directory, name);
                File.WriteAllText(path, text);
                return path;
            }

            var end = OperatingSystem.IsWindows() ? ".exe" : "";
            var (own, other) = (Path.Combine(directory, "own" + end), Path.Combine(directory, "other" + end));
            var falls = Written("falls.kz", Falls);
            foreach (var lines in (string[][])[["--lines"], []])
            {
                Assert.Equal((0, "", ""), Own(stage1.ReleaseIr, ["build", "--release", .. lines, falls, "-o", own]));
                Assert.Equal((0, "", ""), This(["build", "--release", .. lines, falls, "-o", other]));
                var (code, written, error) = Processes.Capture(own, [], directory, BuildLimit);
                Assert.Equal((1, ""), (code, written));
                Assert.StartsWith($"error: index-out-of-range at {falls}:2\n", error, StringComparison.Ordinal);
                if (lines.Length > 0)
                {
                    Assert.Equal(Processes.Capture(other, [], directory, BuildLimit), (code, written, error));
                }

                if (!OperatingSystem.IsWindows())
                {
                    // the control: the lines stand in the trace with the word and only with it
                    Assert.Equal(lines.Length > 0, error.Contains($"  at Shown in {falls}:7\n", StringComparison.Ordinal));
                }
            }

            var caches = Written("caches.kz", Caches);
            var report = This("build", "--report", caches, "-o", other);
            Assert.Equal((0, 3, ""), (report.Code, Toolchain.Lines(report.Output).Count, report.Error));
            Assert.Equal(report, Own(stage1.TestIr, "build", "--report", caches, "-o", own));
            var sites = Written("sites.kz", CopyReportTests.Program);
            var copies = This("build", "--report", "copies", sites, "-o", other);
            Assert.Equal((0, 47, ""), (copies.Code, Toolchain.Lines(copies.Output).Count, copies.Error)); // E10
            Assert.Equal(copies, Own(stage1.TestIr, "build", "--report", "copies", sites, "-o", own));
            var (timed, times, silence) = Own(stage1.TestIr, "build", "--timings", "--report", caches, "-o", own);
            Assert.Equal((0, ""), (timed, silence));
            Assert.StartsWith(report.Output, times, StringComparison.Ordinal);
            var rows = Toolchain.Lines(times[report.Output.Length..]).Select(l => TimeRow().Match(l)).ToList();
            Assert.Equal(["read", "lex", "parse", "check and emit", "compile", "link", "total"], rows.Select(r => r.Groups[1].Value));
            var tenths = rows.Select(r => long.Parse(r.Groups[2].Value + r.Groups[3].Value, CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(tenths[^1], tenths[..^1].Sum());
            Assert.True(tenths[4] > 0 && tenths[5] > 0, times); // clang ran for the object and for the link
            Assert.Equal(["exit 0", "out: 1"], Ran(Toolchain.Run(own)));
            Assert.Empty(Directory.GetDirectories(Path.Combine(cache, "kurz"), "place-*")); // the object's place went with the build
            var wrong = Written("wrong.kz", "cache users<int, string> for 1h\nprint(gone)\n");
            var (failed, nothing, reason) = Own(stage1.TestIr, "build", "--timings", "--report", wrong, "-o", own);
            Assert.Equal((1, ""), (failed, nothing));
            Assert.StartsWith($"{wrong}:2: unknown-name: ", reason, StringComparison.Ordinal);

            var one = Written("one.kz", "print(1)\n");
            Assert.Equal((0, "", ""), Own(stage1.TestIr, "build", "--fine-timers", one, "-o", own));
            Assert.Equal(["exit 0", "out: 1"], Ran(Toolchain.Run(own)));
            var ir = Path.Combine(directory, "one.ll");
            Assert.Equal((0, "", ""), Own(stage1.TestIr, "ir", "--fine-timers", one, "-o", ir));
            Assert.Equal(OperatingSystem.IsWindows(), File.ReadAllText(ir).Contains("call void @\"rt.sys.FineTimers.", StringComparison.Ordinal));
            Assert.Equal((0, "", ""), Own(stage1.TestIr, "ir", one, "-o", ir));
            Assert.DoesNotContain("FineTimers", File.ReadAllText(ir), StringComparison.Ordinal);

            // each word once, and on the commands that take it
            foreach (var words in (string[][])[["build", "--lines", "--lines", one], ["build", "--report", "--report", one], ["build", "--report", "copies", "--report", "copies", one], ["build", "--report", "copies", "--report", "copies"], ["run", "--report", "copies", one], ["build", "--timings", "--timings", one], ["build", "--fine-timers", "--fine-timers", one], ["run", "--report", one], ["run", "--timings", one], ["run", "--fine-timers", one], ["exec", "--lines"], ["test", one, "--lines"], ["check", "--lines", one]])
            {
                var (code, written, error) = Own(stage1.TestIr, words);
                Assert.Equal((1, "", "usage: kurz --version [--verbose]"), (code, written, Toolchain.Lines(error)[0]));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [GeneratedRegex("^(.+) ([0-9]+)[.]([0-9]) ms$")]
    private static partial Regex TimeRow();

    /// <summary>
    /// Section 2 and R18 (issue 31): stage 1 builds for the CPU <c>--cpu</c> names as <c>kurz</c> does. The start check it writes for a CPU is the
    /// one of this compiler line for line but for the names of its values, for CPUs of each vendor and the machine's own; a program for
    /// a CPU this machine is not, or whose set a variable turned off, ends with the line and the exit code of the one <c>kurz</c> builds; and a name that
    /// clang does not know and a clang that fails are refused in <c>kurz</c>'s words, after the errors of the program. A set the check cannot read,
    /// which no clang here gives, is refused in a test of stage 1's own (<c>tests-cpu.kz</c>).
    /// </summary>
    internal void Stage_1_builds_for_the_cpu_that_cpu_names_as_this_command_does()
    {
        const string Lanes = "v = Vector128.Create(1, 2, 3, 4)\nif X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 2))\n} else {\n    print(\"plain\")\n}\n";
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-cpu");
        Directory.CreateDirectory(directory);
        try
        {
            var places = OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME";
            (int Code, string Output, string Error) Own(string runtime, params string[] words) =>
                Processes.Capture(stage1.Executable, [words[0], .. Std, "--runtime", runtime, .. words[1..]], directory, BuildLimit, new Dictionary<string, string?> { [places] = Path.Combine(directory, "cache") });
            (int Code, string Output, string Error) This(params string[] words)
            {
                using var output = new StringWriter { NewLine = "\n" };
                using var error = new StringWriter { NewLine = "\n" }; // an error of this command ends its line as the system does, stage 1's as Kurz does
                return (Command.Run(words, output, error), output.ToString(), error.ToString());
            }

            string Written(string name, string text)
            {
                var path = Path.Combine(directory, name);
                File.WriteAllText(path, text);
                return path;
            }

            var end = OperatingSystem.IsWindows() ? ".exe" : "";
            var (own, other, ir) = (Path.Combine(directory, "own" + end), Path.Combine(directory, "other" + end), Path.Combine(directory, "one.ll"));
            var one = Written("one.kz", "print(1)\n");
            var lanes = Written("lanes.kz", Lanes);

            // a name of no CPU, one of the other architecture, and the machine's own, which 64-bit Arm refuses where it has a set
            foreach (var cpu in (string[])["pentium9", "cortex-a72", "native"])
            {
                var built = This("build", "--cpu", cpu, lanes, "-o", other);
                Assert.Equal((cpu, built), (cpu, Own(stage1.TestIr, "build", "--cpu", cpu, lanes, "-o", own)));
                Assert.Equal(built.Code == 0, File.Exists(own));
                var (code, output, error) = built.Code == 0 ? Processes.Capture(other, [], directory, BuildLimit) : built;
                Assert.Equal((cpu, code, output, error), With(cpu, Own(stage1.TestIr, "run", "--cpu", cpu, lanes)));
                Assert.Equal((cpu, code, output, error), With(cpu, Own(stage1.TestIr, "exec", "--cpu", cpu, Lanes)));
                Assert.Equal((cpu, built.Code, built.Error), (cpu, Own(stage1.TestIr, "ir", "--cpu", cpu, lanes, "-o", ir).Code, Own(stage1.TestIr, "ir", "--cpu", cpu, lanes, "-o", ir).Error));
                File.Delete(own);
            }

            Assert.StartsWith("error: clang ", This("build", "--cpu", "pentium9", one, "-o", other).Error, StringComparison.Ordinal); // the control: the name is refused
            var wrong = Written("wrong.kz", "print(gone)\n");
            var refused = Own(stage1.TestIr, "build", "--cpu", "pentium9", wrong, "-o", own);
            Assert.StartsWith($"{wrong}:1: unknown-name: ", refused.Error, StringComparison.Ordinal);
            Assert.DoesNotContain("pentium9", refused.Error, StringComparison.Ordinal);
            var tests = Written("tests.kz", "test \"lanes\" {\n    check X86.Sse41.IsSupported || !X86.Sse41.IsSupported\n}\n");
            Assert.Equal((1, "", This("build", "--cpu", "pentium9", one).Error), Own(stage1.TestIr, "test", "--seed", "1", "--cpu", "pentium9", tests));

            // the word once, with its name, before the file of `test`, and on the commands that build
            foreach (var words in (string[][])[["build", one, "--cpu"], ["build", "--cpu", "native", "--cpu", "native", one], ["exec", "--cpu", "native"], ["test", tests, "--cpu", "native"], ["check", "--cpu", "native", one]])
            {
                var (code, written, error) = Own(stage1.TestIr, words);
                Assert.Equal((1, "", "usage: kurz --version [--verbose]"), (code, written, Toolchain.Lines(error)[0]));
            }

            if (OperatingSystem.IsLinux())
            {
                // a clang that fails on the question, in a copy of the runtime's text that names it
                var clang = Written("clang-23", "#!/bin/sh\nfor a in \"$@\"; do\n    if [ \"$a\" = \"--version\" ]; then echo 'clang version 23.1.4'; exit 0; fi\ndone\nprintf 'one\\ntwo\\n' >&2\nexit 3\n");
                File.SetUnixFileMode(clang, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                var named = Written("named.ll", string.Join('\n', File.ReadAllText(stage1.TestIr).Split('\n').Select(l => l.StartsWith("; clang: ", StringComparison.Ordinal) ? $"; clang: {clang}" : l)));
                Assert.Equal((1, "", $"error: clang did not answer which CPU `native` is\n  note: {clang} exited with 3 and wrote:\n    one\n    two\n  help: check that the clang found runs\n"), Own(named, "build", "--cpu", "native", one, "-o", own));
            }

            if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                return; // no start check reads a set of another architecture
            }

            foreach (var cpu in (string[])["x86-64", "native", "x86-64-v3", "nocona", "diamondrapids", "bdver4", "znver5"])
            {
                var described = stage1.Toolchain.Clang.DescribeCpu(cpu, x86: true, out _)!;
                var theirs = Builder.Compile(SourceText.FromString(one, File.ReadAllText(one)), [], stage1.Toolchain.Runtime, testBuild: true, cpu: () => described).Program!.Ir;
                Assert.Equal((0, "", ""), Own(stage1.TestIr, "ir", "--cpu", cpu, one, "-o", ir));
                var written = File.ReadAllText(ir);
                var check = CheckShape(theirs, "@kz.cpu.read");
                Assert.Equal((cpu, described.Sets.Count > 0), (cpu, check.Count > 100)); // the control: a CPU with sets is checked
                Assert.Equal(check, CheckShape(written, "@\"stage1.cpu.check\""));
                Assert.Equal(CheckShape(theirs, "@kz.cpu.setting"), CheckShape(written, "@\"stage1.cpu.setting\""));
                Assert.Equal(described.Sets.Count > 0, written.Contains("@llvm.global_ctors = ", StringComparison.Ordinal));
            }

            // the check runs before the first statement: this machine lacks a set of the first CPU, and a variable turns off one of the second
            foreach (var (cpu, runtime, release, settings, ends) in new (string, string, string[], string[], int)[]
            {
                ("diamondrapids", stage1.TestIr, [], [], 1),
                ("x86-64-v2", stage1.ReleaseIr, ["--release"], [], 0),
                ("x86-64-v2", stage1.ReleaseIr, ["--release"], ["KURZ_INTRINSICS_SSE41"], 1),
                ("x86-64-v2", stage1.ReleaseIr, ["--release"], ["KURZ_INTRINSICS_SSE42", "KURZ_INTRINSICS"], 1),
            })
            {
                Assert.Equal((0, "", ""), Own(runtime, ["build", .. release, "--cpu", cpu, lanes, "-o", own]));
                Assert.Equal((0, "", ""), This(["build", .. release, "--cpu", cpu, lanes, "-o", other]));
                var off = settings.ToDictionary(s => s, _ => (string?)"0");
                var theirs = Processes.Capture(other, [], directory, BuildLimit, off);
                Assert.Equal((ends, ends == 0 ? "3\n" : ""), (theirs.Code, theirs.Output));
                Assert.StartsWith(ends == 0 ? "" : $"error: cpu-lacks-set ({cpu}: ", theirs.Error, StringComparison.Ordinal);
                Assert.Equal(theirs, Processes.Capture(own, [], directory, BuildLimit, off));
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static (string Cpu, int Code, string Output, string Error) With(string cpu, (int Code, string Output, string Error) run) => (cpu, run.Code, run.Output, run.Error);

    /// <summary>The lines of a function of an IR with its values and labels numbered in their order, a constant's text in the place of its name and no name of the function read.</summary>
    private static List<string> CheckShape(string ir, string name)
    {
        var text = ir.ReplaceLineEndings("\n");
        var constants = ConstantLine().Matches(text).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        string Numbered(string value) => named.TryGetValue(value, out var known) ? known : named[value] = $"%{named.Count}";
        return text.Split('\n')
            .SkipWhile(l => !(l.StartsWith("define ", StringComparison.Ordinal) && l.Contains($"{name}(", StringComparison.Ordinal)))
            .TakeWhile(l => l != "}")
            .Select((line, i) =>
            {
                var body = GlobalWord().Replace(i == 0 ? line[line.IndexOf(')', StringComparison.Ordinal)..] : line, m =>
                    constants.GetValueOrDefault(m.Value) ?? (m.Value.Contains("cpu.setting", StringComparison.Ordinal) ? "@setting" : m.Value));
                return LocalWord().Replace(LabelWord().Replace(body, m => Numbered("%" + m.Groups[1].Value) + ":"), m => Numbered(m.Value));
            }).ToList();
    }

    [GeneratedRegex("^(@\\S+) = private unnamed_addr constant \\[[0-9]+ x i8\\] c(\".*\"), align 1$", RegexOptions.Multiline)]
    private static partial Regex ConstantLine();

    [GeneratedRegex("@(\"[^\"]+\"|[\\w.]+)")]
    private static partial Regex GlobalWord();

    [GeneratedRegex("^([\\w.]+):")]
    private static partial Regex LabelWord();

    [GeneratedRegex("%[A-Za-z][\\w.]*")]
    private static partial Regex LocalWord();

    /// <summary>
    /// Y2 to Y5, Y10 to Y12, Y16 and Y18 (issue 31): every case of the corpus that this system runs as tests, <c>// command: test</c>, runs
    /// so by stage 1's <c>test</c> under the seed 0 as its header says: the lines of the run, with the log line of a crash left out where
    /// <see cref="RunTests"/> leaves it out, and the exit code. With its header each is a case file (Y13), which passes.
    /// </summary>
    [Fact]
    public void Stage_1_runs_the_cases_of_the_command_test_as_their_headers_say()
    {
        var cache = Path.Combine(stage1.Toolchain.Directory, "stage1-test-cases");
        Directory.CreateDirectory(cache);
        try
        {
            var run = 0;
            foreach (var relativePath in CorpusTests.CaseFiles())
            {
                var header = CorpusTests.ReadCase(relativePath).Header;
                if (!header.Tests || !RunsHere(relativePath, header))
                {
                    continue;
                }

                // a file whose first line starts a header is a case (Y13): the copy, whose first line is another comment, is the program whose tests run
                var copy = Path.Combine(cache, "cases", relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                var text = File.ReadAllText(Path.Combine(CorpusDirectory, relativePath));
                File.WriteAllText(copy, "// a case" + text[text.IndexOf((char)10, StringComparison.Ordinal)..]);
                var (code, written, error) = Tested(cache, header.OneThread ? "1" : null, ["--seed", "0", .. Allow(relativePath), relativePath], Path.Combine(cache, "cases"));
                var asCase = Tested(cache, null, ["--seed", "0", .. Allow(relativePath), relativePath], CorpusDirectory);
                Assert.Equal((0, $"test \"{relativePath}\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), (asCase.Code, asCase.Output.ReplaceLineEndings("\n"), asCase.Error));
                var lines = Toolchain.Lines(written).Where(l => !l.StartsWith("    ", StringComparison.Ordinal) || CaseRunner.LeftOut(l[4..] + "\n", header).Length > 0)
                    .Select(l => RunTests.NamesALoop(header) ? RunTests.Chains(l) : l).ToList();
                Assert.Equal((relativePath, string.Join('\n', header.OutputLines), ""), (relativePath, string.Join('\n', lines), error));
                var skipped = lines.Any(l => l.StartsWith("test ", StringComparison.Ordinal) && l.Contains(" ... skipped (", StringComparison.Ordinal));
                Assert.Equal((relativePath, header.Expectation == Expectation.Throws || skipped ? 1 : 0), (relativePath, code));
                run++;
            }

            Assert.True(run >= 27, $"only {run} cases of the command test are run");
        }
        finally
        {
            Directory.Delete(cache, recursive: true);
        }
    }

    /// <summary>
    /// Y3, Y10 to Y12, Y16 and Y18 (issue 31): stage 1's <c>test</c> writes what <c>kurz test</c> writes of one program under one seed, as text
    /// and as the events of <c>--format json</c>, in both builds and with the picks of its options, but for the clock's times: what a test
    /// wrote on both streams, a failed check in the test and in a lambda, a crash in it, in an actor and in a block, a deadline, an end of
    /// its process, a skip, tags and a moved clock; and the rows and the generated inputs of tests with parameters (Y17), a value of every kind
    /// of type that has a generator in the row of a failure made smaller, inputs that crash as they are made and that end their process, and a
    /// class, which has no generator. A test that takes longer than the 5 seconds a call waits by default (U36) passes, what the command cannot
    /// take is refused with this command's words, and no run leaves a folder.
    /// </summary>
    internal void Stage_1_tests_a_program_as_this_command_does()
    {
        const string Program = """"
            data Point(int X, int Y)

            int Twice(int n) => n * 2

            T First<T>(List<T> xs) => xs[0]

            actor Counter {
                mut int held = 2147483646

                pub int Add() {
                    held = held + 1
                    return held
                }
            }

            print("the program's own start")

            test "adds" {
                check Twice(2) == 4
            }

            test "writes é \"both\" \\ \{" {
                print("one\n\n  two\t\"3\" \\ é")
                eprint("to the other")
                print("test \"writes\" ... FAILED (seed 7)")
            }

            test "fails" tags net {
                print("before")
                check Point(1, 2) == Point(1, 3)
            }

            test "fails in a lambda" tags net, slow {
                (int) => void holds = n => {
                    check n == 2
                }
                holds(Twice(1))
                holds(3)
            }

            test "crashes" {
                print(First(List<int>()))
            }

            test "never ends" within 300ms tags slow {
                print("started")
                Environment.Sleep(1h)
            }

            test "left out" skip "no \"net\"" tags net {
                check false
            }

            test "an actor crashes" {
                c = spawn Counter()
                print(c.Add())
                print(c.Add())
            }

            test "a block crashes" {
                got = attempt {
                    First(List<int>())
                } else {
                    Crashed c => -1
                }

                check got == -1
                parallel {
                    a = Twice(4)
                    b = Twice(5)
                }

                check a + b == 19
            }

            test "ends" {
                Environment.Exit(0)
            }

            test "the clock" {
                start = instant.Now
                wall = timestamp.Now
                advance 3h
                check instant.Now - start >= 3h
                check timestamp.Now - wall >= 3h
                advance 0ms - 1ms
            }

            """";
        const string Inputs = """"
            class Cart(int items) {
                pub int Items() => items
            }

            data Odd(int N) {
                pub int Half = Halved(N)
            }

            int Halved(int n) {
                check n % 2 != 0
                return n / 2
            }

            data Box<T>(T Item)

            data Tree(int Value, List<Tree> Kids)

            enum Color { Red, Green, Blue }

            union Two(List<int>, List<string>)

            union Json(string, double, bool, List<Json>, Map<string, Json>)

            test "adds" (int a, int b) rows (1, 2), (0, 0) {
                check a +% b == b +% a
            }

            test "total" (Cart cart, int most) rows (Cart(2), 3), (Cart(4), 3) {
                check cart.Items() <= most
            }

            test "numbers" (sbyte a, byte b, short c, ushort d, int e, uint f, long g, ulong h, float i, double j, decimal k, duration l) {
                check "{a} {b} {c} {d} {e} {f} {g} {h} {i} {j} {k} {l}".Bytes.Count < 90
            }

            test "others" (bool a, char b, string c, Color d, Color? e, int | string f, List<byte?> g, Map<string, List<Color>> h, Tree i, Two j, Json k, (sbyte | decimal)? l, Box<short> m) {
                check "{a} {b} {c} {d} {e} {f} {g} {h} {i} {j} {k} {l} {m}".Bytes.Count < 90
            }

            test "ages" (Map<string, sbyte> ages, double limit) {
                check ages.Count == 0 || limit < 1.5
            }

            test "small" (int n) rows (1) {
                print("n is {n}")
                check n < 1000
            }

            test "odd" (Odd o) {
                check o.N < 50
            }

            test "left out" (int n) rows (1) skip "why" {
                check false
            }

            test "ends" (int n) {
                if n > 500 {
                    Environment.Exit(3)
                }
            }

            """";
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-test");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            string Written(string name, string text)
            {
                var path = Path.Combine(directory, name);
                File.WriteAllText(path, text.ReplaceLineEndings("\n"));
                return path;
            }

            static (int, string, string) Timeless((int Code, string Output, string Error) run) =>
                (run.Code, Stamp().Replace(Milliseconds().Replace(run.Output, "\"ms\":0"), "<stamp>"), run.Error.ReplaceLineEndings("\n")); // this command ends a line as its system does
            var all = Written("all.kz", Program);
            var inputs = Written("inputs.kz", Inputs);
            var shop = Path.Combine(directory, "shop"); // an input names a type of a folder by its name alone (issue K1346)
            Directory.CreateDirectory(Path.Combine(shop, "a"));
            Written("shop/project.kz", "\n");
            Written("shop/a/kind.kz", "pub enum Kind { Low, High }\n\npub data Two(Kind A, List<Kind> B)\n");
            Written("shop/main.kz", "use a\n\ntest \"named\" (Kind k, Two t, Map<Kind, Two> m) {\n    check k == Kind.Low || t.B.Count < 1 || m.Count < 1\n}\n");
            string[][] lines = [["--seed", "7", all], ["--seed", "5", shop], ["--seed", "18446744073709551615", "--format", "json", "--jobs", "2", all], ["--seed", "7", "--release", "--exclude", "slow", "--allow-skips", all],
                ["--seed", "7", "--filter", "adds", "--exclude", "net", all], ["--seed", "7", "--filter", "zz", "--only", "net", all], ["--seed", "x", all], ["--jobs", "0", all], ["--format", "xml", all],
                ["--seed", "7", Written("none.kz", "print(1)\n")], ["--seed", "1234", inputs], ["--seed", "1", "--format", "json", "--inputs", "41", "--release", inputs],
                ["--inputs", "0", inputs]];
            foreach (var words in lines)
            {
                var expected = Timeless(CommandTests.Kurz(["test", .. words]));
                Assert.Equal(expected, Timeless(Tested(cache, null, words, directory)));
            }

            var (code, text, _) = Timeless(Tested(cache, null, ["--seed", "7", all], directory)); // the control: every kind of end is in the run
            Assert.Equal(1, code);
            Assert.EndsWith("11 tests: 2 passed, 8 failed, 1 not run\n", text);
            (code, text, _) = Timeless(Tested(cache, null, ["--seed", "1234", inputs], directory));
            Assert.Equal(1, code);
            Assert.EndsWith("15 tests: 5 passed, 7 failed, 3 not run\n", text); // two rows and 100 inputs of "adds", a row of "total" and one of "small"

            (code, text, _) = Tested(cache, null, ["--seed", "5", shop], directory);
            Assert.Equal(1, code);
            Assert.Contains("\n    input: (Kind.High, Two(Kind.Low, [Kind.Low]), (() => { mut v1 = Map<Kind, Two>() v1[Kind.Low] = Two(Kind.Low, []) return v1 })()), the smallest found", text, StringComparison.Ordinal);

            var slow = Written("slow.kz", "test \"long\" {\n    Environment.Sleep(5500ms)\n    print(\"done\")\n}\n");
            Assert.Equal((0, "test \"long\" ... ok\n    done\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Tested(cache, null, [slow], directory));
            foreach (var words in new string[][] { ["--seed", "1", "--seed", "1", all], ["--filter", all, "--only"], ["--gone", all] })
            {
                var (refused, written, error) = Tested(cache, null, words, directory);
                Assert.Equal((1, ""), (refused, written));
                Assert.Equal(Command.Usage, error);
            }

            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, "kurz")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Y22 (issue 31): stage 1's <c>test --seeds</c> writes what <c>kurz test --seeds</c> writes under the same first seed, as text and as events, whatever
    /// <c>--jobs</c> is and past the greatest seed: tests that pass under each, that fail at the first seed and at one after it, by the order of their
    /// actors, by what they draw and by their end, rows, inputs and a name a shell reads, a skipped one, a snapshot, a value for the run that a seed after the
    /// first fails, and what the option refuses. The command under a failed test repeats that run.
    /// </summary>
    internal void Stage_1_runs_the_tests_under_many_seeds_as_this_command_does()
    {
        const string Program = """
            data Base(int Value)

            actor Journal {
                mut string said = ""

                pub void Say(string word) {
                    said = "{said}{word}"
                }

                pub string All() => said
            }

            actor Speaker(string word, Journal journal) {
                pub void Speak() {
                    journal.Say(word)
                }
            }

            per run Base base = Base(42)

            // a number below the bound, from what the seed of the run draws
            int Rolled(int below) {
                return int(SecureRandom.Bytes(1)[0]) % below
            }

            test "always" {
                print("ran")
                check base.Value == 42
            }

            test "a before b" {
                journal = spawn Journal()
                a = spawn Speaker("a", journal)
                b = spawn Speaker("b", journal)
                c = spawn Speaker("c", journal)
                send a.Speak()
                send b.Speak()
                send c.Speak()
                advance 1s
                check journal.All() != "cba"
            }

            test "draws" tags dice {
                print("rolled {Rolled(6)}")
                check Rolled(6) != 3
            }

            test "rows" (int a) rows (1), (2) {
                check Rolled(9) + a < 10
            }

            test "inputs" (int a, int b) {
                check a - a == b - b
            }

            test "small" (int n) rows (1) {
                check n < 100000 || Rolled(3) > 0
            }

            test "costs $HOME" {
                check Rolled(4) > 0
            }

            test "away" skip "no server" {
                check false
            }

            test "ends" {
                if Rolled(5) == 2 {
                    Environment.Exit(3)
                }
            }

            test "shown" {
                n = Rolled(3)
                check snapshot(n, "1")
            }

            """;

        // the second time it is computed, under the seed after the first, the value finds the file that the first time left
        const string Value = """
            data Base(int Value)

            Base Load() {
                made = File.Exists("made") else {
                    IoError e => throw "no answer"
                }
                if made {
                    throw "made already"
                }

                File.WriteAll("made", "x".Bytes) else {
                    IoError e => throw "no file"
                }
                return Base(1)
            }

            per run Base base = Load()

            test "reads" {
                check base.Value == 1
            }

            test "idle" {
                check true
            }

            """;
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-seeds");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            foreach (var (name, text) in new[] { ("a.kz", Program), ("value.kz", Value), ("cases/a.kz", "// expect: output\n// | 1\n\nprint(1)\n") })
            {
                var path = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text.ReplaceLineEndings("\n"));
            }

            (int Code, string Output, string Error) Both(params string[] words)
            {
                var variables = new Dictionary<string, string?> { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache };
                File.Delete(Path.Combine(directory, "made"));
                var expected = Timeless(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. words], directory, TimeSpan.FromMinutes(5), variables));
                File.Delete(Path.Combine(directory, "made"));
                Assert.Equal(expected, Timeless(Tested(cache, "2", words, directory)));
                return expected;
            }

            static (int, string, string) Timeless((int Code, string Output, string Error) run) =>
                (run.Code, Milliseconds().Replace(run.Output.ReplaceLineEndings("\n"), "\"ms\":0"), run.Error.ReplaceLineEndings("\n"));

            var text40 = Both("--seed", "5", "--seeds", "40", "--inputs", "20", "a.kz").Output;
            Assert.Equal(text40, Both("--seed", "5", "--seeds", "40", "--inputs", "20", "--jobs", "1", "a.kz").Output);
            Assert.EndsWith("13 tests: 4 passed, 8 failed, 1 not run\n", text40, StringComparison.Ordinal);
            Assert.Contains("test \"always\" ... ok (40 seeds)\n    ran\n", text40, StringComparison.Ordinal);
            Assert.Contains("test \"inputs\" ... ok (40 seeds of 20 inputs)\n", text40, StringComparison.Ordinal);
            var failing = SeedOfOrder().Match(text40).Groups[1].Value;
            Assert.NotEqual("5", failing); // the control: a seed after the first fails
            Assert.Contains($"FAILED (seed {failing})\n", Both("--seed", failing, "--filter", "a before b", "a.kz").Output, StringComparison.Ordinal);
            Assert.Contains("\"runs\":40}\n", Both("--seed", "5", "--seeds", "40", "--format", "json", "a.kz").Output, StringComparison.Ordinal);
            Both("--seed", "18446744073709551610", "--seeds", "30", "--release", "--exclude", "dice", "--allow-skips", "a.kz");

            var value = Both("--seed", "5", "--seeds", "3", "--jobs", "1", "value.kz").Output;
            Assert.StartsWith("test \"reads\" ... FAILED (seed 6)\n    the value for the run `base` failed under this seed, so the test did not run:\n", value, StringComparison.Ordinal);
            Assert.Contains("test \"idle\" ... FAILED (seed 6)\n", value, StringComparison.Ordinal);

            foreach (var refused in new string[][] { ["--seeds", "0", "a.kz"], ["--seeds", "2147483648", "a.kz"], ["--seeds", "ten", "a.kz"], ["--seeds", "2", "--accept", "a.kz"], ["--seeds", "2", "cases"], ["--seeds", "2", "--filter", "zz", "a.kz"] })
            {
                Assert.Equal((1, ""), Both(refused) is var (code, output, error) && error.StartsWith("error: ", StringComparison.Ordinal) ? (code, output) : (0, error));
            }

            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, "kurz")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [GeneratedRegex("test \"a before b\" [.]{3} FAILED [(]seed ([0-9]+)[)]")]
    private static partial Regex SeedOfOrder();

    /// <summary>
    /// Y26 (issue 31): stage 1's <c>test --fuzz</c> finds, in a test build and in one for release, the values that the counters of the program and its
    /// literals lead to, which no input of a plain run is, and says them as <c>kurz test --fuzz</c> does; the same seed finds the same input after as many.
    /// The bound of a test holds each input, the rows run as ever, a time that ends counts its inputs, as text and as an event, and what the option
    /// refuses is what <c>kurz test</c> refuses. Which input finds a value is each compiler's own, since the counters of <c>kurz test</c> count <c>std/</c> too.
    /// </summary>
    internal void Stage_1_searches_the_inputs_of_a_test_for_a_time_as_this_command_does()
    {
        const string Hidden = """
            data Point(long X, byte B, string Name)

            int Depth(string s) {
                mut open = 0
                mut most = 0
                for c in s.Bytes {
                    if c == 40 {
                        open = open + 1
                        most = open > most ? open : most
                    } else if c == 41 && open > 0 {
                        open = open - 1
                    }
                }

                return open == 0 ? most : 0
            }

            test "number" (int x) {
                check x != 1000003
            }

            test "near" (long x) {
                check !(x > -70000000000 && x < -69999999990)
            }

            test "tag" (List<byte> bs) {
                if bs.Count > 2 && bs[0] == 75 {
                    if bs[1] == 85 {
                        check bs[2] != 82
                    }
                }
            }

            test "word" (string s) {
                check s != "schön"
            }

            test "record" (Point p) {
                check !(p.X > 5000 && p.X < 5010 && p.B == 200)
            }

            test "nested" (string s) {
                check Depth(s) < 3
            }

            """;
        const string Mixed = """
            test "plain" {
                check 1 == 1
            }

            test "adds" (int a, int b) within 1s tags quick {
                check a +% b == b +% a
            }

            test "rows" (int a) rows (1), (2) {
                check a != 2
            }

            test "never" (int x) within 1s {
                mut long i = 0
                while x == 77 {
                    i = i +% 1
                }
            }

            test "none" (Box b) rows (Box(1)) {
                check b.N() == 1
            }

            class Box(int n) {
                pub int N() => n
            }

            """;
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-fuzz");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            foreach (var (name, text) in new[] { ("hidden.kz", Hidden), ("mixed.kz", Mixed), ("cases/a.kz", "// expect: output\n// | 1\n\nprint(1)\n") })
            {
                var path = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text.ReplaceLineEndings("\n"));
            }

            var variables = new Dictionary<string, string?> { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache };

            (int Code, string Output, string Error) Own(params string[] words) => Lined(Tested(cache, "2", words, directory));

            // the number of an input and the counts of a search are each compiler's own
            (int Code, string Output, string Error) Both(params string[] words)
            {
                var expected = Lined(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. words], directory, TimeSpan.FromMinutes(5), variables));
                var own = Own(words);
                Assert.Equal((expected.Code, Uncounted(expected.Output), expected.Error), (own.Code, Uncounted(own.Output), own.Error));
                return own;
            }

            static (int Code, string Output, string Error) Lined((int Code, string Output, string Error) run) =>
                (run.Code, run.Output.ReplaceLineEndings("\n"), run.Error.ReplaceLineEndings("\n"));

            static string Uncounted(string output) => Milliseconds().Replace(SearchCounts().Replace(output, m => new string(m.Value.Where(c => !char.IsAsciiDigit(c)).ToArray())), "\"ms\":0");

            Assert.Equal(0, Own("--seed", "1", "hidden.kz").Code); // the control: a plain run finds none
            var found = Both("--seed", "1", "--fuzz", "2min", "hidden.kz").Output;
            Assert.EndsWith("\n6 tests: 0 passed, 6 failed, 0 not run\n", found, StringComparison.Ordinal);
            foreach (var input in new[] { "(1000003)", "([75, 85, 82])", "(\"sch\\u00F6n\")", "(Point(5001, 200, \"\"))", "(\"((()))\")", "(-69999999991)" })
            {
                Assert.Contains($"    input: {input}, the smallest found, at input ", found, StringComparison.Ordinal);
            }

            Assert.Equal(found, Own("--fuzz", "2min", "--seed", "1", "hidden.kz").Output);
            Both("--release", "--seed", "1", "--fuzz", "2min", "hidden.kz");
            Assert.Contains("\n    help: `kurz test --fuzz \"1min 5s\" --seed 7 --filter \"number\" hidden.kz` searches again with this seed\n", Both("--seed", "7", "--fuzz", "1min 5s", "--filter", "number", "hidden.kz").Output, StringComparison.Ordinal);

            Assert.Matches("^test \"adds\" [.]{3} ok [(][0-9]{4,} inputs, [1-9][0-9]* reached new code[)]\n8 tests: 1 passed, 0 failed, 7 not run\n$", Both("--seed", "1", "--fuzz", "2s", "--filter", "adds", "mixed.kz").Output);
            Assert.Contains("\n    call-timeout \"timed out after 1s\" at mixed.kz:13\n    input: (77), at input ", Both("--seed", "1", "--fuzz", "2min", "--filter", "never", "mixed.kz").Output, StringComparison.Ordinal);
            Both("--seed", "1", "--fuzz", "100ms", "--filter", "rows", "mixed.kz");
            Both("--seed", "1", "--fuzz", "1s", "--filter", "none", "mixed.kz");
            Both("--seed", "1", "--fuzz", "300ms", "--only", "quick", "--format", "json", "mixed.kz");

            foreach (var refused in new string[][] { ["--fuzz", "5", "mixed.kz"], ["--fuzz", "999us", "mixed.kz"], ["--fuzz", "1s", "--inputs", "5", "mixed.kz"], ["--fuzz", "1s", "--seeds", "5", "mixed.kz"], ["--accept", "--fuzz", "1s", "mixed.kz"], ["--fuzz", "1s", "cases"], ["--fuzz", "1s", "--filter", "plain", "mixed.kz"], ["--fuzz", "1s", "--filter", "absent", "mixed.kz"] })
            {
                var (code, output, error) = Both(refused);
                Assert.Equal((1, "", true), (code, output, error.StartsWith("error: ", StringComparison.Ordinal)));
            }

            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, "kurz")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [GeneratedRegex("at input [0-9]+|[0-9]+ inputs, [0-9]+ reached|\"inputs\":[0-9]+")]
    private static partial Regex SearchCounts();

    /// <summary>
    /// Y22 (issue 31): <c>--explore</c> of stage 1's <c>test</c> walks the orders <c>kurz test</c> walks and says the same of them: the order in which a message
    /// overtakes its sender, which a run without the option does not have, with the text that repeats it, in a test build and in one for release, whatever runs
    /// at once; a walk cut at its limit; each row, a test left out, one without inputs and the inputs, which stand once; a snapshot of another order; a run past
    /// its bound; and as events. <c>--schedule</c> runs one order, by its text, and what the three options refuse is what <c>kurz test</c> refuses. A
    /// variable of the runner in the environment of the command reaches no test.
    /// </summary>
    internal void Stage_1_walks_the_orders_of_a_tests_actors_as_this_command_does()
    {
        const string Actors = """
            actor Journal {
                mut string said = ""

                pub void Say(string word) {
                    said = "{said}{word}"
                }

                pub string All() => said
            }

            actor Echo(Journal journal) {
                pub void Say(string word) {
                    journal.Say(word)
                }
            }

            actor Sender(Echo echo, Journal journal) {
                pub void Go() {
                    send echo.Say("echo ")
                    send journal.Say("sender ")
                }
            }

            class Box(int n) {
                pub int N() => n
            }


            """;
        const string Overtaken = """
            test "overtaken" {
                journal = spawn Journal()
                echo = spawn Echo(journal)
                sender = spawn Sender(echo, journal)
                send sender.Go()
                advance 1s
                advance 1s
                advance 1s
                advance 1s
                check journal.All() == "sender echo "
            }

            """;
        const string Two = """
                journal = spawn Journal()
                a = spawn Echo(journal)
                b = spawn Echo(journal)
                send a.Say("a")
                send b.Say("b")
                advance 1s

            """;
        const string Rows = "test \"said\" (string never) rows (\"x\"), (\"x\"), (\"ba\") {\n" + Two + "    check journal.All() != never\n}\n\ntest \"left out\" skip \"no server\" {\n    check false\n}\n\n"
            + "test \"none\" (Box b) rows (Box(1)) {\n    check b.N() == 1\n}\n\ntest \"late\" within 200ms {\n    Environment.Sleep(10s)\n}\n";
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-explore");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            foreach (var (name, program) in new[]
            {
                ("a.kz", Actors + Overtaken), ("rows.kz", Actors + Rows), ("cut.kz", Actors + Overtaken.Replace("== \"sender echo \"", "!= \"\"", StringComparison.Ordinal) + "test \"alone\" {\n    check true\n}\n"),
                ("snap.kz", Actors + "test \"said\" {\n" + Two + "    check snapshot(journal.All(), \"ab\")\n}\n"), ("cases/a.kz", "// expect: output\n// | 1\n\nprint(1)\n"),
            })
            {
                var path = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, program.ReplaceLineEndings("\n"));
            }

            var variables = new Dictionary<string, string?> { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache };

            (int Code, string Output, string Error) Both(params string[] words)
            {
                var expected = Lined(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "7", .. words], directory, TimeSpan.FromMinutes(5), variables));
                var own = Lined(Tested(cache, "2", ["--seed", "7", .. words], directory));
                Assert.True(expected == own, $"{string.Join(' ', words)}: {Told(expected)}\nof this command, and of the compiler written in Kurz {Told(own)}");
                return own;
            }

            // a run that ends by a signal shows how far it came (issue K1477)
            static string Told((int Code, string Output, string Error) run) => $"code {run.Code}, {run.Output.Length} characters, the last of them\n{run.Output[^Math.Min(run.Output.Length, 600)..]}{run.Error}";

            static (int Code, string Output, string Error) Lined((int Code, string Output, string Error) run) =>
                (run.Code, Milliseconds().Replace(run.Output.ReplaceLineEndings("\n"), "\"ms\":0"), run.Error.ReplaceLineEndings("\n"));

            Assert.Equal((0, "test \"overtaken\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Both("a.kz")); // the control: the order the seed draws has it right
            Assert.Matches("^test \"overtaken\" [.]{3} ok [(][0-9]+ schedules[)]\n", Both("--explore", "0", "a.kz").Output);
            var found = Both("--explore", "--jobs", "1", "a.kz").Output;
            Assert.Contains("(echo sender  == sender echo )", found, StringComparison.Ordinal);
            var text = OrderShown().Match(found).Groups[1].Value;
            Assert.NotEmpty(text);
            Assert.Equal(found, Both("--explore", "--jobs", "6", "a.kz").Output);
            Both("--release", "--explore", "a.kz");
            Assert.Contains($",\"schedule\":\"{text}\"}}\n", Both("--explore", "--format", "json", "a.kz").Output, StringComparison.Ordinal);
            Assert.Equal((1, found.Replace($"    help: `kurz test --seed 7 --schedule {text} a.kz` repeats this run\n", "", StringComparison.Ordinal), ""), Both("--schedule", text, "a.kz"));
            Assert.Equal(0, Both("--schedule", text[..8], "a.kz").Code); // the plain order
            Assert.Contains("\n    this program does not have the order of `--schedule`: at choice 1 it takes 90, ", Both("--schedule", text[..8] + "-1.90", "a.kz").Output, StringComparison.Ordinal);
            Assert.Contains(": it names choice 9000, and this run made ", Both("--schedule", text[..8] + "-9000.1", "a.kz").Output, StringComparison.Ordinal);

            var rows = Both("--explore", "0", "--allow-skips", "rows.kz").Output;
            Assert.Contains("\ntest \"said\" ... ok (100 inputs)\n    note: `--explore` runs the generated inputs in the plain order alone\ntest \"left out\" ... skipped (no server)\n", rows, StringComparison.Ordinal);
            Assert.EndsWith("\n8 tests: 4 passed, 2 failed, 2 not run\n", rows, StringComparison.Ordinal);
            Both("--schedule", OrderShown().Match(rows).Groups[1].Value, "rows.kz");
            Assert.Contains("\n    help: the text came in an order of `--explore` or `--schedule`, and `--accept` stores that of a run without them; ", Both("--explore", "0", "snap.kz").Output, StringComparison.Ordinal);
            Assert.Contains("\n    exploration cut after 2 schedules, none of them failed\n", Both("--explore", "--max-schedules", "2", "cut.kz").Output, StringComparison.Ordinal);

            foreach (var refused in new string[][]
            {
                ["--explore", "--schedule", "7f3a9c21", "a.kz"], ["--seeds", "2", "--explore", "a.kz"], ["--schedule", "7f3a9c21", "--seeds", "2", "a.kz"], ["--accept", "--explore", "a.kz"],
                ["--schedule", "7f3a9c21", "--accept", "a.kz"], ["--max-schedules", "3", "a.kz"], ["--explore", "2147483648", "a.kz"], ["--explore", "--max-schedules", "0", "a.kz"], ["--schedule", "4.1", "a.kz"],
                ["--fuzz", "1s", "--explore", "a.kz"], ["--explore", "cases"], ["--schedule", "7f3a9c21", "cases"], ["--schedule", "00000000-1.1", "a.kz"],
            })
            {
                var (code, output, error) = Both(refused);
                Assert.Equal((1, "", true), (code, output, error.StartsWith("error: ", StringComparison.Ordinal)));
            }

            foreach (var name in new[] { "KURZ_SCHEDULE", "KURZ_CHOICES", "KURZ_INPUTS", "KURZ_SNAPSHOTS", "KURZ_VALUES" })
            {
                variables[name] = "x";
            }

            Assert.Equal((0, "test \"overtaken\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""),
                Lined(Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", stage1.TestIr, "--seed", "7", "a.kz"], directory, BuildLimit, variables)));
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, "kurz")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [GeneratedRegex("--schedule ([0-9a-f]{8}(?:-[0-9]+[.][0-9]+)+) ")]
    private static partial Regex OrderShown();

    /// <summary>
    /// Y23 (issue 31): <c>--watch</c> of stage 1's <c>test</c> does what <see cref="WatchTests"/> holds <c>kurz test --watch</c> to, scene by scene: the tests a save
    /// runs and what an ended run leaves, the files that count and those that do not, the seed, a folder's program, a terminal and its keys, and the refusals.
    /// </summary>
    internal void Stage_1_watches_a_program_as_this_command_does()
    {
        Action<WatchTests>[] scenes =
        [
            w => w.A_save_runs_the_tests_it_reaches_and_a_failed_test_until_it_passes(),
            w => w.A_save_while_the_tests_run_ends_them_and_no_process_of_theirs_is_left(),
            w => w.The_generated_inputs_of_a_test_run_on_a_save_that_reaches_them_and_a_save_ends_them(),
            w => w.The_line_of_rows_that_run_alone_is_settled_once_it_stands_and_fails_no_watch(),
            w => w.A_program_that_a_test_started_is_gone_after_a_save_and_after_an_interrupt(),
            w => w.A_watch_that_is_killed_while_its_tests_run_leaves_neither_a_program_nor_a_folder(),
            w => w.A_watch_whose_folder_is_deleted_says_so_and_ends_with_1(again: false),
            w => w.A_watch_whose_folder_is_deleted_says_so_and_ends_with_1(again: true),
            w => w.A_watch_whose_folder_gets_another_name_or_place_says_so_and_ends_with_1("sold"),
            w => w.A_watch_whose_folder_gets_another_name_or_place_says_so_and_ends_with_1("elsewhere/shop"),
            w => w.A_file_that_Git_ignores_starts_no_run(),
            w => w.One_drawn_seed_holds_for_the_whole_watch(),
            w => w.A_file_a_test_writes_starts_no_run_and_is_named_and_one_a_person_writes_runs_every_test(),
            w => w.A_folders_program_takes_a_new_file_and_JSON_has_a_summary_for_each_run(),
            w => w.A_folder_inside_a_folders_program_is_watched_from_its_first_file_on(),
            w => w.A_folder_outside_that_project_kz_names_is_watched_from_the_run_that_reads_it_on(),
            w => w.A_folder_that_a_link_names_is_passed_over_one_that_leads_back_into_its_own_among_them(),
            w => w.On_a_terminal_a_line_waits_for_the_keys_Enter_runs_every_test_and_q_ends_the_watch_by_its_state(),
            w => w.What_a_watch_does_not_go_with_ends_the_command_at_once(null, "error: watch (not with --changed)\n", "--changed", "a.kz"),
            w => w.What_a_watch_does_not_go_with_ends_the_command_at_once(null, "error: watch (not with --accept)\n", "--accept", "a.kz"),
            w => w.What_a_watch_does_not_go_with_ends_the_command_at_once("true", "error: watch (CI is set)\n", "a.kz"),
            w => w.What_a_watch_does_not_go_with_ends_the_command_at_once(null, "error: --watch takes a program, not case files\n", "cases"),
            w => w.What_a_watch_does_not_go_with_ends_the_command_at_once(null, "error: the source cannot be read\n", "missing.kz"),
        ];
        foreach (var scene in scenes)
        {
            using var watch = new WatchTests(stage1.Executable, [.. Std, "--runtime", stage1.TestIr]);
            scene(watch);
        }
    }

    /// <summary>
    /// Y26 (issue 31): <c>--coverage</c> of stage 1's <c>test</c> writes the report <c>kurz test</c> writes, of a test that fails, one that crashes, one past its
    /// bound and one that ends its process, of the program of a <c>mock</c>, rows and a generic function, of a folder with every construct whose code stands at a place of its own and
    /// a value for the run, of tests that call nothing or are left out, in a test build and in one for release, whatever runs at once; as a table, as events, as the lines of lcov
    /// and as pages. What the option refuses, a program with nothing to count and tools that are missing among it, is what <c>kurz test</c> refuses. The
    /// templates of keywords, which need a grant that <c>kurz</c> takes from no command line, count as <c>CoverageTests</c> has them.
    /// </summary>
    internal void Stage_1_counts_what_the_tests_run_as_this_command_does()
    {
        const string Keywords = """
            keyword again <int times> <block body> {
                for i in 0..<times {
                    body
                }
            }

            keyword never <block body> {
                if false {
                    body
                }
            }

            int Twice(int n) {
                mut total = n
                again 2 {
                    total = total + n
                }

                never {
                    total = 0
                }

                return total
            }

            naked long One() {
                asm("ret")
            }

            test "t" {
                check Twice(1) == 3
            }

            """;
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-coverage");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            foreach (var (name, program) in new[]
            {
                ("shop.kz", CoverageTests.Shop), ("late.kz", CoverageTests.Late), ("mocked.kz", CoverageTests.Mocked), ("all/project.kz", ""), ("all/all.kz", CoverageTests.Everything), ("keywords.kz", Keywords), ("holes.kz", CoverageTests.Holes),
                ("all/more.kz", "int More(int n) => n + 1\n\ntest \"more\" {\n    check More(1) == 2\n}\n"),
                ("words/project.kz", "allow keywords\n"), ("words/k.kz", "keyword twice <block body> {\n    body\n    if 1 > 2 {\n        print(\"never\")\n    }\n    body\n}\n"),
                ("words/a.kz", "test \"used\" {\n    twice {\n        check 1 == 1\n    }\n}\n"), ("alone.kz", "test \"calls nothing\" {\n    check 1 == 1\n}\n"),
                ("apart.kz", "int F(int x) {\n    return x\n}\n\ntest \"calls nothing\" {\n    check 1 == 1\n}\n\ntest \"left out\" skip \"no server\" {\n    check F(1) == 1\n}\n"), ("cases/a.kz", "// expect: output\n// | 1\n\nprint(1)\n"),
            })
            {
                var path = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, program.ReplaceLineEndings("\n"));
            }

            var variables = new Dictionary<string, string?> { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache };
            variables["LLVM_PROFILE_FILE"] = Path.Combine(directory, "of-the-caller.profraw");

            (int Code, string Output, string Error) Both(params string[] words)
            {
                var expected = Lined(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "7", "--coverage", .. words], directory, TimeSpan.FromMinutes(5), variables));
                var own = Own(words);
                Assert.Equal(expected, own);
                return own;
            }

            (int Code, string Output, string Error) Own(params string[] words) =>
                Lined(Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", words.Contains("--release") ? stage1.ReleaseIr : stage1.TestIr, "--seed", "7", "--coverage", .. words], directory, BuildLimit, variables));

            static (int Code, string Output, string Error) Lined((int Code, string Output, string Error) run) =>
                (run.Code, Milliseconds().Replace(run.Output.ReplaceLineEndings("\n"), "\"ms\":0"), run.Error.ReplaceLineEndings("\n"));

            // what the command writes to the file or the folder that an option names, taken away behind it
            string Beside(string option, string name, Func<string, string> read, params string[] words)
            {
                var path = Path.Combine(directory, name);
                Assert.Equal(0, Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--coverage", option, name, .. words], directory, TimeSpan.FromMinutes(5), variables).Code);
                var expected = read(path);
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: true);
                }

                File.Delete(path);
                Assert.Equal(0, Own([option, name, .. words]).Code);
                Assert.Equal(expected, read(path));
                return expected;
            }

            Assert.Contains("\nshop.kz      13/24  54%   3/6\n  not run: 2, 14-15, 17-18, 24-26, 32-33, 36; never called: `User.Short` (line 2), `Never` (line 24), `main` (line 36)\n", Both("shop.kz").Output, StringComparison.Ordinal);
            Assert.Contains("\n{\"type\":\"coverage\",\"name\":\"total\",\"lines\":{\"count\":24,", Both("--format", "json", "shop.kz").Output, StringComparison.Ordinal);
            Assert.Contains("\nlate.kz      12/15  80%   3/3\n  not run: 7, 12, 17\n", Both("--jobs", "1", "late.kz").Output, StringComparison.Ordinal);
            Both("--release", "late.kz");
            Assert.Contains("\nmocked.kz     10/10 100%   5/5\n", Both("mocked.kz").Output, StringComparison.Ordinal);
            Assert.Contains("\nFNDA:2,Same\n", Beside("--lcov", "mocked.lcov", p => File.ReadAllText(p).ReplaceLineEndings("\n"), "mocked.kz"), StringComparison.Ordinal);
            Assert.Matches(@"all\.kz +([0-9]+)/\1 100% +22/22\n", Both("all").Output);
            Both("--release", "all");
            Assert.Matches(@"k\.kz +[0-9]+/[0-9]+ .*\n  not run: 4-5\n", Both("words").Output); // the lines of a template count in the file that declares the keyword (J1, F10)
            Assert.Contains("all.kz", Beside("--html", "pages", p => string.Join('\n', Directory.GetFiles(p, "*.html", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(f => Path.GetRelativePath(p, f))), "all"), StringComparison.Ordinal);
            Assert.Contains("\n  not run: 1-3; never called: `F` (line 1)\n", Both("--allow-skips", "apart.kz").Output, StringComparison.Ordinal);
            Both("--allow-skips", "--filter", "left out", "apart.kz"); // no process counts
            Assert.EndsWith("\nkeywords.kz     16/20  80%   3/3\n  not run: 9-10, 20-21\ntotal           16/20  80%   3/3\n", Own("--allow", "keywords", "--allow", "raw", "keywords.kz").Output, StringComparison.Ordinal);
            Assert.Equal(0, Own("--allow", "keywords", "--html", "holes", "holes.kz").Code);
            Assert.Equal(CoverageTests.HolesNotRun, CoverageTests.NotRun(Path.Combine(directory, "holes")));

            foreach (var refused in new string[][]
            {
                ["alone.kz"], ["cases"], ["--seeds", "2", "shop.kz"], ["--explore", "shop.kz"], ["--schedule", "7f3a9c21", "shop.kz"], ["--changed", "shop.kz"], ["--fuzz", "1s", "shop.kz"],
            })
            {
                var (code, output, error) = Both(refused);
                Assert.Equal((1, "", true), (code, output, error.StartsWith("error: ", StringComparison.Ordinal)));
            }

            var unwritten = Own("--filter", "adds", "--lcov", Path.Combine("absent", "shop.lcov"), "shop.kz"); // the note under it is the system's words
            Assert.Equal((1, true), (unwritten.Code, unwritten.Error.StartsWith($"error: coverage ({Path.Combine("absent", "shop.lcov")} cannot be written)\n  note: ", StringComparison.Ordinal)));
            Assert.Contains("\ntotal        10/24  41%   2/6\n", unwritten.Output, StringComparison.Ordinal);

            if (OperatingSystem.IsLinux())
            {
                var alone = Directory.CreateDirectory(Path.Combine(directory, "tools")).FullName; // a clang with nothing beside it
                File.CreateSymbolicLink(Path.Combine(alone, "clang-23"), stage1.Toolchain.Clang.Path);
                variables["PATH"] = alone;
                var bare = Path.Combine(directory, "bare.ll"); // stage 1 takes the clang that its runtime names
                File.WriteAllText(bare, File.ReadAllText(stage1.TestIr).Replace($"\n; clang: {stage1.Toolchain.Clang.Path}\n", $"\n; clang: {Path.Combine(alone, "clang-23")}\n", StringComparison.Ordinal));
                const string NoData = "error: coverage (llvm-profdata was not found)\n", NoReport = "error: coverage (llvm-cov was not found)\n";
                var both = Missing(); // one run names each piece that is missing
                Assert.Contains(NoData, both, StringComparison.Ordinal);
                Assert.Contains(NoReport, both, StringComparison.Ordinal);
                File.CreateSymbolicLink(Path.Combine(alone, "llvm-profdata-23"), CoverageTools.Find(stage1.Toolchain.Clang, Environment.GetEnvironmentVariable("PATH"), windows: false, CoverageTools.Ask, TextWriter.Null)!.Profdata);
                var one = Missing();
                Assert.DoesNotContain(NoData, one, StringComparison.Ordinal);
                Assert.Contains(NoReport, one, StringComparison.Ordinal);

                string Missing()
                {
                    var expected = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--coverage", "shop.kz"], directory, TimeSpan.FromMinutes(5), variables);
                    Assert.Equal(expected, Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", bare, "--coverage", "shop.kz"], directory, BuildLimit, variables));
                    return expected.Error;
                }
            }

            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, "kurz")));
            Assert.False(File.Exists(variables["LLVM_PROFILE_FILE"])); // the variable of the command's own environment reaches no test
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Y21, Y22 (issue 31, S37): an interrupt ends a run of seeds, a walk and a run of the changes of stage 1's <c>test</c> as it ends this command's. The
    /// processes of the tests end, what ended before it counts and the rest is not run, the exit code is 130 and nothing stays in the cache folder, whether
    /// the interrupt comes to the command alone or to its processes too, as a key of a terminal sends it.
    /// </summary>
    internal void Stage_1_ends_a_long_run_on_an_interrupt_as_this_command_does()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no call sends one process an interrupt there
        }

        var root = Path.Combine(stage1.Toolchain.Directory, "stage1-interrupt");
        var cache = Path.Combine(root, "cache");
        var folder = Path.Combine(root, "programs");
        var started = Path.Combine(root, "started");
        var file = Path.Combine(folder, "a.kz");
        var says = $"    File.WriteAll(\"{started}\", \"x\".Bytes) else {{\n        IoError e => return\n    }}\n";
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(file, "test \"quick\" {\n    check true\n}\n\ntest \"slow\" {\n" + says + "    Environment.Sleep(50s)\n}\n");
            foreach (var (words, runs) in new (string[], string)[] { (["--seeds", "2"], "2 seeds"), (["--explore"], "1 schedule") })
            {
                var counts = (130, $"test \"quick\" ... ok ({runs})\n2 tests: 1 passed, 0 failed, 1 not run\n", "");
                Assert.Equal(counts, Ended(false, false, false, words));
                Assert.Equal(counts, Ended(true, false, false, words));
                Assert.Equal(counts, Ended(true, true, false, words));
            }

            // the value for the run (Y15), which neither blames (issue K1368)
            File.WriteAllText(file, "data Waits(int Of)\n\nWaits Waited() {\n" + says.Replace("=> return", "=> return Waits(0)", StringComparison.Ordinal) + "    Environment.Sleep(50s)\n    return Waits(1)\n}\n\nper run Waits Slow = Waited()\n\ntest \"one\" {\n    check Slow.Of == 1\n}\n");
            foreach (var words in new string[][] { ["--seeds", "2"], ["--explore"] })
            {
                Assert.Equal((130, "1 test: 0 passed, 0 failed, 1 not run\n", ""), Ended(true, false, false, words));
                Assert.Equal((130, "1 test: 0 passed, 0 failed, 1 not run\n", ""), Ended(false, false, false, words));
            }

            // the tests with no change, the first of which never ends
            File.WriteAllText(file, "int Step() => 0\n\nvoid Wait() {\n    mut i = 0\n    while i < 1 {\n        i = i + Step()\n    }\n}\n\ntest \"first\" {\n" + says + "    Wait()\n}\n\ntest \"second\" {\n    Wait()\n}\n");
            var whole = Ended(true, false, false, "--mutate");
            Assert.Equal(Ended(false, false, false, "--mutate"), whole);
            Assert.Equal(whole, Ended(true, true, false, "--mutate"));
            Assert.Matches("^[0-9]+ mutants: 0 caught, 0 survived, 0 refused, 0 failed to run, [1-9][0-9]* not run \\(seed 5\\)\n$", whole.Output);

            // the changes, two of which never end
            File.WriteAllText(file, "int Turns() => 1\n\nvoid Wait(int turns) {\n    mut i = 0\n    while i < turns {\n        i = i + 1\n    }\n}\n\ntest \"waits\" {\n    Wait(Turns())\n}\n");
            foreach (var all in new[] { false, true })
            {
                var (code, output, error) = Ended(true, all, true, "--mutate");
                var lines = output.TrimEnd('\n').Split('\n');
                Assert.Equal(130, code);
                Assert.Matches("^7 mutants: .* [1-9] not run \\(seed 5\\)$", lines[^1]);
                Assert.DoesNotContain(lines, l => l.Contains("taken out", StringComparison.Ordinal) && l.Contains("caught", StringComparison.Ordinal));
                Assert.DoesNotContain(lines, string.IsNullOrEmpty);
                Assert.Matches("^7 mutants; the tests took [0-9]+ ms with no change\n(help: `kurz test --mutate .*` repeats this run\n)?$", error); // the help where a change survived before the interrupt
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        // `all` sends the interrupt to the processes of the command too, and `line` once the command wrote a line, else once a test says that it runs
        (int Code, string Output, string Error) Ended(bool own, bool all, bool line, params string[] words)
        {
            File.Delete(started);
            string[] command = own ? [stage1.Executable, "test", .. Std, "--runtime", stage1.TestIr] : [CommandTests.Host, CommandTests.Dll, "test"];
            var start = new ProcessStartInfo(all ? "setsid" : command[0]) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var word in (string[])[.. all ? command : command[1..], "--seed", "5", "--jobs", line ? "2" : "1", .. words, "a.kz"])
            {
                start.ArgumentList.Add(word);
            }

            foreach (var (name, value) in new Dictionary<string, string?> { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, ["XDG_CACHE_HOME"] = cache })
            {
                start.Environment[name] = value;
            }

            using var run = Process.Start(start)!;
            var error = run.StandardError.ReadToEndAsync();
            var first = line ? run.StandardOutput.ReadLine() + "\n" : "";
            Assert.True(line || SpinWait.SpinUntil(() => File.Exists(started) || run.HasExited, BuildLimit), "no test ran");
            using var sent = Process.Start("sh", ["-c", string.Create(CultureInfo.InvariantCulture, $"kill -INT {(all ? "-" : "")}{run.Id}")]);
            var output = first + run.StandardOutput.ReadToEnd();
            run.WaitForExit();
            Assert.DoesNotContain(Directory.EnumerateDirectories("/proc"), p => new DirectoryInfo(Path.Combine(p, "cwd")).LinkTarget?.StartsWith(root, StringComparison.Ordinal) ?? false);
            Assert.Empty(Directory.EnumerateDirectories(cache, Build.Place.Prefix + "*", SearchOption.AllDirectories));
            return (run.ExitCode, output, error.GetAwaiter().GetResult());
        }
    }

    /// <summary>
    /// Y16 (issue 79): what a test of stage 1's <c>test</c> started ends at the test's bound, a process whose parent ended before it among them, in the
    /// test's group on Linux and its job on Windows, and no line of the command's own actors stands beside the test's words; on Linux a signal to the
    /// command alone ends it too, and then the command.
    /// </summary>
    internal void Stage_1_ends_what_a_test_started_at_its_bound_and_at_a_signal()
    {
        var folder = Path.Combine(stage1.Toolchain.Directory, "stage1-bound");
        var file = Path.Combine(folder, "a.kz");
        var pid = Path.Combine(folder, "pid");
        var own = $"held{Environment.ProcessId}"; // the name of the process on Windows, where the test does not learn its number
        var windows = OperatingSystem.IsWindows();
        Directory.CreateDirectory(folder);
        try
        {
            if (windows)
            {
                File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), Path.Combine(folder, own + ".exe"));
            }

            var line = windows
                ? $"\"cmd\").Args([\"/c\", \"start /b {own}.exe -n 47 127.0.0.1 > nul & ping -n 47 127.0.0.1 > nul\"])"
                : "\"/bin/sh\").Args([\"-c\", \"(sleep 47 </dev/null >/dev/null 2>&1 & echo $! > part; mv part pid); sleep 47\"])";
            string Program(string bound) => $"test \"starts\"{bound} {{\n    Command.New({line}.Status() else {{\n        IoError e => throw \"{{e}}\"\n        ExitError e => throw \"{{e}}\"\n    }}\n}}\n";
            bool Lives() => windows ? Process.GetProcessesByName(own).Length > 0 : File.Exists(pid) && CaptureTests.Lives(File.ReadAllText(pid).Trim());

            File.WriteAllText(file, Program(" within 2s"));
            var (code, output, error) = Ended(0);
            Assert.Equal((1, ""), (code, error));
            Assert.Contains("call-timeout \"timed out after 2s\" at ", output, StringComparison.Ordinal);

            File.WriteAllText(file, Program(""));
            foreach (var signal in windows ? [] : new[] { 1, 2, 3, 15 })
            {
                Assert.Equal((128 + signal, "", ""), Ended(signal));
            }

            (int Code, string Output, string Error) Ended(int signal)
            {
                File.Delete(pid);
                var start = new ProcessStartInfo(stage1.Executable) { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var word in (string[])["test", .. Std, "--runtime", stage1.TestIr, "a.kz"])
                {
                    start.ArgumentList.Add(word);
                }

                foreach (var (name, value) in new Dictionary<string, string?> { ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null })
                {
                    start.Environment[name] = value;
                }

                using var run = Process.Start(start)!;
                var said = run.StandardOutput.ReadToEndAsync();
                var wrong = run.StandardError.ReadToEndAsync();
                Assert.True(SpinWait.SpinUntil(() => Lives() || run.HasExited, BuildLimit) && !run.HasExited, "the test started no process");
                if (signal != 0)
                {
                    using var sent = Process.Start("sh", ["-c", string.Create(CultureInfo.InvariantCulture, $"kill -{signal} {run.Id}")]);
                }

                run.WaitForExit();
                Assert.True(SpinWait.SpinUntil(() => !Lives(), TimeSpan.FromSeconds(10)), $"what the test started still runs 10 s after the command ended with {run.ExitCode}");
                return (run.ExitCode, said.GetAwaiter().GetResult(), wrong.GetAwaiter().GetResult());
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    /// Y21 (issue 31): under <c>--mutate</c> stage 1's <c>test</c> makes the changes <c>kurz test</c> makes and says of each what this command says, but for
    /// the words of a V10, with its exit code: a change that a test catches, one that none does and one the checker refuses, a program with a grant, a folder
    /// inside it and a sample, a snapshot, a value for the run, a bound of time, rows and generated inputs, the runs that take no change, the options that
    /// stand beside it in no command, and the copy of the program's folder each job gives its programs, put back for each and taken away at the end.
    /// </summary>
    internal void Stage_1_makes_each_change_of_a_program_as_this_command_does()
    {
        const string Two = "int Two() => 2\n\ntest \"it's $two\" {\n    check Two() < 3\n}\n";
        const string Count = "long Count(long limit) {\n    mut long n = 0\n    while n < limit {\n        n = n + 1\n    }\n\n    return n\n}\n\n";
        var root = Path.Combine(stage1.Toolchain.Directory, "stage1-mutate");
        var cache = Path.Combine(root, "cache");
        var folder = Path.Combine(root, "programs");
        Directory.CreateDirectory(cache);
        try
        {
            Written("a.kz", "bool Adult(int age) => age >= Limit(age)\n\nint Limit(int age) {\n    n = age / 1000\n    return 18 + n\n}\n\ntest \"adult\" {\n    check Adult(30)\n    check !Adult(3)\n}\n");
            Counted("7 mutants: 3 caught, 2 survived, 2 refused, 0 failed to run, 0 not run (seed 5)", 1, "a.kz");
            Counted("7 mutants: 3 caught, 2 survived, 2 refused, 0 failed to run, 0 not run (seed 5)", 1, "--release", "--jobs", "1", "a.kz");
            Written("whole.kz", "bool Adult(int age) => age >= 18\n\ntest \"adult\" {\n    check Adult(18)\n    check !Adult(17)\n}\n");
            Assert.Contains("\"output\":\"3 mutants: 3 caught, ", Both("--format", "json", "whole.kz").Output, StringComparison.Ordinal);

            Written("shop/project.kz", "allow raw\n");
            Written("shop/a.kz", "use shapes\n\nint One() {\n    x = 1\n    raw {\n        return *&x\n    }\n}\n\n/// ```\n/// check Four() == 4\n/// ```\nint Four() => shapes.Area(2)\n\ntest \"one\" {\n    check One() == 1\n}\n");
            Written("shop/shapes/a.kz", "pub int Area(int side) => side * side\n");
            var (_, output, _) = Both("shop");
            Assert.Contains("caught by test \"one\": `1` changed to `0`\n", output, StringComparison.Ordinal);
            Assert.Contains("mutant shop/shapes/a.kz:1:32 caught by test shop/a.kz: \"Four (line 10)\": `*` changed to `/`\n", output, StringComparison.Ordinal);

            Written("snap.kz", "int Two() => 2\n\ndata Halves(int Of)\n\nper run Halves Start = Halves(10 / Two())\n\ntest \"two\" {\n    check snapshot(Start.Of, \"5\")\n}\n");
            (_, output, _) = Both("snap.kz");
            Assert.Contains("caught by the value for the run `Start`: `2` changed to `0`\n", output, StringComparison.Ordinal);
            Assert.Contains("caught by test \"two\": `/` changed to `*`\n", output, StringComparison.Ordinal);
            Written("bound.kz", Count + "test \"counts\" within 2s {\n    check Count(3) == 3\n}\n\ntest \"again\" {\n    check Count(3) == 3\n}\n");
            Assert.Contains("mutant bound.kz:4:9 caught by the bound of time of test \"counts\": `n = n + 1` taken out\n", Both("--filter", "counts", "bound.kz").Output, StringComparison.Ordinal);
            Written("inputs.kz", "int Sum(int a, int b) => a +% b\n\ntest \"adds\" (int a, int b) rows (1, 2), (3, 4) {\n    check Sum(a, b) == b +% a\n}\n\ntest \"shape\" (List<int> xs) {\n    check Size(xs) == xs.Count\n}\n\nint Size(List<int> xs) => xs.Count + 0\n");
            Assert.Contains("caught by test \"adds\" (1, 2): `+%` changed to `-%`\n", Both("inputs.kz").Output, StringComparison.Ordinal);
            Written("lint.kz", "/// ```\n/// check Md5.Hash(Bytes()).Count == 16 * One()\n/// ```\nint One() => 1\n"); // a lint of the sample
            Counted("1 mutant: 1 caught, 0 survived, 0 refused, 0 failed to run, 0 not run (seed 5)", 0, "lint.kz");
            Assert.StartsWith("error: a test fails with no change made, so no mutant ran\n", Both("--warnings-as-errors", "lint.kz").Error, StringComparison.Ordinal);
            Written("quote.kz", Two);
            Assert.EndsWith(" quote.kz` repeats this run\n", Both("--filter", "it's $two", "quote.kz").Error, StringComparison.Ordinal);

            // no run of a change at all
            Written("none.kz", "int Same(int a) => a\n\ntest \"same\" {\n    check Same(2) == 2\n}\n");
            Written("red.kz", Two.Replace("< 3", "> 3", StringComparison.Ordinal));
            Written("half.kz", Two + "\ntest \"slow\" skip \"not here\" {\n    check false\n}\n");
            Written("refused.kz", "int Same(int a) {\n    n = a\n    return n\n}\n\ntest \"same\" {\n    check Same(2) == 2\n}\n");
            Written("cases/a.kz", "// expect: output\n// | 1\n\nprint(1)\n");
            Assert.EndsWith("error: no mutant ran in refused.kz, the checker refused all 1\n", Both("refused.kz").Error, StringComparison.Ordinal);
            Counted("1 mutant: 0 caught, 1 survived, 0 refused, 0 failed to run, 0 not run (seed 5)", 1, "--allow-skips", "half.kz");
            foreach (var words in new string[][] { ["none.kz"], ["red.kz"], ["half.kz"], ["cases"], ["--accept", "quote.kz"], ["--seeds", "2", "quote.kz"], ["--explore", "quote.kz"], ["--fuzz", "1s", "quote.kz"], ["--watch", "quote.kz"], ["--changed", "quote.kz"], ["--coverage", "quote.kz"] })
            {
                var (code, said, error) = Both(words);
                Assert.True(code == 1 && said == "" && error.StartsWith("error: ", StringComparison.Ordinal), string.Join(' ', words) + "\n" + said + error);
            }

            // the changed program that writes the file and the one that removes the folder leave the next one a folder as it was
            folder = Path.Combine(root, "files");
            Written("a.kz", "bool Never() => false\n\nint Read(string path) {\n    if Never() {\n        File.WriteAll(\"data.txt\", \"gone\".Bytes) else {\n            IoError e => return 1\n        }\n        File.Delete(\"sub/b.txt\") else {\n            IoError e => return 1\n        }\n        Directory.Delete(\"sub\") else {\n            IoError e => return 1\n        }\n    }\n\n    bytes = File.ReadAll(path) else {\n        IoError e => return 2\n    }\n    return bytes.Count + 7 - 7\n}\n\nint Spare() => 7\n\ntest \"reads\" {\n    check Read(\"data.txt\") == 5\n    check Read(\"sub/b.txt\") == 3\n    check Read(\"link\") == Read(\"sub/b.txt\")\n    check Spare() > -1\n}\n");
            Written("data.txt", "hello");
            Written("sub/b.txt", "two");
            if (OperatingSystem.IsWindows())
            {
                Written("link", "two"); // a link needs a right of its own there
            }
            else
            {
                File.CreateSymbolicLink(Path.Combine(folder, "link"), Path.Combine(folder, "sub", "b.txt")); // into the folder, so that a copy's leads into the copy
            }

            (_, output, _) = Both("--jobs", "1", "a.kz");
            Assert.Contains("the condition `Never()` turned\n", output, StringComparison.Ordinal);
            Assert.Contains("survived: `7` changed to `0`\n    int Spare() => 7\n    no test failed\n", output, StringComparison.Ordinal);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(folder, "data.txt")));

            // a read-only file of the folder, and a file and a folder a test makes read-only, go with the copy, and the next change finds the copy as the folder is (issue K1371)
            folder = Path.Combine(root, "closed");
            var (mark, file, made) = OperatingSystem.IsWindows() ? ("\"attrib\").Args([\"+r\"", "made\\\\in.txt", "made") : ("\"chmod\").Args([\"a-w\"", "made/in.txt", "made");
            const string Fails = " else {\n        IoError => check false\n";
            Written("a.kz", $"int Twice(int n) => n * 2\n\nint Spare() => 7\n\ntest \"marks\" {{\n    Directory.Create(\"made\"){Fails}    }}\n    File.WriteAll(\"made/in.txt\", \"in\".Bytes){Fails}    }}\n    for path in [\"{file}\", \"{made}\"] {{\n        Command.New({mark}, path]).Status(){Fails}        ExitError => check false\n        }}\n    }}\n    check Twice(2) == 4\n    check Spare() > -1\n}}\n");
            Written("kept.txt", "kept");
            var kept = Path.Combine(folder, "kept.txt");
            File.SetAttributes(kept, File.GetAttributes(kept) | FileAttributes.ReadOnly);
            try
            {
                Counted("3 mutants: 2 caught, 1 survived, 0 refused, 0 failed to run, 0 not run (seed 5)", 1, "--jobs", "1", "a.kz"); // the change of `Spare` survives where the copy is the folder again
                Assert.True(File.GetAttributes(kept).HasFlag(FileAttributes.ReadOnly), "the folder's own file lost what it had");
            }
            finally
            {
                File.SetAttributes(kept, FileAttributes.Normal);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        void Written(string name, string text)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        void Counted(string counts, int code, params string[] words)
        {
            var ran = Both(words);
            Assert.Equal((code, counts), (ran.Code, ran.Output.TrimEnd('\n').Split('\n')[^1]));
        }

        (int Code, string Output, string Error) Both(params string[] words)
        {
            var variables = new Dictionary<string, string?> { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache };
            var expected = Lined(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "5", "--mutate", .. words], folder, TimeSpan.FromMinutes(5), variables));
            var own = Lined(Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", words.Contains("--release") ? stage1.ReleaseIr : stage1.TestIr, "--seed", "5", "--mutate", .. words], folder, BuildLimit, variables));
            Assert.Equal(expected, own);
            Assert.Empty(Directory.EnumerateDirectories(cache, Build.Place.Prefix + "*", SearchOption.AllDirectories)); // the copies go with the run
            return own;
        }

        static (int Code, string Output, string Error) Lined((int Code, string Output, string Error) run) =>
            (run.Code, Unseen().Replace(Milliseconds().Replace(run.Output.ReplaceLineEndings("\n"), "\"ms\":0"), "no $1 is visible here"), Took().Replace(run.Error.ReplaceLineEndings("\n"), "took N ms"));
    }

    /// <summary>
    /// Y23 (issue 31): under <c>--changed</c> stage 1's <c>test</c> runs the tests <c>kurz test</c> runs, with its words and its exit code, in the same
    /// repository: a function, a comment, a file that is moved, a program of a folder and of a file from outside its folder, another file that differs, one
    /// Git was told not to compare, a <c>HEAD</c> with no commit, no program, a broken one and one with a grant, a submodule, the variables of a hook of Git,
    /// a filter of the repository, the refusals, the samples of documentation, and the picks, the build, the seeds, the inputs and the events beside it.
    /// </summary>
    internal void Stage_1_runs_the_tests_a_change_reaches_as_this_command_does()
    {
        const string Program = "int One() => 1\n\nint Two() => 2\n\ntest \"one\" {\n    check One() == 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n";
        const string OnlyOne = "test \"one\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n";
        const string None = "error: no test reaches a change since HEAD\n  help: a checkout with nothing changed since its last commit has none; `kurz test` runs every test\n";
        var root = Path.Combine(stage1.Toolchain.Directory, "stage1-changed");
        var cache = Path.Combine(root, "cache");
        var folder = root;
        var hook = new Dictionary<string, string?>();
        Directory.CreateDirectory(cache);
        try
        {
            Scene("file");
            Written("a.kz", Program);
            Assert.StartsWith("error: changed (no Git repository)\n", Both("a.kz").Error, StringComparison.Ordinal);
            Git("init", "-q");
            Assert.StartsWith("note: every test runs: HEAD holds no commit\n", Both("a.kz").Error, StringComparison.Ordinal);
            Committed();
            Assert.Equal((1, "", None), Both("a.kz"));
            Written("a.kz", "// first\n" + Program);
            Assert.Equal((1, "", None), Both("a.kz"));
            Written("a.kz", "// first\n" + Program.Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
            Assert.Equal((0, OnlyOne, ""), Both("a.kz"));
            Both("--release", "a.kz");
            Both("--seeds", "3", "--seed", "5", "a.kz");
            Both("--seed", "5", "--format", "json", "a.kz");
            Assert.StartsWith("error: no picked test reaches a change since HEAD\n", Both("--filter", "two", "a.kz").Error, StringComparison.Ordinal);
            foreach (var refused in new string[][] { ["--fuzz", "1s", "a.kz"], ["cases"] })
            {
                Written("cases/a.kz", "// expect: output\n// | 1\n\nprint(1)\n");
                var (code, output, error) = Both(refused);
                Assert.Equal((1, "", true), (code, output, error.StartsWith("error: ", StringComparison.Ordinal)));
            }

            Directory.Delete(Path.Combine(folder, "cases"), recursive: true);
            foreach (var flag in new[] { "--assume-unchanged", "--skip-worktree" })
            {
                Git("update-index", flag, "a.kz");
                Assert.Equal((0, OnlyOne, ""), Both("a.kz"));
                Git("update-index", "--no" + flag[1..], "a.kz");
            }

            foreach (var name in new[] { "a.kz~", ".hidden/x", OperatingSystem.IsWindows() ? "a.exe" : "a" })
            {
                Written(name, "x");
            }

            Assert.Equal((0, OnlyOne, ""), Both("a.kz"));
            Written("d.txt", "1");
            Assert.StartsWith("note: every test runs: d.txt differs from HEAD, ", Both("a.kz").Error, StringComparison.Ordinal);
            Git("add", "d.txt");
            Git("commit", "-q", "-m", "second");
            Git("update-index", "--assume-unchanged", "d.txt");
            Assert.StartsWith("note: every test runs: Git was told not to compare d.txt, ", Both("a.kz").Error, StringComparison.Ordinal);

            Scene("inputs");
            Written("a.kz", "int One() => 1\n\ntest \"one\" (int a) rows (1) {\n    check One() * 0 == a *% 0\n}\n\ntest \"two\" (int a) {\n    check a == a\n}\n");
            Committed();
            Written("a.kz", File.ReadAllText(Path.Combine(folder, "a.kz")).Replace("=> 1", "=> 2", StringComparison.Ordinal));
            Assert.Equal((0, "test \"one\" (1) ... ok\ntest \"one\" ... ok (100 inputs)\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Both("a.kz"));

            Scene("samples"); // Y19: a sample runs by its text and what it names, wherever it stands, and one of an error at any change
            const string Samples = "/// ```\n/// check One() == 1\n/// ```\nint One() => 1\n\n/// ```\n/// check Two() == 2\n/// ```\nint Two() => 2\n\n/// ```error unknown-name\n/// Four()\n/// ```\nint Three() => 3\n";
            Written("a.kz", Samples);
            Committed();
            Assert.Equal((1, "", None), Both("a.kz"));
            Written("a.kz", "\n\n" + Samples.Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
            Assert.Equal((0, "test \"One (line 3)\" ... ok\ntest \"Three (line 13)\" ... ok\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Both("a.kz"));

            Scene("shop");
            Written("shop/project.kz", "// shop\n");
            Written("shop/a.kz", "int One() => 1\n\nint Two() => 2\n");
            Written("shop/b.kz", "test \"one\" {\n    check One() == 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n\ntest \"reads\" {\n    text = File.ReadAll(\"project.kz\") else {\n        IoError => return\n    }\n    check text.Count > 0\n}\n");
            Written("other/note.txt", "x");
            Written("shop/old.kz/b.txt", "1"); // no source, for all its folder's name
            Committed();
            Written("other/note.txt", "y"); // outside the program's folder
            Assert.Equal((1, "", None), Both("shop"));
            Written("shop/a.kz", "int One() => 2 - 1\n");
            Written("shop/c.kz", "int Two() => 2\n");
            // Two moved to an untracked file, which "two" does not see, and "reads" can read any file of the program
            Assert.Equal((0, "test \"one\" ... ok\ntest \"reads\" ... ok\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Both("shop"));
            Written("shop/a.kz", "int One() => 1\n");
            Written("shop/project.kz", "// other\n");
            Assert.Equal((0, "test \"reads\" ... ok\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Both("shop"));
            Written("shop/project.kz", "allow raw\n");
            Git("add", "-A");
            Git("commit", "-q", "-m", "second");
            Written("shop/project.kz", "// shop\n");
            Assert.Equal((0, "test \"reads\" ... ok\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Both("shop"));

            Scene("words"); // J1, F10 (issue K1384): what a keyword does stands in the file that declares it, and reaches the tests of another file that use it
            const string Keywords = "keyword twice <block body> {\n    body\n    body\n}\n\nkeyword never <block body> {\n    if 1 > 2 {\n        body\n    }\n}\n";
            Written("shop/project.kz", "allow keywords\n");
            Written("shop/a.kz", "test \"used\" {\n    twice {\n        check 1 == 1\n    }\n}\n\ntest \"alone\" {\n    check 2 == 2\n}\n");
            Written("shop/k.kz", Keywords);
            Committed();
            Written("shop/k.kz", Keywords.Replace("1 > 2", "1 > 3", StringComparison.Ordinal));
            Assert.Equal((1, "", None), Both("shop"));
            Written("shop/k.kz", Keywords.Replace("    body\n    body\n", "    body\n", StringComparison.Ordinal));
            Assert.Equal((0, "test \"used\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), Both("shop"));

            Scene("broken");
            Written("a.kz", "int One() =>\n");
            Committed();
            Written("a.kz", Program);
            Assert.StartsWith("note: every test runs: the program at HEAD does not compile\n", Both("a.kz").Error, StringComparison.Ordinal);
            Written("b.kz", Program);
            File.Delete(Path.Combine(folder, "a.kz"));
            Assert.StartsWith("note: every test runs: a.kz differs from HEAD, ", Both("b.kz").Error, StringComparison.Ordinal);
            Git("rm", "-q", "--cached", "a.kz");
            Git("commit", "-q", "-m", "none");
            Assert.StartsWith("note: every test runs: HEAD does not hold the program\n", Both("b.kz").Error, StringComparison.Ordinal);

            Scene("submodule");
            Written("a.kz", Program);
            Written("inner/.gitignore", "*.tmp\n");
            Written("inner/x.txt", "1");
            Git("-C", "inner", "init", "-q");
            Git("-C", "inner", "add", "-A");
            Git("-C", "inner", "commit", "-q", "-m", "inner");
            Committed(); // a repository in the folder is taken as a submodule
            Written("inner/y.tmp", "1"); // ignored by the settings of the submodule
            Assert.Equal((1, "", None), Both("a.kz"));
            Written("inner/x.txt", "2");
            Assert.StartsWith("note: every test runs: inner/x.txt differs from HEAD, ", Both("a.kz").Error, StringComparison.Ordinal);

            Scene("hook"); // Git gives a hook the repository by paths from the folder the hook runs in
            Written("w/a.kz", Program);
            Written("w/sub/x.txt", "1");
            Committed();
            Written("w/a.kz", Program.Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
            hook = new() { ["GIT_DIR"] = ".git", ["GIT_INDEX_FILE"] = ".git/index", ["GIT_PREFIX"] = "w/" };
            Assert.Equal((0, OnlyOne, ""), Both("w/a.kz"));
            hook["GIT_WORK_TREE"] = ".";
            Assert.Equal((0, OnlyOne, ""), Both("w/a.kz"));
            hook = [];

            Scene("settings");
            Written("a.kz", Program);
            Committed();
            if (!OperatingSystem.IsWindows())
            {
                Written(".git/run", $"#!/bin/sh\ntouch '{folder}/.git/ran'\ncat\n");
                File.SetUnixFileMode(Path.Combine(folder, ".git", "run"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                Git("config", "core.fsmonitor", $"{folder}/.git/run");
                Git("config", "filter.f.clean", $"{folder}/.git/run");
                Git("config", "filter.f.required", "true");
                Written(".git/info/attributes", "*.kz filter=f\n");
                Written("a.kz", Program.Replace("=> 1", "=> 9", StringComparison.Ordinal).Replace("== 1", "== 9", StringComparison.Ordinal)); // of the same length, so that Git reads it
                Assert.Equal((0, OnlyOne, ""), Both("a.kz"));
                Assert.False(File.Exists(Path.Combine(folder, ".git", "ran")));

                // a name in Git's answers that is no UTF-8: neither compiler can name that filter in an option or that folder in a path
                Scene("names");
                Written("a.kz", Program);
                Committed();
                Shell("printf '[filter \"a\\377b\"]\\n\\tclean = cat\\n' >> .git/config");
                Assert.StartsWith("error: changed (git failed)\n  note: the setting `filter.a\uFFFDb.clean` names a program, and its name is no UTF-8\n", Both("a.kz").Error, StringComparison.Ordinal);
                Shell("git config --unset-all \"$(printf 'filter.a\\377b.clean')\"");
                Shell("d=$(printf 'm\\377'); mkdir \"$d\" && cd \"$d\" && git init -q && git -c user.name=t -c user.email=t@example.com commit -q --allow-empty -m inner && cd .. && git add -A 2> .git/said");
                Assert.StartsWith("error: changed (git failed)\n  note: the name of the submodule `m\uFFFD` is no UTF-8\n", Both("a.kz").Error, StringComparison.Ordinal);
                Shell("rm -r m*"); // .NET cannot name the folder
                Scene("settings");
            }

            Git("config", "filter.a=b.clean", "cat");
            Assert.StartsWith("error: changed (git failed)\n  note: the setting `filter.a=b.clean` names a program, ", Both("a.kz").Error, StringComparison.Ordinal);
            Written(".git/config", "[core\n");
            Assert.StartsWith("error: changed (git failed)\n  note: fatal: bad config", Both("a.kz").Error, StringComparison.Ordinal);
            hook = new() { ["PATH"] = cache };
            Assert.StartsWith("error: changed (git was not found)\n", Both("a.kz").Error, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal); // Git writes its objects read-only, which Windows does not delete
            }

            Directory.Delete(root, recursive: true);
        }

        void Scene(string name) => Directory.CreateDirectory(folder = Path.Combine(root, name));

        void Written(string name, string text)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        void Git(params string[] arguments)
        {
            var (code, _, error) = Processes.Capture("git", ["-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", .. arguments], folder, TimeSpan.FromMinutes(1));
            Assert.True(code == 0, error);
        }

        void Shell(string line)
        {
            var (code, _, error) = Processes.Capture("sh", ["-c", line], folder, TimeSpan.FromMinutes(1));
            Assert.True(code == 0, error);
        }

        void Committed()
        {
            Git("init", "-q");
            Git("add", "-A");
            Git("commit", "-q", "-m", "first");
        }

        Dictionary<string, string?> Variables() =>
            new(hook) { ["KURZ_THREADS"] = "2", ["KURZ_LOG"] = null, ["KURZ_TRACE"] = null, ["CI"] = null, ["GIT_CEILING_DIRECTORIES"] = root, [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache };

        (int Code, string Output, string Error) Own(params string[] words) =>
            Lined(Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", words.Contains("--release") ? stage1.ReleaseIr : stage1.TestIr, "--changed", .. words], folder, BuildLimit, Variables()));

        (int Code, string Output, string Error) Both(params string[] words)
        {
            var expected = Lined(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--changed", .. words], folder, TimeSpan.FromMinutes(5), Variables()));
            var own = Own(words);
            Assert.Equal(expected, own);
            return own;
        }

        static (int Code, string Output, string Error) Lined((int Code, string Output, string Error) run) =>
            (run.Code, Milliseconds().Replace(run.Output.ReplaceLineEndings("\n"), "\"ms\":0"), run.Error.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Y19 (issue K1321): stage 1's <c>test</c> builds and runs the samples of documentation as <see cref="DocSampleTests"/> holds <c>kurz test</c> to, scene by scene. And
    /// it writes what <c>kurz test</c> writes for what a comment can document, for what no sample holds, for samples that crash, end the process, throw and have no
    /// statement, for one whose statements and declarations stand between one another, for the <c>use</c> lines of a file and those of its samples, and with
    /// each option that runs a test more than once or picks some.
    /// </summary>
    internal void Stage_1_runs_the_samples_of_documentation_as_this_command_does()
    {
        Action<DocSampleTests>[] scenes =
        [
            s => s.Each_block_is_a_test_after_the_tests_of_its_file_named_after_what_it_documents(),
            s => s.A_block_marked_error_passes_where_its_build_gives_that_error_alone(),
            s => s.A_sample_declares_at_the_top_level_and_sees_what_a_test_of_its_file_sees_but_no_value_for_the_run(),
            s => s.A_folder_names_each_sample_after_its_file_and_a_file_of_samples_alone_has_tests(),
            s => s.A_misspelt_kurz_fails_its_block_and_the_name_of_another_language_leaves_it_out(),
            s => s.No_check_of_a_block_is_passed_over_where_its_comment_ends_before_its_fence_or_its_fence_stands_deep(),
            s => s.A_sample_that_does_not_compile_says_what_a_sample_cannot_hold(),
            s => s.A_mark_s_words_stand_apart_by_tabs_and_commas_and_each_error_of_the_block_has_its_id(),
            s => s.A_lint_of_a_sample_fails_it_where_a_lint_fails_a_build(),
            s => s.Other_commands_read_the_blocks_as_comments(),
        ];
        var fenced = Path.Combine(stage1.Toolchain.Directory, "runtime-fenced.ll"); // stage 1 writes the runtime of a build with an allocator itself, from the files of the repository
        var written = Processes.Capture(stage1.Executable, ["runtime-ir", "--allocator", "fenced", "-o", fenced, "--object", Path.ChangeExtension(fenced, ".o")], CorpusTests.Root, BuildLimit);
        Assert.True(written.Code == 0, written.Error);
        foreach (var scene in scenes)
        {
            using var samples = new DocSampleTests(stage1.Executable, [.. Std, "--runtime", stage1.TestIr], [.. Std, "--runtime", fenced]);
            scene(samples);
        }

        const string Names = """
            /// ```
            /// check 1 == 1
            /// ```
            pub int Func(int a) => a

            /// ```
            /// check 1 == 1
            /// ```
            T Same<T>(T a) => a

            /// ```
            /// check 1 == 1
            /// ```
            void | IoError Fails(string path) {
                File.Delete(path)
                /// ```
                /// check 1 == 1
                /// ```
                return
            }

            /// ```
            /// check 1 == 1
            /// ```

            // a comment between
            /// alone, no block

            data Point(
                /// ```
                /// check 1 == 1
                /// ```
                int X,
                int Y) {
                /// ```
                /// check Point(1, 2).Sum() == 3
                /// ```
                pub int Sum() => X + Y

                /// ```
                /// check 1 == 1
                /// ```
                int Thrice() => X * 3

                /// ```
                /// check 1 == 1
                /// ```
                pub int Twice() {
                    /// ```
                    /// check 1 == 1
                    /// ```
                    return X * 2
                }
            }

            /// ```
            /// check 1 == 1
            /// ```
            closed interface Shape {
                /// ```
                /// check 1 == 1
                /// ```
                double Area()
            }

            /// ```
            /// check 1 == 1
            /// ```
            class User {
                /// ```
                /// check User("a").Name == "a"
                /// ```
                pub string Name

                /// ```
                /// check 1 == 1
                /// ```
                pub User(string name) {
                    Name = name
                }

                /// ```
                /// check 1 == 1
                /// ```
                mut int count = 0

                /// ```
                /// check 1 == 1
                /// ```
                pub static User Made() => User("made")

                /// ```
                /// check 1 == 1
                /// ```
                pub T Of<T>(T x) => x

                /// ```
                /// check 1 == 1
                /// ```
                pub int Half => count / 2

                /// ```
                /// check 1 == 1
                /// ```
                pub int Count() {
                    count = count + 1
                    return count
                }
            }

            /// ```
            /// check 1 == 1
            /// ```
            impl Shape for User {
                /// ```
                /// ```
                pub double Area() => 6.0
            }

            /// ```
            /// check Color.Red != Color.Green
            /// ```
            enum Color {
                /// ```
                /// check 1 == 1
                /// ```
                Red,
                /// ```
                /// check 1 == 1
                /// ```
                Green, Blue
            }

            /// ```
            /// check 1 == 1
            /// ```
            data Circle(double R)

            /// ```
            /// check 1 == 1
            /// ```
            data Square(double A)

            /// ```
            /// check 1 == 1
            /// ```
            union Figure(Circle, Square)

            /// ```
            /// check 1 == 1
            /// ```
            actor Counter {
                /// ```
                /// check 1 == 1
                /// ```
                mut int n = 0

                /// ```
                /// check Next() == 1
                /// ```
                pub int Next() {
                    n = n + 1
                    return n
                }
            }

            /// ```
            /// check 1 == 1
            /// ```

            /// ```
            /// check 1 == 1
            /// ```
            cache squares<int, int> for 5min max 10

            /// ```
            /// check 1 == 1
            /// ```
            test "a test" {
                check Func(1) == 1 && Same(2) == 2
                check Point(1, 2).Twice() == 2 && User.Made().Count() == 1 && User("a").Of(1) == 1
            }

            /// ```
            /// check 1 == 1
            /// ```
            print("top")

            /// ```
            /// check 1 == 1
            /// ```
            """;
        const string Refuses = """
            /// ```
            /// mock Clock with Fake
            /// check snapshot(One())
            /// ```
            /// ```error snapshot-outside
            /// check snapshot(One(), "1")
            /// ```
            /// ```error syntax
            /// mock Clock with Fake
            /// ```
            /// ```
            /// test "inner" {
            ///     check One() == 1
            /// }
            /// per run int n = One()
            /// check One() == 1
            /// ```
            /// ```
            /// check One() == 1
            /// mock Clock with Fake
            /// ```
            int One() => 1

            interface Clock {
                int Now()
            }

            class Fake : Clock {
                pub int Now() => 1
            }
            """;
        const string Ends = """
            /// ```
            /// print("before")
            /// xs = [1, 2]
            /// print(xs[One() + 4])
            /// ```
            /// ```
            /// Deep(3)
            /// ```
            /// ```
            /// x = One()
            /// ```
            /// ```
            /// ```
            /// ```
            /// // a comment alone
            /// ```
            /// ```
            /// Environment.Exit(3)
            /// ```
            /// ```
            /// throw "no stock"
            /// ```
            int One() => 1

            void Deep(int n) {
                if n == 0 {
                    assert(false)
                }

                Deep(n - 1)
            }
            """;
        const string Between = """"
            /// ```
            /// x = Two()
            /// data Pair(int A, int B)
            ///
            /// check Sum(Pair(x, 1)) == 3
            /// int Sum(Pair p) {
            ///     text = """
            ///         }
            ///         """
            ///     return p.A + p.B + text.Bytes.Count - text.Bytes.Count
            /// }
            /// // done
            /// check Sum(Pair(
            ///     1,
            ///     2)) == 4
            /// ```
            int Two() => 2
            """";
        const string Uses = """
            use a/util

            /// ```
            /// use b/util
            /// check util.Up(1) == 3
            /// ```
            /// ```
            /// check util.Up(1) == 2
            /// use b/util as other
            /// data Both(int A, other.Box B)
            /// check Both(1, other.Box(2)).B.N == 2 && other.Up(1) == 3
            /// ```
            /// ```
            /// use a/util
            /// use b/util
            /// check util.Up(1) == 2
            /// ```
            /// ```
            /// use b/util as Three
            /// check Three.Up(1) == 3
            /// ```
            int Three() => util.Up(2)
            """;
        (string Name, string Text)[] files =
        [
            ("names.kz", Names), ("refuses.kz", Refuses), ("ends.kz", Ends), ("between.kz", Between), ("both.kz", Ends + "\n\ntest \"one\" tags fast {\n    check One() == 1\n}\n"),
            ("shop/project.kz", ""), ("shop/main.kz", Uses), ("shop/a/util/x.kz", "pub int Up(int n) => n + 1\n"),
            ("shop/b/util/x.kz", "/// ```\n/// check Up(1) == 3\n/// ```\npub int Up(int n) => n + 2\n\npub data Box(int N)\n"),
        ];
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-test-samples");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            foreach (var (name, text) in files)
            {
                var path = Path.Combine(directory, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text.ReplaceLineEndings("\n"));
            }

            static (int, string, string) Timeless((int Code, string Output, string Error) run) =>
                (run.Code, Milliseconds().Replace(run.Output, "\"ms\":0").ReplaceLineEndings("\n"), run.Error.ReplaceLineEndings("\n"));
            string[][] runs = [["names.kz"], ["refuses.kz"], ["ends.kz"], ["between.kz"], ["shop"], ["--format", "json", "both.kz"], ["--release", "both.kz"], ["--seeds", "2", "both.kz"],
                ["--explore", "between.kz"], ["--schedule", "0", "between.kz"], ["--only", "fast", "both.kz"], ["--exclude", "fast", "--jobs", "1", "both.kz"], ["--filter", "zz", "both.kz"],
                ["--fuzz", "1s", "between.kz"]];
            foreach (var words in runs)
            {
                string[] asked = ["--seed", "5", .. words[..^1], Path.Combine(directory, words[^1]).Replace('\\', '/')];
                Assert.Equal(Timeless(CommandTests.Kurz(["test", .. asked])), Timeless(Tested(cache, null, asked, directory)));
            }

            var (code, whole, _) = Timeless(Tested(cache, null, ["--seed", "5", "names.kz"], directory)); // the control: every kind of declaration gives a sample its name
            Assert.Equal(1, code);
            Assert.EndsWith("37 tests: 36 passed, 1 failed, 0 not run\n", whole, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Y13 (issue 31): stage 1's <c>test</c> of a folder of case files, and of one file with a header, writes what <c>kurz test</c> writes under one
    /// seed, as text and as events, with the picks of the options and in both builds: cases that pass and that fail in the output, the exit code,
    /// the error and its line, an error of the compiler that is there, that is another and that is missing, a header that cannot be read, a file with
    /// neither a header nor a test, tests and rows of a file and of a program of its own, a case that runs its tests, one for the other system and
    /// one for the other build, a line that grants nothing, a case that reads its standard input and writes into its directory, and what a folder's run
    /// leaves out: hidden names, a folder a link names and a file of another kind. The samples of documentation of a file (Y19)
    /// follow its tests there, and a case with a header runs none of its own.
    /// </summary>
    internal void Stage_1_tests_the_case_files_of_a_folder_as_this_command_does()
    {
        var elsewhere = OperatingSystem.IsWindows() ? "linux" : "windows";
        (string Name, string Text)[] files =
        [
            ("b.kz", "// expect: output\r\n// | 9\r\n\r\nprint(4 + 5)\r\n"),
            ("a/wrong.kz", "// expect: output\n// | 9\n// | 10\n\nprint(9)\nprint(8)\n"),
            ("a/deep/refused.kz", "// expect: error assign-immutable at 4\n\nx = 4\nx = 5\nprint(x)\n"),
            ("a/elsewhere.kz", "// expect: error raw-not-allowed at 3\n\nraw {\n    print(1)\n}\nraw {\n    print(2)\n}\n"),
            ("a-c.kz", "// expect: throws thrown at 5\n// | 1\n\nprint(1)\nthrow \"no\"\n"), ("cut.kz", CaseRunnerTests.Cut),
            ("ends.kz", "// expect: throws thrown at 3\n\nEnvironment.Exit(4)\n"),
            ("says.kz", "// expect: output\n\neprint(\"one\\ntwo\")\n"),
            ("compiles.kz", "// expect: error assign-immutable at 4\n\nx = 4\nprint(x)\n"),
            ("math.kz", "int Add(int a, int b) => a + b\n\ntest \"adds\" {\n    check Add(1, 2) == 3\n}\n\ntest \"slow\" tags slow {\n    check Add(1, 2) == 4\n}\n"),
            ("rows.kz", "test \"adds\" (int a, int b) rows (1, 1), (1, 2) {\n    check a == b\n}\n"),
            ("plain.kz", "print(1)\n"),
            ("typo.kz", "// expects: output\n\nprint(1)\n"),
            ("empty.kz", "// expect: output\n\n"),
            ("shop/project.kz", ""), ("shop/lib.kz", "int Two() => 2\n"), ("shop/main.kz", "test \"two\" {\n    check Two() == 1\n}\n"),
            ("given/project.kz", "allow raw\n"), ("given/main.kz", "test \"reads\" {\n    b = \"hi\".Bytes\n    raw {\n        check b.Pointer[0] == 104\n    }\n}\n"),
            ("system.kz", $"// expect: output\n// | 1\n// system: {elsewhere}\n\nprint(1)\n"),
            ("release.kz", "// expect: output\n// | 1\n// build: release\n\nprint(1)\n"),
            ("one.kz", "// expect: output\n// | 1\n// threads: 1\n// rules: U35\n\nprint(1)\n"),
            ("tested.kz", "// expect: output\n// | test \"a\" ... ok\n// | 1 test: 1 passed, 0 failed, 0 not run\n// command: test\n\ntest \"a\" {\n    check 1 == 1\n}\n"),
            ("untested.kz", "// expect: output\n// command: test\n\nprint(1)\n"),
            ("raw.kz", "// expect: output\n// | 104\n// allow: raw\n\nb = \"hi\".Bytes\nraw {\n    print(b.Pointer[0])\n}\n"),
            ("reads.kz", "// expect: output\n// | 0 lines\n\nvoid | IoError | InvalidUtf8 Main() {\n    mut count = 0\n    for line in Stdin.Lines() {\n        count = count + 1\n    }\n\n"
                + "    File.WriteAll(\"made-by-a-case.txt\", Bytes())\n    print(\"{count} lines\")\n}\n\nMain() else {\n    IoError e => print(e)\n    InvalidUtf8 e => print(e)\n}\n"),
            (".hidden/x.kz", "x"), (".y.kz", "x"), ("notes.txt", "x"),
        ];
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-test-folder");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        try
        {
            var folder = Path.Combine(directory, "cases").Replace('\\', '/');
            foreach (var (name, text) in files)
            {
                var path = Path.Combine(folder, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, text);
            }

            if (!OperatingSystem.IsWindows()) // a link takes a right there that an account may lack
            {
                Directory.CreateSymbolicLink(Path.Combine(folder, "link"), Path.Combine(folder, "a"));
            }

            static (int, string, string) Timeless((int Code, string Output, string Error) run) =>
                (run.Code, Milliseconds().Replace(run.Output, "\"ms\":0").ReplaceLineEndings("\n"), run.Error.ReplaceLineEndings("\n"));
            string[][] runs = [["--seed", "7", folder], ["--seed", "7", "--format", "json", "--jobs", "2", folder], ["--seed", "7", "--release", $"{folder}/"],
                ["--seed", "7", "--filter", "a/", folder], ["--seed", "7", "--only", "slow", folder], ["--filter", "zz", folder], ["--seed", "7", $"{folder}/shop"],
                [$"{folder}/b.kz"], [$"{folder}/compiles.kz"], [$"{folder}/raw.kz"], [$"{folder}/system.kz"], [$"{folder}/typo.kz"], [$"{folder}/none"]];
            foreach (var words in runs)
            {
                var expected = Timeless(CommandTests.Kurz(["test", .. words]));
                if (words[^1].EndsWith("/none", StringComparison.Ordinal))
                {
                    Assert.Equal((1, "", $"error: the source cannot be read\n  note: not found: {folder}/none\n  help: name a Kurz source file that can be read\n"),
                        Timeless(Tested(cache, null, words, directory))); // the system's own words stand in the other's note
                    Assert.StartsWith("error: the source cannot be read\n", expected.Item3, StringComparison.Ordinal);
                    continue;
                }

                Assert.Equal(expected, Timeless(Tested(cache, null, words, directory)));
            }

            var (code, whole, _) = Timeless(Tested(cache, null, runs[0], directory)); // the control: every kind of end is in the run
            Assert.Equal(1, code);
            Assert.EndsWith("26 tests: 10 passed, 14 failed, 2 not run\n", whole, StringComparison.Ordinal);
            Assert.Equal((0, "test \"raw.kz\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""),
                Timeless(Tested(cache, null, ["--allow", "raw", "raw.kz"], folder))); // what `--allow` grants holds for the case

            // a link to a folder that a case leaves in its directory goes, and what it leads to stays; on Windows a junction, which takes no right
            var kept = Path.Combine(directory, "kept");
            Directory.CreateDirectory(kept);
            File.WriteAllText(Path.Combine(kept, "a.txt"), "1");
            var link = (OperatingSystem.IsWindows() ? "Command.New(\"cmd\").Args([\"/d\", \"/c\", \"mklink\", \"/J\", \"out\", \"KEPT\"])" : "Command.New(\"ln\").Args([\"-s\", \"KEPT\", \"out\"])")
                .Replace("KEPT", kept.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(directory, "links.kz"), "// expect: output\n// | [a.txt]\n\nvoid | IoError | ExitError Main() {\n    " + link + ".Stdout(Stdio.Null).Status()\n    print(Directory.List(\"out\"))\n}\n\nMain() else {\n    IoError e => print(e)\n    ExitError => print(\"no link\")\n}\n");
            Assert.Equal((0, "test \"links.kz\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Timeless(Tested(cache, null, ["links.kz"], directory)));
            Assert.True(File.Exists(Path.Combine(kept, "a.txt")));
            var linked = Path.Combine(directory, "links.kz").Replace('\\', '/');
            Assert.Equal((0, $"test \"{linked}\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Timeless(CommandTests.Kurz(["test", linked])));
            Assert.True(File.Exists(Path.Combine(kept, "a.txt")));

            var documented = Path.Combine(directory, "samples").Replace('\\', '/');
            Directory.CreateDirectory(Path.Combine(documented, "shop"));
            const string Sample = "/// Twice the number.\n/// ```\n/// check Twice(2) == 4\n/// ```\nint Twice(int n) => n * 2\n";
            File.WriteAllText(Path.Combine(documented, "both.kz"), Sample + "\n/// ```\n/// print(\"wrong\")\n/// check Twice(2) == 5\n/// ```\n\ntest \"twice\" {\n    check Twice(1) == 2\n}\n");
            File.WriteAllText(Path.Combine(documented, "sample.kz"), Sample);
            File.WriteAllText(Path.Combine(documented, "held.kz"), "// expect: output\n// | 9\n\n/// ```\n/// check 1 == 2\n/// ```\nprint(9)\n");
            File.WriteAllText(Path.Combine(documented, "shop", "project.kz"), "");
            File.WriteAllText(Path.Combine(documented, "shop", "main.kz"), Sample);
            foreach (var words in (string[][])[["--seed", "7", documented], ["--seed", "7", "--format", "json", "--jobs", "2", documented], ["--seed", "7", "--filter", "line", documented],
                ["--seed", "7", "--filter", "twice", documented], ["--seed", "7", "--only", "fast", documented]])
            {
                Assert.Equal(Timeless(CommandTests.Kurz(["test", .. words])), Timeless(Tested(cache, null, words, directory)));
            }

            Assert.EndsWith("test sample.kz: \"Twice (line 2)\" ... ok\ntest shop/main.kz: \"Twice (line 2)\" ... ok\n6 tests: 5 passed, 1 failed, 0 not run\n",
                Timeless(Tested(cache, null, ["--seed", "7", documented], directory)).Item2, StringComparison.Ordinal);

            if (RuntimeInformation.ProcessArchitecture == Architecture.X64) // the instruction that clang refuses stands in an `asm` of that machine
            {
                const string Refused = "mut long n = 1\nraw {\n    asm(\"mumble {r}\", r = inout(reg) n)\n}\ncheck n == 1\n";
                static string Marked(string mark) => $"/// ```{mark}\n/// {Refused.TrimEnd().Replace("\n", "\n/// ", StringComparison.Ordinal)}\n/// ```\n";
                var refusing = Path.Combine(directory, "asm").Replace('\\', '/');
                foreach (var (name, text) in ((string, string)[])[("shown/project.kz", "allow raw\n"), ("shown/main.kz", Marked("error asm-refused") + "///\n" + Marked("") + "///\n" + Marked("error type-mismatch") + "int One() => 1\n"),
                    ("tested/project.kz", "allow raw\n"), ("tested/main.kz", "test \"a\" {\n" + Refused + "}\n"), ("case.kz", "// expect: error asm-refused at 6\n// allow: raw\n\n" + Refused.Replace("check n == 1", "print(n)", StringComparison.Ordinal))])
                {
                    var path = Path.Combine(refusing, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path, text);
                }

                foreach (var words in (string[][])[["--seed", "7", refusing], ["--seed", "7", "--release", "--format", "json", refusing]])
                {
                    Assert.Equal(Timeless(CommandTests.Kurz(["test", .. words])), Timeless(Tested(cache, null, words, directory)));
                }

                var asms = Timeless(Tested(cache, null, ["--seed", "7", refusing], directory)).Item2; // the control: each is refused at the line it has in its file
                Assert.Contains("test shown/main.kz: \"One (line 1)\" ... ok\ntest shown/main.kz: \"One (line 9)\" ... FAILED", asms, StringComparison.Ordinal);
                Assert.Contains(" shown/main.kz:12: asm-refused: ", asms, StringComparison.Ordinal);
                Assert.Contains(" tested/main.kz:4: asm-refused: ", asms, StringComparison.Ordinal);
                Assert.Equal((0, "test \"case.kz\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Timeless(Tested(cache, null, ["--allow", "raw", "case.kz"], refusing)));
            }

            string[] sides = [Path.Combine(directory, "shots").Replace('\\', '/'), Path.Combine(directory, "shots-1").Replace('\\', '/')];
            foreach (var side in sides) // `--accept` stores the text of a file without a header, and writes into no case
            {
                Directory.CreateDirectory(Path.Combine(side, "deep", "snapshots"));
                File.WriteAllText(Path.Combine(side, "deep", "snapshots", "lines.old.snap"), "old\n"); // beside the file, not beside the working directory
                File.WriteAllText(Path.Combine(side, "deep", "lines.kz"), "test \"a\" {\n    check snapshot(\"one\\ntwo\")\n}\n\ntest \"b\" {\n    check snapshot(\"x\\ny\", \"z\")\n}\n");
                File.WriteAllText(Path.Combine(side, "free.kz"), "test \"a\" {\n    check snapshot(1)\n}\n");
                File.WriteAllText(Path.Combine(side, "held.kz"), "// expect: output\n// command: test\n\ntest \"a\" {\n    check snapshot(1)\n}\n");
            }

            foreach (var words in (string[][])[["--seed", "7"], ["--seed", "7", "--accept"], ["--seed", "7"]])
            {
                // `--accept` is refused where `CI` is set, so both commands start without it
                var expected = Timeless(Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. words, sides[0]], directory, BuildLimit, new Dictionary<string, string?> { ["CI"] = null }));
                var got = Timeless(Tested(cache, null, [.. words, sides[1]], directory));
                Assert.Equal(expected, (got.Item1, got.Item2.Replace(sides[1], sides[0], StringComparison.Ordinal), got.Item3.Replace(sides[1], sides[0], StringComparison.Ordinal)));
                Assert.Equal(FilesOf(sides[0]), FilesOf(sides[1]));
            }

            Assert.Contains("snapshot(1, \"1\")", File.ReadAllText(Path.Combine(sides[1], "free.kz")), StringComparison.Ordinal);
            Assert.Equal("one\ntwo\n", File.ReadAllText(Path.Combine(sides[1], "deep", "snapshots", "lines.a.snap")));
            Assert.DoesNotContain("snapshot(1,", File.ReadAllText(Path.Combine(sides[1], "held.kz")), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Issue K1248, Y20: <c>check snapshot(...)</c> and <c>--accept</c> under <c>stage1 test</c>, each command on a copy of its own of the same
    /// files: after each run the exit code, both streams and every byte of the files are those of <c>kurz test</c>. The files have a byte-order
    /// mark, line ends of two bytes, a text in place of a file and the other way, a <c>.snap</c> file that is no UTF-8, one that no check reads,
    /// two whose names differ in case alone, sources and texts that a test changes while it runs, and characters of Unicode 17 (issue K1253).
    /// </summary>
    internal void Stage_1_holds_and_stores_the_snapshots_this_command_does()
    {
        const string Users = """"
            data Point(int X, int Y)

            test "report: a/b" {
                check snapshot(Point(1, 2)) // the sum
                check snapshot("a \"b\" \{c} \\ \t\u202E", "old")
                check snapshot("1\n2\n3\n4\n5\n6  \n7")
                check snapshot([1,
                    2]  ,
                    "x"  )
            }

            test "Größe 漢字 ½" {
                check snapshot("é\u0301\u00A0\uE000\u3164\u034F🙂\nline  \n· ··")
                check snapshot("now one line")
                check snapshot("now\ntwo", "one")
            }

            test "wrong" {
                check snapshot(1)
                check 1 == 2
            }

            test "loop" {
                for i in 0..<2 {
                    check snapshot(i)
                }
            }

            test "same" {
                for i in 0..<2 {
                    check snapshot(i / 2)
                }
            }

            """";
        const string Kept = """
            test "bytes" {
                check snapshot("1\n2")
            }

            test "Adds" {
                check snapshot("1\n2")
            }

            test "adds" {
                check snapshot("3\n4")
            }

            """;
        const string Changed = """
            test "a" {
                File.WriteAll("snapshots/changed.a.snap", "by hand\n".Bytes) else {
                    IoError e => throw e
                }
                check snapshot("1\n2")
            }

            test "b" {
                File.WriteAll("changed.kz", "// by hand\n".Bytes) else {
                    IoError e => throw e
                }
                check snapshot(7)
            }

            """;
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-snapshots");
        var cache = Path.Combine(directory, "cache");
        string[] sides = [Path.Combine(directory, "kurz"), Path.Combine(directory, "stage1")];
        void Written(string name, params byte[] bytes)
        {
            foreach (var path in sides.Select(side => Path.Combine(side, name)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
        }

        static byte[] Lines(string text, string end = "\n") => System.Text.Encoding.UTF8.GetBytes(text.ReplaceLineEndings(end));
        (int Code, string Output, string Error) Both(string? ci, params string[] words)
        {
            var environment = new Dictionary<string, string?> { ["CI"] = ci };
            var expected = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "7", .. words], sides[0], BuildLimit, environment);
            expected = (expected.Code, Milliseconds().Replace(expected.Output, "\"ms\":0"), expected.Error.ReplaceLineEndings("\n"));
            var (code, output, error) = Tested(cache, null, ["--seed", "7", .. words], sides[1], ci);
            Assert.Equal(expected, (code, Milliseconds().Replace(output, "\"ms\":0"), error));
            Assert.Equal(FilesOf(sides[0]), FilesOf(sides[1]));
            return expected;
        }

        Directory.CreateDirectory(cache);
        try
        {
            Written("users.kz", Lines("\uFEFF" + Users, "\r\n"));
            Written("snapshots/users.Größe 漢字 %C2%BD.2.snap", Lines("one\ntwo\n"));
            Written("snapshots/users.gone.snap", Lines("old\n"));
            Assert.StartsWith("error: accept (CI is set)\n", Both("true", "--accept", "users.kz").Error, StringComparison.Ordinal);
            Assert.EndsWith("5 tests: 0 passed, 5 failed, 0 not run\n", Both(null, "users.kz").Output, StringComparison.Ordinal);
            Assert.EndsWith("8 snapshots written (seed 7)\n", Both(null, "--accept", "--format", "json", "users.kz").Error, StringComparison.Ordinal);
            Assert.Contains("3 passed, 2 failed", Both("true", "users.kz").Output, StringComparison.Ordinal);
            Both(null, "--accept", "users.kz");

            Written("kept.kz", Lines(Kept));
            Written("snapshots/kept.bytes.snap", 0x31, 0xFF);
            Assert.Contains("not stored\n", Both(null, "--accept", "kept.kz").Error, StringComparison.Ordinal);
            Written("changed.kz", Lines(Changed));
            Assert.Contains("not stored\n", Both(null, "--accept", "--jobs", "1", "changed.kz").Error, StringComparison.Ordinal);

            // a test takes the file its process leaves the texts in away and puts a folder there, which no read of a file gives: the run ends, by each
            // command with the words of its own system call, and its counts hold the test without inputs whose line stands
            var unread = Lines("""
                class Cart(int n) {
                    pub int N() => n
                }

                test "cart" (Cart c) rows (Cart(1)) {
                    check c.N() == 1
                }

                test "a" {
                    asked = Environment.Variable("KURZ_SNAPSHOTS") else {
                        EnvError e => throw e
                    }
                    kept = asked.Substring(8, asked.Bytes.Count - 8)
                    File.Delete(kept) else {
                        IoError => {}
                    }
                    Directory.Create(kept) else {
                        IoError e => throw e
                    }
                    check snapshot(1, "1")
                }

                """);
            Written("unread.kz", unread);
            var unreadEnds = new[]
            {
                Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--jobs", "1", "unread.kz"], sides[0], BuildLimit),
                Tested(cache, null, ["--jobs", "1", "unread.kz"], sides[1], null),
            };
            Assert.All(unreadEnds, e => Assert.Equal((1, "test \"cart\" (Cart(1)) ... ok\ntest \"cart\" ... no inputs (`Cart` has no generator)\n2 tests: 1 passed, 0 failed, 1 not run\n"), (e.Code, e.Output.ReplaceLineEndings("\n"))));
            Assert.All(unreadEnds, e => Assert.StartsWith("error: the run of the tests ended before its last test\n  note: ", e.Error.ReplaceLineEndings("\n"), StringComparison.Ordinal));

            string[] names = ["\uA7CF \u20C1", "\uA7CE \u20C1", "\u1F80", "\u1F88"];
            Written("pinned.kz", Lines(string.Join("\n", names.Select(n => $"test \"{n}\" {{\n    check snapshot(\"{n}\\n\\u0378\")\n}}\n"))));
            Assert.Equal(2, Both(null, "--accept", "pinned.kz").Error.Split("is the file of another test").Length - 1);
            Assert.Equal("\uA7CF \u20C1\n\u0378\n", File.ReadAllText(Path.Combine(sides[1], "snapshots", "pinned.\uA7CF %E2%83%81.snap")));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// U36: a call that waits ends in <c>call-timeout</c> after 5 seconds where no <c>within</c> names another bound, and a link, a test or the
    /// tests of a lane may take longer: a <c>mock</c>'s program that clang took 7 seconds for ended stage 1 so (issue K1252). So each method of an
    /// actor of stage 1 names its bound, but one without a result that the code only sends.
    /// </summary>
    [Fact]
    public void Each_method_of_an_actor_of_stage_1_that_a_call_waits_for_names_its_bound()
    {
        var lines = Stage1.Files().Where(f => !Path.GetFileName(f).StartsWith("tests", StringComparison.Ordinal)).SelectMany(File.ReadAllLines).ToList();
        var bounded = 0;
        var unbounded = new List<string>();
        var actor = false;
        foreach (var line in lines)
        {
            if (line.StartsWith("actor ", StringComparison.Ordinal) || line.StartsWith('}'))
            {
                actor = !line.StartsWith('}');
            }
            else if (actor && ActorMethod().Match(line) is { Success: true } m)
            {
                var call = $".{m.Groups["name"].Value}(";
                if (line.Contains(" within ", StringComparison.Ordinal))
                {
                    bounded++;
                }
                else if (m.Groups["type"].Value != "void" || lines.Any(l => l.Contains(call, StringComparison.Ordinal) && !l.TrimStart().StartsWith("send ", StringComparison.Ordinal)))
                {
                    unbounded.Add(line.Trim());
                }
            }
        }

        Assert.Empty(unbounded);
        Assert.InRange(bounded, 11, int.MaxValue); // the methods this test read, so that a source it no longer reads is no pass
    }

    [GeneratedRegex("^    pub (?<type>.+?) (?<name>[A-Z][A-Za-z]*)\\(")]
    private static partial Regex ActorMethod();

    /// <summary>
    /// Issue K1252, Y9: <c>mock X with Y</c> under <c>stage1 test</c>, over the programs of <see cref="MockTests"/>: each error of the form at its line and
    /// in its words; a run of the tests that swap beside those that do not, as text and as JSON, in both builds, with a filter that leaves the
    /// program of one set of swaps out and with <c>--accept</c>, and the errors of the members and of the code that no longer builds, each as
    /// <c>kurz test</c> writes them, and under <c>check</c>, <c>run</c> and <c>build</c> as <c>kurz run</c> and <c>kurz build</c> do; <c>run</c>, which runs the program with its real types; and
    /// a clang that cannot be started, which is written once for all the programs.
    /// </summary>
    [Fact]
    public void Stage_1_swaps_the_types_of_a_mock_as_this_command_does()
    {
        static List<object?[]> Rows(string test) => [.. typeof(MockTests).GetMethod(test)!.GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>().Select(d => d.GetData(null!).Single())];
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-mocks");
        var cache = Path.Combine(directory, "cache");
        string[] sides = [Path.Combine(directory, "kurz"), Path.Combine(directory, "stage1")];
        void Written(string name, string text)
        {
            foreach (var side in sides)
            {
                Directory.CreateDirectory(side);
                File.WriteAllText(Path.Combine(side, name), text.ReplaceLineEndings("\n"));
            }
        }

        (int Code, string Output, string Error) Both(params string[] words)
        {
            var expected = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "7", .. words], sides[0], BuildLimit, new Dictionary<string, string?> { ["CI"] = null });
            expected = (expected.Code, Milliseconds().Replace(expected.Output, "\"ms\":0"), expected.Error.ReplaceLineEndings("\n"));
            var (code, output, error) = Tested(cache, null, ["--seed", "7", .. words], sides[1]);
            Assert.Equal(expected, (code, Milliseconds().Replace(output, "\"ms\":0"), error));
            return expected;
        }

        Directory.CreateDirectory(cache);
        try
        {
            var forms = Rows(nameof(MockTests.A_mock_stands_before_the_other_statements_of_a_test_and_swaps_one_type_for_another));
            Assert.True(forms.Count >= 16, $"only {forms.Count} forms are read");
            foreach (var form in forms)
            {
                Written("form.kz", MockTests.Types + "\n" + form[0] + "\n");
                var (code, output, error) = Tested(cache, null, ["--allow", "keywords", "form.kz"], sides[1]);
                Assert.Equal((form[0], 1, ""), (form[0], code, output));
                Assert.StartsWith("form.kz:" + Place().Replace((string)form[1]!, "$1: "), Assert.Single(Toolchain.Lines(error)), StringComparison.Ordinal);
            }

            foreach (var row in Rows(nameof(MockTests.The_code_a_test_reaches_runs_with_the_type_that_stands_in)))
            {
                Written("a.kz", (string)row[0]!);
                Assert.EndsWith($"\n{row[1]}\n", Both("--jobs", "2", "a.kz").Output, StringComparison.Ordinal);
            }

            Written("a.kz", MockTests.Options);
            Assert.EndsWith("\n4 tests: 2 passed, 1 failed, 1 not run\n", Both("a.kz").Output, StringComparison.Ordinal);
            Both("--release", "--format", "json", "a.kz");
            Both("--filter", "one", "a.kz");
            Assert.Equal(0, Both("--accept", "--allow-skips", "a.kz").Code);
            Assert.Equal(File.ReadAllText(Path.Combine(sides[0], "a.kz")), File.ReadAllText(Path.Combine(sides[1], "a.kz")));

            var unreached = MockTests.Unreached;
            Written("a.kz", unreached);
            Assert.Equal(0, Both("a.kz").Code);
            var plain = Processes.Capture(stage1.Executable, ["run", .. Std, "--runtime", stage1.TestIr, "a.kz"], sides[1], BuildLimit, new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache });
            Assert.Equal((0, "5\n", ""), (plain.Code, plain.Output, plain.Error));

            Written("a.kz", unreached.Replace("check Rows() == 30", "check Real(\"s\").Other() == 30", StringComparison.Ordinal));
            Assert.Contains("mock-mismatch: `Fake` has no `Size()`", Both("a.kz").Error, StringComparison.Ordinal);
            foreach (var (command, words) in ((string, string[])[])[("check", ["run", "a.kz"]), ("run", ["run", "a.kz"]), ("build", ["build", "a.kz", "-o", "a.out"])])
            {
                var told = Processes.Capture(CommandTests.Host, [CommandTests.Dll, .. words], sides[0], BuildLimit, new Dictionary<string, string?>());
                var own = Processes.Capture(stage1.Executable, [command, .. Std, "--runtime", stage1.TestIr, .. words[1..]], sides[1], BuildLimit, new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache });
                Assert.Contains("mock-mismatch: `Fake` has no `Size()`", told.Error, StringComparison.Ordinal);
                Assert.Equal((command, told.Code, told.Output, told.Error.ReplaceLineEndings("\n")), (command, own.Code, own.Output, own.Error));
            }

            Written("a.kz", unreached.Replace("class Fake(string p)", "class Fake()", StringComparison.Ordinal));
            const string Inner = "does not build: argument-mismatch: "; // the words after it are each compiler's own
            var why = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "a.kz"], sides[0], BuildLimit, new Dictionary<string, string?>()).Error;
            Assert.Contains(Inner, why, StringComparison.Ordinal);
            var (ended, none, said) = Tested(cache, null, ["a.kz"], sides[1]);
            Assert.Equal((1, ""), (ended, none));
            Assert.StartsWith(why[..(why.IndexOf(Inner, StringComparison.Ordinal) + Inner.Length)], said, StringComparison.Ordinal);

            // the programs of a run are linked side by side: of their calls of clang that each fail, one failure is written
            Written("a.kz", MockTests.Options);
            var unlinked = Path.Combine(directory, "unlinked.ll");
            File.WriteAllText(unlinked, string.Join('\n', File.ReadAllText(stage1.TestIr).Split('\n').Select(l => l.StartsWith("; clang: ", StringComparison.Ordinal) ? "; clang: no-clang-of-this-name" : l)));
            var refused = Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", unlinked, "--jobs", "3", "a.kz"], sides[1], BuildLimit, new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache });
            Assert.Equal((1, ""), (refused.Code, refused.Output));
            Assert.StartsWith("error: clang cannot be started\n  note: ", refused.Error, StringComparison.Ordinal);
            Assert.Equal(3, Toolchain.Lines(refused.Error).Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Issue K1254, Y15: a value for the run under <c>stage1 test</c>, over the programs of <see cref="RunValueTests"/>: each error of the form, of
    /// a use and of a type at its line and in its words; a run as text and as JSON, in both builds, whose values one start computed before the first test, with
    /// a filter that picks one test and one that picks none that runs; the ways a start fails; a seed that orders its actors; and a value of every
    /// shape, which each test's process reads from the file, under the fenced allocator and behind the count too, each as <c>kurz test</c> writes it.
    /// </summary>
    [Fact]
    public void Stage_1_computes_the_values_for_the_run_as_this_command_does()
    {
        static List<object?[]> Rows(string test) => [.. typeof(RunValueTests).GetMethod(test)!.GetCustomAttributes(typeof(InlineDataAttribute), false).Cast<InlineDataAttribute>().Select(d => d.GetData(null!).Single())];
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-values");
        var cache = Path.Combine(directory, "cache");
        Directory.CreateDirectory(cache);
        void Written(string text) => File.WriteAllText(Path.Combine(directory, "app.kz"), text.ReplaceLineEndings("\n"));

        void Refused(string text, int line, string id, string words)
        {
            Written(id == "unused-variable" ? text + "\n\ntest \"reads none\" {\n    check(1 == 1)\n}\n" : text); // the text has no test of its own, which would be a second error
            var (code, output, error) = Tested(cache, null, ["--warnings-as-errors", "app.kz"], directory); // V5: an unread value for the run is a warning without it
            Assert.Equal((text, 1, ""), (text, code, output));
            var said = Assert.Single(Toolchain.Lines(error), l => !l.Contains(": unused-variable: ", StringComparison.Ordinal) || id == "unused-variable");
            Assert.StartsWith($"app.kz:{line}: {id}: ", said, StringComparison.Ordinal);
            Assert.Contains(words, said, StringComparison.Ordinal);
        }

        (int Code, string Output, string Error) Both(string text, params string[] words)
        {
            Written(text);
            var expected = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "7", .. words, "app.kz"], directory, BuildLimit, new Dictionary<string, string?> { ["CI"] = null });
            expected = (expected.Code, Milliseconds().Replace(expected.Output, "\"ms\":0"), expected.Error.ReplaceLineEndings("\n"));
            var (code, output, error) = Tested(cache, null, ["--seed", "7", .. words, "app.kz"], directory);
            Assert.Equal(expected, (code, Milliseconds().Replace(output, "\"ms\":0"), error));
            return expected;
        }

        try
        {
            var forms = Rows(nameof(RunValueTests.A_value_for_the_run_written_another_way_is_one_syntax_error));
            var uses = Rows(nameof(RunValueTests.Any_other_use_of_a_value_for_the_run_is_one_error));
            var types = Rows(nameof(RunValueTests.A_value_for_the_run_is_an_immutable_data_value_with_no_identity_in_it));
            Assert.True(forms.Count >= 7 && uses.Count >= 13 && types.Count >= 15, $"only {forms.Count}, {uses.Count} and {types.Count} programs are read");
            Assert.All(forms, f => Refused(RunValueTests.Config + f[0], (int)f[1]! + 2, "syntax", (string)f[2]!));
            Assert.All(uses, u => Refused(RunValueTests.Config + u[0], (int)u[2]!, (string)u[1]!, (string)u[3]!));
            var at = Array.FindIndex(RunValueTests.Typed("int", "1").Split('\n'), l => l.StartsWith("per run ", StringComparison.Ordinal)) + 1;
            Assert.All(types, t => Refused(RunValueTests.Typed((string)t[0]!, (string)t[1]!), at, (string)t[2]!, (string)t[3]!));

            Assert.Equal((1, "loading 1\nloading 2\n"), Both(RunValueTests.Two) is var (code, _, error) ? (code, error) : default);
            Both(RunValueTests.Two, "--release", "--format", "json", "--jobs", "1");
            Assert.Equal("loading 1\nloading 2\n", Both(RunValueTests.Two, "--filter", "second").Error);
            Assert.Equal("", Both(RunValueTests.Two, "--filter", "off", "--allow-skips").Error);
            Assert.Contains("the value for the run `other` failed", Both(RunValueTests.Failing("    List<int> ports = [1]\n    print(ports[port])\n")).Error, StringComparison.Ordinal);
            Both(RunValueTests.Failing("    List<int> ports = [1]\n    print(ports[port])\n"), "--format", "json");
            Assert.Contains("callee-crashed ", Both(RunValueTests.Failing("    if port == 2 {\n        Environment.Exit(3)\n    }\n\n")).Error, StringComparison.Ordinal);
            Assert.StartsWith("error: thrown at app.kz:14:\nno config\n", Both(RunValueTests.Throwing).Error, StringComparison.Ordinal);
            Assert.Equal(0, Both(RunValueTests.Speakers).Code);
            Assert.Equal(0, Both(RunValueTests.Every).Code);
            if (!OperatingSystem.IsWindows())
            {
                // the account alone reads the file the start made (Y15), and this command's
                const string rights = RunValueTests.Config + "per run Config config = Config(1)\n\ntest \"rights\" {\n    path = Environment.Variable(\"KURZ_VALUES\") else {\n        EnvError => \"none\"\n    }\n"
                    + "    done = Command.New(\"stat\").Args([\"-c\", \"%a\", path]).Output() else {\n        else => return\n    }\n    print(string.FromUtf8Lossy(done.Stdout).Trim())\n    check config.Port == 1\n}\n";
                Assert.Equal("test \"rights\" ... ok\n    600\n1 test: 1 passed, 0 failed, 0 not run\n", Both(rights).Output);
            }

            Written(RunValueTests.Every);
            foreach (var (runtime, name) in new[] { (ListTests.Fenced, "fenced"), (ListTests.Bytes(), "counted") })
            {
                var text = RuntimeText(runtime, Path.Combine(directory, name + ".ll"));
                var (ended, output, said) = Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", text, "--seed", "7", "app.kz"], directory, BuildLimit, new Dictionary<string, string?> { [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache });
                Assert.Equal((name, 0, ""), (name, ended, said));
                Assert.EndsWith("\n2 tests: 2 passed, 0 failed, 0 not run\n", output, StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Design record, section 13: the tests of each package pass where stage 1 builds and runs them, as many as where this command does
    /// (<see cref="PackageTests"/>), so that a form a package takes up is one that both compilers read. They run in the test build, whose run is
    /// the shorter one here, and leave no file.
    /// </summary>
    internal void Stage_1_passes_the_tests_of_a_package(string package, int tests)
    {
        var directory = Directory.CreateTempSubdirectory("kurz-stage1-package-").FullName;
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(directory, "root")).FullName;
            var (code, written, error) = Tested(Path.Combine(directory, "cache"), null, [Path.Combine(CorpusTests.Root, package)], root, limit: PackageTests.PackageLimit);
            Assert.True(code == 0, PackageTests.FailedTests(written) + error);
            Assert.EndsWith($"\n{tests} tests: {tests} passed, 0 failed, 0 not run\n", written.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFileSystemEntries(root));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [GeneratedRegex("^([0-9]+) ")]
    private static partial Regex Place();

    /// <summary>The files under a folder, each with its path in it and its bytes as one character each.</summary>
    private static string FilesOf(string folder) => string.Join("\n", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(path => $"{Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/')}: {System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(path))}"));

    /// <summary>What <c>stage1 test</c> gives for the words, with its places in the folder given and its log and trace as nobody set them.</summary>
    private (int Code, string Output, string Error) Tested(string cache, string? threads, string[] words, string from, string? ci = null, TimeSpan? limit = null) =>
        Processes.Capture(stage1.Executable, ["test", .. Std, "--runtime", words.Contains("--release") ? stage1.ReleaseIr : stage1.TestIr, .. words], from, limit ?? BuildLimit, new Dictionary<string, string?>
        {
            [OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_CACHE_HOME"] = cache,
            ["KURZ_LOG"] = null,
            ["KURZ_THREADS"] = threads,
            ["KURZ_TRACE"] = null,
            ["CI"] = ci,
        });

    [GeneratedRegex("[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}[.][0-9]{3}Z")]
    private static partial Regex Stamp();

    [GeneratedRegex("\"ms\":[0-9]+")]
    private static partial Regex Milliseconds();

    [GeneratedRegex("took [0-9]+ ms")]
    private static partial Regex Took();

    [GeneratedRegex("no variable (`[^`]*`) is in sight")]
    private static partial Regex Unseen();

    /// <summary>
    /// Issue K1051: a released program of stage 1 holds the functions of the runtime it reaches, and not the whole object it is linked to: the
    /// linker leaves out the sections nothing reaches, as rustc has it do. With the whole of it the program is larger than half the object.
    /// </summary>
    [Fact]
    public void A_released_program_of_stage_1_leaves_out_what_it_does_not_reach_of_the_runtime()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-size");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "hello.kz");
            File.WriteAllText(source, "print(\"hello\")\n");
            var program = Path.Combine(directory, OperatingSystem.IsWindows() ? "hello.exe" : "hello");
            Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, ["build", "--release", .. Std, "--runtime", stage1.ReleaseIr, source, "-o", program], directory, BuildLimit));
            Assert.Equal(["exit 0", "out: hello"], Ran(Toolchain.Run(program)));
            var (size, whole) = (new FileInfo(program).Length, new FileInfo(stage1.ReleaseObject).Length);
            Assert.True(size * 2 < whole, $"the program has {size} bytes and the runtime's object {whole}");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// W1 (issue 31): stage 1 checks <c>std/std.kz</c> as the standard library, <c>--library</c>, with the files of each target as its
    /// folder <c>sys</c>, its keywords <c>retry</c> and <c>every</c> (J14, J15) among its declarations; the
    /// control is the same file checked as a program, whose keyword <c>retry</c> is one of the library's already (J9). It is read with the runtime text of
    /// this machine and with that text as a machine of 64-bit Arm has it, whose assembler has no Intel syntax, by which stage 1 tells Arm.
    /// </summary>
    [Fact]
    public void Stage_1_reads_the_standard_library_whole()
    {
        string Runtime(params string[] parts) => Path.Combine([CorpusTests.Root, "runtime", .. parts]);
        var std = Path.Combine(CorpusTests.Root, "std", "std.kz");
        var arm = Path.Combine(stage1.Toolchain.Directory, "stage1-std-arm.ll");
        try
        {
            var retry = Array.FindIndex(File.ReadAllLines(std), l => l.StartsWith("keyword retry ", StringComparison.Ordinal)) + 1;
            Assert.InRange(retry, 15_000, int.MaxValue);
            const string intel = "module asm \".intel_syntax ";
            var text = File.ReadAllText(stage1.TestIr);
            Assert.Equal(RuntimeInformation.ProcessArchitecture != Architecture.Arm64, text.Contains(intel, StringComparison.Ordinal));
            File.WriteAllText(arm, text.Replace(intel, "module asm \".other_syntax ", StringComparison.Ordinal));
            foreach (var system in (string[])["linux", "windows"])
            {
                foreach (var processor in (string[])["x86-64", "arm64"])
                {
                    var runtime = processor == "arm64" ? arm : stage1.TestIr;
                    string[] words = ["--allow", "raw", "--allow", "native", "--allow", "keywords", "--folder", $"sys={Runtime(system, $"{system}.kz")}", "--folder", $"sys={Runtime(system, processor, $"{processor}.kz")}", "--runtime", runtime, std];
                    var (code, written, error) = Processes.Capture(stage1.Executable, ["check", "--library", .. words], CorpusDirectory, CheckLimit);
                    Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not read the standard library for {system} on {processor}: exit {code}, {written}{error}");
                    var (refused, _, reason) = Processes.Capture(stage1.Executable, ["check", .. words], CorpusDirectory, CheckLimit);
                    Assert.Equal(1, refused);
                    Assert.StartsWith($"{std}:{retry}: keyword-redefined: ", reason, StringComparison.Ordinal);
                }
            }

            // the switch is `check`'s alone, once
            foreach (var words in (string[][])[["check", "--library", "--library", "--runtime", stage1.TestIr, std], ["ir", "--library", std, "--runtime", stage1.TestIr, "-o", arm + ".ll"]])
            {
                var (code, _, error) = Processes.Capture(stage1.Executable, words, CorpusDirectory, CheckLimit);
                Assert.Equal(1, code);
                Assert.Equal(Command.Usage, error);
            }
        }
        finally
        {
            File.Delete(arm);
        }
    }

    /// <summary>
    /// A command of <paramref name="compiler"/>, a stage, on x86-64 Linux under a stack limit of 832 KiB, so that work on the main thread's own
    /// stack, which has 1 MiB on Windows, in place of the one <c>CompilerRun</c> has is red here too (issue K958).
    /// </summary>
    private static (int Code, string Output, string Error) Narrowly(string compiler, string[] words, string directory, TimeSpan limit) =>
        OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? Processes.Capture("/bin/sh", ["-c", "ulimit -s 832 && exec \"$@\"", "sh", compiler, .. words], directory, limit)
            : Processes.Capture(compiler, words, directory, limit);

    /// <summary>The words of <c>stage1 runtime-ir</c> that write <paramref name="text"/> and the object beside it.</summary>
    private static string[] RuntimeWords(string text, bool release, string? sources = null) =>
        ["runtime-ir", .. release ? ["--release"] : Array.Empty<string>(), .. sources is null ? Array.Empty<string>() : ["--sources", sources], "-o", text, "--object", Path.ChangeExtension(text, ".o")];

    /// <summary>
    /// The text of the runtime that <paramref name="compiler"/>, a stage, writes from the sources in <paramref name="sources"/>, or from those it holds where that is null, with
    /// its object beside it.
    /// </summary>
    private static string OwnRuntime(string compiler, string? sources, string text, bool release)
    {
        var ended = Narrowly(compiler, RuntimeWords(text, release, sources), Path.GetDirectoryName(text)!, BuildLimit);
        Assert.True(ended == (0, "", ""), $"{Path.GetFileName(compiler)} does not write the runtime: exit {ended.Code}, {ended.Output}{ended.Error}");
        return text;
    }

    /// <summary>
    /// Section 2 (issue 31): <c>stage1 runtime-ir</c> writes the runtime of this machine from the sources of <c>runtime/</c> and <c>std/</c>,
    /// in a test build and in a release build: the first lines of its text are the ones of <c>kurz runtime-ir</c>, the clang, the options, the
    /// names every file sees and the numbers of the unions' types among them, and the line of the object names the SHA-256 of the object it
    /// wrote. Every twenty-fifth corpus case of a run, built by stage 1 with that
    /// runtime in the build its header names, runs as its header says.
    /// </summary>
    [Fact]
    public void Stage_1_writes_the_runtime_this_compiler_writes_and_the_programs_with_it_run_as_their_headers_say()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-runtime");
        Directory.CreateDirectory(directory);
        try
        {
            var texts = new Dictionary<bool, string>();
            foreach (var (release, theirs) in new[] { (false, stage1.TestIr), (true, stage1.ReleaseIr) })
            {
                texts[release] = OwnRuntime(stage1.Executable, null, Path.Combine(directory, release ? "release.ll" : "test.ll"), release);
                var (own, other) = (File.ReadAllLines(texts[release]), File.ReadAllLines(theirs));
                Assert.Equal(["; build:", "; clang:", "; options:", "; names:", "; object:", "; types:"], other.Take(6).Select(l => l[..(l.IndexOf(':', StringComparison.Ordinal) + 1)]));
                Assert.Equal(other.Take(4), own.Take(4));
                Assert.Equal($"; object: {Digest(Path.ChangeExtension(texts[release], ".o"))} {Path.ChangeExtension(texts[release], ".o")}", own[4]);
                Assert.Equal(other[5], own[5]);
            }

            var headers = CorpusTests.CaseFiles().ToDictionary(c => c, c => CorpusTests.ReadCase(c).Header, StringComparer.Ordinal);
            var runs = headers.Where(h => !h.Value.Tests && h.Value.Expectation != Expectation.Error && RunsHere(h.Key, h.Value)).Select(h => h.Key).Order(StringComparer.Ordinal).ToList();
            var failures = new List<string?>();
            var ran = 0;
            foreach (var relativePath in runs.Where((_, i) => i % 25 == 0))
            {
                var header = headers[relativePath];
                var own = Run(relativePath, header, header.Build == BuildKind.Release, texts[header.Build == BuildKind.Release]);
                if (own.Any(l => Regex.IsMatch(l, NotSupportedForm)))
                {
                    continue; // read by the floor's test, which names what stage 1 does not read
                }

                failures.Add(Mismatch(relativePath, "the header", Cuts(own), RunVerdict(relativePath, header)));
                ran++;
            }

            var found = failures.OfType<string>().ToList();
            Assert.True(found.Count == 0, $"{found.Count} programs with stage 1's runtime differ:\n{string.Join("\n", found.Take(30))}");
            Assert.InRange(ran, 40, int.MaxValue);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Section 2 (issue 31): the helpers of the runtime that stage 1 holds as text (<c>compiler/kz/runtime-helpers.kz</c>), which is Linux's,
    /// are the ones this compiler's emitter writes: each has the head of the emitter's helper of its name and calls the functions it calls, in
    /// its order. Stage 1 makes the helper that reads a line of <c>Stdin</c> of the one that reads a line of a file (<c>HelperLines</c>), with
    /// a buffer of the heap of standard input and the read between the two calls that name the holder of the reader's lock (S22, issue K857):
    /// the emitter's two differ by those calls alone. The program's start and the reads of the processor's sets are each system's own, and
    /// what <c>HelperLines</c> makes of the text for another system is held by the test of the runtimes of the other systems. The table of the
    /// powers of five (X7) is the one of the emitter too: a test block of stage 1 holds the line it writes to the digest of the emitter's.
    /// </summary>
    [Fact]
    public void The_helpers_of_the_runtime_stage_1_holds_as_text_are_the_ones_this_compiler_writes()
    {
        var own = HelpersOf(File.ReadLines(Path.Combine(CorpusTests.Root, "compiler", "kz", "runtime-helpers.kz")));
        Assert.InRange(own.Count, 19, int.MaxValue);
        var runtime = Builder.CheckRuntime(Target.Linux, Arch.X64);
        var ir = Toolchain.Lines(Builder.Compile(SourceText.FromString("runtime-ir", Command.RuntimeHarness), [], runtime, testBuild: true, cpu: () => Cpu.Baseline, libraryCalls: true).Program!.Ir);
        var fives = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ir.Single(l => l.StartsWith("@\"parse.fives\" = ", StringComparison.Ordinal)).TrimEnd('\r')))); // the IR's lines end as the system's do
        Assert.Contains($"    check(Hex.Encode(Sha256.Hash(fives.Bytes)) == \"{fives}\")", File.ReadLines(Path.Combine(CorpusTests.Root, "compiler", "kz", "tests-runtime-text.kz")));
        var theirs = Defined(ir);
        Assert.All(own, d => Assert.Equal(theirs[d.Key], d.Value));
        static string[] OfStdin(string called) => called switch
        {
            "rt.common.Allocate" => ["rt.common.StdinAllocate"],
            "rt.sys.ReadFile" => ["rt.common.StdinWaits", called, "rt.common.StdinWaited"],
            _ => [called],
        };
        Assert.Equal(theirs["lines.pull"].Skip(1).SelectMany(OfStdin), theirs["stdin.pull"].Skip(1));
    }

    /// <summary>The helpers an IR text defines, as <see cref="Defined"/> gives them, without a program's start and the reads of the processor's sets.</summary>
    private static List<KeyValuePair<string, List<string>>> HelpersOf(IEnumerable<string> lines) =>
        [.. Defined(lines).Where(d => d.Key != "main" && !d.Key.StartsWith("kz.", StringComparison.Ordinal))];

    /// <summary>
    /// The functions an IR text defines, by their names without the line that one of a source file carries, <c>std.Free</c> for
    /// <c>std.Free.980</c>: of each its head, and then the names of the functions it calls, in their order.
    /// </summary>
    private static Dictionary<string, List<string>> Defined(IEnumerable<string> lines)
    {
        var defined = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? calls = null;
        foreach (var line in lines.Select(l => l.Trim()))
        {
            var name = Regex.Match(line, "@\"?([^\"(]+?)(?:\\.[0-9]*)?\"?\\(").Groups[1].Value;
            if (line.StartsWith("define ", StringComparison.Ordinal))
            {
                defined[name] = calls = [Regex.Replace(line, "internal | uwtable.*| \\{$", string.Empty)];
            }
            else if (line == "}")
            {
                calls = null;
            }
            else if (name.Length > 0 && line.Contains("call ", StringComparison.Ordinal))
            {
                calls?.Add(name);
            }
        }

        return defined;
    }

    /// <summary>
    /// Section 2 (issue 31): <c>stage1 runtime-ir</c> writes the runtime of the system its clang builds for: with a clang that names each of
    /// the other systems as its target, its text names the options, the libraries (R16) and the numbers of the unions' types this compiler's module of that system has and
    /// declares the same functions of the system, <c>madvise</c> of Linux not among them, which the fence of Y14 alone calls, its helpers are the emitter's for that system, each with the calls it makes in their order,
    /// and its object is of that processor in that system's format. The clang is a script of
    /// the shell, so the test runs on Linux; the programs with a runtime run on the system itself, in the test this one follows.
    /// </summary>
    [Fact]
    public void Stage_1_writes_the_runtime_of_each_other_system_its_clang_builds_for()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no script of the shell to stand for a clang; the runtime of Windows runs there in the test this one follows
        }

        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-runtime-systems");
        try
        {
            var clang = Clang.Find().Found ?? throw new InvalidOperationException("no clang");
            var others = new[]
            {
                (Target.Linux, Arch.X64, "x86_64-pc-linux-gnu", 62, Cpu.Baseline),
                (Target.Linux, Arch.Arm64, "aarch64-unknown-linux-gnu", 183, Cpu.ArmBaseline),
                (Target.Windows, Arch.X64, "x86_64-pc-windows-msvc", 0x8664, Cpu.Baseline),
                (Target.Windows, Arch.Arm64, "aarch64-pc-windows-msvc", 0xAA64, Cpu.ArmBaseline),
            }.Where(o => (o.Item1, o.Item2) != (Builder.HostTarget!.Value, Builder.HostArch)).ToList();
            Assert.Equal(3, others.Count);
            foreach (var (target, arch, triple, machine, cpu) in others)
            {
                var bin = Path.Combine(directory, triple);
                Directory.CreateDirectory(bin);
                var other = Path.Combine(bin, "clang-23");
                var module = Path.Combine(bin, "module.ll"); // what stage 1 hands clang, whose text holds the heads of the functions alone
                File.WriteAllText(other, $"#!/bin/sh\ncase \" $* \" in\n*' - '*) /usr/bin/tee '{module}' | '{clang.Path}' --target={triple} \"$@\" ;;\n*) exec '{clang.Path}' --target={triple} \"$@\" ;;\nesac\n");
                File.SetUnixFileMode(other, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                var text = Path.Combine(bin, "own.ll");
                var ended = Processes.Capture(stage1.Executable, RuntimeWords(text, release: true), CorpusTests.Root, BuildLimit, new Dictionary<string, string?> { ["PATH"] = bin });
                Assert.True(ended == (0, "", ""), $"{triple}: exit {ended.Code}, {ended.Output}{ended.Error}");
                var program = Builder.Compile(SourceText.FromString("runtime-ir", Command.RuntimeHarness), [], Builder.CheckRuntime(target, arch), testBuild: false, cpu: () => cpu, libraryCalls: true).Program!;
                var own = File.ReadAllLines(text);
                string[] options = [.. Clang.ReleaseFor(target == Target.Windows && arch == Arch.Arm64), .. target == Target.Windows ? [Clang.ThreadTable] : Array.Empty<string>(), .. program.Libraries.Select(l => $"-l{l}"), .. target == Target.Linux ? ["-lm"] : Array.Empty<string>()];
                Assert.Equal(["; build: release", $"; clang: {other}", $"; options: {string.Join(' ', options)}"], own.Take(3));
                Assert.Equal($"; types: {string.Join(' ', program.Types)}", own[5]);
                static List<string> Called(IEnumerable<string> lines) => [.. lines.Select(l => Regex.Match(l, @"^declare [^@]*@(\w+)\(")).Where(m => m.Success).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal)];
                var called = Called(Toolchain.Lines(program.Ir));
                Assert.InRange(called.Count, 20, int.MaxValue);
                Assert.Equal(called, Called(own));
                var names = HelpersOf(File.ReadLines(Path.Combine(CorpusTests.Root, "compiler", "kz", "runtime-helpers.kz"))).Select(d => d.Key).Append("stdin.pull").ToHashSet(StringComparer.Ordinal);
                var theirs = Defined(Toolchain.Lines(program.Ir));
                var helpers = Defined(File.ReadLines(module)).Where(d => names.Contains(d.Key)).ToList();
                Assert.InRange(helpers.Count, 20, int.MaxValue);
                Assert.All(helpers, d => Assert.Equal(theirs[d.Key], d.Value));
                var made = File.ReadAllBytes(Path.ChangeExtension(text, ".o"));
                Assert.Equal(machine, BitConverter.ToUInt16(made, target == Target.Windows ? 0 : 18)); // the processor in the header of a COFF and of an ELF object
            }
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// T18, issue K1458: the compiler written in Kurz and the program it builds, whose remainders call the C library, ask for no glibc after
    /// <see cref="CrossBuildTests.OldestC"/>, whatever this machine has, and the program prints what it prints anywhere.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stage_1_and_what_it_builds_start_on_an_older_C_library(bool release)
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the versions are those of a program of Linux
        }

        var directory = Path.Combine(stage1.Toolchain.Directory, $"stage1-older-{release}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "program.kz"), CrossBuildTests.Text);
            var program = Path.Combine(directory, "program");
            string[] kind = release ? ["--release"] : [];
            Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, ["build", .. kind, .. Std, "--runtime", release ? stage1.ReleaseIr : stage1.TestIr, "program.kz"], directory, BuildLimit));
            Assert.Equal([CrossBuildTests.OldestC, CrossBuildTests.OldestC], new[] { stage1.Executable, program }.Select(CrossBuildTests.NewestOfC));
            var run = Toolchain.Run(program, "0", "4");
            Assert.Equal(["exit 1", .. CrossBuildTests.Printed], [$"exit {run.Code}", .. run.Output]);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary> Section 2: on x86-64 Linux <c>stage1 runtime-ir --target</c> writes the runtime of each machine the command builds for, with the first lines
    /// <c>kurz runtime-ir --target</c> writes, and <c>stage1 build</c> with either links a program of that machine's format that asks for the same libraries of
    /// that system, on Windows the same functions of each, those the runtime's object takes. A block of C functions of the program's own is <c>not supported</c>
    /// there, and a build for a CPU by its name asks clang for that machine's. What starts the program it builds refuses such a runtime, and a build with a clang
    /// that finds no linker for that machine says which package has it.
    /// </summary>
    internal void Stage_1_links_a_program_for_another_machine_with_a_runtime_made_for_it(string target, bool release)
    {
        if (Builder.HostTarget != Target.Linux || Builder.HostArch != Arch.X64)
        {
            return; // no other machine builds for another one
        }

        var directory = Path.Combine(stage1.Toolchain.Directory, $"stage1-{target}-{(release ? "release" : "test")}");
        Directory.CreateDirectory(directory);
        try
        {
            string[] kind = release ? ["--release"] : [];
            var windows = target == "windows-x86-64";
            var (own, theirs) = (Path.Combine(directory, "own.ll"), Path.Combine(directory, "theirs.ll"));
            Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, [.. RuntimeWords(own, release), "--target", target], CorpusTests.Root, BuildLimit));
            Assert.Equal((0, "", ""), CommandTests.Kurz([.. RuntimeWords(theirs, release), "--target", target]));
            var (written, expected) = (File.ReadAllLines(own), File.ReadAllLines(theirs));
            Assert.StartsWith($"; options: --target={(windows ? "x86_64-pc-windows-msvc" : "aarch64-unknown-linux-gnu -mno-outline-atomics")} {(release ? "-O2 " : "-O0 -g ")}", expected[2], StringComparison.Ordinal);
            Assert.EndsWith(windows ? " -fuse-ld=lld -nostdlib -Wl,/entry:kz.start -Wl,/subsystem:console" : " -fuse-ld=lld -nostdlib", expected[2], StringComparison.Ordinal);
            Assert.Equal([.. expected.Take(4), expected[5]], [.. written.Take(4), written[5]]);

            var source = Path.Combine(directory, "program.kz");
            File.WriteAllText(source, CrossBuildTests.Text);
            (int Code, string Output, string Error) Built(string runtime, params string[] words) =>
                Processes.Capture(stage1.Executable, ["build", .. kind, .. words, .. Std, "--runtime", runtime, source], directory, BuildLimit);
            var program = Path.Combine(directory, windows ? "program.exe" : "program");
            var asked = new List<string>();
            foreach (var (runtime, words) in new (string, string[])[] { (own, []), (theirs, []), (own, ["--cpu", windows ? "haswell" : "generic"]) })
            {
                Assert.Equal((0, "", ""), Built(runtime, words));
                if (windows)
                {
                    var (machine, imports) = CrossBuildTests.Imports(program);
                    Assert.Equal(System.Reflection.PortableExecutable.Machine.Amd64, machine);
                    Assert.Contains(imports, l => l.File == "kernel32.dll" && l.Names.Contains("ExitProcess"));
                    asked.Add(string.Join('\n', imports.Select(l => $"{l.File}: {string.Join(' ', l.Names)}")));
                }
                else
                {
                    var (machine, loader, needed) = CrossBuildTests.Needed(program);
                    Assert.Equal((183, "/lib/ld-linux-aarch64.so.1"), (machine, loader)); // EM_AARCH64
                    asked.Add(needed);
                }

                File.Delete(program);
            }

            Assert.Equal([asked[0], asked[0], asked[0]], asked);
            Assert.Contains(windows ? "ucrtbase.dll: ceil ceilf floor floorf fma fmaf fmod fmodf rint rintf trunc truncf" : "libc.so.6 libgcc_s.so.1 libm.so.6", asked[0], StringComparison.Ordinal);

            Assert.Equal(windows ? (0, "", "") : (1, "", "error: a build for linux-arm64 cannot be for the CPU `native`\n  note: it is the CPU of the machine that builds, an x86-64 one\n  help: name a CPU of linux-arm64, or leave --cpu out\n"),
                Built(own, "--cpu", "native"));
            foreach (var word in new[] { "run", "test" })
            {
                Assert.Equal((1, "", $"error: the runtime's IR is for another machine\n  note: it is for {target}, and `{word}` starts what it builds on this one\n  help: write it with kurz runtime-ir, without --target\n"),
                    Processes.Capture(stage1.Executable, [word, .. kind, .. Std, "--runtime", own, source], directory, BuildLimit));
            }

            // the system's `echo` answers the question for the linker's path with the words of the question
            var (bare, echo) = (Path.Combine(directory, "bare.ll"), Path.Combine(directory, "clang-23"));
            File.CreateSymbolicLink(echo, "/bin/echo");
            File.WriteAllLines(bare, [written[0], $"; clang: {echo}", .. written.Skip(2)]);
            Assert.Equal((1, "", $"error: this machine cannot link for {target}\n  note: the clang found, {echo}, finds no {(windows ? "lld-link" : "ld.lld")}, the linker of its release\n  help: install the linker of LLVM 23, the package lld-23 on Debian and Ubuntu\n"),
                Built(bare));
            File.WriteAllText(source, "x = 1\nextern \"C\" {\n    int abs(int n)\n}\n\nraw {\n    print(abs(x))\n}\n");
            Assert.Equal((1, "", $"{source}:2: not supported: a block of C functions in a program for another machine, since nothing on this one says whether its libraries have them (R16)\n"),
                Built(own, "--allow", "raw", "--allow", "native"));
            Assert.Equal((0, "", ""), Built(release ? stage1.ReleaseIr : stage1.TestIr, "--allow", "raw", "--allow", "native")); // the control: built for this machine
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary> Section 2: the object of the runtime and of <c>std/</c> is optimised in a test build too, with line tables, by this compiler's
    /// command and by stage 1's, and stage 1 compiles the program it links to it without the optimiser. The clang is a script of the shell that
    /// notes its words, so the test runs on Linux.
    /// </summary>
    internal void A_test_build_links_an_optimised_library_to_a_program_that_is_not()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no script of the shell to stand for a clang
        }

        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-library-optimised");
        try
        {
            Directory.CreateDirectory(directory);
            var clang = Clang.Find().Found ?? throw new InvalidOperationException("no clang");
            var noted = Path.Combine(directory, "words");
            var other = Path.Combine(directory, "clang-23");
            var script = Path.Combine(directory, "script");
            File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" >> '{noted}'\nexec '{clang.Path}' \"$@\"\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Assert.Equal((0, "", ""), Processes.Capture("cp", [script, other], null, TimeSpan.FromSeconds(30))); // a file this process wrote does not start beside a fork
            var source = Path.Combine(directory, "hello.kz");
            File.WriteAllText(source, "print(\"hello\")\n");
            string Noted()
            {
                var levels = File.ReadAllLines(noted).Select(l => string.Join(' ', l.Split(' ').Where(w => w is "-O0" or "-O2" or "-g"))).Where(l => l.Length > 0);
                var all = string.Join(" | ", levels);
                File.Delete(noted);
                return all;
            }

            foreach (var release in new[] { false, true })
            {
                var library = release ? "-O2" : "-O2 -g";
                string[] build = release ? ["--release"] : [];
                using var error = new StringWriter();
                var code = Command.Run(["runtime-ir", .. build, "-o", Path.Combine(directory, "theirs.ll"), "--object", Path.Combine(directory, "theirs.o")], TextWriter.Null, error, () => Clang.Find(directory, null, windows: false, _ => new Processes.BoundedRun(0, "clang version 23.1.4\n", string.Empty, true, string.Empty)));
                Assert.Equal((0, "", library), (code, error.ToString(), Noted()));
                var text = Path.Combine(directory, "own.ll");
                var environment = new Dictionary<string, string?> { ["PATH"] = directory };
                Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, RuntimeWords(text, release), CorpusTests.Root, BuildLimit, environment));
                Assert.Equal(library, Noted());
                Assert.Equal((0, "", ""), Processes.Capture(stage1.Executable, ["build", .. build, .. Std, "--runtime", text, source, "-o", Path.Combine(directory, "hello")], directory, BuildLimit));
                Assert.Equal(release ? "-O2" : "-O0 -g", Noted());
            }
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary> Section 2: a test build of a program whose functions take more than a part's text (<see cref="IrParts.Size"/>) is a call of clang
    /// for each part and one that links, by this compiler's command and by stage 1's, the program prints its sum, and no object stays. A small
    /// program's one call is the control. stage 1's clang is a script of the shell that notes its words, so that half of the test runs where a
    /// shell is.
    /// </summary>
    [Fact]
    public void A_large_program_is_compiled_in_parts_by_this_command_and_by_stage_1_s()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-parts");
        try
        {
            Directory.CreateDirectory(directory);
            var clang = Clang.Find().Found ?? throw new InvalidOperationException("no clang");
            var large = Path.Combine(directory, "large.kz");
            var small = Path.Combine(directory, "small.kz");
            var output = Path.Combine(directory, OperatingSystem.IsWindows() ? "large.exe" : "large");
            var body = string.Concat(Enumerable.Range(0, 100).Select(i => $"    y = (y + {i}) % 1000\n"));
            File.WriteAllText(large, string.Concat(Enumerable.Range(0, 100).Select(f => $"int F{f}(int x) {{\n    mut y = x\n{body}    return y\n}}\n\n"))
                + "mut sum = 7\n" + string.Concat(Enumerable.Range(0, 100).Select(f => $"sum = (sum + F{f}(sum)) % 1000\n")) + "print(sum)\n");
            File.WriteAllText(small, "print(1)\n");
            var expected = "7";
            for (var (f, sum) = (0, 7); f < 100; f++)
            {
                sum = (sum + ((sum + 4950) % 1000)) % 1000;
                expected = sum.ToString(CultureInfo.InvariantCulture);
            }

            var calls = new List<string>();
            var find = () => new ClangSearch(clang.Watched(a => { lock (calls) { calls.Add(string.Join(' ', a)); } }), clang.Path, clang.Version, []);
            HoldParts(source => Command.Run(["build", source, "-o", output], TextWriter.Null, Console.Error, find));
            if (OperatingSystem.IsWindows())
            {
                return;
            }

            var noted = Path.Combine(directory, "words");
            var other = Path.Combine(directory, "clang-23");
            var script = Path.Combine(directory, "script");
            File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" >> '{noted}'\nexec '{clang.Path}' \"$@\"\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Assert.Equal((0, "", ""), Processes.Capture("cp", [script, other], null, TimeSpan.FromSeconds(30))); // a file this process wrote does not start beside a fork
            var runtime = Path.Combine(directory, "named.ll");
            File.WriteAllText(runtime, string.Join('\n', File.ReadAllText(stage1.TestIr).Split('\n').Select(l => l.StartsWith("; clang: ", StringComparison.Ordinal) ? $"; clang: {other}" : l)));
            HoldParts(source =>
            {
                var ended = Processes.Capture(stage1.Executable, ["build", .. Std, "--runtime", runtime, source, "-o", output], directory, BuildLimit, new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = directory });
                Assert.Equal((0, "", ""), ended);
                calls.AddRange(File.ReadAllLines(noted));
                File.Delete(noted);
                return ended.Code;
            });
            Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(directory, "kurz"))); // the objects' folder went

            void HoldParts(Func<string, int> build)
            {
                calls.Clear();
                Assert.Equal(0, build(small));
                Assert.DoesNotContain(" -c ", $" {Assert.Single(calls)} ", StringComparison.Ordinal);
                calls.Clear();
                Assert.Equal(0, build(large));
                Assert.InRange(calls.Count, 3, 6);
                Assert.All(calls.SkipLast(1), c => Assert.Contains("-c -x ir - -o ", c, StringComparison.Ordinal));
                Assert.All(calls.SkipLast(1), c => Assert.False(File.Exists(c.Split(" -o ")[1].Split(' ')[0]), c)); // the object went
                Assert.DoesNotContain(" -c ", $" {calls[^1]} ", StringComparison.Ordinal);
                Assert.Equal((0, $"{expected}\n", ""), Processes.Capture(output, [], null, TimeSpan.FromSeconds(30)));
            }
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary> Section 2: of several parts one that clang fails on, or that the system killed, ends the build of both commands with one text, no link and
    /// no object left, and <c>kurz test --jobs 1</c> runs one clang at a moment. The clang is a script of the shell that makes an empty object, and a
    /// program that ends well where it links, so that the test runs where a shell is.
    /// </summary>
    [Fact]
    public void A_part_that_fails_ends_the_build_of_both_commands_once_and_jobs_bounds_their_clangs()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-parts-fail");
        try
        {
            var cache = Path.Combine(directory, "cache");
            var running = Path.Combine(directory, "running");
            Directory.CreateDirectory(cache);
            Directory.CreateDirectory(running);
            var clang = Path.Combine(directory, "clang-23");
            var noted = Path.Combine(directory, "noted");
            var output = Path.Combine(directory, "large");
            var large = Path.Combine(directory, "large.kz");
            var body = string.Concat(Enumerable.Range(0, 100).Select(i => $"    y = (y + {i}) % 1000\n"));
            var tests = Path.Combine(directory, "large-tests.kz");
            var functions = string.Concat(Enumerable.Range(0, 100).Select(f => $"int F{f}(int x) {{\n    mut y = x\n{body}    return y\n}}\n\n"));
            var calls = string.Concat(Enumerable.Range(0, 100).Select(f => $"    sum = (sum + F{f}(sum)) % 1000\n"));
            File.WriteAllText(large, $"{functions}int All() {{\n    mut sum = 7\n{calls}    return sum\n}}\n\nprint(All())\n");
            File.WriteAllText(tests, $"{functions}test \"a\" {{\n    mut sum = 7\n{calls}    check sum >= 0\n}}\n");
            var runtime = Path.Combine(directory, "named.ll");
            File.WriteAllText(runtime, string.Join('\n', File.ReadAllText(stage1.TestIr).Split('\n').Select(l => l.StartsWith("; clang: ", StringComparison.Ordinal) ? $"; clang: {clang}" : l)));
            var ours = (string[] words) =>
            {
                using var said = new StringWriter();
                var code = Command.Run(words, TextWriter.Null, said, () => Clang.Find(directory, null, windows: false, _ => new Processes.BoundedRun(0, "clang version 23.1.4\n", string.Empty, true, string.Empty)));
                return (Code: code, Error: said.ToString().ReplaceLineEndings("\n"));
            };
            var theirs = (string[] words) =>
            {
                var ended = Processes.Capture(stage1.Executable, [words[0], .. Std, "--runtime", runtime, .. words[1..]], directory, BuildLimit, new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = cache });
                return (ended.Code, ended.Error);
            };

            // the second part, whose object each command numbers 1, fails; one call that links has no `-c`
            foreach (var (ending, why) in new[] { ("echo 'clang-23: error: no such thing' >&2; exit 1", "clang-23: error: no such thing"), ("kill -9 $$", $"{clang} was killed, as the system ends a process where memory runs out") })
            {
                Script($"case \"$*\" in *1.o*) {ending};; esac");
                foreach (var build in new[] { ours, theirs })
                {
                    File.Delete(noted);
                    var (code, error) = build(["build", large, "-o", output]);
                    Assert.Equal(1, code);
                    Assert.StartsWith("error: clang did not build the program\n", error, StringComparison.Ordinal);
                    Assert.Equal(2, error.Split(why).Length);
                    Assert.Equal(2, error.Split("error: clang did not build the program").Length);
                    Assert.All(File.ReadAllLines(noted), c => Assert.Contains("-c -x ir - -o ", c, StringComparison.Ordinal));
                    Assert.False(File.Exists(output));
                }

                Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(cache, "kurz")));
            }

            // each call notes how many run beside it, itself among them, and stays long enough for another to start
            Script($": > '{running}/'$$; ls '{running}' | wc -l >> '{noted}.most'; sleep 0.3; rm '{running}/'$$");
            foreach (var test in new[] { ours, theirs })
            {
                File.Delete(noted);
                File.Delete($"{noted}.most");
                test(["test", "--jobs", "1", tests]); // what the run says of a program that is none of its own is not the subject
                Assert.InRange(File.ReadAllLines(noted).Length, 3, 6);
                Assert.All(File.ReadAllLines($"{noted}.most"), l => Assert.Equal("1", l.Trim()));
            }

            void Script(string first)
            {
                var script = Path.Combine(directory, "script");
                File.WriteAllText(script, $"#!/bin/sh\necho \"$@\" >> '{noted}'\n{first}\ncase \" $* \" in *' -c '*) cat > /dev/null; made=/dev/null;; *) made=/bin/true;; esac\n"
                    + "while [ $# -gt 1 ]; do\n    if [ \"$1\" = -o ]; then cp \"$made\" \"$2\"; fi\n    shift\ndone\n");
                File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                Assert.Equal((0, "", ""), Processes.Capture("cp", [script, clang], null, TimeSpan.FromSeconds(30))); // a file this process wrote does not start beside a fork
            }
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Section 2, R3 (issue 31): the runtime that stage 1 writes lets go once of every block it made and reads none it let go of: the
    /// programs of the actors, of the digests and of the children, built with the runtime stage 1 writes from the sources with the fenced
    /// allocator of Y14 and with the count of the system's bytes, print the lines they print with this compiler's. That the edited allocator
    /// is the one that runs is shown by a program that runs to its end with the allocator as it is and not with the edited one: a read of a
    /// block the program let go of, and 96 megabytes held.
    /// </summary>
    internal void The_runtime_stage_1_writes_lets_go_of_every_block_it_made_once()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-runtime-blocks");
        try
        {
            const string readsFreed = "mut xs = List<int>()\nxs.Add(7)\nraw {\n    p = xs.Pointer\n    xs = List<int>()\n    print(p[0])\n}\n";
            const string holdsMuch = "mut xs = List<long>()\nfor i in 0..<12000000 {\n    xs.Add(i)\n}\n\nprint(xs.Count)\n";
            foreach (var (name, edits, shown, programs) in new[]
            {
                ("fenced", ListTests.FenceAsked, readsFreed, new[] { (Actors("30"), 16074), (Digests("30"), 6241), (Children("3"), 19) }),
                ("counted", ListTests.Counting, holdsMuch, [(Actors("300"), 160848), (Digests("300"), 62401), (Children("10"), 60)]),
            })
            {
                var sources = Path.Combine(directory, name);
                foreach (var file in ListTests.EditedFiles(edits))
                {
                    var path = Path.Combine(sources, file.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, file.Bytes);
                }

                var text = OwnRuntime(stage1.Executable, sources, Path.Combine(sources, "own.ll"), release: false);
                List<string> RanWith(string runtime, string program)
                {
                    File.WriteAllText(Path.Combine(sources, "program.kz"), program);
                    var executable = Path.Combine(sources, OperatingSystem.IsWindows() ? "program.exe" : "program");
                    var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", "--allow", "raw", "program.kz", "--runtime", runtime, "-o", executable], sources, BuildLimit);
                    Assert.True(built == 0, refused);
                    return Ran(Toolchain.Run(executable));
                }

                Assert.Equal("exit 0", RanWith(stage1.TestIr, shown)[0]);
                Assert.NotEqual("exit 0", RanWith(text, shown)[0]);
                foreach (var (program, kept) in programs)
                {
                    Assert.Equal(["exit 0", $"out: {kept}"], RanWith(text, program));
                }
            }
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Section 2 (issue 31): <c>stage1 runtime-ir</c> refuses a command line that names no file for its text, or a machine without an object, with the usage, an output that is a
    /// directory, a folder of `--sources` that holds none, a clang of another major release and a path with none with the lines <c>error:</c>,
    /// <c>note:</c> and <c>help:</c>, and an error in a source with the line of that file, and leaves neither file behind (the command and its spelling <i>(assumed)</i>).
    /// </summary>
    [Fact]
    public void Stage_1_runtime_ir_refuses_a_command_line_and_sources_it_cannot_take()
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-runtime-refused");
        Directory.CreateDirectory(directory);
        try
        {
            var (text, made) = (Path.Combine(directory, "own.ll"), Path.Combine(directory, "own.o"));
            (int Code, string Output, List<string> Lines) Refused(string[] words, string sources, string? path = null)
            {
                var (code, written, error) = Processes.Capture(stage1.Executable, words, sources, BuildLimit, path is null ? null : new Dictionary<string, string?> { ["PATH"] = path });
                Assert.False(File.Exists(text) || File.Exists(made));
                return (code, written, [.. Toolchain.Lines(error)]);
            }

            foreach (var words in (string[][])[["runtime-ir"], ["runtime-ir", "-o", text, "--target", "linux-arm64"], ["runtime-ir", "--object", made], ["runtime-ir", "-o", text, "-o", text, "--object", made], ["runtime-ir", "-o", text, "--object", made, "more"], ["runtime-ir", "-o", text, "--object", made, "--target"], ["runtime-ir", "-o", text, "--object", made, "--target", "linux-arm64", "--target", "linux-arm64"]])
            {
                var usage = Refused(words, CorpusTests.Root);
                Assert.Equal((1, ""), (usage.Code, usage.Output));
                Assert.Equal(Toolchain.Lines(Command.Usage), usage.Lines);
            }

            // a machine that is none and one this machine builds no program for, in the words of `kurz build --target`
            var here = new Machine(Builder.HostTarget!.Value, Builder.HostArch);
            var refusals = Machine.All.Where(m => m != here && !CrossLink.Offered(here, m)).Select(m => m.Name).Append("windows").Append("").ToList();
            Assert.InRange(refusals.Count, 3, 5);
            foreach (var name in refusals)
            {
                using var error = new StringWriter();
                Assert.Equal(1, Command.Run(["build", "--target", name, "missing.kz"], TextWriter.Null, error));
                var refused = Refused([.. RuntimeWords(text, release: false), "--target", name], CorpusTests.Root);
                Assert.Equal((1, "", error.ToString()), (refused.Code, refused.Output, string.Concat(refused.Lines.Select(l => l + "\n"))));
            }

            var folder = Refused(["runtime-ir", "-o", text, "--object", directory], CorpusTests.Root);
            Assert.Equal((1, "error: the output is a directory"), (folder.Code, folder.Lines[0]));
            var textFolder = Refused(["runtime-ir", "-o", directory, "--object", made], CorpusTests.Root);
            Assert.Equal((1, "error: the output is a directory"), (textFolder.Code, textFolder.Lines[0]));
            var gone = Refused(["runtime-ir", "-o", text, "--object", Path.Combine(directory, "gone", "own.o")], CorpusTests.Root);
            Assert.Equal((1, "error: the output's directory does not exist"), (gone.Code, gone.Lines[0]));
            var one = Refused(["runtime-ir", "-o", text, "--object", text], CorpusTests.Root);
            Assert.Equal((1, "error: the object would be written over by the IR"), (one.Code, one.Lines[0]));
            if (OperatingSystem.IsWindows())
            {
                return; // no script of the shell to stand for a clang
            }

            var none = Refused(RuntimeWords(text, release: false, directory), directory);
            Assert.Equal((1, "error: a source of the runtime cannot be read", "  help: name a folder that holds `runtime` and `std` with --sources"), (none.Code, none.Lines[0], none.Lines[^1]));
            var bin = Path.Combine(directory, "bin");
            Directory.CreateDirectory(bin);
            Assert.Equal("error: no clang found", Refused(RuntimeWords(text, release: false), CorpusTests.Root, bin).Lines[0]);
            var other = Path.Combine(bin, "clang");
            File.WriteAllText(other, "#!/bin/sh\necho 'clang version 22.1.0'\necho 'Target: x86_64-pc-linux-gnu'\n");
            File.SetUnixFileMode(other, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Assert.Equal(["error: the clang found is not of LLVM 23", $"  note: found at {other}"], Refused(RuntimeWords(text, release: false), CorpusTests.Root, bin).Lines.Take(2));
            File.WriteAllText(other, "#!/bin/sh\necho 'clang version 23.1.0'\necho 'Target: arm64-apple-darwin24.0'\n");
            var system = Refused(RuntimeWords(text, release: false), CorpusTests.Root, bin).Lines;
            Assert.Equal("error: no runtime for this system", system[0]);
            Assert.Contains("arm64-apple-darwin24.0", system[1], StringComparison.Ordinal);
            if (here.Name == "linux-x86-64")
            {
                // the linker clang finds is asked for its release, and a command that fails takes away the libraries of names it made
                var named = Path.Combine(directory, "named");
                void Script(string name, string body)
                {
                    var script = Path.Combine(directory, "script");
                    File.WriteAllText(script, "#!/bin/sh\n" + body);
                    File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                    Assert.Equal((0, "", ""), Processes.Capture("cp", [script, Path.Combine(bin, name)], null, TimeSpan.FromSeconds(30))); // a file this process wrote does not start beside a fork
                }

                string Failure(string linker, string compiles, string output)
                {
                    File.Delete(named);
                    Script("linker", $"echo '{linker}'\n");
                    Script("clang", $$"""
                        case " $* " in
                        *' --version '*) echo 'clang version 23.1.0'; echo 'Target: x86_64-pc-linux-gnu'; exit 0 ;;
                        *' -print-prog-name='*) echo '{{bin}}/linker'; exit 0 ;;
                        esac
                        /bin/cat > /dev/null
                        case " $* " in *' -c '*) {{compiles}} ;; esac
                        while [ "$1" != -o ]; do shift; done
                        echo "$2" >> '{{named}}'
                        : > "$2"

                        """);
                    var line = Refused(["runtime-ir", "-o", output, "--object", made, "--target", "linux-arm64"], CorpusTests.Root, bin).Lines[0];
                    Assert.Empty(Directory.GetFiles(directory, "own.*"));
                    return line;
                }

                string[] libraries = [made + ".libc.so", made + ".libgcc_s.so", made + ".libm.so"];
                Assert.Equal("error: this machine cannot link for linux-arm64", Failure("LLD 22.1.8 (compatible with GNU linkers)", ":", text));
                Assert.False(File.Exists(named)); // refused before clang made anything
                Assert.NotEqual("error: this machine cannot link for linux-arm64", Failure("Ubuntu LLD 23.1.8 (compatible with GNU linkers)", "exit 1", text));
                Assert.Equal(libraries, File.ReadAllLines(named));
                Assert.Equal("error: the IR cannot be written", Failure("LLD 23.1.8 (compatible with GNU linkers)", ":", Path.Combine(directory, new string('n', 300))));
                Assert.Equal([.. libraries, made], File.ReadAllLines(named));
            }

            var sources = Path.Combine(directory, "sources");
            foreach (var file in ListTests.EditedFiles())
            {
                var path = Path.Combine(sources, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, file.Bytes);
            }

            var std = Path.Combine(sources, "std", "std.kz");
            var lines = File.ReadAllLines(std).Length;
            File.AppendAllText(std, "\nint Broken() => 1;\n");
            var broken = Refused(RuntimeWords(text, release: false, sources), directory);
            Assert.Equal(1, broken.Code);
            Assert.StartsWith($"std/std.kz:{lines + 2}: semicolon: ", Assert.Single(broken.Lines), StringComparison.Ordinal);
            File.WriteAllText(std, "pub int One() => 1\n");
            Assert.Equal("error: the runtime's sources do not hold what a program calls", Refused(RuntimeWords(text, release: false, sources), directory).Lines[0]);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    [Fact]
    public void This_compiler_builds_stage_1_for_windows_whose_runtime_runs_a_program_as_linux_s_does()
    {
        // stage 1's command runs clang, which the runtime of Windows starts (S17 to S21), so that the gate holds stage 1 on Windows as on
        // Linux; read on every system from the runtime of Windows, and the control: stage 1 was built here
        var built = Builder.Compile(Stage1.Source(), [], Builder.CheckRuntime(Target.Windows), testBuild: true);
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        Assert.NotEqual("", stage1.Executable);
    }

    [Fact]
    public void A_verdict_that_differs_is_named_with_its_case_both_verdicts_the_first_line_that_differs_and_their_counts()
    {
        Assert.Null(Mismatch("a/b.kz", "the header", ["exit 0", "out: 1"], ["exit 0", "out: 1"]));
        Assert.Equal(
            "a/b.kz: stage 1 says [exit 0 | out: 1 | out: 2] and the header says [exit 0 | out: 1 | out: 3]; the first line that differs is the 3rd, "
            + "`out: 2` against `out: 3`; 3 lines against 3",
            Mismatch("a/b.kz", "the header", ["exit 0", "out: 1", "out: 2"], ["exit 0", "out: 1", "out: 3"]));
        Assert.Equal(
            "a/b.kz: stage 1 says [exit 0] and this compiler says [exit 0 | out: 1]; the first line that differs is the 2nd, no line against `out: 1`; "
            + "1 lines against 2",
            Mismatch("a/b.kz", "this compiler", ["exit 0"], ["exit 0", "out: 1"]));
    }

    /// <summary>
    /// Section 2 (issue 31): stage 1 builds its own source into stage 2, and for that source and for every corpus case stage 1 reads,
    /// stage 2's <c>ir</c> gives what stage 1's gives, its exit code, its lines on standard error and the IR it wrote, byte for byte, as
    /// GCC's bootstrap runs a comparison test of its stage 2 and stage 3 compilers, of their object files (GCC's installation manual,
    /// "Building a native compiler"); a difference names the
    /// case and the first line that differs (<see cref="IrDifference"/>), and the compare ends within <see cref="CompareBudget"/>. The
    /// files are compared on as many threads as the machine has processors, each writing its IR into files of its own, as Rust's
    /// compiletest hands its tests to libtest, which runs them on one thread per processor (<c>std::thread::available_parallelism</c>,
    /// unless <c>RUST_TEST_THREADS</c> names a count); the differences are listed in the order of the files. Stage 1 writes the
    /// machine's runtime that stage 2 is linked to, so that no code of this compiler is in
    /// stage 2, and stage 2 writes that runtime again, its text and its object byte for byte. Stage 1's runtime and its IRs, each kept as its
    /// digest, are written beside its check of the cases, which one thread waits for; that is before the clock starts, with their times in the
    /// line the test writes. On the clock stand the build of stage 2, with nothing beside it, and then its runtime and its IRs (issue K1232).
    /// The IRs of a case are compared where the check says stage 1 reads it, and the lines are read again where two digests differ.
    /// <see cref="SelfHostTestsAlone"/> runs it, while no other test does.
    /// </summary>
    internal void CompareStages()
    {
        var cases = CorpusTests.CaseFiles().Where(c => !CorpusTests.ReadCase(c).Header.Tests).ToList();
        string[][] programs = [[Stage1.Folder], .. cases.Select(c => new[] { Path.Combine(CorpusDirectory, c) })];
        string[] first = new string[programs.Length], second = new string[programs.Length];
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage2");
        Directory.CreateDirectory(directory);
        try
        {
            T Ir<T>(string compiler, int i, Func<int, string, string, T> given)
            {
                var written = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(compiler)}-{i}.ll");
                File.Delete(written);
                string[] allow = i == 0 ? Std : [.. Std, .. Allow(programs[i][0])];
                var (code, _, error) = Narrowly(compiler, ["ir", .. programs[i], "--runtime", stage1.TestIr, .. allow, "-o", written], CorpusDirectory, CheckLimit);
                var result = given(code, error, written);
                File.Delete(written);
                return result;
            }

            string Digested(string compiler, int i) => Ir(compiler, i, (code, error, written) => $"{code} {(File.Exists(written) ? Digest(written) : "none")} {error}");
            List<string> Lines(string compiler, int i) => Ir(compiler, i, (code, error, written) => (List<string>)[$"exit {code}", .. Toolchain.Lines(error), .. File.Exists(written) ? Toolchain.Lines(File.ReadAllText(written)) : []]);
            var own = Path.Combine(directory, "own.ll");
            var alone = Stopwatch.StartNew();
            var runtime = Task.Run(() =>
            {
                OwnRuntime(stage1.Executable, null, own, release: false);
                return alone.Elapsed;
            });
            var check = Task.Run(() => Check(cases, []));
            var stage1Irs = Task.Run(() => Each([.. Enumerable.Range(0, programs.Length)], Math.Max(1, Environment.ProcessorCount - 1), i => first[i] = Digested(stage1.Executable, i)));
            Task.WaitAll(runtime, check, stage1Irs); // all three, where one fails too, since the end of the test removes the directory they write into
            List<int> read = [0, .. Enumerable.Range(1, cases.Count).Where(i => check.Result.TryGetValue(cases[i - 1], out var verdict) && verdict.Construct is null)];
            var before = alone.Elapsed;
            var clock = Stopwatch.StartNew();
            var stage2 = Path.Combine(directory, OperatingSystem.IsWindows() ? "stage2.exe" : "stage2");
            var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", .. Std, Stage1.Folder, "--runtime", own, "-o", stage2], directory, BuildLimit);
            var stood = clock.Elapsed;
            Assert.True(built == 0, $"stage 1 did not build its own source into stage 2: exit {built}\n{refused}");
            string[] Written() => [Digest(own), Digest(Path.ChangeExtension(own, ".o"))];
            var stage1s = Written();
            var again = Task.Run(() =>
            {
                File.Delete(own);
                File.Delete(Path.ChangeExtension(own, ".o"));
                OwnRuntime(stage2, null, own, release: false);
            });
            Task.WaitAll(again, Task.Run(() => Each(read, Environment.ProcessorCount, i => second[i] = Digested(stage2, i))));
            Assert.Equal(stage1s, Written());
            clock.Stop();
            output.WriteLine($"stage 2 built and its IR compared with stage 1's for its own source and {read.Count - 1} corpus cases in {clock.Elapsed.TotalSeconds:F1} s, "
                + $"stage 2 built after {stood.TotalSeconds:F1} s; stage 1's runtime in {runtime.Result.TotalSeconds:F1} s and its IRs within {before.TotalSeconds:F1} s, before the clock");
            string Difference(int i)
            {
                var file = i == 0 ? Stage1.SourcePath : programs[i][0];
                return IrDifference(file, Lines(stage1.Executable, i), Lines(stage2, i)) ?? $"{file}: one stage wrote two IRs in two runs";
            }

            Assert.DoesNotContain(read, i => first[i] is null || second[i] is null); // two digests that nobody made are equal too
            var differing = read.Where(i => second[i] != first[i]).ToList();
            Assert.True(differing.Count == 0, $"stage 2 writes other IR than stage 1 for {differing.Count} files:\n{string.Join("\n", differing.Take(10).Select(Difference))}");
            Assert.True(read.Count - 1 >= FloorHere, $"the compare read {read.Count - 1} corpus cases, under the floor of {FloorHere}");
            var budget = CompareBudget(runtime.Result, OperatingSystem.IsLinux(), RuntimeInformation.ProcessArchitecture);
            Assert.True(clock.Elapsed < budget, $"the compare took {clock.Elapsed.TotalSeconds:F1} s, past its budget of {budget.TotalSeconds:F1} s, which is "
                + $"{CompareTimes(OperatingSystem.IsLinux(), RuntimeInformation.ProcessArchitecture)} times the {runtime.Result.TotalSeconds:F1} s stage 1 took for its runtime");
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>Runs <paramref name="run"/> for each of the files, each taken by the thread that is free first, on threads of their own, since each waits for a program.</summary>
    private static void Each(IReadOnlyList<int> files, int threads, Action<int> run)
    {
        var taken = -1;
        Task.WaitAll([.. Enumerable.Range(0, threads).Select(_ => Task.Factory.StartNew(() =>
        {
            for (int i; (i = Interlocked.Increment(ref taken)) < files.Count;)
            {
                run(files[i]);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default))]);
    }

    [Fact]
    public void An_ir_that_differs_is_named_with_its_file_the_first_line_that_differs_and_the_counts()
    {
        Assert.Null(IrDifference("a.kz", ["exit 0", "define void @kz.main() {"], ["exit 0", "define void @kz.main() {"]));
        Assert.Equal("a.kz: stage 2 writes other IR than stage 1; the first line that differs is the 2nd, `  ret void` against `  ret i32 0`; 3 lines against 3",
            IrDifference("a.kz", ["exit 0", "  ret void", "}"], ["exit 0", "  ret i32 0", "}"]));
        Assert.Equal("a.kz: stage 2 writes other IR than stage 1; the first line that differs is the 3rd, `}` against no line; 3 lines against 2",
            IrDifference("a.kz", ["exit 0", "  ret void", "}"], ["exit 0", "  ret void"]));
    }

    [Fact]
    public void A_count_under_the_floor_is_named_with_the_count_the_floor_and_the_cases()
    {
        Assert.Null(BelowFloor(10, 10, 50));
        Assert.Equal("stage 1 reads 9 of the 50 corpus cases, under its floor of 10", BelowFloor(9, 10, 50));
    }

    [Fact]
    public void The_cases_of_a_run_go_in_their_order_while_the_budget_lasts_and_the_first_whatever_the_clock_says()
    {
        var now = TimeSpan.Zero;
        var ran = new List<string>();
        Assert.Equal(3, WithinBudget(["a", "b", "c", "d"], TimeSpan.FromSeconds(30), () => now, c =>
        {
            ran.Add(c);
            now += TimeSpan.FromSeconds(10);
        }));
        Assert.Equal(["a", "b", "c"], ran);
        var first = new List<string>();
        Assert.Equal(1, WithinBudget(["a", "b"], TimeSpan.Zero, () => TimeSpan.FromSeconds(5), first.Add));
        Assert.Equal(["a"], first);
    }

    [Fact]
    public void The_cases_of_a_run_go_on_several_threads_at_once_each_one_time_and_those_that_ran_are_the_first_of_the_order()
    {
        // issue K934: each of the two cases waits for the other one, which a run of one after another never starts
        using var together = new Barrier(2);
        Assert.Equal(2, WithinBudget(["a", "b"], TimeSpan.FromSeconds(60), () => TimeSpan.Zero, c => Assert.True(together.SignalAndWait(TimeSpan.FromSeconds(30)), $"`{c}` ran alone"), 2));
        var names = Enumerable.Range(0, 200).Select(i => $"{i:D3}").ToList();
        var ran = new ConcurrentBag<string>();
        Assert.Equal(200, WithinBudget(names, TimeSpan.FromSeconds(60), () => TimeSpan.Zero, ran.Add, 8));
        Assert.Equal(names, ran.Order(StringComparer.Ordinal));

        // the clock is read once for each case after the first, and the 51st time it says that the budget is spent
        ran.Clear();
        var reads = 0;
        Assert.Equal(51, WithinBudget(names, TimeSpan.FromSeconds(60), () => TimeSpan.FromSeconds(++reads > 50 ? 60 : 0), ran.Add, 8));
        Assert.Equal(names.Take(51), ran.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_build_each_header_names_goes_first_for_every_case_and_the_other_build_after_them_while_the_budget_lasts()
    {
        var now = TimeSpan.Zero;
        var ran = new List<string>();
        Action<string> Step(string build) => c =>
        {
            ran.Add($"{build} {c}");
            now += TimeSpan.FromSeconds(10);
        };
        Assert.Equal((3, 2), BothBuilds(["a", "b", "c"], ["a", "c"], TimeSpan.FromSeconds(45), () => now, Step("header"), Step("other")));
        Assert.Equal(["header a", "header b", "header c", "other a", "other c"], ran);
        ran.Clear();
        Assert.Equal((1, 1), BothBuilds(["a", "b"], ["a", "b"], TimeSpan.Zero, () => TimeSpan.FromSeconds(5), c => ran.Add("header " + c), c => ran.Add("other " + c)));
        Assert.Equal(["header a", "other a"], ran);
    }

    /// <summary>
    /// null where the two verdicts are one; else the case, both verdicts, the first line in which they differ and how many lines each
    /// has.
    /// </summary>
    /// <summary>
    /// What stage 1's <c>ir</c> and stage 2's give for a file, their exit codes, their lines on standard error and the lines of the IR they
    /// wrote: null where they are the same, else the file, the first line that differs, each side's, and their counts, which stays short
    /// where the IR is long.
    /// </summary>
    internal static string? IrDifference(string file, IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        var at = 0;
        while (at < first.Count && at < second.Count && first[at] == second[at])
        {
            at++;
        }

        if (at == first.Count && at == second.Count)
        {
            return null;
        }

        string Line(IReadOnlyList<string> lines) => at < lines.Count ? $"`{lines[at]}`" : "no line";
        return $"{file}: stage 2 writes other IR than stage 1; the first line that differs is the {Ordinal(at + 1)}, {Line(first)} against {Line(second)}; "
            + $"{first.Count} lines against {second.Count}";
    }

    internal static string? Mismatch(string relativePath, string side, IReadOnlyList<string> own, IReadOnlyList<string> other)
    {
        var at = 0;
        while (at < own.Count && at < other.Count && own[at] == other[at])
        {
            at++;
        }

        if (at == own.Count && at == other.Count)
        {
            return null;
        }

        string Line(IReadOnlyList<string> lines) => at < lines.Count ? $"`{lines[at]}`" : "no line";
        return $"{relativePath}: stage 1 says [{string.Join(" | ", own)}] and {side} says [{string.Join(" | ", other)}]; the first line that differs "
            + $"is the {Ordinal(at + 1)}, {Line(own)} against {Line(other)}; {own.Count} lines against {other.Count}";
    }

    private static string Ordinal(int n) => n % 100 is 11 or 12 or 13 ? $"{n}th" : (n % 10) switch
    {
        1 => $"{n}st",
        2 => $"{n}nd",
        3 => $"{n}rd",
        _ => $"{n}th",
    };

    /// <summary>null where stage 1 reads at least the floor of cases; else the count, the cases and the floor.</summary>
    internal static string? BelowFloor(int handled, int floor, int cases) =>
        handled >= floor ? null : $"stage 1 reads {handled} of the {cases} corpus cases, under its floor of {floor}";

    /// <summary>
    /// starts the cases in the order given, on <paramref name="threads"/> threads of their own, the first whatever <paramref name="elapsed"/>
    /// says and each further one while it says less than the budget, which one thread at a time asks; how many ran, the first ones of the
    /// order.
    /// </summary>
    internal static int WithinBudget(IReadOnlyList<string> cases, TimeSpan budget, Func<TimeSpan> elapsed, Action<string> run, int threads = 1)
    {
        var gate = new Lock();
        var started = 0;
        string? Next()
        {
            lock (gate)
            {
                return started == cases.Count || (started > 0 && elapsed() >= budget) ? null : cases[started++];
            }
        }

        void Work()
        {
            while (Next() is { } relativePath)
            {
                run(relativePath);
            }
        }

        // a thread for each, since a case waits for clang and for its program, which the pool's threads would wait for in the suite's other tests too
        Task.WaitAll(Enumerable.Range(0, Math.Min(threads, cases.Count)).Select(_ => Task.Factory.StartNew(Work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray());
        return started;
    }

    /// <summary>
    /// the cases in the build each one's header names, in their order, and then <paramref name="others"/>, those of them the other
    /// build holds, in the other build, in the same order, each pass through <see cref="WithinBudget"/> on the one clock, so that where the
    /// budget runs short a case keeps the build its header names alone, the test build where its header names none (assumed: the order, and so that the test build alone is asked for);
    /// how many cases each build ran. The second pass starts once every case of the
    /// first ended, so that the two builds of a case, whose files have one name, never stand beside each other.
    /// </summary>
    internal static (int Header, int Other) BothBuilds(IReadOnlyList<string> cases, IReadOnlyList<string> others, TimeSpan budget, Func<TimeSpan> elapsed, Action<string> headerBuild, Action<string> otherBuild, int threads = 1)
    {
        var first = WithinBudget(cases, budget, elapsed, headerBuild, threads);
        return (first, WithinBudget(others, budget, elapsed, otherBuild, threads));
    }

    /// <summary>
    /// Stage 1's <c>check</c> of the cases, a chunk of paths of one set of grants (<see cref="Allow"/>) at a time, in the corpus directory, so that its lines name a case by its path
    /// there; a case it writes no line for reads clean, one with lines of lints alone too (H5). A check that ends otherwise than with 0 and no line or 1 and the lines of the cases it
    /// found an error in or stopped at, more than one of a case among them (E1), a line in neither form that is no help line under a line of a case (N2) and a line of a case it was
    /// not given are failures, and the chunk's cases get no verdict. A case of an error of the release build (V5), which <c>check</c> does not read, is given to <c>ir --release</c> alone.
    /// </summary>
    private Dictionary<string, Checked> Check(IReadOnlyList<string> cases, List<string?> failures)
    {
        var verdicts = new Dictionary<string, Checked>(StringComparer.Ordinal);
        static bool OfRelease(string c) => CorpusTests.HeaderOf(c) is { Build: BuildKind.Release, Expectation: Expectation.Error };
        foreach (var chunk in cases.GroupBy(c => (Grants: string.Join(' ', Allow(c)), Release: OfRelease(c))).SelectMany(g => g.Chunk(g.Key.Release ? 1 : Chunk)))
        {
            string[] command = OfRelease(chunk[0]) ? ["ir", "--release", "-o", Path.Combine(stage1.Toolchain.Directory, "refused.ll"), "--runtime", stage1.ReleaseIr] : ["check", "--runtime", stage1.TestIr];
            string[] words = [.. command, .. Std, .. Allow(chunk[0]), .. chunk];
            var (code, written, error) = Narrowly(stage1.Executable, words, CorpusDirectory, CheckLimit);
            var lints = Toolchain.Lines(error).Where(l => Regex.IsMatch(l, LintForm)).ToLookup(l => Regex.Match(l, LintForm).Groups["file"].Value, StringComparer.Ordinal);
            var lines = Toolchain.Lines(error).Where(l => !Regex.IsMatch(l, LintForm)).ToList();
            var found = new Dictionary<string, Checked>(StringComparer.Ordinal);
            var sound = code is 0 or 1 && (code == 0) == (lines.Count == 0) && written.Length == 0 && lints.All(g => chunk.Contains(g.Key, StringComparer.Ordinal));
            var last = "";
            foreach (var line in sound ? lines : [])
            {
                if (line.StartsWith(HelpForm, StringComparison.Ordinal) && found.TryGetValue(last, out var helped))
                {
                    found[last] = helped with { Said = [.. helped.Said, line] };
                    continue;
                }

                if (line.StartsWith("  ", StringComparison.Ordinal) && found.TryGetValue(last, out var listed) && listed.Said.Count > 0)
                {
                    found[last] = listed with { Said = [.. listed.Said.SkipLast(1), $"{listed.Said[^1]}\n{line}"] }; // F13: a function or a form the call does not fit, under the error
                    continue;
                }

                var notSupported = Regex.Match(line, NotSupportedForm);
                var match = notSupported.Success ? notSupported : Regex.Match(line, ErrorForm);
                var file = match.Groups["file"].Value;
                if (!match.Success || !chunk.Contains(file, StringComparer.Ordinal))
                {
                    sound = false;
                    break;
                }

                last = file;
                var number = int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
                var one = notSupported.Success ? new Checked(null, number, match.Groups["text"].Value) : new Checked(match.Groups["id"].Value, number, null);
                var before = found.GetValueOrDefault(file);
                found[file] = (before is null || (before.Id is null && one.Id is not null) ? one : before) with
                {
                    Said = [.. before?.Said ?? [], one.Id is { } id ? $"error {id} at {number}: {match.Groups["text"].Value}" : $"not supported at {number}"],
                };
            }

            if (!sound)
            {
                failures.Add($"stage 1's check of the {chunk.Length} cases from {chunk[0]} to {chunk[^1]} ended with the exit code {code}, "
                    + $"its lines out of their form:\n{error}{written}");
                continue;
            }

            foreach (var relativePath in chunk)
            {
                verdicts[relativePath] = (found.TryGetValue(relativePath, out var verdict) ? verdict : new Checked(null, 0, null)) with { Lints = [.. lints[relativePath]] };
            }
        }

        return verdicts;
    }

    /// <summary>W1: the option that hands stage 1 the source of <c>std/</c>, whose types of the prelude a case may name.</summary>
    private static readonly string[] Std = ["--std", Path.Combine(CorpusTests.Root, "std", "std.kz")];

    /// <summary>R7: the grants a case's header names, each as an option <c>--allow</c> of stage 1's command, which reads no header.</summary>
    private static string[] Allow(string relativePath) =>
        [.. CorpusTests.ReadCase(relativePath).Header.Grants.SelectMany(g => new[] { "--allow", g })];

    private static List<string> Of(Checked verdict) => verdict.Id is null ? ["builds", .. verdict.Lints] : [.. verdict.Said];

    /// <summary>The lines of a verdict with the id and the line of each error alone, without its words.</summary>
    private static List<string> Places(IEnumerable<string> lines) => [.. lines.Select(l => Regex.Replace(l, "^(error [a-z0-9-]+ at [0-9]+): .*$", "$1", RegexOptions.Singleline))];

    /// <summary> The refused cases whose errors the two compilers say in other words, each with the reason; every other refused case has the same words
    /// from both. A case here whose words are the same is a failure too, so the list is never longer than the difference.
    /// </summary>
    private static readonly Dictionary<string, string> OtherWords = new(StringComparer.Ordinal)
    {
        ["actors/move-reachable-mut-parameter.kz"] = "stage 1 names the one way into the value it found (U47)",
        ["actors/send-needs-word-function.kz"] = "stage 1 does not name what a captured lambda captures (U12)",
        ["actors/when-effect-call.kz"] = "stage 1 does not name the call that waits (U69)",
        ["actors/when-effect-clock.kz"] = "stage 1 does not name the member that reads the clock (U69)",
        ["actors/within-clause-lines-zero.kz"] = "stage 1 writes an expression that runs over lines without the brackets around it (U38)",
        ["classes/base-arguments-field.kz"] = "stage 1 has one text for `: this(...)` and `: base(...)` (K14, K19)",
        ["data/inherit-generic-key-limit.kz"] = "stage 1 does not name the field of the derived type (M9, D6)",
        ["data/inherit-generic-no-text.kz"] = "stage 1 does not name the derived type (D6, D16)",
        ["data/union-equality-first-case-differs.kz"] = "stage 1 has one order for the cases of a union (O4)",
        ["hashing/hasher-equal.kz"] = "stage 1 adds the operand that has no `==` (T18)",
        ["hashing/same-build-copy-without.kz"] = "stage 1 names the function without its type arguments (T33)",
        ["hashing/same-build-own-invalid-copy.kz"] = "stage 1 names the function without its type arguments (T33)",
        ["hashing/secret-converted-looked-at.kz"] = "stage 1 writes no example with the names of the line (H8)",
        ["keywords/cache-value-type.kz"] = "stage 1 does not name what of the value does not cross (J15, U12)",
        ["keywords/every-crosses.kz"] = "stage 1 does not name what a captured lambda captures (U12)",
        ["keywords/group-left-out.kz"] = "stage 1 reads the template once for every use, and names neither the keyword nor the use (J2, J5, J7, J12)",
        ["keywords/name-slot-declared-visible.kz"] = "stage 1 reads the template once for every use, and names neither the keyword nor the use (J2, J5, J7, J12)",
        ["keywords/name-slot-read-changing-call.kz"] = "stage 1 reads the template once for every use, and names neither the keyword nor the use (J2, J5, J7, J12)",
        ["keywords/name-slot-read-nothing.kz"] = "stage 1 reads the template once for every use, and names neither the keyword nor the use (J2, J5, J7, J12)",
        ["keywords/retry-body-no-value.kz"] = "stage 1 reads the block of `retry` as a call (J14, U46)",
        ["keywords/type-slot-two-types.kz"] = "stage 1 reads the template once for every use, and names neither the keyword nor the use (J2, J5, J7, J12)",
        ["memory/cycle-through-derived-data.kz"] = "stage 1 names the field of the derived type on the way (E8)",
        ["memory/intrinsic-create-count.kz"] = "stage 1 names no list of the forms under the error (F13)",
        ["memory/intrinsic-immediate.kz"] = "stage 1 does not name the parameter of an intrinsic (R18)",
        ["memory/intrinsic-other-target-checked.kz"] = "stage 1 names no list of the forms under the error (F13)",
        ["null/assign-through-weak-twice.kz"] = "stage 1 writes the `weak` of the field (R3)",
        ["outcomes/generic-union-two-parameters.kz"] = "stage 1 does not say which argument gave nothing (T27)",
        ["outcomes/keep-argument-partial.kz"] = "stage 1 has one order for the cases of a union (O4)",
        ["outcomes/keep-partial-type.kz"] = "stage 1 has one order for the cases of a union (O4)",
        ["outcomes/keep-side-own-success.kz"] = "stage 1 has one order for the cases of a union (O4)",
        ["types/generic-limit-key-unmet.kz"] = "stage 1 adds the type that has no `==` (M9, T18)",
    };

    /// <summary>
    /// This compiler's verdict on a case, read as a build reads it (W1): its front end's errors, or else its checker's, each with its help line behind it, and the lints of a case
    /// without an error (H5), since stage 1 writes no lint beside an error.
    /// </summary>
    private static List<string> CSharpVerdict(string relativePath)
    {
        var (header, tree, frontEnd) = CorpusTests.ReadCase(relativePath);
        var diagnostics = frontEnd; // which holds the names that the uses of its keywords took, so that the checker's errors are written with the template's (J7)
        if (!frontEnd.HasErrors)
        {
            CorpusTests.CheckCase(relativePath, header, tree, diagnostics);
        }

        var said = diagnostics.Sorted.Where(d => d.Kind != DiagnosticKind.Warning)
            .SelectMany(d => (string[])[d.IsError ? $"error {d.Id} at {d.Line}: {d.Message}" : $"not supported at {d.Line}", .. d.Help is { } help ? [HelpForm + help] : Array.Empty<string>()]).ToList();
        return said.Count > 0 ? said : ["builds", .. diagnostics.Sorted.Select(d => $"{relativePath}:{d.Line}: warning: {d.Id}: {d.Message}")];
    }

    private static List<string> HeaderVerdict(CaseHeader header) =>
        header.Expectation == Expectation.Error && !CorpusTests.BuildIds.Contains(header.ErrorId!) ? [$"error {header.ErrorId} at {header.ErrorLine}"] : ["builds"];

    /// <summary>
    /// What the header says a case's run gives: its exit code, its lines of output and, for an exception, its error line, for
    /// <c>not-char-boundary</c> that line ending in a colon with the line of the cut's position after it, whose number the header does not name
    /// (X10, as <see cref="RunTests"/> holds it), and for <c>thrown</c>, for <c>invalid-input</c>, for <c>check-failed</c>, for
    /// <c>contract-failed</c> and for a <c>deadlock</c> that names its loop that line ending in a colon with the thrown value's, the bound's,
    /// the condition's or the loop's text after it, which the header does not name (O6, U40, Y6, I1, U63, as <see cref="RunTests"/> holds it); a <c>deadlock</c> that more than one call kept out closes has the count of the calls at its
    /// place before the colon and the further places after it (U22, <see cref="RunTests.KeptOut"/>), and an <c>index-out-of-range</c> of a
    /// <c>TextBuilder</c>'s negative count that count on the line after it (X15, <see cref="RunTests.CapacityLines"/>), as an error of a
    /// <c>static</c> field's first read has the way there (K20, <see cref="RunTests.FirstReadLines"/>).
    /// </summary>
    private static List<string> RunVerdict(string relativePath, CaseHeader header) =>
    [
        $"exit {(header.Expectation == Expectation.Throws ? 1 : 0)}",
        .. header.OutputLines.Select(l => "out: " + l),
        .. header.Expectation != Expectation.Throws ? Array.Empty<string>()
            : header.ErrorId == ErrorIds.NotCharBoundary ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", Cut]
            : RunTests.KeptOut.TryGetValue(relativePath, out var kept) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}{kept.Calls}:", .. kept.Under.Select(l => "err: " + l)]
            : RunTests.CapacityLines.TryGetValue(relativePath, out var negative) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", "err: " + negative]
            : RunTests.FirstReadLines.TryGetValue(relativePath, out var way) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", "err: " + way]
            : RunTests.EndedByFail(header) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", "err: " + RunTests.GoesOn]
            : header.ErrorId is ErrorIds.Thrown or ErrorIds.InvalidInput or ErrorIds.CheckFailed or ErrorIds.ContractFailed || RunTests.NamesALoop(header) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", UnderText]
            : [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}"],
    ];

    /// <summary>The line of a cut's position (X10) as <see cref="RunVerdict"/> and <see cref="Cuts"/> write it, its number left out.</summary>
    private const string Cut = "err: byte <n> is inside a code point";

    /// <summary>The lines under such an error line (O6, U40, U63) as <see cref="RunVerdict"/> and <see cref="Cuts"/> write them, one line for all.</summary>
    private const string UnderText = "err: <the text under the error line>";

    /// <summary>
    /// The index of a run's error line of a thrown value (O6), a bound of zero or less (U40), a `check` or a contract that
    /// does not hold (Y6, I1) or a loop of waits (U63), the line its text follows, or -1 where the run has none and where the lines under a
    /// <c>deadlock</c> are further places of calls kept out (U22), which the verdict names each (<see cref="RunTests.KeptOut"/>).
    /// </summary>
    private static int TextAt(List<string> run)
    {
        var at = run.FindIndex(l => Regex.IsMatch(l, $"^err: error: ({ErrorIds.Thrown}|{ErrorIds.InvalidInput}|{ErrorIds.CheckFailed}|{ErrorIds.ContractFailed}|deadlock) at .*:$"));
        return at >= 0 && at + 1 < run.Count && run[at + 1].StartsWith("err: kept out at ", StringComparison.Ordinal) ? -1 : at;
    }

    /// <summary>
    /// A run's lines with the number of a cut's position left out, and the lines under the error line <see cref="TextAt"/> finds, at least
    /// one, taken as one, as the header's verdict has them (<see cref="RunVerdict"/>).
    /// </summary>
    private static List<string> Cuts(List<string> run)
    {
        var text = TextAt(run);
        List<string> lines = text >= 0 && text + 1 < run.Count ? [.. run.Take(text + 1), UnderText] : run;
        return lines.Select(l => Regex.IsMatch(l, "^err: byte [0-9]+ is inside a code point$") ? Cut : l).ToList();
    }

    /// <summary>
    /// Stage 1's build of a case, a release where <paramref name="release"/> says so, with this compiler's runtime or the text <paramref name="runtime"/> names, and the run of the program with the trace of the calls
    /// off, on <paramref name="threads"/> where it names a count (<see cref="RunOf"/>): its exit code and the lines of both its streams, or stage 1's failure to build it.
    /// </summary>
    private List<string> Run(string relativePath, CaseHeader header, bool release, string? runtime = null, string? threads = null)
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-" + Name(relativePath));
        Directory.CreateDirectory(directory);
        try
        {
            var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            string[] arguments = ["build", .. release ? ["--release"] : Array.Empty<string>(), relativePath, "--runtime", runtime ?? (release ? stage1.ReleaseIr : stage1.TestIr), .. Std, .. Allow(relativePath), "-o", executable];
            var (built, _, refused) = Processes.Capture(stage1.Executable, arguments, CorpusDirectory, BuildLimit);
            if (built != 0)
            {
                return [$"stage 1 did not build it: exit {built}", .. Toolchain.Lines(refused)];
            }

            return RunOf(relativePath, header, executable, threads);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// this compiler's program of a case in a test build, or a release where <paramref name="release"/> says so, built from the file
    /// stage 1 builds, and its run as <see cref="Run"/> runs stage 1's: its exit code and the lines of both its streams, or the lines of a
    /// build this compiler refuses.
    /// </summary>
    private List<string> ThisCompilersRun(string relativePath, CaseHeader header, bool release)
    {
        var path = Path.Combine(CorpusDirectory, relativePath);
        var source = SourceText.FromBytes(relativePath, File.ReadAllBytes(path), out var invalid)?.From(path)
            ?? throw new InvalidOperationException($"{relativePath}: {invalid}");
        var compilation = Builder.Compile(source, header.Grants, stage1.Toolchain.Runtime, testBuild: !release);
        if (compilation.Program is not { } program)
        {
            return ["this compiler did not build it", .. compilation.Diagnostics.Sorted.Select(d => d.ToString())];
        }

        var executable = stage1.Toolchain.Build(program, "kurz-" + Name(relativePath));
        try
        {
            return RunOf(relativePath, header, executable);
        }
        finally
        {
            Toolchain.Remove([Path.GetDirectoryName(executable)!]);
        }
    }

    /// <summary>
    /// E3, U35: the run of a case's program with the trace of the calls off, on one thread where the case's <c>threads: 1</c> line asks for it, else
    /// on <paramref name="threads"/> where it names a count, and with the log line of a crash left out where its <c>rules:</c> line names a rule of a crash, and, in a case that names its loop of waits
    /// (U63), the ID of each chain, which a thread draws at random (U17), as one word, all three as <see cref="RunTests"/> runs a case.
    /// </summary>
    private static List<string> RunOf(string relativePath, CaseHeader header, string executable, string? threads = null)
    {
        var count = header.OneThread ? "1" : threads;
        var (code, written, error) = count is null ? Toolchain.Run(executable) : Toolchain.Run(executable, "0", count);
        var run = Ran((code, written, CaseRunner.LeftOut(error, header)));
        return RunTests.NamesALoop(header) ? run.Select(RunTests.Chains).ToList() : run;
    }

    /// <summary>The SHA-256 of a file's bytes in lowercase hexadecimal digits, as the line <c>; object:</c> names an object's.</summary>
    private static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>The name of a case's directory among the builds: its path, with no separator and no extension.</summary>
    private static string Name(string relativePath) => relativePath.Replace('/', '_').Replace(".kz", "", StringComparison.Ordinal);

    /// <summary>A program's run as the gate compares it: its exit code and the lines of its output and of its error stream.</summary>
    private static List<string> Ran((int Code, IReadOnlyList<string> Output, string Error) run) =>
        [$"exit {run.Code}", .. run.Output.Select(l => "out: " + l), .. Toolchain.Lines(run.Error).Select(l => "err: " + l)];
}
