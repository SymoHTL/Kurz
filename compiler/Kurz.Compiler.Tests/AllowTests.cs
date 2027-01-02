using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The mark that silences a lint (E5 to E7; design record, section 12): <c>allow</c> and the ids of lints before a statement silence those lints on the lines of the statement, before a block on the lines of the block
/// (assumed: both forms, as section 12 says), every lint by its id, each beside the same program without the mark, which warns; a mark that silences nothing is
/// <c>allow-unneeded</c>, an id that names no lint <c>unknown-lint</c>, and a variable may be named <c>allow</c>. The forms the answers give no reading of are <c>not supported</c>, each beside a form that builds.
/// <c>CommandTests</c> holds <c>--warnings-as-errors</c> (E8).
/// </summary>
public sealed class AllowTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private Compilation Compile(string text, params string[] grants) =>
        Builder.Compile(SourceText.FromString("program.kz", text), grants, toolchain.Runtime, testBuild: true);

    private List<(DiagnosticKind Kind, string Id, int Line)> Diagnostics(string text, params string[] grants) =>
        Compile(text, grants).Diagnostics.Sorted.Select(d => (d.Kind, d.Id, d.Line)).ToList();

    private static (DiagnosticKind Kind, string Id, int Line) Md5(int line) => (DiagnosticKind.Warning, LintIds.Md5Insecure, line);

    [Fact]
    public void A_mark_before_a_statement_silences_its_lint_on_every_line_of_the_statement_and_on_no_other()
    {
        // E5: the call on the statement's second line and the call in a lambda of the statement are silenced, the statement after it not
        const string program = """
            allow md5-insecure print(
                Md5.Hash("a".Bytes).Count)
            print(Md5.Hash("b".Bytes).Count)
            allow md5-insecure f = () => Md5.Hash("c".Bytes).Count
            print(f())

            """;
        var compilation = Compile(program);
        Assert.NotNull(compilation.Program);
        Assert.Equal([Md5(3)], compilation.Diagnostics.Sorted.Select(d => (d.Kind, d.Id, d.Line)));
        Assert.Equal([Md5(2), Md5(3), Md5(4)], Diagnostics(program.Replace("allow md5-insecure ", "", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_mark_before_a_block_silences_its_lint_in_every_statement_of_the_block_and_the_block_is_a_scope()
    {
        // E5: every statement inside the block, and not the statement after it; the block is a scope, as the body of `within` is
        // (assumed in section 12), where the mark before a statement declares its name where the statement stands (the control)
        const string program = """
            allow md5-insecure {
                print(Md5.Hash("a".Bytes).Count)
                mut d = Md5.New()
                print(d.Finish().Count)
            }
            print(Md5.Hash("c".Bytes).Count)

            """;
        Assert.Equal([Md5(6)], Diagnostics(program));
        Assert.Equal([Md5(2), Md5(3), Md5(6)], Diagnostics(program.Replace("allow md5-insecure {", "if true {", StringComparison.Ordinal)));
        Assert.Contains((DiagnosticKind.Error, ErrorIds.UnknownName, 7), Diagnostics(program + "print(d.Finish().Count)\n"));
        Assert.Empty(Diagnostics("allow md5-insecure mut d = Md5.New()\nprint(d.Finish().Count)\n"));
    }

    [Fact]
    public void A_mark_takes_several_ids_and_silences_each_lint_by_its_id_vouch_unneeded_among_them()
    {
        // E5: a comma list, and `vouch-unneeded` (U59) by its id as `md5-insecure`; each id left out lets its lint through
        const string program = """
            actor Counter {
                pub int Get() => 3
            }

            c = spawn Counter()
            allow md5-insecure, vouch-unneeded {
                print(vouch c.Get())
                print(Md5.Hash("a".Bytes).Count)
            }
            allow vouch-unneeded print(vouch c.Get())

            """;
        Assert.Empty(Diagnostics(program));
        var vouches = program.Replace("md5-insecure, vouch-unneeded {", "md5-insecure {", StringComparison.Ordinal)
            .Replace("allow vouch-unneeded print", "print", StringComparison.Ordinal);
        Assert.Equal([(DiagnosticKind.Warning, LintIds.VouchUnneeded, 7), (DiagnosticKind.Warning, LintIds.VouchUnneeded, 10)], Diagnostics(vouches));
        Assert.Equal([Md5(8)], Diagnostics(program.Replace("allow md5-insecure, vouch-unneeded {", "allow vouch-unneeded {", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_mark_that_silences_nothing_is_allow_unneeded_once_for_each_id_and_none_beside_an_error_or_a_not_supported()
    {
        // E6: a warning, which builds the program, at the mark's line for each id that silenced nothing; every test of this class whose
        // marks silence a lint is the positive control, with no such warning; beside an error, or a construct the build does not read,
        // whose lints the build does not reach, no mark is judged
        const string program = """
            allow md5-insecure print(1)
            allow md5-insecure, vouch-unneeded print(Md5.Hash("a".Bytes).Count)
            allow md5-insecure {
                print(2)
            }

            """;
        var compilation = Compile(program);
        Assert.NotNull(compilation.Program);
        var unneeded = compilation.Diagnostics.Sorted;
        Assert.Equal(
            [(DiagnosticKind.Warning, LintIds.AllowUnneeded, 1), (DiagnosticKind.Warning, LintIds.AllowUnneeded, 2), (DiagnosticKind.Warning, LintIds.AllowUnneeded, 3)],
            unneeded.Select(d => (d.Kind, d.Id, d.Line)));
        Assert.Equal(3, unneeded.Count);
        Assert.Contains("`md5-insecure`", unneeded[0].Message, StringComparison.Ordinal);
        Assert.Contains("`vouch-unneeded`", unneeded[1].Message, StringComparison.Ordinal);
        Assert.Contains("`md5-insecure`", unneeded[2].Message, StringComparison.Ordinal);
        Assert.Equal([(DiagnosticKind.Error, ErrorIds.UnknownName, 6)], Diagnostics(program + "print(nope)\n"));
        Assert.Equal([(DiagnosticKind.NotSupported, "", 6)], Diagnostics(program + "interface Keyed<T> {\n    int Get()\n}\n"));
    }

    [Fact]
    public void A_mark_that_names_allow_unneeded_is_not_supported_where_a_mark_of_another_id_warns()
    {
        // E6: whether the lint of the marks can be silenced is a pick the answers leave, and the build takes the narrowest form
        Assert.Equal([(DiagnosticKind.NotSupported, "", 1)], Diagnostics("allow allow-unneeded print(1)\n"));
        Assert.Equal([(DiagnosticKind.NotSupported, "", 1)], Diagnostics("allow md5-insecure, allow-unneeded print(1)\n"));
        Assert.Equal([(DiagnosticKind.Warning, LintIds.AllowUnneeded, 1)], Diagnostics("allow md5-insecure print(1)\n"));
    }

    [Fact]
    public void An_id_that_names_no_lint_is_unknown_lint_whose_text_names_the_lints_there_are()
    {
        // E7: a compile error, which stops the build, once for the id, in a comma list too; the same mark with a lint's id builds
        var compilation = Compile("allow md5-insecure, md5-unsafe print(Md5.Hash(\"a\".Bytes).Count)\n");
        Assert.Null(compilation.Program);
        var error = Assert.Single(compilation.Diagnostics.Sorted);
        Assert.Equal((DiagnosticKind.Error, ErrorIds.UnknownLint, 1), (error.Kind, error.Id, error.Line));
        Assert.Contains("`md5-unsafe`", error.Message, StringComparison.Ordinal);
        Assert.Equal(8, LintIds.All.Count);
        Assert.All(LintIds.All, id => Assert.Contains($"`{id}`", error.Message, StringComparison.Ordinal));
        Assert.Empty(Diagnostics("allow md5-insecure print(Md5.Hash(\"a\".Bytes).Count)\n"));

        // E7 *(assumed: the build's reading)*: one error for each id that names no lint, in the order written, and no `not supported`
        // beside them where the mark names `allow-unneeded` too, which alone is `not supported`
        Assert.Equal([(DiagnosticKind.Error, ErrorIds.UnknownLint, 1), (DiagnosticKind.Error, ErrorIds.UnknownLint, 1)], Diagnostics("allow md5-unsafe, sha-unsafe print(1)\n"));
        var two = Compile("allow md5-unsafe, sha-unsafe print(1)\n").Diagnostics.Sorted;
        Assert.Contains("`md5-unsafe`", two[0].Message, StringComparison.Ordinal);
        Assert.Contains("`sha-unsafe`", two[1].Message, StringComparison.Ordinal);
        Assert.Equal([(DiagnosticKind.Error, ErrorIds.UnknownLint, 1)], Diagnostics("allow md5-unsafe, allow-unneeded print(1)\n"));
    }

    [Fact]
    public void A_mark_that_names_move_copies_silences_the_warning_at_a_move_in_the_body_of_a_retry()
    {
        // E5 with U47 and J14: `move-copies` is a lint as the others are, so its mark before the statement that holds the `move` silences
        // it, the same program without the mark warns, and the mark where nothing raises it is `allow-unneeded`
        const string program = "class Cart(mut int Items)\n\nint Grow(move Cart c) {\n    c.Items = c.Items + 1\n    return c.Items\n}\n\ncart = Cart(2)\n@v = retry 2 {\n    Grow(move cart)\n} else {\n    0\n}\nprint(v + cart.Items)\n";
        Assert.Empty(Diagnostics(program.Replace("@", "allow move-copies ", StringComparison.Ordinal)));
        Assert.Equal([(DiagnosticKind.Warning, LintIds.MoveCopies, 10)], Diagnostics(program.Replace("@", "", StringComparison.Ordinal)));
        Assert.Equal([(DiagnosticKind.Warning, LintIds.AllowUnneeded, 1)], Diagnostics("allow move-copies print(1)\n"));
    }

    [Theory]
    [InlineData("allow - 1")]
    [InlineData("allow.Add(1)")]
    [InlineData("allow(3)")]
    [InlineData("allow = 1")]
    [InlineData("allow[0] = 1")]
    [InlineData("allow")]
    public void A_name_allow_where_no_id_follows_the_word_on_its_line_is_a_name(string statement)
    {
        // E5: `allow` is a word only where it stands, as `vouch` is; the positive control puts an id after it, which makes the mark
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", statement + "\n"), diagnostics);
        Assert.Empty(tree.Allows);
        Assert.IsNotType<Block>(Assert.Single(tree.Statements));
        var marked = Parser.Parse(SourceText.FromString("test.kz", "allow md5-insecure " + statement + "\n"), diagnostics);
        Assert.Single(marked.Allows);
        Assert.Empty(diagnostics.Items);
    }

    [Fact]
    public void A_declaration_with_a_type_named_allow_is_syntax_where_the_same_declaration_with_another_type_name_is_none()
    {
        // E5: a statement that starts with a name `allow` followed by a word reads as the mark, the cost of the contextual word (record
        // section 6), so `allow x = 1` is `syntax` at its line, alone, its text naming the mark, and no `unknown-lint` for `x`;
        // the control writes another name in the place of `allow`, which the parser reads as a declaration with a type
        var diagnostics = new DiagnosticBag();
        Parser.Parse(SourceText.FromString("test.kz", "allow x = 1\n"), diagnostics);
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal(("syntax", 1), (error.Id, error.Line));
        Assert.Contains("is the mark that silences a lint before a statement (E5)", error.Message, StringComparison.Ordinal);
        var control = new DiagnosticBag();
        Parser.Parse(SourceText.FromString("test.kz", "permit x = 1\n"), control);
        Assert.Empty(control.Items);
    }

    [Theory]
    [InlineData("allow md5-insecure int F() {\n    return 1\n}\nprint(F())\n")]
    [InlineData("allow md5-insecure class Note(string Name) {\n    pub void Say(string text) {\n        print(text)\n    }\n}\nNote(\"a\").Say(\"b\")\n")]
    [InlineData("allow md5-insecure test \"t\" {\n    check true\n}\n")]
    public void A_mark_before_a_declaration_is_not_supported_where_the_declaration_alone_builds(string marked)
    {
        // E5: a mark stands before a statement and before a block (assumed: both forms, as
        // section 12 says), and no rule gives a reading of one before a declaration
        Assert.Equal([(DiagnosticKind.NotSupported, "", 1)], Diagnostics(marked));
        Assert.Empty(Diagnostics(marked.Replace("allow md5-insecure ", "", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_mark_on_a_line_that_holds_code_outside_its_statement_is_not_supported_where_the_mark_on_lines_of_its_own_silences()
    {
        // E5: a mark covers the lines of its statement, so that one that shares a line with other code would cover that code too
        Assert.Empty(Diagnostics("c = true\nif c {\n    allow md5-insecure print(Md5.Hash(\"a\".Bytes).Count)\n}\n"));
        Assert.Equal([(DiagnosticKind.NotSupported, "", 2), Md5(2)], Diagnostics("c = true\nif c { allow md5-insecure print(Md5.Hash(\"a\".Bytes).Count) }\n"));
        Assert.Equal([(DiagnosticKind.NotSupported, "", 3), Md5(3)], Diagnostics("c = true\nif c {\n    allow md5-insecure print(Md5.Hash(\"a\".Bytes).Count) }\n"));
    }

    [Fact]
    public void A_lint_of_the_code_a_keywords_use_gives_stands_at_the_use_where_a_mark_silences_it_and_a_mark_in_the_template_is_not_supported()
    {
        // the check of the template at its declaration (J7) raises the lint at the template's line, with no use too, and each use at the
        // line of the use, where the code it gives stands; a mark at the use silences the use's lint and not the template's, and a mark
        // in the template, which could, is not supported
        const string keyword = "keyword digest <int n> {\n    m = Md5.Hash(\"a\".Bytes).Count + n\n    m\n}\n\n";
        Assert.Equal([Md5(2)], Diagnostics(keyword + "print(1)\n", "keywords"));
        Assert.Equal([Md5(2), Md5(7)], Diagnostics(keyword + "allow md5-insecure print(digest 0)\nprint(digest 0)\n", "keywords"));
        Assert.Equal([Md5(2), Md5(6), Md5(7)], Diagnostics(keyword + "print(digest 0)\nprint(digest 0)\n", "keywords"));
        var inTemplate = keyword.Replace("    m = Md5", "    allow md5-insecure m = Md5", StringComparison.Ordinal) + "print(digest 0)\n";
        Assert.Contains((DiagnosticKind.NotSupported, "", 2), Diagnostics(inTemplate, "keywords"));
    }

    [Fact]
    public void A_mark_in_a_file_of_std_is_not_supported_where_the_same_mark_in_a_program_is_one()
    {
        var std = new DiagnosticBag();
        Assert.Empty(Parser.Parse(SourceText.FromString("std/x.kz", "allow md5-insecure print(1)\n"), std, std: true).Allows);
        Assert.Equal([(DiagnosticKind.NotSupported, 1)], std.Sorted.Select(d => (d.Kind, d.Line)));
        var program = new DiagnosticBag();
        Assert.Single(Parser.Parse(SourceText.FromString("x.kz", "allow md5-insecure print(1)\n"), program, std: false).Allows);
        Assert.Empty(program.Items);
    }

    [Fact]
    public void A_mark_in_a_generic_function_silences_the_lint_in_every_copy_of_it()
    {
        // T33: each copy of the function keeps the lines of its statements, so that the mark covers the call in each
        const string program = "T Same<T>(T x) {\n    allow md5-insecure print(Md5.Hash(\"a\".Bytes).Count)\n    return x\n}\n\nprint(Same(1))\nprint(Same(\"a\"))\n";
        Assert.Empty(Diagnostics(program));
        var control = Diagnostics(program.Replace("allow md5-insecure ", "", StringComparison.Ordinal));
        Assert.NotEmpty(control);
        Assert.All(control, d => Assert.Equal(Md5(2), d));
    }

    /// <summary>A keyword of the file whose template holds its block twice, with the grant the test gives.</summary>
    private const string Twice = "keyword twice <block body> {\n    body\n    body\n}\n\n";

    /// <summary>A class whose instance a <c>move</c> takes, and the function that takes it.</summary>
    private const string Box = "class Box(int N) {\n    pub mut int Count = N\n}\n\nint Take(move Box b) => b.Count\n\n";

    /// <summary>A cache whose value is a list.</summary>
    private const string Users = "cache users<int, List<int>> for 5min\n\n";

    /// <summary>A <c>retry</c> whose body moves <c>box</c>, at the lines from the one it is put at, each indented by the text given.</summary>
    private static string Retry(string indent) => $"{indent}retry 2 {{\n{indent}    print(Take(move box))\n{indent}}} else {{\n{indent}    print(0)\n{indent}}}\n";

    public static TheoryData<string, string, int[]> Copied => new()
    {
        // J14: the two runs of `retry`, which its template holds twice, and one inside another; two calls on one line stay two
        { "retry 2 {\n    print(Md5.Hash(\"a\".Bytes).Count)\n} else {\n    print(0)\n}\n", LintIds.Md5Insecure, [2] },
        { "retry 2 {\n    retry 2 {\n        print(Md5.Hash(\"a\".Bytes).Count)\n    } else {\n        print(0)\n    }\n} else {\n    print(0)\n}\n", LintIds.Md5Insecure, [3] },
        { "retry 2 {\n    print(Md5.Hash(\"a\".Bytes).Count + Md5.Hash(\"b\".Bytes).Count)\n} else {\n    print(0)\n}\n", LintIds.Md5Insecure, [2, 2] },
        { Users + "retry 2 {\n    print(cached users[1] { [1, 2] }.Count)\n} else {\n    print(0)\n}\n", LintIds.CacheCopies, [4] },
        { Box + "retry 2 {\n    box = Box(1)\n" + Retry("    ") + "} else {\n    print(0)\n}\n", LintIds.MoveCopies, [10] },
        // J4: a block that the template of a keyword of the file holds twice; the template's own call, once for each use beside its declaration's
        { Twice + "twice {\n    print(Md5.Hash(\"a\".Bytes).Count)\n}\n", LintIds.Md5Insecure, [7] },
        { Twice + Users + "twice {\n    print(cached users[1] { [1, 2] }.Count)\n}\n", LintIds.CacheCopies, [9] },
        { Twice + Box + "twice {\n    box = Box(1)\n" + Retry("    ") + "}\n", LintIds.MoveCopies, [15] },
        { "keyword digest <string text> {\n    print(Md5.Hash(text.Bytes).Count)\n}\n\ndigest \"a\"\ndigest \"b\"\n", LintIds.Md5Insecure, [2, 5, 6] },
        // J2: a template with optional parts is read at its declaration once for each set of them, and its calls are its lints once there, one
        // that stands in a group and two on one line among them
        { "keyword unless <bool ok> <block body> [else <block other>] {\n    if !ok {\n        body\n    } [else {\n        print(Md5.Hash(\"a\".Bytes).Count)\n        other\n    }]\n    print(Md5.Hash(\"a\".Bytes).Count + Md5.Hash(\"b\".Bytes).Count)\n}\n\nprint(1)\n", LintIds.Md5Insecure, [5, 8, 8] },
        { Users + "keyword unless <bool ok> <block body> [else <block other>] {\n    if !ok {\n        body\n    } [else {\n        other\n    }]\n    print(cached users[1] { [1, 2] }.Count)\n}\n\nunless 2 > 1 {\n    print(1)\n}\n", LintIds.CacheCopies, [9, 12] },
        { Box + "keyword unless <bool ok> <block body> [else <block other>] {\n    if !ok {\n        body\n    } [else {\n        other\n    }]\n    box = Box(1)\n" + Retry("    ") + "}\n\nunless 2 > 1 {\n    print(1)\n}\n", LintIds.MoveCopies, [15, 21] },
        // T33: each pass of a loop over `T.Fields`, each argument of `T.Make` and each copy of a function or a method that reads its type
        { "data Row(int A, int B, int C)\n\nvoid Show<T>(T row) {\n    for f in T.Fields {\n        print(Md5.Hash(f.Name.Bytes).Count)\n    }\n}\n\nShow(Row(1, 2, 3))\n", LintIds.Md5Insecure, [5] },
        { "data Row(int A, int B)\n\nT Filled<T>() => T.Make(f => Md5.Hash(f.Name.Bytes).Count)\n\nprint(Filled<Row>().A)\n", LintIds.Md5Insecure, [3] },
        { "void Show<T>(T value) {\n    print(T.Kind == TypeKind.Int)\n    print(Md5.Hash(\"a\".Bytes).Count)\n}\n\nShow(1)\nShow(\"a\")\n", LintIds.Md5Insecure, [3] },
        { "data Pair<T>(T First) {\n    pub int Size() {\n        print(T.Kind == TypeKind.Int)\n        return Md5.Hash(\"a\".Bytes).Count\n    }\n}\n\nprint(Pair(1).Size())\nprint(Pair(\"a\").Size())\n", LintIds.Md5Insecure, [4] },
        { Users + "void Show<T>(T value) {\n    print(T.Kind == TypeKind.Int)\n    print(cached users[1] { [1, 2] }.Count)\n}\n\nShow(1)\nShow(\"a\")\n", LintIds.CacheCopies, [5] },
        { Box + "void Show<T>(T value) {\n    print(T.Kind == TypeKind.Int)\n    box = Box(1)\n" + Retry("    ") + "}\n\nShow(1)\nShow(\"a\")\n", LintIds.MoveCopies, [11] },
    };

    [Theory]
    [MemberData(nameof(Copied))]
    public void A_lint_of_code_the_build_reads_in_more_than_one_copy_is_given_once_for_the_text(string program, string id, int[] lines) =>
        Assert.Equal(lines.Select(line => (DiagnosticKind.Warning, id, line)), Diagnostics(program, "keywords"));

    [Fact]
    public void A_vouch_in_copied_code_is_unneeded_once_and_not_at_all_where_one_copy_of_its_call_is_on_a_loop()
    {
        // U59 with T33 and J4: the word stands once in the text, so one warning asks to take it out, and none where a copy needs it: the call
        // for a `string` runs in the actor's own message and the one for an `int` in the top-level code alone, and without the word the first
        // is `call-loop`
        const string server = "actor Server {\n    pub int Get() => 1\n\n    pub int Turn(Server other) => 2\n}\n\n";
        const string ask = "int Ask<T>(T value, Server to) {\n    n = T.Kind == TypeKind.Int ? 1 : 2\n    return n + vouch to.Get()\n}\n\ns = spawn Server()\nprint(Ask(1, s))\nprint(s.Turn(spawn Server()))\n";
        Assert.Equal([(DiagnosticKind.Warning, LintIds.VouchUnneeded, 9)], Diagnostics(server + ask));
        Assert.Equal([(DiagnosticKind.Warning, LintIds.VouchUnneeded, 9)], Diagnostics(server + ask + "print(Ask(\"a\", s))\n"));
        var needed = server.Replace("=> 2", "=> Ask(\"a\", other)", StringComparison.Ordinal) + ask;
        Assert.Empty(Diagnostics(needed));
        Assert.Contains((DiagnosticKind.Error, ErrorIds.CallLoop, 9), Diagnostics(needed.Replace("vouch ", "", StringComparison.Ordinal)));
        Assert.Equal([(DiagnosticKind.Warning, LintIds.VouchUnneeded, 14)], Diagnostics(server + Twice + "s = spawn Server()\ntwice {\n    print(vouch s.Get())\n}\n", "keywords"));
    }
}
