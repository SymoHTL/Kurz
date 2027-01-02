using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Corpus;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Every file of the corpus through the lexer, the parser and the checker. The front end's theory: a
/// case that expects an error the front end reports (<c>semicolon</c>, <c>reserved-word</c>,
/// <c>braces-required</c>, <c>unknown-escape</c>, <c>block-indentation</c>, and <c>syntax</c> where the
/// front end reports an error on the case) gets exactly that error at that line; every other case gets
/// none from the front end. The checker's
/// theory, on every case the front end read clean: a case the checker reads in full gets exactly the
/// error its header expects, or none; a case on which the checker says <c>not supported</c> gets no
/// error from it, and cites a rule the checker does not read, or stands in the list of cases that
/// use such a construct under rules it does read. The excuse is taken only where the checker said
/// <c>not supported</c>: a case read in full is held to its header, whatever rules it cites. No case
/// is skipped, and floors hold the counts of cases read in full and of cases that expect an error the
/// checker reports.
/// </summary>
public sealed class CorpusTests
{
    /// <summary>The corpus has more cases than this; a scan that finds fewer looked in the wrong place.</summary>
    private const int Floor = 250;

    /// <summary>The corpus has more cases that expect an error of the front end than this; a count below it read the headers wrong.</summary>
    private const int FrontEndErrorFloor = 15;

    /// <summary>The checker reads more cases in full than this, and more cases that expect an error it reports than the second floor; fewer means it refuses what it read before.</summary>
    private const int ReadInFullFloor = 289;

    private const int CheckerErrorFloor = 116;

    /// <summary>The checker of <c>std/</c>, whose types of the prelude a case sees as a build does (W1); they are the same for every target.</summary>
    internal static readonly Lazy<Checker> StdChecker = new(() => Builder.CheckRuntime(Target.Linux).StdChecker);

    private static readonly HashSet<string> FrontEndIds =
    [
        ErrorIds.Syntax, ErrorIds.Semicolon, ErrorIds.ReservedWord, ErrorIds.BracesRequired, ErrorIds.UnknownEscape, ErrorIds.BlockIndentation,
        ErrorIds.KeywordRedefined, ErrorIds.KeywordNoMatch, ErrorIds.KeywordDepth, ErrorIds.KeywordJump, // J3, J6, J8, J9: the parser fills a use
        ErrorIds.KeywordPlace, // J11: the parser reads where a use stands from its template's shape
        ErrorIds.KeywordEntry, // J12: the parser reads where a use that adds to a list stands, and the list's declaration
        ErrorIds.LabelNotLoop, // C12: the parser reads what a label stands before
        ErrorIds.UnknownLint, // E7: the parser reads the ids after `allow`
        ErrorIds.Redeclared, // Q2, Q7: the parser reads the names a query gives its rows
    ];

    /// <summary>
    /// The ids the build raises once the checker and the emitter accepted the program, when clang refuses it: <c>asm-refused</c> (R11,
    /// R12). The checker's theory holds a case that expects one to no error, and the runner builds it and holds the build's error to it.
    /// </summary>
    internal static readonly HashSet<string> BuildIds = [ErrorIds.AsmRefused];

    /// <summary>
    /// The rules the checker does not read: the null chapter's paths through class instances (N9), the
    /// memory chapter's counted references and <c>weak</c> (R1 to R6, R8, R9),
    /// folders (F9, F10), collections between actors (M8), the texts of class instances (A5, A7, A9,
    /// A10, A15), the grants of files and sockets (S12) and the reading of a type by its fields and its parts (T33). A
    /// case that cites one may get <c>not supported</c>; one the checker reads in full is held to its header. The rules of the
    /// class chapter the checker reads, so a case of theirs that uses a construct it does not, a constructor in the body of a class
    /// (K14) among them, stands in <see cref="UnsupportedByConstruct"/>.
    /// </summary>
    private static bool OutsideTheChecker(string rule) =>
        rule is "N9"
        || rule is "R1" or "R2" or "R3" or "R4" or "R5" or "R6" or "R8" or "R9"
        || rule is "F9" or "F10" or "M8"
        || rule is "A5" or "A7" or "A9" or "A10" or "A15"
        || rule is "S12"
        || rule is "T33";

