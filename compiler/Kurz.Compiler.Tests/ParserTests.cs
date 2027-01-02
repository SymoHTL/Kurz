using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The parser against chapters 1 to 12 of the reference: the forms of chapters 1 to 11, the ids and
/// lines of chapter 12. A tree is pinned as the one
/// line <see cref="SyntaxPrinter"/> writes for it; an error by its id and its line (E2).
/// </summary>
public sealed class ParserTests
{
    private static (ProgramSyntax Program, DiagnosticBag Diagnostics) Parse(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        return (tree, diagnostics);
    }

    /// <summary>The printed tree of a program that parses without a diagnostic.</summary>
    private static string Tree(string program)
    {
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        return SyntaxPrinter.Print(tree);
    }

    private static List<(string Id, int Line)> Errors(string program) =>
        Parse(program).Diagnostics.Items.Select(d => (d.Id, d.Line)).ToList();

    [Theory]
    [InlineData("x = 4\nprint(x + 5)", "(assign-or-declare x (int 4)) (call print (+ x (int 5)))")]
    [InlineData("mut x = 4", "(mut-declare x (int 4))")]
    [InlineData("int x = 4", "(declare int x (int 4))")]
    [InlineData("mut int x = 4", "(mut-declare int x (int 4))")]
    [InlineData("mut Node? node = Node(1, null)", "(mut-declare Node? node (call Node (int 1), null))")]
    [InlineData("string? other = null", "(declare string? other null)")]
    [InlineData("int | NotFound result = Find(1)", "(declare int | NotFound result (call Find (int 1)))")]
    [InlineData("mut xs = List<int>()", "(mut-declare xs (call List<int>))")]
    [InlineData("c = Club(List<weak Person?>())", "(assign-or-declare c (call Club (call List<weak Person?>)))")]
    public void A_declaration_or_an_assignment_takes_its_form(string program, string tree)
    {
        // V1: `x = 4` declares, and V8: the same line assigns where `x` exists, so the tree keeps both readings; V2: `mut`; V3 and V4:
        // a written type, with `mut` before it; N1: `Node?`; D9: a union type; T17: type arguments as in C#; R5: `weak Person?`
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("f.Type x = f.Get(value)", "(declare f.Type x (call (. f Get) value))")]
    [InlineData("print(Read<f.Type>(text))", "(call print (call Read<f.Type> text))")]
    [InlineData("List<f.Type> xs = List<f.Type>()", "(declare List<f.Type> xs (call List<f.Type>))")]
    [InlineData("a.b = 1", "(assign (. a b) (int 1))")]
    [InlineData("print(f(a < b.c, d > (e)))", "(call print (call f (call a<b.c, d> e)))")]
    [InlineData("print(int.Parse(s))", "(call print (call (. int Parse) s))")]
    [InlineData("match k {\n    TypeKind.Data => print(1)\n}", "(match k [((. TypeKind Data) => (call print (int 1)))])")]
    public void A_dotted_name_stands_as_a_type_where_a_type_stands(string program, string tree)
    {
        // T33: `f.Type` of a loop over `T.Fields` is a type, in a declaration and as a type argument, and so a dotted name among the type
        // arguments of a call, as C# reads `a<b.c, d>(e)`; a path assigned, a member of a built-in type's name and a value named in an
        // arm keep their forms
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("int Add(int a, int b) =>\n    a + b", "(function int Add(int a, int b) => (+ a b))")]
    [InlineData("total = 1 +\n    2 +\n    3", "(assign-or-declare total (+ (+ (int 1) (int 2)) (int 3)))")]
    [InlineData("count = xs\n    .Where(x => x > 1)\n    .Count", "(assign-or-declare count (. (call (. xs Where) (lambda (x) (> x (int 1)))) Count))")]
    [InlineData("print(Add(\n    total,\n    total\n))", "(call print (call Add total, total))")]
    [InlineData("x =\n    5", "(assign-or-declare x (int 5))")]
    [InlineData("big = xs.Where(x => {\n    total = total + x\n    return x > 0\n})", "(assign-or-declare big (call (. xs Where) (lambda (x) {(assign-or-declare total (+ total x)) (return (> x (int 0)))})))")]
    public void A_statement_continues_on_the_next_line_only_as_l4_says(string program, string tree)
    {
        // L4: a statement continues after `=>`, a binary operator or `=`, inside an open `(`, and before a line that starts with `.`;
        // a lambda's block (F7) holds statements of its own
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("print(1 + 2 * 3)", "(call print (+ (int 1) (* (int 2) (int 3))))")]
    [InlineData("print(-7 / 2)", "(call print (/ (- (int 7)) (int 2)))")]
    [InlineData("print(!(1 == 1) || 3 >= 3)", "(call print (|| (! (paren (== (int 1) (int 1)))) (>= (int 3) (int 3))))")]
    [InlineData("print(1 < 2 && 2 < 3)", "(call print (&& (< (int 1) (int 2)) (< (int 2) (int 3))))")]
    [InlineData("print(6 & 3 | 1 ^ 2)", "(call print (| (& (int 6) (int 3)) (^ (int 1) (int 2))))")]
    [InlineData("print(1 << 4 + 1)", "(call print (<< (int 1) (+ (int 4) (int 1))))")]
    [InlineData("print(~6)", "(call print (~ (int 6)))")]
    [InlineData("print(a ?? b ?? c)", "(call print (?? a (?? b c)))")]
    [InlineData("print(n +% 1 *% 2)", "(call print (+% n (*% (int 1) (int 2))))")]
    [InlineData("print(a == b != c)", "(call print (!= (== a b) c))")]
    [InlineData("print(1 < 2 == true)", "(call print (== (< (int 1) (int 2)) true))")]
    [InlineData("print(1..n + 1)", "(call print (.. (int 1) (+ n (int 1))))")]
    [InlineData("print(1..n << 1)", "(call print (.. (int 1) (<< n (int 1))))")]
    [InlineData("print(a < 1..n)", "(call print (< a (.. (int 1) n)))")]
    [InlineData("print(1..n == r)", "(call print (== (.. (int 1) n) r))")]
    [InlineData("print(a ?? b ? c : d)", "(call print (?: (?? a b) c d))")] // T40: less tightly than `??`, as in C#
    [InlineData("print(a ? b : c ? d : e)", "(call print (?: a b (?: c d e)))")] // grouping to the right
    [InlineData("print(a ? b ? c : d : e)", "(call print (?: a (?: b c d) e))")]
    [InlineData("print(a || b ? c + 1 : d)", "(call print (?: (|| a b) (+ c (int 1)) d))")]
    [InlineData("print(a ?\n    b :\n    c)", "(call print (?: a b c))")] // L4: the line goes on after the `?` and the `:`
    [InlineData("print(a ? b?.c : d?[0])", "(call print (?: a (?. b c) (index d (int 0))))")] // N5: `?.` and `?[` stay N5's
    public void Operators_bind_as_t18_t22_t12_and_n4_say(string program, string tree)
    {
        // T18, T22 and T12: "the precedence they have in C#", `+%` and `-%` with `+` and `-`, `*%` with `*`; N4: `??` as in C#;
        // where a range binds is a reading (README), pinned by the last four cases: below `+ - << >>`, above the comparisons
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("print(c ? [1] : d)", "(call print (?: c (list (int 1)) d))")]
    [InlineData("print(c ?[1] : d)", "(call print (?: c (list (int 1)) d))")] // no space parts them
    [InlineData("print(c ? [] : d)", "(call print (?: c (list) d))")]
    [InlineData("print(c ? [1])", "(call print (index c (int 1)))")] // the control: no `:`, so N5's index
    [InlineData("print(c?[1] ?? d)", "(call print (?? (index c (int 1)) d))")]
    [InlineData("print(c ? x?[0] : y)", "(call print (?: c (index x (int 0)) y))")] // the one `:` is the first `?`'s
    [InlineData("print(c ? x ? [0] : y : z)", "(call print (?: c (?: x (list (int 0)) y) z))")]
    [InlineData("print(c ? d ? x?[0] : y : z)", "(call print (?: c (?: d (index x (int 0)) y) z))")]
    [InlineData("print(a ? [1] : b ? [2] : [3])", "(call print (?: a (list (int 1)) (?: b (list (int 2)) (list (int 3)))))")]
    [InlineData("print(a ? b ? [1] : [2] : [3])", "(call print (?: a (?: b (list (int 1)) (list (int 2))) (list (int 3))))")]
    [InlineData("print(x?[0] ? y : z)", "(call print (?: (index x (int 0)) y z))")] // the `:` is the `?`'s after it
    [InlineData("print(x?[0] == 1 ? [1] : z)", "(call print (?: (== (index x (int 0)) (int 1)) (list (int 1)) z))")]
    [InlineData("print(c ? [x?[0]] : z)", "(call print (?: c (list (index x (int 0))) z))")] // a `:` outside the brackets
    [InlineData("print(c ? [d ? [1] : e] : z)", "(call print (?: c (list (?: d (list (int 1)) e)) z))")]
    [InlineData("print(c ? (x?[0]) : z)", "(call print (?: c (paren (index x (int 0))) z))")]
    [InlineData("print(x?[0], b: 1)", "(call print (index x (int 0)), b: (int 1))")] // a named argument's `:` stands after the `,`
    [InlineData("print(b: x?[0], c: 1)", "(call print b: (index x (int 0)), c: (int 1))")]
    [InlineData("print(c ? [F<A, B>(1)] : z)", "(call print (?: c (list (call F<A, B> (int 1))) z))")]
    [InlineData("print(c ? [1].F<A, B>(1) : z)", "(call print (?: c (call (. (list (int 1)) F)<A, B> (int 1)) z))")] // the `,` of type arguments ends no expression
    [InlineData("print(c ? [1] : z, x?[0])", "(call print (?: c (list (int 1)) z), (index x (int 0)))")]
    [InlineData("x = c ? [1] :\n    d ? [2] :\n    [3]", "(assign-or-declare x (?: c (list (int 1)) (?: d (list (int 2)) (list (int 3)))))")] // L4
    [InlineData("x = c ? [1]\ny = c ? 2 : 3", "(assign-or-declare x (index c (int 1))) (assign-or-declare y (?: c (int 2) (int 3)))")] // a line's end ends it
    [InlineData("x = c ? [1]\n    .F() : d", "(assign-or-declare x (?: c (call (. (list (int 1)) F)) d))")]
    [InlineData("x = (c ? [1]\n    : d)", "(assign-or-declare x (paren (?: c (list (int 1)) d)))")] // no line ends in a parenthesis
    [InlineData("f = x => x ? [1] : [2]", "(assign-or-declare f (lambda (x) (?: x (list (int 1)) (list (int 2)))))")]
    public void A_question_mark_before_a_bracket_is_a_conditional_s_where_a_colon_is_left_for_it(string program, string tree) =>
        Assert.Equal(tree, Tree(program)); // T40 with N5 (issue K1061; assumed), as C# reads a list literal there since version 12

