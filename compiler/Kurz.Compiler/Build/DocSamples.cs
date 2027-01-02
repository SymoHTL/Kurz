using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;

namespace Kurz.Compiler.Build;

/// <summary>
/// Y19: a fenced block of a comment of documentation that <c>kurz test</c> builds: the file that holds it, the line of its opening fence
/// there, its text, each line without its <c>///</c>, the id its mark <c>error &lt;id&gt;</c> names, null where it has none, and what is wrong
/// with its mark, in the words of its failure, null where nothing is.
/// </summary>
public sealed record DocSample(string File, int Line, string Text, string? ErrorId, string? Problem)
{
    /// <summary>What the sample's program calls its one test, in place of a name a <c>test</c> writes: what the comment documents and the line of the fence (proposed, Y19).</summary>
    public required string Name { get; init; }
}

/// <summary>
/// The samples of documentation of <c>kurz test</c> (chapter 20, Y19): it finds the fenced blocks of a program's <c>///</c> comments with no
/// mark of a language or marked <c>kurz</c>, and builds and runs each as a program of its own, the program's declarations and the sample
/// (<see cref="SourceText.With"/>), whose statements are the body of its one test (<see cref="AsTest"/>).
/// Y21: <paramref name="change"/> gives the program with the change of <c>--mutate</c>, and <paramref name="folder"/> the copy its samples run in, null for the caller's directory.
/// </summary>
public sealed class DocSamples(SourceText source, CheckedRuntime runtime, Clang clang, CaseOptions options, string place, Func<ProgramSyntax, ProgramSyntax>? change = null, string? folder = null)
{
    /// <summary>
    /// The samples of <paramref name="source"/>, in the order of its files and lines, as entries of the run. Each is named after what its
    /// comment documents, <c>"Add (line 12)"</c>, after its file too where <paramref name="files"/> holds, <c>shop/math.kz: "Add (line 12)"</c>,
    /// has no tag and no skip, and has the bound of a test that writes none (proposed, Y19).
    /// </summary>
    public static IReadOnlyList<TestEntry> Of(SourceText source, bool files)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Text.Contains("///", StringComparison.Ordinal))
        {
            return [];
        }

        var statements = Parser.Parse(source, new DiagnosticBag()).Statements;
        var found = new List<TestEntry>();
        foreach (var part in source.Files)
        {
            var lexer = new Lexer(source, new DiagnosticBag(), part);
            _ = lexer.Lex();
            var lines = lexer.Documentation;
            for (var first = 0; first < lines.Count;)
            {
                var after = first + 1;
                while (after < lines.Count && lines[after].Line == lines[after - 1].Line + 1)
                {
                    after++;
                }

                var documented = Documented(statements, NextCode(source, part, lines[after - 1].Line));
                foreach (var (line, mark, text, closed) in Fences(lines.Skip(first).Take(after - first).ToList()))
                {
                    if (Sample(part.Name, source.Place(line).Line, mark, text, closed, documented) is { } sample)
                    {
                        var before = files ? part.Name + ": " : string.Empty;
                        found.Add(new TestEntry($"{before}\"{sample.Name}\"", sample.Line, TestRunner.DefaultBound, before + sample.Name, [], null) { File = part.Name, Sample = sample });
                    }
                }

                first = after;
            }
        }

        return found;
    }

    /// <summary>
    /// The sample of a block by the words of its mark, separated by spaces, tabs and commas: none for another language; <c>kurz</c>,
    /// <c>error &lt;id&gt;</c> and both are a sample's, and any other words after them are a mark that fails its block, so that no block
    /// marked for this run is passed over; so does a fence no line of the comment closes, since a line that is no <c>///</c> cuts a block
    /// in two and the checks after it would not run (proposed, Y19).
    /// </summary>
    private static DocSample? Sample(string file, int line, string mark, string text, bool closed, string? documented)
    {
        var words = mark.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
        var misspelt = words.Length > 0 && Misspelt(words[0]);
        var rest = misspelt || words is ["kurz", ..] ? words[1..] : words;
        if (rest.Length == words.Length && words is not ([] or ["error", ..]))
        {
            return null;
        }

        var problem = misspelt ? $"the mark `{words[0]}` is a misspelt `kurz`: write `kurz`, or no mark at all"
            : rest is not ([] or ["error", _]) ? $"the mark `{mark}` is not `kurz`, `error <id>` or `kurz error <id>`"
            : closed ? null : "no line of the comment closes the fence of this sample: each line of a sample starts with `///`, an empty one too";
        var at = string.Create(CultureInfo.InvariantCulture, $"line {line}");
        return new DocSample(file, line, text, problem is null && rest.Length == 2 ? rest[1] : null, problem) { Name = documented is null ? at : $"{documented} ({at})" };
    }

    /// <summary>
    /// Whether a mark's first word is <c>kurz</c> misspelt, which fails its block where the name of another language leaves it out (Y19): the
    /// word in other letters' case, <c>kz</c>, or one letter wrong: changed, missing, added, or two neighbours swapped (assumed: which spellings).
    /// </summary>
    private static bool Misspelt(string word)
    {
        const string Name = "kurz";
        if (word == Name || Math.Abs(word.Length - Name.Length) > 1)
        {
            return word.Equals("kz", StringComparison.OrdinalIgnoreCase);
        }

        // what is left of both words between the letters they start and end with alike
        var written = word.ToLowerInvariant();
        var start = 0;
        while (start < Math.Min(written.Length, Name.Length) && written[start] == Name[start])
        {
            start++;
        }

        var end = 0;
        while (end < Math.Min(written.Length, Name.Length) - start && written[^(end + 1)] == Name[^(end + 1)])
        {
            end++;
        }

        var (has, wants) = (written[start..^end], Name[start..^end]);
        return (has.Length <= 1 && wants.Length <= 1) || (has.Length == 2 && wants.Length == 2 && has[0] == wants[1] && has[1] == wants[0]);
    }

    /// <summary>
    /// The fenced code blocks of one comment, as CommonMark reads them: a line of three or more backticks or tildes, the words after it,
    /// which hold no backtick after a fence of backticks, and the lines to a line of at least as many of the same character alone, or to the
    /// comment's end; each line without the space after its <c>///</c>, and without the spaces and tabs its fence has. A fence stands at any
    /// indentation, so that one inside an item of a list is read, and its end at most three deeper.
    /// </summary>
    private static IEnumerable<(int Line, string Mark, string Text, bool Closed)> Fences(List<(int Line, string Text)> comment)
    {
        for (var i = 0; i < comment.Count; i++)
        {
            var text = Inside(comment[i].Text);
            var indent = Indent(text);
            var fence = indent < text.Length && text[indent] is '`' or '~' ? Leading(text[indent..], text[indent]) : 0;
            if (fence < 3 || (text[indent] == '`' && text[(indent + fence)..].Contains('`', StringComparison.Ordinal)))
            {
                continue;
            }

            var opened = i;
            List<string> held = [];
            for (i++; i < comment.Count && !Closes(Inside(comment[i].Text), text[indent], fence, indent + 3); i++)
            {
                var line = Inside(comment[i].Text);
                held.Add(line[Math.Min(indent, Indent(line))..]);
            }

            yield return (comment[opened].Line, text[(indent + fence)..].Trim(), string.Join('\n', held), i < comment.Count);
        }
    }

    private static string Inside(string comment) => comment.StartsWith(' ') ? comment[1..] : comment;

    private static int Indent(string text) => text.Length - text.TrimStart(' ', '\t').Length;

    private static int Leading(string text, char c)
    {
        var count = 0;
        while (count < text.Length && text[count] == c)
        {
            count++;
        }

        return count;
    }

    private static bool Closes(string line, char c, int fence, int deepest)
    {
        var indent = Indent(line);
        var count = Leading(line[indent..], c);
        return indent <= deepest && count >= fence && line[(indent + count)..].Trim().Length == 0;
    }

    /// <summary>The line of the first text after a comment that is no comment and not empty, 0 where its file ends before one.</summary>
    private static int NextCode(SourceText source, SourcePart part, int line)
    {
        var last = source.LineOf(part.End);
        for (var next = line + 1; next <= last; next++)
        {
            var text = source.Line(next).Trim();
            if (text.Length > 0 && !text.StartsWith("//", StringComparison.Ordinal))
            {
                return next;
            }
        }

        return 0;
    }

    /// <summary>The name of the function, the type or the member that starts at <paramref name="line"/>, a member's after its type's and a dot; null where none does.</summary>
    private static string? Documented(IEnumerable<Statement> statements, int line)
    {
        foreach (var s in statements)
        {
            var name = s switch
            {
                FunctionDeclaration { Inner: { InTest: true } or { OfUse: true } } => null, // F20: of a test, which has no name a sample can take, or of a template at its use
                FunctionDeclaration f when f.Line == line => InnerFunctions.Traced(f.Name),
                FieldDeclaration f when f.Line == line => f.Name,
                ConstructorDeclaration c when c.Line == line => c.Name,
                CacheDeclaration c when c.Line == line => c.Name,
                TypeDeclaration t when t.Line == line => TypeName(t),
                TypeDeclaration t when t.Values.FirstOrDefault(v => v.Line == line) is { } value => $"{t.Name}.{value.Name}",
                TypeDeclaration { Members: { } members } t when Documented(members, line) is { } member => $"{TypeName(t)}.{member}",
                _ => null,
            };
            if (name is not null)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>A type's name, and for an <c>impl</c> block, which has none, the name of the type it is for.</summary>
    private static string TypeName(TypeDeclaration t) => t.Name.Length > 0 ? t.Name : (t.Target as NamedType)?.Name ?? "impl";

    /// <summary>
    /// The program of a sample, from the tree of <see cref="SourceText.With"/>'s text: the program's declarations without its tests and
    /// its values for the run, the sample's declarations beside them, and its other statements as the body of the one test, which
    /// sees what a test of the program sees (proposed, Y19). A <c>test</c> and a <c>per run</c> in a sample are <c>syntax</c>, since the
    /// sample is a test itself.
    /// </summary>
    internal static ProgramSyntax AsTest(ProgramSyntax tree, DocSample sample, int firstLine, DiagnosticBag diagnostics)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var own = tree.Statements.Where(s => s.Line >= firstLine).ToList();
        foreach (var s in own.Where(s => s is TestDeclaration or RunValueDeclaration))
        {
            diagnostics.Error(ErrorIds.Syntax, s.Line, $"a sample of documentation is a test itself: {(s is TestDeclaration ? "write the statements of the `test` without it" : "`per run` stands at the top level of a file")} (Y19)");
        }

        var body = new Block(firstLine, own.Where(Semantics.Checker.IsTopLevelCode).ToList(), tree.Source!.LineCount);
        return tree with
        {
            Statements =
            [
                .. tree.Statements.Where(s => s.Line < firstLine || !Semantics.Checker.IsTopLevelCode(s)).Where(s => s is not (TestDeclaration or RunValueDeclaration)),
                new TestDeclaration(firstLine, sample.Name, $"\"{sample.Name}\"", body),
            ],
        };
    }

    /// <summary>
    /// Builds the sample of <paramref name="entry"/> in a directory of its own, which goes when it ended, and runs it as a test's process
    /// runs, in the caller's directory (Y12, Y16); one marked <c>error &lt;id&gt;</c> passes where its build gives errors and each has that id
    /// (proposed, Y19: each).
    /// </summary>
    public TestResult Run(TestEntry entry)
    {
        using var built = Build(entry);
        return built.Run(options.Seed);
    }

    /// <summary>Builds the sample of <paramref name="entry"/> once for its runs, one under each seed of <c>--seeds</c> (Y22).</summary>
    internal Built Build(TestEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var clock = Stopwatch.StartNew();
        var directory = Path.Combine(place, $"sample-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(directory);
            var (ended, executable) = Made(entry.Sample!, directory);
            return new Built(directory, clock.ElapsedMilliseconds, ended, (seed, order) => Ran(entry, executable, seed, order));
        }
        catch (Exception e) when (e is ToolchainException or InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
        {
            return new Built(directory, clock.ElapsedMilliseconds, Unbuilt(e), null);
        }
    }

    /// <summary>A sample built, in the directory <paramref name="directory"/>, which goes with this object: the result its build decides, or what runs it under a seed.</summary>
    internal sealed class Built(string directory, long ms, TestResult? ended, Func<ulong, IReadOnlyDictionary<string, string?>?, TestResult>? run) : IDisposable
    {
        private long building = ms; // the time of the build is the first run's

        public TestResult Run(ulong seed, IReadOnlyDictionary<string, string?>? order = null)
        {
            var clock = Stopwatch.StartNew();
            TestResult result;
            try
            {
                result = ended is not null ? ended with { Still = true } : run!(seed, order);
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or Win32Exception)
            {
                result = Unbuilt(e);
            }

            return result with { Ms = Interlocked.Exchange(ref building, 0) + clock.ElapsedMilliseconds };
        }

        public void Dispose() => CaseRunner.Removed(directory);
    }

    private static TestResult Unbuilt(Exception e) =>
        Failed(["the sample cannot be built or run:", .. e.Message.TrimEnd('\n').Split('\n').Select(l => "    " + l)]) with { Unread = true };

    /// <summary>What to change in a sample whose errors come of the rules of samples: one that reads a value for the run, and text that is no Kurz.</summary>
    private IEnumerable<string> Help(IReadOnlyList<Diagnostic> refused)
    {
        foreach (var value in Parser.Parse(source, new DiagnosticBag()).Statements.OfType<RunValueDeclaration>().Select(v => v.Declaration.Name))
        {
            if (refused.Any(d => d.Id == ErrorIds.UnknownName && d.Message.Contains($"`{value}`", StringComparison.Ordinal)))
            {
                yield return $"help: `{value}` is a value for the run (`per run`), which the tests read and a sample does not";
            }
        }

        if (refused.Any(d => d.Id == ErrorIds.Syntax))
        {
            yield return "help: a block that is no Kurz carries the name of its language after the fence, as in ```text";
        }
    }

    private static TestResult Failed(IReadOnlyList<string> words) => new(false, words, string.Empty, string.Empty);

    /// <summary>The program of a sample built into <paramref name="directory"/>, or the result its build decides, of a sample marked <c>error</c> and of one that does not compile.</summary>
    private (TestResult? Ended, string Executable) Made(DocSample sample, string directory)
    {
        if (sample.Problem is { } problem)
        {
            return (Failed([problem]), string.Empty);
        }

        var text = source.With(sample);
        var compilation = Builder.Compile(text, text.Grants, runtime, testBuild: !options.Release, options.Lines, () => options.Cpu, tests: true, options.Seed, change: change);
        // a lint of the program's own lines is the program's build's to say
        IReadOnlyList<Diagnostic> refused = CaseRunner.Refusals(compilation, options.Fatal, text.Files[^1].FirstLine);
        var executable = Path.Combine(directory, OperatingSystem.IsWindows() ? "program.exe" : "program");
        if (refused.Count == 0 && compilation.Program is { } program && sample.ErrorId is null or ErrorIds.AsmRefused)
        {
            try
            {
                Builder.Build(compilation.Program!, clang, directory, executable);
            }
            catch (AsmRefusedException e)
            {
                refused = e.Refused;
            }
        }

        if (sample.ErrorId is { } id)
        {
            return (refused.Count > 0 && refused.All(d => d.IsError && d.Id == id)
                ? new TestResult(true, [], string.Empty, string.Empty)
                : Failed([$"expected: error {id}", .. refused.Count > 0 ? refused.SelectMany(d => ("got: " + d.At(text)).Split('\n')) : ["got: the sample compiles"]]), executable);
        }

        if (refused.Count > 0)
        {
            return (Failed(["the sample does not compile:", .. refused.SelectMany(d => d.At(text).Split('\n')).Select(l => "    " + l), .. change is null ? Help(refused) : []]) with { Refused = change is not null }, executable);
        }

        return (null, executable);
    }

    private TestResult Ran(TestEntry entry, string executable, ulong seed, IReadOnlyDictionary<string, string?>? order = null)
    {
        var sample = entry.Sample!;
        var run = Processes.Bounded(executable, [], folder, TimeSpan.FromTicks(entry.Bound / 100), new Dictionary<string, string?> { [TestRunner.Variable] = "0", [TestRunner.ValuesVariable] = null, [TestRunner.SnapshotsVariable] = null, [TestRunner.SeedVariable] = seed.ToString(CultureInfo.InvariantCulture), [TestRunner.ScheduleVariable] = order?[TestRunner.ScheduleVariable], [TestRunner.ChoicesVariable] = order?[TestRunner.ChoicesVariable], [TestRunner.InputsVariable] = null }, whole: true);
        return TestRunner.Read(run, entry with { Written = $"\"{sample.Name}\"" }, sample.File, seed);
    }
}
