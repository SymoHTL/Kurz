using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Corpus;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y13: what a run of <c>kurz test</c> on case files builds each with: the kind of build, the line tables, the CPU, whether a lint fails a build, the seed of the tests of a file with no header, the count of builds and runs at once, and what it
/// picks and how it writes.
/// </summary>
public sealed record CaseOptions(bool Release, bool Lines, Cpu Cpu, bool Fatal, ulong Seed, int Jobs, TestOptions Tests);

/// <summary> The case files of <c>kurz test</c> (chapter 20, Y13): each <c>.kz</c> file of a folder, or one file named alone, whose header
/// is the one chapter 0 gives the corpus (<see cref="CaseHeader"/>), built and run in a directory of its own and held to what its header
/// says. The verdict on a run (<see cref="Ended"/>, <see cref="Tested"/>) is the one the compiler's own suite holds the corpus to, so that
/// a case has one meaning. A file with no header runs its <c>test</c> blocks, and a folder inside the folder that holds <c>project.kz</c>
/// is one program, whose tests run (proposed: the defaults).
/// </summary>
public static partial class CaseRunner
{
    /// <summary>
    /// The first line of a file that is a case: <c>// expect:</c>, or a misspelt word before that colon, whose header is then a failure and
    /// no program without one; a comment that starts with the word and no colon is a comment.
    /// </summary>
    [GeneratedRegex(@"^// expect[a-z]*:")]
    private static partial Regex HeaderStart();

    /// <summary>One test the run counts: its entry, its result, and the text of its block, null for one that is counted alone, left out by the options.</summary>
    private sealed record Outcome(TestEntry Entry, TestResult? Result, string? Block, ulong Seed, bool LeftOut = false)
    {
        /// <summary>Y15: what the start that computed the file's values for the run wrote on its two streams, for the run's standard error (proposed).</summary>
        public string Said { get; init; } = string.Empty;

        /// <summary>Y20: the snapshots of the file, on the first outcome of its tests, whose texts the run stores after the last file (proposed).</summary>
        public Snapshots? Snapshots { get; init; }
    }

    /// <summary>
    /// E3, U24: the log line of an actor's crash on standard error, a line in P7's layout at <c>Error</c> with the span of P8, the actor's
    /// type and, where the crash carries one, its chain, and the branch of the chain where it is not the first (U17), before the category
    /// <c>Kurz.Actor</c>; found wherever it starts, since the runtime
    /// writes a text too long to stand beside its error line in a call of its own, so that another thread's crash line can land before that line's end (issue K765).
    /// </summary>
    [GeneratedRegex(@"[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3}Z Error [^{:\s]+(?:\{chain=[0-9a-f]{32}(?: branch=[0-9a-f]{16})?\})?: Kurz\.Actor: [^\n]*\n")]
    private static partial Regex CrashLine();

    /// <summary> U63: the chain ID that ends a line of the text of layer 3's <c>deadlock</c>, <c> in chain </c> and 32 lowercase
    /// hexadecimal digits, and the branch behind it where it is not the chain's first, <c> branch </c> and 16 digits (U17), at the end of a
    /// line or, in that text quoted in a crash's words, before the two characters <c>\n</c> that end its line there or the quote that
    /// closes it (U61, U62).
    /// </summary>
    [GeneratedRegex(@" in chain [0-9a-f]{32}( branch [0-9a-f]{16})?(?=$|\\n|"")", RegexOptions.Multiline)]
    private static partial Regex ChainId();

    /// <summary>
    /// U63: <paramref name="error"/> with each chain ID that <see cref="ChainId"/> finds, which differs on every run, read as the one
    /// placeholder <c> in chain &lt;chain&gt;</c>, and a branch behind it as <c> branch &lt;branch&gt;</c>; an ID of another length or with an
    /// uppercase digit stays, so that the case fails.
    /// </summary>
    public static string Chains(string error) => ChainId().Replace(error, id => id.Groups[1].Success ? " in chain <chain> branch <branch>" : " in chain <chain>");

