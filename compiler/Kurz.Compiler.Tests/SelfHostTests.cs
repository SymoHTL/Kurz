using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Corpus;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;
using Xunit.Abstractions;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Stage 1, the compiler written in Kurz (<c>compiler/kz/</c>; compiler/README.md, "The compiler written in Kurz"), built
/// once with this compiler as a test build, and the IR of the runtime and of <c>std/</c> that <c>kurz runtime-ir --object</c> writes for a
/// test build and for a release build, each with its object, compiled once, which stage 1 links its own module to. A machine without the clang of the pinned major fails every test
/// that needs it with the command's lines on the search (<see cref="Toolchain"/>, the owner, 2026-12-11, issue 763, Q9).
/// </summary>
public sealed class Stage1 : IDisposable
{
    public Stage1()
    {
        Toolchain = new Toolchain();
        var compilation = Builder.Compile(Source(), [], Toolchain.Runtime, testBuild: true);
        if (compilation.Program is not { } program)
        {
            throw new InvalidOperationException($"the compiler refuses stage 1: {string.Join("; ", compilation.Diagnostics.Sorted)}");
        }

        Executable = Toolchain.Build(program, "stage1");
        TestIr = RuntimeIr(release: false);
        ReleaseIr = RuntimeIr(release: true);
    }

    /// <summary>The folder of stage 1's source, whose files are one program (F10), relative to the repository's root.</summary>
    internal const string SourcePath = "compiler/kz";

    /// <summary>The files of stage 1's source by their whole paths, as its own command line takes them, which reads no folder: every one but <c>project.kz</c>, which holds no code.</summary>
    internal static IReadOnlyList<string> Files() => [.. new ProgramPath(Path.Combine(CorpusTests.Root, SourcePath), true).Files().Skip(1)];

    internal static SourceText Source() =>
        SourceText.FromFiles(SourcePath, Files().Select(f => $"{SourcePath}/{Path.GetFileName(f)}").Select(f =>
            SourceText.FromBytes(f, File.ReadAllBytes(Path.Combine(CorpusTests.Root, f)), out var invalid) ?? throw new InvalidOperationException($"{f}: {invalid}")).ToList());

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

/// <summary>
/// The gate of stage 1 (the owner, 2026-12-11, issue 763, Q1 to Q10): every corpus case goes through stage 1's <c>check</c> and through
/// this compiler's front end and checker. Where stage 1 reads a case, its verdict, an error's id and line or a program that builds, equals
/// this compiler's and the header's; every case of an error is held so, and then, in the order of their paths, as many cases of a run as
/// <see cref="Budget"/> lets stage 1 build and run, each in the build its header names held to its header's output, exit code and error
/// line, which <see cref="RunTests"/> holds this compiler's program to in the same suite, and in the other build held to this compiler's
/// program of that build, built from the same file, their output, exit code and error line equal (Q8, <see cref="BothBuilds"/>). The count
/// of the cases stage 1 reads has one floor, held on every system, which only rises; the constructs it does not read go to the test's log by
/// name, with their counts.
/// </summary>
public sealed class SelfHostTests(Stage1 stage1, ITestOutputHelper output) : IClassFixture<Stage1>
{
    /// <summary>
    /// Q1: the floor of the cases stage 1 reads, one held on every system, where <c>RunFloor</c> is <see cref="RunTests"/>' per system: the
    /// count measured in the image the <c>gates</c> job runs in, which the jobs <c>compiler-arm</c> and <c>compiler-windows</c> hold on
    /// 64-bit Arm and on Windows too, since every system checks the corpus out with LF line ends (<c>.gitattributes</c>, <c>eol=lf</c>) and
    /// stage 1's check of a case reads no machine (assumed) but for the intrinsics (<see cref="FloorHere"/>).
    /// </summary>
    private static readonly int Floor = 1825;

    /// <summary>
    /// R18: the floor on this machine, on 64-bit Arm three less, as the job <c>compiler-arm</c> counted: two cases test a class of Arm's and
    /// one calls an intrinsic of x86-64's baseline outside a test, to each of which both compilers say <c>not supported</c> there.
    /// </summary>
    private static readonly int FloorHere = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? Floor - 3 : Floor;

    /// <summary>
    /// Q3: the time the cases of a run get in both builds, in seconds, measured from the first one's build (assumed: its value). Every
    /// case of an error is held whatever the time; the first case of a run is built and run whatever the clock says, in the build its
    /// header names and in the other build, so that no branch of the run is ever left untried, and each further one starts only while
    /// the time is not spent (<see cref="BothBuilds"/>).
    /// </summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Section 2 (issue 763): the time the compare of <c>stage2 ir</c> with <c>stage1 ir</c> gets, in seconds, from the build of stage 2 to
    /// the last case, every case compared whatever the clock says, per system, as the floor of <see cref="RunTests"/> is: 75 on Linux,
    /// about four times its 18.5 s in the image the <c>gates</c> job runs in, which pull request 855's description gives, 360 on Windows,
    /// about four times the 89.7 s of run 49936539676 of <c>compiler-windows</c>, and on Arm Linux's 75, within which runs 49929021331 and
    /// 49936539670 of <c>compiler-arm</c> passed, with no time measured on Arm, since no run that passes prints it, at the cost that a
    /// compare near 75 s on Arm turns <c>compiler-arm</c> red, a job the ruleset does not require (HAZARD #30) (the owner, 2026-12-17,
    /// pull request 855, comment 7798503066, on comment 7791130982, "Per system L75/W360/A75 (Recommended)"). The compare runs while no
    /// other test does (<see cref="SelfHostTestsAlone"/>), as the 18.5 s were measured: beside the suite's other tests it took 77.8 s in run
    /// 51571971310 of <c>gates</c>, on a commit where it took 14.4 s alone in the same image (issue 933).
    /// </summary>
    internal static readonly TimeSpan CompareBudget = TimeSpan.FromSeconds(OperatingSystem.IsWindows() ? 360 : 75);

    /// <summary>How many paths one <c>stage1 check</c> gets, so that its command line stays short on every system.</summary>
    private const int Chunk = 100;

    private static readonly TimeSpan CheckLimit = TimeSpan.FromMinutes(2);

    private static readonly TimeSpan BuildLimit = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Section 2 (issue 763): the limit of <c>kurz test</c> on stage 1's own tests, which builds stage 1 with them and runs each in a process
    /// of its own, so that its time grows with every test block: it met 2 minutes in run 51806346536 of <c>compiler-windows</c>, beside the
    /// suite's other tests. The limit ends a hang and measures no speed.
    /// </summary>
    private static readonly TimeSpan OwnTestsLimit = TimeSpan.FromMinutes(10);

    private static string CorpusDirectory => Path.Combine(CorpusTests.Root, "corpus");

    /// <summary>Q2 (a): the form of a line for a construct a compiler does not read, stage 1's and this compiler's alike.</summary>
    internal const string NotSupportedForm = "^(?<file>[^:\n]+):(?<line>[1-9][0-9]*): not supported: (?<text>[^\n]+)$";

    /// <summary>The form of a line of an error of stage 1, this compiler's <c>file:line: id: message</c>.</summary>
    private const string ErrorForm = "^(?<file>[^:\n]+):(?<line>[1-9][0-9]*): (?<id>[a-z][a-z0-9-]*): (?<text>[^\n]+)$";

    /// <summary>What stage 1's <c>check</c> says of a case: an error's id and line, a construct it does not read, or neither.</summary>
    private sealed record Checked(string? Id, int Line, string? Construct);