    /// <summary>E9: the calls of the corpus whose value nobody takes, since their cases show what becomes of a dropped value; one that the lint does not name fails its case.</summary>
    private static readonly (string Case, int Line)[] UnusedValues =
    [
        ("functions/overload-lambda-value.kz", 26), // `Four()` in a block, which makes the lambda give nothing
        ("functions/void-first-attempt.kz", 10), // the value of the arm, `Bad(7)`
    ];

    /// <summary>Cases that cite only rules the checker reads and still use a construct it does not, each with that construct; an entry whose case cites a rule outside the checker is redundant and refused.</summary>
    private static readonly Dictionary<string, string> UnsupportedByConstruct = new(StringComparer.Ordinal);

    private static bool IsNotSupported(Diagnostic d) => d.Kind == DiagnosticKind.NotSupported;

    internal static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "corpus")) && File.Exists(Path.Combine(directory.FullName, "kurz-design.md")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("the repository root, which holds corpus/ and kurz-design.md, is not above the test directory");
    }

    /// <summary>Every case file, as a path relative to corpus/ with forward slashes, in a fixed order.</summary>
    internal static List<string> CaseFiles()
    {
        var corpus = Path.Combine(Root, "corpus");
        return Directory.EnumerateFiles(corpus, "*.kz", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(corpus, file).Replace('\\', '/'))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
    }

    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var file in CaseFiles())
        {
            data.Add(file);
        }

        return data;
    }

    /// <summary>Whether this thread makes the rows of the suite's theories, for which no program is read.</summary>
    [ThreadStatic]
    private static bool makesRows;

    [Fact]
    public void The_rows_of_every_theory_are_made_without_reading_a_program()
    {
        // the runner makes them before its first test runs: a walk of the front end or of the checker that never ends takes the test host with
        // it there, and no test is named (issue K832)
        var theories = typeof(CorpusTests).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods())
            .SelectMany(method => method.GetCustomAttributes<MemberDataAttribute>().Select(data => (Method: method, Data: data)))
            .ToList();
        makesRows = true;
        try
        {
            var rows = theories.Sum(theory => theory.Data.GetData(theory.Method).Count());
            Assert.True(rows > 4 * Floor, $"only {rows} rows of {theories.Count} theories");
        }
        finally
        {
            makesRows = false;
        }
    }

    [Fact]
    public void The_case_a_thread_read_last_stands_where_the_gate_looks()
    {
        // the runner's own list of the tests that ran is behind them, so that it named another case than the one that ended the host
        var folder = Directory.CreateTempSubdirectory("kurz-case-notes-");
        try
        {
            using (var notes = new CaseNotes(folder.FullName))
            {
                notes.Reads("A_test_with_a_long_name", "strings/a-case-with-a-long-name.kz");
                notes.Reads("A_test", "strings/a.kz");
                var other = new Thread(() => notes.Reads("Another_test", "types/b.kz"));
                other.Start();
                other.Join();
            }

            var lines = folder.GetFiles().Select(file => File.ReadAllText(file.FullName).TrimEnd()).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(["000000002 A_test strings/a.kz", "000000003 Another_test types/b.kz"], lines);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_thread_with_the_number_of_one_that_ended_writes_the_case_it_reads_too()
    {
        // on Windows the open file of the ended thread refused the later one, which ended the compare of the stages there
        var folder = Directory.CreateTempSubdirectory("kurz-case-notes-");
        try
        {
            using var notes = new CaseNotes(folder.FullName);
            var numbers = new HashSet<int>();
            Exception? wrong = null;
            var (again, started) = (0, 0);
            for (; again == 0 && wrong is null && started < 1000; started++)
            {
                var thread = new Thread(() =>
                {
                    wrong = Record.Exception(() => notes.Reads("A_test", "strings/a.kz"));
                    again = numbers.Add(Environment.CurrentManagedThreadId) ? 0 : Environment.CurrentManagedThreadId;
                });
                thread.Start();
                thread.Join();
                GC.Collect(); // the number is free once the thread's object is gone
                GC.WaitForPendingFinalizers();
            }

            Assert.Null(wrong);
            Assert.True(again > 0, $"no number came twice in {started} threads");
            using var written = new StreamReader(new FileStream(Path.Combine(folder.FullName, $"{again}.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            Assert.Equal($"{started:D9} A_test strings/a.kz", written.ReadToEnd().TrimEnd());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    internal static (CaseHeader Header, ProgramSyntax Tree, DiagnosticBag FrontEnd) ReadCase(string relativePath, [CallerMemberName] string test = "")
    {
        Assert.False(makesRows, $"{relativePath} is read whole to make the rows of a theory; HeaderOf reads its header alone");
        var (header, source) = HeaderAndText(relativePath, test);
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(source, diagnostics);
        return (header, tree, diagnostics);
    }

    /// <summary>The header of a case alone, which is all that the rows of a theory are made from.</summary>
    internal static CaseHeader HeaderOf(string relativePath, [CallerMemberName] string test = "") => HeaderAndText(relativePath, test).Header;

    private static (CaseHeader Header, SourceText Source) HeaderAndText(string relativePath, string test)
    {
        CaseNotes.OfTheRun?.Reads(test, relativePath);
        var bytes = File.ReadAllBytes(Path.Combine(Root, "corpus", relativePath));
        var source = SourceText.FromBytes(relativePath, bytes, out var invalid);
        Assert.True(source is not null, $"{relativePath}: {invalid}");
        var header = CaseHeader.Parse(source!.Text, out var problem);
        Assert.True(header is not null, $"{relativePath}: {problem}");
        return (header!, source.From(Path.Combine(Root, "corpus", relativePath))); // S43: the files a case takes in stand beside it
    }

    /// <summary>What a build says of a case the parser read clean (F10, W1): of the names of folders, of which a case, one file, has none, and then the checker's.</summary>
    internal static void CheckCase(string relativePath, CaseHeader header, ProgramSyntax tree, DiagnosticBag diagnostics)
    {
        var path = Path.Combine(Root, "corpus", relativePath);
        var source = SourceText.FromBytes(relativePath, File.ReadAllBytes(path), out _)!.From(path);
        var named = Folders.Resolve(tree, source, diagnostics, StdChecker.Value.DeclarationOf);
        if (diagnostics.Items.Count == 0)
        {
            Checker.Check(named, diagnostics, header.Grants, StdChecker.Value, header.Build == BuildKind.Release);
        }
    }

    /// <summary>
    /// Whether the front end is the side that raises the error a case expects. Its ids are the front end's alone but
    /// for two: <c>redeclared</c>, which it raises for two names of one query (Q2, Q7) and the checker for every other
    /// name, and <c>syntax</c>, which is raised by the front end for text it cannot read and by the checker
    /// for the shapes E4 leaves to it, which the parser reads as sound (the readings in <c>compiler/README.md</c>:
    /// a value on its own as a statement, a <c>void</c> call where a value stands, D13's <c>match</c> on a set of
    /// flags and the rest of that list). So a case that expects one of the two is the front end's when the front end
    /// reports an error on it, and the checker's when the front end reads it clean: the checker's theory then holds
    /// it to its id and line, as <c>data/flags-match.kz</c> is held to its <c>match</c> on a set, or, where the checker
    /// does not read the construct, to <c>not supported</c> and no error; no floor counts such a case.
    /// </summary>
    private static bool ExpectsFrontEndError(CaseHeader header, DiagnosticBag frontEnd) =>
        header.Expectation == Expectation.Error && FrontEndIds.Contains(header.ErrorId!) && (header.ErrorId is not (ErrorIds.Syntax or ErrorIds.Redeclared) || frontEnd.HasErrors);

    [Fact]
    public void The_corpus_holds_at_least_the_floor_of_cases()
    {
        Assert.True(CaseFiles().Count >= Floor, $"found {CaseFiles().Count} cases under {Root}");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_front_end_reads_a_case_as_its_header_says(string relativePath)
    {
        var (header, tree, diagnostics) = ReadCase(relativePath);
        var found = diagnostics.Items.Select(d => (d.Id, d.Line)).ToList();
        Assert.DoesNotContain(diagnostics.Items, d => !d.IsError);
        if (ExpectsFrontEndError(header, diagnostics))
        {
            Assert.Equal([(header.ErrorId!, header.ErrorLine)], found);
        }
        else
        {
            Assert.Empty(found);
            Assert.NotEmpty(tree.Statements); // a tree dropped whole would pass the line above
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_checker_reads_a_case_as_its_header_says(string relativePath)
    {
        var (header, tree, frontEnd) = ReadCase(relativePath);
        if (frontEnd.HasErrors)
        {
            Assert.True(ExpectsFrontEndError(header, frontEnd), "the theory above holds this case"); // the checker reads a tree the parser read clean
            return;
        }

        var diagnostics = new DiagnosticBag();
        CheckCase(relativePath, header, tree, diagnostics);
        var errors = diagnostics.Sorted.Where(d => d.IsError).Select(d => (d.Id, d.Line)).ToList();
        var unsupported = diagnostics.Sorted.Where(IsNotSupported).Select(d => d.ToString()).ToList();
        var lints = diagnostics.Items.Where(d => d.Kind == DiagnosticKind.Warning).ToList(); // H5: a warning, which builds the program and which no header expects
        Assert.Equal(errors.Count + unsupported.Count + lints.Count, diagnostics.Items.Count); // the three kinds, and no fourth one that the floors would count as read in full
        var lines = File.ReadAllLines(Path.Combine(Root, "corpus", relativePath));
        Assert.All(lints, l => Assert.True(
            (l.Id == "md5-insecure" && Regex.IsMatch(lines[l.Line - 1], @"(?<![\w.])Md5\.(Hash|New)\("))
            || (l.Id == "move-copies" && Regex.IsMatch(lines[l.Line - 1], @"\bmove \w"))
            || (l.Id == "unused-value" && UnusedValues.Contains((relativePath, l.Line))),
            $"{relativePath}: `{l}` is no `md5-insecure` on a line that calls `Md5.Hash` or `Md5.New` (H5), nor `move-copies` on a line that writes `move` (U47, J14), nor an `unused-value` of `UnusedValues` (E9)"));
        Assert.Equal(UnusedValues.Where(u => u.Case == relativePath).Select(u => u.Line), lints.Where(l => l.Id == "unused-value").Select(l => l.Line).Order());
        if (unsupported.Count > 0)
        {
            Assert.True(header.Rules.Any(OutsideTheChecker) || UnsupportedByConstruct.ContainsKey(relativePath),
                $"the checker says `{string.Join("; ", unsupported)}` on a case that cites only rules it reads ({string.Join(", ", header.Rules)})");
            Assert.True(errors.Count == 0, $"the checker reports {string.Join(", ", errors)} beside `{string.Join("; ", unsupported)}`");
            return;
        }

        if (header.Expectation == Expectation.Error && !BuildIds.Contains(header.ErrorId!))
        {
            Assert.Equal([(header.ErrorId!, header.ErrorLine)], errors);
        }
        else
        {
            Assert.Empty(errors);
        }
    }

    [Fact]
    public void At_least_the_front_end_error_floor_of_cases_expect_an_error_of_the_front_end()
    {
        // the positive control of the front end's theory: its error branch runs for at least this many cases, read as the theory reads them
        var found = CaseFiles().Count(relativePath =>
        {
            var (header, _, frontEnd) = ReadCase(relativePath);
            return ExpectsFrontEndError(header, frontEnd);
        });
        Assert.True(found >= FrontEndErrorFloor, $"only {found} cases expect an error of the front end");
    }

    [Fact]
    public void At_least_the_floors_of_cases_are_read_in_full_by_the_checker()
    {
        // the positive controls of the checker's theory: its exact branch runs for at least this many cases, and its error branch for at least the second floor
        var inFull = 0;
        var withError = 0;
        var notSupported = new List<string>();
        foreach (var relativePath in CaseFiles())
        {
            var (header, tree, frontEnd) = ReadCase(relativePath);
            if (frontEnd.HasErrors)
            {
                continue;
            }

            var diagnostics = new DiagnosticBag();
            CheckCase(relativePath, header, tree, diagnostics);
            if (diagnostics.Items.Any(IsNotSupported))
            {
                notSupported.Add(relativePath);
                continue;
            }

            inFull++;
            if (header.Expectation == Expectation.Error && !BuildIds.Contains(header.ErrorId!))
            {
                withError++;
            }
        }

        Assert.True(inFull >= ReadInFullFloor, $"only {inFull} cases are read in full; not supported on {string.Join(", ", notSupported)}");
        Assert.True(withError >= CheckerErrorFloor, $"only {withError} cases that expect an error are read in full");
    }

    [Fact]
    public void Every_case_listed_as_unsupported_by_its_construct_exists_cites_no_outside_rule_and_gets_not_supported()
    {
        // a stale entry would excuse a case the checker reads in full from its expectation; a redundant one, whose case cites a rule
        // outside the checker, excuses nothing and would let the list drift from its meaning
        foreach (var (relativePath, construct) in UnsupportedByConstruct)
        {
            var (header, tree, frontEnd) = ReadCase(relativePath);
            Assert.False(frontEnd.HasErrors, relativePath);
            Assert.False(header.Rules.Any(OutsideTheChecker), $"{relativePath} cites a rule outside the checker ({string.Join(", ", header.Rules)}), so its entry ({construct}) is redundant");
            var diagnostics = new DiagnosticBag();
            CheckCase(relativePath, header, tree, diagnostics);
            Assert.True(diagnostics.Items.Any(IsNotSupported), $"{relativePath} is read in full, so its entry ({construct}) is stale");
        }
    }

    [Theory]
    [InlineData("// expect: output\n// | 9\n// rules: V1\n\nx = 4\nprint(x + 5)\n", Expectation.Output, null, 0, 1, null, 5)]
    [InlineData("// expect: error assign-immutable at 6\n// rules: V7\n\nx = 4\nprint(x)\nx = 5\n", Expectation.Error, "assign-immutable", 6, 0, null, 4)]
    [InlineData("// expect: throws overflow at 8\n// | 1\n// build: test\n// rules: T5\n\nx = 1\nprint(x)\nprint(2147483647 + x)\n", Expectation.Throws, "overflow", 8, 1, BuildKind.Test, 6)]
    public void A_header_in_its_shape_is_read(string text, Expectation expectation, string? id, int line, int outputLines, BuildKind? build, int bodyLine)
    {
        var header = CaseHeader.Parse(text, out var problem);
        Assert.Null(problem);
        Assert.Equal((expectation, id, line, outputLines, build, bodyLine), (header!.Expectation, header.ErrorId, header.ErrorLine, header.OutputLines.Count, header.Build, header.BodyLine));
        Assert.Empty(header.Grants);
    }

    [Theory]
    [InlineData("// expect: output\n// | 1\n// allow: raw\n// rules: R7\n\nraw {\n    print(1)\n}\n", "raw", 6)]
    [InlineData("// expect: error raw-required at 5\n// allow: native\n// rules: R7\n\nx\n", "native", 5)]
    [InlineData("// expect: output\n// | 1\n// build: release\n// allow: raw native\n// rules: R7\n\nx\n", "raw native", 7)]
    [InlineData("// expect: output\n// allow: keywords\n// rules: J10\n\nx\n", "keywords", 5)]
    [InlineData("// expect: output\n// allow: raw native keywords\n// rules: J10\n\nx\n", "raw native keywords", 5)]
    public void A_grant_line_gives_the_case_the_grants_it_names(string text, string grants, int bodyLine)
    {
        var header = CaseHeader.Parse(text, out var problem);
        Assert.Null(problem);
        Assert.Equal((grants, bodyLine), (string.Join(' ', header!.Grants), header.BodyLine));
    }

    [Theory]
    [InlineData("// expect: output\n// | 1\n// system: linux\n// rules: U19\n\nx\n", "linux", 6)]
    [InlineData("// expect: throws stack-overflow at 7\n// build: test\n// allow: raw\n// system: windows\n// rules: O11\n\nx\n", "windows", 7)]
    [InlineData("// expect: output\n// | 1\n// rules: U19\n\nx\n", null, 5)]
    public void A_system_line_names_the_one_system_the_case_runs_on(string text, string? system, int bodyLine)
    {
        // chapter 0: a case whose expectation holds on one system names it, and is built and not run on the other
        var header = CaseHeader.Parse(text, out var problem);
        Assert.Null(problem);
        Assert.Equal((system, bodyLine), (header!.RunsOn, header.BodyLine));
    }

    [Theory]
    [InlineData("// expect: output\n// system: macos\n// rules: U19\n\nx\n")]
    [InlineData("// expect: output\n// system: linux windows\n// rules: U19\n\nx\n")]
    [InlineData("// expect: output\n// system:\n// rules: U19\n\nx\n")]
    public void A_system_line_the_header_does_not_take_is_refused_as_such(string text)
    {
        // chapter 0: the line takes `linux` or `windows`; another is named as the system line it is, not as a missing rules line
        Assert.Null(CaseHeader.Parse(text, out var problem));
        Assert.Equal("the `// system:` line is not `// system: linux` or `// system: windows`", problem);
    }

    [Theory]
    [InlineData("// expect: output\n// | 1\n// threads: 1\n// rules: U34\n\nx\n", "U34", 6)]
    [InlineData("// expect: throws actor-gone at 7\n// | 0\n// system: linux\n// threads: 1\n// rules: U32\n\nx\n", "U32", 7)]
    public void A_threads_line_of_one_thread_stands_before_the_rules_line(string text, string rules, int bodyLine)
    {
        // chapter 0: a case whose output follows one thread's order carries `// threads: 1` (U35; section 6), after its `system:` line
        // where it has one; the build runs every actor on its one thread, so the runner does nothing more for it
        var header = CaseHeader.Parse(text, out var problem);
        Assert.Null(problem);
        Assert.Equal((rules, bodyLine), (string.Join(", ", header!.Rules), header.BodyLine));
    }

    [Theory]
    [InlineData("// expect: output\n// threads: 2\n// rules: U34\n\nx\n")]
    [InlineData("// expect: output\n// threads: 0\n// rules: U34\n\nx\n")]
    [InlineData("// expect: output\n// threads:\n// rules: U34\n\nx\n")]
    [InlineData("// expect: output\n// threads: 1 2\n// rules: U34\n\nx\n")]
    public void A_threads_line_of_another_count_is_refused_as_such(string text)
    {
        // chapter 0: the line is `// threads: 1` (section 6); another count is refused (assumed: chapter 0 names no other
        // count), named as the threads line it is, not as a missing rules line
        Assert.Null(CaseHeader.Parse(text, out var problem));
        Assert.Equal("the `// threads:` line is not `// threads: 1`", problem);
    }

    [Theory]
    [InlineData("// expect: output\n// | test \"a\" ... ok\n// command: test\n// rules: Y2\n\nx\n", true, 6)]
    [InlineData("// expect: throws check-failed at 7\n// build: release\n// command: test\n// allow: raw\n// rules: Y6\n\nx\n", true, 7)]
    [InlineData("// expect: output\n// | 1\n// build: test\n// rules: V1\n\nx\n", false, 6)]
    public void A_command_line_makes_a_case_one_of_its_program_s_tests(string text, bool tests, int bodyLine)
    {
        // chapter 0: a case that runs its program's tests under `kurz test` carries `// command: test`, after its `build:` line where it
        // has one and before its `allow:` line (assumed: a reading of the build)
        var header = CaseHeader.Parse(text, out var problem);
        Assert.Null(problem);
        Assert.Equal((tests, bodyLine), (header!.Tests, header.BodyLine));
    }

    [Theory]
    [InlineData("// expect: output\n// command: run\n// rules: Y2\n\nx\n")]
    [InlineData("// expect: output\n// command:\n// rules: Y2\n\nx\n")]
    [InlineData("// expect: output\n// command: test test\n// rules: Y2\n\nx\n")]
    public void A_command_line_of_another_command_is_refused_as_such(string text)
    {
        // chapter 0: the line is `// command: test`; another is named as the command line it is, not as a missing rules line
        Assert.Null(CaseHeader.Parse(text, out var problem));
        Assert.Equal("the `// command:` line is not `// command: test`", problem);
    }

    [Theory]
    [InlineData("// expects output\n// rules: V1\n\nx = 4\n")]
    [InlineData("// expect: output\n\nx = 4\n")]
    [InlineData("// expect: output\n// rules: v1\n\nx = 4\n")]
    [InlineData("// expect: output\n// rules: V1\nx = 4\n")]
    [InlineData("// expect: output\n// rules: V1\n\n")]
    [InlineData("// expect: error unused-variable at 5\n// | a\n// rules: V1\n\nx\n")]
    [InlineData("// expect: throws overflow at 5\n// build: debug\n// rules: V1\n\nx\n")]
    [InlineData("// expect: output\n// allow: raw\n// build: test\n// rules: R7\n\nx\n")]
    [InlineData("// expect: output\n// allow: raw\n// command: test\n// rules: Y2\n\nx\n")]
    [InlineData("// expect: output\n// command: test\n// build: test\n// rules: Y2\n\nx\n")]
    public void A_header_out_of_its_shape_is_refused(string text)
    {
        Assert.Null(CaseHeader.Parse(text, out var problem));
        Assert.NotNull(problem);
    }

    [Theory]
    [InlineData("// expect: output\n// allow: network\n// rules: R7\n\nx\n")]
    [InlineData("// expect: output\n// allow: native raw\n// rules: R7\n\nx\n")]
    [InlineData("// expect: output\n// allow: raw raw\n// rules: R7\n\nx\n")]
    [InlineData("// expect: output\n// allow: keywords raw\n// rules: R7\n\nx\n")]
    [InlineData("// expect: output\n// allow:\n// rules: R7\n\nx\n")]
    public void A_grant_line_the_header_does_not_take_is_refused_as_such(string text)
    {
        // R7, J10: the line takes `raw`, `native` and `keywords`, one or more, in that order; another is named as the grant line it is, not as a missing rules line
        Assert.Null(CaseHeader.Parse(text, out var problem));
        Assert.Equal("the `// allow:` line is not `// allow:` and one or more of `raw`, `native` and `keywords`, in that order", problem);
    }

    /// <summary>
    /// A case that declares a C function the runtime or the standard library declares gives it the types one of their declarations
    /// gives it (knowledge/a-c-function-is-declared-as-the-runtime-declares-it.md): the emitter keeps one declaration for each text,
    /// so that another type of a parameter is a second declaration of one name, which clang refuses where the program reaches both
    /// calls and which builds unseen where it reaches the case's call alone. Each target has a set of its own, `runtime/common/`,
    /// `std/`, the system's directory and the architecture's, and a case is held to the set of every target it builds for, the
    /// targets of its `// system:` line alone where it has one, so that one target's shape of a name passes no case on another.
    /// </summary>
    [Fact]
    public void A_case_declares_a_c_function_as_the_runtime_and_the_standard_library_declare_it()
    {
        var targets = new Dictionary<string, Dictionary<string, SortedSet<string>>>(StringComparer.Ordinal);
        var shared = Directory.EnumerateFiles(Path.Combine(Root, "runtime", "common"), "*.kz", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Root, "std"), "*.kz", SearchOption.AllDirectories)).ToList();
        foreach (var system in new[] { "linux", "windows" })
        {
            var own = Directory.EnumerateFiles(Path.Combine(Root, "runtime", system), "*.kz", SearchOption.TopDirectoryOnly).ToList();
            foreach (var arch in Directory.EnumerateDirectories(Path.Combine(Root, "runtime", system)))
            {
                var files = shared.Concat(own).Concat(Directory.EnumerateFiles(arch, "*.kz", SearchOption.AllDirectories));
                targets[$"{system}/{Path.GetFileName(arch)}"] = Declared(files.SelectMany(CFunctions));
            }
        }

        Assert.Equal(["linux/arm64", "linux/x86-64", "windows/arm64", "windows/x86-64"], targets.Keys.Order(StringComparer.Ordinal));
        var held = 0;
        var wrong = new List<string>();
        foreach (var relativePath in CaseFiles())
        {
            var (header, tree, _) = ReadCase(relativePath);
            if (header.Expectation == Expectation.Error)
            {
                continue; // a case that does not compile is never emitted, and no declaration of it meets the runtime's
            }

            var (unlike, named) = Unlike(targets, header.RunsOn, tree.Statements.OfType<ExternBlock>().SelectMany(b => b.Functions), relativePath);
            if (relativePath == "memory/extern-own-types.kz")
            {
                Assert.Equal(2, unlike.Count); // R16: the one case that declares a function otherwise on purpose
                continue;
            }

            wrong.AddRange(unlike);
            held += named;
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        Assert.True(held >= 10, $"only {held} declarations of the corpus name a C function the runtime or the standard library declares");
    }

    [Fact]
    public void A_shape_of_one_target_passes_no_case_that_builds_for_another()
    {
        // the positive control of the fact before: a name two targets declare with two shapes, `pick`, holds a case that builds for
        // both to each target's shape, and a case of the one system to that system's alone
        static IEnumerable<ExternFunction> Of(string text) =>
            Parser.Parse(SourceText.FromBytes("c.kz", Encoding.UTF8.GetBytes(text), out _)!, new DiagnosticBag()).Statements.OfType<ExternBlock>().SelectMany(b => b.Functions);
        var targets = new Dictionary<string, Dictionary<string, SortedSet<string>>>(StringComparer.Ordinal)
        {
            ["linux/x86-64"] = Declared(Of("extern \"C\" {\n    int pick(int n)\n}\n")),
            ["windows/x86-64"] = Declared(Of("extern \"C\" {\n    long pick(long n)\n}\n")),
        };
        var linuxShape = Of("extern \"C\" {\n    int pick(int n)\n}\n").ToList();
        Assert.Equal((0, 1), (Unlike(targets, "linux", linuxShape, "a.kz").Wrong.Count, Unlike(targets, "linux", linuxShape, "a.kz").Named));
        var both = Unlike(targets, null, linuxShape, "a.kz");
        Assert.Equal(["a.kz:2: int pick(int), where the runtime and the standard library of windows/x86-64 have long pick(long)"], both.Wrong);
        Assert.Equal(1, both.Named);
    }

    /// <summary>The shapes of <paramref name="functions"/> by their names.</summary>
    private static Dictionary<string, SortedSet<string>> Declared(IEnumerable<ExternFunction> functions)
    {
        var declared = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var function in functions)
        {
            if (!declared.TryGetValue(function.Name, out var shapes))
            {
                shapes = new SortedSet<string>(StringComparer.Ordinal);
                declared[function.Name] = shapes;
            }

            shapes.Add(Shape(function));
        }

        return declared;
    }

    /// <summary>
    /// The declarations of <paramref name="functions"/>, the C functions of the case at <paramref name="place"/>, that a target the case
    /// builds for declares with other types, each target of <paramref name="runsOn"/> where it is not null, one line for each, and the
    /// count of the case's declarations that name a function some target it builds for declares.
    /// </summary>
    private static (List<string> Wrong, int Named) Unlike(Dictionary<string, Dictionary<string, SortedSet<string>>> targets, string? runsOn, IEnumerable<ExternFunction> functions, string place)
    {
        var wrong = new List<string>();
        var named = 0;
        foreach (var function in functions)
        {
            var seen = false;
            foreach (var (target, declared) in targets.Where(t => runsOn is null || t.Key.StartsWith(runsOn + "/", StringComparison.Ordinal)))
            {
                if (declared.TryGetValue(function.Name, out var shapes))
                {
                    seen = true;
                    if (!shapes.Contains(Shape(function)))
                    {
                        wrong.Add($"{place}:{function.Line}: {Shape(function)}, where the runtime and the standard library of {target} have {string.Join(" or ", shapes)}");
                    }
                }
            }

            if (seen)
            {
                named++;
            }
        }

        return (wrong, named);
    }

    /// <summary>The C functions the <c>extern "C"</c> blocks of the file at <paramref name="path"/> declare.</summary>
    private static IEnumerable<ExternFunction> CFunctions(string path)
    {
        var source = SourceText.FromBytes(path, File.ReadAllBytes(path), out var invalid);
        Assert.True(source is not null, $"{path}: {invalid}");
        return Parser.Parse(source!, new DiagnosticBag()).Statements.OfType<ExternBlock>().SelectMany(b => b.Functions);
    }

    /// <summary>A C function's declaration as the types make it: the result, the name, each parameter's type and a variadic end.</summary>
    private static string Shape(ExternFunction function) =>
        $"{SyntaxPrinter.Type(function.ReturnType)}{function.Name}({string.Join(", ", function.Parameters.Select(p => (p.Mut ? "mut " : "") + SyntaxPrinter.Type(p.Type).TrimEnd()))}{(function.Variadic ? (function.Parameters.Count == 0 ? "..." : ", ...") : "")})";
}