    /// <summary>
    /// E3: what a case wrote on standard error, <paramref name="written"/>, with the log line of each crash left out where the <c>rules:</c>
    /// line of its <paramref name="header"/> names a rule of a crash, U19 to U34, the rules of <c>attempt</c>, U46 to U50, U71 and U72, or the crash of a
    /// statement of a <c>parallel</c> block, Z7, or its stop at the deadline of a <c>within</c> block, Z15, whose <c>call-timeout</c> an
    /// <c>attempt</c> takes as a crash, and whole in every other case, where such a line is a crash the case does not show (E3,
    /// assumed there: the fix of T3 of the reading of issue 39, which named U19 to U24, the rules of a crash at that
    /// head, the policy and its block, U25 to U34, <c>attempt</c>, U46 to U50, Z7 and Z15 having come since). A case of a keyword whose
    /// template crashes an actor or an <c>attempt</c>, the job of <c>every</c> or the runs of <c>retry</c>, names such a rule beside the
    /// keyword's own, U24 or U46, since the keyword's rule, J14 or J15, leaves the crash line in. A case that expects <c>call-timeout</c>
    /// and names none of these rules has the line of a crash by <c>call-timeout</c> left out, and no other crash's: its deadline ends the callee's wait too (U37), whose thread
    /// can be the faster one (issue K1373).
    /// </summary>
    public static string LeftOut(string written, CaseHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        return LeftOut(written, header.Rules, header.ErrorId == "call-timeout");
    }

    /// <summary>The same by the rules and by whether the case expects <c>call-timeout</c>, <paramref name="cuts"/>.</summary>
    public static string LeftOut(string written, IReadOnlyList<string> rules, bool cuts = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules.Any(r => r is "Z7" or "Z15" || (r[0] == 'U' && int.TryParse(r.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is (>= 19 and <= 34) or (>= 46 and <= 50) or 71 or 72))
            ? CrashLine().Replace(written, string.Empty) : cuts ? CrashLine().Replace(written, line => ByDeadline(line.Value) ? string.Empty : line.Value) : written;
    }

    /// <summary>
    /// U24: whether the log line of a crash, <paramref name="line"/>, names <c>call-timeout</c>: the id stands behind the first
    /// <c> crashed: </c> of what follows the category, so that a thrown text with the same words names another.
    /// </summary>
    private static bool ByDeadline(string line) =>
        line.Split(": Kurz.Actor: ")[1].Split(" crashed: ") is [_, var id, ..] && id.StartsWith("call-timeout at ", StringComparison.Ordinal);

    /// <summary>
    /// U63, U64: whether the case expects a <c>deadlock</c> whose text names its loop, whose chain IDs its header writes as
    /// <c>&lt;chain&gt;</c> (chapter 0): one of U63, or of U64 but for one that names U22 too, a loop that a call an actor's start keeps out
    /// closes, whose error names that call's place and no loop.
    /// </summary>
    public static bool NamesALoop(CaseHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        return header.ErrorId == "deadlock" && (header.Rules.Contains("U63") || (header.Rules.Contains("U64") && !header.Rules.Contains("U22")));
    }

    /// <summary>The name a <c>// system:</c> line has for this machine's system, null where it has none (chapter 0).</summary>
    public static string? HostSystem => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : null;

    /// <summary>The lines of a program's output: each ends in a line feed, so the text's last piece is empty and dropped.</summary>
    private static string[] Lines(string text)
    {
        var pieces = text.Split('\n');
        return pieces[^1].Length == 0 ? pieces[..^1] : pieces;
    }

    /// <summary>
    /// Chapter 0: what is wrong with a run of a case that expects an output or a run-time error, in the words of its failure (Y13), empty
    /// where it did what its header says: the first line of standard output that is not the header's; then, for an output, the exit code 0
    /// and nothing on standard error; for <c>throws</c>, the exit code 1 and the error line of its id at its line of <paramref name="file"/>
    /// first on standard error, what follows the place, the text under the line and the trace held by no header. <paramref name="error"/>
    /// comes with a crash's log line taken out where the header's rules ask for it (<see cref="LeftOut"/>).
    /// </summary>
    public static IReadOnlyList<string> Ended(CaseHeader header, string file, int code, string output, string error)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(error);
        List<string> words = [];
        if (Unlike(header, NamesALoop(header) ? Chains(output) : output) is { } line)
        {
            words.Add(line);
        }

        if (header.Expectation == Expectation.Output)
        {
            if (code != 0)
            {
                words.Add(string.Create(CultureInfo.InvariantCulture, $"expected exit code 0, got {code}"));
            }

            if (error.Length > 0)
            {
                words.Add("expected nothing on standard error, got:");
                words.AddRange(Lines(error).Select(l => "    " + l));
            }

            return words;
        }

        var expected = string.Create(CultureInfo.InvariantCulture, $"error: {header.ErrorId} at {file}:{header.ErrorLine}");
        var first = Lines(error).FirstOrDefault() ?? string.Empty;
        if (!first.StartsWith(expected, StringComparison.Ordinal) || (first.Length > expected.Length && first[expected.Length] is not (':' or ' ')))
        {
            words.Add($"expected {expected["error: ".Length..]}, got {(first.Length == 0 ? "nothing on standard error" : first)}");
        }

        if (code != 1)
        {
            words.Add(string.Create(CultureInfo.InvariantCulture, $"expected exit code 1, got {code}"));
        }

        return words;
    }