    [Fact]
    public void Every_case_stage_1_reads_gets_the_verdict_of_this_compiler_and_of_its_header()
    {
        var cases = CorpusTests.CaseFiles();
        var headers = cases.ToDictionary(c => c, c => CorpusTests.ReadCase(c).Header, StringComparer.Ordinal);
        var asTests = cases.Where(c => headers[c].Tests).ToList(); // Y2: run as tests, which stage 1 does not build
        var failures = new List<string?>();
        var verdicts = Check(cases.Where(c => !headers[c].Tests).ToList(), failures);
        var handled = verdicts.Where(v => v.Value.Construct is null).Select(v => v.Key).Order(StringComparer.Ordinal).ToList();
        foreach (var relativePath in handled)
        {
            var own = Of(verdicts[relativePath]);
            failures.Add(Mismatch(relativePath, "this compiler", own, CSharpVerdict(relativePath)));
            failures.Add(Mismatch(relativePath, "the header", own, HeaderVerdict(headers[relativePath])));
        }

        // R11: neither compiler builds an `asm` in a `raw` block for 64-bit Arm, though both check it there; R12: each builds a `naked`
        // function there, and those of the corpus hold x86-64's instructions
        var arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
        var runs = handled.Where(c => verdicts[c].Id is null && headers[c].Expectation != Expectation.Error && !RunTests.NotRun(headers[c])
            && !(arm && File.ReadAllText(Path.Combine(CorpusDirectory, c)).Contains("asm(", StringComparison.Ordinal))).ToList();
        // Q8: a case that expects a stack-overflow keeps the build its header names alone, since a release build need not keep its recursion
        // as calls (reference/12-errors.md, the row of `stack-overflow`), and both compilers' programs of it can run to the limit of a run (assumed)
        var others = runs.Where(c => headers[c].ErrorId != "stack-overflow").ToList();
        bool Release(string c) => headers[c].Build == BuildKind.Release;
        var clock = Stopwatch.StartNew();
        var (ran, other) = BothBuilds(runs, others, Budget, () => clock.Elapsed,
            c =>
            {
                var own = Run(c, headers[c], Release(c));
                failures.Add(Mismatch(c, "the header", Cuts(own), RunVerdict(c, headers[c])));
                // O6, U40, U63: the lines under the error line of a thrown value, a bound of zero or less or a loop of waits, which no
                // header names, held whole to this compiler's program of the same build, for every such case, whether the other build of it
                // runs within the budget or not
                if (TextAt(own) >= 0)
                {
                    failures.Add(Mismatch($"{c}, the text under its error line", "this compiler", own, ThisCompilersRun(c, headers[c], Release(c))));
                }
            },
            c => failures.Add(Mismatch($"{c}, a {(Release(c) ? "test" : "release")} build", "this compiler", Run(c, headers[c], !Release(c)),
                ThisCompilersRun(c, headers[c], !Release(c)))));
        clock.Stop();

        var unread = verdicts.Values.Where(v => v.Construct is not null).GroupBy(v => v.Construct!, StringComparer.Ordinal)
            .Select(g => (Construct: g.Key, Count: g.Count())).OrderByDescending(g => g.Count).ThenBy(g => g.Construct, StringComparer.Ordinal).ToList();
        output.WriteLine($"{cases.Count} corpus cases, {asTests.Count} of them run as tests, which stage 1 does not read; stage 1 reads {handled.Count}, "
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

    [Fact]
    public void Stage_1_and_this_compiler_write_a_construct_they_do_not_read_in_one_form()
    {
        // Q2 (a): a case this compiler's checker says not supported to (CorpusTests.UnsupportedByConstruct), which stage 1 does not read either
        const string relativePath = "classes/static-reads-first-read.kz";
        var (header, tree, frontEnd) = CorpusTests.ReadCase(relativePath);
        Assert.False(frontEnd.HasErrors);
        var diagnostics = new DiagnosticBag();
        Checker.Check(tree, diagnostics, header.Grants, CorpusTests.StdChecker.Value);
        var theirs = diagnostics.Sorted.First(d => d.Kind == DiagnosticKind.NotSupported).At(relativePath);
        var (code, written, error) = Processes.Capture(stage1.Executable, ["check", "--runtime", stage1.TestIr, relativePath], CorpusDirectory, CheckLimit);
        Assert.Equal((1, ""), (code, written));
        var own = Assert.Single(Toolchain.Lines(error));
        foreach (var line in new[] { theirs, own })
        {
            var match = Regex.Match(line, NotSupportedForm);
            Assert.True(match.Success, $"`{line}` is not in the form `file:line: not supported: text`");
            Assert.Equal(relativePath, match.Groups["file"].Value);
        }
    }

    /// <summary>
    /// R1: a program stage 1 builds lets go of every block it made, once, as this compiler's program does: under the fenced allocator
    /// (<see cref="ListTests.Fenced"/>), which makes a freed block inaccessible, a block let go of while a value still holds it ends the
    /// run at the first read or free that reaches it; behind the count of <see cref="ListTests.Bytes"/>, whose system refuses what was taken
    /// and not given back past 64 mebibytes, a string of 64 KiB or more that a round makes and nobody lets go of ends it with
    /// allocation-failed within its rounds, as such a block takes 128 KiB or more of the system's memory (<c>std.Allocate</c>); the part
    /// of three bytes <c>Shown</c> prints in 6 rounds is too small for the count to see. The program
    /// makes strings and drops them in loops, assigns over them, holds them in a field of a data value and in a case of a union, copies
    /// a data value that holds one by <c>with</c>, which counts the field it keeps and takes over the value it puts in (D5), returns
    /// them, binds them in an arm, leaves a loop that holds one by `break`, and orders one it borrowed while an arm of a postfix `else`
    /// that assigns nothing runs (<c>Ordered</c>, beside stage 1's refusal of an assignment there); this compiler's program of it prints
    /// the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_string_it_made_once()
    {
        List<string> printed = ["exit 0", "out: zzz", "out: zzz", "out: zzz", "out: zzz", "out: zzz", "out: zzz", "out: arm", "out: new1", "out: true", "out: 1200"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(Strings, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("strings.kz", Strings), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-strings"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/>.</summary>
    private const string Strings = """
        data Box(string Text, int N)

        data Cat(string Name)

        data Dog(string Name)

        union Pet(Cat, Dog)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        string Named(Pet pet) => match pet {
            Cat c => c.Name
            Dog d => "{d.Name}!"
        }

        void Shown(string text, int at) {
            if at % 100 == 0 {
                print(text.Substring(0, 3))
            }
        }

        data Oops(int Code)

        string | Oops Pick(int n) {
            if n > 0 {
                return Oops(n)
            }

            return "{n}pick"
        }

        string Same(string x) => x

        bool Ordered(int n) {
            mut s = "old{n}"
            less = s < Pick(n) else {
                Oops => {
                    print("arm")
                    Same("zzz")
                }
            }

            s = "new{n}"
            print(s)
            return less
        }

        mut round = 0
        mut kept = 0
        while round < 600 {
            s = Grown("x", 17)
            mut b = Box(s, round)
            b.Text = "{b.Text}y"
            c = b with { N = round + 1 }
            d = c with { Text = "{c.Text}w" }
            if d.Text != c.Text && c.Text == b.Text && c.N == round + 1 {
                kept = kept + 1
            }

            mut Pet pet = Cat(b.Text)
            if Named(pet) == b.Text {
                kept = kept + 1
            }

            pet = Dog(Grown("z", 16))
            Shown(Named(pet).Substring(0, 65536), round)

            t = Grown("w", 17)
            while true {
                u = "{t}u"
                if u != t {
                    break
                }
            }

            round = round + 1
        }

        print(Ordered(1))
        print(kept)

        """;

    /// <summary>
    /// M3, M9, R1: a program stage 1 builds lets go of every list it made, and of every string its lists held, once, under the fenced
    /// allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/> holds it for strings.
    /// The program makes lists and drops them in a loop, grows one in a function and returns it, holds one in a field of a data value and
    /// in a case of a union, copies one and changes the copy by an item's write, by <c>Add</c>, by <c>Insert</c>, by <c>RemoveAt</c> and by
    /// <c>Clear</c>, holds strings in a list, walks a list a loop changes and one whose variable takes another list in the loop,
    /// makes the bytes of a string and a string of them, and holds a <c>List&lt;string&gt;?</c>, the address alone (N1), in a field that
    /// takes another, null in every third, and in a variable known not null, and keeps a list read by <c>?.</c> past the end of the
    /// value it was read from and reads its string by <c>?[</c>, each held by a count of its own (N5, R1); and it walks a list a field of an
    /// instance holds by <c>Contains</c> and <c>IndexOf</c>, the field read through a variable and named alone in a method, while their
    /// argument, a method of the instance, gives the field another list, which the count of the field's read keeps
    /// (<c>InstanceField</c>); this
    /// compiler's program of it prints the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_list_it_made_once()
    {
        List<string> printed = ["exit 0", "out: [1, 2, 1, 2]", "out: dddd", "out: [aa]", "out: [1, 2, 1, 2]", "out: dddd", "out: [aa]",
            "out: [1, 2, 1, 2]", "out: dddd", "out: [aa]", "out: 9002100", "out: 5500", "out: true", "out: 1", "out: true", "out: [z]"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(Lists, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("lists.kz", Lists), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-lists"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_list_it_made_once"/>.</summary>
    private const string Lists = """
        data Box(List<int> Items, int N)

        union Held(int, List<string>)

        List<int> Filled(int n) {
            mut xs = List<int>()
            for i in 0..<n {
                xs.Add(i)
            }

            return xs
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(Held h) => match h {
            int n => n
            List<string> l => l.Count
        }

        data Bag(List<string>? Items, int N)

        List<string>? Maybe(int n) {
            if n % 3 == 0 {
                return null
            }

            return [Grown("g", 19)]
        }

        class Pouch(mut List<string> Xs) {
            pub string Drop() {
                Xs = ["z"]
                return "b"
            }

            pub bool Has() {
                return Xs.Contains(Drop())
            }
        }

        mut round = 0
        mut sum = 0
        mut kept = 0
        while round < 300 {
            xs = Filled(60000)
            mut b = Box(xs, round)
            mut ys = b.Items
            ys[0] = 7
            ys.Add(round)
            b.Items = ys[1..<30000]
            sum = sum + xs[0] + ys[0] + b.Items.Count + b.Items[0]
            mut ss = [Grown("a", 18), Grown("b", 18)]
            pair = ss
            ss.Insert(1, Grown("c", 18))
            trio = ss
            first = ss.RemoveAt(0)
            Held h = ss
            ts = ss
            mut us = ts
            us[1] = first
            tail = ts[1..<2]
            ss.Clear()
            ss.Add("{first.Substring(0, 2)}")
            for t in ts {
                if t.StartsWith("c") {
                    kept = kept + 1
                }
            }

            if ts[0].StartsWith("c") {
                kept = kept + 1
            }

            mut vs = [Grown("e", 18), first]
            vs.Clear()
            vs.Add("v")
            kept = kept + Size(h) + ss.Count + us.Count + tail.Count + vs.Count + pair.Count + trio.Count
            mut zs = [1, 2]
            for z in zs {
                zs.Add(z)
            }

            mut ws = [Grown("w", 18), Grown("x", 18)]
            for w in ws {
                ws = [w]
            }

            kept = kept + ws.Count
            mut bag = Bag(Maybe(round), round)
            kept = kept + (bag.Items ?? ["n", "o"]).Count
            bag.Items = Maybe(round + 1)
            held = bag.Items
            if held != null {
                kept = kept + held.Count
            }

            mut Bag? sack = Bag(Maybe(round + 2), round)
            got = sack?.Items
            sack = null
            lead = got?[0]
            if got != null {
                kept = kept + got.Count
            }

            kept = kept + (lead?.Bytes.Count ?? 0) / 524288

            bytes = Grown("d", 18).Bytes
            text = string.FromUtf8Lossy(bytes[0..<4])
            if round % 100 == 0 {
                print(zs)
                print(text)
                print(ss)
            }

            round = round + 1
        }

        print(sum)
        print(kept)
        one = Pouch(["a", "b"])
        print(one.Xs.Contains(one.Drop()))
        two = Pouch(["a", "b"])
        print(two.Xs.IndexOf(two.Drop()))
        three = Pouch(["a", "b"])
        print(three.Has())
        print(three.Xs)

        """;

    /// <summary>
    /// D10, M3, M4, R1: a program stage 1 builds lets go of every block of a `data` type that holds a value of its own type, of every list
    /// and of every string they held, once, under the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/> holds it for strings; the chains of links and of strings
    /// below are what passes the count where a leak keeps them, and a leak of another block of a round alone may stay under it. The
    /// program makes a chain and drops it in a loop, holds a tree in a field and in a case of a union, changes a copy through a path of
    /// fields after the copy, holds blocks in a list and writes an item of a copy of it, holds itself through a list and through another
    /// type, prints a chain of a type whose only counted field holds itself, walks a chain of a type that holds itself as a <c>T?</c>, the
    /// address alone (N1), through a variable known not null, keeps a string read by <c>?.</c> from a block past the block's end, which
    /// its own count holds (N5, R1), and
    /// makes chains of 100,000 links one after another, each let go of with no deeper stack than one link's: twelve behind the count, whose
    /// blocks pass it where they are kept, and one under the fence, which reads the frees of one chain as of twelve, where twelve took 10 of
    /// the 30 s of a run alone and met that limit on a loaded runner (issue 851); then 64 chains of 250 pairs of links of two types in turn,
    /// a link of one of them holding a string of 8 KiB, which pass the count where a release works the lists off for one round alone; this
    /// compiler's program of it prints the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_block_it_made_once()
    {
        List<string> Printed(int chains) => ["exit 0", "out: Tally { N = 2, Prev = Tally { N = 1, Prev = Tally { N = 0, Prev = End } } }", "out: 2",
            "out: n", "out: 3", "out: 1", "out: Tally { N = 202, Prev = Tally { N = 201, Prev = Tally { N = 200, Prev = End } } }",
            "out: 2", "out: n", "out: 3", "out: 1", "out: Tally { N = 402, Prev = Tally { N = 401, Prev = Tally { N = 400, Prev = End } } }",
            "out: 2", "out: n", "out: 3", "out: 1", $"out: {chains * 100000}", "out: 9000", "out: 16000"];
        foreach (var (name, runtime, chains) in new[] { ("fenced", ListTests.Fenced, 1), ("counted", ListTests.Bytes(), 12) })
        {
            Assert.Equal(Printed(chains), BuiltByStage1(Recursive(chains), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("recursive.kz", Recursive(12)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(Printed(12), Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-recursive"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_block_it_made_once"/>, with its number of chains.</summary>
    private static string Recursive(int chains) => $$"""
        data End

        data Node(string Text, int N, Node | End Rest)

        data Leaf(int Value, string Name)

        data Pair(Tree Left, Tree Right)

        union Tree(Leaf, Pair)

        union Kept(int, Node)

        data Holder(Node First, Tree Shape)

        data Kids(string Name, List<Kids> Items)

        data Outer(int N, Inner | End Rest)

        data Inner(string Tag, Outer Back)

        data Tally(int N, Tally | End Prev)

        data Cell(string Text, Cell? Next)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Sum(Tree t) => match t {
            Leaf l => l.Value
            Pair p => Sum(p.Left) + Sum(p.Right)
        }

        int Length(Node | End chain) {
            mut n = 0
            mut cur = chain
            mut going = true
            while going {
                match cur {
                    Node x => {
                        n = n + 1
                        cur = x.Rest
                    }
                    End => going = false
                }
            }

            return n
        }

        int Depth(Cell? c) {
            mut n = 0
            mut cur = c
            while cur != null {
                n = n + 1
                cur = cur.Next
            }

            return n
        }

        mut round = 0
        mut kept = 0
        while round < 600 {
            mut Node | End chain = End
            for i in 0..<4 {
                chain = Node(Grown("x", 15), i, chain)
            }

            kept = kept + Length(chain)
            Tree t = Pair(Leaf(round, Grown("l", 17)), Pair(Leaf(1, "a"), Leaf(2, "b")))
            first = Node(Grown("y", 17), round, chain)
            h = Holder(first, t)
            kept = kept + Sum(h.Shape) - round
            mut c = h
            c.First.N = -1
            c.First.Text = "c"
            if h.First.N == round && c.First.N == -1 {
                kept = kept + 1
            }

            Kept held = first
            match held {
                Node n => {
                    if n.Rest == chain {
                        kept = kept + 1
                    }
                }
                int => kept = kept - 100
            }

            mut xs = [h.First, Node(Grown("a", 17), 1, End)]
            ys = xs
            xs[0] = Node("b", 2, xs[1])
            if xs != ys {
                kept = kept + 1
            }

            k = Kids(Grown("k", 17), [Kids("m", List<Kids>()), Kids("n", [Kids(Grown("o", 17), List<Kids>())])])
            mut o = Outer(1, Inner(Grown("j", 17), Outer(0, End)))
            o = Outer(2, Inner(Grown("i", 17), o))
            mut Tally | End tally = End
            for i in 0..<3 {
                tally = Tally(i + round, tally)
            }

            mut Cell? cells = null
            for i in 0..<4 {
                cells = Cell(Grown("c", 15), cells)
            }

            kept = kept + Depth(cells)
            mut Cell? ring = Cell(Grown("r", 15), null)
            next = ring?.Text
            ring = null
            kept = kept + (next?.Bytes.Count ?? 0) / 32768
            if round % 200 == 0 {
                print(tally)
                print(xs[0].N)
                print(k.Items[1].Name)
                print(Sum(t) - round)
                match o.Rest {
                    Inner i => print(i.Back.N)
                    End => print("end")
                }
            }

            round = round + 1
        }

        mut long links = 0
        for chains in 0..<{{chains}} {
            mut Node | End deep = End
            for i in 0..<100000 {
                deep = Node("d", i, deep)
            }

            links = links + Length(deep)
        }

        big = Grown("t", 13)
        mut long pairs = 0
        for rings in 0..<64 {
            mut ring = Outer(0, End)
            for i in 1..<250 {
                ring = Outer(i, Inner("{big}{i}", ring))
            }

            pairs = pairs + ring.N + 1
        }

        print(links)
        print(kept)
        print(pairs)

        """;

    /// <summary>
    /// K1, K2, K7, R1: a program stage 1 builds lets go of every instance of a class, of every list and of every string they held, once,
    /// under the fenced allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_block_it_made_once"/>
    /// holds it for the blocks of a `data` type, every instance of a round holding a string of 256 KiB, the one held in a <c>T?</c> one
    /// of 512 KiB, whose loss over the rounds alone passes the count. The program makes instances and copies their references, changes them through a method, a function and a loop's
    /// variable over a list of them, replaces a `mut` field's string and instance, holds an instance in a field of a `data` value and in a
    /// list whose item it writes, compares instances by identity, prints them through their classes' `Text()`, holds one in a <c>T?</c>,
    /// the address alone (N1), null in every second round, and calls its method where it is known not null and after <c>?.</c>, whose
    /// argument makes a string only where the instance is not null, and whose argument's call, which would print, is not made on a
    /// round whose instance is null (N5), calls a member of a <c>mut</c> field's string after <c>?.</c> with an
    /// argument that sets the field to null, the string held with a count of its own while the call reads it (N5, R1), and makes chains of
    /// 100,000 instances one after another, each let go of with no deeper stack than one instance's: twelve behind the count and one under
    /// the fence, as <see cref="A_program_stage_1_builds_lets_go_of_every_block_it_made_once"/> makes its chains (issue 851), where twelve
    /// met the 30 s of a run under the fence in the <c>gates</c> job (run 49849236355); this compiler's program of it prints the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_instance_it_made_once()
    {
        List<string> Printed(int chains) => ["exit 0", "out: 262144: 13 after 4", "out: 262144: 2 after 2 262144", "out: 262144: 13 after 4", "out: 262144: 2 after 2 262144", "out: 262144: 13 after 4", "out: 262144: 2 after 2 262144", $"out: {chains * 100000}", "out: 6600"];
        foreach (var (name, runtime, chains) in new[] { ("fenced", ListTests.Fenced, 1), ("counted", ListTests.Bytes(), 12) })
        {
            Assert.Equal(Printed(chains), BuiltByStage1(Instances(chains), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("instances.kz", Instances(12)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(Printed(12), Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-instances"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_instance_it_made_once"/>, with its number of chains.</summary>
    private static string Instances(int chains) => $$"""
        data End

        class Account(string Owner, mut int Balance, mut List<string> Notes) {
            pub void Deposit(int amount, string note) {
                Balance = Balance + amount
                Notes.Add(note)
            }

            pub string Text() => "{Owner.Bytes.Count}: {Balance} after {Notes.Count}"
        }

        class Link(int N, string Tag, Link | End Rest)

        class Box(mut string Name, mut Account Held)

        class Note(mut string? Text) {
            pub string Drop() {
                Text = null
                return "c"
            }
        }

        data Shelf(Box Item, int Place)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        Account Opened(string owner) => Account(owner, 0, List<string>())

        int Ran(int r) {
            if r % 2 == 1 {
                print("an argument ran on null")
            }

            return 0
        }

        void Pay(Account a, int n) {
            a.Deposit(n, Grown("p", 18))
        }

        int Length(Link | End chain) {
            mut n = 0
            mut cur = chain
            mut going = true
            while going {
                match cur {
                    Link x => {
                        n = n + 1
                        cur = x.Rest
                    }
                    End => going = false
                }
            }

            return n
        }

        mut round = 0
        mut kept = 0
        while round < 300 {
            a = Opened(Grown("o", 18))
            b = a
            a.Deposit(5, Grown("d", 18))
            Pay(b, 7)
            box = Box(Grown("n", 18), a)
            box.Name = Grown("m", 18)
            box.Held = Opened(Grown("x", 18))
            box.Held.Deposit(1, "y")
            shelf = Shelf(box, round)
            mut accounts = [a, Opened("z"), box.Held]
            for acc in accounts {
                acc.Deposit(1, Grown("l", 18))
            }

            accounts[1] = a
            a.Notes.Add(Grown("q", 18))
            kept = kept + a.Balance + accounts[1].Notes.Count + shelf.Item.Held.Balance
            if a == b && a != box.Held && Link(1, "a", End) == Link(1, "a", End) {
                kept = kept + 1
            }

            mut Account? spare = null
            if round % 2 == 0 {
                spare = Opened(Grown("s", 19))
            }

            spare?.Deposit(1, Grown("c", 18))
            spare?.Deposit(Ran(round), "r")
            if spare != null {
                spare.Deposit(1, "s")
                kept = kept + spare.Balance
            }

            note = Note(Grown("c", 18))
            if note.Text?.Contains(note.Drop()) ?? false {
                kept = kept + 1
            }

            if round % 100 == 0 {
                print(a)
                print("{shelf.Item.Held} {box.Name.Bytes.Count}")
            }

            round = round + 1
        }

        mut long links = 0
        for chains in 0..<{{chains}} {
            mut Link | End deep = End
            for i in 0..<100000 {
                deep = Link(i, "t", deep)
            }

            links = links + Length(deep)
        }

        print(links)
        print(kept)

        """;

    /// <summary>
    /// R3, R4, R1: a program stage 1 builds lets go of every instance of a class a <c>weak</c> reference names, of its fields with its last
    /// strong count and of its block with its last <c>weak</c> one, each once, under the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_instance_it_made_once"/> holds it for the instances, every <c>Owner</c> and
    /// <c>Parent</c> of a round and the first <c>Kid</c> holding a string of 256 KiB, whose loss over the rounds alone passes the count. The program reads a <c>weak</c> field as an argument
    /// beside a call that lets go of its target's last strong count, passes a field of a narrowed <c>weak</c> field and of a narrowed
    /// <c>weak</c> variable beside such a call, assigns a <c>weak</c> variable over another, over itself and by a call whose instance ended,
    /// writes over, adds to and removes from a list of them, a copy of which stands beside it, walks it while the walk's body lets go of the
    /// target of an item, writes over and removes entries of a map whose values hold one, copies a <c>data</c> value that holds one by
    /// <c>with</c>, and makes parents whose children name them; and it makes three instances of 80 bytes in each pass
    /// of a loop, a million passes behind the count and a thousand under the fence, the blocks of two of which stand after their last strong
    /// count for a variable or a list, and are let go of with it, the loss of the blocks alone passing the count; this
    /// compiler's program of it prints the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_weak_reference_and_every_instance_it_named_once()
    {
        List<string> Printed(int blocks) => ["exit 0", "out: 0", "out: 262144", "out: 100", "out: 262144", "out: 200", "out: 262144", $"out: {blocks}", "out: 8100"];
        foreach (var (name, runtime, blocks) in new[] { ("fenced", ListTests.Fenced, 1000), ("counted", ListTests.Bytes(), 1000000) })
        {
            Assert.Equal(Printed(blocks), BuiltByStage1(WeakReferences(blocks), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("weak.kz", WeakReferences(1000000)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(Printed(1000000), Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-weak"))));
    }

    /// <summary>
    /// The program of <see cref="A_program_stage_1_builds_lets_go_of_every_weak_reference_and_every_instance_it_named_once"/>, with its
    /// number of passes, each of which makes three instances of 80 bytes.
    /// </summary>
    private static string WeakReferences(int blocks) => $$"""
        class Owner(string Name, mut int N)

        class Hold(mut Owner? Held, mut weak Owner? Seen) {
            pub int Drop() {
                Held = null
                return 1
            }
        }

        class Kid(string Tag, weak Parent? Up)

        class Parent(string Tag, mut List<Kid> Kids)

        class Wide(long A, long B, long C, long D, long E, long F, long G, long H)

        data Tie(weak Owner? To, int K)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(Owner? o, int n) => (o?.Name.Bytes.Count ?? 0) / 262144 + n

        int Text(string s, int n) => s.Bytes.Count / 262144 + n

        weak Owner? Same(weak Owner? w) => w

        weak Owner? Dead() {
            o = Owner(Grown("e", 18), 0)
            return Same(o)
        }

        mut round = 0
        mut kept = 0
        while round < 300 {
            a = Owner(Grown("a", 18), round)
            b = Owner(Grown("b", 18), 1)
            h = Hold(Owner(Grown("h", 18), 2), null)
            h.Seen = h.Held
            kept = kept + Size(h.Seen, h.Drop())
            if h.Seen == null {
                kept = kept + 1
            }

            h.Held = Owner(Grown("i", 18), 3)
            h.Seen = h.Held
            if h.Seen != null {
                kept = kept + Text(h.Seen.Name, h.Drop())
            }

            mut last = Hold(Owner(Grown("l", 18), 4), null)
            weak Owner? seen = last.Held
            if seen != null {
                kept = kept + Text(seen.Name, last.Drop())
            }

            mut weak Owner? w = a
            w = b
            w = w
            w = Dead()
            if w == null {
                kept = kept + 1
            }

            w = a
            mut List<weak Owner?> xs = [a, Owner(Grown("t", 18), 5), b, w]
            ys = xs
            xs[0] = b
            xs[1] = null
            xs.RemoveAt(2)
            xs.Add(Dead())
            last.Held = Owner(Grown("m", 18), 6)
            xs.Add(last.Held)
            for x in xs {
                gone = last.Drop()
                kept = kept + Size(x, gone)
            }

            kept = kept + ys.Count
            mut ties = Map<int, Tie>()
            ties[1] = Tie(a, 1)
            ties[1] = Tie(Owner(Grown("u", 18), 7), 2)
            ties[2] = Tie(b, 3)
            was = ties
            ties.Remove(2)
            kept = kept + Size(was[2]?.To, was.Count)
            mut tie = Tie(a, 1)
            tie.To = b
            tie = tie with { K = 2 }
            kept = kept + Size(tie.To, tie.K)
            p = Parent(Grown("p", 18), List<Kid>())
            p.Kids.Add(Kid(Grown("k", 18), p))
            p.Kids.Add(Kid("k", p))
            kept = kept + (p.Kids[0].Up?.Kids.Count ?? 0)
            if round % 100 == 0 {
                print(a.N)
                print(p.Kids[1].Up?.Tag.Bytes.Count ?? -1)
            }

            round = round + 1
        }

        mut long wides = 0
        for i in 0..<{{blocks}} {
            n = long(i)
            wide = Wide(n, n, n, n, n, n, n, n)
            mut weak Wide? one = wide
            List<weak Wide?> both = [one, Wide(n, n, n, n, n, n, n, 1)]
            one = Wide(1, n, n, n, n, n, n, 2)
            wides = wides + (one?.A ?? 0) + (both[0]?.H ?? 0) - n + (both[1]?.H ?? 1)
        }

        print(wides)
        print(kept)

        """;

    /// <summary>
    /// R3, R1: a program stage 1 builds lets go once of every <c>weak</c> reference a call gives and of every one a loop left held, under
    /// the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_weak_reference_and_every_instance_it_named_once"/> holds it for the places that
    /// hold one: a method and a function that give one, called after <c>?.</c>, as a statement, into a variable, as an argument, before
    /// <c>??</c> and under <c>match</c>, of an instance the call alone holds and of one that ended in it; a walk over a list of them that
    /// a <c>return</c>, a <c>continue</c> and a <c>break</c> leave; an instance whose field names itself; and a field whose initial value
    /// is an instance nothing else holds; this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_weak_reference_a_call_gives_once()
    {
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(["exit 0", "out: 2700"], BuiltByStage1(WeakResults, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("weak-results.kz", WeakResults), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 2700"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-weak-results"))));
    }

    private const string WeakResults = """
        class Node(string Name) {
            pub weak Node? Me() => this
        }

        class Ring(mut weak Ring? Self, string Name)

        class Box {
            pub mut weak Node? W = Node(Grown("b", 18))
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(Node? n) => (n?.Name.Bytes.Count ?? 0) / 262144

        weak Node? Make() => Node(Grown("m", 18))

        int First(List<weak Node?> items) {
            for x in items {
                if x != null {
                    return Size(x)
                }
            }

            return 0
        }

        mut round = 0
        mut kept = 0
        while round < 300 {
            o = Node(Grown("o", 18))
            Node? p = o
            p?.Me()
            k = p?.Me()
            kept = kept + Size(k)
            kept = kept + Size(p?.Me())
            kept = kept + Size(Node(Grown("n", 18)).Me())
            Make()
            q = Make() ?? o
            kept = kept + Size(q)
            match Make() {
                Node n => kept = kept + 100
                null => kept = kept + 1
            }

            List<weak Node?> held = [null, o, o]
            kept = kept + First(held)
            for x in held {
                if x == null {
                    continue
                }

                kept = kept + Size(x)
                break
            }

            l = Ring(null, Grown("r", 18))
            l.Self = l
            l.Self = l
            if l.Self != null {
                kept = kept + 1
            }

            if Box().W == null {
                kept = kept + 1
            }

            round = round + 1
        }

        print(kept)

        """;

    /// <summary>
    /// K6, K7, R1: a program stage 1 builds lets go once of every instance of a class that derives from another, and of every string its fields and
    /// its base's hold, under the fenced allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_instance_it_made_once"/>
    /// holds it for the other classes: one held as its base by a variable, assigned over, by an item, a field, a case, a map's value and a value
    /// that may be <c>null</c>, made by the base's constructor in each of its forms, whose <c>virtual</c> methods give new strings, and two
    /// compared as their base; thirty rounds under the fence and three hundred behind the count, and this compiler's program of it prints
    /// the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_instance_of_a_derived_class_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 585), ("counted", ListTests.Bytes(), 300, 5850) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Heirs(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("heirs.kz", Heirs(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 5850"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-heirs"))));
    }

    private static string Heirs(int rounds) => $$"""
        class Animal(mut string Name) {
            pub virtual string Sound() => Grown("s", 18)
            pub int Loud() => Size(Sound()) + Size(Name)
        }

        class Dog(string Bark) : Animal {
            pub override string Sound() => "{Bark}{Name}"
            pub string Text() => Bark
        }

        class Shape(string Id)
        class Square(string Side) : Shape

        class Pup(mut Shape? Toy) : Dog

        class Named(string Title, List<string> Tags) : Animal("{Title}{Title}") {
            pub override string Sound() => Tags[0]
        }

        class Cat : Animal {
            pub List<string> Toys() => [Name, Name]
            pub Cat(string seed) : base(Grown(seed, 18)) {
                Name = "{Name}{seed}"
            }
        }

        data Pen(Animal First, Animal? Second)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        Animal Pick(int n) {
            if n % 2 == 0 {
                return Dog(Grown("d", 18), Grown("b", 18))
            }

            return Cat("c")
        }

        Animal? Maybe(int n) {
            if n % 3 == 0 {
                return null
            }

            return Pick(n)
        }

        Animal | string Either(int n) {
            if n % 2 == 0 {
                return Grown("e", 18)
            }

            return Pick(n)
        }

        bool Same(Shape a, Shape b) => a == b

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            mut Animal a = Pick(round)
            kept = kept + a.Loud()
            a = Pup(Grown("p", 18), Grown("q", 18), Square(Grown("t", 18), a.Name))
            kept = kept + a.Loud()
            a.Name = Grown("n", 18)
            mut all = [a, Pick(round + 1)]
            all.Add(Dog(Grown("x", 18), Grown("y", 18)))
            all.RemoveAt(0)
            for x in all {
                kept = kept + x.Loud()
            }

            p = Pen(a, Maybe(round))
            q = p with { Second = Pick(round) }
            kept = kept + Size(q.Second?.Name ?? "") + Size(p.Second?.Sound() ?? "")
            match Either(round) {
                Animal b => kept = kept + b.Loud()
                string s => kept = kept + Size(s)
            }

            mut byName = Map<string, Animal>()
            byName["a"] = a
            byName["a"] = Pick(round)
            byName["b"] = Named(Grown("z", 17), [Grown("w", 18), "v"])
            kept = kept + (byName["b"]?.Loud() ?? 0)
            byName.Remove("b")
            kept = kept + Size(byName["a"]?.Name ?? "")
            pup = Pup(Grown("p", 18), "", null)
            pup.Toy = Square(Grown("t", 18), "u")
            pup.Toy = Shape(Grown("t", 18))
            pup.Toy = null
            kept = kept + Size("{pup}{pup.Name}")
            if Same(Square(Grown("i", 18), "1"), Square(Grown("i", 18), "1")) {
                kept = kept + 1
            }

            if Same(Square(Grown("i", 18), "1"), Shape(Grown("i", 18))) {
                kept = kept + 1000000
            }

            round = round + 1
        }

        print(kept)
        """;

    /// <summary>
    /// S17, M3, R1: a program stage 1 builds lets go once of every command it made and of every string they hold, under the fenced allocator and
    /// behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_list_it_made_once"/> holds it for lists: one made by a chain, one
    /// two members are called on while its variable keeps it, one a chain assigns to its own variable, whose argument puts another string in a
    /// variable an earlier member read, one a copy holds beside, one read from a field that an argument of its member assigns, one in a field of a
    /// <c>data</c> value, in a value that may be <c>null</c> and in the items of a list. None of them is run; thirty rounds under the fence and
    /// three hundred behind the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_command_it_made_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 915), ("counted", ListTests.Bytes(), 300, 9150) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Commands(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("commands.kz", Commands(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 9150"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-commands"))));
    }

    private static string Commands(int rounds) => $$"""
        class Job(mut Command Run, int Id)

        data Plan(Command Run, string Name)

        string Grown(string seed) => "{seed}{seed}{seed}{seed}"

        Command With(Command c, string x) => c.Arg(x).Env("NAME", Grown(x))

        string Taken(mut string s) {
            text = s
            s = Grown(text)
            return text
        }

        string Swapped(Job j, string x) {
            j.Run = Command.New(Grown(x))
            return x
        }

        int Round(int n) {
            mut kept = 0
            base = Command.New(Grown("cc{n}")).Arg("-c")
            one = base.Arg(Grown("one{n}"))
            two = base.Args([Grown("two{n}"), "x"]).Dir("d{n}")
            mut chain = With(base, "three{n}")
            mut s = "four{n}"
            chain = chain.Arg(s).Arg(Taken(mut s)).Arg(s).EnvRemove("M{n}").EnvClear()
            copied = chain
            chain = chain.Input(Grown("five{n}")).Timeout(2s)
            job = Job(two, n)
            after = job.Run.Arg(Swapped(job, "six{n}"))
            job.Run = job.Run.Arg("seven{n}")
            plan = Plan(copied, "p{n}")
            other = plan with { Run = plan.Run.Arg(Grown("eight{n}")) }
            mut Command? maybe = null
            if n % 2 == 0 {
                maybe = one.Input("nine{n}".Bytes)
            }

            if maybe != null {
                maybe = maybe.Stdout(Stdio.Null)
                kept = kept + 1
            }

            mut cs = [base, one, after, chain]
            cs.Add(other.Run.Stderr(Stdio.Piped))
            cs[0] = cs[1].Arg("ten{n}")
            for c in cs {
                last = c.Arg("e{n}")
                ds = [last, last]
                kept = kept + ds.Count
            }

            return kept + s.Bytes.Count
        }

        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(round % 10)
            round = round + 1
        }

        print(total)
        """;

    /// <summary>
    /// U12, section 6, R1: a program stage 1 builds lets go once of every value a <c>move</c> gave away, under the fenced allocator and behind
    /// the count: an instance, a string and a list given to a parameter written <c>move</c>, moved on one path of a function and used on the
    /// others, moved on by the parameter's function, given to an actor's message, moved out of an arm's name and of a variable that may be
    /// <c>null</c>, and moved in a loop's round with and without a new value after it. Thirty rounds under the fence and three hundred behind
    /// the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_value_it_moved_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("moves-fenced", ListTests.Fenced, 30, 2471), ("moves-counted", ListTests.Bytes(), 300, 24746) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Moves(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("moves.kz", Moves(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 24746"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-moves"))));
    }

    private static string Moves(int rounds) => $$"""
        class Node(string Name, mut int Count, mut List<string> Parts)

        string Grown(string seed) => "{seed}{seed}{seed}{seed}"

        Node Made(int id) => Node(Grown("n{id}"), id, ["p{id}", Grown("q{id}")])

        int Eat(move Node it) {
            it.Parts.Add(Grown("eaten"))
            return it.Count + it.Parts.Count
        }

        int Pass(move Node on) => Eat(move on)

        int Size(move string s) => s.Bytes.Count

        int Items(move List<string> xs) => xs.Count

        int | Node Found(int id) {
            if id % 3 == 0 {
                return id
            }

            return Made(id)
        }

        actor Pool(string name) {
            mut List<Node> held = List<Node>()

            pub int Add(Node got) {
                held.Add(got)
                if held.Count > 4 {
                    held = List<Node>()
                }

                return held.Count + name.Bytes.Count
            }

            pub int Swap(move List<Node> all) {
                held = all
                return held.Count
            }
        }

        int Way(int id) {
            node = Made(id)
            text = Grown("t{id}")
            if id % 2 == 0 {
                return Pass(move node) + Size(move text)
            }

            if id % 5 == 0 {
                return Eat(move node) + text.Bytes.Count
            }

            return node.Count + Size(move text)
        }

        int Round(Pool pool, int id) {
            mut sum = Way(id)
            mut one = Made(id)
            sum = sum + pool.Add(move one)
            one = Made(id + 1)
            sum = sum + pool.Add(copy one)
            sum = sum + Eat(copy one) + one.Parts.Count
            if id % 2 == 1 {
                sum = sum + Eat(move one)
                one = Made(id + 2)
            }

            many = [Made(id), one]
            sum = sum + pool.Swap(move many)
            parts = [Grown("a{id}"), "b"]
            same = parts
            sum = sum + Items(move parts) + same.Count
            match Found(id) {
                Node n => sum = sum + Eat(move n)
                int n => sum = sum + n
            }

            got = Found(id + 1) else {
                Node n => Pass(move n)
            }

            mut Node? late = null
            if id > 2 {
                late = Made(id)
            }

            if late != null {
                sum = sum + Eat(move late)
            }

            for k in 0..<3 {
                mut each = Made(k)
                if k == 1 {
                    sum = sum + Pass(move each)
                    continue
                }

                sum = sum + Eat(move each)
                each = Made(k)
            }

            return sum + got
        }

        keeper = spawn Pool(Grown("w"))
        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(keeper, round % 10)
            round = round + 1
        }

        print(total)
        """;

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
        foreach (var (name, runtime, rounds, kept) in new[] { ("attempts-fenced", ListTests.Fenced, 30, 3606), ("attempts-counted", ListTests.Bytes(), 300, 36060) })
        {
            Held(BuiltByStage1(Attempts(rounds), name, runtime, Std), kept);
        }

        var compilation = Builder.Compile(SourceText.FromString("attempts.kz", Attempts(300)), [], ListTests.Bytes(), testBuild: true);
        Held(Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-attempts"))), 36060);

        static void Held(List<string> ran, int kept)
        {
            var fell = new Regex(@"^err: \S+ Error attempt\{chain=[0-9a-f]+\}: Kurz\.Actor: attempt#\d+ crashed: ", RegexOptions.CultureInvariant);
            Assert.Equal(["exit 0", $"out: {kept}"], ran.Where(l => !fell.IsMatch(l)));
            Assert.True(ran.Count > 2, "no block of an `attempt` crashed");
        }
    }

    private static string Attempts(int rounds) => $$"""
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

    /// <summary>
    /// J16, U12, Z1 to Z14: a program stage 1 builds reads and writes no block after it is freed and none twice, under the fenced allocator,
    /// and lets go of what the statements of its <c>parallel</c> blocks, the bodies of its views, its caches and the lambdas that cross into
    /// an actor took, held and gave, behind the count: strings, lists, a <c>data</c> value and instances that a statement takes as they are,
    /// after <c>copy</c> and after <c>move</c>, a block in a statement, a case that leaves a block, views whose bodies keep a string of the
    /// code around them, sorted, folded and walked by a loop, caches of strings and of lists that fill, hit, drop and are cleared, one whose
    /// body propagates a case, and lambdas in a call that waits and in a <c>send</c>. Thirty rounds under the fence and three hundred behind
    /// the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_what_its_parallel_blocks_views_and_caches_held_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("beside-fenced", ListTests.Fenced, 30, 13499), ("beside-counted", ListTests.Bytes(), 300, 135026) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Beside(rounds), name, runtime, Std));
        }

        var compilation = Builder.Compile(SourceText.FromString("beside.kz", Beside(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 135026"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-beside"))));
    }

    private static string Beside(int rounds) => $$"""
        data Row(int N, List<string> Names)

        data Missing(string Why)

        class Basket(mut List<string> Items)

        class Rate(string Name)

        cache texts<int, string> for 60s max 3

        cache rows<string, List<string>> for 60s max 2

        string Grown(string seed) => "{seed}{seed}{seed}{seed}"

        List<string> Rows(int id) => [Grown("r{id}"), "s", Grown("t{id}")]

        int Sized(List<string> of) {
            mut all = 0
            for one in of {
                all = all + one.Bytes.Count
            }

            return all
        }

        int Filled(Basket b, string more) {
            b.Items.Add(more)
            b.Items.Add(Grown(more))
            return Sized(b.Items)
        }

        string | Missing Found(int id) {
            if id % 3 == 0 {
                return Missing(Grown("m{id}"))
            }

            return Grown("f{id}")
        }

        string | Missing Kept(int id) {
            return cached texts[id] { Found(id) }
        }

        int | Missing Both(int id, string text) {
            parallel {
                a = Kept(id)
                b = Rows(id)
                c = Found(id + 1)
            }
            return a.Bytes.Count + Sized(b) + c.Bytes.Count + text.Bytes.Count
        }

        actor Worker(string name) {
            mut List<string> seen = [name]

            pub string Run(() => string job) {
                seen.Add(job())
                if seen.Count > 4 {
                    seen = [Grown(name)]
                }

                return "{seen[0]}{seen.Count}"
            }

            pub void Note(() => List<string> job) {
                seen = job()
            }
        }

        int Round(Worker w, int id) {
            text = Grown("g{id}")
            list = Rows(id)
            basket = Basket(Rows(id + 1))
            rate = Rate(Grown("k{id}"))
            parallel {
                a = Filled(copy basket, text)
                b = "{text}{list.Count}"
                c = Row(id, list)
            }
            mut sum = a + b.Bytes.Count + Sized(c.Names) + basket.Items.Count
            parallel {
                d = Filled(move basket, b)
                parallel {
                    e = Grown(b)
                    f = [b, text]
                }
            }
            sum = sum + d + e.Bytes.Count + Sized(f)
            sum = sum + (Both(id, text) else { Missing m => m.Why.Bytes.Count })

            sum = sum + Sized(list.Parallel().Where(x => x != "s").Select(x => "{x}{text}").OrderBy(x => x).ToList())
            sum = sum + list.Parallel().Sum(x => x.Bytes.Count + text.Bytes.Count)
            sum = sum + (list.Parallel().Max() ?? "").Bytes.Count
            sum = sum + list.Parallel().Aggregate(text, (x, y) => "{x}{y}").Bytes.Count
            for one in list.Parallel().Select(x => Row(id, [x, text])) {
                sum = sum + one.N + Sized(one.Names)
            }

            held = cached rows[text] { Rows(id) }
            again = cached rows[text] { [text] }
            sum = sum + Sized(held) + Sized(again)
            if id % 4 == 0 {
                rows.Clear()
            }

            if id % 5 == 0 && rows.Remove(text) {
                sum = sum + 1
            }

            sum = sum + w.Run(() => "{text}{rate.Name}{list.Count}").Bytes.Count
            send w.Note(() => [text, rate.Name])
            got = w.Run(() => rate.Name)
            return sum + got.Bytes.Count + Sized(held)
        }

        worker = spawn Worker(Grown("w"))
        mut total = 0
        mut round = 0
        while round < {{rounds}} {
            total = total + Round(worker, round % 10)
            round = round + 1
        }

        print(total)
        """;

    /// <summary>
    /// U1 to U14, U12, R1: a program with actors stage 1 builds reads and writes no block after it is freed and none twice, under the fenced
    /// allocator, and lets go of what its messages, replies and states held, behind the count: strings, lists, a <c>data</c> value and a union
    /// cross as arguments of a call that waits and of a <c>send</c>, and as results, a value that may be <c>null</c> among them, instances cross
    /// after <c>copy</c>, one before a property that changes it is read, and one that a <c>weak</c> reference of another argument names, an actor
    /// sends itself a message, and the state of another grows with each call. Thirty rounds under the fence and three hundred behind the
    /// count, and this compiler's program of it prints the same line. The call of <c>Names</c> whose result nothing takes ends the race of the
    /// message <c>Clear</c> sends its own actor with the next call: it is answered after <c>Clear</c> ran, so that message stands in the inbox first.
    /// </summary>
    [Fact]
    public void A_program_with_actors_stage_1_builds_lets_go_of_every_block_that_crossed_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("actors-fenced", ListTests.Fenced, 30, 16074), ("actors-counted", ListTests.Bytes(), 300, 160848) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Actors(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("actors.kz", Actors(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 160848"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-actors"))));
    }

    private static string Actors(int rounds) => $$"""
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

    /// <summary>
    /// S19, R1: a program stage 1 builds lets go once of every child it started, of the handles of its pipes and of the strings they hold, under
    /// the fenced allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_command_it_made_once"/> holds it for
    /// commands: a child in a variable, a class's field, a <c>data</c> value and the items of a list, one in a value that may be <c>null</c>, which
    /// a lambda takes and which is killed, one whose output is gathered, and a start that fails. Each child is <c>sort</c>, which Linux and Windows
    /// both have; three rounds under the fence and ten behind the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_child_it_started_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 3, 19), ("counted", ListTests.Bytes(), 10, 60) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Children(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("children.kz", Children(10)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 60"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-children"))));
    }

    private static string Children(int rounds) => $$"""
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
    /// D6, D16, R1: a program stage 1 builds lets go once of every value of a <c>data</c> type that derives from another, and of every
    /// string its fields and its base's hold, under the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_instance_of_a_derived_class_once"/> holds it for the classes: one held as its base by a
    /// variable, by an item, a field, a case, a map's value and a value that may be <c>null</c>, copied whole by <c>with</c>, whose copy computes the
    /// fields of the body again, and by a <c>mut</c> method that finds another holder, taken by an arm of its type, shown, compared, and the constant
    /// of a type without fields among them; thirty rounds under the fence and three hundred behind the count, and this compiler's program of
    /// it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_value_of_a_derived_data_type_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 901), ("counted", ListTests.Bytes(), 300, 9025) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(DataHeirs(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("data-heirs.kz", DataHeirs(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 9025"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-data-heirs"))));
    }

    private static string DataHeirs(int rounds) => $$"""
        data Animal(string Name) {
            pub virtual string Sound() => Grown("s", 18)
            pub virtual mut void Rename(string to) {
                Name = to
            }

            pub int Loud() => Size(Sound()) + Size(Name)
        }

        data Dog(string Bark) : Animal {
            pub string Tag = "{Bark}{Name}"
            pub override string Sound() => "{Bark}{Name}"
            pub override mut void Rename(string to) {
                Name = "{to}{to}"
                Bark = to
            }
        }

        data Pup(Animal? Toy, List<string> Marks) : Dog
        data Cat : Animal
        data Pen(Animal First, Animal? Second)
        data Sign
        data Stop : Sign
        data Named(string Text) : Sign

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        Animal Pick(int n) {
            if n % 3 == 0 {
                return Dog(Grown("d", 18), Grown("b", 18))
            }

            if n % 3 == 1 {
                return Pup(Grown("p", 18), Grown("q", 18), Cat(Grown("t", 18)), [Grown("m", 18), "n"])
            }

            return Cat(Grown("c", 18))
        }

        Animal? Maybe(int n) {
            if n % 4 == 0 {
                return null
            }

            return Pick(n)
        }

        Animal | string Either(int n) {
            if n % 2 == 0 {
                return Grown("e", 18)
            }

            return Pick(n)
        }

        Sign Shown(int n) {
            if n % 3 == 0 {
                return Sign
            }

            if n % 3 == 1 {
                return Stop
            }

            return Named(Grown("i", 18))
        }

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            mut Animal a = Pick(round)
            held = a
            kept = kept + a.Loud()
            a.Rename(Grown("r", 18))
            kept = kept + a.Loud() + held.Loud()
            a = a with { Name = Grown("w", 18) }
            kept = kept + Size("{a}{held}")
            mut all = [a, Pick(round + 1), held]
            all.Add(Pick(round + 2))
            all.RemoveAt(0)
            all[0] = Cat(Grown("x", 18))
            for x in all {
                match x {
                    Pup p => kept = kept + Size(p.Marks[0]) + (p.Toy?.Loud() ?? 0)
                    Dog d => kept = kept + Size(d.Tag)
                    Animal o => kept = kept + o.Loud()
                }
            }

            p = Pen(a, Maybe(round))
            q = p with { Second = Pick(round) }
            kept = kept + Size(q.Second?.Name ?? "") + Size(p.Second?.Sound() ?? "")
            match Either(round) {
                Animal b => kept = kept + b.Loud()
                string s => kept = kept + Size(s)
            }

            mut byName = Map<string, Animal>()
            byName["a"] = a
            byName["a"] = Pick(round)
            byName["b"] = held
            byName.Remove("b")
            kept = kept + Size(byName["a"]?.Name ?? "")
            if Pick(round) == Pick(round) {
                kept = kept + 1
            }

            if Pick(round) == Pick(round + 1) {
                kept = kept + 1000000
            }

            mut signs = [Shown(round), Shown(round + 1), Stop]
            signs.Add(Shown(round + 2))
            signs.RemoveAt(0)
            kept = kept + Size("{signs}")
            round = round + 1
        }

        print(kept)
        """;

    /// <summary>
    /// F7, F11, F15, R1: a program stage 1 builds lets go once of every block of the variables a lambda takes, and of every string, instance
    /// and function in one, under the fenced allocator and behind the count: a lambda given to a call, one a function gives back, a chain of
    /// them, one that takes <c>this</c>, one an item of a list, a map's value and a field of a <c>data</c> value hold and lose, and one that
    /// leaves by an early <c>return</c>; thirty rounds under the fence and three hundred behind the count, and this compiler's program of it
    /// prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_once_of_every_value_the_lambdas_of_it_take()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 525), ("counted", ListTests.Bytes(), 300, 5250) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Closures(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("closures.kz", Closures(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 5250"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-closures"))));
    }

    private static string Closures(int rounds) => $$"""
        class Node(mut string Name) {
            pub () => string Reader() => () => Name

            pub void Rename(List<string> names) {
                Each(names, x => {
                    Name = x
                })
            }
        }

        data Held(string Title, () => int Read)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        int Apply((string) => int f, string x) => f(x)

        (string) => string Adds(string tail) => s => "{s}{tail}"

        () => int Chained(() => int f, string s) => () => f() + Size(s)

        void Each(List<string> xs, (string) => void f) {
            for x in xs {
                f(x)
            }
        }

        int Tried((int) => int | string f, int x) {
            got = f(x) else {
                string s => return Size(s)
            }

            return got
        }

        int Pass(int n) {
            a = Grown("a", 18)
            mut sum = Apply(x => Size(x) + Size(a), Grown("b", 18))
            add = Adds(Grown("c", 18))
            sum = sum + Size(add(Grown("d", 18)))
            mut () => int chain = () => 1
            for i in 0..<4 {
                before = chain
                chain = Chained(before, Grown("e", 18))
            }

            sum = sum + chain()
            node = Node(Grown("f", 18))
            read = node.Reader()
            node.Rename([Grown("g", 18), Grown("h", 18)])
            sum = sum + Size(read())
            mut fs = List<() => int>()
            fs.Add(Chained(chain, a))
            fs.Add(Chained(() => Size(node.Name), Grown("i", 18)))
            fs[0] = fs[1]
            first = fs[0]
            sum = sum + first()
            h = Held(Grown("j", 18), first)
            other = h with { Title = Grown("k", 18) }
            inner = other.Read
            sum = sum + inner() + Size(other.Title)
            mut m = Map<string, () => int>()
            m["a"] = chain
            m["a"] = () => Size(h.Title)
            found = m["a"]
            if found != null {
                sum = sum + found()
            }

            sum = sum + Tried(x => {
                big = Grown("l", 18)
                if x == 0 {
                    return big
                }

                return Size("{big}{a}")
            }, n % 2)
            return sum
        }

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            kept = kept + Pass(round)
            round = round + 1
        }

        print(kept)
        """;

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
                mut bytes = xs.Select(x => byte(x % 251))
                mut doubles = xs.Select(x => double(x % 1000) / 3.0)
                mut strings = xs.Select(x => "s{x % 1500}")
                mut maybes = xs.Select(x => Maybe(x))
                mut wide = strings.Select(x => Wide(x))
                mut longs = xs.Select(x => long(x) * 100000)
                mut ints = xs.Select(x => x)
                ints.Sort()
                bytes.Sort()
                doubles.Sort()
                strings.Sort()
                maybes.Sort()
                wide.Sort()
                longs.Sort()
                a = "{Hash(bytes.Select(x => "{x}"))} {Hash(doubles.Select(x => "{x}"))} {Hash(strings)} {Hash(maybes.Select(x => "{x ?? -1}"))} {Hash(wide.Select(x => x ?? "none"))} {Hash(longs.Select(x => "{x}"))} {Hash(ints.Select(x => "{x}"))}"
                ints = xs.Select(x => x)
                bytes = xs.Select(x => byte(x % 251))
                doubles = xs.Select(x => double(x % 1000) / 3.0)
                strings = xs.Select(x => "s{x % 1500}")
                maybes = xs.Select(x => Maybe(x))
                wide = strings.Select(x => Wide(x))
                longs = xs.Select(x => long(x) * 100000)
                bytes.SortUnstable()
                doubles.SortUnstable()
                strings.SortUnstable()
                maybes.SortBy(x => x ?? 7)
                wide.SortUnstable()
                longs.SortUnstable()
                ints.SortUnstable()
                b = "{Hash(bytes.Select(x => "{x}"))} {Hash(doubles.Select(x => "{x}"))} {Hash(strings)} {Hash(maybes.Select(x => "{x ?? -1}"))} {Hash(wide.Select(x => x ?? "none"))} {Hash(longs.Select(x => "{x}"))} {Hash(ints.Select(x => "{x}"))}"
                c = "{Hash(xs.OrderBy(x => x % 10).Select(x => "{x}"))} {Hash(xs.OrderBy(x => "{x % 100}").Select(x => "{x}"))} {Hash(strings.OrderBy(x => x.Bytes.Count).Select(x => x))} {Hash(xs.OrderBy(x => double(x % 9)).Select(x => "{x}"))}"
                print("{n} {kind} {a}")
                print("{b}")
                print("{c}")
            }
        }
        """;

    /// <summary>
    /// R1, X8, X12: a program stage 1 builds holds every block its sorts take, the keys of <c>SortBy</c> and <c>OrderBy</c>, the buffers, the
    /// copies of a list another value holds and a list its own key puts another in the place of, and lets go of each once: four rounds under
    /// the fenced allocator and sixty behind the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_once_of_every_value_the_sorts_of_its_lists_take()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 4, 256), ("counted", ListTests.Bytes(), 60, 3840) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Sorted(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("sorted.kz", Sorted(60)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 3840"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-sorted"))));
    }

    private static string Sorted(int rounds) => $$"""
        class Shelf(mut List<string> Names) {
            pub void Order(string tail) {
                Names.SortBy(n => {
                    Names = ["{n}{tail}"]
                    return n
                })
            }
        }

        class Rack(mut Shelf On)

        string? Unless(string word, string none) {
            if word == none {
                return null
            }

            return word
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Pass(int n) {
            tail = Grown("t", 14)
            mut words = List<string>()
            for i in 0..<60 {
                words.Add("{10 + (i * 37 + n) % 60}{tail}")
            }

            kept = words
            words.Sort()
            mut sum = 0
            for i in 1..<words.Count {
                if words[i - 1] < words[i] {
                    sum = sum + 1
                }
            }

            words = kept
            words.SortUnstable()
            if words[0].StartsWith("10") && kept[0] == "{10 + n % 60}{tail}" {
                sum = sum + 1
            }

            words.SortBy(w => "{99 - w.Bytes.Count % 7}{w}")
            ordered = words.OrderBy(w => "{w.Bytes[1]}{tail}")
            if ordered[0].Bytes[1] == 48 && words[59].StartsWith("69") {
                sum = sum + 1
            }

            mut maybes = words.Select(w => Unless(w, "12{tail}"))
            maybes.Sort()
            maybes.SortBy(w => w)
            if maybes[0] == null && maybes[1] != null {
                sum = sum + 1
            }

            shelf = Shelf(["b{tail}", "a{tail}"])
            shelf.Order(tail)
            sum = sum + shelf.Names.Count
            shelf.Names.SortBy(w => w)
            rack = Rack(Shelf(["d{tail}", "c{tail}", "e{tail}"]))
            rack.On.Names.SortBy(w => {
                rack.On = Shelf([tail])
                return w
            })
            return sum + rack.On.Names.Count
        }

        mut total = 0
        for n in 0..<{{rounds}} {
            total = total + Pass(n)
        }

        print(total)
        """;

    /// <summary>
    /// T40, C11, C12, R1: a program stage 1 builds lets go once of every string, list and instance that a side of a conditional gives, whether
    /// it is a new value or one a variable holds, that a jump by a label leaves behind in the loops it goes through, over a list and over a
    /// map, and that the breaks of a <c>loop</c> give, to a variable and to nothing, under the fenced allocator and behind the count, and
    /// this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_once_of_what_sides_labels_and_breaks_give_and_leave()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 415), ("counted", ListTests.Bytes(), 300, 4150) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Choices(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("choices.kz", Choices(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 4150"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-choices"))));
    }

    private static string Choices(int rounds) => $$"""
        class Node(mut string Name)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        string? Maybe(int n, string s) => n % 2 == 0 ? null : "{s}m"

        int Sides(int n) {
            a = Grown("a", 18)
            b = n % 2 == 0 ? a : "{a}{a}"
            c = n % 3 == 0 ? "{a}c" : b
            d = n % 2 == 0 ? null : "{b}d"
            node = n % 2 == 0 ? Node("{a}n") : Node(b)
            third = n % 3 == 0 ? node : Node("{c}k")
            words = n % 2 == 0 ? ([a, "{b}w"]) : ([c])
            size = d != null ? Size(d) : 0
            return Size(b) + Size(c) + size + Size(third.Name) + words.Count
        }

        int Jumps(int n) {
            mut sum = 0
            words = [Grown("x", 18), Grown("y", 18), Grown("z", 19)]
            mut sizes = Map<string, int>()
            sizes["one{n}"] = 1
            sizes["two{n}"] = 2
            outer: for w in words {
                tail = "{w}{n}"
                for k, v in sizes {
                    text = "{tail}{k}"
                    inner = Node(text)
                    if v == 2 {
                        sum = sum + Size(inner.Name)
                        continue outer
                    }

                    for i in 1..3 {
                        part = "{text}{i}"
                        if Size(part) > 1 {
                            break outer
                        }

                        if i == 2 {
                            break
                        }
                    }
                }
            }

            sizes["three{n}"] = 3
            return sum + sizes.Count
        }

        int Gifts(int n) {
            mut i = 0
            mut held = Grown("h", 18)
            found = search: loop {
                i = i + 1
                part = "{held}{i}"
                for k in 0..3 {
                    node = Node("{part}{k}")
                    if i + k > 4 {
                        break search node
                    }
                }

                held = part
            }

            text = loop {
                i = i + 1
                more = Maybe(i, held)
                if more != null {
                    break more
                }
            }

            loop {
                i = i + 1
                if i % 5 == 0 {
                    break "{text}{i}"
                }
            }

            return Size(found.Name) + Size(text)
        }

        mut round = 0
        mut stays = 0
        while round < {{rounds}} {
            stays = stays + Sides(round) + Jumps(round) + Gifts(round)
            round = round + 1
        }

        print(stays)
        """;

    /// <summary>
    /// M9, X12, R1: a program stage 1 builds lets go once of every string, list, instance and function that the queries of its lists take,
    /// make and leave out, under the fenced allocator and behind the count: the items <c>Where</c> keeps and drops, the values
    /// <c>Select</c> makes, the greatest and the least of the items and of what a selector gives, a fold from the first item and from a
    /// seed, one that gives the value so far back, and a walk whose function puts another list in the field the walk reads; thirty rounds
    /// under the fence and three hundred behind the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_once_of_every_value_the_queries_of_its_lists_take()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 1350), ("counted", ListTests.Bytes(), 300, 13500) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Queries(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("queries.kz", Queries(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 13500"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-queries"))));
    }

    private static string Queries(int rounds) => $$"""
        class Node(mut string Name)

        class Shelf(mut List<string> Names) {
            pub void Shout(string tail) {
                Names.ForEach(n => {
                    Names = ["{n}{tail}"]
                })
            }
        }

        data Held(string Title, Node Of)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        int Pass(int n) {
            words = [Grown("b", 18), Grown("a", 18), Grown("c", 19)]
            tail = Grown("t", 18)
            mut sum = words.Sum(w => Size(w))
            longer = words.Select(w => "{w}{tail}")
            sum = sum + longer.Sum(w => Size(w))
            sum = sum + words.Where(w => Size("{w}{tail}") > 2).Count
            if words.Any(w => "{w}{tail}" == "b") || !words.All(w => Size("{w}{tail}") > 1) {
                sum = sum + 100
            }

            sum = sum + Size(words.Min() ?? "") + Size(words.Max() ?? "")
            sum = sum + Size(words.Min(w => "{w}{tail}") ?? "") + Size(words.Max(w => "{w}{tail}") ?? "")
            sum = sum + Size(words.Aggregate((a, b) => "{a}{b}") ?? "")
            sum = sum + Size(words.Aggregate(Grown("s", 18), (a, b) => {
                if n % 2 == 0 {
                    return a
                }

                return "{a}{b}"
            }))
            held = words.Select(w => Held(w, Node("{w}{tail}")))
            large = held.Where(h => Size(h.Title) > 1)
            sum = sum + large.Sum(h => Size(h.Of.Name))
            last = held.Aggregate((a, b) => b)
            if last != null {
                sum = sum + Size(last.Of.Name)
            }

            lists = words.Select(w => [w, tail])
            sum = sum + lists.Select(l => l.Where(w => w != tail)).Sum(l => l.Count)
            shelf = Shelf([Grown("d", 18), Grown("e", 18)])
            shelf.Shout(tail)
            sum = sum + shelf.Names.Sum(w => Size(w))
            readers = words.Select(w => () => Size("{w}{tail}"))
            sum = sum + readers.Sum(r => r())
            return sum
        }

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            kept = kept + Pass(round)
            round = round + 1
        }

        print(kept)
        """;

    /// <summary>
    /// M7, M3, R1: a program stage 1 builds lets go once of every value a call that takes a place as <c>mut</c> reads, changes or leaves,
    /// under the fenced allocator and behind the count: paths of fields from a variable and from a <c>mut</c> parameter, two and three
    /// paths of one block that another variable or a field of an instance holds too, a path whose block an argument beside it gives
    /// another holder, a new string made from the variable before the call changes it, an <c>else</c> whose arm reads the variable, a
    /// <c>match</c> on a value its arm changes, an item of a list whose position changes the list, an entry given a value whose making changes the
    /// map and a field given a value that reads the field, and a list changed at the end of a path whose block another variable holds, or
    /// through a value that may be <c>null</c>, after an assignment that shows it is not and after <c>?.</c>; thirty rounds under the fence and three hundred behind the count, and this compiler's program of it prints the
    /// same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_once_of_every_value_beside_a_change_by_a_mut_argument()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 1980), ("counted", ListTests.Bytes(), 300, 19800) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Changes(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("changes.kz", Changes(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 19800"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-changes"))));
    }

    private static string Changes(int rounds) => $$"""
        data Plain(int N, List<string> Names)

        data Node(int N, List<string> Names, List<string> More, Plain In, Node? Rest)

        data Bad(string Text)

        class Keep(mut Node Held)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        int Sizes(List<string> of) {
            mut all = 0
            for one in of {
                all = all + Size(one)
            }

            return all
        }

        int Put(mut List<string> to, string one) {
            to.Add(one)
            return to.Count
        }

        int Both(mut List<string> left, mut List<string> right, mut int count, int more) {
            left.Add(Grown("l", 18))
            right[0] = Grown("r", 18)
            count = count + more
            return Sizes(left) + Sizes(right)
        }

        int Store(Keep to, Node one) {
            to.Held = one
            return 1
        }

        int Passed(mut Node it) {
            n = Put(mut it.In.Names, Grown("p", 18)) + Put(mut it.Names, Grown("q", 18))
            it.N = it.N + n
            return n
        }

        string Turned(mut string it) {
            it = Grown("t", 18)
            return it
        }

        string | Bad Tried(mut string it, bool good) {
            it = Grown("u", 18)
            if good {
                return it
            }

            return Bad(it)
        }

        int Joined(string a, string b) => Size(a) + Size(b)

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            same = [Grown("a", 18)]
            mut x = Node(1, same, same, Plain(2, same), null)
            first = x
            kept = kept + Both(mut x.Names, mut x.More, mut x.N, Put(mut x.In.Names, Grown("b", 18)))
            kept = kept + Sizes(first.Names) + Sizes(x.In.Names) + x.N
            second = x
            k = Keep(x)
            kept = kept + Both(mut x.Names, mut x.In.Names, mut x.In.N, Store(k, x)) + Sizes(k.Held.Names) + Sizes(second.More)
            kept = kept + Passed(mut x) + Sizes(x.Names) + x.N + x.In.N
            mut s = Grown("c", 18)
            kept = kept + Joined("{s}!", Turned(mut s)) + Joined(s.Trim(), Turned(mut s)) + Joined(Turned(mut s), s)
            kept = kept + Size(Tried(mut s, true) else { Bad b => s }) + Size(Tried(mut s, false) else { Bad b => s })
            match s {
                "z" => kept = kept + 1
                else => {
                    Turned(mut s)
                    kept = kept + Size(s)
                }
            }

            mut xs = [Grown("d", 18), Grown("e", 18)]
            xs[Put(mut xs, Grown("f", 18)) - 3] = xs[1]
            kept = kept + Sizes(xs) + Size("{xs}{xs.RemoveAt(0)}")
            mut m = Map<string, string>()
            m["a"] = Grown("g", 18)
            m["b"] = m.Remove("a") ?? ""
            k.Held = Node(Put(mut xs, m["b"] ?? ""), xs, xs, x.In, k.Held)
            kept = kept + Sizes(k.Held.Names) + m.Count
            after = x
            x.In.Names.Add(Grown("v", 18))
            x.Names.Insert(0, x.In.Names[0])
            x.Names[0] = Grown("w", 18)
            x.Names.Sort()
            x.More.RemoveAt(0)
            kept = kept + Sizes(x.In.Names) - Sizes(after.In.Names) + Sizes(x.Names) - Sizes(after.Names) + Sizes(after.More) - Sizes(x.More)
            mut Node? maybe = x
            maybe.Names.Add(Grown("y", 18))
            kept = kept + Sizes(maybe.Names) - Sizes(x.Names)
            mut Node? asked = maybe
            asked?.Rest?.Names.Add(Grown("z", 18))
            asked?.In.Names.Add(Grown("z", 18))
            front = asked?.Names.RemoveAt(0) ?? ""
            asked?.Names.Insert(0, front)
            kept = kept + Sizes(asked?.In.Names ?? []) - Sizes(maybe.In.Names)
            round = round + 1
        }

        print(kept)
        """;

    /// <summary>
    /// T19, T27, R1: a program stage 1 builds lets go once of every string, list, map and instance that a copy of a generic function takes,
    /// holds and gives back, and that a value of a generic <c>data</c> type holds, under the fenced allocator and behind the count: a
    /// parameter given back, an item put into a <c>mut</c> list and moved in it, a nullable result, a value of a generic type given to a
    /// function that takes its type arguments from it, copied by <c>with</c>, compared, printed and held as a map's value, a result that
    /// is not kept, and a value laid out as a block; thirty rounds under the fence and three hundred behind the count, and this compiler's
    /// program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_once_of_every_value_the_copies_of_generic_functions_and_types_hold()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 750), ("counted", ListTests.Bytes(), 300, 7500) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Copies(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("copies.kz", Copies(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 7500"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-copies"))));
    }

    private static string Copies(int rounds) => $$"""
        data Pair<A, B>(A First, B Second)

        data Held<T>(T Item, List<T> More, T? Last)

        class Node(mut string Name) {
            pub string Text() => Name
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        T Same<T>(T x) => x

        T Pick<T>(bool first, T a, T b) {
            if first {
                return a
            }

            return b
        }

        List<T> Turned<T>(List<T> xs) {
            mut out = List<T>()
            for i in 0..<xs.Count {
                out.Add(xs[xs.Count - 1 - i])
            }

            return out
        }

        T? Last<T>(List<T> xs) {
            if xs.Count == 0 {
                return null
            }

            return xs[xs.Count - 1]
        }

        void Put<T>(mut List<T> to, T x, int n) {
            for i in 0..<n {
                to.Add(Same(x))
            }

            if to.Count > 1 {
                held = to[0]
                to[0] = to[to.Count - 1]
                to[to.Count - 1] = held
            }
        }

        Pair<Y, X> Swapped<X, Y>(Pair<X, Y> p) => Pair(p.Second, p.First)

        Held<T> Hold<T>(T x, List<T> more) => Held(x, more, Last(more))

        T Read<T>(Map<string, T> m, string key, T other) => m[key] ?? other

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            a = Pick(round % 2 == 0, Grown("a", 18), Grown("b", 18))
            kept = kept + Size(a)
            mut xs = [a, Grown("c", 18)]
            Put(mut xs, Grown("d", 18), 2)
            ys = Turned(xs)
            kept = kept + Size(ys[0]) + ys.Count
            kept = kept + Size(Last(ys) ?? "") + Size(Last(List<string>()) ?? "")
            n = Same(Node(Grown("e", 18)))
            n.Name = Grown("f", 18)
            mut nodes = List<Node>()
            Put(mut nodes, n, 3)
            kept = kept + Size(Turned(nodes)[2].Name) + nodes.Count
            p = Swapped(Pair(Grown("g", 18), n))
            kept = kept + Size(p.First.Name) + Size(p.Second)
            q = Swapped(p) with { First = Grown("h", 18) }
            kept = kept + Size(q.First)
            h = Hold(q, [q, Swapped(p)])
            kept = kept + Size(h.Item.First) + Size(h.More[1].First) + Size(h.Last?.First ?? "")
            if Pair(a, 1) == Pair(a, 1) {
                kept = kept + 1
            }

            mut m = Map<string, Pair<string, int>>()
            m["a"] = Pair(Grown("i", 18), 1)
            m["a"] = Pair(Grown("j", 18), 2)
            kept = kept + Size(Read(m, "a", Pair("", 0)).First) + Read(m, "b", Pair("", 5)).Second
            kept = kept + Size("{Pair(a, 1)}")
            Same<string>(Grown("k", 18))
            round = round + 1
        }

        print(kept)
        """;

    /// <summary>
    /// X15, X6, R1, M3: a program stage 1 builds lets go once of every block its text builders took: of one that another variable, a field, an
    /// item, an entry, a case or a string shares and a change copies first, of one a change gives another block, by growing, by
    /// <c>Capacity</c>, by <c>Replace</c> and by <c>Clear</c>, of the texts <c>string.Join</c> and <c>AppendJoin</c> make of items that
    /// are no strings, and of a builder that a value that may be <c>null</c> holds; thirty rounds of short texts under the fence and
    /// three hundred of texts of 64 KiB or more behind the count, and this compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_block_its_text_builders_took_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 2454654), ("counted", ListTests.Bytes(), 300, 1411167860) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Builders(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("builders.kz", Builders(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 1411167860"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-builders"))));
    }

    private static string Builders(int rounds) => $$"""
        data Page(string Title, TextBuilder Text)

        class Book(string Name) {
            pub mut TextBuilder Body = TextBuilder()

            pub void Write(string line) {
                Body.AppendLine(line)
                Body.Insert(0, "{Name}:")
            }
        }

        data Tag(string Id) {
            pub string Text() => "<{Id}{Id}>"
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        TextBuilder | int Pick(string word, int round) {
            if round % 3 == 0 {
                return round
            }

            mut made = TextBuilder(word)
            made.Append(made)
            return made
        }

        long Filled(mut TextBuilder to, string word) {
            to.Append(Tag(word))
            to.Append(to.ToString())
            return to.Bytes.Count
        }

        doublings = {{rounds}} > 100 ? 15 : 4
        mut sum = 0L
        for turn in 0..<{{rounds}} {
            seed = "w{turn}"
            text = Grown(seed, doublings)
            mut tb = TextBuilder(text)
            held = tb
            shared = tb.ToString()
            tb.Append(text)
            tb.Append('ü', 40000)
            tb.AppendLine(turn)
            tb.AppendJoin(text, [turn, turn + 1])
            tb.AppendJoin(", ", [text, shared])
            tb.AppendJoin(", ", [Tag(text), Tag(seed)])
            tb.Insert(1, text)
            tb.Insert(0, "ab", 30)
            mut few = TextBuilder("{seed}-{seed}")
            few.Replace(seed, text)
            sum = sum + few.Bytes.Count
            tb.Replace("ab", "", 0, 60)
            tb.Remove(0, 5)
            part = tb.ToString(1, 20)
            sum = sum + held.Bytes.Count + shared.Bytes.Count + part.Bytes.Count + tb.Bytes.Count
            sum = sum + Filled(mut few, text)
            mut second = few
            second.Capacity = second.Bytes.Count + 100
            sum = sum + (second.EnsureCapacity(400000) > 0 ? 1 : 0)
            second.Clear()
            second.Append(tb.ToString(1, 9))
            tb.Clear()
            tb.Replace("a", "b")
            sum = sum + second.Bytes.Count + tb.Bytes.Count
            mut gone = second
            gone.Replace(second.ToString(), "")
            sum = sum + gone.Bytes.Count
            mut page = Page(text, TextBuilder(text))
            kept = page
            page.Text.Append(Tag(text))
            page.Text.Capacity = 900000
            sum = sum + page.Text.Bytes.Count + kept.Text.Bytes.Count + "{page}".Bytes.Count
            book = Book(text)
            book.Write(text)
            book.Write(part)
            sum = sum + book.Body.Bytes.Count
            mut all = [TextBuilder(text), book.Body, TextBuilder()]
            all.Add(tb)
            all[0] = second
            sum = sum + string.Join(seed, all).Bytes.Count + string.Join('-', [Tag(text), Tag(seed)]).Bytes.Count
            mut shelf = Map<string, TextBuilder>()
            shelf[seed] = book.Body
            shelf[seed] = TextBuilder(shared)
            sum = sum + (shelf[seed] ?? TextBuilder(text)).Bytes.Count
            match Pick(text, turn) {
                TextBuilder made => sum = sum + made.Bytes.Count
                int none => sum = sum + none
            }

            mut TextBuilder? may = turn % 2 == 0 ? null : TextBuilder(text)
            sum = sum + (may?.ToString() ?? "none").Bytes.Count
            may = TextBuilder(part)
            sum = sum + (may == TextBuilder(part) ? 1 : 0)
        }

        print(sum)
        """;

    /// <summary>
    /// K6, K7, K21, C4, O5, R1: a program stage 1 builds lets go once of every instance held as an interface, and of every string its fields
    /// hold, under the fenced allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_instance_of_a_derived_class_once"/>
    /// holds it for one held as its base: of a class with no base, of one with derived classes and of a derived one, held by a variable,
    /// assigned over, by a field, a case, a map's value and a value that may be <c>null</c>, taken by arms of a class, of a base, of another
    /// interface and of an interface above cases in a <c>match</c> and after a postfix <c>else</c>, by those of a <c>closed</c> class, and
    /// compared as the interface; thirty rounds under the fence and three hundred behind the count, and this compiler's program of it
    /// prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_instance_held_as_an_interface_once()
    {
        foreach (var (name, runtime, rounds, kept) in new[] { ("fenced", ListTests.Fenced, 30, 657), ("counted", ListTests.Bytes(), 300, 6575) })
        {
            Assert.Equal(["exit 0", $"out: {kept}"], BuiltByStage1(Faces(rounds), name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("faces.kz", Faces(300)), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(["exit 0", "out: 6575"], Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-faces"))));
    }

    private static string Faces(int rounds) => $$"""
        interface Voice {
            string Sound()
            void Put(mut List<string> to)
        }

        interface Tagged {
            string Tag()
        }

        class Bell(string Tone) : Voice {
            pub string Sound() => Tone
            pub void Put(mut List<string> to) {
                to.Add(Tone)
            }
        }

        class Animal(mut string Name) : Voice {
            pub virtual string Sound() => "{Name}{Name}"
            pub void Put(mut List<string> to) {
                to.Add(Sound())
            }
        }

        class Dog(string Bark, Voice? Toy) : Animal, Tagged {
            pub override string Sound() => "{Bark}{Name}"
            pub string Tag() => Bark
            pub string Text() => Bark
        }

        closed class Part(string Id)
        class Bolt(string Head) : Part
        class Nut(string Thread) : Part

        data Pen(Voice First, Voice? Second)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Size(string s) => s.Bytes.Count / 262144

        Voice Pick(int n) {
            if n % 3 == 0 {
                return Bell(Grown("b", 18))
            }

            if n % 3 == 1 {
                return Animal(Grown("a", 18))
            }

            return Dog(Grown("d", 18), Grown("e", 18), Bell(Grown("f", 18)))
        }

        Voice | string Either(int n) {
            if n % 4 == 0 {
                return Grown("g", 18)
            }

            return Pick(n)
        }

        int | Voice Tried(int n) {
            if n % 4 == 1 {
                return 1
            }

            return Pick(n)
        }

        Bell | Dog | string Listed(int n) {
            if n % 3 == 0 {
                return Bell(Grown("h", 18))
            }

            if n % 3 == 1 {
                return Dog(Grown("i", 18), Grown("j", 18), null)
            }

            return Grown("k", 18)
        }

        Part Made(int n) {
            if n % 2 == 0 {
                return Bolt(Grown("l", 18), Grown("m", 18))
            }

            return Nut(Grown("o", 18), Grown("p", 18))
        }

        int Weight(Part p) => match p {
            Bolt b => Size(b.Head) + 1
            Nut n => Size(n.Id) + Size(n.Thread) + 2
        }

        bool Same(Voice a, Voice b) => a == b

        mut round = 0
        mut kept = 0
        while round < {{rounds}} {
            mut v = Pick(round)
            kept = kept + Size(v.Sound())
            v = Pick(round + 1)
            mut said = List<string>()
            v.Put(mut said)
            kept = kept + Size(said[0])
            match Pick(round) {
                Dog d => kept = kept + Size(d.Bark) + Size(d.Toy?.Sound() ?? "")
                Tagged t => kept = kept + 1000000
                Animal a => {
                    a.Name = Grown("q", 18)
                    kept = kept + Size(a.Sound())
                }
                else x => kept = kept + Size(x.Sound())
            }

            match v {
                Tagged t => kept = kept + Size(t.Tag())
                else => kept = kept + 1
            }

            match Either(round) {
                Animal a => kept = kept + Size(a.Name)
                Voice w => kept = kept + Size(w.Sound())
                string s => kept = kept + Size(s)
            }

            match Listed(round) {
                Voice w => kept = kept + Size(w.Sound())
                string s => kept = kept + Size(s)
            }

            kept = kept + (Tried(round) else {
                Dog d => Size(d.Tag())
                Bell b => Size(b.Tone)
                Voice w => Size(w.Sound())
            })

            kept = kept + Weight(Made(round))
            p = Pen(v, Pick(round))
            q = p with { Second = null }
            kept = kept + Size(p.Second?.Sound() ?? "") + Size(q.First.Sound())
            mut byName = Map<string, Voice>()
            byName["a"] = v
            byName["a"] = Pick(round)
            byName["b"] = Bell(Grown("r", 18))
            byName.Remove("b")
            kept = kept + Size(byName["a"]?.Sound() ?? "")
            mut all = [v, Pick(round)]
            all[0] = Pick(round + 2)
            kept = kept + Size(all[0].Sound()) + Size(all[1].Sound())
            if Same(Bell(Grown("s", 18)), Bell(Grown("s", 18))) {
                kept = kept + 1
            }

            if Same(Bell(Grown("s", 18)), Animal(Grown("s", 18))) {
                kept = kept + 1000000
            }

            round = round + 1
        }

        print(kept)
        """;

    /// <summary>
    /// M9, M10, R1: a program stage 1 builds lets go of every block of a map it made, and of every string and list its entries held, once,
    /// under the fenced allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/>
    /// holds it for strings, every map a round changes holding a string of 256 KiB and one map of each round 20,000 entries, whose loss
    /// over the rounds alone passes the count. The program writes over an entry, copies a map and changes the copy by a write, by
    /// <c>Remove</c>, by <c>Clear</c> and through a <c>mut</c> parameter, holds a map in a field of a <c>data</c> value and in a list,
    /// returns one from a function, clears one that holds lists, walks one and leaves the walk by <c>break</c> and by <c>return</c>,
    /// changes one inside its walk, writes over an entry whose key is an instance equal to the one written by its <c>equal by</c>, the
    /// second instance let go of (K5), and holds instances as keys by their addresses (K4); this compiler's program of it prints the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_map_it_made_once()
    {
        List<string> printed = ["exit 0", "out: small", "out: [z: [h]]", "out: 19999 n199", "out: r", "out: small", "out: [z: [h]]",
            "out: 19999 n199", "out: r", "out: small", "out: [z: [h]]", "out: 19999 n199", "out: r", "out: 7200"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(Maps, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("maps.kz", Maps), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-maps"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_map_it_made_once"/>.</summary>
    private const string Maps = """
        data Shelf(Map<string, int> Counts, int N)

        class Ticket(string Id, mut string Note) equal by Id

        class Tag(mut string Name)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        Map<int, int> Filled(int n) {
            mut table = Map<int, int>()
            for i in 0..<n {
                table[i] = i
            }

            return table
        }

        Map<int, string> Named(int n, string tag) {
            mut table = Map<int, string>()
            for i in 0..<n {
                table[i] = "{tag}{i}"
            }

            return table
        }

        void Put(mut Map<string, string> table, string k, string v) {
            table[k] = v
        }

        int Sizes(Map<string, List<string>> table) {
            mut n = 0
            for k, v in table {
                n = n + v.Count + k.Bytes.Count
            }

            return n
        }

        string First(Map<int, string> table) {
            for k, v in table {
                return v
            }

            return ""
        }

        mut round = 0
        mut kept = 0
        while round < 300 {
            big = Grown("a", 18)
            mut m = Map<string, string>()
            m[big] = Grown("b", 18)
            m[big] = Grown("B", 18)
            m["k"] = big
            m["k"] = Grown("c", 18)
            held = m
            m["k"] = "small"
            Put(mut m, "p", Grown("d", 18))
            before = m
            removed = m.Remove(big) ?? ""
            kept = kept + removed.Bytes.Count / 262144 + held.Count + m.Count + before.Count
            if (held["k"] ?? "") != "small" {
                kept = kept + 1
            }

            shelf = Shelf(Map<string, int>(), round)
            mut counts = shelf.Counts
            counts[Grown("e", 18)] = 1
            kept = kept + shelf.Counts.Count + counts.Count
            mut lists = Map<string, List<string>>()
            lists["x"] = [Grown("f", 18), "g"]
            lists["y"] = List<string>()
            kept = kept + Sizes(lists)
            lists.Clear()
            lists["z"] = ["h"]
            ints = Filled(20000)
            for k, v in ints {
                if k == 3 {
                    break
                }
            }

            named = Named(200, "n")
            mut walked = Map<string, string>()
            walked["s"] = Grown("g", 18)
            for k, v in walked {
                walked["{k}t"] = v
                walked[k] = "r"
            }

            mut other = held
            other.Clear()
            maps = [held, m]
            kept = kept + maps[0].Count + walked.Count
            if First(named).StartsWith("n") {
                kept = kept + 1
            }

            mut tickets = Map<Ticket, string>()
            tickets[Ticket(Grown("h", 18), Grown("i", 18))] = "1"
            tickets[Ticket(Grown("h", 18), "j")] = Grown("J", 18)
            was = tickets
            gone = tickets.Remove(Ticket(Grown("h", 18), "")) ?? ""
            mut tags = Map<Tag, string>()
            tag = Tag(Grown("u", 18))
            tags[tag] = "2"
            tags[Tag(Grown("v", 18))] = "3"
            tag.Name = "w"
            kept = kept + tickets.Count + was.Count + gone.Bytes.Count / 262144 + (tags[tag] ?? "").Bytes.Count + tags.Count

            if round % 100 == 0 {
                print(m["k"] ?? "")
                print(lists)
                print("{ints[19999] ?? 0} {named[199] ?? ""}")
                print(walked["s"] ?? "")
            }

            round = round + 1
        }

        print(kept)

        """;

    /// <summary>
    /// M9, D3, D15, K4, K5, K13, R1: a program stage 1 builds that keys its maps by <c>data</c> values, lists, unions, values of a derived
    /// <c>data</c> type and of one that holds itself, and instances behind an interface and behind their base lets go of every key and
    /// every value once, under the fenced allocator and behind the count, as <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/>
    /// holds it for strings, each key holding strings of 256 KiB. The program writes over the entry of an equal key, whose second value is let
    /// go of, copies a map and changes the copy by <c>Remove</c> and by <c>Clear</c>, walks one, and grows one past its first blocks; this
    /// compiler's program of it prints the same lines, so that the keys either finds equal are the same ones.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_key_of_more_than_one_word_once()
    {
        List<string> printed = ["exit 0", "out: 10500", "out: 5005"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(Keys, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("keys.kz", Keys), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-keys"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_key_of_more_than_one_word_once"/>.</summary>
    private const string Keys = """
        data Place(string Name, List<int> At)

        data Mark(int N)

        data Named(string Name) : Mark

        data Chain(string Link, Chain? Rest)

        union Key(int, string, List<string>)

        interface Shape {
            string Name()
        }

        class Dot(string Id) : Shape {
            pub string Name() => Id
        }

        class Pen(mut string Id) : Shape {
            pub string Name() => Id
        }

        class Animal(string Name)

        class Dog(string Name, string Tail) : Animal(Name)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Placed(string seed) {
            mut m = Map<Place, string>()
            m[Place(Grown(seed, 18), [1, 2])] = "1"
            m[Place(Grown(seed, 18), [1, 2])] = Grown("w", 18)
            m[Place(Grown(seed, 18), [2])] = "2"
            held = m
            gone = m.Remove(Place(Grown(seed, 18), [1, 2])) ?? ""
            return m.Count + held.Count + gone.Bytes.Count / 262144
        }

        int Listed(string seed) {
            mut m = Map<List<string?>, int>()
            m[[Grown(seed, 18), null]] = 1
            m[[Grown(seed, 18), null]] = 2
            m[[null, Grown(seed, 18)]] = 3
            return m.Count + (m[[Grown(seed, 18), null]] ?? 0)
        }

        int Chosen(string seed) {
            mut m = Map<Key, int>()
            Key a = Grown(seed, 18)
            Key b = [Grown(seed, 18)]
            Key c = 1
            m[a] = 1
            m[b] = 2
            m[c] = 3
            m[a] = 4
            return m.Count + (m[a] ?? 0) + (m[b] ?? 0)
        }

        int Marked(string seed) {
            mut m = Map<Mark, string>()
            m[Named(1, Grown(seed, 18))] = "a"
            m[Named(1, Grown(seed, 18))] = Grown("x", 18)
            m[Mark(1)] = "b"
            mut n = 0
            for k, v in m {
                n = n + v.Bytes.Count / 262144 + k.N
            }

            return n + m.Count
        }

        int Chained(string seed) {
            mut m = Map<Chain, int>()
            m[Chain(Grown(seed, 18), Chain(Grown("r", 18), null))] = 1
            m[Chain(Grown(seed, 18), Chain(Grown("r", 18), null))] = 2
            m[Chain(Grown(seed, 18), null)] = 3
            return m.Count + (m[Chain(Grown(seed, 18), null)] ?? 0)
        }

        int Shaped(string seed) {
            mut m = Map<Shape, string>()
            Shape a = Dot(Grown(seed, 18))
            Shape b = Dot(Grown(seed, 18))
            Shape c = Pen(Grown(seed, 18))
            Shape d = Pen(Grown(seed, 18))
            m[a] = "a"
            m[b] = Grown("y", 18)
            m[c] = "c"
            m[d] = "d"
            m.Remove(c)
            return m.Count + (m[a] ?? "").Bytes.Count / 262144
        }

        int Kept(string seed) {
            mut m = Map<Animal, int>()
            Animal a = Animal(Grown(seed, 18))
            Animal b = Dog(Grown(seed, 18), Grown("t", 18))
            Animal c = Dog(Grown(seed, 18), Grown("t", 18))
            m[a] = 1
            m[b] = 2
            m[c] = 3
            mut other = m
            other.Clear()
            return m.Count + (m[b] ?? 0) + other.Count
        }

        int Many(int n) {
            mut m = Map<Mark, string>()
            for i in 0..<n {
                m[Named(i, "n{i}")] = "v{i}"
            }

            return m.Count + (m[Named(n - 1, "n{n - 1}")] ?? "").Bytes.Count
        }

        mut round = 0
        mut kept = 0
        while round < 300 {
            kept = kept + Placed("a") + Listed("b") + Chosen("c") + Marked("d") + Chained("e") + Shaped("f") + Kept("g")
            round = round + 1
        }

        print(kept)
        print(Many(5000))

        """;

    /// <summary>
    /// T33, T19, T27, R1: a program stage 1 builds that makes values of <c>data</c> types with <c>T.Make</c> lets go of every string, list and
    /// instance they hold once, under the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/> holds it for strings, each value holding strings of 256 KiB:
    /// a copy whose source goes (<c>Rows</c>), one of a generic type that holds instances, one of them dropped (<c>Boxes</c>), one of fields a
    /// call makes (<c>Made</c>), a <c>with</c> and the value of a <c>??</c> that give a type parameter its type (<c>Given</c>), and a function
    /// with a limit that reads its type and passes each item on (<c>Measured</c>). This compiler's program of it prints the same line.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_value_it_made_of_the_fields_of_a_type_once()
    {
        List<string> printed = ["exit 0", "out: 4800"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(Makes, name, runtime));
        }

        var compilation = Builder.Compile(SourceText.FromString("makes.kz", Makes), [], ListTests.Bytes(), testBuild: true);
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-makes"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_value_it_made_of_the_fields_of_a_type_once"/>.</summary>
    private const string Makes = """
        data Pair<A, B>(A First, B Second)

        data Row(string Name, List<string> Tags, string? Note)

        data Small(int X, int Y)

        class Box(string Id) {
            pub string Show() => Id
        }

        interface Shape {
            int Area()
        }

        class Square(string Id) : Shape {
            pub int Area() => Id.Bytes.Count / 262144
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        T Copied<T>(T value) => T.Make(f => f.Get(value))

        T Filled<T>(string seed) => T.Make(f => Grown("{seed}{f.Name}", 17))

        T Same<T>(T value) => value

        int Weight<T: Shape>(T item) => item.Area()

        int Measured<T: Shape>(List<T> items) {
            mut n = 0
            for x in items {
                n = n + (match T.Kind {
                    TypeKind.Class => Weight(x)
                    else => 0
                })
            }

            return n
        }

        data Names(string A, string B)

        int Rows(string seed) {
            mut row = Row(Grown(seed, 18), [Grown("t", 18), "x"], null)
            copy = Copied(row)
            row = Row("z", [], Grown("n", 18))
            other = Copied(row)
            return copy.Name.Bytes.Count / 262144 + copy.Tags.Count + (other.Note ?? "").Bytes.Count / 262144
        }

        int Boxes(string seed) {
            pair = Copied(Pair(Box(Grown(seed, 18)), [Box(Grown("b", 18))]))
            Copied(pair)
            return pair.First.Show().Bytes.Count / 262144 + pair.Second.Count
        }

        int Made(string seed) {
            names = Filled<Names>(seed)
            small = Copied(Small(1, 2))
            return names.A.Bytes.Count / 262144 + names.B.Bytes.Count / 262144 + small.Y
        }

        int Given(string seed, string? none) {
            m = Same(Pair(Grown(seed, 18), 1) with { Second = 3 })
            given = Same(none ?? Grown(seed, 18))
            return m.Second + given.Bytes.Count / 262144
        }

        mut round = 0
        mut kept = 0
        while round < 300 {
            kept = kept + Rows("a") + Boxes("b") + Made("c") + Given("d", null) + Measured([Square(Grown("e", 18)), Square(Grown("f", 18))])
            round = round + 1
        }

        print(kept)

        """;

    /// <summary>
    /// M5, M6, D16, R1: a program stage 1 builds whose <c>mut</c> methods of <c>data</c> types lose the place <c>this</c> is while they use
    /// what they read from it lets go of every block once, under the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/> holds it for strings, each value holding strings of 256
    /// KiB. Through the instance that holds the value, a call gives its field another value while a hole's text of a field (<c>Mix</c>),
    /// the whole value a method without <c>mut</c> was called on (<c>Is</c>), a list a <c>for</c> walks (<c>Walk</c>), a value known not
    /// null passed to a function (<c>Read</c>), a value <c>with</c> copies (<c>Set</c>) and the block a path from <c>this</c> passes
    /// (<c>Run</c>) are in use, and an argument
    /// gives an instance another instance after the receiver's place in the first was found (<c>Turn</c>); <c>Tag</c> is a field of the
    /// body with its value, in a block. This compiler's program is run under both beside it, and prints the same (issue 888).
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_block_a_mut_method_read_once()
    {
        List<string> printed = ["exit 0", "out: 262144 262145 262146 1", "out: 262144 262145 262146 1", "out: 262144 262145 262146 1", "out: 12297"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(MutMethods, name, runtime));
            var compilation = Builder.Compile(SourceText.FromString("mut-methods.kz", MutMethods), [], runtime, testBuild: true);
            Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-mut-methods-" + name))));
        }
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_block_a_mut_method_read_once"/>.</summary>
    private const string MutMethods = """
        data Page(int N, string S, List<string> Lines) {
            pub mut void Mix(Shop shop) {
                S = "{S}-{Replaced(shop)}"
                N = N + 1
            }

            pub mut bool Ask(Shop shop, string t) => Is(shop, t)

            pub bool Is(Shop shop, string t) {
                Replaced(shop)
                return S == t && Lines.Count == 2
            }

            pub mut int Walk(Shop shop) {
                mut n = 0
                for line in Lines {
                    Replaced(shop)
                    n = n + line.Bytes.Count
                }

                return n
            }

            pub mut int Turn(int k) {
                N = N + k
                S = "{S}{k}"
                return N
            }
        }

        class Shop(mut Page Item)

        data Leaf(string S) {
            pub mut void Grow(Tree tree) {
                S = "{S}+"
                tree.Item = Wrap(Leaf(Grown("w", 18)), null)
                S = "{S}*"
            }
        }

        data Wrap(Leaf In, Wrap? Rest) {
            pub string Tag = "{In.S}t"

            pub mut void Run(Tree tree) {
                In.Grow(tree)
                In.S = "{In.S}."
            }
        }

        class Tree(mut Wrap Item)

        data Word(int N, string? T) {
            pub mut int Read(Desk desk) {
                if T != null {
                    return Both(T, desk)
                }

                return 0
            }
        }

        class Desk(mut Word Item)

        data Note(string T, int K)

        data Sheet(Note In) {
            pub mut Note Set(Binder binding) {
                return In with { K = Rebound(binding) }
            }
        }

        class Binder(mut Sheet Item)

        class Outer(mut Shop In)

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        string Replaced(Shop shop) {
            shop.Item = Page(9, Grown("r", 18), [Grown("q", 18)])
            return "c"
        }

        int Both(string t, Desk desk) {
            desk.Item = Word(0, Grown("v", 18))
            return t.Bytes.Count
        }

        int Rebound(Binder binding) {
            binding.Item = Sheet(Note(Grown("y", 18), 0))
            return 7
        }

        int Swapped(Outer outer) {
            outer.In = Shop(Page(20, Grown("k", 18), List<string>()))
            return 2
        }

        Page Made(string seed) => Page(1, Grown(seed, 18), [Grown("l", 18), "m"])

        mut round = 0
        mut kept = 0
        while round < 300 {
            shop = Shop(Made("a"))
            shop.Item.Mix(shop)
            kept = kept + shop.Item.S.Bytes.Count - 262144 + shop.Item.N
            shop.Item = Made("b")
            if shop.Item.Ask(shop, Grown("b", 18)) {
                kept = kept + 1
            }

            shop.Item = Made("d")
            kept = kept + shop.Item.Walk(shop) - 262144
            outer = Outer(Shop(Made("e")))
            outer.In.Item.Turn(Swapped(outer))
            kept = kept + outer.In.Item.N
            tree = Tree(Wrap(Leaf(Grown("f", 18)), null))
            tree.Item.Run(tree)
            kept = kept + tree.Item.In.S.Bytes.Count - 262144 + tree.Item.Tag.Bytes.Count - 262144
            desk = Desk(Word(1, Grown("g", 18)))
            kept = kept + desk.Item.Read(desk) - 262144
            binder = Binder(Sheet(Note(Grown("x", 18), 1)))
            note = binder.Item.Set(binder)
            kept = kept + note.T.Bytes.Count - 262144 + note.K - 7
            mut page = Made("h")
            copy = page
            page.Turn(round % 7)
            turned = page.Turn(1)
            kept = kept + turned + copy.S.Bytes.Count - 262144
            if round % 100 == 0 {
                print("{shop.Item.S.Bytes.Count} {tree.Item.In.S.Bytes.Count} {page.S.Bytes.Count} {copy.N}")
            }

            round = round + 1
        }

        print(kept)

        """;

    /// <summary>
    /// K7, K14, R1: a program stage 1 builds whose class declares its fields in its body, each given by its value, lets go of every block
    /// once, under the fenced allocator and behind the count, as
    /// <see cref="A_program_stage_1_builds_lets_go_of_every_string_it_made_once"/> holds it for strings, each string of 256 KiB. A call
    /// gives a field of the body another value while a hole's text of it (<c>Mix</c>), a list a <c>for</c> walks (<c>Walk</c>), a value
    /// known not null passed to a function (<c>Read</c>) and a field of an instance the field holds (<c>Turn</c>) are in use; a field's
    /// value reads the field before it and the primary constructor's (<c>First</c>, <c>Second</c>), and a method gives <c>this</c>
    /// (<c>Me</c>); a <c>static</c> method assigns the field its argument was read from, and the string of a <c>static</c> field, held
    /// for ever, over a string that was made (<c>Stamp</c>); a constructor of the body assigns a field the string it was given and one it
    /// made, a <c>mut</c> one over the value it assigned before, and is run by another with a string made for its argument, then changes
    /// the field again (<c>Page</c>); a property gives a string it made, after a call that assigns the field a hole beside it reads
    /// (<c>Fresh</c>), a field's string (<c>Held</c>), and a list whose item is read at a position another property gives, which
    /// assigns that list's field (<c>Rows</c>, <c>Late</c>). This compiler's program prints the same under both.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_field_of_a_class_s_body_once()
    {
        List<string> printed = ["exit 0", "out: 262144 1 true", "out: 262144 1 true", "out: 262144 1 true", "out: 300"];
        foreach (var (name, runtime) in new[] { ("fenced", ListTests.Fenced), ("counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(ClassBody, name, runtime));
            var compilation = Builder.Compile(SourceText.FromString("class-body.kz", ClassBody), [], runtime, testBuild: true);
            Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program!, "kurz-class-body-" + name))));
        }
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_field_of_a_class_s_body_once"/>.</summary>
    private const string ClassBody = """
        class Diary {
            pub mut List<string> Lines = [Grown("a", 18), "b"]
            pub mut string Name = Grown("n", 18)
            string First = "{Name}f"
            mut string? Note = Grown("o", 18)
            static string seal = "s"
            pub mut string Mark = seal

            pub static int Stamp(string t, Diary diary) {
                diary.Name = Grown("y", 18)
                diary.Mark = Grown("m", 1)
                diary.Mark = seal
                return t.Bytes.Count + seal.Bytes.Count
            }

            pub int Mix() {
                text = "{Name}-{Renamed()}"
                return text.Bytes.Count
            }

            pub string Renamed() {
                Name = Grown("z", 18)
                return "c"
            }

            pub int Walk() {
                mut n = 0
                for line in Lines {
                    this.Swap()
                    n = n + line.Bytes.Count
                }

                return n
            }

            void Swap() {
                Lines = [Grown("q", 18)]
            }

            pub int Read() {
                if Note != null {
                    return Both(Note, this)
                }

                return 0
            }

            pub void Forget() {
                Note = Grown("w", 18)
            }

            pub int Kept() => First.Bytes.Count

            pub Diary Me() => this

            pub string Fresh => "{Renamed()}{Name}"

            pub string Held => Name

            pub List<string> Rows => Lines

            pub int Reads() {
                text = "{Name}{Fresh}{Held}{Fresh}"
                return text.Bytes.Count + Both(Held, this) + Rows[Late].Bytes.Count - 4 * 262144
            }

            int Late => Dropped()

            int Dropped() {
                Lines = [Grown("d", 18)]
                return 0
            }
        }

        class Desk(mut Diary Item) {
            pub mut Diary Second = Item

            pub int Turn() => Two(Second.Name, this)
        }

        class Page {
            pub string Head
            pub mut string Text
            pub List<string> Tags

            pub Page(string head, int times) {
                Head = head
                Text = Grown("t", times)
                Text = "{Text}{Head}"
                Tags = [head, Text]
                if times > 17 {
                    return
                }

                Text = head
            }

            pub Page(int times) : this(Grown("p", 18), times) {
                Text = "{Text}!"
            }
        }

        string Grown(string seed, int times) {
            mut s = seed
            for i in 0..<times {
                s = "{s}{s}"
            }

            return s
        }

        int Both(string t, Diary diary) {
            diary.Forget()
            return t.Bytes.Count
        }

        int Two(string t, Desk desk) {
            desk.Item = Diary()
            desk.Second = desk.Item
            return t.Bytes.Count
        }

        mut round = 0
        mut kept = 0
        while round < 60 {
            diary = Diary()
            kept = kept + diary.Mix() - 262144
            kept = kept + diary.Me().Walk() - 262144
            kept = kept + diary.Read() - 262144
            kept = kept + diary.Kept() - 262144
            kept = kept + diary.Reads() - 2 * 262144 - 2 + diary.Held.Bytes.Count - 262144
            kept = kept + Diary.Stamp(diary.Name, diary) - 262145 + diary.Mark.Bytes.Count
            desk = Desk(Diary())
            kept = kept + desk.Turn() - 262144
            page = Page(18)
            kept = kept + page.Text.Bytes.Count - 524289 + Page(page.Head, 3).Text.Bytes.Count - page.Tags[0].Bytes.Count
            if round % 20 == 0 {
                print("{diary.Name.Bytes.Count} {diary.Lines.Count} {desk.Second == desk.Item}")
            }

            round = round + 1
        }

        print(kept)

        """;

    /// <summary>
    /// R1, R15, X16: raw memory and a string appended to in place in a program stage 1 builds, each block let go of once, under the fenced
    /// allocator and behind the count of <see cref="ListTests.Bytes"/>: a string and a list built by <c>FromRaw</c> from the block
    /// <c>Allocate</c> gave, assigned over, kept by another value and returned; a pointer into a string and into a list read before an
    /// append that moves the block, and read again from the value after it; a string appended to in its block, to a block another value
    /// holds, which that value keeps, and by pieces that hold its own bytes; a loop that leaves such an append behind, and a
    /// <c>return</c> out of a <c>raw</c> block, which lets go of what the block holds; this compiler's program of it prints the same lines.
    /// </summary>
    [Fact]
    public void A_program_stage_1_builds_lets_go_of_every_block_raw_memory_gave_it_once()
    {
        List<string> printed = ["exit 0", "out: ab", "out: abc", "out: abcabcabc", "out: abab", "out: [7, 8]", "out: 7", "out: 9", "out: 97", "out: 120", "out: 3000"];
        foreach (var (name, runtime) in new[] { ("raw-fenced", ListTests.Fenced), ("raw-counted", ListTests.Bytes()) })
        {
            Assert.Equal(printed, BuiltByStage1(RawMemory, name, runtime, "--allow", "raw"));
        }

        var compilation = Builder.Compile(SourceText.FromString("raw.kz", RawMemory), ["raw"], ListTests.Bytes(), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        Assert.Equal(printed, Ran(Toolchain.Run(stage1.Toolchain.Build(compilation.Program, "kurz-raw"))));
    }

    /// <summary>The program of <see cref="A_program_stage_1_builds_lets_go_of_every_block_raw_memory_gave_it_once"/>.</summary>
    private const string RawMemory = """
        string Text(int count, byte letter) {
            raw {
                p = string.Allocate(count)
                for i in 0..<count {
                    p[i] = letter
                }

                held = "{letter}held"
                if held.Bytes.Count > 0 {
                    return string.FromRaw(p, count)
                }
            }

            return ""
        }

        List<byte> Items(int count) {
            mut made = Bytes()
            raw {
                p = List<byte>.Allocate(count)
                for i in 0..<count {
                    p[i] = 7
                }

                made = List<byte>.FromRaw(p, count)
            }

            return made
        }

        mut s = "a"
        s = "{s}b"
        kept = s
        s = "{s}c"
        print(kept)
        print(s)
        s = "{s}{s}{s}"
        print(s)
        mut twice = "{kept}"
        twice = "{twice}{kept}"
        print(twice)

        raw {
            q = List<int>.Allocate(2)
            q[0] = 7
            *(q + 1) = 8
            mut xs = List<int>.FromRaw(q, 2)
            print(xs)
            before = xs.Pointer
            print(*before)
            xs.Add(9)
            after = xs.Pointer
            print(after[2])
            mut w = "{kept}x"
            start = w.Pointer
            print(*start)
            w = "{w}{w}"
            moved = w.Pointer
            print(moved[5])
        }

        mut round = 0
        mut total = 0
        while round < 600 {
            mut t = Text(70000, 120)
            t = "{t}y"
            u = t
            t = "{t}{u}"
            if t != u && u.Bytes.Count == 70001 && t.Bytes.Count == 140002 {
                total = total + 1
            }

            mut b = Items(70000)
            c = b
            raw {
                first = b.Pointer
                total = total + int(*first) - 6
                b.Add(1)
                again = b.Pointer
                total = total + int(again[70000])
            }

            if b.Count == 70001 && c.Count == 70000 {
                total = total + 1
            }

            raw {
                none = string.FromRaw(string.Allocate(70000), 0)
                total = total + none.Bytes.Count + 1
            }

            round = round + 1
        }

        print(total)
        """;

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

    /// <summary>
    /// Stage 1's build of a program, with the runtime given, a test build, and its run as <see cref="Run"/> runs a case: its exit code
    /// and the lines of both its streams, or stage 1's failure to build it. The runtime's IR is the module of
    /// <see cref="Command.RuntimeHarness"/> built with that runtime, as <c>kurz runtime-ir</c> writes it, under the head of its file.
    /// </summary>
    private List<string> BuiltByStage1(string text, string name, CheckedRuntime runtime, params string[] allow) => BuiltByStage1(text, name, runtime, "0", allow);

    /// <summary>As the form without it, the program run with <c>KURZ_TRACE</c> set to <paramref name="trace"/>, or taken away where it is null, so that the trace is on.</summary>
    private List<string> BuiltByStage1(string text, string name, CheckedRuntime runtime, string? trace, string[] allow)
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-" + name);
        Directory.CreateDirectory(directory);
        try
        {
            var harness = Command.Harness(runtime, testBuild: true).Program!;
            var newline = harness.Ir.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            var head = string.Concat(File.ReadAllLines(stage1.TestIr).Take(4).Select(l => l + newline)) + $"; types: {string.Join(' ', harness.Types)}{newline}";
            var runtimeIr = Path.Combine(directory, "runtime.ll");
            File.WriteAllText(runtimeIr, head + Command.WithoutMain(harness.Ir));
            File.WriteAllText(Path.Combine(directory, "program.kz"), text);
            var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", "program.kz", "--runtime", runtimeIr, .. allow, "-o", executable], directory, BuildLimit);
            if (built != 0)
            {
                return [$"stage 1 did not build it: exit {built}", .. Toolchain.Lines(refused)];
            }

            return Ran(Toolchain.Run(executable, trace));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Stage 1 joins its module to a runtime's text that names no object, the first form of <c>kurz runtime-ir</c>, and links it to the object
    /// a text names, the second form's (section 2, the owner, 2026-12-13, issue 763, comment 7682210617, "Compile once, link"): both
    /// programs of one file run as this compiler's program of it, the trace below the error line included, which on Linux names the frames
    /// of the program's function and of <c>main</c> at their lines, read from the line tables of stage 1's module (section 6).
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
            Assert.Equal(theirs, Stage1Run(stage1.TestIr, "linked"));
            Assert.Equal("err: error: divide-by-zero at program.kz:7", theirs.Single(l => l.StartsWith("err: error: ", StringComparison.Ordinal)));
            Assert.Equal(OperatingSystem.IsLinux(), theirs.Contains("err:   at Down in program.kz:7") && theirs.Contains("err:   at main in program.kz:13"));
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Stage 1 refuses, before clang links it, an object that is not the one the runtime's text names: the line <c>; object:</c> names the
    /// SHA-256 of the object's bytes, which stage 1 compares before each link, as rustc refuses a crate another release of it built
    /// (E0514; assumed: the digest and its check, Q2 of the reading of pull request 816's round at its default, issue 39, comment
    /// 7689935930, which the owner's answer to its Q1, comment 7690979429, did not decide). A release build's object written to the path a test
    /// build's text names is refused so, and an object that is gone; the positive control, the text's own object, builds the program.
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
        var (code, written, error) = CommandTests.KurzWithin(OwnTestsLimit, "test", Path.Combine(CorpusTests.Root, Stage1.SourcePath));
        var lines = Toolchain.Lines(written);
        Assert.Equal("", error);
        Assert.NotEmpty(lines);
        Assert.Matches("^([1-9][0-9]*) tests: \\1 passed, 0 failed, 0 not run$", lines[^1]);
        Assert.Equal(0, code);
    }

    /// <summary>
    /// Section 2 (issue 763): <c>stage1 ir</c> writes the IR of the module stage 1 makes of a program, nothing joined or linked to it,
    /// which is what <c>stage1 build</c> hands clang where the runtime's text names an object; it refuses a command line without a file,
    /// without <c>--runtime</c>, without <c>-o</c> or with a <c>--folder</c> that has no name or a <c>--std</c> that names no file with its usage, and a text <c>kurz runtime-ir</c> did not write with the lines of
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
            string[][] lacking = [["ir", "--runtime", stage1.TestIr, "-o", output], ["ir", "program.kz", "-o", output], ["ir", "program.kz", "--runtime", stage1.TestIr], ["ir", "--folder", "=program.kz", "program.kz", "--runtime", stage1.TestIr, "-o", output], ["ir", "program.kz", "--runtime", stage1.TestIr, "-o", output, "--std"]];
            foreach (var words in lacking)
            {
                var (code, written, error) = Processes.Capture(stage1.Executable, words, directory, CheckLimit);
                Assert.Equal((1, ""), (code, written));
                Assert.Contains(Toolchain.Lines(error), l => l.EndsWith("stage1 ir [--release] [--allow <grant>]... [--std <std.kz>] [--folder <name>=<file.kz>]... <file.kz>... --runtime <runtime.ll> -o <file.ll>", StringComparison.Ordinal));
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
    /// F5, F10 (issue 904): the files <c>stage1 build</c> is given are one program: a function stands in another file than its call, the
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
    /// Section 2 (issue 763): stage 1 reads its own source whole, so that it can build itself; a construct its source takes up that
    /// stage 1 does not read, or an error it finds there, fails this test with the line where stage 1 stopped.
    /// </summary>
    [Fact]
    public void Stage_1_reads_its_own_source_whole()
    {
        // `ir` and not `check`, which reads each file it is given as a program of its own
        var output = Path.Combine(stage1.Toolchain.Directory, "stage1-source.ll");
        try
        {
            var (code, written, error) = Processes.Capture(stage1.Executable, ["ir", .. Stage1.Files(), "--runtime", stage1.TestIr, "-o", output], CorpusDirectory, CheckLimit);
            Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not read its own source whole: exit {code}, {written}{error}");
        }
        finally
        {
            File.Delete(output);
        }
    }

    /// <summary>
    /// F10 (issue 763): stage 1 reads each file of <c>runtime/</c> whole, <c>runtime/common/</c> with the files of each target as its folder
    /// <c>sys</c> and, as its folder <c>std</c>, the first lines of the functions of <c>std/std.kz</c> with empty bodies, since stage 1 does
    /// not read that file whole; a construct a file takes up that stage 1 does not read fails this test with the line where it stopped.
    /// </summary>
    [Fact]
    public void Stage_1_reads_every_file_of_the_runtime_with_the_folders_it_uses()
    {
        string Runtime(params string[] parts) => Path.Combine([CorpusTests.Root, "runtime", .. parts]);
        var std = Path.Combine(stage1.Toolchain.Directory, "stage1-std.kz");
        try
        {
            var heads = File.ReadAllLines(Path.Combine(CorpusTests.Root, "std", "std.kz")).Select(StdHead).ToList();
            Assert.InRange(heads.Count(h => h.Length > 0), 100, int.MaxValue);
            // a line feed after each line on every system, since stage 1 reads no carriage return outside a string and a comment
            File.WriteAllText(std, string.Join("\n", heads) + "\n");
            string[] grants = ["--allow", "raw", "--allow", "native"];
            foreach (var system in (string[])["linux", "windows"])
            {
                foreach (var processor in (string[])["x86-64", "arm64"])
                {
                    string[] sys = [Runtime(system, $"{system}.kz"), Runtime(system, processor, $"{processor}.kz")];
                    string[] folders = [.. sys.SelectMany(f => (string[])["--folder", $"sys={f}"]), "--folder", $"std={std}"];
                    foreach (var file in (string[])[.. sys, Runtime("common", "runtime.kz")])
                    {
                        string[] words = ["check", .. grants, .. file.EndsWith("runtime.kz", StringComparison.Ordinal) ? folders : [], "--runtime", stage1.TestIr, file];
                        var (code, written, error) = Processes.Capture(stage1.Executable, words, CorpusDirectory, CheckLimit);
                        Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not read {file} for {system} on {processor}: exit {code}, {written}{error}");
                    }
                }
            }
        }
        finally
        {
            File.Delete(std);
        }
    }

    /// <summary>
    /// W1 (issue 763): stage 1 checks <c>std/std.kz</c> as the standard library, <c>--library</c>, with the files of each target as its
    /// folder <c>sys</c>, up to the heading of its <c>retry</c>, whose template and that of <c>every</c> after it stage 1 reads in a program alone; the
    /// control is the same text checked as a program, which declares a generic function of the library beside its own. It is read with the runtime text of
    /// this machine and with that text as a machine of 64-bit Arm has it, whose assembler has no Intel syntax, by which stage 1 tells Arm.
    /// </summary>
    [Fact]
    public void Stage_1_reads_the_standard_library_up_to_its_retry()
    {
        string Runtime(params string[] parts) => Path.Combine([CorpusTests.Root, "runtime", .. parts]);
        var head = Path.Combine(stage1.Toolchain.Directory, "stage1-std-head.kz");
        var arm = Path.Combine(stage1.Toolchain.Directory, "stage1-std-arm.ll");
        try
        {
            var lines = File.ReadAllLines(Path.Combine(CorpusTests.Root, "std", "std.kz"));
            var read = Array.FindIndex(lines, l => l.StartsWith("// ---- retry (", StringComparison.Ordinal));
            Assert.InRange(read, 15_000, lines.Length);
            Assert.Equal(["retry", "every"], lines.Skip(read).Select(l => Regex.Match(l, @"^keyword (\w+)")).Where(m => m.Success).Select(m => m.Groups[1].Value));
            // a line feed after each line on every system, since stage 1 reads no carriage return outside a string and a comment
            File.WriteAllText(head, string.Join("\n", lines.Take(read)) + "\n");
            const string intel = "module asm \".intel_syntax ";
            var text = File.ReadAllText(stage1.TestIr);
            Assert.Equal(RuntimeInformation.ProcessArchitecture != Architecture.Arm64, text.Contains(intel, StringComparison.Ordinal));
            File.WriteAllText(arm, text.Replace(intel, "module asm \".other_syntax ", StringComparison.Ordinal));
            foreach (var system in (string[])["linux", "windows"])
            {
                foreach (var processor in (string[])["x86-64", "arm64"])
                {
                    var runtime = processor == "arm64" ? arm : stage1.TestIr;
                    string[] words = ["--allow", "raw", "--allow", "native", "--allow", "keywords", "--folder", $"sys={Runtime(system, $"{system}.kz")}", "--folder", $"sys={Runtime(system, processor, $"{processor}.kz")}", "--runtime", runtime, head];
                    var (code, written, error) = Processes.Capture(stage1.Executable, ["check", "--library", .. words], CorpusDirectory, CheckLimit);
                    Assert.True((code, written, error) == (0, "", ""), $"stage 1 does not read the standard library for {system} on {processor}: exit {code}, {written}{error}");
                    var (refused, _, reason) = Processes.Capture(stage1.Executable, ["check", .. words], CorpusDirectory, CheckLimit);
                    Assert.Equal(1, refused);
                    Assert.Contains(": not supported: a generic function or type beside another declaration of its name", reason, StringComparison.Ordinal);
                }
            }

            // the switch is `check`'s alone, once
            foreach (var words in (string[][])[["check", "--library", "--library", "--runtime", stage1.TestIr, head], ["ir", "--library", head, "--runtime", stage1.TestIr, "-o", head + ".ll"]])
            {
                var (code, _, error) = Processes.Capture(stage1.Executable, words, CorpusDirectory, CheckLimit);
                Assert.Equal(1, code);
                Assert.StartsWith("usage: stage1 build", error);
            }
        }
        finally
        {
            File.Delete(head);
            File.Delete(arm);
        }
    }

    /// <summary>The line of a <c>pub</c> function of <c>std/</c> with an empty body, or the <c>data</c> type a line declares a type by, else an
    /// empty line, so that each stands at its own line.</summary>
    private static string StdHead(string line)
    {
        var type = Regex.Match(line, @"^pub (?:data|enum|class|union) (\w+)");
        if (type.Success)
        {
            return $"data {type.Groups[1].Value}(int A)";
        }

        var function = Regex.Match(line, @"^(pub (?!data |enum |class |union |interface |flags )[^={]*\))(?: => .*| \{)$");
        return function.Success ? $"{function.Groups[1].Value} {{ }}" : "";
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
    /// Section 2 (issue 763): stage 1 builds its own source into stage 2, and for that source and for every corpus case stage 1 reads,
    /// stage 2's <c>ir</c> gives what stage 1's gives, its exit code, its lines on standard error and the IR it wrote, byte for byte, as
    /// GCC's bootstrap runs a comparison test of its stage 2 and stage 3 compilers, of their object files (GCC's installation manual,
    /// "Building a native compiler"); a difference names the
    /// case and the first line that differs (<see cref="IrDifference"/>), and the compare ends within <see cref="CompareBudget"/>. The
    /// files are compared on as many threads as the machine has processors, each writing its IR into files of its own, as Rust's
    /// compiletest hands its tests to libtest, which runs them on one thread per processor (<c>std::thread::available_parallelism</c>,
    /// unless <c>RUST_TEST_THREADS</c> names a count); the differences are listed in the order of the files.
    /// <see cref="SelfHostTestsAlone"/> runs it, while no other test does.
    /// </summary>
    internal void CompareStages()
    {
        var cases = CorpusTests.CaseFiles();
        var tests = cases.Where(c => CorpusTests.ReadCase(c).Header.Tests).ToHashSet(StringComparer.Ordinal);
        var verdicts = Check(cases.Where(c => !tests.Contains(c)).ToList(), []);
        var read = verdicts.Where(v => v.Value.Construct is null).Select(v => Path.Combine(CorpusDirectory, v.Key)).Order(StringComparer.Ordinal).ToList();
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage2");
        Directory.CreateDirectory(directory);
        try
        {
            var clock = Stopwatch.StartNew();
            var stage2 = Path.Combine(directory, OperatingSystem.IsWindows() ? "stage2.exe" : "stage2");
            var (built, _, refused) = Processes.Capture(stage1.Executable, ["build", .. Stage1.Files(), "--runtime", stage1.TestIr, "-o", stage2], directory, BuildLimit);
            Assert.True(built == 0, $"stage 1 did not build its own source into stage 2: exit {built}\n{refused}");
            List<string> Ir(string compiler, string[] files, string[] allow, string name)
            {
                var written = Path.Combine(directory, name);
                File.Delete(written);
                var (code, _, error) = Processes.Capture(compiler, ["ir", .. files, "--runtime", stage1.TestIr, .. allow, "-o", written], CorpusDirectory, CheckLimit);
                List<string> lines = [$"exit {code}", .. Toolchain.Lines(error), .. File.Exists(written) ? Toolchain.Lines(File.ReadAllText(written)) : []];
                File.Delete(written);
                return lines;
            }

            string[][] programs = [[.. Stage1.Files()], .. read.Select(c => new[] { c })];
            var differences = new string?[programs.Length];
            Parallel.For(0, programs.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, i =>
            {
                string[] allow = i == 0 ? [] : [.. Std, .. Allow(programs[i][0])];
                differences[i] = IrDifference(i == 0 ? Stage1.SourcePath : programs[i][0], Ir(stage1.Executable, programs[i], allow, $"stage1-{i}.ll"), Ir(stage2, programs[i], allow, $"stage2-{i}.ll"));
            });
            var failures = differences.OfType<string>().ToList();
            clock.Stop();
            output.WriteLine($"stage 2 built and its IR compared with stage 1's for its own source and {read.Count} corpus cases in {clock.Elapsed.TotalSeconds:F1} s");
            Assert.True(failures.Count == 0, $"stage 2 writes other IR than stage 1 for {failures.Count} files:\n{string.Join("\n", failures.Take(10))}");
            Assert.True(read.Count >= FloorHere, $"the compare read {read.Count} corpus cases, under the floor of {FloorHere}");
            Assert.True(clock.Elapsed < CompareBudget, $"the compare took {clock.Elapsed.TotalSeconds:F1} s, past its budget of {CompareBudget.TotalSeconds:F0} s");
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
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
    /// Q5: null where the two verdicts are one; else the case, both verdicts, the first line in which they differ and how many lines each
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

    /// <summary>Q1, Q5: null where stage 1 reads at least the floor of cases; else the count, the cases and the floor.</summary>
    internal static string? BelowFloor(int handled, int floor, int cases) =>
        handled >= floor ? null : $"stage 1 reads {handled} of the {cases} corpus cases, under its floor of {floor}";

    /// <summary>
    /// Q3: runs the cases in the order given, the first whatever <paramref name="elapsed"/> says and each further one while it says less than
    /// the budget; how many ran.
    /// </summary>
    internal static int WithinBudget(IReadOnlyList<string> cases, TimeSpan budget, Func<TimeSpan> elapsed, Action<string> run)
    {
        var ran = 0;
        foreach (var relativePath in cases)
        {
            if (ran > 0 && elapsed() >= budget)
            {
                break;
            }

            run(relativePath);
            ran++;
        }

        return ran;
    }

    /// <summary>
    /// Q3, Q8: the cases in the build each one's header names, in their order, and then <paramref name="others"/>, those of them the other
    /// build holds, in the other build, in the same order, each pass through <see cref="WithinBudget"/> on the one clock, so that where the
    /// budget runs short a case keeps the build its header names alone, the test build where its header names none (assumed: the order, and
    /// so the reading of "the test build alone where Q3 needs it"); how many cases each build ran.
    /// </summary>
    internal static (int Header, int Other) BothBuilds(IReadOnlyList<string> cases, IReadOnlyList<string> others, TimeSpan budget, Func<TimeSpan> elapsed, Action<string> headerBuild, Action<string> otherBuild)
    {
        var first = WithinBudget(cases, budget, elapsed, headerBuild);
        return (first, WithinBudget(others, budget, elapsed, otherBuild));
    }

    /// <summary>
    /// Stage 1's <c>check</c> of the cases, a chunk of paths of one set of grants (<see cref="Allow"/>) at a time, in the corpus directory, so that its lines name a case by its path
    /// there; a case it writes no line for reads clean. A check that ends otherwise than with 0 and no line or 1 and a line for each case it
    /// stopped at, a line in neither form and a line of a case it was not given are failures, and the chunk's cases get no verdict.
    /// On x86-64 Linux it runs under a stack limit of 832 KiB, so that a recursion that overflows the main thread's stack on Windows, 1 MiB,
    /// is red here too (issue 958): the same code takes more there. A build that needed 836 KiB here passed on Windows, one that needed 1004
    /// overflowed.
    /// </summary>
    private Dictionary<string, Checked> Check(IReadOnlyList<string> cases, List<string?> failures)
    {
        var verdicts = new Dictionary<string, Checked>(StringComparer.Ordinal);
        foreach (var chunk in cases.GroupBy(c => string.Join(' ', Allow(c)), StringComparer.Ordinal).SelectMany(g => g.Chunk(Chunk)))
        {
            string[] words = ["check", "--runtime", stage1.TestIr, .. Std, .. Allow(chunk[0]), .. chunk];
            var (code, written, error) = OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64
                ? Processes.Capture("/bin/sh", ["-c", "ulimit -s 832 && exec \"$@\"", "sh", stage1.Executable, .. words], CorpusDirectory, CheckLimit)
                : Processes.Capture(stage1.Executable, words, CorpusDirectory, CheckLimit);
            var lines = Toolchain.Lines(error);
            var found = new Dictionary<string, Checked>(StringComparer.Ordinal);
            var sound = code is 0 or 1 && (code == 0) == (lines.Count == 0) && written.Length == 0;
            foreach (var line in sound ? lines : [])
            {
                var notSupported = Regex.Match(line, NotSupportedForm);
                var match = notSupported.Success ? notSupported : Regex.Match(line, ErrorForm);
                var file = match.Groups["file"].Value;
                if (!match.Success || !chunk.Contains(file, StringComparer.Ordinal) || found.ContainsKey(file))
                {
                    sound = false;
                    break;
                }

                var number = int.Parse(match.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
                found[file] = notSupported.Success ? new Checked(null, number, match.Groups["text"].Value) : new Checked(match.Groups["id"].Value, number, null);
            }

            if (!sound)
            {
                failures.Add($"stage 1's check of the {chunk.Length} cases from {chunk[0]} to {chunk[^1]} ended with the exit code {code}, "
                    + $"its lines out of their form:\n{error}{written}");
                continue;
            }

            foreach (var relativePath in chunk)
            {
                verdicts[relativePath] = found.TryGetValue(relativePath, out var verdict) ? verdict : new Checked(null, 0, null);
            }
        }

        return verdicts;
    }

    /// <summary>W1: the option that hands stage 1 the source of <c>std/</c>, whose types of the prelude a case may name.</summary>
    private static readonly string[] Std = ["--std", Path.Combine(CorpusTests.Root, "std", "std.kz")];

    /// <summary>R7: the grants a case's header names, each as an option <c>--allow</c> of stage 1's command, which reads no header.</summary>
    private static string[] Allow(string relativePath) =>
        [.. CorpusTests.ReadCase(relativePath).Header.Grants.SelectMany(g => new[] { "--allow", g })];

    private static List<string> Of(Checked verdict) => verdict.Id is { } id ? [$"error {id} at {verdict.Line}"] : ["builds"];

    /// <summary>This compiler's verdict on a case, read as a build reads it (W1): its front end's errors, or else its checker's.</summary>
    private static List<string> CSharpVerdict(string relativePath)
    {
        var (header, tree, frontEnd) = CorpusTests.ReadCase(relativePath);
        var diagnostics = frontEnd;
        if (!frontEnd.HasErrors)
        {
            diagnostics = new DiagnosticBag();
            Checker.Check(tree, diagnostics, header.Grants, CorpusTests.StdChecker.Value);
        }

        var said = diagnostics.Sorted.Where(d => d.Kind != DiagnosticKind.Warning)
            .Select(d => d.IsError ? $"error {d.Id} at {d.Line}" : $"not supported at {d.Line}").ToList();
        return said.Count > 0 ? said : ["builds"];
    }

    private static List<string> HeaderVerdict(CaseHeader header) =>
        header.Expectation == Expectation.Error && !CorpusTests.BuildIds.Contains(header.ErrorId!) ? [$"error {header.ErrorId} at {header.ErrorLine}"] : ["builds"];

    /// <summary>
    /// What the header says a case's run gives: its exit code, its lines of output and, for an exception, its error line, for
    /// <c>not-char-boundary</c> that line ending in a colon with the line of the cut's position after it, whose number the header does not name
    /// (X10, as <see cref="RunTests"/> holds it), and for <c>thrown</c>, for <c>invalid-input</c> and for a <c>deadlock</c> that names its loop
    /// that line ending in a colon with the thrown value's, the bound's or the loop's text after it, which the header does not name (O6, U40,
    /// U63, as <see cref="RunTests"/> holds it); a <c>deadlock</c> that more than one call kept out closes has the count of the calls at its
    /// place before the colon and the further places after it (U22, <see cref="RunTests.KeptOut"/>), and an <c>index-out-of-range</c> of a
    /// <c>TextBuilder</c>'s negative count that count on the line after it (X15, <see cref="RunTests.CapacityLines"/>).
    /// </summary>
    private static List<string> RunVerdict(string relativePath, CaseHeader header) =>
    [
        $"exit {(header.Expectation == Expectation.Throws ? 1 : 0)}",
        .. header.OutputLines.Select(l => "out: " + l),
        .. header.Expectation != Expectation.Throws ? Array.Empty<string>()
            : header.ErrorId == ErrorIds.NotCharBoundary ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", Cut]
            : RunTests.KeptOut.TryGetValue(relativePath, out var kept) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}{kept.Calls}:", .. kept.Under.Length > 0 ? [UnderText] : Array.Empty<string>()]
            : RunTests.CapacityLines.TryGetValue(relativePath, out var negative) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", "err: " + negative]
            : header.ErrorId is ErrorIds.Thrown or ErrorIds.InvalidInput || RunTests.NamesALoop(header) ? [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}:", UnderText]
            : [$"err: error: {header.ErrorId} at {relativePath}:{header.ErrorLine}"],
    ];

    /// <summary>The line of a cut's position (X10) as <see cref="RunVerdict"/> and <see cref="Cuts"/> write it, its number left out.</summary>
    private const string Cut = "err: byte <n> is inside a code point";

    /// <summary>The lines under such an error line (O6, U40, U63) as <see cref="RunVerdict"/> and <see cref="Cuts"/> write them, one line for all.</summary>
    private const string UnderText = "err: <the text under the error line>";

    /// <summary>
    /// The index of a run's error line of a thrown value (O6), a bound of zero or less (U40), a loop of waits (U63) or more than one call kept
    /// out (U22), the line its text follows, or -1 where the run has none.
    /// </summary>
    private static int TextAt(List<string> run) => run.FindIndex(l => Regex.IsMatch(l, $"^err: error: ({ErrorIds.Thrown}|{ErrorIds.InvalidInput}|deadlock) at .*:$"));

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
    /// Stage 1's build of a case, a release where <paramref name="release"/> says so, and the run of the program with the trace of the calls
    /// off (<see cref="RunOf"/>): its exit code and the lines of both its streams, or stage 1's failure to build it.
    /// </summary>
    private List<string> Run(string relativePath, CaseHeader header, bool release)
    {
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-" + Name(relativePath));
        Directory.CreateDirectory(directory);
        try
        {
            var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            string[] arguments = ["build", .. release ? ["--release"] : Array.Empty<string>(), relativePath, "--runtime", release ? stage1.ReleaseIr : stage1.TestIr, .. Std, .. Allow(relativePath), "-o", executable];
            var (built, _, refused) = Processes.Capture(stage1.Executable, arguments, CorpusDirectory, BuildLimit);
            if (built != 0)
            {
                return [$"stage 1 did not build it: exit {built}", .. Toolchain.Lines(refused)];
            }

            return RunOf(relativePath, header, executable);
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>
    /// Q8: this compiler's program of a case in a test build, or a release where <paramref name="release"/> says so, built from the file
    /// stage 1 builds, and its run as <see cref="Run"/> runs stage 1's: its exit code and the lines of both its streams, or the lines of a
    /// build this compiler refuses.
    /// </summary>
    private List<string> ThisCompilersRun(string relativePath, CaseHeader header, bool release)
    {
        var source = SourceText.FromBytes(relativePath, File.ReadAllBytes(Path.Combine(CorpusDirectory, relativePath)), out var invalid)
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
    /// E3, U35: the run of a case's program with the trace of the calls off, on one thread where the case's <c>threads: 1</c> line asks for it, and
    /// with the log line of a crash left out where its <c>rules:</c> line names a rule of a crash, and, in a case that names its loop of waits
    /// (U63), the ID of each chain, which a thread draws at random (U17), as one word, all three as <see cref="RunTests"/> runs a case.
    /// </summary>
    private static List<string> RunOf(string relativePath, CaseHeader header, string executable)
    {
        var (code, written, error) = header.OneThread ? Toolchain.Run(executable, "0", "1") : Toolchain.Run(executable);
        var run = Ran((code, written, RunTests.LeftOut(error, header.Rules, RunTests.CutCallees.Contains(relativePath))));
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
