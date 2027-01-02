using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>Y21: the changes <c>kurz test --mutate</c> makes of a program, and the tree with one of them.</summary>
public sealed class MutantTests
{
    private static (ProgramSyntax Tree, SourceText Source, IReadOnlyList<Mutant> Mutants) Read(string text)
    {
        var source = SourceText.FromString("a.kz", text);
        var problems = new DiagnosticBag();
        var tree = Parser.Parse(source, problems);
        Assert.False(problems.HasErrors);
        return (tree, source, Mutants.Of(tree, source));
    }

    private static string[] Words(string text) => [.. Read(text).Mutants.Select(m => m.Words)];

    [Theory]
    [InlineData("a + b", "`+` changed to `-`")]
    [InlineData("a - b", "`-` changed to `+`")]
    [InlineData("a * b", "`*` changed to `/`")]
    [InlineData("a / b", "`/` changed to `*`")]
    [InlineData("a % b", "`%` changed to `*`")]
    [InlineData("a +% b", "`+%` changed to `-%`")]
    [InlineData("a < b", "`<` changed to `<=`, `<` changed to `>=`")]
    [InlineData("a <= b", "`<=` changed to `<`, `<=` changed to `>`")]
    [InlineData("a > b", "`>` changed to `>=`, `>` changed to `<=`")]
    [InlineData("a >= b", "`>=` changed to `>`, `>=` changed to `<`")]
    [InlineData("a == b", "`==` changed to `!=`")]
    [InlineData("a != b", "`!=` changed to `==`")]
    [InlineData("a && b", "`&&` changed to `||`")]
    [InlineData("a || b", "`||` changed to `&&`")]
    [InlineData("!a", "`!` taken out")]
    [InlineData("-a", "`-` taken out")]
    [InlineData("~a", "")]
    [InlineData("a & b", "")]
    [InlineData("true", "`true` changed to `false`")]
    [InlineData("false", "`false` changed to `true`")]
    [InlineData("42", "`42` changed to `0`")]
    [InlineData("0", "`0` changed to `1`")]
    [InlineData("0xFF", "`0xFF` changed to `0`")]
    [InlineData("1.5", "`1.5` changed to `0.0`")]
    [InlineData("0.0", "`0.0` changed to `1.0`")]
    [InlineData("0.0e5", "`0.0e5` changed to `1.0`")]
    [InlineData("\"x\"", "the string changed to `\"\"`")]
    [InlineData("\"\"", "the string changed to `\"mutant\"`")]
    [InlineData("\"n {a}\"", "the string changed to `\"\"`")]
    [InlineData("a ? b : c", "the condition of `?` turned")]
    [InlineData("a", "")]
    public void An_expression_has_these_changes(string expression, string words) =>
        Assert.Equal(words.Length == 0 ? [] : words.Split(", "), Words($"int F(int a, int b, int c) => {expression}\n"));

    [Fact]
    public void A_statement_is_taken_out_and_a_condition_is_turned_where_no_change_inside_it_does_the_same()
    {
        Assert.Equal(
            ["`total = a` taken out", "the condition `Ready(a)` turned", "`Go(a)` taken out", "`<` changed to `<=`", "`<` changed to `>=`", "`p.X = a` taken out"],
            Words("void F(int a, P p) {\n    total = a\n    if Ready(a) {\n        Go(a)\n    }\n\n    while a < total {\n        p.X = a\n    }\n}\n"));
        Assert.Equal(["the condition `(a && b)` turned", "`&&` changed to `||`"], Words("void F(bool a, bool b) {\n    while (a && b) {\n    }\n}\n"));
        // the words are the code alone: no comment after it, no block on its line and no brace of one around it
        Assert.Equal(["the condition `Ready(a)` turned", "`Go(a)` taken out"], Words("void F(int a) {\n    if Ready(a) { // a comment\n        Go(a) // another\n    }\n}\n"));
        Assert.Equal(["the condition `Ready(a)` turned", "`Go(a)` taken out", "`Stop()` taken out"], Words("void F(int a) {\n    if Ready(a) { Go(a) } else { Stop() }\n}\n"));
        Assert.Equal(["`Each(x => { Go(x) })` taken out", "`Go(x)` taken out"], Words("void F() {\n    Each(x => { Go(x) })\n}\n"));
        Assert.Equal(["`send c.Add(a)` taken out"], Words("void F(int a, Counter c) {\n    send c.Add(a)\n}\n"));
        // M12: `+=` and its kin are taken out as an assignment is, and changed as the operator is that they are made of
        Assert.Equal(["`n += 2` taken out", "`+=` changed to `-=`", "`2` changed to `0`"], Words("void F(mut int n) {\n    n += 2\n}\n"));
        Assert.Equal(["`n <<= a` taken out"], Words("void F(mut int n, int a) {\n    n <<= a\n}\n"));
        Assert.Equal(["`xs[Pick(a)] <<= Go(a)` taken out"], Words("void F(mut List<int> xs, int a) {\n    xs[Pick(a)] <<= Go(a)\n}\n"));
    }