    /// <summary>
    /// Y2, Y3, chapter 0: what is wrong with a run of a case marked <c>// command: test</c>, in the words of its failure, empty where the
    /// text the run wrote, <paramref name="written"/>, is the header's lines; where the header says <c>throws</c>, the words under the first
    /// <c>FAILED</c> line name its id and its line of <paramref name="file"/>; and the exit code is 1 where the case throws or its lines hold
    /// a skipped test's, since a skip fails a run that has no <c>--allow-skips</c>, which no header names (Y3; chapter 12, assumed there),
    /// else 0.
    /// </summary>
    public static IReadOnlyList<string> Tested(CaseHeader header, string file, int code, string written)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(written);
        List<string> words = [];
        if (Unlike(header, NamesALoop(header) ? Chains(written) : written) is { } unlike)
        {
            words.Add(unlike);
        }

        if (header.Expectation == Expectation.Throws)
        {
            var lines = Lines(written);
            var failed = Array.FindIndex(lines, l => l.EndsWith(" ... FAILED (seed 0)", StringComparison.Ordinal)); // Y11, chapter 0: the seed 0
            var under = failed >= 0 && failed + 1 < lines.Length ? lines[failed + 1] : string.Empty;
            var place = string.Create(CultureInfo.InvariantCulture, $"at {file}:{header.ErrorLine}");
            if (!under.StartsWith($"    {header.ErrorId} ", StringComparison.Ordinal) || !under.EndsWith(" " + place, StringComparison.Ordinal))
            {
                words.Add($"expected {header.ErrorId} {place} under a failed test, got {(under.Length == 0 ? "no failed test" : under.Trim())}");
            }
        }

        var skipped = header.OutputLines.Any(l => l.StartsWith("test ", StringComparison.Ordinal) && l.Contains(" ... skipped (", StringComparison.Ordinal));
        var expected = header.Expectation == Expectation.Throws || skipped ? 1 : 0;
        if (code != expected)
        {
            words.Add(string.Create(CultureInfo.InvariantCulture, $"expected exit code {expected}, got {code}"));
        }