    [Fact]
    public void Conditionals_of_list_literals_are_read_once_however_deep_they_nest()
    {
        // T40: the `:` of an expression are counted once for every `?` in it, so that nested lists and a chain of conditionals parse in the
        // time their tokens take; a reading that tried both sides of each `?` would take 2 to the 60 of them here
        var nested = string.Concat(Enumerable.Repeat("c ? [", 60)) + "1" + string.Concat(Enumerable.Repeat("] : []", 60));
        Assert.Empty(Errors($"print({nested})"));
        var chained = string.Concat(Enumerable.Repeat("c ? [1] : ", 2000)) + "x?[0]";
        Assert.Empty(Errors($"print({chained})"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors($"print({chained} : 2 : 3)")); // the control: a `:` no `?` is left for
    }

    [Theory]
    [InlineData("for i in 1..3 {\n    print(i)\n}", "(for i in (.. (int 1) (int 3)) {(call print i)})")]
    [InlineData("for i in 0..<xs.Count {\n    print(xs[i])\n}", "(for i in (..< (int 0) (. xs Count)) {(call print (index xs i))})")]
    [InlineData("for i in a..<n {\n}", "(for i in (..< a n) {})")]
    public void A_range_has_two_ends(string program, string tree)
    {
        // C8: `a..b` and `a..<b` in a `for ... in`, which C6 writes; M9: `xs.Count` and `xs[i]`
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("print(xs[1..])", "(call print (index xs (.. (int 1) open)))")]
    [InlineData("print(xs[..<b])", "(call print (index xs (..< open b)))")]
    [InlineData("print(xs[..b])", "(call print (index xs (.. open b)))")]
    [InlineData("print(xs[\n    a + 1..\n])", "(call print (index xs (.. (+ a (int 1)) open)))")]
    [InlineData("print(xs[\n    ..<\n    2\n])", "(call print (index xs (..< open (int 2))))")]
    [InlineData("print(xs[ys[1..][0]..])", "(call print (index xs (.. (index (index ys (.. (int 1) open)) (int 0)) open)))")]
    public void A_range_in_an_index_leaves_one_end_out(string program, string tree)
    {
        // M9: `xs[a..]`, `xs[..<b]` and `xs[..b]`, on lines of their own inside the brackets too (L4)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("print(xs[..])", "a range in an index has a start or an end; `ys = xs` gives a list of its own already (M9, M3)")]
    [InlineData("print(xs[..<])", "a range in an index has a start or an end; `ys = xs` gives a list of its own already (M9, M3)")]
    [InlineData("print(xs[^1])", "`^` counts no position from the end: write `xs[xs.Count - 1]` for `xs[^1]` and `xs[..<xs.Count - 1]` for `xs[..^1]` (M9)")]
    [InlineData("print(xs[^2..])", "`^` counts no position from the end: write `xs[xs.Count - 1]` for `xs[^1]` and `xs[..<xs.Count - 1]` for `xs[..^1]` (M9)")]
    [InlineData("print(xs[..^1])", "`^` counts no position from the end: write `xs[xs.Count - 1]` for `xs[^1]` and `xs[..<xs.Count - 1]` for `xs[..^1]` (M9)")]
    [InlineData("print(xs[0..^1])", "`^` counts no position from the end: write `xs[xs.Count - 1]` for `xs[^1]` and `xs[..<xs.Count - 1]` for `xs[..^1]` (M9)")]
    [InlineData("print(xs[1..<])", "a range of `..<` has an end; the items of a list from a position on are `xs[a..]` (M9, C8)")]
    [InlineData("for i in 0.. {\n}", "a range with an open end stands in an index alone, as in `xs[a..]`: write both ends (C8, M9)")]
    [InlineData("for i in ..5 {\n}", "a range with an open end stands in an index alone, as in `xs[a..]`: write both ends (C8, M9)")]
    [InlineData("for i in ..<5 {\n}", "a range with an open end stands in an index alone, as in `xs[a..]`: write both ends (C8, M9)")]
    [InlineData("x = ..5", "a range with an open end stands in an index alone, as in `xs[a..]`: write both ends (C8, M9)")]
    [InlineData("print(F(..<3))", "a range with an open end stands in an index alone, as in `xs[a..]`: write both ends (C8, M9)")]
    [InlineData("b = [..a]", "`..` before an item of a list is no part of the language (M11, E4)")]
    [InlineData("for i in 0..< {\n}", "a range of `..<` has an end; the items of a list from a position on are `xs[a..]` (M9, C8)")]
    public void A_range_with_an_open_end_that_has_no_meaning_says_what_to_write(string program, string text)
    {
        // C8, M9: `^` and the `..` before an item of a list are C#'s
        var error = Assert.Single(Parse(program).Diagnostics.Items);
        Assert.Equal((ErrorIds.Syntax, 1), (error.Id, error.Line));
        Assert.Equal(text, error.Message);
    }

    /// <summary>
    /// M9, C8: an index is open for what stands between its own brackets alone: neither for the statements of a block inside it, nor for the arms of
    /// a <c>match</c>, nor for a statement after one whose index failed.
    /// </summary>
    [Theory]
    [InlineData("print(xs[F(1, ,)])\nr = F([1..])", 2)]
    [InlineData("y = xs[F(() => {\n    ys = [1..]\n    return 0\n})]", 2)]
    [InlineData("y = xs[match n {\n    1 => F([1..])\n    else => 0\n}]", 2)]
    [InlineData("print(xs[ys[F(() => {\n    return 0\n})]..])\nr = F([1..])", 4)]
    public void An_index_is_open_between_its_own_brackets_alone(string program, int line)
    {
        const string Text = "a range with an open end stands in an index alone, as in `xs[a..]`: write both ends (C8, M9)";
        Assert.Contains(Parse(program).Diagnostics.Items, d => (d.Id, d.Line, d.Message) == (ErrorIds.Syntax, line, Text));
    }

    [Theory]
    [InlineData("for k, v in ages {\n    print(k)\n}", "(for k, v in ages {(call print k)})")]
    [InlineData("for e in ages {\n    print(e.Key)\n}", "(for e in ages {(call print (. e Key))})")]
    public void A_loop_over_a_map_takes_one_name_or_two(string program, string tree)
    {
        // C6: `for e in map` and `for key, value in map`, the second under any name (section 4)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("n * n", "(* n n)")]
    [InlineData("m * F(n)", "(* m (call F n))")]
    [InlineData("m * F(n) within d", "(* m (call F n (within d)))")] // U39: the clause of a call
    [InlineData("m * F(n) within 2s", "(* m (call F n (within (unit 2s))))")]
    [InlineData("m * n < 7", "(< (* m n) (int 7))")]
    [InlineData("m * n < F(k)", "(< (* m n) (call F k))")]
    [InlineData("x = match n {\n    1 => m * n\n    else => m * F(n)\n}", "(assign-or-declare x (match-expression n [((int 1) => (* m n)) (else => (* m (call F n)))]))")]
    [InlineData("x = match n {\n    1 => N * N\n    else => 0\n}", "(assign-or-declare x (match-expression n [((int 1) => (* N N)) (else => (int 0))]))")] // a capital in an arm that gives a value (T35)
    [InlineData("node* p = q", "(declare node* p q)")] // before `=` a type whose name starts with a small letter
    [InlineData("node* First() {\n    return null\n}", "(function node* First() {(return null)})")] // and before a function's parentheses and body
    [InlineData("node* First() => null", "(function node* First() => null)")]
    [InlineData("node* First() within 2s => null", "(function node* First() (within (unit 2s)) => null)")] // U39: the clause of a declaration
    [InlineData("node* First(int n) requires n > 0 {\n    return null\n}", null)] // I1
    [InlineData("node* First<T, U>(List<List<T>> x) {\n    return null\n}", null)] // T19
    [InlineData("q.Count * n", "(* (. q Count) n)")] // issue K1168: a dotted name as its first name is
    [InlineData("q.Goods.Count * F(n)", "(* (. (. q Goods) Count) (call F n))")]
    [InlineData("q.Count * n < 7", "(< (* (. q Count) n) (int 7))")]
    [InlineData("x = match n {\n    1 => Q.Top * n\n    else => 0\n}", "(assign-or-declare x (match-expression n [((int 1) => (* (. Q Top) n)) (else => (int 0))]))")]
    [InlineData("q.Node* p = r", "(declare q.Node* p r)")]
    [InlineData("q.Node* First() => null", "(function q.Node* First() => null)")]
    [InlineData("yes ? F(3) : 1", "(?: yes (call F (int 3)) (int 1))")] // issue K1222: no function whose result is a `yes` that may be `null`
    [InlineData("q.Yes ? F(n) : 1", "(?: (. q Yes) (call F n) (int 1))")]
    [InlineData("yes ? n < 3 : no", "(?: yes (< n (int 3)) no)")]
    [InlineData("yes ? n < 3 : m > (2)", "(?: yes (< n (int 3)) (> m (paren (int 2))))")]
    [InlineData("x = match n {\n    1 => yes ? F(3) : 1\n    else => On ? F(n) : 1\n}", "(assign-or-declare x (match-expression n [((int 1) => (?: yes (call F (int 3)) (int 1))) (else => (?: On (call F n) (int 1)))]))")]
    [InlineData("node? p = q", "(declare node? p q)")]
    [InlineData("node? First() {\n    return null\n}", "(function node? First() {(return null)})")]
    [InlineData("node? First() => null", "(function node? First() => null)")]
    [InlineData("Node? First() => null", "(function Node? First() => null)")]
    [InlineData("Node* p = q", "(declare Node* p q)")]
    [InlineData("int* p = q", "(declare int* p q)")]
    public void A_name_with_a_small_letter_before_a_star_and_a_name_starts_a_product(string program, string? tree)
    {
        // R10 with V3: issues K971 and K975, a type of a program starting with a capital or standing before `=` or a function's body
        var read = Tree(program);
        if (tree is not null)
        {
            Assert.Equal(tree, read);
        }
        else
        {
            Assert.StartsWith("(function node* First", read, StringComparison.Ordinal); // the printer writes the rest of a signature its own way
        }
    }

    [Theory]
    [InlineData("Node* p")]
    [InlineData("N * N")]
    [InlineData("int* p")]
    public void A_pointer_with_no_value_whose_type_starts_with_a_capital_or_is_built_in_is_a_declaration(string program) =>
        Assert.Equal([("syntax", 1)], Errors(program)); // V3, E4: issue K696

    [Theory]
    [InlineData("for k, 1 in ages {\n}", "syntax")]
    [InlineData("for k, v, w in ages {\n}", "syntax")]
    [InlineData("for k, in ages {\n}", "reserved-word syntax")] // L12: `in` stands where the second name is declared
    public void A_loop_takes_at_most_two_names(string program, string ids)
    {
        Assert.Equal(ids.Split(' ').Select(id => (id, 1)).ToList(), Errors(program).ToList());
    }

    [Fact]
    public void A_loop_takes_an_else_after_its_block_on_the_line_of_its_closing_brace()
    {
        // S16: the arms of a postfix `else` after the loop's block, as after a call (O5; section 12)
        Assert.Equal(
            "(for line in (call (. f Lines)) {(call print line)} else [(IoError e => (call print e))])",
            Tree("for line in f.Lines() {\n    print(line)\n} else {\n    IoError e => print(e)\n}"));
        Assert.Equal("(for line in (call (. f Lines)) {(call print line)})", Tree("for line in f.Lines() {\n    print(line)\n}")); // and none without one

        // an `else` on a line of its own is no part of the loop: E4's `syntax` at its line, as after an `if` (C2)
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("for line in f.Lines() {\n    print(line)\n}\nelse {\n    IoError e => print(e)\n}").ToList());
    }

    [Fact]
    public void If_else_if_and_else_follow_the_closing_brace()
    {
        // C1: `if` with its block; C2: `else` and `else if` after the closing brace on its line; F3: a block body with `return`
        var program = "int Sign(int n) {\n    if n > 0 {\n        return 1\n    } else if n < 0 {\n        return -1\n    } else {\n        return 0\n    }\n}";
        Assert.Equal(
            "(function int Sign(int n) {(if (> n (int 0)) {(return (int 1))} else (if (< n (int 0)) {(return (- (int 1)))} else {(return (int 0))}))})",
            Tree(program));
    }

    [Fact]
    public void A_condition_in_parentheses_is_an_expression_like_any_other()
    {
        // C1: the condition stands without parentheses, and a parenthesized one is a parenthesized expression, kept in the tree
        Assert.Equal("(if (paren (> x (int 5))) {(call print (string \"big\"))})", Tree("if (x > 5) {\n    print(\"big\")\n}"));
    }

    [Theory]
    [InlineData("x = 7\nif x > 5 print(x)", 2, "(assign-or-declare x (int 7)) (if (> x (int 5)) {(call print x)})")]
    [InlineData("x = 7\nif x > 5\n{\n    print(\"big\")\n}", 2, "(assign-or-declare x (int 7)) (if (> x (int 5)) {(call print (string \"big\"))})")]
    [InlineData("while i < 3\n{\n    i = i + 1\n}", 1, "(while (< i (int 3)) {(assign-or-declare i (+ i (int 1)))})")]
    [InlineData("if x {\n    print(1)\n} else print(2)", 3, "(if x {(call print (int 1))} else {(call print (int 2))})")]
    [InlineData("if a &&\n    b\n{\n    print(1)\n}", 2, "(if (&& a b) {(call print (int 1))})")]
    public void A_block_that_does_not_open_on_the_line_of_the_condition_is_braces_required_at_that_line(string program, int line, string tree)
    {
        // C1: the block opens on the line where the condition ends, so a `{` on the next line or a statement in its place is
        // `braces-required` there, at the condition's last line when it runs over lines; C2: the same for the block of `else`; C5: `while`
        var (parsed, diagnostics) = Parse(program);
        Assert.Equal([(ErrorIds.BracesRequired, line)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal(tree, SyntaxPrinter.Print(parsed));
    }

    [Fact]
    public void An_else_on_a_line_of_its_own_is_syntax_at_its_line_and_the_branch_still_parses()
    {
        // C2: `else` follows the closing brace on its line; one on a line of its own is `syntax`, which E4 lists (decided), and the
        // branch parses so that the one error stands
        var (tree, diagnostics) = Parse("if a {\n    print(1)\n}\nelse {\n    print(2)\n}");
        Assert.Equal([(ErrorIds.Syntax, 4)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(if a {(call print (int 1))} else {(call print (int 2))})", SyntaxPrinter.Print(tree));
    }

    [Fact]
    public void The_three_part_for_is_one_syntax_error_and_the_lines_after_it_parse()
    {
        // C8: there is no three-part `for`; E4 lists it as `syntax`; E1: one error, and the next statement parses
        var (tree, diagnostics) = Parse("for (i = 0; i < 3; i++) {\n    print(i)\n}\nprint(9)");
        Assert.Equal([(ErrorIds.Syntax, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 9))", SyntaxPrinter.Print(tree));
    }

    [Fact]
    public void A_semicolon_between_two_statements_is_semicolon_and_both_statements_parse()
    {
        // L5 (decided): a `;` that ends a statement is `semicolon` at its line, and both statements parse
        var (tree, diagnostics) = Parse("a = 1\nprint(a); print(a + 1)");
        Assert.Equal([(ErrorIds.Semicolon, 2)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(assign-or-declare a (int 1)) (call print a) (call print (+ a (int 1)))", SyntaxPrinter.Print(tree));
    }

    [Theory]
    [InlineData(";\nprint(1)", "(call print (int 1))")]
    [InlineData("a = 1;;", "(assign-or-declare a (int 1))")]
    [InlineData("a = 1; ; print(a)", "(assign-or-declare a (int 1)) (call print a)")]
    public void A_semicolon_where_a_statement_starts_or_a_run_of_them_is_one_semicolon_error(string program, string tree)
    {
        // L5 (decided): a `;` where a statement starts, or a run of them, is one `semicolon`
        var (parsed, diagnostics) = Parse(program);
        Assert.Equal([(ErrorIds.Semicolon, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal(tree, SyntaxPrinter.Print(parsed));
    }

    [Theory]
    [InlineData("equal = 1\nprint(equal)", 1)]
    [InlineData("int = 1\nprint(1)", 1)]
    [InlineData("data Job(int match)\n\nprint(Job(1) == Job(2))", 1)]
    [InlineData("x = 1\nmut while = 2", 2)]
    [InlineData("if = 1", 1)]
    [InlineData("match = 1", 1)]
    [InlineData("mut = 1", 1)]
    [InlineData("data = 1", 1)]
    [InlineData("class = 1", 1)]
    [InlineData("x = 2\nwhile = x", 2)]
    public void A_core_word_as_a_name_is_reserved_word_at_its_line(string program, int line)
    {
        // L12: a core word (L18) or a built-in type's name (L19) as a declared name is `reserved-word` at the declaration's line; D1: a
        // field's name too. V8: `while = x` on line 2 is the error again, since the parser cannot know that it assigns
        Assert.Equal([(ErrorIds.ReservedWord, line)], Errors(program));
    }

    [Fact]
    public void An_undeclared_use_of_a_core_word_outside_the_seventeen_gets_no_front_end_error()
    {
        // the reading on L12 (README; a question for a design round): the front end reports nothing for a use, so that a declared
        // core word is used without a second error (E1); whether this `equal` is declared is the checker's to say
        Assert.Equal("(call print equal)", Tree("print(equal)"));
    }

    [Theory]
    [InlineData("print(\"{a $ b}\")")]
    [InlineData("print(\"{zähler}\")")]
    [InlineData("print((\"{a $ b}\"))")]
    public void A_bad_token_inside_an_interpolation_is_one_syntax_error(string program)
    {
        // L6: a hole holds an expression, read by the parser from the lexer's text; E1: a bad token in it is the literal's one `syntax`
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Fact]
    public void A_control_word_where_an_expression_stands_is_syntax_even_after_a_variable_of_that_name()
    {
        // L12: the declaration is `reserved-word`; `if` where an expression stands begins no statement form, so it is `syntax` (E4) at
        // its line, whatever was declared
        Assert.Equal([(ErrorIds.ReservedWord, 1), (ErrorIds.Syntax, 2)], Errors("if = 1\nprint(if)"));
    }

    /// <summary>A declaration whose type is a user type is parsed speculatively (recovery, README); the errors inside it are errors all the same, reported once (E1).</summary>
    [Theory]
    [InlineData("Job match = Job(1)", "reserved-word", 1)]
    [InlineData("Job Make(int match) => Job(match)", "reserved-word", 1)]
    [InlineData("User Find(int id) {\n    if id == 1 print(id)\n}", "braces-required", 2)]
    [InlineData("Job Make() {\n    a = 1; b = 2\n}", "semicolon", 2)]
    [InlineData("Job j = Job(\"{a $ b}\")", "syntax", 1)]
    [InlineData("Job j = Job(\"{a $ b}\")\nprint(j)", "syntax", 1)]
    public void An_error_inside_a_declaration_parsed_speculatively_is_reported_once(string program, string id, int line)
    {
        Assert.Equal([(id, line)], Errors(program));
    }

    [Fact]
    public void An_error_in_the_value_of_a_declaration_is_reported_on_its_own_line_once_the_declaration_is_committed()
    {
        // E1 with E2: the error carries the line of the token that stops making sense, inside the open `(` on line 2
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("Job j = Job(\n    1 +,\n    2)"));
    }

    [Fact]
    public void A_modifier_other_than_mut_on_a_variable_is_syntax()
    {
        // E4's general clause, as the front end reads it (the readings in compiler/README.md): V2 and V4 give a variable `mut` and nothing
        // else, so `pub` begins no declaration and the statement ends at it; the reference does not settle which id this takes, and the
        // README lists it among the questions for a design round, with the doubled modifier
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("pub x = 1\nprint(x)"));
    }

    [Fact]
    public void A_speculation_that_is_no_declaration_drops_what_it_reported()
    {
        // `Job match` reports `reserved-word` on the name, then finds neither `=` nor `(`: the statement is an
        // expression that ends too late, one `syntax`, and the dropped report does not come back
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("Job match x"));
    }

    [Fact]
    public void A_variable_named_match_stands_as_a_name_where_no_value_follows_it()
    {
        var (tree, diagnostics) = Parse("match = 1\nprint(match)\nprint(match + 1)");
        Assert.Equal([(ErrorIds.ReservedWord, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(assign-or-declare match (int 1)) (call print match) (call print (+ match (int 1)))", SyntaxPrinter.Print(tree));
    }

    [Fact]
    public void A_variable_named_match_at_the_start_of_a_statement_is_a_name_where_no_value_follows_it()
    {
        var (tree, diagnostics) = Parse("mut match = 1\nmatch.Add(1)");
        Assert.Equal([(ErrorIds.ReservedWord, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal(2, tree.Statements.Count);
        Assert.Contains("(call (. match Add) (int 1))", SyntaxPrinter.Print(tree), StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_after_a_variable_named_match_reads_as_a_match_expression()
    {
        // L12: `-` can start a value, so this is a match expression (L12 records), and its missing arms are C1's error
        Assert.Equal([(ErrorIds.ReservedWord, 1), (ErrorIds.BracesRequired, 2)], Errors("match = 1\nprint(match - 1)"));
    }

    [Theory]
    [InlineData("print(1;)")]
    [InlineData("x = xs[1;]")]
    [InlineData("data ;")]
    [InlineData("print(\"{a;}\")")]
    [InlineData("x = ;")]
    [InlineData("x = 1 +;")]
    [InlineData("enum E { A; }")]
    [InlineData("void F(int a;) {\n}")]
    public void A_semicolon_inside_a_construct_is_syntax(string program)
    {
        // L5 (decided): a `;` inside parentheses, brackets or an interpolation, or where an operand, a name, a member, a parameter or
        // an arm is expected, is `syntax` (E4), not `semicolon`
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Theory]
    [InlineData("class A {\n    ;\n}")]
    [InlineData("match x {\n    ;\n}")]
    public void A_semicolon_where_a_member_or_an_arm_starts_is_syntax(string program)
    {
        // L5 (decided): where a member or an arm is expected the `;` is `syntax` (E4) at its line
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors(program));
    }

    [Theory]
    [InlineData("if")]
    [InlineData("else")]
    [InlineData("while")]
    [InlineData("for")]
    [InlineData("in")]
    [InlineData("break")]
    [InlineData("continue")]
    [InlineData("return")]
    [InlineData("throw")]
    [InlineData("data")]
    [InlineData("class")]
    [InlineData("interface")]
    [InlineData("enum")]
    [InlineData("flags")]
    [InlineData("raw")]
    [InlineData("use")]
    [InlineData("with")]
    public void Each_of_the_seventeen_statement_words_is_syntax_where_an_expression_stands(string word)
    {
        // L12 (decided): a core word that begins a statement form is `syntax` (E4) where an expression stands, `print(if)` the record's
        // example; the seventeen are the words of L18 that begin or continue a statement form, `with` among them
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors($"print({word})"));
    }

    [Fact]
    public void An_else_after_what_is_no_call_is_syntax()
    {
        // O5 gives the postfix `else` to a call: after anything else it continues nothing, and the statement ends before it, text no rule
        // gives a meaning (E4; the reading in compiler/README.md)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = 5 else {\n    else => 0\n}\nprint(x)"));
    }

    [Theory]
    [InlineData("void F()\n{\n    print(1)\n}", 1)]
    [InlineData("raw\n{\n}", 1)]
    [InlineData("if a {\n} else\n{\n}", 2)]
    [InlineData("class A {\n    A()\n    {\n    }\n}", 2)]
    [InlineData("match x\n{\n    1 => print(1)\n}", 1)]
    [InlineData("while a &&\n    b\n{\n}", 2)]
    [InlineData("for x in a +\n    b\n{\n}", 2)]
    [InlineData("int F(\n    int a)\n{\n}", 1)]
    [InlineData("class A {\n    A(\n        int x)\n    {\n    }\n}", 2)]
    [InlineData("class A\n{\n}", 1)]
    [InlineData("data P(int X)\n{\n}", 1)]
    [InlineData("interface I\n{\n}", 1)]
    [InlineData("enum E\n{\n    A\n}", 1)]
    [InlineData("flags F\n{\n    A\n}", 1)]
    [InlineData("print(match x\n{\n    1 => 2\n})", 1)]
    [InlineData("b = f(a with\n{ X = 1 })", 1)]
    [InlineData("b = a with\n{\n    X = 1\n}", 1)]
    [InlineData("void F() {\n    int G()\n    {\n    }\n}", 2)]
    [InlineData("Job F()\n{\n}", 1)]
    [InlineData("value = Find(2) else\n{\n    else => 0\n}", 1)]
    public void Braces_required_is_raised_wherever_a_block_opens_on_the_next_line(string program, int line)
    {
        // C1 names the line for each construct: the last line of the header of a `while` or a `for`, and of an `if`'s condition; the
        // line of the `match` or of the call an `else` follows; the line of the word `else` or `raw`; the line of the name or the word
        // for a type body or the braces of `with`; and the first line of the signature for a function outside a type body or a
        // constructor (C1 records)
        Assert.Equal([(ErrorIds.BracesRequired, line)], Errors(program));
    }

    [Fact]
    public void Recovery_passes_a_block_inside_an_open_parenthesis_and_an_else_clause()
    {
        // recovery under no rule (README): after an error the rest of the statement is given up, the blocks inside it with their lines,
        // so that the next statement parses (E1 per text)
        var (lambda, first) = Parse("Run(1 +, x => {\n    a = 1\n})\nprint(9)");
        Assert.Equal([(ErrorIds.Syntax, 1)], first.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 9))", SyntaxPrinter.Print(lambda));
        var (branches, second) = Parse("if x + {\n    a = 1\n} else {\n    b = 2\n}\nprint(9)");
        Assert.Equal([(ErrorIds.Syntax, 1)], second.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 9))", SyntaxPrinter.Print(branches));
    }

    [Fact]
    public void A_double_greater_split_by_a_speculative_type_argument_list_is_whole_again_after_the_rewind()
    {
        // T17 with T22: `>>` is one operator; the speculative type-argument list (the reading on T19, README) splits it and the rewind
        // joins it again
        Assert.Equal("(assign-or-declare x (< i (>> n (int 1))))", Tree("x = i < n >> 1"));
    }

    [Fact]
    public void A_line_that_starts_with_a_conditional_member_access_continues_the_statement()
    {
        // L4: a line that starts with `?.` continues the statement as one that starts with `.` does (L4 records)
        Assert.Equal("(assign-or-declare x (?. a b))", Tree("x = a\n    ?.b"));
    }

    [Fact]
    public void A_comma_continues_the_equal_by_list_on_the_next_line()
    {
        // L4: a line that ends in a comma continues; K8 and K15: `equal by Id, Kind` names the fields that count
        Assert.Equal("(class K(int Id, int Kind) equal by Id, Kind {})", Tree("class K(int Id, int Kind) equal by Id,\n    Kind {\n}"));
    }

    [Theory]
    [InlineData("enum Color {\n    Red,\n    Green\n}")]
    [InlineData("flags Perm {\n    Read,\n    Write\n}")]
    [InlineData("b = a with {\n    Name = \"x\"\n}")]
    [InlineData("x = List<\n    int>()")]
    [InlineData("data Pair<\n    A, B>(A First, B Second)")]
    public void A_line_break_inside_the_braces_of_a_type_body_or_inside_angle_brackets_continues(string program)
    {
        // L4: a line break inside the braces of an enum, flags or with body and inside the `< >` of type arguments or type
        // parameters does not end the statement (L4 records)
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        Assert.NotEmpty(tree.Statements);
    }

    [Theory]
    [InlineData("class A :\n    B {\n}")]
    [InlineData("(int) =>\n    int f = null")]
    [InlineData("enum E { A, B, }")]
    [InlineData("flags F { A, B, }")]
    public void A_base_list_colon_and_a_function_type_arrow_continue_and_an_enum_body_takes_a_trailing_comma(string program)
    {
        // L4 (decided): a line break after the `:` of a base list continues the declaration, a line that ends in `=>` continues, and
        // "a trailing comma is accepted in an `enum` or `flags` body" (L4 records)
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        Assert.NotEmpty(tree.Statements);
    }

    [Theory]
    [InlineData("b = a with { X = 1, }")]
    [InlineData("Run(by => by.Id)")]
    [InlineData("f(by: 1)")]
    public void A_trailing_comma_in_with_and_a_core_word_as_an_untyped_parameter_or_an_argument_name_are_syntax(string program)
    {
        // L4 (decided): a trailing comma is "refused in the braces of `with`, where it is `syntax` (E4)" (L4 records); L12 (decided): a
        // core word as an untyped lambda parameter or as the name of a named argument is `syntax`
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Fact]
    public void A_typed_lambda_parameter_that_is_a_core_word_is_reserved_word_once()
    {
        // L12: a typed lambda parameter (F7) is a declaration, so its core word is `reserved-word` once, and the use adds none (E1)
        Assert.Equal([(ErrorIds.ReservedWord, 1)], Errors("f = (int by) => by"));
    }

    [Fact]
    public void A_declaration_commits_at_its_type_parameter_list_too()
    {
        // T19: `Make<T>` declares a generic function, so `<` after a name commits the speculative declaration (recovery, README);
        // without the commit at `<` the parse would be rewound and the error reported at `Make` on line 1
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("Job Make<\n    T,,>(int a) => a"));
    }

    [Fact]
    public void A_line_that_ends_in_a_carriage_return_alone_runs_on()
    {
        // L13: a lone carriage return is whitespace outside a literal (L13 records), so both statements stand on line 1, and the second
        // is text the first cannot take (E4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("a = 1\rb = 2"));
    }

    [Theory]
    [InlineData("f(1\n\n\n", 1)]
    [InlineData("f(\n    1\n\n", 2)]
    [InlineData("xs[1\n\n", 1)]
    [InlineData("if x {\n    print(1)\n\n", 2)]
    public void A_closer_missing_at_the_end_of_the_file_is_reported_at_the_last_line_with_code(string program, int line)
    {
        // E4: a `)`, `]` or `}` missing at the end of the file is reported at the last line that holds code (E4 records)
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Fact]
    public void A_reserved_word_reported_before_the_commit_is_kept_when_the_committed_parse_fails()
    {
        // L12 and E4, one error each (E1 per text): without the flush of the pending reports in FailStatement the `reserved-word`
        // would be lost
        Assert.Equal([(ErrorIds.ReservedWord, 1), (ErrorIds.Syntax, 1)], Errors("Job match = 1 +"));
    }

    [Fact]
    public void A_nested_literal_in_an_interpolation_that_ends_in_a_backslash_does_not_take_the_next_line()
    {
        // L6: a literal inside a hole ends on its line as the outer one does; L16: its unfinished escape is the first line's error, and
        // the second line is read on its own (E1 per text)
        Assert.Equal([(ErrorIds.Syntax, 1), (ErrorIds.Syntax, 2)], Errors("x = \"{f(\"a\\\nprint(1 +)"));
    }

    [Fact]
    public void An_else_arm_after_an_if_statement_as_an_arm_body_is_the_default_arm_not_an_else_clause()
    {
        // C9: the last arm can be `else`; C2: an `else` clause follows the closing brace on its line, so the `else` on the next line is
        // the arm, not a clause of the `if` that is the arm's body (C4)
        Assert.Equal(
            "(match x [((int 1) => (if y {(call print (int 1))})) (else => (call print (int 2)))])",
            Tree("match x {\n    1 => if y {\n        print(1)\n    }\n    else => print(2)\n}"));

        // so is `else v`, the arm that binds what no arm before it matched (issue K706)
        Assert.Equal(
            "(match x [((int 1) => (if y {(call print (int 1))})) (else v => (call print v))])",
            Tree("match x {\n    1 => if y {\n        print(1)\n    }\n    else v => print(v)\n}"));
    }

    [Theory]
    [InlineData("xs\n\n    .Count", "(. xs Count)")]
    [InlineData("xs\n    // the count\n    .Count", "(. xs Count)")]
    [InlineData("xs\n\n    ?.Count", "(?. xs Count)")]
    public void Empty_and_comment_lines_before_the_dot_of_a_chain_do_not_end_the_statement(string program, string tree)
    {
        // L4: a line that starts with `.` or `?.` continues the statement, "with empty lines and comment lines allowed between"
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void Every_core_word_and_type_name_as_a_variable_name_is_reserved_word()
    {
        // L12 over the whole of L18 and L19: every word of both lists as a declared name is `reserved-word`; the floor keeps the lists from
        // being read as empty
        var words = CoreWords.Syntax.Concat(CoreWords.TypeNames).ToList();
        Assert.True(words.Count >= 50, $"{words.Count} words");
        Assert.All(words, word => Assert.Equal([(ErrorIds.ReservedWord, 1)], Errors($"{word} = 1")));
    }

    [Fact]
    public void A_protected_member_parses()
    {
        // F9: `prot` exposes a member to inheriting types; K7: a field in a class body, with its modifier kept for the checker
        var (tree, diagnostics) = Parse("class A {\n    prot int x = 1\n}");
        Assert.Empty(diagnostics.Items);
        var type = Assert.IsType<TypeDeclaration>(Assert.Single(tree.Statements));
        var field = Assert.IsType<FieldDeclaration>(Assert.Single(type.Members!));
        Assert.Equal(Modifiers.Prot, field.Modifiers);
    }

    [Fact]
    public void An_internal_member_parses_and_pub_beside_it_is_syntax()
    {
        // F9: `internal` shows a member to the files of its folder, kept for the checker as `prot` is above
        var (tree, diagnostics) = Parse("class A {\n    internal static int x = 1\n}");
        Assert.Empty(diagnostics.Items);
        var type = Assert.IsType<TypeDeclaration>(Assert.Single(tree.Statements));
        var field = Assert.IsType<FieldDeclaration>(Assert.Single(type.Members!));
        Assert.Equal(Modifiers.Internal | Modifiers.Static, field.Modifiers);
        // a reading under E4's general clause, as a modifier written twice: `pub` and `internal` contradict each other, in either order,
        // as C# refuses two access modifiers (CS0107) (assumed, section 8)
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class A {\n    pub internal int x = 1\n}"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class A {\n    internal static pub int x = 1\n}"));
    }

    [Fact]
    public void A_property_in_a_type_body_is_a_method_without_parameters_read_without_a_call()
    {
        // K7 (section 4): `Type Name => expression` in a type body is a read-only property
        var (tree, diagnostics) = Parse("class Bag {\n    pub int Count => 3\n}");
        Assert.Empty(diagnostics.Items);
        var property = Assert.IsType<FunctionDeclaration>(Assert.Single(Assert.IsType<TypeDeclaration>(Assert.Single(tree.Statements)).Members!));
        Assert.Equal((true, "Count", Modifiers.Pub, 0, true), (property.Property, property.Name, property.Modifiers, property.Parameters.Count, property.ExpressionBody is not null));

        // the positive control: a method of no parameters is no property
        var (methods, _) = Parse("class Bag {\n    pub int Count() => 3\n}");
        Assert.False(Assert.IsType<FunctionDeclaration>(Assert.IsType<TypeDeclaration>(methods.Statements[0]).Members![0]).Property);
    }

    [Theory]
    [InlineData("class Bag {\n    pub int Count { get; }\n}", 2)]
    [InlineData("class Bag {\n    pub int Count {\n        get => 3\n    }\n}", 2)]
    [InlineData("class Bag {\n    pub int Count { set; }\n}", 2)]
    [InlineData("class Bag {\n    pub int Count[int i] => i\n}", 2)]
    [InlineData("int Count => 3", 1)]
    public void A_property_is_written_with_its_arrow_in_a_type_body_alone(string program, int line)
    {
        // K7: `Type Name => expression` is the one form of a property (assumed), and it stands in a
        // type body alone: C#'s accessors, and the form outside a type, are `syntax` (E4)
        Assert.Equal((ErrorIds.Syntax, line), Errors(program).First());
    }

    [Fact]
    public void The_core_words_are_the_lists_of_l18_and_l19()
    {
        // L18 and L19, word for word: the lists are closed, so the sets are pinned whole; `actor`, `spawn` and `send` by U1, `impl` by
        // section 4's block
        string[] words = ["if", "else", "match", "for", "in", "while", "break", "continue", "return", "throw", "mut", "data",
            "class", "interface", "enum", "flags", "with", "equal", "by", "pub", "prot", "internal", "static", "this", "virtual",
            "override", "weak", "raw", "use", "void", "true", "false", "null", "asm", "naked", "extern", "Ptr", "SizeOf", "actor", "spawn", "send",
            "impl"];
        string[] types = ["sbyte", "byte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "decimal",
            "bool", "string", "char", "duration", "timestamp", "longduration", "longtimestamp", "instant"];
        Assert.Equal(words.Order(), CoreWords.Syntax.Order());
        Assert.Equal(types.Order(), CoreWords.TypeNames.Order());
    }

    [Fact]
    public void The_body_after_a_brace_on_the_next_line_still_parses()
    {
        // C1: a type body's `{` on the next line is `braces-required` at the line of the name; the body is read all the same (E1, one error)
        var (tree, diagnostics) = Parse("class A\n{\n    int x = 1\n}");
        Assert.Equal([(ErrorIds.BracesRequired, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)).ToList());
        var type = Assert.IsType<TypeDeclaration>(Assert.Single(tree.Statements));
        Assert.IsType<FieldDeclaration>(Assert.Single(type.Members!));
    }

    [Theory]
    [InlineData("for i in 0 ..<\n    n {\n}")]
    [InlineData("for i in 0 ..\n    n {\n}")]
    public void A_range_operator_at_the_end_of_a_line_continues_the_statement(string program)
    {
        // L4 (decided): a line that ends in `..` or `..<` continues, as one that ends in a binary operator does
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        Assert.Single(tree.Statements);
    }

    [Theory]
    [InlineData("while x print(1)", 1)]
    [InlineData("for x in xs print(x)", 1)]
    [InlineData("raw print(1)", 1)]
    [InlineData("class A {\n    A() print(1)\n}", 2)]
    [InlineData("while a &&\n    b print(1)", 2)]
    [InlineData("while x\nprint(1)", 1)]
    public void A_statement_in_place_of_a_block_is_braces_required_at_the_line_of_the_construct(string program, int line)
    {
        // C1: the block is missing where it should open, `braces-required` at the construct's line (the last line of a header that
        // runs over lines); recovery (README): the statement in its place is read as the block's one statement, and `while x` with
        // its statement on the next line is the same error with an empty block
        Assert.Equal([(ErrorIds.BracesRequired, line)], Errors(program));
    }

    [Theory]
    [InlineData("match x print(1)", 1)]
    [InlineData("b = a with print(1)", 1)]
    [InlineData("enum E", 1)]
    [InlineData("match x\nprint(1)", 1)]
    [InlineData("flags F\nprint(1)", 1)]
    [InlineData("class A {\n    A(int x)\n}", 2)]
    [InlineData("int Add(int a, int b)", 1)]
    [InlineData("int F()\nprint(1)", 1)]
    public void Braces_that_are_missing_altogether_are_braces_required_at_the_line_of_the_construct(string program, int line)
    {
        // C1: a block that is missing is an error of the whole construct, at the line where it should have opened (C1 records); a
        // constructor's body and the body of a function outside a type body are C1's too, and a function signature at the top
        // level that ends its line is no bodiless form (K7: that form is an interface member's)
        Assert.Equal([(ErrorIds.BracesRequired, line)], Errors(program));
    }

    // F20 (issue K1454): a type inside a block is told by its name, and where that is missing as a type alone
    [Theory]
    [InlineData("void G() {\n    enum {\n    }\n}", "a type stands at the top level of a file, outside every block (F20)")]
    [InlineData("void G() {\n    enum Tint {\n        Red\n    }\n}", "`Tint` is a type, and a type stands at the top level of a file, outside every block (F20)")]
    public void A_type_inside_a_block_is_told_by_the_name_it_has(string program, string message) =>
        Assert.Equal(message, Assert.Single(Parse(program).Diagnostics.Items).Message);

    [Fact]
    public void The_shapes_the_readme_lists_as_low_give_the_errors_it_says()
    {
        // pinned as they are, so that a fix to one of them shows
        Assert.Equal([(ErrorIds.BracesRequired, 1), (ErrorIds.BracesRequired, 1)], Errors("if x print(1) else print(2)"));
        Assert.Equal([(ErrorIds.ReservedWord, 1), (ErrorIds.ReservedWord, 2)], Errors("equal = 1\nequal = 2"));
        Assert.Equal([(ErrorIds.BracesRequired, 1), (ErrorIds.BracesRequired, 4)], Errors("if x\n{\n}\nelse if y\n{\n}"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = \"\"\"\n    a\n"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = \"\"\"\n    a\nprint(1 +)\n")); // the rest of the file goes with the block
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("x = \"\"\"\n    a\"\"\"\nprint(1 +)\n")); // so does the rest after a closing quote inside a content line with no closing line after it
        Assert.Equal([(ErrorIds.Syntax, 3), (ErrorIds.Syntax, 4), (ErrorIds.Syntax, 4)], Errors("class A {\n    int x = 1\nprint(1)\nprint(2)\n"));
    }

    [Fact]
    public void A_line_that_starts_with_a_fraction_literal_starts_a_statement_and_continues_nothing()
    {
        // L4, L11: `.` directly followed by a digit is a literal, not the `.` that continues a statement (L4 records)
        var (tree, diagnostics) = Parse("x = 1\n.5");
        Assert.Empty(diagnostics.Items);
        Assert.Equal(2, tree.Statements.Count);
        var (tree2, diagnostics2) = Parse("x = 1\n.ToString()");
        Assert.Empty(diagnostics2.Items);
        Assert.Single(tree2.Statements);
    }

    [Fact]
    public void A_match_before_a_bracket_starts_a_match_of_a_list()
    {
        // L12: `match` starts a match when a token that can start a value follows it, and `[` starts a list (M11), so `match[0]` is
        // a match of the list `[0]`, whose braces are missing here (C1); a name `match` is `reserved-word` where it is declared, so no
        // program that builds reads otherwise
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("print(match[0])"));
    }

    [Theory]
    [InlineData("xs = [1, 2, 3]", "(assign-or-declare xs (list (int 1) (int 2) (int 3)))")]
    [InlineData("xs = []", "(assign-or-declare xs (list))")]
    [InlineData("xs = [[1], []]", "(assign-or-declare xs (list (list (int 1)) (list)))")]
    [InlineData("xs = [1, 2,]", "(assign-or-declare xs (list (int 1) (int 2)))")]
    [InlineData("xs = [\n    1,\n    2,\n]", "(assign-or-declare xs (list (int 1) (int 2)))")]
    [InlineData("x = [1, 2][0]", "(assign-or-declare x (index (list (int 1) (int 2)) (int 0)))")]
    [InlineData("Run([x => x * 2])", "(call Run (list (lambda (x) (* x (int 2)))))")]
    [InlineData("xs = ys\n[1]", "(assign-or-declare xs ys) (list (int 1))")]
    public void A_list_is_written_by_its_items_between_brackets(string program, string expected)
    {
        // M11: `[1, 2, 3]` and `[]` (section 4), a comma after the last item accepted, a line break
        // inside the brackets passed (L4), and a `[` that starts a line continuing no statement (L4), so the last program is two
        // statements and no index
        Assert.Equal(expected, Tree(program));
    }

    [Theory]
    [InlineData("use a/util", "(use a/util)")]
    [InlineData("use a/b/util", "(use a/b/util)")]
    [InlineData("use a / util", "(use a/util)")]
    [InlineData("use json", "(use json)")]
    public void A_use_path_holds_its_names_with_a_slash_between_them(string program, string tree)
    {
        // F10: a folder's path from the folder of `project.kz`, its names with `/` between them (section 8), and a space beside a
        // `/` read as between any two tokens (F10, assumed), as Rust reads `a :: b`
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("use ../util")]
    [InlineData("use ./util")]
    [InlineData("use a/../util")]
    [InlineData("use a/./util")]
    [InlineData("use net.http")]
    [InlineData("use a/")]
    [InlineData("use /a")]
    public void A_dot_or_two_where_a_name_of_a_use_path_stands_is_syntax(string program)
    {
        // F10: a `.` or `..` where a name of the path stands is `syntax`, as Rust's grammar of a `use` path holds names alone; so is a `.`
        // between two names, the path's one spelling being `/`, and a `/` with no name on its line after it or before it
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Fact]
    public void A_dot_between_two_names_of_a_use_path_names_the_slash()
    {
        // F10: the text says what the path takes, so that a line written as C#'s `using a.b` is fixed from it
        var d = Assert.Single(Parse("use net.http").Diagnostics.Items);
        Assert.Equal((ErrorIds.Syntax, 1, "a `use` path has `/` between its names, found `.`"), (d.Id, d.Line, d.Message));
    }

    /// <summary> Issue K696: a declaration with its type and no value, where no keyword's <c>into</c> names it, is one <c>syntax</c> at
    /// its line that names J12's list (E1), at the top level, in a function's body, of a type the language names and after <c>mut</c>,
    /// where the statement read again as values gave the checker an error for each part, and <c>int n</c> the parser's "a statement
    /// ends where its line ends"; the statement after it is read.
    /// </summary>
    [Theory]
    [InlineData("List<int> xs\n\nprint(1)\n", 1, "xs")]
    [InlineData("void F() {\n    List<int> xs\n    print(1)\n}\n\nF()\n", 2, "xs")]
    [InlineData("int n\nprint(1)\n", 1, "n")]
    [InlineData("mut Map<string, int> m\nprint(1)\n", 1, "m")]
    public void A_declaration_with_its_type_and_no_value_that_no_into_names_is_one_syntax_naming_J12(string program, int line, string name)
    {
        var d = Assert.Single(Parse(program).Diagnostics.Items);
        Assert.Equal((ErrorIds.Syntax, line, $"`{name}` is declared with its type and no value, which only a list a keyword's `into` names may be (J12): a variable takes its value at its declaration, `Type name = value` (V3, E4)"), (d.Id, d.Line, d.Message));
    }

    [Theory]
    [InlineData("xs = [,]")]
    [InlineData("xs = [1,,2]")]
    [InlineData("xs = [1 2]")]
    [InlineData("xs = [..ys, 3]")]
    public void A_list_with_an_empty_item_two_items_without_a_comma_or_a_spread_is_syntax(string program)
    {
        // M11 with E4: an item stands between two commas, and `..` before an item, C# 12's spread, stands open (section 14)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Fact]
    public void A_method_signature_that_ends_its_line_is_the_bodiless_form_so_a_brace_on_the_next_line_is_syntax()
    {
        // C1, last sentence: a method signature inside a type body that ends its line is the bodiless
        // form of an interface member (K7), and its `{` on the next line is `syntax` (E4)
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("class A {\n    pub void F()\n    {\n    }\n}"));
    }

    [Fact]
    public void A_union_type_continues_after_a_bar_at_the_end_of_its_line()
    {
        // L4 (decided): a line that ends in `|` continues the type; D9: the union
        Assert.Equal("(declare int | NotFound result (call Find (int 1)))", Tree("int |\n    NotFound result = Find(1)"));
    }

    [Theory]
    [InlineData("match (x) {\n    1 => print(1)\n}")]
    [InlineData("match !x {\n    true => print(1)\n}")]
    [InlineData("match ~x {\n    1 => print(1)\n}")]
    [InlineData("match 1 {\n    1 => print(1)\n}")]
    [InlineData("match \"s\" {\n    \"s\" => print(1)\n}")]
    [InlineData("match true {\n    true => print(1)\n}")]
    public void A_match_followed_by_a_token_that_can_start_a_value_is_a_match_statement(string program)
    {
        // L12 (decided): `match` starts a match when a token that can start a value follows it, `(`, `!`, `~` and the literals among them
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        Assert.IsType<MatchStatement>(Assert.Single(tree.Statements));
    }

    [Theory]
    [InlineData("by")]
    [InlineData("pub")]
    [InlineData("internal")]
    [InlineData("static")]
    [InlineData("mut")]
    [InlineData("void")]
    [InlineData("weak")]
    [InlineData("int")]
    public void A_core_word_outside_the_seventeen_statement_words_is_a_name_where_an_expression_stands(string word)
    {
        // a reading of L12 against E1 (README; a question for a design round): the seventeen words that begin a statement form,
        // pinned in the theory above, are `syntax` where an expression stands; every other core word, the modifiers, `void`, `weak`
        // and the type names among them, stands as a name there, so that a declared one is used without a second error
        Assert.Equal($"(assign-or-declare x {word})", Tree($"x = {word}"));
    }

    [Fact]
    public void An_error_inside_a_with_block_is_one_error_and_the_statement_after_it_parses()
    {
        // D5: `with` and its braces; E1: one error for the statement, and the next one parses
        var (tree, diagnostics) = Parse("b = a with { Name = }\nprint(1)");
        Assert.Equal([(ErrorIds.Syntax, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 1))", SyntaxPrinter.Print(tree));
    }

    [Fact]
    public void An_error_inside_a_with_block_does_not_end_the_block_around_the_statement()
    {
        // recovery (README): the failed statement gives up its own braces, not those of the block around it, so the function's body goes on
        var (tree, diagnostics) = Parse("void F() {\n    b = a with { Name = }\n    print(1)\n}");
        Assert.Equal([(ErrorIds.Syntax, 2)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Single(tree.Statements);
        Assert.Contains("(call print (int 1))", SyntaxPrinter.Print(tree), StringComparison.Ordinal);
    }

    [Fact]
    public void A_match_statement_names_case_types_with_a_binding()
    {
        // C4: an arm names a case type, with a binding where the case carries a value and without one where it does not
        var program = "match shape {\n    Circle c => print(\"circle {c.Radius}\")\n    Square s => print(\"square {s.Side}\")\n    NotFound => print(\"none\")\n}";
        Assert.Equal(
            "(match shape [(Circle c => (call print (string \"circle \" (. c Radius)))) (Square s => (call print (string \"square \" (. s Side)))) ((type NotFound) => (call print (string \"none\")))])",
            Tree(program));
    }

    [Fact]
    public void A_match_expression_over_literals_ends_in_else()
    {
        // C9: an arm names a literal, the last arm can be `else`, and `match` is an expression, here the expression body of F2
        var program = "string Name(int n) => match n {\n    0 => \"zero\"\n    1 => \"one\"\n    else => \"many\"\n}";
        Assert.Equal(
            "(function string Name(int n) => (match-expression n [((int 0) => (string \"zero\")) ((int 1) => (string \"one\")) (else => (string \"many\"))]))",
            Tree(program));
    }

    [Fact]
    public void A_match_that_opens_an_arm_of_a_match_expression_is_a_match_expression()
    {
        // C9, issue K709: the arms of a `match` used as a value read a `match` at their start as a `match` used as a value; the arms of a `match`
        // used as a statement read it as a statement
        Assert.Equal(
            "(function int Size(int n) => (match-expression n [((int 1) => (match-expression n [((int 1) => (int 1)) (else => (int 0))])) (else => (int 2))]))",
            Tree("int Size(int n) => match n {\n    1 => match n {\n        1 => 1\n        else => 0\n    }\n    else => 2\n}"));
        Assert.Equal(
            "(match n [((int 1) => (match n [((int 1) => (call print (int 1))) (else => (call print (int 0)))])) (else => (call print (int 2)))])",
            Tree("match n {\n    1 => match n {\n        1 => print(1)\n        else => print(0)\n    }\n    else => print(2)\n}"));
    }

    [Fact]
    public void A_match_arm_can_name_an_enum_value_or_break()
    {
        // D12 with C9: an arm names an enum value by its path; C7: `break` as an arm's body inside a loop
        Assert.Equal(
            "(match p [((. Plan Free) => (call print (string \"free\"))) ((. Plan Pro) => (call print (string \"pro\")))])",
            Tree("match p {\n    Plan.Free => print(\"free\")\n    Plan.Pro => print(\"pro\")\n}"));
        Assert.Equal(
            "(for i in (.. (int 1) (int 5)) {(match i [((int 3) => (break)) (else => (call print i))])})",
            Tree("for i in 1..5 {\n    match i {\n        3 => break\n        else => print(i)\n    }\n}"));
    }

    [Fact]
    public void A_label_stands_on_the_loop_after_it_and_a_jump_names_it()
    {
        // C12: a label on a `for`, a `while`, a `loop` used as a statement and one that gives a value, and `break outer`, `break outer v`
        // and `continue outer`
        Assert.Equal(
            "(outer: for i in (.. (int 1) (int 3)) {(for j in (.. (int 1) (int 3)) {(continue label:outer) (break label:outer)})})",
            Tree("outer: for i in 1..3 {\n    for j in 1..3 {\n        continue outer\n        break outer\n    }\n}"));
        Assert.Equal("(rows: while (< i (int 3)) {(break label:rows)})", Tree("rows: while i < 3 {\n    break rows\n}"));
        Assert.Equal("(again: loop {(break label:again)})", Tree("again: loop {\n    break again\n}"));
        Assert.Equal("(assign-or-declare x (outer: loop {(loop {(break label:outer (int 1))})}))", Tree("x = outer: loop {\n    loop {\n        break outer 1\n    }\n}"));

        // after `break` a name that a loop around it carries, in the function or the lambda being read, is the label, and any other name
        // starts the value (C12, assumed: the build's reading); a lambda's or a function's body starts with no label, since no loop around
        // it is one a jump in it names (C7), so that `outer` there is the lambda's or the function's own variable
        Assert.Equal("(assign-or-declare x (loop {(break n)}))", Tree("x = loop {\n    break n\n}"));
        Assert.Equal(
            "(outer: loop {(assign-or-declare f (lambda () {(assign-or-declare outer (int 7)) (assign-or-declare x (loop {(break outer)}))}))})",
            Tree("outer: loop {\n    f = () => {\n        outer = 7\n        x = loop {\n            break outer\n        }\n    }\n}"));
        Assert.Equal(
            "(outer: loop {}) (function int main.F(int outer) {(assign-or-declare x (loop {(break outer)})) (return x)})",
            InnerFunctions.Traced(Tree("outer: loop {\n    int F(int outer) {\n        x = loop {\n            break outer\n        }\n\n        return x\n    }\n}")));
        Assert.Equal(
            "(outer: loop {(assign-or-declare f (lambda () {(outer: loop {(break label:outer)})}))})",
            Tree("outer: loop {\n    f = () => {\n        outer: loop {\n            break outer\n        }\n    }\n}"));

        // a label before what is no loop is `label-not-loop`, at its line, and the statement is read without it; so is a label before a
        // `loop` that starts a longer expression at the start of a statement or as the value after `name =` (C12)
        Assert.Equal([(ErrorIds.LabelNotLoop, 1)], Errors("outer: if true {\n    print(1)\n}"));
        Assert.Equal([(ErrorIds.LabelNotLoop, 1)], Errors("outer: print(1)"));
        Assert.Equal([(ErrorIds.LabelNotLoop, 1)], Errors("x = outer: loop {\n    break 1\n} + 1"));
        Assert.Equal([(ErrorIds.LabelNotLoop, 2)], Errors("x = 0\nouter: loop {\n    break 1\n} + x"));

        // C12: a label alone on its line is `label-not-loop` alone; a label before a `loop` that stands after an operator or after
        // `return` is `syntax`, as is one after `name =` before what is no `loop` and its `{` on the label's line, a label that ends the
        // line after `name =` among them; after the label of a `break` the rest of the statement is its value, so that a name a loop
        // carries is the label and `(3)` and `- 1` the value (where a variable or a function takes the name too, the checker's
        // `label-shares-name`), while what starts no value is `syntax`, as anything after the label of a `continue` is
        Assert.Equal([(ErrorIds.LabelNotLoop, 1)], Errors("outer:\nfor i in 1..3 {\n    print(i)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("n = outer:\nloop {\n    break 1\n}"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("int F() {\n    return outer: loop {\n        break outer 1\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = 1 + outer: loop {\n    break outer 1\n}"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("n = outer: if true {\n    print(1)\n}"));
        Assert.Equal(
            "(assign-or-declare x (outer: loop {(loop {(break label:outer (paren (int 3)))})})) (assign-or-declare y (n: loop {(break label:n n)}))",
            Tree("x = outer: loop {\n    loop {\n        break outer(3)\n    }\n}\ny = n: loop {\n    break n n\n}"));
        Assert.Equal("(assign-or-declare x (outer: loop {(loop {(break label:outer (- (int 1)))})}))", Tree("x = outer: loop {\n    loop {\n        break outer - 1\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("x = outer: loop {\n    loop {\n        break outer + 1\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("x = outer: loop {\n    loop {\n        break outer.x\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("outer: for i in 1..3 {\n    for j in 1..3 {\n        continue outer 5\n    }\n}"));
    }

    [Fact]
    public void A_brace_where_a_statement_starts_opens_a_block_of_its_own()
    {
        // C13
        Assert.Equal("{(assign-or-declare x (int 1)) (call print x)} {} {{(call print (int 2))}}", Tree("{\n    x = 1\n    print(x)\n}\n{ }\n{\n    { print(2) }\n}"));
        Assert.Equal("(parallel {{(call print (int 1))} (assign-or-declare a (int 2))})", Tree("parallel {\n    {\n        print(1)\n    }\n    a = 2\n}"));

        // on the line behind a call of a type it is a block too, and no initializer of C#'s
        Assert.Equal("(assign-or-declare b (call Box (int 4))) {(call print b)}", Tree("b = Box(4)\n{\n    print(b)\n}"));

        // it gives no value, takes no label and no `else`, and its line ends behind it
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = {\n    1\n}"));
        Assert.Equal([(ErrorIds.LabelNotLoop, 1)], Errors("outer: {\n    print(1)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("{\n    print(1)\n} else {\n    print(2)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("{ print(1) } print(2)"));

        // a `{` on the line behind a header is the header's all the same, that of `loop` and of `parallel` among them (C1), with the block read as theirs
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("if x == 1\n{\n    print(1)\n}"));
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("loop\n\n{\n    break\n}"));
        Assert.Equal([(ErrorIds.BracesRequired, 2)], Errors("x = 1\nparallel\n{\n    a = 1\n}"));
        Assert.Empty(Errors("loop = 1\nloop\nprint(loop)")); // a name, where no `{` follows
    }

    [Fact]
    public void An_arm_after_else_is_syntax_at_its_line()
    {
        // C9: `else` is the last arm, so an arm after it is text no rule gives a meaning (E4) at its line, after `else v` too (issue K706)
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("match n {\n    else => print(1)\n    0 => print(0)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("match n {\n    else v => print(v)\n    0 => print(0)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("match n {\n    else v => print(v)\n    else => print(0)\n}"));
    }

    [Fact]
    public void The_arm_else_may_bind_a_name_in_a_match_and_in_a_postfix_else()
    {
        // C9 and O5: `else v` binds what no arm before it matched, as Rust's `v =>` (section 5), and `else` alone binds nothing, as it
        // did
        Assert.Equal(
            "(match n [((int 0) => (call print (int 0))) (else v => (call print v))])",
            Tree("match n {\n    0 => print(0)\n    else v => print(v)\n}"));
        Assert.Equal(
            "(assign-or-declare x (else (call F) [((type NotFound) => (int 0)) (else v => (int 1))]))",
            Tree("x = F() else {\n    NotFound => 0\n    else v => 1\n}"));
        Assert.Equal(
            "(match n [((int 0) => (call print (int 0))) (else => (call print (int 1)))])",
            Tree("match n {\n    0 => print(0)\n    else => print(1)\n}"));
    }

    [Theory]
    [InlineData("print(xs.Where(x => x > 1).Count)", "(call print (. (call (. xs Where) (lambda (x) (> x (int 1)))) Count))")]
    [InlineData("first = () => n", "(assign-or-declare first (lambda () n))")]
    [InlineData("Run(x => print(x))", "(call Run (lambda (x) (call print x)))")]
    [InlineData("f = (int x, int y) => x + y", "(assign-or-declare f (lambda (int x, int y) (+ x y)))")]
    [InlineData("f = (x, y) => x + y", "(assign-or-declare f (lambda (x, y) (+ x y)))")]
    [InlineData("b.OnClick = () => print(b.Name)", "(assign (. b OnClick) (lambda () (call print (. b Name))))")]
    public void A_lambda_takes_its_parameters_and_its_body(string program, string tree)
    {
        // F7: lambdas as in C#, `x => ...`, `() => ...`, `(x, y) => ...` and with typed parameters; F11: a lambda assigned to a field of
        // function type
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("print(First<int>(xs))", "(call print (call First<int> xs))")]
    [InlineData("p = Pair<int, string>(1, \"one\")", "(assign-or-declare p (call Pair<int, string> (int 1), (string \"one\")))")]
    [InlineData("m = Map<int, List<int>>()", "(assign-or-declare m (call Map<int, List<int>>))")]
    [InlineData("print(a < b)", "(call print (< a b))")]
    [InlineData("print(a < b, c > d)", "(call print (< a b), (> c d))")]
    public void Type_arguments_are_told_from_comparisons(string program, string tree)
    {
        // T19: a call names its type arguments, `First<int>(xs)`, T17: nested as in C#; the reading on T19 (README): the list is kept
        // only when `(` follows the `>`, so `a < b, c > d` is two comparisons
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("int | NotFound Find(int id) {\n    return 10\n}", "(function int | NotFound Find(int id) {(return (int 10))})")]
    [InlineData("void | NotFound Remove(int id) {\n}", "(function void | NotFound Remove(int id) {})")]
    [InlineData("int Apply((int) => int f, int n) => f(n)", "(function int Apply((int) => int f, int n) => (call f n))")]
    [InlineData("void Run((int) => void f) {\n    f(1)\n}", "(function void Run((int) => void f) {(call f (int 1))})")]
    [InlineData("((int) => int)? g = null", "(declare ((int) => int)? g null)")]
    [InlineData("(int) => int? h = null", "(declare (int) => int? h null)")]
    [InlineData("T First<T>(List<T> items) => items[0]", "(function T First<T>(List<T> items) => (index items (int 0)))")]
    [InlineData("int AreaOf<T: Shape>(T item) => item.Area()", "(function int AreaOf<T: Shape>(T item) => (call (. item Area)))")]
    [InlineData("void Show<T: Shape + Named, U>(T item, U other) {\n}", "(function void Show<T: Shape + Named, U>(T item, U other) {})")]
    [InlineData("void Fill(mut List<int> xs) {\n    xs.Add(1)\n}", "(function void Fill(mut List<int> xs) {(call (. xs Add) (int 1))})")]
    [InlineData("void Greet(string name, string word = \"hello\") {\n}", "(function void Greet(string name, string word = (string \"hello\")) {})")]
    public void A_function_declares_its_types_first(string program, string tree)
    {
        // F1: the result type, the name and the typed parameters; F2 and F3: the two bodies; F4: `void`; F11: function types as parameter
        // types and the arrow's reach; O1: a union result; T19: type parameters with a limit; M7: a `mut` parameter; D11: a default value
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("void Say<const Mode M>(string text) {\n}", "(function void Say<const Mode M>(string text) {})")]
    [InlineData("void Twice<T, const Mode M = Mode.Plain>(T value) {\n}", "(function void Twice<T, const Mode M = (. Mode Plain)>(T value) {})")]
    [InlineData("void Late<const Mode M = Mode.Plain, T>() {\n}", "(function void Late<const Mode M = (. Mode Plain), T>() {})")]
    [InlineData("void Sum<const int N = (1 + 2)>() {\n}", "(function void Sum<const int N = (paren (+ (int 1) (int 2)))>() {})")]
    [InlineData("void Bare<const>() {\n}", "(function void Bare<const>() {})")]
    [InlineData("const = 1", "(assign-or-declare const (int 1))")]
    [InlineData("Say<Mode.Loud>(\"a\")", "(call Say<Mode.Loud> (string \"a\"))")]
    public void A_type_parameter_that_holds_a_constant_is_written_with_const(string program, string tree)
    {
        // T35: `const`, its type and its name, with a default after `=`; `const` is that word before a type parameter's type, as it is
        // before `assert(` (T37) and among the words of an `asm`, and a name elsewhere, as `thread` is a word before `static` alone (L18),
        // so a type parameter named `const` and a variable stand; the call writes the constant among its type arguments; the order of a
        // default is the checker's, and a default with an operator takes brackets, as Rust takes `{ 1 + 2 }` there
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void A_default_of_a_constant_type_parameter_with_an_operator_outside_brackets_is_syntax()
    {
        // T35: a default is one operand, read before `,` or `>`, so `1 + 2` there ends the list at `+`, as rustc refuses `= 1 + 2`
        // ("expressions must be enclosed in braces"); the bracketed default is a row of the theory above
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("void Sum<const int N = 1 + 2>() {\n}"));
    }

    [Theory]
    [InlineData("f = (int a = 1) => a", 1)]
    [InlineData("f = (int a, string s = gone) => a", 1)]
    [InlineData("f = (\n    int a,\n    int b = 2) => a + b", 3)]
    public void A_default_value_of_a_lambdas_parameter_is_syntax_at_the_parameter(string program, int line)
    {
        // D11: defaults work as in C# before version 7.2, where a lambda's parameter takes none; a function's takes one
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
        Assert.Empty(Errors("int F(int a = 1) => a\nf = (int a) => a"));
    }

    [Theory]
    [InlineData("b = Buffer<64>()", "(assign-or-declare b (call Buffer<(int 64)>))")]
    [InlineData("x = Pick<T, true>(y)", "(assign-or-declare x (call Pick<T, true> y))")]
    [InlineData("m = Mark<'x'>()", "(assign-or-declare m (call Mark<(char 120)>))")]
    [InlineData("n = Shift<-1>()", "(assign-or-declare n (call Shift<(- (int 1))>))")]
    [InlineData("f(a < 64, c > (d))", "(call f (call a<(int 64), c> d))")]
    [InlineData("f((a < 64), c > (d))", "(call f (paren (< a (int 64))), (> c (paren d)))")]
    [InlineData("print(a < 64, c > d)", "(call print (< a (int 64)), (> c d))")]
    [InlineData("f(a < 64.5, c > (d))", "(call f (< a (real 64.5)), (> c (paren d)))")]
    [InlineData("f(a < \"s\", c > (d))", "(call f (< a (string \"s\")), (> c (paren d)))")]
    [InlineData("f(a < 64L, c > (d))", "(call f (call a<(int 64L), c> d))")]
    [InlineData("f(a < 0x10, c > (d))", "(call f (call a<(int 10r16), c> d))")]
    [InlineData("f(a < 5ms, c > (d))", "(call f (< a (unit 5ms)), (> c (paren d)))")]
    [InlineData("f(a < null, c > (d))", "(call f (< a null), (> c (paren d)))")]
    public void A_literal_stands_among_a_calls_type_arguments_where_its_parenthesis_follows(string program, string tree)
    {
        // T35: an integer of every form, with its suffix, its base and its `-`, `true`, `false` or a `char` among a call's type arguments
        // where `(` follows the `>`, as Rust reads `f::<64>()`, so `f(a < 64, c > (d))` is the call `a<64, c>(d)` and the comparisons
        // take parentheses; a list not followed by `(` stays two comparisons, and a real, a string, a literal with a unit or `null` is no
        // constant a type parameter holds, so it keeps the comparisons
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void A_literal_among_type_arguments_before_a_member_is_no_list()
    {
        // T35 with R15: a literal stands in the list only where `(` follows it; `List<64>.FromRaw(p, 0)` is a comparison whose right
        // operand is missing, `syntax` (E4), where `List<long>.FromRaw(p, 0)` names the member of a generic type
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("ys = List<64>.FromRaw(p, 0)").Distinct());
    }

    [Fact]
    public void A_type_parameter_that_holds_a_constant_has_a_name()
    {
        // T35: `const Mode` with no name is no type parameter
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("void Say<const Mode>() {\n}").Distinct());
    }

    [Theory]
    [InlineData("const assert(T.Kind == TypeKind.Data, \"{T} is no data type\")", "(const-assert (== (. T Kind) (. TypeKind Data)) (string T \" is no data type\"))")]
    [InlineData("const assert(\n    true,\n    \"a\"\n)", "(const-assert true (string \"a\"))")]
    [InlineData("assert = 1", "(assign-or-declare assert (int 1))")]
    [InlineData("assert(true)", "(call assert true)")]
    [InlineData("const assert = 1", "(declare const assert (int 1))")]
    public void A_const_assert_is_a_statement_of_its_own(string program, string tree)
    {
        // T37: `const assert(condition, text)` at the start of a statement, with newlines inside its parentheses; `assert` is a name
        // elsewhere, and `const assert` with no `(` after it is a declaration whose type is named `const` (L18)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("const assert(int x) => const(x)", "(function const assert(int x) => (call const x))")]
    [InlineData("const assert(int x) {\n    return const(x)\n}", "(function const assert(int x) {(return (call const x))})")]
    public void A_function_named_assert_whose_type_is_named_const_is_declared(string program, string tree)
    {
        // L18 with T37: `const assert(` whose `)` is followed by `=>` or `{`, a function's body, declares a function named `assert`
        // whose type is named `const`, as before `const assert` was a statement (§4)
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void An_arrow_inside_the_parentheses_decides_nothing()
    {
        // L18 with T37: the `=>` of a lambda in the condition, or of a parameter's function type, stands inside the parentheses
        Assert.StartsWith("(const-assert ", Tree("const assert(Check((int x) => x > 0), \"a\")"));
        Assert.StartsWith("(function const assert(", Tree("const assert(int x, (int) => int f) => f(x)"));
    }

    [Fact]
    public void A_brace_on_the_next_line_decides_nothing()
    {
        // L18 with T37: a function's body opens on the line of its signature (C1), so a `{` on the next line leaves the line a
        // `const assert`, whose parentheses hold no condition and text
        Assert.Equal((ErrorIds.Syntax, 1), Errors("const assert(int x)\n{\n    return const(x)\n}").First());
    }

    [Fact]
    public void An_arrow_on_the_next_line_decides_nothing()
    {
        // L4 with T37: nothing else continues a statement, so the end of the line after the `)` ends it, and an `=>` on the next line
        // leaves the line a `const assert`, whose parentheses hold no condition and text, as a `{` there does (assumed: the reading
        // of #346's walk)
        Assert.Equal((ErrorIds.Syntax, 1), Errors("const assert(int x)\n    => const(x)").First());
    }

    [Theory]
    [InlineData("const assert(true, 5)")]
    [InlineData("const assert(true, n)")]
    [InlineData("const assert(true)")]
    [InlineData("const assert(true \"a\")")]
    [InlineData("const assert(true, \"a\", \"b\")")]
    public void A_const_assert_takes_a_condition_and_a_string_literal(string program)
    {
        // T37: the text is a string literal, as Rust's `assert!` takes its message as one
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program).Distinct());
    }

    [Theory]
    [InlineData("test \"adds two\" {\n    check 1 + 1 == 2\n}", "(test \"adds two\" {(check (== (+ (int 1) (int 1)) (int 2)) \"1 + 1 == 2\")})")]
    [InlineData("test \"empty\" {\n}", "(test \"empty\" {})")]
    [InlineData("test \"a \\\"b\\\"\" {\n}", "(test \"a \\\"b\\\"\" {})")]
    [InlineData("test \"one\" {\n}\ntest \"two\" {\n    print(1)\n}", "(test \"one\" {}) (test \"two\" {(call print (int 1))})")]
    [InlineData("check x", "(check x \"x\")")]
    [InlineData("check(x)", "(check (paren x) \"(x)\")")]
    [InlineData("check !done", "(check (! done) \"!done\")")]
    [InlineData("mock Clock with FakeClock", "(mock Clock with FakeClock)")]
    [InlineData("mock Store<int> with MemoryStore<int>", "(mock Store<int> with MemoryStore<int>)")]
    [InlineData("advance 5s", "(advance (unit 5s))")]
    [InlineData("advance(d)", "(advance (paren d))")]
    public void A_test_block_check_mock_and_advance_take_their_forms(string program, string tree)
    {
        // Y1: `test "name" { ... }`, the name kept as written (F19); Y6: `check condition`, its text kept; Y9: `mock X with Y`, two types,
        // and Y10: `advance d`, an expression, the forms of section 11's samples, `mock UserStore with FakeStore` and `advance 60days`
        // (assumed: D2 and D3 there)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("test = 1", "(assign-or-declare test (int 1))")]
    [InlineData("test(1)", "(call test (int 1))")]
    [InlineData("test.Run()", "(call (. test Run))")]
    [InlineData("test cluster = 1", "(declare test cluster (int 1))")]
    [InlineData("check = true", "(assign-or-declare check true)")]
    [InlineData("check.Count = 2", "(assign (. check Count) (int 2))")]
    [InlineData("check[0] = 2", "(assign (index check (int 0)) (int 2))")]
    [InlineData("advance = 1", "(assign-or-declare advance (int 1))")]
    [InlineData("advance[0] = 1", "(assign (index advance (int 0)) (int 1))")]
    [InlineData("mock = 1", "(assign-or-declare mock (int 1))")]
    [InlineData("mock x = 1", "(declare mock x (int 1))")]
    [InlineData("int check = 1", "(declare int check (int 1))")]
    [InlineData("print(test, check, mock, advance)", "(call print test, check, mock, advance)")]
    public void Test_check_mock_and_advance_are_names_where_their_form_does_not_stand(string program, string tree)
    {
        // L18, Y1: the four words are contextual, as `within` is: a name before `=`, `.`, `[` and `(` (for `test`), in an argument and
        // as a type or a variable's name (assumed: D2)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("void F() {\n    test \"a\" {\n    }\n}\nint x = 1", 2)]
    [InlineData("f = () => {\n    test \"a\" {\n    }\n}\nint x = 1", 2)]
    [InlineData("if true {\n    test \"a\" {\n    }\n}\nint x = 1", 2)]
    [InlineData("test \"outer\" {\n    test \"inner\" {\n    }\n}\nint x = 1", 2)]
    [InlineData("class A {\n    test \"a\" {\n    }\n}\nint x = 1", 2)]
    [InlineData("test \"a {n}\" {\n}\nint x = 1", 1)]
    public void A_test_below_the_top_level_or_with_a_hole_in_its_name_is_syntax_at_its_line(string program, int line)
    {
        // Y1 with E4: a test stands at the top level of a file alone and its name is a plain string; the block is read all the same, so
        // the parser reads the declaration after it (assumed: D3)
        var (tree, diagnostics) = Parse(program);
        Assert.Equal([(ErrorIds.Syntax, line)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.IsType<VariableDeclaration>(tree.Statements[^1]);
    }

    [Theory]
    [InlineData("test \"\" {\n}\nint x = 1")]
    [InlineData("test r\"\" {\n}\nint x = 1")]
    [InlineData("test r#\"\"# {\n}\nint x = 1")]
    public void An_empty_name_of_a_test_is_syntax_at_its_line(string program)
    {
        // Y1 with E4: a test's name has at least one character, plain or raw, so that no result line reads `test "" ... ok`; the block is
        // read all the same
        var (tree, diagnostics) = Parse(program);
        Assert.Equal([(ErrorIds.Syntax, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Contains("at least one character", diagnostics.Items.Single().Message);
        Assert.IsType<VariableDeclaration>(tree.Statements[^1]);
    }

    [Theory]
    [InlineData("test \"\"\"\n    adds\n    \"\"\" {\n}\nint x = 1")]
    [InlineData("test r\"\"\"\n    adds\n    \"\"\" {\n}\nint x = 1")]
    [InlineData("test \"\"\"\n    \"\"\" {\n}\nint x = 1")]
    public void A_name_of_a_test_in_a_block_of_lines_is_syntax_at_the_line_of_its_test(string program)
    {
        // Y1 with E4: a test's name is a literal of one line, so that it fits its result line; a `"""` block, raw or not
        // (L13, L20), an empty one among them, is one `syntax` at the line of the `test`, and the block is read all the
        // same
        var (tree, diagnostics) = Parse(program);
        Assert.Equal([(ErrorIds.Syntax, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Contains("of one line", diagnostics.Items.Single().Message);
        Assert.IsType<VariableDeclaration>(tree.Statements[^1]);
    }

    [Theory]
    [InlineData("test \"a\" {\n}", "\"a\"")]
    [InlineData("test \" \" {\n}", "\" \"")]
    [InlineData("test \"\\u0041\" {\n}", "\"\\u0041\"")]
    [InlineData("test r\"a\\b{c}\" {\n}", "r\"a\\b{c}\"")]
    [InlineData("test r#\"say \"hi\"\"# {\n}", "r#\"say \"hi\"\"#")]
    public void A_name_of_a_test_is_a_literal_of_one_line_plain_or_raw_with_one_character_or_more(string program, string written)
    {
        // Y1: the positive control of the two refusals before this test: a literal of one line, plain or raw (L20), one character and a
        // space among them, is a name, kept as written
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        Assert.Equal(written, Assert.IsType<TestDeclaration>(tree.Statements.Single()).Written);
    }

    [Theory]
    [InlineData("test \"a\" tags slow, net skip \"why\" within 10min {\n}", "slow net", "why", true)]
    [InlineData("test \"a\" within 10min skip \"why\" tags slow, net {\n}", "slow net", "why", true)]
    [InlineData("test \"a\" skip r\"a\\b\" tags net, slow {\n}", "net slow", "a\\b", false)]
    [InlineData("test \"a\" tags slow {\n}", "slow", null, false)]
    [InlineData("test \"a\" tags slow skip \"why\" {\n}", "slow", "why", false)]
    [InlineData("test \"a\" {\n}", "", null, false)]
    public void The_words_after_a_tests_name_stand_in_any_order_each_once(string program, string tags, string? skip, bool bound)
    {
        // Y16, Y18, Y27: `tags` and its names, in the order written, `skip` and its reason, the value of a plain or
        // raw literal, and `within` and its literal, in any order before the block; a word of a test right after
        // `tags` ends the list, so that `tags skip` alone is `tags` with no name, and, with the end after a tag's
        // name, `tags slow skip "why"` is the tag `slow` and a skip (assumed: the end of the list after a tag's
        // name)
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        var test = Assert.IsType<TestDeclaration>(tree.Statements.Single());
        Assert.Equal((tags, skip, bound), (string.Join(' ', test.Tags ?? []), test.Skip, test.Bound is not null));
        Assert.Equal(tags.Length == 0, test.Tags is null);
    }

    [Theory]
    [InlineData("test \"a\" tags slow tags net {\n}", "the word `tags` stands once")]
    [InlineData("test \"a\" skip \"x\" tags net skip \"y\" {\n}", "the word `skip` stands once")]
    [InlineData("test \"a\" within 1s tags net within 2s {\n}", "the word `within` stands once")]
    [InlineData("test \"a\" tags {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags slow, {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags \"slow\" {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags skip \"why\" {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags tags {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags within 1s {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags rows {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags slow, skip \"why\" {\n}", "`tags` takes the names")]
    [InlineData("test \"a\" tags slow, net, slow {\n}", "the tag `slow` stands once")]
    [InlineData("test \"a\" skip {\n}", "`skip` takes its reason")]
    [InlineData("test \"a\" skip why {\n}", "`skip` takes its reason")]
    [InlineData("test \"a\" skip \"\" {\n}", "`skip` takes its reason")]
    [InlineData("test \"a\" skip \"why {x}\" {\n}", "`skip` takes its reason")]
    [InlineData("test \"a\" skip \"\"\"\n    why\n    \"\"\" {\n}", "`skip` takes its reason")]
    public void A_word_after_a_tests_name_given_twice_or_without_what_it_takes_is_syntax_at_the_line_of_its_test(string program, string text)
    {
        // Y18, Y27, E4 (assumed: the reason a literal of one line with no hole and
        // at least one character, as a name is, Y1, the default of pull request K859, in its description): one
        // `syntax` at the line of the `test`, the statement given up, and the file read on after it; a word of a
        // test, read as its word wherever the words after a test's name stand, as C# reads a reserved keyword,
        // `class` among them, as its word, is no tag's name: right after `tags` it starts its own form and leaves
        // `tags` with no name (§13), and after a comma it leaves the comma with none (assumed: the same reason,
        // read for a comma)
        var (tree, diagnostics) = Parse(program + "\nint x = 1");
        Assert.Equal([(ErrorIds.Syntax, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Contains(text, diagnostics.Items.Single().Message, StringComparison.Ordinal);
        Assert.IsType<VariableDeclaration>(Assert.Single(tree.Statements));
    }

    [Theory]
    [InlineData("test \"a\" (int a, int b) rows (1, 2), (0, 0) {\n}", "(1, 2)|(0, 0)", "1 1", null, null)]
    [InlineData("test \"a\" (int a) rows (1), // one\n\n    (F(2,\n        3)) {\n}", "(1)|(F(2, 3))", "1 3", null, null)]
    [InlineData("test \"a\" (int a, int b) tags slow rows (1, b: 2) skip \"why\" {\n}", "(1, b: 2)", "1", "slow", "why")]
    [InlineData("test \"a\" (int a, int b) tags slow, net skip \"why\" rows (1,2) {\n}", "(1,2)", "1", "slow net", "why")]
    [InlineData("test \"a\" (int a,\n    int b) rows (1, 2) within 1s {\n}", "(1, 2)", "2", null, null)]
    [InlineData("test \"a\" (string a, int b) rows (\"\"\"\n    x\n    \"\"\", 2) {\n}", "(\"\"\"\\n    x\\n    \"\"\", 2)", "1", null, null)]
    public void The_rows_of_a_test_stand_among_its_words_after_its_parameters_each_with_its_text(string program, string rows, string lines, string? tags, string? skip)
    {
        // Y17: the parameters right after the name, then `rows` and its rows among the other words in any order, a line ending after the
        // comma between two rows (proposed there); each row's text is the source's on one line, as a `check`'s is (F10), a line break inside
        // a `"""` block written `\n`, and its line is that of its `(`
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        var test = Assert.IsType<TestDeclaration>(tree.Statements.Single());
        Assert.Equal(rows, string.Join('|', test.Rows!.Select(r => r.Written)));
        Assert.Equal(lines, string.Join(' ', test.Rows!.Select(r => r.Line)));
        Assert.Equal((tags, skip), (test.Tags is null ? null : string.Join(' ', test.Tags), test.Skip));
        Assert.All(test.Parameters!, p => Assert.False(p.Mut));
    }

    [Theory]
    [InlineData("test \"a\" rows (1) {\n}", "syntax", 1, "`rows` needs the test's parameters")]
    [InlineData("test \"a\" () rows (), () {\n}", "syntax", 1, "`rows` needs the test's parameters")]
    [InlineData("test \"a\" () skip \"why\" rows {\n}", "syntax", 1, "`rows` needs the test's parameters")]
    [InlineData("test \"a\" (int a) rows {\n}", "syntax", 1, "`rows` takes a row")]
    [InlineData("test \"a\" (int a) rows 1 {\n}", "syntax", 1, "`rows` takes a row")]
    [InlineData("test \"a\" (int a) rows (1),\n    (2), {\n}", "syntax", 2, "`rows` takes a row")]
    [InlineData("test \"a\" (int a) rows (1), tags slow {\n}", "syntax", 1, "`rows` takes a row")]
    [InlineData("test \"a\" (int a) rows (1) rows (2) {\n}", "syntax", 1, "the word `rows` stands once")]
    [InlineData("test \"a\" (int a) tags slow, rows (1) {\n}", "syntax", 1, "`tags` takes the names")]
    [InlineData("test \"a\" (int a,\n    mut int b) rows (1, 2) {\n}", "syntax", 2, "the parameter `b` of a test takes no `mut` or `move`")]
    [InlineData("test \"a\" (move string a) rows (\"x\") {\n}", "syntax", 1, "the parameter `a` of a test takes no `mut` or `move`")]
    [InlineData("test \"a\" (int a) rows (1)\n{\n}", "braces-required", 1, "opens on its line")]
    [InlineData("test \"a\" (int a) rows (1),\n    (2)\n{\n}", "braces-required", 2, "opens on its line")]
    public void A_test_s_rows_and_parameters_that_do_not_go_together_are_one_error(string program, string id, int line, string text)
    {
        // Y17 (proposed there), Y27, C1: each one error, and the file read on after it
        var (tree, diagnostics) = Parse(program + "\nint x = 1");
        Assert.Equal([(id, line)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Contains(text, diagnostics.Items.Single().Message, StringComparison.Ordinal);
        Assert.IsType<VariableDeclaration>(tree.Statements[^1]);
    }

    [Fact]
    public void Tags_and_skip_are_names_outside_the_words_of_a_test()
    {
        // Y27: `tags` and `skip` are words only after a test's name, so that a variable may be named so, inside a test's body too
        var (tree, diagnostics) = Parse("tags = [1]\nskip = 2\n\ntest \"a\" tags slow {\n    tags = 3\n    skip = tags\n}");
        Assert.Empty(diagnostics.Items);
        Assert.Equal(3, tree.Statements.Count);
        Assert.Equal(["slow"], Assert.IsType<TestDeclaration>(tree.Statements[2]).Tags);
    }

    [Fact]
    public void A_mock_whose_type_no_with_follows_is_no_mock()
    {
        // Y9: `mock` is the statement where a type, `with` and a type follow it; `mock Clock FakeClock` declares `Clock` of a type named
        // `mock`, and the name after it is `syntax`, and so is `mock Clock as FakeClock`, whose `as` is no `with` (L18; assumed: D2)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("mock Clock FakeClock").Distinct());
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("mock Clock as FakeClock").Distinct());
        Assert.StartsWith("(mock ", Tree("mock Clock with FakeClock"));
    }

    [Theory]
    [InlineData("check a.Count == 2", "a.Count == 2")]
    [InlineData("check a.Count==2", "a.Count==2")]
    [InlineData("check   a.Count  ==  2   // the count", "a.Count == 2")]
    [InlineData("check F(1,\n    2) == 3", "F(1, 2) == 3")]
    [InlineData("check F(1, // one\n    2) == 3", "F(1, 2) == 3")]
    [InlineData("check List<List<int>>().Count == 0", "List<List<int>>().Count == 0")]
    [InlineData("check name == \"a {b}\"", "name == \"a {b}\"")]
    public void The_text_of_a_check_is_its_condition_as_written_on_one_line(string program, string text)
    {
        // Y6: the text of the failure is the condition as the source writes it, each run of spaces, line breaks and comments between two
        // tokens one space (said it back)
        Assert.Equal(text, Assert.IsType<AssertionStatement>(Parse(program).Program.Statements.Single()).Text);
    }

    [Fact]
    public void A_cluster_test_is_passed_over_whole()
    {
        // Y8 with section 13: `test cluster N seed S { ... }` is read to the end of its block, nothing in it parsed, so that the checker
        // says `not supported` once at its line (assumed: D7)
        var program = "test cluster 3 seed 42 {\n    a = spawn Store()\n    split 2 | 3\n    if a.Count() > 0 {\n        heal\n    }\n\n    check a.Count() == 1\n}\nint x = 1";
        var (tree, diagnostics) = Parse(program);
        Assert.Empty(diagnostics.Items);
        Assert.Equal("(test-cluster {}) (declare int x (int 1))", SyntaxPrinter.Print(tree));
        Assert.Equal(9, Assert.IsType<TestDeclaration>(tree.Statements[0]).Body.EndLine);
    }

    [Theory]
    [InlineData("data User(int Id, string Name)", "(data User(int Id, string Name))")]
    [InlineData("data Admin(int Level) : User", "(data Admin(int Level) : User)")]
    [InlineData("data Empty", "(data Empty)")]
    [InlineData("data Item(int ProductId, int Count = 1)", "(data Item(int ProductId, int Count = (int 1)))")]
    [InlineData("data Pair<A, B>(A First, B Second)", "(data Pair<A, B>(A First, B Second))")]
    [InlineData("data Tree(int Key, Tree? Left, Tree? Right)", "(data Tree(int Key, Tree? Left, Tree? Right))")]
    [InlineData("class Guest(int Number) : User(\"guest {Number}\")", "(class Guest(int Number) : User((string \"guest \" Number)))")]
    [InlineData("class User(int Id, mut string Name) equal by Id", "(class User(int Id, mut string Name) equal by Id)")]
    [InlineData("class Key(int Id, string Kind, mut int Hits) equal by Id, Kind", "(class Key(int Id, string Kind, mut int Hits) equal by Id, Kind)")]
    [InlineData("class Pet(weak Owner? Keeper)", "(class Pet(weak Owner? Keeper))")]
    [InlineData("class Button(string Name, mut () => void OnClick)", "(class Button(string Name, mut () => void OnClick))")]
    [InlineData("class Dog : Animal, Named {\n    pub string Name() => \"Rex\"\n}", "(class Dog : Animal, Named {(function pub string Name() => (string \"Rex\"))})")]
    [InlineData("enum Plan { Free, Pro }", "(enum Plan {Free, Pro})")]
    [InlineData("enum Plan { Free = 1, Pro = 2 }", "(enum Plan {Free = (int 1), Pro = (int 2)})")]
    [InlineData("flags Access { Read, Write, Run }", "(flags Access {Read, Write, Run})")]
    [InlineData("interface Shape {\n    int Area()\n    string Text()\n}", "(interface Shape {(function int Area()) (function string Text())})")]
    [InlineData("closed class Shape", "(class closed Shape)")]
    [InlineData("pub closed data Shape(int X)", "(data pub closed Shape(int X))")]
    [InlineData("closed interface Named {\n    string Name()\n}", "(interface closed Named {(function string Name())})")]
    [InlineData("interface Round : Shape {\n    int Radius()\n}", "(interface Round : Shape {(function int Radius())})")]
    [InlineData("impl Shape for Dot {\n    pub int Area() => 1\n}", "(implblock  : Shape for Dot {(function pub int Area() => (int 1))})")]
    [InlineData("union Pet(Cat, Dog, Bird)", "(union Pet(Cat, Dog, Bird))")]
    [InlineData("pub union Code(int, string) {\n    pub int Size() => 1\n}", "(union pub Code(int, string) {(function pub int Size() => (int 1))})")]
    [InlineData("union StoreError(\n    NotFound,\n    List<string>\n)", "(union StoreError(NotFound, List<string>))")]
    [InlineData("union Option<T>(T, None)", "(union Option<T>(T, None))")]
    public void A_type_declaration_takes_its_form(string program, string tree)
    {
        // D1: `data` with its primary constructor; D7: its base; D8: `data` without fields; D11: a default value; T19: type parameters; R6: a
        // recursive `data` type; K1: `class`; K10: a base with arguments; K6: a base and interfaces; K8 and K15: `equal by`; R5: `weak T?`;
        // F11: a field of function type; D12: `enum`, D18: its numbers; D13: `flags`; K7: an interface with bodiless members; K21: `closed`
        // right before `class`, `data` or `interface`, and an interface's base, which K21 reads as a direct descendant of a `closed` one;
        // section 4: an `impl` block, no name of its own, its interface the one base and its class after `for`; D22: a named union, its cases
        // in parentheses, on lines of their own too, with a body of methods (D24) and with type parameters, which the checker refuses
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void The_word_closed_stands_right_before_a_class_a_data_type_or_an_interface_and_is_a_name_elsewhere()
    {
        // K21 with L18: `closed` is a word right before `class`, `data` or `interface`, and a name everywhere else, as `thread` is
        // before `static`
        Assert.Equal("(assign-or-declare closed true) (call print closed)", Tree("closed = true\nprint(closed)"));
        Assert.Equal("(declare bool closed false)", Tree("bool closed = false"));
        Assert.Equal("(call print (. closed Count))", Tree("print(closed.Count)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("closed enum Plan { Free }"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("pub closed actor Store {\n}"));
    }

    [Fact]
    public void The_word_union_starts_a_declaration_of_a_named_union_and_is_a_name_elsewhere()
    {
        // D22 with L18: `union` is a word at the start of a declaration, a name and a parenthesis of types after it, and a name everywhere
        // else, as `thread` is before `static`; a function whose result is a type named `union` keeps its reading, since a parameter has a
        // name after its type
        Assert.Equal("(assign-or-declare union (int 1)) (call print union)", Tree("union = 1\nprint(union)"));
        Assert.Equal("(declare int union (int 2))", Tree("int union = 2"));
        Assert.Equal("(call print (. union Count))", Tree("print(union.Count)"));
        Assert.Equal("(call union (int 1))", Tree("union(1)"));
        Assert.Equal("(function union F(int x) => x)", Tree("union F(int x) => x"));
        Assert.Equal("(function union F() => (int 1))", Tree("union F() => 1"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("union Pet(Cat, )"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("union Pet(Cat,\n    Dog Bird)"));
    }

    [Fact]
    public void A_class_body_holds_fields_methods_and_constructors()
    {
        // K7: fields, methods and constructors in a class body; K14: a further constructor with `: this(...)` and a field without
        // `mut`; D16: the body of a `data` type; M6: the `mut` marker of a method after its visibility
        var program = "class Counter {\n    mut int count = 0\n    pub static int Step = 2\n\n    pub void Add() {\n        count = count + Step\n    }\n\n    pub int Value() => count\n}";
        Assert.Equal(
            "(class Counter {(field mut int count (int 0)) (field pub static int Step (int 2)) (function pub void Add() {(assign-or-declare count (+ count Step))}) (function pub int Value() => count)})",
            Tree(program));
        // K7, K18: a field is written `Type name`, a `static` one among them, so that the type K18 reads at a `static` field is always
        // written: with neither a type nor `mut`, the one word that admits a field without a type (K7 with V2), it is `syntax`
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class C {\n    pub static One = () => 1\n}"));
        Assert.Equal(
            "(class Counter(int Start) {(constructor pub Counter() this((int 0)) {}) (function pub int Value() => Start)})",
            Tree("class Counter(int Start) {\n    pub Counter() : this(0) { }\n\n    pub int Value() => Start\n}"));
        // K14, L18: `base` after a constructor's `:` passes the arguments of the base, and is a name everywhere else
        Assert.Equal(
            "(class Dog : Animal {(constructor pub Dog(string n) base(n, (int 4)) {(assign-or-declare base n)})})",
            Tree("class Dog : Animal {\n    pub Dog(string n) : base(n, 4) {\n        base = n\n    }\n}"));
        Assert.Equal(
            "(class Point {(field int x) (constructor pub Point(int value) {(assign-or-declare x value)})})",
            Tree("class Point {\n    int x\n\n    pub Point(int value) {\n        x = value\n    }\n}"));
        Assert.Equal(
            "(class Admin(int Level) : User {(function pub override string Text() => (string \"admin \" Name \" \" Level))})",
            Tree("class Admin(int Level) : User {\n    pub override string Text() => \"admin {Name} {Level}\"\n}"));
        Assert.Equal(
            "(data Counter(int Count) {(function pub mut void Increment() {(assign-or-declare Count (+ Count (int 1)))})})",
            Tree("data Counter(int Count) {\n    pub mut void Increment() {\n        Count = Count + 1\n    }\n}"));
    }

    [Theory]
    [InlineData("Send(copy node)", "(call Send copy node)")]
    [InlineData("Send(move node)", "(call Send move node)")]
    [InlineData("Send(copy(node))", "(call Send copy (paren node))")]
    [InlineData("Send(copy Box(1), move xs)", "(call Send copy (call Box (int 1)), move xs)")]
    [InlineData("Send(to: copy node)", "(call Send to: copy node)")]
    [InlineData("Send(copy)", "(call Send copy)")]
    [InlineData("Send(copy, move)", "(call Send copy, move)")]
    [InlineData("Send((copy)(x))", "(call Send (call (paren copy) x))")]
    [InlineData("Send(copy[0])", "(call Send (index copy (int 0)))")]
    [InlineData("Send(copy.N)", "(call Send (. copy N))")]
    [InlineData("Send(move - 1)", "(call Send (- move (int 1)))")]
    [InlineData("Send(copy ([1]))", "(call Send copy (paren (list (int 1))))")]
    [InlineData("copy = move", "(assign-or-declare copy move)")]
    public void Copy_and_move_before_an_argument_are_its_words_and_names_elsewhere(string program, string tree)
    {
        // U12: `copy` and `move`, contextual words of section 6, read before an argument as `mut` is (L12): the word where an expression
        // follows, `copy(x)` among them, and a name with nothing after it, before `[`, `-`, `*`, `&` or `with`, which go on from a name, and
        // in parentheses, so that a variable named `copy` is called as `(copy)(x)`; before `.` or another token that begins no expression it
        // is the name too (section 6's assumed reading)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("void Take(move Cart c) {\n}", "(function void Take(move Cart c) {})")]
    [InlineData("void Take(move List<Cart> cs, int n) {\n}", "(function void Take(move List<Cart> cs, int n) {})")]
    [InlineData("void Take(move int n) {\n}", "(function void Take(move int n) {})")]
    [InlineData("void Take(move (int) => int f) {\n}", "(function void Take(move (int) => int f) {})")]
    [InlineData("void Run((move Cart, int) => void f) {\n}", "(function void Run((move Cart, int) => void f) {})")]
    [InlineData("((move Cart) => void)? g = null", "(declare ((move Cart) => void)? g null)")]
    [InlineData("void Take(int move) {\n}", "(function void Take(int move) {})")]
    [InlineData("Run((move) => move)", "(call Run (lambda (move) move))")]
    [InlineData("Run((move Cart c) => print(c))", "(call Run (lambda (move Cart c) (call print c)))")]
    public void Move_before_a_parameter_and_in_a_function_type_is_its_word(string program, string tree)
    {
        // U12, section 6: `move` before a parameter's type, as `mut` stands there, and before a parameter of a function type,
        // the word where a type follows it, a name, a word of a type or `(`, and a name elsewhere, a parameter named `move` among them
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void Move_in_a_type_stands_before_a_parameter_of_a_function_type_alone()
    {
        // U12: a C function's parameter takes no `move` (R17), and `move` before a type that is no function type's parameter is no type
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("extern \"C\" (move int) => void f = Tick\n"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("(move int) x = 1\n"));
    }

    [Theory]
    [InlineData("void Take(mut move Cart c) {\n}")]
    [InlineData("void Take(mut move c) {\n}")]
    [InlineData("void Take(move mut Cart c) {\n}")]
    [InlineData("void Take(move mut c) {\n}")]
    [InlineData("Run((mut move c) => print(c))")]
    public void A_parameter_written_both_mut_and_move_is_syntax(string program)
    {
        // U12: a parameter takes one of `mut` and `move`, so that both, in either order, are `syntax` at the parameter, `move` before a name
        // being the word (assumed, section 6, as a C function's parameter written `move` is `syntax`)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Theory]
    [InlineData("b = a with { Name = \"Bea\" }", "(assign-or-declare b (with a Name = (string \"Bea\")))")]
    [InlineData("value = Find(id) else {\n    NotFound => 0\n}", "(assign-or-declare value (else (call Find id) [((type NotFound) => (int 0))]))")]
    [InlineData("value = Find(id) else {\n    NotFound => return Missing(id)\n}", "(assign-or-declare value (else (call Find id) [((type NotFound) => (return (call Missing id)))]))")]
    [InlineData("value = Find(2) else {\n    NotFound => throw\n}", "(assign-or-declare value (else (call Find (int 2)) [((type NotFound) => (throw))]))")]
    [InlineData("Remove(1) else {\n    NotFound => print(\"none\")\n}", "(else (call Remove (int 1)) [((type NotFound) => (call print (string \"none\")))])")]
    [InlineData("throw \"negative\"", "(throw (string \"negative\"))")]
    [InlineData("throw ConfigMissing(\"app.json\")", "(throw (call ConfigMissing (string \"app.json\")))")]
    [InlineData("c.Home.City = \"Wien\"", "(assign (. (. c Home) City) (string \"Wien\"))")]
    [InlineData("ages[\"Ann\"] = 31", "(assign (index ages (string \"Ann\")) (int 31))")]
    [InlineData("print(Email(1)?.Bytes.Count ?? 0)", "(call print (?? (. (?. (call Email (int 1)) Bytes) Count) (int 0)))")]
    [InlineData("Fill(mut numbers)", "(call Fill mut numbers)")]
    [InlineData("Greet(\"Ann\", word: \"bye\")", "(call Greet (string \"Ann\"), word: (string \"bye\"))")]
    [InlineData("print(\"next {count + 1}\")", "(call print (string \"next \" (+ count (int 1))))")]
    [InlineData("print(\"{Counter(2)}\")", "(call print (string (call Counter (int 2))))")]
    [InlineData("Show(90min)", "(call Show (unit 90min))")]
    [InlineData("print(c == 'a')", "(call print (== c (char 97)))")]
    [InlineData("raw {\n    print(1)\n}", "(raw {(call print (int 1))})")]
    [InlineData("use net/http", "(use net/http)")]
    [InlineData("print(int(2.5))", "(call print (call int (real 2.5)))")]
    [InlineData("print(Plan.Pro.Number)", "(call print (. (. Plan Pro) Number))")]
    [InlineData("print(Access.None.Has(Access.Read))", "(call print (call (. (. Access None) Has) (. Access Read)))")]
    [InlineData("print(this.Count)", "(call print (. this Count))")]
    public void An_expression_or_a_statement_takes_its_form(string program, string tree)
    {
        // D5: `with`; O5: the postfix `else` on a call, its arms with a value, a `return` or a bare `throw`; O7: `throw` with a string or a
        // value; M4: assignment into a path and into an index (M9); N5 and N4: `?.` and `??`; M7: `mut` before an argument; F12: an
        // argument by name; L6: holes; L14: a unit literal; T21: a `char` against a `char`; R7: `raw`; F10: `use`; T10: a conversion as a
        // call of the type; D18: `.Number`; D17: `.Has`; K7: `this`
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("x = (1 +", 1)]
    [InlineData("print(1", 1)]
    [InlineData("a = 1\nprint(1 +)", 2)]
    [InlineData("x = 1 2", 1)]
    [InlineData("class Vec(int X) {\n    pub static Vec operator +(Vec a, Vec b) => Vec(a.X + b.X)\n}", 2)]
    [InlineData("x = 1\n}", 2)]
    [InlineData("print(if)", 1)]
    public void Text_no_rule_gives_a_meaning_is_syntax_at_the_line_where_it_stops_making_sense(string program, int line)
    {
        // E4: an unclosed `(` at the end of the file, a token after a complete statement, a `}` that closes nothing, `print(if)`
        // (L12); K5: "There are no operator declarations ... a declaration of one is `syntax` (E4)"; E2: at the line where the text
        // stops making sense
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Fact]
    public void After_an_error_the_next_line_parses_on_its_own()
    {
        // E1 per text, E2: each statement with an error is one error at its line, and the statement between them parses
        var (tree, diagnostics) = Parse("print(1 +)\nprint(2)\nprint(3");
        Assert.Equal([(ErrorIds.Syntax, 1), (ErrorIds.Syntax, 3)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 2))", SyntaxPrinter.Print(tree));
    }

    [Fact]
    public void A_statement_over_several_lines_with_an_error_is_one_error_and_the_next_statement_parses()
    {
        // E1 and E2: one error, at the line of the token that stops making sense, and the statement after the closing `)` parses
        var (tree, diagnostics) = Parse("print(\n    1 +,\n    2\n)\nprint(9)");
        Assert.Equal([(ErrorIds.Syntax, 2)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 9))", SyntaxPrinter.Print(tree));
    }

    [Fact]
    public void A_binary_operator_reports_the_line_of_the_operator()
    {
        // E2: a binary operator's node carries its operator's line, so that an error there names it; the left operand stands on the
        // line before it, and a node that took the operand's line would fail. L4: the operator at the end of the first line continues
        var (tree, _) = Parse("total = (1\n    + 2)");
        var declaration = Assert.IsType<AssignOrDeclare>(tree.Statements[0]);
        var sum = Assert.IsType<BinaryExpression>(Assert.IsType<ParenthesizedExpression>(declaration.Value).Inner);
        Assert.Equal(2, sum.Line);
        Assert.Equal(1, sum.Left.Line);
        Assert.Equal(2, sum.Right.Line);
        var (ending, _) = Parse("total = (1 +\n    2)");
        var onFirst = Assert.IsType<BinaryExpression>(Assert.IsType<ParenthesizedExpression>(Assert.IsType<AssignOrDeclare>(ending.Statements[0]).Value).Inner);
        Assert.Equal(1, onFirst.Line);
        Assert.Equal(2, onFirst.Right.Line);
    }

    [Fact]
    public void A_stray_else_without_a_block_is_one_syntax_and_the_next_statement_parses()
    {
        // C2, E4: the stray `else` is `syntax`; with no block and no `if` after it, the statement is given up under that one error (E1)
        var (after, first) = Parse("if a {\n}\nelse print(1)\nprint(2)");
        Assert.Equal([(ErrorIds.Syntax, 3)], first.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 2))", SyntaxPrinter.Print(after));
        var (alone, second) = Parse("else print(1)\nprint(2)");
        Assert.Equal([(ErrorIds.Syntax, 1)], second.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 2))", SyntaxPrinter.Print(alone));
    }

    [Fact]
    public void A_range_chains_with_nothing()
    {
        // the reading on C8 (README): a range has two ends, so a third is text no rule gives a meaning (E4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = 1..2..3"));
    }

    [Fact]
    public void A_function_declared_in_a_block_stands_beside_the_declaration_that_holds_the_block()
    {
        // F20 (README): a function of the file under a name no source writes, which each use of its name in its block has too; the text of the
        // tree writes that name as a trace does
        static string Lifted(string program) => InnerFunctions.Traced(Tree(program));

        Assert.Equal(
            "(function void F() {(call print (call F.G))}) (function int F.G() => (int 1)) (call F)",
            Lifted("void F() {\n    int G() => 1\n    print(G())\n}\n\nF()"));

        // one in another such function
        Assert.Equal(
            "(function void F() {(call F.G)}) (function void F.G.H() {}) (function void F.G() {(call F.G.H)})",
            Lifted("void F() {\n    void G() {\n        void H() {\n        }\n        H()\n    }\n    G()\n}"));
    }

    [Fact]
    public void A_hole_with_more_than_one_expression_is_syntax_at_its_line()
    {
        // L6: a hole holds one expression; the error names the line of the token that is not part of it (E1), which is the hole's line, since a hole does not span lines
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("x = 1\nprint(\"{a b}\")"));
    }

    [Fact]
    public void A_modifier_written_twice_is_syntax()
    {
        // a reading under E4's general clause (README; a question for a design round): no rule gives a modifier written twice a
        // meaning, in a type body (K7: class bodies follow C#, which refuses it) or outside one; the id could be the checker's, and the
        // front end reports `syntax`
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class A {\n    pub pub int x = 1\n}"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("mut mut x = 1"));
    }

    [Fact]
    public void A_field_without_a_written_type_is_a_field_with_its_modifiers()
    {
        // the reading on K7 with V2 (README; a question for a design round): V2's form, which speaks of variables, read in a type body
        // as a field without a written type; K7 shows a field as `Type name`, and the record's actor bodies write
        // `mut users = Map<int, User>()`
        Assert.Equal("(class A {(field mut count (int 0)) (field pub mut total (int 1))})", Tree("class A {\n    mut count = 0\n    pub mut total = 1\n}"));
    }

    [Theory]
    [InlineData("pub int x = 1", "(declare pub int x (int 1))")]
    [InlineData("static mut y = 2", "(mut-declare static y (int 2))")]
    [InlineData("void F() {\n    override int x = 1\n}", "(function void F() {(declare override int x (int 1))})")]
    [InlineData("pub class X {\n}", "(class pub X {})")]
    [InlineData("static data D(int X)", "(data static D(int X))")]
    public void Every_modifier_written_stays_on_the_declaration_for_the_checker(string program, string tree)
    {
        // F9, K7, D1: the modifiers are kept where they are written; which of them apply at the top level, in a block or on a type is the
        // checker's, so the front end refuses none
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("long* p = null", "(declare long* p null)")]
    [InlineData("byte** pp = null", "(declare byte** pp null)")]
    [InlineData("void* v = Ptr<void>(m)", "(declare void* v (call Ptr<void> m))")]
    [InlineData("int?* q = null", "(declare int?* q null)")]
    [InlineData("List<int*> xs = List<int*>()", "(declare List<int*> xs (call List<int*>))")]
    [InlineData("void Fill(byte* buf, long n) {\n}", "(function void Fill(byte* buf, long n) {})")]
    [InlineData("p = &n", "(assign-or-declare p (& n))")]
    [InlineData("q = &a[i]", "(assign-or-declare q (& (index a i)))")]
    [InlineData("q = &(*b).Next", "(assign-or-declare q (& (. (paren (* b)) Next)))")]
    [InlineData("x = *p + 1", "(assign-or-declare x (+ (* p) (int 1)))")]
    [InlineData("print(*b.Next)", "(call print (* (. b Next)))")]
    [InlineData("y = **pp", "(assign-or-declare y (* (* pp)))")]
    [InlineData("x = a & b", "(assign-or-declare x (& a b))")]
    [InlineData("*p = 7", "(assign (* p) (int 7))")]
    [InlineData("(*b).Next = q", "(assign (. (paren (* b)) Next) q)")]
    [InlineData("x = a\n*p = 3", "(assign-or-declare x a) (assign (* p) (int 3))")]
    [InlineData("x = a *\n    b", "(assign-or-declare x (* a b))")]
    [InlineData("Block* b = Ptr<Block>(m)", "(declare Block* b (call Ptr<Block> m))")]
    [InlineData("match *p {\n    else => print(0)\n}", "(match (* p) [(else => (call print (int 0)))])")]
    [InlineData("Fill(mut *p)", "(call Fill mut (* p))")]
    [InlineData("q = &*p", "(assign-or-declare q (& (* p)))")]
    [InlineData("a * b = c", "(declare a* b c)")]
    public void A_raw_pointer_is_written_as_c_sharp_writes_it(string program, string tree)
    {
        // R10: the type `int*`, `int**` a pointer to one, `void*` the untyped one (R14), in a declaration and a parameter, and in a type
        // argument, since R10 lets a pointer type stand anywhere a type stands, where C# refuses one (CS0306); every type the parser
        // reads takes the suffix, its trial parses among them, so a statement `a * b = c` declares `b` a pointer to an `a`, as C# reads
        // `a * b = c;`, while `x = a * b` stays a product;
        // the read `*p` and the address `&x` are prefix operators that bind as `-` does, so `*b.Next` reads through `b.Next`; `*p = v` and
        // `(*b).Next = q` write through a pointer; a line that starts with `*` starts a statement, and one that ends in `*` continues (L4);
        // `*` and `&` start a value as `-` does, after `match` and after the `mut` of an argument (M7).
        // `int?*` points to an `int?`, a pointee the checker judges
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void A_name_starts_a_product_only_inside_the_code_of_its_constant_type_parameter()
    {
        // T35, R10 (issue K1018): past the function that declares `N`, `N * p = q` declares a pointer to an `N` again; inside it the line
        // is a product, of the issue's `attempt` too
        Assert.EndsWith("(declare N* p q)", Tree("int F<const int N>() => 1\nN * p = q"));
        Assert.Contains("{(* N N)}", Tree("void F<const int N>() {\n    N * N\n}"));
        Assert.Contains("(attempt {(* N N)}", Tree("int F<const int N>() {\n    return attempt {\n        N * N\n    } else {\n        Crashed e => 0\n    }\n}"));
    }

    [Theory]
    [InlineData("naked void Switch() {\n    asm(\"ret\")\n}", "(function naked void Switch() {(asm \"ret\")})")]
    [InlineData("naked pub void S() {\n}", "(function pub naked void S() {})")]
    [InlineData("thread static mut long depth = 0", "(mut-declare static thread long depth (int 0))")]
    [InlineData("static mut long depth", "(mut-declare static long depth)")]
    [InlineData("thread = 1", "(assign-or-declare thread (int 1))")]
    [InlineData("print(thread.Count)", "(call print (. thread Count))")]
    [InlineData("extern \"C\" {\n    long write(int fd, byte* buf, long n)\n}", "(extern {(c-function long write(int fd, byte* buf, long n))})")]
    [InlineData("extern \"C\" { long write(int fd, byte* buf, long n) }", "(extern {(c-function long write(int fd, byte* buf, long n))})")]
    [InlineData("extern \"C\" in \"dbghelp\" {\n    int printf(byte* format, ...)\n    void Tick()\n}", "(extern in \"dbghelp\" {(c-function int printf(byte* format, ...)) (c-function void Tick())})")]
    [InlineData("extern \"C\" int OnSample(int frames) {\n    return frames\n}", "(function extern int OnSample(int frames) {(return frames)})")]
    [InlineData("extern \"C\" (int) => void f = Tick", "(declare extern \"C\" (int) => void f Tick)")]
    [InlineData("(extern \"C\" (int) => void)? g = null", "(declare (extern \"C\" (int) => void)? g null)")]
    [InlineData("extern \"C\" extern \"C\" (int) => int Pick() => Twice", "(function extern extern \"C\" (int) => int Pick() => Twice)")]
    [InlineData("extern \"C\" data Point(int X, int Y)", "(data extern Point(int X, int Y))")]
    public void A_function_with_no_frame_thread_state_and_the_forms_of_c_parse(string program, string tree)
    {
        // R12: `naked` before a signature, among the other modifiers in any order, as C# orders modifiers; R13: `thread` is a word only
        // before `static`, and a name everywhere else (L18), and state written without an initial value parses, which the checker
        // judges (`static-state`); R16: a block of C functions with no bodies, on one line or on several, the
        // library after `in`, `...` the last parameter; R16: a function of the package's own in the C calling convention; R17: the type
        // of a C function, its nullable form in parentheses, and `extern "C"` before `(` starts that type; R17: data in C's layout
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("asm(\"nop\")", "(asm \"nop\")")]
    [InlineData("asm(\"nop\", \"nop\")", "(asm \"nop\" \"nop\")")]
    [InlineData("asm(\"add {r}, 1\", r = inout(reg) count)", "(asm \"add {r}, 1\" [r = inout(reg) count])")]
    [InlineData("asm(\"mov {}, {}\", out(reg) x, in(\"eax\") y)", "(asm \"mov {}, {}\" [out(reg) x] [in(\"eax\") y])")]
    [InlineData("asm(\"xchg {a}, {b}\", a = inout(reg) x => y, b = inout(reg) z => _)", "(asm \"xchg {a}, {b}\" [a = inout(reg) x => y] [b = inout(reg) z => _])")]
    [InlineData("asm(\"{a}\", a = inout(reg) (x) => y)", "(asm \"{a}\" [a = inout(reg) (paren x) => y])")]
    [InlineData("asm(\"call {f}\", f = sym Tick, const 4, clobber_abi(\"C\"), options(nostack, raw))", "(asm \"call {f}\" [f = sym Tick] [const (int 4)] [clobber_abi(\"C\")] [options(nostack, raw)])")]
    [InlineData("asm(\"jmp {l}\", l = label {\n    print(1)\n})", "(asm \"jmp {l}\" [l = label {(call print (int 1))}])")]
    [InlineData("asm(\"\"\"\n    nop\n    nop {x}\n    \"\"\", x = in(reg) 1)", "(asm \"nop\\nnop {x}\" [x = in(reg) (int 1)])")]
    [InlineData("asm(\"{x}\", x = in(reg) Pick(y => y))", "(asm \"{x}\" [x = in(reg) (call Pick (lambda (y) y))])")]
    [InlineData("asm(\"{x}\", x = frobnicate(reg) y)", "(asm \"{x}\" [x = frobnicate(reg) y])")]
    [InlineData("asm(\"{n}\", n = const (N * 2))", "(asm \"{n}\" [n = const (paren (* N (int 2)))])")]
    public void An_asm_statement_takes_its_operands_as_rust_writes_them(string program, string tree)
    {
        // R11: the templates first, then the operands in Rust's shape, a name and `=` where they have one, `in`, `out`, `inout` with a
        // register class or a register's string, `=>` that splits an operand (a lambda nowhere but in an argument of a call there), `_`,
        // `const` with a value and `sym` with a path, read as a value with no list, `clobber_abi`, `options` and `label` with its block; a word that is not Rust's parses, and the checker judges it
        // (`asm-operand`)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("int*? p = null", 1)]
    [InlineData("q = &F()", 1)]
    [InlineData("q = &(a + b)", 1)]
    [InlineData("q = &a?.b.c", 1)]
    [InlineData("q = &a?.b[0]", 1)]
    [InlineData("extern \"C++\" {\n}", 1)]
    [InlineData("extern \"C\" {\n    long write(int fd, ...) {\n    }\n}", 2)]
    [InlineData("extern \"C\" {\n    int printf(..., byte* format)\n}", 2)]
    [InlineData("extern \"C\" {\n    long errno\n}", 2)]
    [InlineData("int F(int x, ...) {\n}", 1)]
    [InlineData("x = asm(\"nop\")", 1)]
    [InlineData("asm(1)", 1)]
    [InlineData("asm()", 1)]
    [InlineData("asm(\"nop\", x = in(reg) 1, \"nop\")", 1)]
    [InlineData("extern \"C\" (int) F() {\n}", 1)]
    [InlineData("static thread mut long x = 0", 1)]
    [InlineData("extern \"C\" in dbghelp {\n}", 1)]
    [InlineData("void F() {\n    extern \"C\" {\n        int abs(int n)\n    }\n}", 2)]
    [InlineData("if true {\n    extern \"C\" {\n        int abs(int n)\n    }\n}", 2)]
    [InlineData("void F() {\n    naked void G() {\n        asm(\"ret\")\n    }\n}", 2)]
    [InlineData("class C {\n    naked void G() {\n        asm(\"ret\")\n    }\n}", 2)]
    [InlineData("static mut x", 1)]
    [InlineData("f = naked (long x) => x\nprint(f(1))", 1)]
    public void A_raw_form_outside_its_shape_is_syntax(string program, int line)
    {
        // E4: a pointer holds `null` itself, so `int*?` has no meaning (R10, as C#); `&` takes a place as the front end reads one (IsPlace);
        // `extern` names the convention "C" (R16, R17); a function of a block of C functions has no body, `...` is its last parameter, and
        // the block declares functions (R16), whether it declares a C library's variables standing open; `asm` is a statement whose
        // templates, string literals, come before its operands (R11); `extern "C" (` starts the type of a C function (R17); `thread`
        // is a word only before `static` (R13); a block of C functions stands at the top level of a file alone (R16), and so does a
        // `naked` function (R12), each read all the same, while before a lambda `naked` is no word of an expression; state takes a
        // type where it has no initial value (R13)
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Theory]
    [InlineData("extern \"C\"\n{\n    int abs(int n)\n}")]
    [InlineData("asm(\"jmp {l}\", l = label\n{\n})")]
    public void The_block_of_c_functions_and_of_label_opens_on_the_line_of_its_word(string program)
    {
        // C1: a block that opens on the next line is `braces-required` at the line of its construct, inside the parentheses of `asm` too,
        // where L4 passes the line break over; the block is read all the same
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors(program));
    }

    [Theory]
    [InlineData("xs.Map<int>(f)", "(call (. xs Map)<int> f)")]
    [InlineData("f(a < b, c > (d))", "(call f (call a<b, c> d))")]
    [InlineData("print(a < b, c > d)", "(call print (< a b), (> c d))")]
    [InlineData("print(a < b, c > .5)", "(call print (< a b), (> c (real .5)))")]
    [InlineData("print(a < b, c > d, e)", "(call print (< a b), (> c d), e)")]
    [InlineData("ys = List<long>.FromRaw(p, 0)", "(assign-or-declare ys (call (. List<long> FromRaw) p, (int 0)))")]
    public void Type_arguments_follow_a_member_access_too_and_are_told_from_comparisons_as_in_c_sharp(string program, string tree)
    {
        // T19: a call names its type arguments, after a member access too. How they are told from comparisons is a reading (README; a
        // question for a design round): the list is kept when `(` follows the `>`, and after a name when a member and its `(` follow,
        // R15's `List<T>.FromRaw(p, n)`, the one form the reference gives a generic name that is not called; C# (T17: generics as in C#)
        // also keeps it before `)`, `]`, `,`, `?` and a few more, which the front end reads as comparisons (the `.5` and `, e` rows); the
        // fact below pins the `)`
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void A_generic_name_that_is_not_called_is_a_comparison_without_its_right_operand()
    {
        // the reading on T17 with T19 (README): C# reads `a<b, c>` before `)` or `]` as a generic name; the front end reads a comparison,
        // which lacks its right operand there, so the shape is `syntax` (E4) at its line
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("f(a < b, c >)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = xs[a < b, c >]"));
    }

    [Fact]
    public void An_enum_or_flags_type_has_no_type_parameters()
    {
        // a reading under E4's general clause (README; a question for a design round): D12 and D13 give an enum and a flags type a name
        // and a body and no type parameters, so type parameters there are text no rule gives a meaning; the id could be the checker's
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("enum E<T> { A }"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("flags F<T> { A }"));
    }

    [Fact]
    public void A_second_question_mark_on_a_type_is_syntax()
    {
        // a reading under E4's general clause (README; a question for a design round): N1 gives a type one `?`, so a second is text no
        // rule gives a meaning; the id could be the checker's
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("int? ? x = 1"));
    }

    [Theory]
    [InlineData("void Run((int) => int | NotFound f) {\n}", "(function void Run((int) => (int | NotFound) f) {})")]
    [InlineData("((int) => int) | NotFound g = null", "(declare ((int) => int) | NotFound g null)")]
    public void The_arrow_of_a_function_type_reaches_to_the_end_of_the_type(string program, string tree)
    {
        // F11: `(int) => int | NotFound` returns the union, and a union of a function type and another type is written
        // `((int) => int) | NotFound` (F11 records)
        Assert.Equal(tree, Tree(program));
    }

    [Fact]
    public void The_printer_keeps_a_type_parameter_limit_and_parenthesizes_a_union_inside_a_type()
    {
        // T19: a limit; D9 with N1 and R3: a union inside a nullable, a weak or another union type, each tree printed as itself
        Assert.Equal("(data Box<T: Shape>(T Item))", Tree("data Box<T: Shape>(T Item)"));
        Assert.Equal("(declare (A | B)? x null)", Tree("(A | B)? x = null"));
        Assert.Equal("(declare (A | B) | C x null)", Tree("(A | B) | C x = null"));
        Assert.Equal("(declare A | (B | C) x null)", Tree("A | (B | C) x = null"));
        Assert.Equal("(declare weak (A | B)? x null)", Tree("weak (A | B)? x = null"));
        Assert.Equal("(declare weak A | B x null)", Tree("weak A | B x = null"));
    }

    [Fact]
    public void A_comment_inside_an_interpolation_is_syntax()
    {
        // L3: a comment runs to the end of its line, which an interpolation (L6) does not reach: text no rule gives a meaning (E4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(\"{x // note}\")"));
    }

    [Fact]
    public void A_conditional_in_a_hole_stands_in_parentheses()
    {
        // T40 (assumed): a `:` in a hole starts its format, as in C#; the `?` the error names is a conditional's,
        // where the parse of the expression before the `:` meets one, so that N5's `?[` and a nullable type argument before a format
        // are no conditional's
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(\"{n > 0 ? 1 : 2}\")"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(\"{xs?[0] > 0 ? 1 : 2}\")"));
        Assert.Empty(Errors("print(\"{(n > 0 ? 1 : 2)}\")"));
        Assert.Empty(Errors("print(\"{xs?[0]:D3}{List<int?>().Count:D3}\")"));
    }

    /// <summary>The expression's text and the format of each hole of the string the first statement's call takes.</summary>
    private static List<(string Source, string? Format)> Holes(string text)
    {
        var (tree, _) = Parse(text);
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(tree.Statements[0]).Expression);
        return [.. Assert.IsType<StringLiteral>(call.Arguments[0].Value).Segments.OfType<HoleSegment>().Select(h => (h.Source, h.Format))];
    }

    [Fact]
    public void A_hole_s_format_runs_from_its_first_colon_outside_brackets_to_its_end()
    {
        // X13 (issue K626): the expression ends at the first `:` that stands outside its parentheses, brackets and braces, as C#'s
        // interpolation reads it, and the rest of the hole is its format, which the checker reads; a `:` inside them is the expression's,
        // and so is a `:` in a char literal, a part of the literal's token
        Assert.Equal([("n", "F2"), ("n", null)], Holes("print(\"{n:F2} {n}\")"));
        Assert.Equal([("xs[i]", "D3"), ("F(a: 1)", "X"), ("(c ? 1 : 2)", "D2")], Holes("print(\"{xs[i]:D3}{F(a: 1):X}{(c ? 1 : 2):D2}\")"));
        Assert.Equal([("c == ':'", null), ("xs?[0]", "D3"), ("List<int?>().Count", "D3")], Holes("print(\"{c == ':'}{xs?[0]:D3}{List<int?>().Count:D3}\")"));
        Assert.Equal([(" n ", "D2"), ("n", "F2:G"), ("n", "")], Holes("print(\"{ n :D2}{n:F2:G}{n:}\")"));
        Assert.Empty(Errors("print(\"{n:F2:G}\")")); // the checker refuses the format
    }

    [Fact]
    public void A_core_word_after_a_dot_is_a_member_name_without_a_second_error()
    {
        // the reading on L12 (README; a question for a design round): a core word after the dot is a member name, with `(` after it or
        // not, a type name too, and the use adds no error, so that the one error stays the declaration's (E1)
        Assert.Empty(Errors("x.match(1)"));
        Assert.Empty(Errors("x.match"));
        Assert.Empty(Errors("x.int"));
        Assert.Equal("(call (. x if))", Tree("x.if()"));
    }

    [Fact]
    public void An_argument_carries_its_own_line()
    {
        // E2: an argument's node carries the line it stands on, inside an open `(` that L4 lets run over lines, and the call keeps its own
        var (tree, _) = Parse("print(Add(\n    total,\n    other\n))");
        var call = Assert.IsType<CallExpression>(Assert.IsType<ExpressionStatement>(tree.Statements[0]).Expression);
        var inner = Assert.IsType<CallExpression>(call.Arguments[0].Value);
        Assert.Equal([2, 3], inner.Arguments.Select(a => a.Line));
        Assert.Equal(1, call.Line);
    }

    [Fact]
    public void A_modifier_or_a_type_name_at_the_start_of_a_statement_is_a_name_where_no_declaration_follows()
    {
        // the reading on L12 (README; a question for a design round): a modifier or a built-in type's name at the start of a statement
        // is tried as a declaration and otherwise stands as a name, so `int.Parse(s)` is a member access on the type's name (T10 writes
        // a conversion as a call of the type) and a variable named `mut` is used without a second error (E1)
        Assert.Equal("(call (. int Parse) s)", Tree("int.Parse(s)"));
        var (tree, diagnostics) = Parse("mut = 1\nmut.Add(1)");
        Assert.Equal([(ErrorIds.ReservedWord, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(assign-or-declare mut (int 1)) (call (. mut Add) (int 1))", SyntaxPrinter.Print(tree));
        // a declaration that fails after its commit is its own error, not read again as an expression
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("print(1)\nint x = 1 +"));
    }

    [Fact]
    public void A_missing_block_takes_the_rest_of_its_line_under_the_one_braces_required()
    {
        // C1 with E1: the missing block is the construct's one error; a `;`, a statement that a `{` follows, or text that is no
        // statement in its place adds none, and the statement after the construct parses
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("if x;"));
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("while x;\nprint(1)"));
        var (tree, diagnostics) = Parse("if x y {\n    print(1)\n}\nprint(9)");
        Assert.Equal([(ErrorIds.BracesRequired, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 9))", SyntaxPrinter.Print(tree));
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("if x = 1 {\n}"));
    }

    [Fact]
    public void A_test_s_parameters_need_no_rows_and_an_empty_list_is_a_test_without_parameters()
    {
        // Y17: the parameters may run over two lines, and the block opens on the line where they or the words after them end (C1)
        TestDeclaration Only(string program)
        {
            var (tree, diagnostics) = Parse(program);
            Assert.Empty(diagnostics.Items);
            return Assert.IsType<TestDeclaration>(Assert.Single(tree.Statements));
        }

        var halves = Only("test \"halves\" (int n,\n    int m) tags slow {\n    check n / 2 <= n\n}");
        Assert.Equal((2, true, "slow"), (halves.Parameters!.Count, halves.Rows is null, Assert.Single(halves.Tags!)));
        Assert.Null(Only("test \"none\" () {\n    check true\n}").Parameters);
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("test \"halves\" (int n)\n{\n}"));
    }

    [Fact]
    public void A_function_s_contracts_stand_after_its_parameters_on_the_line_where_they_end()
    {
        // I1: `requires` and `ensures` after the parameters, any number of each in any order, each with the line of its word and
        // its condition's text as written; a `=>` after a condition opens the expression body, and a signature over two lines
        // takes them on its last line
        var (tree, diagnostics) = Parse("int Half(int n,\n    int m) requires n >= 0 ensures result * 2 <= n requires m != 0 => n / 2");
        Assert.Empty(diagnostics.Items);
        var f = tree.Statements.OfType<FunctionDeclaration>().Single();
        Assert.Equal([("requires", 2, "n >= 0"), ("ensures", 2, "result * 2 <= n"), ("requires", 2, "m != 0")], f.Contracts!.Select(c => (c.Word, c.Line, c.Check.Text)));
        Assert.NotNull(f.ExpressionBody);
        Assert.Null(Parse("int One() => 1").Program.Statements.OfType<FunctionDeclaration>().Single().Contracts);

        // the words are names everywhere else (I1), and a body on the line after them is `braces-required` at the signature's first
        // line, as for every function's body (C1)
        Assert.Empty(Errors("requires = 1\nensures = requires\nprint(ensures)"));
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("int Half(int n) requires n >= 0\n{\n    return n / 2\n}"));

        // a clause on a line of its own after the parameters is no clause, the body `braces-required` at the signature's first line and
        // the clause, read on its own, `syntax` at its line, and a condition runs on past a line that ends in an operator (L4), the body
        // opening on its last line (C1; assumed: the build's)
        Assert.Equal([(ErrorIds.BracesRequired, 1), (ErrorIds.Syntax, 2)], Errors("int Half(int n)\n    requires n >= 0 {\n    return n / 2\n}"));
        Assert.Empty(Errors("int Half(int n) requires n >= 0 &&\n    n < 9 ensures result >= 0 {\n    return n / 2\n}"));

        // a constructor's clauses stand before its body, after `: this(...)` or `: base(...)` (I4)
        var (classes, refused) = Parse("class Point(int X) {\n    pub Point() : this(0) requires true {\n    }\n}");
        Assert.Empty(refused.Items);
        var constructor = classes.Statements.OfType<TypeDeclaration>().Single().Members!.OfType<ConstructorDeclaration>().Single();
        Assert.Equal([("requires", 2, "true")], constructor.Contracts!.Select(c => (c.Word, c.Line, c.Check.Text)));

        // in a type body, a constructor's clauses before its `:` and its `{` on the line after them are `braces-required` at its first
        // line, its clause on a line of its own too, that clause read on its own as a member, `syntax` at its line; a method's `{` there
        // and its clause on a line of its own are `syntax` at their lines, its signature the bodiless form of an interface member (C1,
        // K7; assumed: the build's)
        Assert.Equal([(ErrorIds.BracesRequired, 2)], Errors("class Point(int X) {\n    pub Point() requires true : this(0) {\n    }\n}"));
        Assert.Equal([(ErrorIds.BracesRequired, 2)], Errors("class P {\n    pub P(int n) requires n > 0\n    {\n    }\n}"));
        Assert.Equal([(ErrorIds.BracesRequired, 2), (ErrorIds.Syntax, 3)], Errors("class P {\n    pub P(int n)\n        requires n > 0 {\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("class P {\n    pub int F(int n) requires n > 0\n    {\n        return n\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("class P {\n    pub int F(int n)\n        requires n > 0 {\n        return n\n    }\n}"));
    }

    [Fact]
    public void A_closer_missing_on_a_line_whose_parenthesis_runs_on_is_one_error_and_the_statement_after_it_parses()
    {
        // E1 with L4 (issue K702): a `)` or `]` expected on a line whose parenthesis or bracket closes on a line after it is the
        // statement's one error; the recovery reads the line break inside them as L4 does, and the statement after the closer parses
        var (tree, diagnostics) = Parse("(int n,\n    int m)\nprint(1)");
        Assert.Equal([(ErrorIds.Syntax, 1)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(call print (int 1))", SyntaxPrinter.Print(tree));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(1 2,\n    3)\nprint(4)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("xs = [1 2,\n    3]\nprint(4)"));
        // where no closer of the parenthesis left open on the first line stands after the error, the `)` of the second and the third line
        // closing their own, the recovery stops at the end of the error's line, so that the statements
        // after it parse and the mistake of the third line is its own error
        Assert.Equal([(ErrorIds.Syntax, 1), (ErrorIds.Syntax, 3)], Errors("print(1 2\nprint(3)\nprint(4 5)"));
    }

    [Fact]
    public void An_if_with_every_brace_on_its_own_line_is_one_braces_required_and_its_else_parses()
    {
        // C1 and C2 with E1: the C# brace style is one error per `if`, at the line of its condition; the `else` on its own line adds
        // none, and both branches parse. A stray `else` whose brace stands on the next line is its one `syntax` (E4), and its block parses
        var (braces, first) = Parse("if a\n{\n    print(1)\n}\nelse\n{\n    print(2)\n}");
        Assert.Equal([(ErrorIds.BracesRequired, 1)], first.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(if a {(call print (int 1))} else {(call print (int 2))})", SyntaxPrinter.Print(braces));
        var (stray, second) = Parse("if a {\n}\nelse\n{\n    print(2)\n}");
        Assert.Equal([(ErrorIds.Syntax, 3)], second.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal("(if a {} else {(call print (int 2))})", SyntaxPrinter.Print(stray));
    }

    [Fact]
    public void A_lambda_whose_arrow_ends_its_line_takes_its_body_on_the_next_line()
    {
        // the reading on F7 with L4 and C1 (README; a question for a design round): a `=>` that ends its line continues the statement
        // (L4), and C1 names no line for a lambda's block, so the block or the expression on the next line is no error
        Assert.Equal("(call Run (lambda (x) {(call print x)}))", Tree("Run(x =>\n{\n    print(x)\n})"));
        Assert.Equal("(assign-or-declare f (lambda (x) (* x (int 2))))", Tree("f = x =>\n    x * 2"));
    }

    [Fact]
    public void Mut_before_an_argument_is_a_modifier_only_where_an_expression_follows_it()
    {
        // M7: `mut` in front of an argument; the reading on L12 (README): `mut` with no expression after it is a name, so a variable of
        // that name is passed without a second error (E1)
        Assert.Equal("(call f mut)", Tree("f(mut)"));
        Assert.Equal("(call f mut, (int 1))", Tree("f(mut, 1)"));
    }

    [Fact]
    public void A_value_pattern_is_a_literal_a_negated_number_literal_or_a_path()
    {
        // C9: an arm names a literal, with `-` before a number literal read as part of it (L17 reads `-100` as one literal); D12: a
        // value by its path. Anything else there is text no rule gives a meaning (E4)
        Assert.Equal("(match x [((- (int 1)) => (call print (int 1)))])", Tree("match x {\n    -1 => print(1)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("match x {\n    -y => print(1)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("match x {\n    \"a\".Length => print(1)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("match x {\n    Plan.Free(1) => print(1)\n}"));
    }

    [Fact]
    public void A_second_weak_on_a_type_is_syntax()
    {
        // a reading under E4's general clause (README; a question for a design round): R3 and R5 write one `weak` before a type, so a
        // second is text no rule gives a meaning; the id could be the checker's
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("weak weak Node? x = null"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("class Pet(weak weak Owner? Keeper)"));
    }

    [Fact]
    public void A_type_parameter_s_limits_are_types_joined_by_plus()
    {
        // T19: `+` joins limits, and a `&` there, or a `+` with no type after it, is `syntax` (E4); a limit is read as a type,
        // so that a union or a parenthesized type there is no error of the parser's: the checker's `limit-not-interface` (CheckerTests)
        Assert.Equal("(data Box<T: A + B + C>(T Item))", Tree("data Box<T: A + B + C>(T Item)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("data Box<T: A & B>(T Item)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("data Box<T: A &>(T Item)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("data Box<T: A +>(T Item)"));
        Assert.Empty(Errors("data Box<T: A + (B | C)>(T Item)"));
        Assert.Empty(Errors("data Box<T: A | B>(T Item)"));
        Assert.Empty(Errors("data Box<T: (A | B)>(T Item)"));
    }

    [Theory]
    [InlineData("actor Counter {\n}", "(actor Counter {})")]
    [InlineData("pub actor Account(int Start) {\n    pub int Get() => Start\n}", "(actor pub Account(int Start) {(function pub int Get() => Start)})")]
    [InlineData("actor Parser stack 8mb per Id inbox drop {\n}", "(actor Parser [stack 1 (unit 8mb)] [per 1 Id] [inbox 1] {})")]
    [InlineData("actor Parser per Id stack 1.5kb {\n}", "(actor Parser [per 1 Id] [stack 1 (unit 1.5kb)] {})")]
    [InlineData("actor Worker on crash restart {\n}", "(actor Worker [on crash 1 restart] {})")]
    [InlineData("actor Worker on crash stop stack 8mb {\n}", "(actor Worker [on crash 1 stop] [stack 1 (unit 8mb)] {})")]
    [InlineData("actor Worker stack 8mb on crash restart max 3 in 1min after 5ms {\n}", "(actor Worker [stack 1 (unit 8mb)] [on crash 1 restart after (unit 5ms) max (int 3) in (unit 1min)] {})")]
    [InlineData("actor Worker per Id on crash escalate {\n}", "(actor Worker [per 1 Id] [on crash 1 escalate] {})")]
    [InlineData("actor Cache per node on crash stop {\n}", "(actor Cache [per 1 node] [on crash 1 stop] {})")]
    [InlineData("actor Session per int userId yield checks {\n}", "(actor Session [per 1 int userId] [yield 1] {})")]
    [InlineData("actor Worker on crash (c) {\n    restart\n} {\n    pub int Get() => 1\n}", "(actor Worker [on crash 1 block (lambda (c) {(decide restart)})] {(function pub int Get() => (int 1))})")]
    [InlineData("actor Worker yield checks {\n}", "(actor Worker [yield 1] {})")]
    [InlineData("c = spawn Counter(1)", "(assign-or-declare c (spawn (call Counter (int 1))))")]
    [InlineData("c = spawn Pair<int>(1)", "(assign-or-declare c (spawn (call Pair<int> (int 1))))")]
    [InlineData("print(spawn Counter().Get())", "(call print (call (. (spawn (call Counter)) Get)))")]
    [InlineData("c = spawn Worker() on crash restart", "(assign-or-declare c (spawn (call Worker) [on crash 1 restart]))")]
    [InlineData("c = spawn Worker() on crash restart after 1ms max 2 in 1min", "(assign-or-declare c (spawn (call Worker) [on crash 1 restart after (unit 1ms) max (int 2) in (unit 1min)]))")]
    [InlineData("c = spawn Worker() on crash restart max -1 in 2 after 0.5", "(assign-or-declare c (spawn (call Worker) [on crash 1 restart after (real 0.5) max (- (int 1)) in (int 2)]))")]
    [InlineData("f(spawn Worker() on crash stop, 2)", "(call f (spawn (call Worker) [on crash 1 stop]), (int 2))")]
    [InlineData("f([spawn Worker() on crash escalate])", "(call f (list (spawn (call Worker) [on crash 1 escalate])))")]
    [InlineData("f(spawn Worker() on crash (c) {\n    print(c)\n    stop\n}, 2)", "(call f (spawn (call Worker) [on crash 1 block (lambda (c) {(call print c) (decide stop)})]), (int 2))")]
    [InlineData("w = spawn Worker() on crash (crash) {\n    if crash.Place.Line > 2 {\n        escalate\n    }\n\n    restart\n}", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (crash) {(if (> (. (. crash Place) Line) (int 2)) {(decide escalate)}) (decide restart)})]))")]
    [InlineData("send c.Add(1)", "(send (call (. c Add) (int 1)))")]
    [InlineData("send Add(1)", "(send (call Add (int 1)))")]
    [InlineData("actor.Count = 1", "(assign (. actor Count) (int 1))")]
    public void The_forms_of_actors_parse(string program, string tree)
    {
        // U28: the block of a policy, its one parameter and its body, at `spawn` and after an actor's name, its decisions statements (U29)
        // U1: `actor` before a name declares an actor, the clauses after its name kept by their first word and its line, an `on crash` with
        // the words of a policy among them (U27), `per` with its words (U51), `yield`'s passed over; U2: `spawn` before a name, its type arguments where it writes them (U14, T19), makes one and
        // binds as C#'s `new`; U25, U26: the words of a policy after it, the knobs in either order, each value a number literal with its sign,
        // which the checker reads, and an `on crash` block after it kept by its line to the end of the expression; U6: `send` before a call
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("send c")] // U14: no call after `send`
    [InlineData("send c.Count")]
    [InlineData("print(send c.Add(1))")] // U6: `send` is a statement of its own
    [InlineData("x = send c.Get()")] // U16: the form before the result, so `syntax` and not `send-result`
    [InlineData("c = spawn Counter")] // U2: the arguments of the constructor; U16: `spawn Box` of a class, the form before the name
    [InlineData("actor Counter = 1")] // U1: a clause or the body after the name
    [InlineData("actor Counter(int Start) Start stack 8mb {\n}")] // U1: a clause starts with its word
    [InlineData("actor Store per Id : IStore {\n}")] // U1: the clauses follow the head a class has, its `:` list among it (K7)
    [InlineData("actor Parser stack {\n}")] // U1: `stack` takes a literal of bytes
    [InlineData("actor Parser stack 8 {\n}")]
    [InlineData("actor Parser stack 8s {\n}")]
    [InlineData("actor Parser stack size {\n}")]
    [InlineData("actor Parser stack 8mb Id {\n}")] // U1: and nothing after it, as the words of the clauses it does not build follow theirs
    [InlineData("actor Parser stack 8mb stack 4mb {\n}")] // U1: one `stack`, as C# refuses a modifier written twice (assumed)
    [InlineData("c = spawn Worker() on crash")] // U25: a word of the policy after `on crash`
    [InlineData("c = spawn Worker() on crash retry")]
    [InlineData("c = spawn Worker() on crash stop after 1ms")] // U26: the knobs follow `restart` alone
    [InlineData("c = spawn Worker() on crash escalate max 2 in 1min")]
    [InlineData("c = spawn Worker() on crash restart after")] // U26: each knob takes its number literal
    [InlineData("c = spawn Worker() on crash restart after pause")]
    [InlineData("c = spawn Worker() on crash restart max 2")] // U26: `max N` takes its `in` and its duration
    [InlineData("c = spawn Worker() on crash restart max 2 in")]
    [InlineData("c = spawn Worker() on crash restart after 1ms after 2ms")] // U26: each knob once (assumed, as `stack`)
    [InlineData("c = spawn Worker() on crash restart max 2 in 1min max 3 in 1min")]
    [InlineData("f(spawn Worker() on crash restart(3), 2)")] // U25: the policy ends the expression
    [InlineData("x = spawn Worker() on crash stop.Get()")]
    [InlineData("actor Worker on crash {\n}")] // U27: the same words after an actor's name
    [InlineData("actor Worker on crash stop after 1ms {\n}")]
    [InlineData("actor Worker on crash restart max 2 {\n}")]
    [InlineData("actor Worker on crash restart on crash stop {\n}")] // U27: one policy for the type (assumed, as `stack`)
    public void A_form_of_actors_without_its_parts_is_syntax(string program)
    {
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors(program));
    }

    [Theory]
    [InlineData("restart = 1\nprint(restart, stop)", "(assign-or-declare restart (int 1)) (call print restart, stop)")]
    [InlineData("w = spawn Worker() on crash (c) {\n    stop = 1\n    print(stop)\n    escalate\n}", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (c) {(assign-or-declare stop (int 1)) (call print stop) (decide escalate)})]))")]
    [InlineData("w = spawn Worker() on crash (c) {\n    f(() => restart)\n    g(() => {\n        stop\n    })\n    restart\n}", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (c) {(call f (lambda () restart)) (call g (lambda () {stop})) (decide restart)})]))")]
    [InlineData("w = spawn Worker() on crash (c) {\n    v = spawn Worker() on crash (d) {\n        stop\n    }\n    escalate\n}", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (c) {(assign-or-declare v (spawn (call Worker) [on crash 2 block (lambda (d) {(decide stop)})])) (decide escalate)})]))")]
    [InlineData("w = spawn Worker() on crash (c) { stop }", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (c) {(decide stop)})]))")]
    [InlineData("w = spawn Worker() on crash (c) {\n    if ok { stop } else { restart }\n}", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (c) {(if ok {(decide stop)} else {(decide restart)})})]))")]
    public void A_decision_is_a_statement_of_the_block_alone(string program, string tree)
    {
        // U29: `restart`, `stop` and `escalate` are statements in the block of `on crash` and names elsewhere, a lambda inside the block
        // among it, and before `=` in the block, as `send` is a name there (U6); a block inside a block holds its own decisions; a `}`
        // that closes a block written on one line (L5), the block itself or one the decision stands in inside it, ends the decision's
        // statement (assumed: L5 read for a decision)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("w = spawn Worker() on crash (c) {\n    stop; print(1)\n}", "(assign-or-declare w (spawn (call Worker) [on crash 1 block (lambda (c) {(decide stop) (call print (int 1))})]))")]
    public void A_semicolon_after_a_decision_is_semicolon_and_the_statement_after_it_parses(string program, string tree)
    {
        // U29 with L5: a `;` after a decision ends its statement as L5 ends one, so that it is `semicolon` at its line, not `syntax`,
        // and the statement after it on that line parses on its own (assumed: L5's end of a statement, read for a decision)
        var (parsed, diagnostics) = Parse(program);
        Assert.Equal([(ErrorIds.Semicolon, 2)], diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal(tree, SyntaxPrinter.Print(parsed));
    }

    [Theory]
    [InlineData("c = spawn Worker() on crash ()", 1)] // U28: one name in the parentheses
    [InlineData("c = spawn Worker() on crash (c, d) {\n    stop\n}", 1)]
    [InlineData("c = spawn Worker() on crash (Crashed c) {\n    stop\n}", 1)] // U29: and no type (assumed: S3)
    [InlineData("c = spawn Worker() on crash (c)", 1)] // U28: the block after the parameter
    [InlineData("c = spawn Worker() on crash {\n    stop\n}", 1)] // U28: the parameter in parentheses before the block
    [InlineData("c = spawn Worker() on crash (c) stop", 1)]
    [InlineData("c = spawn Worker() on crash (c) {\n    stop\n}.Get()", 3)] // U25: the block ends the expression
    [InlineData("if spawn Worker() on crash (c) {\n    x = attempt {\n        f()\n    }\n\n    stop\n} {\n}", 7)] // in a header too, where `attempt` in the block is the form (U28), the block ending the expression (U28, U25)
    [InlineData("c = spawn Worker() on crash (c) {\n    restart after 1ms\n}", 2)] // U29: `restart` takes no knobs (assumed: S3)
    [InlineData("c = spawn Worker() on crash (c) {\n    stop now\n}", 2)] // U29: a decision is a statement, which ends there, and text after it is syntax (E4)
    [InlineData("c = spawn Worker() on crash (c) {\n    return\n}", 2)] // U29: the block decides, with no `return` (assumed: S3)
    public void A_block_of_a_policy_without_its_parts_is_syntax(string program, int line)
    {
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Theory]
    [InlineData("x = attempt {\n    f()\n}", "(assign-or-declare x (attempt {(call f)}))")]
    [InlineData("attempt = 1", "(assign-or-declare attempt (int 1))")]
    [InlineData("if attempt {\n    f()\n}", "(if attempt {(call f)})")]
    [InlineData("if g(() => attempt {\n    f()\n}) {\n}", "(if (call g (lambda () (attempt {(call f)}))) {})")]
    [InlineData("if (attempt {\n    f()\n}) {\n}", "(if (paren (attempt {(call f)})) {})")]
    [InlineData("if g(attempt {\n    f()\n}) {\n}", "(if (call g (attempt {(call f)})) {})")]
    [InlineData("for x in [attempt {\n    f()\n}] {\n}", "(for x in (list (attempt {(call f)})) {})")]
    [InlineData("if xs[attempt {\n    f()\n}] {\n}", "(if (index xs (attempt {(call f)})) {})")]
    [InlineData("if match k {\n    else => attempt {\n        f()\n    }\n} {\n}", "(if (match-expression k [(else => (attempt {(call f)}))]) {})")]
    public void An_attempt_is_its_block_and_a_name_before_the_block_of_a_header(string program, string tree)
    {
        // section 6: `attempt { ... }` parses (a use of `std/`'s `retry` is a keyword's, J14: `KeywordTests`); before the block of an `if`, a `while`, a `for` or a
        // `match` the word `attempt` is a name, so that a variable of that name stands in a condition, as a struct literal is no condition in Rust; inside the
        // header's brackets, arms and blocks, a lambda's body and the block of `on crash` among them, the word is the form again, as Rust reads a struct literal
        // there (U28; section 6; its parentheses too, assumed: section 6, which names none; the name in the header itself assumed: section 6)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("x = retry")]
    [InlineData("every = 1")]
    [InlineData("x = every")]
    [InlineData("int every = 1")]
    [InlineData("void F(int retry) {\n}")]
    [InlineData("f = every => 1")]
    [InlineData("f = (every) => 1")]
    public void The_word_of_a_keyword_of_std_is_no_name(string program)
    {
        // J9, J14: `retry` and `every` are no names in any file, where a variable, a parameter or a name of an expression stands (record
        // section 9), and the word stands as the name, so the line reports nothing more (E1); `x = retry` is no use, since a use of `retry`
        // starts where a use of a file's keyword starts, where a `{` or an expression on the word's line follows it, and the word is
        // `reserved-word` where no use starts (record section 9, issue K667, as `x = twice` there; assumed: R3)
        Assert.Equal([(ErrorIds.ReservedWord, 1)], Errors(program));
    }

    [Theory]
    [InlineData("within d {\n    f()\n}", "(within d {(call f)})")]
    [InlineData("within 2s {\n}", "(within (unit 2s) {})")]
    [InlineData("within (d) {\n}", "(within (paren d) {})")]
    [InlineData("within a.B {\n    within 1s {\n    }\n}", "(within (. a B) {(within (unit 1s) {})})")]
    [InlineData("within = 3", "(assign-or-declare within (int 3))")]
    [InlineData("within(3)", "(call within (int 3))")]
    [InlineData("within.F()", "(call (. within F))")]
    [InlineData("x = within + 1", "(assign-or-declare x (+ within (int 1)))")]
    [InlineData("if within {\n}", "(if within {})")]
    public void A_within_is_its_block_and_a_name_where_no_block_follows_its_bound(string program, string tree)
    {
        // U38, U40: `within d { ... }` is a statement, its bound read as the condition of an `if` is; where no block follows the bound
        // the word is a name, a variable, a call or a member's target, as `attempt` is a name outside its form (section
        // 6)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("without deadline {\n    f()\n}", "(without-deadline {(call f)})")]
    [InlineData("within 1s {\n    without deadline {\n    }\n}", "(within (unit 1s) {(without-deadline {})})")]
    [InlineData("without = 3", "(assign-or-declare without (int 3))")]
    [InlineData("deadline = 3", "(assign-or-declare deadline (int 3))")]
    [InlineData("without(deadline)", "(call without deadline)")]
    [InlineData("within deadline {\n}", "(within deadline {})")]
    [InlineData("if without {\n}", "(if without {})")]
    public void A_block_without_deadline_is_its_two_words_and_each_is_a_name_elsewhere(string program, string tree)
    {
        // U70, L18: the two words before a `{` at the start of a statement are the block of issue K1111, and names everywhere else, as `within` is
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("without deadline 2s {\n}", ErrorIds.Syntax)]
    [InlineData("without deadline d {\n}", ErrorIds.Syntax)]
    [InlineData("without deadline\n{\n}", ErrorIds.BracesRequired)]
    public void A_block_without_deadline_takes_no_bound_and_opens_on_its_line(string program, string id)
    {
        // U70, C1: a value in the place of the `{`, and a `{` on a following line, at the line of `without`
        Assert.Equal([(id, 1)], Errors(program));
    }

    [Theory]
    [InlineData("s.Get(1) within 2s", "(call (. s Get) (int 1) (within (unit 2s)))")]
    [InlineData("x = s.Get() within d * 2", "(assign-or-declare x (* (call (. s Get) (within d)) (int 2)))")]
    [InlineData("x = s.Get() within (d * 2)", "(assign-or-declare x (call (. s Get) (within (paren (* d (int 2))))))")]
    [InlineData("x = s.Get() within -d", "(assign-or-declare x (call (. s Get) (within (- d))))")]
    [InlineData("x = s.Get() within b.Bound()", "(assign-or-declare x (call (. s Get) (within (call (. b Bound)))))")]
    [InlineData("x = s.Get() within 2s else {\n    Gone => 0\n}", "(assign-or-declare x (else (call (. s Get) (within (unit 2s))) [((type Gone) => (int 0))]))")]
    [InlineData("x = s.Get() within Bound() else {\n    Gone => 0\n}", "(assign-or-declare x (call (. s Get) (within (else (call Bound) [((type Gone) => (int 0))]))))")]
    [InlineData("send s.Add(1) within 2s", "(send (call (. s Add) (int 1) (within (unit 2s))))")]
    [InlineData("x = within(1) within 2s", "(assign-or-declare x (call within (int 1) (within (unit 2s))))")]
    public void A_within_after_a_call_is_its_clause_and_takes_a_unary_expression(string program, string tree)
    {
        // U39, U41: `x.M() within d` bounds the one call, its operand a unary expression, as T35's constant operand is, so that `* 2`
        // applies to the call's result and a computed bound stands in parentheses, and the clause stands before a postfix `else` (O5)
        // (U41; assumed: T12), the `else` after a call in the operand that call's, as a unary expression takes its own postfix forms
        // (T35) (U41; assumed: a reading of the build); whether the call is one a clause applies to is the checker's (U41; assumed: T11)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("s.Get() within 1s within 2s", 1)]
    [InlineData("x = s.Get() else {\n    Gone => 0\n} within 2s", 3)]
    [InlineData("x = s.Get() within", 1)]
    [InlineData("s = spawn Store() within 2s", 1)]
    public void A_clause_where_a_call_takes_none_is_syntax(string program, int line)
    {
        // U41: one clause on a call (assumed: a reading of the build), standing before its postfix `else` (assumed: T12); a `spawn`,
        // whose call is no call of an actor's method through a reference (U4), takes none, as `tokio::spawn` and Elixir's `cast`
        // take no timeout (not checked at source) (assumed: T11)
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Theory]
    [InlineData("actor Store {\n    pub int Get() within 2s => 1\n}", "(actor Store {(function pub int Get() (within (unit 2s)) => (int 1))})")]
    [InlineData("actor Store {\n    pub void Put(int x) within 150ms {\n    }\n}", "(actor Store {(function pub void Put(int x) (within (unit 150ms)) {})})")]
    [InlineData("actor Store {\n    pub int Get() within -1s => 1\n}", "(actor Store {(function pub int Get() (within (- (unit 1s))) => (int 1))})")]
    [InlineData("actor Store {\n    pub int Get() within 2 => 1\n}", "(actor Store {(function pub int Get() (within (int 2)) => (int 1))})")]
    [InlineData("int F() within 2s => 1", "(function int F() (within (unit 2s)) => (int 1))")]
    [InlineData("int within() => 1", "(function int within() => (int 1))")]
    public void A_within_after_the_parameters_of_a_declaration_is_its_clause(string program, string tree)
    {
        // U39, U41: `pub T M(...) within d` bounds every call of the method, its operand a literal alone (U41; assumed: T13), a number
        // literal of any type, with its sign where it has one, as a knob of a policy takes one (U26), the checker reading its type (U40)
        // (U41; assumed: a reading of the build, apart from T11 and T13); whether the declaration is one a clause applies to is the
        // checker's (U41; assumed: T11)
        Assert.Equal(tree, Tree(program));
    }

    [Theory]
    [InlineData("actor Store {\n    pub int Get() within d => 1\n}", 2)]
    [InlineData("actor Store {\n    pub int Get() within 2s * 2 => 1\n}", 2)]
    [InlineData("actor Store {\n    pub int Get() within (2s) => 1\n}", 2)]
    [InlineData("actor Store {\n    pub int Get() within Bound() => 1\n}", 2)]
    public void The_clause_of_a_declaration_takes_a_number_literal_alone(string program, int line)
    {
        // U41: anything but a literal after the declaration's `within` is `syntax`, as after a knob of a policy (U26) (assumed: T13,
        // the literal alone); the literal a number literal, with its sign where it has one (U41; assumed: a reading of the build)
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Fact]
    public void The_block_of_a_within_on_the_next_line_is_braces_required()
    {
        // U40, C1: the block opens on the line where the bound ends, as an `if`'s does, and still parses
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("within d\n{\n    f()\n}"));
    }

    [Fact]
    public void An_actor_without_its_body_is_braces_required()
    {
        // U1: an actor has a body, as an interface has one
        Assert.Equal([(ErrorIds.BracesRequired, 1)], Errors("actor Counter(int Start)"));
    }
}
