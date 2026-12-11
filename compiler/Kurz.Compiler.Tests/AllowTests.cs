using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The mark that silences a lint (E5 to E7; design record, section 12, the owner, 2026-12-04, issue 736, comments 7407329705 and
/// 7407383006): <c>allow</c> and the ids of lints before a statement silence those lints on the lines of the statement, before a block on
/// the lines of the block (assumed: both forms, the reading of an answer that names two options, as section 12 says), every lint by its id, each beside the same program without the mark, which warns; a mark that silences nothing
/// is <c>allow-unneeded</c>, an id that names no lint <c>unknown-lint</c>, and a variable may be named <c>allow</c>. The forms the answers
/// give no reading of are <c>not supported</c>, each beside a form that builds. <c>CommandTests</c> holds <c>--warnings-as-errors</c> (E8).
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
        Assert.Equal(4, LintIds.All.Count);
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
        // section 6, the owner, 2026-12-08, issue 39, comment 7521616278, Q-b), so `allow x = 1` is `syntax` at its line, alone, its text
        // naming the mark, and no `unknown-lint` for `x` (the owner's instruction, issue 39, comment 7543506745, for Q-c of comment
        // 7537849984); the control writes another name in the place of `allow`, which the parser reads as a declaration with a type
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
        // E5: the answer names a mark before a statement and one before a block, read as both forms (assumed: the reading of an answer
        // that names two options, as section 12 says), and the answers give no reading of one before a declaration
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
}