        return words;
    }

    /// <summary>The first line of <paramref name="output"/> that is not the header's, in the words of a failure; null where every line is.</summary>
    private static string? Unlike(CaseHeader header, string output)
    {
        var got = Lines(output);
        for (var i = 0; i < Math.Max(got.Length, header.OutputLines.Count); i++)
        {
            var expected = i < header.OutputLines.Count ? $"\"{header.OutputLines[i]}\"" : "the end of the output";
            var written = i < got.Length ? $"\"{got[i]}\"" : "the end of the output";
            if (expected != written)
            {
                return string.Create(CultureInfo.InvariantCulture, $"output line {i + 1}: expected {expected}, got {written}");
            }
        }

        return null;
    }

    /// <summary>
    /// Whether <c>kurz test</c> reads what the command line named as case files: a folder without <c>project.kz</c>, or a file whose first
    /// line starts a header; a file that cannot be read is no case, and the build of the program says why.
    /// </summary>
    public static bool Reads(ProgramPath program)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (program.Folder)
        {
            return Directory.Exists(program.Name) && !File.Exists(Path.Combine(program.Name, ProgramPath.ProjectFile));
        }

        try
        {
            using var reader = new StreamReader(program.Path, Encoding.UTF8);
            return IsCase(reader.ReadLine() ?? string.Empty);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsCase(string text) => HeaderStart().IsMatch(text);

    /// <summary>
    /// The <c>.kz</c> files of the folder and of the folders inside it, to any depth, and each folder inside it that holds
    /// <c>project.kz</c>, whose files are one program, by their paths in the folder with <c>/</c> on every system, in the order of the code
    /// points; no name that starts with a dot, and no folder a link names, whose files stand elsewhere (proposed).
    /// </summary>
    internal static List<string> Files(string folder)
    {
        var found = new List<string>();
        var left = new Stack<string>([string.Empty]);
        while (left.TryPop(out var inside))
        {
            foreach (var entry in new DirectoryInfo(Path.Combine(folder, inside)).EnumerateFileSystemInfos().Where(e => !e.Name.StartsWith('.')))
            {
                var name = inside.Length == 0 ? entry.Name : $"{inside}/{entry.Name}";
                if (entry is DirectoryInfo && entry.LinkTarget is null && !File.Exists(Path.Combine(entry.FullName, ProgramPath.ProjectFile)))
                {
                    left.Push(name);
                }
                else if (entry is DirectoryInfo ? entry.LinkTarget is null : name.EndsWith(".kz", StringComparison.Ordinal))
                {
                    found.Add(name);
                }
            }
        }

        found.Sort((a, b) => Encoding.UTF8.GetBytes(a).AsSpan().SequenceCompareTo(Encoding.UTF8.GetBytes(b))); // UTF-8 keeps the order of the code points
        return found;
    }

    /// <summary>
    /// Runs the cases that <paramref name="program"/> names (<see cref="Reads"/>), at most <see cref="CaseOptions.Jobs"/> built or run at
    /// once, and writes the block or the event of each in the order of <see cref="Files"/>, then the counts or the summary's event. The exit
    /// code: 0 where at least one test ran, none failed, none was skipped, or <c>--allow-skips</c> is given, each tag the options name stands at a
    /// test (<see cref="TestRunner.Unmatched"/>) and each text of <c>--accept</c> was stored, else 1. Each case is built
    /// in a directory of its own in <paramref name="place"/>, which goes when the case ended.
    /// </summary>
    public static int Write(ProgramPath program, CaseOptions options, CheckedRuntime runtime, Clang clang, string place, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        List<string> files;
        try
        {
            files = program.Folder ? Files(program.Name) : [program.Path];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.Write($"error: the folder cannot be read\n  note: {e.Message}\n  help: name a folder that can be read\n");
            return 1;
        }

        if (files.Count == 0)
        {
            error.Write($"error: no case in the folder\n  note: {program.Name} holds no .kz file and no {ProgramPath.ProjectFile}\n  help: put a case file in the folder, or a {ProgramPath.ProjectFile} beside the files of a program\n");
            return 1;
        }

        var clock = Stopwatch.StartNew();
        var seen = new List<Outcome>();
        try
        {
            TestRunner.Dispatch(files.Count, options.Jobs, i =>
            {
                var directory = Path.Combine(place, i.ToString(CultureInfo.InvariantCulture));
                Directory.CreateDirectory(directory);
                try
                {
                    return Of(program, files[i], options, runtime, clang, directory);
                }
                catch (Exception e) when (e is ToolchainException or InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
                {
                    return [Failed(Entry(files[i]), ["the case cannot be built or run:", .. Lines(e.Message).Select(l => "    " + l)], 0)];
                }
                finally
                {
                    Removed(directory);
                }
            }, (_, outcomes) =>
            {
                foreach (var one in outcomes)
                {
                    seen.Add(one);
                    error.Write(one.Said);
                    if (options.Tests.Json)
                    {
                        Command.Write(output, one.Result is { } result ? TestRunner.Event(one.Entry, result, one.Seed) : string.Empty);
                    }
                    else
                    {
                        Command.Write(output, one.Block ?? string.Empty);
                    }
                }
            });
        }
        catch (IOException e) // the output refused a block, and it takes no counts either
        {
            error.Write($"error: the run of the tests ended before its last test\n  note: {e.Message}\n  help: check where standard output is sent\n");
            return 1;
        }

        var passed = seen.Count(o => o.Result is { Passed: true });
        var skipped = seen.Count(o => o.Result?.Skip is not null);
        var failed = seen.Count(o => o.Result is { Failed: true });
        var unmatched = TestRunner.Unmatched(seen.Select(o => o.Entry).ToList(), options.Tests);
        var none = passed + skipped + failed == 0;
        var stored = seen.Select(o => o.Snapshots?.Store()).OfType<(string Said, int Written, bool Failed)>().ToList();
        error.Write(string.Concat(stored.Select(s => s.Said)) + (options.Tests.Accept ? Snapshots.Counted(stored.Sum(s => s.Written), options.Seed) : string.Empty));
        var code = failed == 0 && !stored.Any(s => s.Failed) && (skipped == 0 || options.Tests.AllowSkips) && !none && unmatched is null ? 0 : 1;
        var summary = TestRunner.Summary(seen.Count, passed, failed);
        var counts = options.Tests.Json ? TestRunner.Event("summary", program.Name, code == 0 ? "passed" : "failed", clock.ElapsedMilliseconds, options.Seed, summary[..^1]) : summary;
        var counted = Command.Written(output, error, counts, "; the run of the tests had ended");
        var kept = seen.Count(o => !o.LeftOut);
        error.Write(unmatched ?? (none ? $"error: no case of {program.Name} runs here\n  note: {(kept == seen.Count ? "each is" : string.Create(CultureInfo.InvariantCulture, $"the options leave {seen.Count - kept} out, and the rest are"))} for another system or another kind of build\n" : string.Empty));
        return counted ? code : 1;
    }

    internal static void Removed(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a file the system still holds goes with the place
        }
    }

    /// <summary>The entry of a case, named by its path as a Kurz string is written, at the line 1, where its header starts.</summary>
    private static TestEntry Entry(string name) =>
        new($"\"{name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"", 1, TestRunner.DefaultBound, name, [], null);

    private static Outcome Failed(TestEntry entry, IReadOnlyList<string> words, long ms)
    {
        var result = new TestResult(false, words, string.Empty, string.Empty, ms);
        return new Outcome(entry, result, $"test {entry.Written} ... FAILED\n{string.Concat(words.Select(w => w.Length == 0 ? "\n" : "    " + w + "\n"))}", 0);
    }

    private static Outcome Ran(TestEntry entry, IReadOnlyList<string> words, long ms) =>
        words.Count > 0 ? Failed(entry, words, ms) : new Outcome(entry, new TestResult(true, [], string.Empty, string.Empty, ms), $"test {entry.Written} ... ok\n", 0);

    private static Outcome NotRun(TestEntry entry, string why) => new(entry, null, $"test {entry.Written} ... not run ({why})\n", 0);

    /// <summary>What the file or the folder <paramref name="name"/> gives: the one outcome of a case, or one of each test of a file with no header.</summary>
    private static Outcome[] Of(ProgramPath program, string name, CaseOptions options, CheckedRuntime runtime, Clang clang, string directory)
    {
        var joined = Path.Combine(program.Name, name);
        var path = !program.Folder ? program.Path
            : joined.Length > program.Name.Length + name.Length ? $"{program.Name}/{name}" : joined; // the separator the join puts in is `/`, since a command that repeats a run is pasted into a shell, and a shell of Unix on Windows drops a `\`
        var entry = Entry(name);
        if (Directory.Exists(path))
        {
            using var problems = new StringWriter { NewLine = "\n" };
            return new ProgramPath(path, true) { Shown = name }.Read(problems) is { } files
                ? Blocks(files, name, path, options, runtime, clang, directory, inFolder: false)
                : [Failed(entry, ["the program cannot be read:", .. Lines(problems.ToString()).Select(l => "    " + l)], 0)];
        }

        var bytes = File.ReadAllBytes(path);
        var source = SourceText.FromBytes(name, bytes, out var invalid)?.From(path);
        if (source is null)
        {
            return [Failed(entry, [invalid!.At(name)], 0)];
        }

        if (!IsCase(source.Text))
        {
            return Blocks(source, name, path, options, runtime, clang, directory, inFolder: true);
        }

        if (!options.Tests.Picks(entry))
        {
            return [new Outcome(entry, null, null, 0, LeftOut: true)];
        }

        if (CaseHeader.Parse(source.Text, out var problem, corpus: false) is not { } header)
        {
            return [Failed(entry, [$"the header cannot be read: {problem}"], 0)];
        }

        if (header.Build is { } kind && kind != (options.Release ? BuildKind.Release : BuildKind.Test))
        {
            return [NotRun(entry, $"build: {(kind == BuildKind.Release ? "release" : "test")}")];
        }

        var ended = Case(header, entry, SourceText.FromBytes(Named(header, Path.GetFullPath(path), name), bytes, out _)!.From(path), options, runtime, clang, directory);
        // R7: the grants of a program are those its `project.kz` gives, and a folder of case files has no such file, so a case has none, and
        // its `// allow:` line, which the runner of the corpus reads, is a comment here (assumed there), which a case that fails is told
        return ended.Result is { Passed: false } wrong && header.Grants.Count > 0
            ? [Failed(entry, [.. wrong.Words, $"the line `// allow: {string.Join(' ', header.Grants)}` grants nothing outside the corpus: a grant is one of the package's `{ProgramPath.ProjectFile}`"], wrong.Ms)]
            : [ended];
    }

    /// <summary>
    /// The name a case's file goes by in its program, as the lines of its header name a place: the longest end of its path, on whole
    /// names, that one of the header's lines holds before a colon, as a case of the corpus names its path from the corpus wherever the
    /// command names a folder inside it, else <paramref name="name"/> (proposed).
    /// </summary>
    internal static string Named(CaseHeader header, string path, string name)
    {
        ArgumentNullException.ThrowIfNull(header);
        var segments = path.Split(['/', Path.DirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return Enumerable.Range(0, segments.Length).Select(i => string.Join('/', segments[i..]))
            .FirstOrDefault(end => header.OutputLines.Any(l => l.Contains($" {end}:", StringComparison.Ordinal) || l.StartsWith($"{end}:", StringComparison.Ordinal))) ?? name;
    }

    /// <summary>A case built as its header says and, where its system is this one, run and held to it (chapter 0).</summary>
    private static Outcome Case(CaseHeader header, TestEntry entry, SourceText source, CaseOptions options, CheckedRuntime runtime, Clang clang, string directory)
    {
        var clock = Stopwatch.StartNew();
        // Y11, chapter 0: a case runs with the seed 0, and one marked `// threads: 1` with its ready actors first in, first out
        var compilation = Builder.Compile(source, [], runtime, testBuild: !options.Release, options.Lines, () => options.Cpu, header.Tests, seed: 0, ordered: header.OneThread);
        IReadOnlyList<Diagnostic> refused = Refusals(compilation, options.Fatal);
        var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
        if (refused.Count == 0 && compilation.Program is { } program && (header.Expectation != Expectation.Error || header.ErrorId == ErrorIds.AsmRefused))
        {
            try
            {
                Builder.Build(program, clang, directory, executable);
            }
            catch (AsmRefusedException e)
            {
                refused = e.Refused;
            }
        }

        if (header.Expectation == Expectation.Error)
        {
            return Ran(entry, Refused(header, source, refused, compilation.NoTest), clock.ElapsedMilliseconds); // read by the build alone, on every system
        }

        if (refused.Count > 0 || compilation.Program is null)
        {
            return Failed(entry, compilation.NoTest ? ["the case runs its tests and holds none"] : ["the program does not compile:", .. refused.Select(d => "    " + d.At(source))], clock.ElapsedMilliseconds);
        }

        if (header.RunsOn is { } system && system != HostSystem)
        {
            return NotRun(entry, $"system: {system}"); // built, so that a build that fails is seen on every system
        }

        var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = null, ["KURZ_LOG"] = null, ["KURZ_THREADS"] = header.OneThread ? "1" : null };
        if (header.Tests)
        {
            using var text = new StringWriter();
            var ended = TestRunner.Write(executable, compilation.Program.Tests, source.Name, 0, 1, directory, environment, TestOptions.None, text,
                result => result with { Error = LeftOut(result.Error, header) }, values: compilation.Program.RunValues, snapshots: new Snapshots(source, compilation.Program.Snapshots, accept: false, null, directory));
            return Ran(entry, Tested(header, source.Name, ended, text.ToString()), clock.ElapsedMilliseconds);
        }

        var run = Processes.Bounded(executable, [], directory, TimeSpan.FromTicks(TestRunner.DefaultBound / 100), environment, whole: true);
        return run.Answered
            ? Ran(entry, Ended(header, source.Name, run.Code, run.Output, LeftOut(run.Error, header) + run.Note), clock.ElapsedMilliseconds)
            : Failed(entry, [$"timed out after {TestRunner.DurationText(TestRunner.DefaultBound)}"], clock.ElapsedMilliseconds);
    }

    /// <summary>
    /// The diagnostics that keep a program from its build: its errors, what is <c>not supported</c>, and its lints where <paramref name="fatal"/>
    /// holds (E8), those of the lines before <paramref name="first"/> left out, which another build of the same lines says (Y19).
    /// </summary>
    internal static List<Diagnostic> Refusals(Compilation compilation, bool fatal, int first = 0) => compilation.Diagnostics.Sorted
        .Where(d => d.Kind != DiagnosticKind.Warning || (fatal && d.Line >= first)).Select(d => d.Kind == DiagnosticKind.Warning ? Diagnostic.Error(d.Id, d.Line, d.Message) : d).ToList();

    /// <summary>Chapter 0: what is wrong with a case that expects a compile error, empty where it is the one error the build gives.</summary>
    private static IReadOnlyList<string> Refused(CaseHeader header, SourceText source, IReadOnlyList<Diagnostic> refused, bool noTest) =>
        refused.Count == 1 && refused[0].IsError && (refused[0].Id, refused[0].Line) == (header.ErrorId, header.ErrorLine) ? []
            : [string.Create(CultureInfo.InvariantCulture, $"expected: error {header.ErrorId} at {header.ErrorLine}"),
                .. refused.Count > 0 ? refused.Select(d => "got: " + d.At(source)) : [noTest ? "got: the case runs its tests and holds none" : "got: the program compiles"]];

    /// <summary>
    /// The tests of a file with no header, or of a folder with <c>project.kz</c>, as <c>kurz test</c> of it alone runs them, in the
    /// caller's directory and under the run's seed, each named after its file, <c>test math.kz: "adds"</c>, which is what
    /// <c>--filter</c> reads; its values for the run are computed first, by a start of its program (Y15), whose failure is the failure of the
    /// file; a file with no test in it either is a failure, so that no file of the folder is passed over (proposed). The samples of the
    /// documentation follow its tests, each named after its own file (Y19), and a file of samples alone has tests.
    /// </summary>
    private static Outcome[] Blocks(SourceText source, string name, string path, CaseOptions options, CheckedRuntime runtime, Clang clang, string directory, bool inFolder)
    {
        var compilation = Builder.Compile(source, source.Grants, runtime, testBuild: !options.Release, options.Lines, () => options.Cpu, tests: true, options.Seed);
        var refused = Refusals(compilation, options.Fatal);
        var samples = DocSamples.Of(source, files: true);
        if (refused.Count > 0 || (compilation.Program is null && !(compilation.NoTest && samples.Count > 0)))
        {
            return [Failed(Entry(name), compilation.NoTest && samples.Count == 0
                ? [inFolder ? "the file has no case header and no test" : "the program has no test"]
                : ["the program does not compile:", .. refused.Select(d => "    " + d.At(source)), .. inFolder ? [$"a program of several files needs {ProgramPath.ProjectFile} in its folder"] : Array.Empty<string>()], 0)];
        }

        TestEntry OfFile(TestEntry test) => test with { Name = $"{name}: {test.Name}" };
        List<TestEntry> entries = [.. (compilation.Program?.Tests ?? []).Select(OfFile), .. samples];
        var outcomes = entries.Select(e => new Outcome(e, null, null, options.Seed, LeftOut: true)).ToArray();
        if (entries.Any(options.Tests.Picks))
        {
            var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
            try
            {
                if (compilation.Program is { } program)
                {
                    Builder.Build(program, clang, directory, executable, 1, t => options.Tests.Picks(OfFile(t)));
                }
            }
            catch (AsmRefusedException e)
            {
                return [Failed(Entry(name), ["the program does not compile:", .. e.Refused.Select(d => "    " + d.At(source))], 0)];
            }

            var environment = new Dictionary<string, string?>();
            using var start = TestRunner.Computed(executable, compilation.Program?.RunValues, entries, options.Tests.Picks, source.Name, options.Seed, null, environment);
            if (start?.Failed is not null)
            {
                // Y15: the tests of this file alone do not run; they count among those not run, and the file is the one failure (proposed)
                return [Failed(Entry(name), Lines(start.Said + start.Notes("no test of the file", options.Tests.Again(path), options.Seed)), 0), .. outcomes];
            }

            var snapshots = new Snapshots(source, compilation.Program?.Snapshots ?? [], options.Tests.Accept, options.Tests.Again(path), directory);
            TestRunner.Run(executable, entries, source.Name, options.Seed, 1, null, start?.Environment ?? environment,
                (i, result) =>
                {
                    var seen = entries[i].Inputs ? TestRunner.Repeated(result, entries[i].Name[(name.Length + 2)..], options.Seed, options.Tests, path) : result; // `math.kz: adds` without its file
                    outcomes[i] = new Outcome(entries[i], seen, TestRunner.Block(entries[i].Sample is null ? entries[i] with { Written = $"{name}: {entries[i].Written}" } : entries[i], seen, options.Seed), options.Seed);
                }, options.Tests.Picks,
                new DocSamples(source, runtime, clang, options, directory), snapshots, new GeneratedInputs(options.Tests.Inputs));
            outcomes[0] = outcomes[0] with { Said = start?.Said ?? string.Empty, Snapshots = snapshots };
        }

        return outcomes;
    }
}