    [Fact]
    public void A_compound_assignment_is_taken_out_with_what_its_line_calls()
    {
        // Y21, M12: the variables that hold the value and the index stand in front of the assignment, and go with it
        var (tree, _, mutants) = Read("void F(mut List<int> xs, int a) {\n    xs[Pick(a)] <<= Go(a)\n}\n");
        Assert.Contains("Pick", SyntaxPrinter.Print(tree), StringComparison.Ordinal);
        var changed = SyntaxPrinter.Print(Mutants.With(tree, Assert.Single(mutants)));
        Assert.DoesNotContain("Pick", changed, StringComparison.Ordinal);
        Assert.DoesNotContain("Go", changed, StringComparison.Ordinal);
    }

    [Fact]
    public void The_code_of_a_program_that_a_test_can_run_is_changed_and_no_other()
    {
        Assert.Equal(
            ["`1` changed to `0`", "`2` changed to `0`", "`3` changed to `0`", "`4` changed to `0`"],
            Words("class C(int A = 1) {\n    int B = 2\n    pub int M() => 3\n}\n\nint F(int a = 4) => a\n\nprint(5)\n\ntest \"t\" {\n    check F(6) == 7\n}\n"));
    }

    [Fact]
    public void A_place_of_a_keyword_s_template_is_one_change_in_every_use_and_the_code_of_a_std_keyword_is_none()
    {
        var (tree, source, mutants) = Read("keyword twice <int n> {\n    m = n * 2\n    m\n}\n\nint F() => twice 4\nint G() => twice 5\n");
        Assert.Equal(["`m = n * 2` taken out", "`*` changed to `/`", "`2` changed to `0`", "`m` taken out", "`4` changed to `0`", "`5` changed to `0`"], mutants.Select(m => m.Words));
        var changed = Mutants.With(tree, mutants[1]);
        Assert.Equal(["`m = n * 2` taken out", "`/` changed to `*`", "`2` changed to `0`", "`m` taken out", "`4` changed to `0`", "`5` changed to `0`"], Mutants.Of(changed, source).Select(m => m.Words));
        Assert.Equal(["`3` changed to `0`", "`Go()` taken out", "`Stop()` taken out"], Words("void F() {\n    retry 3 {\n        Go()\n    } else {\n        Stop()\n    }\n}\n"));
    }

    [Fact]
    public void A_change_leaves_the_tree_it_is_made_of_as_it_was_and_the_line_of_each_node()
    {
        var (tree, source, mutants) = Read("int F(int a) => a + 1\n\nint G(int a) {\n    b = a\n    return b\n}\n");
        var before = SyntaxPrinter.Print(tree);
        foreach (var mutant in mutants)
        {
            var changed = Mutants.With(tree, mutant);
            Assert.NotEqual(before, SyntaxPrinter.Print(changed));
            Assert.Equal(tree.Statements.Select(s => s.Line), changed.Statements.Select(s => s.Line));
            Assert.Single(tree.Statements.Zip(changed.Statements), p => !ReferenceEquals(p.First, p.Second));
        }

        Assert.Equal(before, SyntaxPrinter.Print(tree));
        Assert.Equal([1, 1, 4], mutants.Select(m => source.Text[..m.Offset].Split('\n').Length));
    }
}
