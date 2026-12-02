using Kurz.Compiler.Build;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Keywords that transform code (chapter 21, record section 9): a declaration's pattern and template, each use filled in its place and
/// checked as code written by hand (J4), an expression slot evaluated once at the use (J5), a block whose <c>return</c> leaves the
/// function around the use and whose jumps a template's loop or lambda would take refused (J6), the names of a template kept apart from
/// the use's, but the name a use gives (J7), the depth of keywords inside templates (J8), the words no keyword can be (J9), and the grant
/// (J10). Each program is built with the grant <c>keywords</c> a case's header line gives, but where a test is about the grant.
/// </summary>
public sealed class KeywordTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly string[] Granted = ["keywords"];

    private Compilation Compile(string program, string[]? grants = null) =>
        Builder.Compile(SourceText.FromString("program.kz", program), grants ?? Granted, toolchain.Runtime, testBuild: true);

    private IReadOnlyList<string> Printed(string program, string name)
    {
        var compilation = Compile(program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, name), "0", "1");
        Assert.True(run.Code == 0, $"exit code {run.Code}, error: {run.Error}");
        return run.Output;
    }

    /// <summary>The one error of a program, its id and its line, as a case pins it (E1).</summary>
    private (string Id, int Line) Error(string program, string[]? grants = null)
    {
        var diagnostics = Compile(program, grants).Diagnostics;
        var error = Assert.Single(diagnostics.Items, d => d.IsError || d.IsNotSupported);
        return (error.IsNotSupported ? "not supported" : error.Id, error.Line);
    }

    private const string Repeat = """
        keyword repeat <int times> <block body> {
            mut i = 0
            while i < times {
                body
                i = i + 1
            }
        }

        """;

    [Fact]
    public void A_use_runs_its_template_with_the_use_s_block_in_the_place_of_the_slot()
    {
        // J4: the template filled at the use, its block slot standing where the template names it, twice as a copy
        Assert.Equal(["2"], Printed("keyword twice <block body> {\n    body\n    body\n}\n\nmut n = 0\ntwice {\n    n = n + 1\n}\nprint(n)\n", "keyword-twice"));
        Assert.Equal(["0", "1", "2"], Printed(Repeat + "mut k = 0\nrepeat 3 {\n    print(k)\n    k = k + 1\n}\n", "keyword-repeat"));
    }

    [Fact]
    public void An_expression_slot_is_evaluated_once_where_the_keyword_stands()
    {
        // J5: the slot is bound once, in front, as an argument is, however often the template reads it (record section 9, Q2)
        var program = Repeat + "int Count() {\n    print(\"counted\")\n    return 3\n}\n\nmut total = 0\nrepeat Count() {\n    total = total + 1\n}\nprint(total)\n";
        Assert.Equal(["counted", "3"], Printed(program, "keyword-once"));
    }

    [Fact]
    public void The_names_a_template_declares_are_its_own_and_the_use_s_names_are_the_use_s()
    {
        // J7: the template's `i` is renamed at the use, so the use's own `i` is the variable its block changes; a hole of a string in
        // the template and a member of the same name are read as the template wrote them
        var program = Repeat + "mut i = 100\nrepeat 2 {\n    i = i + 1\n}\nprint(i)\n";
        Assert.Equal(["102"], Printed(program, "keyword-hygiene"));
        var holes = "data P(int size)\n\nkeyword show <P p> {\n    size = p.size + 1\n    q = p with { size = size }\n    print(\"size {size} {q.size}\")\n}\n\nsize = 7\nshow P(1)\nprint(size)\n";
        Assert.Equal(["size 2 2", "7"], Printed(holes, "keyword-holes"));
    }

    [Fact]
    public void A_name_slot_names_the_template_s_variable_for_the_use_s_block()
    {
        // J7: `as n` names the template's variable (record section 9, Q6); where the optional part is not written, the name is the template's own
        const string Each = "keyword each <int count> [as <name index>] <block body> {\n    mut index = 0\n    while index < count {\n        body\n        index = index + 1\n    }\n}\n\n";
        Assert.Equal(["0", "1", "x", "x"], Printed(Each + "each 2 as n {\n    print(n)\n}\neach 2 {\n    print(\"x\")\n}\n", "keyword-name"));
    }

    /// <summary>J2: a keyword whose template holds a group of its optional part <c>else</c>, on lines 1 to 8, the program's own lines from 10.</summary>
    private const string Unless = """
        keyword unless <bool ok> <block body> [else <block other>] {
            if !ok {
                body
            } [else {
                print("else")
                other
            }]
        }

        """;

    [Fact]
    public void A_group_of_the_template_is_filled_only_at_a_use_that_wrote_its_part()
    {
        // J2: the group's code, its first word `else` among it, stands where the use wrote `else` and nothing of it where the use did not,
        // so the third use prints no "else", as an empty block in the group's place would (record section 9, the owner, 2026-11-29, issue
        // 667, comment 7253278614, Q31 (a))
        var program = Unless + "unless 1 > 2 {\n    print(\"a\")\n} else {\n    print(\"b\")\n}\n\nunless 2 > 1 {\n    print(\"c\")\n} else {\n    print(\"d\")\n}\n\n"
            + "unless 2 > 1 {\n    print(\"e\")\n}\n\nprint(\"end\")\n";
        Assert.Equal(["a", "else", "d", "end"], Printed(program, "keyword-group"));

        // a group whose first word is a name, a function of the file the group's code calls, its code over two statements
        var named = "void note(string s) {\n    print(\"note {s}\")\n}\n\nkeyword act <block body> [note <block extra>] {\n    body\n    [note(\"written\")\n    extra]\n}\n\n"
            + "act {\n    print(1)\n} note {\n    print(2)\n}\n\nact {\n    print(3)\n}\n";
        Assert.Equal(["1", "note written", "2", "3"], Printed(named, "keyword-group-name"));
    }

    [Fact]
    public void A_slot_of_an_optional_part_keeps_its_reading_outside_a_group()
    {
        // J2, J7: outside a group the part's block slot is the use's block, a copy where the group holds it too, and an empty block where
        // the use left the part out
        var program = "keyword unless <bool ok> <block body> [else <block other>] {\n    if !ok {\n        body\n    } [else {\n        other\n    }]\n\n    other\n}\n\n"
            + "unless 1 > 2 {\n    print(\"a\")\n} else {\n    print(\"b\")\n}\n\nunless 2 > 1 {\n    print(\"c\")\n} else {\n    print(\"d\")\n}\n\n"
            + "unless 2 > 1 {\n    print(\"e\")\n}\n\nprint(\"end\")\n";
        Assert.Equal(["a", "b", "d", "d", "end"], Printed(program, "keyword-group-slot"));
    }

    [Fact]
    public void A_bracket_of_the_template_that_starts_no_group_is_a_list_or_an_index()
    {
        // J2, the control of the group: a `[` whose first word starts no optional part, a slot's name, a literal or `true`, is a list, and a
        // `[` after an expression its index, in a template whose pattern has the optional part `else` (assumed: the product pass's default,
        // comment 7258061080, Q7)
        var program = "keyword sum <int n> <block body> [else <block other>] {\n    xs = [n, 2]\n    ys = [1, 2, 3]\n    bs = [true, n > 3]\n"
            + "    print(xs[0] + ys[2])\n    print(bs.Count)\n    body\n    other\n}\n\nsum 4 {\n    print(\"b\")\n} else {\n    print(\"c\")\n}\n";
        Assert.Equal(["7", "2", "b", "c"], Printed(program, "keyword-group-list"));
    }

    [Theory]
    [InlineData("keyword unless <bool ok> <block body> {\n    if !ok {\n        body\n    } [else {\n        print(1)\n    }]\n}\n", "syntax", 4, "names no optional part")]
    [InlineData("keyword each <int count> [as <name i>] <block body> {\n    print(i)\n    if count > 0 {\n        body\n    } [else {\n    }]\n}\n", "syntax", 5, "names no optional part")]
    [InlineData("keyword pick <bool ok> <block body> [else <block a>] [else <block b>] {\n    if ok {\n        body\n    } [else {\n        a\n        b\n    }]\n}\n", "syntax", 4, "names no one optional part")]
    [InlineData("keyword unless <bool ok> <block body> [else <block other>] {\n    if !ok {\n        body\n    } [else {\n        other\n    }\n}\n", "syntax", 4, "is closed by no `]`")]
    [InlineData("keyword unless <bool ok> <block body> [else <block other>] {\n    if !ok {\n        body\n    } [else {\n        other\n        x = = 2\n    }]\n}\n", "syntax", 6, "")]
    [InlineData("keyword unless <bool ok> <block body> [else <block other>] [then <block more>] {\n    if !ok {\n        body\n    } [else {\n        other\n        [then {\n            more\n        }]\n    }]\n}\n", "not supported", 6, "a group inside a group")]
    public void A_group_names_one_optional_part_of_its_pattern(string program, string id, int line, string text)
    {
        // J2: a group that names no optional part of the pattern, `[else` where no part starts with `else`, is `syntax` at its line, and a
        // group inside a group is `not supported`, as an optional part inside another (assumed: the product pass's default, comment
        // 7258061080, item 5); a word that two parts start with names no one part, and a group that no `]` closes is `syntax` too, and the
        // template is read at its declaration with every group's code in it, so that an error of that code is the declaration's, with no
        // use (assumed: the build's readings). The text tells the group's errors from the `syntax` a list that starts with `else` gets
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((id, line), (error.IsNotSupported ? "not supported" : error.Id, error.Line));
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_return_in_a_use_s_block_leaves_the_function_around_the_use()
    {
        // J6: `return` acts on the function around the use, as in C#'s `lock` (record section 9, Q3)
        var program = "keyword unless <bool ok> <block body> {\n    if !ok {\n        body\n    }\n}\n\nint Positive(int x) {\n    unless x > 0 {\n        return -1\n    }\n\n    return x\n}\n\nprint(Positive(5))\nprint(Positive(-2))\n";
        Assert.Equal(["5", "-1"], Printed(program, "keyword-return"));
    }

    [Fact]
    public void A_use_may_stand_before_its_declaration_and_inside_another_keyword_s_template()
    {
        // J1, J8: the declarations are read before the statements; a template's use of a keyword is filled in its turn (record section 9, Q7)
        var program = "twice {\n    print(\"a\")\n}\n\nkeyword twice <block body> {\n    once {\n        body\n    }\n\n    body\n}\n\nkeyword once <block body> {\n    body\n}\n";
        Assert.Equal(["a", "a"], Printed(program, "keyword-nested"));
    }

    [Theory]
    [InlineData("for x in [1, 2] {\n    print(x)\n    repeat 2 {\n        break\n    }\n}\n", 11)]
    [InlineData("for x in [1, 2] {\n    print(x)\n    repeat 2 {\n        continue\n    }\n}\n", 11)]
    public void A_jump_out_of_a_block_its_template_puts_in_a_loop_is_not_supported(string use, int line)
    {
        // J6: the `break` ends the loop around the use (Q3), and this build's expansion would make it act on the template's loop: not
        // supported at the jump (record section 9, the owner, 2026-11-28, issue 667, comment 7240123573, Q21 (b))
        Assert.Equal(("not supported", line), Error(Repeat + use));
    }

    [Fact]
    public void A_jump_inside_a_loop_of_the_use_s_own_block_is_the_block_s()
    {
        Assert.Equal(["1"], Printed(Repeat + "repeat 1 {\n    for x in [1, 2] {\n        print(x)\n        break\n    }\n}\n", "keyword-own-loop"));
    }

    [Theory]
    [InlineData("int F() {\n    apart {\n        return 1\n    }\n\n    return 0\n}\n\nprint(F())\n", 13)]
    [InlineData("for x in [1] {\n    apart {\n        break\n    }\n}\n", 13)]
    public void No_jump_leaves_a_block_its_template_runs_apart(string use, int line)
    {
        // J6: a `<detached block>` runs inside the template's lambda, so a jump out of it is a compile error (record section 9, Q3, Q10 (a))
        var program = "void Run(() => void f) {\n    f()\n}\n\nkeyword apart <detached block job> {\n    Run(() => {\n        job\n    })\n}\n\n" + use;
        Assert.Equal(("keyword-jump", line), Error(program));
    }

    [Fact]
    public void A_plain_block_slot_in_a_lambda_of_its_template_is_refused_at_its_declaration()
    {
        var program = "void Run(() => void f) {\n    f()\n}\n\nkeyword apart <block job> {\n    Run(() => {\n        job\n    })\n}\n";
        Assert.Equal(("keyword-jump", 5), Error(program));
    }

    [Theory]
    [InlineData("repeat {\n}\n", "keyword-no-match", 8)]
    [InlineData("repeat 2\n", "keyword-no-match", 8)]
    [InlineData("repeat 2 {\n} 3\n", "keyword-no-match", 9)]
    [InlineData("repeat \"two\" {\n}\n", "type-mismatch", 8)]
    [InlineData("repeat = 1\n", "reserved-word", 8)]
    [InlineData("x = repeat 2 {\n}\n", "keyword-place", 8)]
    public void A_use_is_held_to_its_pattern_and_its_errors_point_at_the_use(string use, string id, int line)
    {
        // J3, J4: a use that matches no pattern, and a type error inside the expansion, at the use's line (record section 9, rule 4);
        // J9: the word is no name; J11: a use as an expression whose template ends in a loop is `keyword-place` (Q11 (a), Q16 (a))
        Assert.Equal((id, line), Error(Repeat + use));
    }

    private const string Valued = """
        keyword twice <int n> {
            m = n * 2
            m
        }

        keyword greet <string who> {
            s = "hi {who}"
            s
        }

        keyword timed <block body> {
            body
            1
        }

        int Count() {
            print("counted")
            return 5
        }

        int Mark(int n) {
            print("mark {n}")
            return n
        }

        """;

    [Fact]
    public void A_use_as_an_expression_has_the_value_of_its_template_s_last_expression()
    {
        // J11: the value of the expansion's last statement, an expression (record section 9, Q4, Q11 (a)); an expression slot reads the
        // whole expression after the word, as an `if`'s condition is (J3), and a use that ends in a block ends at its brace, so that an
        // operator after it goes on from its value; a `string` the template made is the use's value past the block's end
        var program = Valued + "x = twice 3\nprint(x)\nprint(twice 4 + 1)\nprint(greet \"ann\")\ng = greet \"bob\"\nprint(g)\n"
            + "v = timed {\n    print(\"in\")\n} + 1\nprint(v)\nf = (int a) => twice a\nprint(f(2))\nprint(twice twice 2)\n";
        Assert.Equal(["6", "10", "hi ann", "hi bob", "in", "2", "4", "8"], Printed(program, "keyword-value"));

        // J2, J11: a keyword whose pattern is empty stands as an expression by its word alone (assumed: the build's reading), in a hole, a
        // `for` loop's range, an expression body and a field's initial value as anywhere an expression stands
        var places = Valued + "keyword seven {\n    7\n}\n\nprint(seven + 1)\nx = seven\nprint(\"v {x}\")\nfor i in 0..<twice 1 {\n    print(i)\n}\n\n"
            + "int G(int a) => twice a + 1\n\nprint(G(3))\n\nclass C {\n    pub int v = twice 3\n}\n\nc = C()\nprint(c.v)\n";
        Assert.Equal(["8", "v 7", "0", "1", "8", "6"], Printed(places, "keyword-value-places"));
    }

    [Fact]
    public void A_use_as_an_expression_runs_where_the_expression_around_it_reaches_it()
    {
        // J11, J5: the expansion runs where the use is evaluated, after the operands on its left, where `&&` or `||` reaches it, and at each
        // round of a loop (Q2 of comment 7215318330; issue 667, comment 7248104738, Q1, the owner's answer in comment 7253278614)
        var program = Valued + "print(Mark(1) + twice Count())\nprint(false && (twice Count()) == 10)\nprint(true && (twice Count()) == 10)\n"
            + "print(true || (twice Count()) == 10)\nfor i in [1, 2] {\n    print(twice Mark(i))\n}\n";
        Assert.Equal(["mark 1", "counted", "11", "false", "counted", "true", "true", "mark 1", "2", "mark 2", "4"], Printed(program, "keyword-order"));
    }

    [Fact]
    public void A_return_in_the_block_of_a_use_as_an_expression_leaves_the_function_around_the_use()
    {
        // J6, J11: a jump of the use's block acts where it is written, inside an expression too (record section 9, Q3)
        var program = "keyword orZero <block body> {\n    body\n    0\n}\n\nint F(int a) {\n    r = orZero {\n        if a > 1 {\n            return a\n        }\n    }\n\n    return r\n}\n\nprint(F(5))\nprint(F(0))\n";
        Assert.Equal(["5", "0"], Printed(program, "keyword-value-return"));
    }

    [Theory]
    [InlineData("keyword twin <block body> {\n    body\n    body\n}\n\nx = twin {\n    print(1)\n}\n", "keyword-place", 6)]
    [InlineData("keyword decl <int n> {\n    int y = n\n}\n\nprint(decl 3)\n", "keyword-place", 5)]
    [InlineData("keyword say <string s> {\n    print(s)\n}\n\nx = say \"a\"\n", "syntax", 5)]
    [InlineData("keyword twice <block body> <int n> {\n    body\n}\n\nx = twice {\n} 2\n", "syntax", 1)]
    [InlineData("keyword twice <int n> {\n    m = n * 2\n    m\n}\n\nvoid F(int a = twice 3) {\n    print(a)\n}\n\nF()\n", "default-not-constant", 6)]
    [InlineData("keyword shown <int n> {\n    print(total)\n    n\n}\n\ntotal = 1\nprint(shown 2)\n", "unknown-name", 2)]
    [InlineData("keyword twin <block body> {\n    body\n    body\n}\n\nkeyword bad <int n> {\n    x = twin {\n        print(n)\n    }\n    x\n}\n\nprint(bad 1)\n", "keyword-place", 7)]
    public void A_use_as_an_expression_stands_where_its_template_s_shape_lets_it(string program, string id, int line)
    {
        // J11: a template whose last statement is no expression, a block slot or a declaration, is `keyword-place` at the use (Q11 (a),
        // Q16 (a)); one that ends in a call with no value gives a use with no value, which the place of a value refuses as it refuses such a
        // call, and a place that takes no such expression, a parameter's default, refuses it with its own error, as it refuses a `match`
        // (issue 667, comment 7248104738, Q2 and Q4, the owner's answer in comment 7253278614); a use of a keyword whose declaration has its error, a
        // pattern J2 refuses or a template that names a variable of the file (J7), reports nothing more (E1)
        Assert.Equal((id, line), Error(program));
    }

    [Fact]
    public void A_use_whose_template_ends_in_a_call_with_no_value_is_the_body_of_a_void_function()
    {
        // J11: the use's value is the call's, which a `void` function's body runs for what it does (F4)
        var program = "keyword say <string s> {\n    print(s)\n}\n\nvoid F() => say \"b\"\n\nF()\n";
        Assert.Equal(["b"], Printed(program, "keyword-void"));
    }

    [Fact]
    public void A_use_as_an_expression_inside_a_template_is_filled_at_each_use_of_the_template()
    {
        // J8, J11: a template's use of a keyword as an expression is read where the template is declared, as a use one level deep, and
        // filled at each use of the template (record section 9, Q20 (a); issue 667, comment 7248104738, Q7)
        var program = Valued + "keyword quad <int n> {\n    q = twice n\n    twice q\n}\n\nprint(quad 3)\nprint(quad 1 + 1)\n";
        Assert.Equal(["12", "8"], Printed(program, "keyword-value-nested"));
    }

    [Theory]
    [InlineData("int repeat = 1\n", 8)]
    [InlineData("mut repeat = 1\n", 8)]
    [InlineData("int repeat() => 1\n", 8)]
    [InlineData("data P(int repeat)\n", 8)]
    [InlineData("void F(int repeat) {\n}\n", 8)]
    [InlineData("for repeat in [1, 2] {\n}\n", 8)]
    [InlineData("void Run((int) => int f) {\n}\n\nRun(repeat => 1)\n", 11)]
    [InlineData("void Run((int) => int f) {\n}\n\nRun((repeat) => 1)\n", 11)]
    [InlineData("void Run((int) => int f) {\n}\n\nRun((int repeat) => 1)\n", 11)]
    [InlineData("x = repeat\n", 8)]
    [InlineData("print(repeat)\n", 8)]
    [InlineData("string s = \"a\"\nprint(s.repeat)\n", 9)]
    public void A_keyword_the_file_declares_is_no_name_where_a_word_of_std_is_none(string use, int line)
    {
        // J9: the name of a declaration, a parameter and a lambda's parameter, before `=` (`A_use_is_held_to_its_pattern_and_its_errors_point_at_the_use`) and where an
        // expression stands, as the words of `std/` are no names (record section 9, the owner, 2026-11-28, issue 667, comment 7243136952,
        // Q30 (a)), and a member's name after `.` (the owner, 2026-11-29, issue 39, comment 7253278867, Q1), and the word stands as the
        // name, so the program reports nothing more (E1)
        Assert.Equal(("reserved-word", line), Error(Repeat + use));
    }

    [Theory]
    [InlineData("every 5min {\n    print(1)\n}\n", 1)]
    [InlineData("every interval {\n}\n", 1)]
    [InlineData("every 5min per node {\n}\n", 1)]
    [InlineData("every 30s after done {\n}\n", 1)]
    [InlineData("x = every 30s {\n}\n", 1)]
    [InlineData("print(1)\n\nevery 5 {\n    print(2)\n}\n", 3)]
    public void A_use_of_every_is_not_supported_at_the_use(string program, int line)
    {
        // J14: this build's `std/` declares no keyword `every`, so that a use of it is `not supported` at the use, and no `reserved-word`
        // (record section 9, the owner, 2026-11-28, issue 667, comment 7243136952, Q29 (a)); the use is passed over with its block, so
        // the program reports nothing more (E1); `every` with no number or name after it stays no name
        // (`ParserTests.The_word_of_a_keyword_of_std_is_no_name`)
        Assert.Equal(("not supported", line), Error(program));
    }

    /// <summary>A function whose first two calls throw, the line the program after it starts at, 9.</summary>
    private const string Flaky = "int Work(int w) {\n    print(\"work {w}\")\n    if w < 3 {\n        throw \"fail {w}\"\n    }\n\n    return w * 10\n}\n\n";

    [Fact]
    public void A_use_of_retry_runs_its_body_in_an_attempt_at_most_its_count_of_times()
    {
        // J14: `std/`'s `retry`, which every file uses with no grant: the body runs until a run gives no `Crashed`, at most `times` times,
        // `as` naming the run's number from 1, `as attempt` among the names (Q6, Q23 (a)), and `else` gives the value where the last run
        // crashed too (record section 9, the owner, 2026-11-29, issue 667, comment 7247937713, rules 1 to 5); a body of no value stands
        // as a statement
        var program = Flaky + "x = retry 3 as k {\n    Work(k)\n} else {\n    0\n}\nprint(x)\ny = retry 2 as k {\n    Work(k)\n} else {\n    -1\n}\nprint(y)\n"
            + "retry 2 as attempt {\n    print(\"try {attempt}\")\n} else {\n    print(\"no\")\n}\n";
        Assert.Equal(["work 1", "work 2", "work 3", "30", "work 1", "work 2", "-1", "try 1"], Printed(program, "keyword-retry"));
    }

    [Fact]
    public void A_use_of_retry_with_no_else_gives_the_last_run_s_crash_as_an_attempt_does()
    {
        // J14: with no `else`, the value is the last run's union, whose `Crashed` a written union keeps and which goes on to the function's
        // caller where none is written, as an `attempt`'s does (rule 6 of comment 7247937713); at the top level it has no caller (O9)
        var kept = Flaky + "int | Crashed<string | RuntimeError> r = retry 2 {\n    Work(1)\n}\nmatch r {\n    int v => print(v)\n    Crashed<string | RuntimeError> c => print(\"crashed\")\n}\n";
        Assert.Equal(["work 1", "work 1", "crashed"], Printed(kept, "keyword-retry-crash"));
        Assert.Equal(("unlisted-case", 10), Error(Flaky + "x = retry 2 {\n    Work(1)\n}\nprint(x)\n"));
    }

    [Theory]
    [InlineData("retry 0 {\n    print(1)\n} else {\n    print(2)\n}\n", 2)]
    [InlineData("n = -1\nretry n {\n    print(1)\n} else {\n    print(2)\n}\n", 3)]
    public void A_count_of_retry_under_1_is_retry_count_at_the_use(string program, int line)
    {
        // J14: a count under 1, a literal among them, is `retry-count` at the use's file and line, before the body runs (rule 7 of comment
        // 7247937713; assumed: R1 of comment 7342498754, the error line with no text after it)
        var compilation = Compile("print(\"before\")\n" + program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, $"keyword-retry-count-{line}"), "0", "1");
        Assert.Equal(1, run.Code);
        Assert.Equal(["before"], run.Output);
        Assert.StartsWith($"error: retry-count at program.kz:{line}\n", run.Error.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x = retry 2 {\n    c.Add(1)\n} else {\n    0\n}\nprint(x)\n")]
    [InlineData("retry 2 {\n    send c.Note(1)\n} else {\n    print(0)\n}\n")]
    [InlineData("x = retry 2 {\n    Bump(c)\n} else {\n    0\n}\nprint(x)\n")]
    [InlineData("x = retry 2 {\n    Twice(c)\n} else {\n    0\n}\nprint(x)\n")]
    public void A_message_to_an_actor_in_the_body_of_retry_is_not_supported(string use)
    {
        // J14: a call that waits or a `send` in the body, of its own or of a function it calls at any depth, is `not supported` at the
        // body's call, line 20 (record section 9, the owner, 2026-11-29, issue 667, comment 7247937713, "No actor messages in body")
        const string actor = "actor Counter {\n    mut int count = 0\n\n    pub int Add(int n) {\n        count = count + n\n        return count\n    }\n\n    pub void Note(int n) {\n        count = count + n\n    }\n}\n\n";
        const string functions = "int Bump(Counter other) => other.Add(1)\nint Twice(Counter other) => Bump(other) + 1\nint Plain(int n) => n + 1\n\nc = spawn Counter()\n";
        Assert.Equal(("not supported", 20), Error(actor + functions + use));

        // the positive control: a body that calls a function that sends nothing, the actor's call outside it
        Assert.DoesNotContain(Compile(actor + functions + "x = retry 2 {\n    Plain(1)\n} else {\n    0\n}\nprint(x + c.Add(1))\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
    }

    [Fact]
    public void An_error_of_the_body_of_retry_is_reported_once_and_a_jump_out_of_it_is_keyword_jump()
    {
        // J4, J14: the template runs the body in two `attempt`s, and its error is one error at its line (E1); the body is a detached
        // block, whose `return` is `keyword-jump` (J6; Q24 (a) of comment 7240123573)
        Assert.Equal(("unknown-name", 2), Error("retry 2 {\n    print(nope)\n} else {\n    print(0)\n}\n"));
        Assert.Equal(("keyword-jump", 3), Error("int F() {\n    x = retry 2 {\n        return 5\n    } else {\n        6\n    }\n\n    return x\n}\n\nprint(F())\n"));
    }

    [Theory]
    [InlineData("retry(3)", 1)]
    [InlineData("while retry {\n    f()\n}", 1)]
    [InlineData("retry 3\n", 1)]
    public void A_use_of_retry_without_its_block_matches_no_pattern(string program, int line)
    {
        // J9, J14: where `std/` declares `retry`, the word where a use starts starts one, and a use that lacks its block is
        // `keyword-no-match`, as a use of a file's keyword is (assumed: R3 of comment 7342498754)
        Assert.Equal(("keyword-no-match", line), Error(program));
    }

    [Theory]
    [InlineData("string s = \"a\"\nprint(s.retry)\n", 2)]
    [InlineData("string? s = null\nprint(s?.every)\n", 2)]
    [InlineData("data P(int n)\n\np = P(1)\nq = p with { retry = 2 }\n", 4)]
    [InlineData("class K(int Id) equal by retry\n", 1)]
    public void A_word_of_std_is_no_member_s_name_nor_a_field_s_after_with_or_equal_by(string program, int line)
    {
        // J9: after `.` or `?.`, and after `with` or `equal by`, a word of `std/` is `reserved-word` at its line, as where a name is
        // declared (record section 9, the owner, 2026-11-29, issue 39, comment 7253278867, Q1 of comment 7249113869, "Stays reserved-word")
        Assert.Equal(("reserved-word", line), Error(program));
    }

    [Theory]
    [InlineData("keyword if <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    [InlineData("keyword within <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    [InlineData("keyword parallel <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    [InlineData("keyword twice <block body> {\n    body\n}\n\nkeyword twice <block body> {\n    body\n}\n", "keyword-redefined", 5)]
    [InlineData("keyword twice <block body> <int n> {\n    body\n}\n", "syntax", 1)]
    [InlineData("keyword twice <block body> {\n    f(body)\n}\n", "syntax", 1)]
    [InlineData("keyword twice <int a> <int b> {\n    print(a + b)\n}\n", "syntax", 1)]
    [InlineData("keyword twice <int a> <int b> {\n    print(a + b)\n}\n\ntwice 1 2\n", "syntax", 1)]
    [InlineData("keyword every <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    [InlineData("keyword wrap <block body> {\n    void G() {\n        body\n    }\n\n    G()\n}\n", "keyword-jump", 1)]
    [InlineData("keyword guard <block body> {\n    attempt {\n        body\n    }\n}\n", "keyword-jump", 1)]
    [InlineData("keyword twice [<block body>] {\n    body\n}\n", "syntax", 1)]
    [InlineData("keyword twice <block body> {\n    twice {\n        body\n    }\n}\n", "keyword-depth", 2)]
    [InlineData("int F() {\n    keyword twice <block body> {\n        body\n    }\n\n    return 1\n}\n", "syntax", 2)]
    [InlineData("keyword codes <int... xs> {\n    print(1)\n}\n", "not supported", 1)]
    [InlineData("keyword twice [then [also <block b>]] {\n    b\n}\n", "not supported", 1)]
    [InlineData("keyword twice [times <int n>] {\n    print(n)\n}\n", "not supported", 1)]
    [InlineData("keyword twice <int n> <block body> {\n    n = 2\n    print(n)\n    body\n}\n\ntwice 1 {\n}\n", "assign-immutable", 7)]
    public void A_declaration_is_held_to_its_rules(string program, string id, int line)
    {
        // J9: no core word, no word of a form or of a keyword of `std/` (Q25 (a)), no keyword twice; J2: every slot named in the template,
        // a block slot alone on its line, an end for each expression slot, an optional part that starts with a word, and a use of a
        // keyword whose pattern was not read passed over (E1); J6: a plain block slot in an `attempt` of the template (Q24 (a)), and in a
        // function, as in a lambda (assumed in record section 9: the build's reading of Q3); J8: a keyword in its own template; J1: the top level; J2: a repeated part, an optional part inside another
        // and an expression slot in an optional part are not supported by this build; J5: an expression slot's variable is declared
        // without `mut`, so the template cannot assign it (V7), at the use's line
        Assert.Equal((id, line), Error(program));
    }

    [Fact]
    public void An_error_inside_an_expansion_names_the_template_s_name_as_the_template_wrote_it()
    {
        // J7, record section 9, rule 4: the error points at what the developer wrote, `n`, and not at the name the expansion took for it
        const string program = "keyword twice <int n> <block body> {\n    n = 2\n    print(n)\n    body\n}\n\ntwice 1 {\n}\n";
        var diagnostics = Compile(program).Diagnostics;
        var error = Assert.Single(diagnostics.Items, d => d.IsError);
        Assert.Equal((ErrorIds.AssignImmutable, 7), (error.Id, error.Line));
        Assert.Contains("`n` was declared without `mut`", error.Message, StringComparison.Ordinal);
        Assert.Contains("n_1", diagnostics.Taken); // the fresh name of the slot's variable, the first the file's expansions take
        Assert.DoesNotContain("n_1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_use_after_a_move_inside_an_expansion_is_one_error()
    {
        // E1 with J7: the error names the template's `cart`, so the bag gives a copy of it, and the checker still finds the diagnostic it
        // added among the bag's to keep the first of the two reads alone (`DiagnosticBag.Holds`)
        const string program = "class Cart(mut int Items)\n\nactor Shop {\n    pub void Add(Cart c) {\n        print(c.Items)\n    }\n}\n\n"
            + "keyword shop {\n    cart = Cart(1)\n    s = spawn Shop()\n    s.Add(move cart)\n    print(cart.Items)\n    print(cart.Items)\n}\n\nshop\n";
        Assert.Equal(("used-after-move", 17), Error(program));
    }

    [Theory]
    [InlineData("keyword show {\n    print(x)\n}\n\nfor x in [1, 2] {\n    show\n}\n", 6)]
    [InlineData("keyword show {\n    print(n)\n}\n\nvoid F(int n) {\n    show\n}\n\nF(1)\n", 6)]
    [InlineData("x = 1\nprint(x)\n\nkeyword show {\n    print(x)\n}\n\nshow\n", 5)]
    [InlineData("x = 1\nprint(x)\n\nkeyword show {\n    print(x)\n}\n\nvoid F() {\n    show\n}\n\nF()\n", 5)]
    public void A_template_reads_no_variable_of_the_file_or_around_its_use(string program, int line)
    {
        // J7: a name the template reads and does not declare is a function or a type of the file (record section 9, the owner, 2026-11-28,
        // issue 667, comment 7240123573, Q26 (a)): a variable around the use that it names is no capture but `unknown-name` at the use,
        // and a variable of the file is `unknown-name` at the declaration, at the line where the template writes it, each use of that
        // keyword reporting nothing more (E1)
        Assert.Equal(("unknown-name", line), Error(program));
    }

    [Fact]
    public void A_template_reads_a_function_of_the_file()
    {
        // J7: the control: a function's name is the one name a template reads that it does not declare, and no variable takes it (V9)
        Assert.Equal(["2"], Printed("int Two() => 2\n\nkeyword show {\n    print(Two())\n}\n\nshow\n", "keyword-function"));
    }

    [Fact]
    public void A_declaration_needs_the_grant_keywords()
    {
        // J10: the grant of a case's header line, as `raw`'s (record section 9, the owner, 2026-10-30, "Definer, `allow keywords`")
        Assert.Equal(("keyword-grant", 1), Error("keyword twice <block body> {\n    body\n}\n", []));
    }

    /// <summary>J8: a chain of <paramref name="count"/> keywords <c>k0</c> to <c>k(count - 1)</c>, each template using the one after it, the last printing 1.</summary>
    private static string Chain(int count) =>
        string.Concat(Enumerable.Range(0, count).Select(i => i < count - 1 ? $"keyword k{i} {{\n    k{i + 1}\n}}\n\n" : $"keyword k{i} {{\n    print(1)\n}}\n\n"));

    [Fact]
    public void A_chain_of_templates_past_64_levels_is_an_error_at_its_declaration_and_one_of_64_builds()
    {
        // J8: each template is read once at its declaration, as a use one level deep (record section 9, Q7, and the owner, 2026-11-28,
        // issue 667, comment 7240123573, Q20 (a)): a chain of 65 with no use is `keyword-depth` at the use in the first template, `k1`
        // at line 2, and a chain of 64 builds, its use `k0` filled 64 levels deep, so that both sides of the limit hold
        var chain65 = Chain(65);
        Assert.Equal(("keyword-depth", 2), Error(chain65));
        var chain64 = Chain(64) + "k0\n";
        Assert.Equal(["1"], Printed(chain64, "keyword-chain-64"));
    }

    /// <summary>J12: a keyword whose uses add a route to <c>routes</c>, on lines 1 to 5, the program's own lines from 6.</summary>
    private const string Routes = """
        data Route(string Path, (int) => int Handler)

        keyword route <string path> to <(int) => int handler> into routes {
            Route(path, handler)
        }

        """;

    [Fact]
    public void The_uses_of_a_keyword_with_into_fill_its_list_in_their_order()
    {
        // J12: each use at the top level adds its template's value, the list declared with its type and no value takes them in the order
        // of the uses, one before the declaration among them, and an entry holds a lambda that captures nothing (record section 9, Q14 (a),
        // Q33 (a), Q40, Q41)
        var program = Routes + "route \"/double\" to x => x * 2\n\nList<Route> routes\n\nroute \"/square\" to x => x * x\nroute \"/neg\" to x => -x\n\n"
            + "for r in routes {\n    h = r.Handler\n    print(\"{r.Path} {h(3)}\")\n}\n\nprint(routes.Count)\n";
        Assert.Equal(["/double 6", "/square 9", "/neg -3", "3"], Printed(program, "keyword-into"));
    }

    [Fact]
    public void Two_keywords_fill_one_list_and_a_list_no_use_fills_is_empty()
    {
        // J12: two keywords into one list, each entry held to its type, in the order of the uses (record section 9, Q37 (a)); a list whose
        // keyword nothing uses holds no entry
        var program = "data Step(string Name, int Cost)\n\nkeyword cheap <string name> into steps {\n    Step(name, 1)\n}\n\n"
            + "keyword dear <string name> into steps {\n    Step(name, 10)\n}\n\nkeyword none into nothing {\n    0\n}\n\n"
            + "List<Step> steps\nList<int> nothing\n\ncheap \"a\"\ndear \"b\"\ncheap \"c\"\n\nfor s in steps {\n    print(\"{s.Name} {s.Cost}\")\n}\n\nprint(nothing.Count)\n";
        Assert.Equal(["a 1", "b 10", "c 1", "0"], Printed(program, "keyword-into-two"));
    }

    [Theory]
    [InlineData("List<Route> routes\n\nvoid Add() {\n    route \"/f\" to x => x\n}\n", "keyword-entry", 9)]
    [InlineData("List<Route> routes\n\nif true {\n    route \"/f\" to x => x\n}\n", "keyword-entry", 9)]
    [InlineData("List<Route> routes\n\ny = route \"/e\" to x => x\n", "keyword-entry", 8)]
    [InlineData("List<Route> routes\n\nkeyword twice <string p> {\n    route p to x => x\n}\n", "keyword-entry", 9)]
    [InlineData("mut List<Route> routes\n", "keyword-entry", 6)]
    [InlineData("Route routes\n", "keyword-entry", 6)]
    [InlineData("route \"/a\" to x => x\n", "keyword-entry", 3)]
    [InlineData("routes = [Route(\"/a\", x => x)]\n", "keyword-entry", 3)]
    [InlineData("n = 2\n\nList<Route> routes\n\nroute \"/n\" to x => x * n\n\nprint(routes.Count)\n", "keyword-entry-value", 10)]
    [InlineData("List<Route> routes\n\nroute 1 to x => x\n\nprint(routes.Count)\n", "type-mismatch", 8)]
    [InlineData("List<Route> routes\n\nroutes.Add(Route(\"/a\", x => x))\n", "mut-required", 8)]
    public void A_use_of_a_keyword_with_into_and_its_list_are_held_to_their_rules(string rest, string id, int line)
    {
        // J12: a use away from the top level of the file, in a function, a block or another keyword's template, and a use as an expression,
        // is `keyword-entry` (record section 9, Q13 (a), Q35 (a), Q36 (a)), and so is a list declared with `mut`, of another type, with a
        // value or not at all (Q39 (a), Q40; assumed: the build's reading, its id that of the list J12 names); an entry that needs code at
        // run time, a lambda that captures a variable, is `keyword-entry-value` at its use (Q34 (a), Q41); an entry is held to
        // the list's type at its use (Q37 (a)), and the list is read-only, as a variable without `mut` is (Q39 (a))
        Assert.Equal((id, line), Error(Routes + rest));
    }

    [Fact]
    public void A_type_and_no_value_declare_nothing_where_no_into_names_the_name()
    {
        // J12: a written type and no value is the form of a list keywords fill alone, and where no `into` names the name it is refused, as
        // a written type with no value is everywhere else, at its line (record section 9, Q40: "a form a list that an `into` names takes
        // alone"); the control is the same declaration that an `into` names, which builds. The line reads as on the base, a `syntax` error
        // of the declaration, with the name it does not declare an unknown name there
        var errors = Compile("List<int> xs\n\nprint(1)\n").Diagnostics.Items.Where(d => d.IsError).ToList();
        Assert.Contains(errors, e => e.Id == "syntax");
        Assert.All(errors, e => Assert.Equal(1, e.Line));
        Assert.Equal(["0"], Printed("keyword one into xs {\n    1\n}\n\nList<int> xs\n\nprint(xs.Count)\n", "keyword-into-none"));
    }

    [Theory]
    [InlineData("keyword step <string n> into steps {\n    s = n\n}\n\nList<string> steps\n\nstep \"a\"\n", "keyword-place", 1)]
    [InlineData("keyword say <string n> into steps {\n    print(n)\n}\n\nList<string> steps\n\nsay \"a\"\nsay \"b\"\n\nprint(steps.Count)\n", "keyword-place", 1)]
    [InlineData("keyword twice <int n> into nums {\n    m = n * 2\n    m\n}\n\nList<int> nums\n\ntwice 3\n\nprint(nums.Count)\n", "keyword-entry-value", 8)]
    [InlineData("int Square(int k) => k * k\n\nkeyword num <int n> into nums {\n    Square(n)\n}\n\nList<int> nums\n\nnum 3\n\nprint(nums.Count)\n", "keyword-entry-value", 9)]
    public void A_template_with_into_ends_in_a_value_the_build_computes(string program, string id, int line)
    {
        // J12: a template with `into` that ends in a declaration, a loop or a call with no value is `keyword-place` at its declaration,
        // once, with J11's text (record section 9, Q38 (a)); an entry that is a call, or computed from a slot's value at run time, is
        // `keyword-entry-value`, as the build reads no value through a name (assumed: the build's reading of Q34 (a))
        Assert.Equal((id, line), Error(program));
    }
}
