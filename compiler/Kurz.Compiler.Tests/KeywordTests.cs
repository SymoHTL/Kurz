using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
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

    /// <summary>J2: a keyword whose template holds a group of its optional part <c>else</c>, on lines 1 to 8, the program's own lines from 9.</summary>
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
        // so the third use prints no "else", where an empty block in the group's place would print it, which tells the two apart (record
        // section 9, the owner, 2026-11-29, issue 667, comment 7253278614, Q31 (a))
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

        // a slot of one part inside the group of another keeps that reading: the template's own `n` where the use left `as` out, and the
        // use's `i` where it wrote it (record section 9, the owner, 2026-12-02, issue 39, comment 7338240726, Q-G2 (a), "J7's reading")
        var other = "void then(int n) {\n    print(\"then {n}\")\n}\n\nkeyword each <int count> [as <name n>] <block body> [then <block more>] {\n"
            + "    mut n = 0\n    while n < count {\n        body\n        n = n + 1\n    }\n\n    [then(n)\n    more]\n}\n\n"
            + "each 2 {\n    print(\"x\")\n} then {\n    print(\"more\")\n}\n\neach 1 as i {\n    print(i)\n} then {\n    print(\"m\")\n}\n";
        Assert.Equal(["x", "x", "then 2", "more", "0", "then 1", "m"], Printed(other, "keyword-group-other-slot"));
    }

    [Fact]
    public void An_expression_slot_of_an_optional_part_is_evaluated_once_where_the_use_writes_the_part_and_not_where_it_leaves_it_out()
    {
        // J2, J5: the slot `gap` of the part `idle` is evaluated once, where the keyword stands, before the template's code, however often
        // its group reads it, at the use that writes the part, and not at all at the use that leaves it out, whose expansion holds nothing
        // of the group (J5; record section 9, the owner, 2026-12-03, issue 713, comment 7383735208, Q9 (a), and comment 7385487426, Q12, for the
        // use that leaves the part out; for the use that writes it, the build's reading, which J5 marks assumed)
        var program = "void idle(int gap) {\n    print(\"idle {gap}\")\n}\n\nint Gap() {\n    print(\"gap\")\n    return 2\n}\n\n"
            + "keyword hold <int total> [idle <int gap>] <block body> {\n    print(\"total {total}\")\n    [idle(gap)\n    idle(gap + 1)]\n    body\n}\n\n"
            + "hold 5 idle Gap() {\n    print(\"a\")\n}\n\nhold 6 {\n    print(\"b\")\n}\n";
        Assert.Equal(["gap", "total 5", "idle 2", "idle 3", "a", "total 6", "b"], Printed(program, "keyword-optional-slot"));
    }

    /// <summary>J2, J5: a keyword with two optional parts, each with an expression slot, whose template reads the second before the first, on lines 1 to 19, the program's own lines from 20.</summary>
    private const string Span = """
        int Mark(int n) {
            print("mark {n}")
            return n
        }

        void lo(int n) {
            print("lo {n}")
        }

        void hi(int n) {
            print("hi {n}")
        }

        keyword span <int n> [lo <int a>] [hi <int b>] <block body> {
            [hi(b)]
            [lo(a)]
            print("n {n}")
            body
        }

        """;

    [Fact]
    public void Two_optional_parts_with_expression_slots_are_each_bound_where_the_use_writes_them_in_the_use_s_order()
    {
        // J5: the slots a use writes are evaluated in the order of the use, the pattern's, before the template's code, which reads `b`
        // first, and each part a use leaves out binds nothing and fills no group: both parts, the second alone, the first alone, none
        // (record section 9, issue 667, comment 7215318330, Q2, "Once, at the use"; the owner, 2026-12-03, issue 713, comment 7383735208, Q9 (a);
        // assumed: the build's reading)
        var program = Span + "span Mark(1) lo Mark(2) hi Mark(3) {\n    print(\"both\")\n}\n\nspan Mark(4) hi Mark(5) {\n    print(\"hi alone\")\n}\n\n"
            + "span Mark(6) lo Mark(7) {\n    print(\"lo alone\")\n}\n\nspan Mark(8) {\n    print(\"none\")\n}\n";
        Assert.Equal(
            ["mark 1", "mark 2", "mark 3", "hi 3", "lo 2", "n 1", "both", "mark 4", "mark 5", "hi 5", "n 4", "hi alone", "mark 6", "mark 7", "lo 7", "n 6", "lo alone", "mark 8", "n 8", "none"],
            Printed(program, "keyword-optional-slots"));
    }

    [Theory]
    [InlineData("span 1 lo \"two\" {\n}\n", "type-mismatch", 20)]
    [InlineData("span 1 hi 2 lo 3 {\n}\n", "keyword-no-match", 20)]
    [InlineData("span 1 lo {\n}\n", "keyword-no-match", 20)]
    public void A_use_that_writes_an_optional_part_with_an_expression_slot_is_held_to_its_pattern(string use, string id, int line)
    {
        // J4, J5: a value of another type in the slot of a part gets the error its variable gets, at the use's line; J3: the parts are
        // written in the pattern's order, and a part's word is followed by its expression, else the use matches no pattern, at its line
        Assert.Equal((id, line), Error(Span + use));
    }

    /// <summary>J2, J5: a keyword with a type slot whose template declares a list of its type and gives it as its value, on lines 1 to 4, the program's own lines from 5.</summary>
    private const string Twice = """
        keyword twice <type K> <K x> {
            List<K> xs = [x, x]
            xs
        }

        """;

    [Fact]
    public void A_type_slot_takes_at_each_use_the_type_its_expression_slots_give()
    {
        // J2, J5: `K` is the type of the value at each use, `int` at the first and `string` at the second, and so is the item type of each
        // list; a slot whose type holds `K`, `List<K>`, gives it too, and a literal takes the type another slot fixes, as T27 infers a call's
        // type arguments (record section 9, the owner, 2026-12-03, issue 713, comment 7383735208, Q9 (a), and 2026-12-04, comment
        // 7406714338, Q15 of the product pass, comment 7397062869, "Unify, as T27"); a generic call in the template takes `K` as its type
        // argument
        var program = Twice + "ys = twice 3\nprint(ys[0] + 1)\nzs = twice \"a\"\nprint(\"{zs[1]}!\")\n\n"
            + "T Same<T>(T a) => a\n\nkeyword count <type K> <List<K> keys> and <K one> {\n    List<K> more = [Same(one)]\n    print(keys.Count + more.Count)\n}\n\n"
            + "byte small = 1\ncount [small] and 1\ncount [\"a\", \"b\"] and \"c\"\n";
        Assert.Equal(["4", "a!", "2", "3"], Printed(program, "keyword-type-slot"));
    }

    [Fact]
    public void The_name_of_a_type_slot_is_the_template_s_and_hides_no_type_of_the_use_s_block()
    {
        // J7: the template's `K` takes a fresh name at the use, `int` there, while the block the use writes reads the file's data type `K`,
        // as a type and as a constructor; and `type` is a name outside a slot (record section 9, the owner, 2026-12-04, issue 713, comment
        // 7406714338, Q13, "Only as a slot's first word", and Q18, "The template's own, hiding nothing")
        var program = "data K(int n)\n\nkeyword keep <type K> <K x> <block body> {\n    List<K> xs = [x]\n    body\n    print(xs.Count)\n}\n\n"
            + "type = 5\nkeep type {\n    K k = K(7)\n    print(k.n)\n}\nK after = K(8)\nprint(after.n)\n";
        Assert.Equal(["7", "1", "8"], Printed(program, "keyword-type-slot-names"));
    }

    [Fact]
    public void A_type_slot_an_expression_slot_s_type_names_is_named_though_the_template_writes_it_nowhere()
    {
        // J2: the type of `<K x>` names `K`, so the template need not write `K` (record section 9, the owner, 2026-12-04, issue 713,
        // comment 7406714338, Q24, "Counts as named", against the rule that the template writes `K`)
        var program = "keyword show <type K> <K x> {\n    xs = [x]\n    print(xs.Count)\n}\n\nshow 1\nshow \"a\"\n";
        Assert.Equal(["1", "1"], Printed(program, "keyword-type-slot-named"));
    }

    [Fact]
    public void A_type_slot_named_like_a_built_in_type_is_reserved_word_at_the_slot()
    {
        // J7: a built-in type's name is a core word, which no slot takes as its name, `<type int>` among them, `reserved-word` at the
        // pattern's line, as L12 refuses a core word as any name (assumed: the build's reading, which no answer names), and the one error of
        // the declaration: the slot is read as a type slot after its refusal, so that no `syntax` of two expression slots follows
        var program = "keyword show <type int> <int x> {\n    List<int> xs = [x, x]\n    print(xs.Count)\n}\n";
        var errors = Compile(program).Diagnostics.Items.Where(d => d.IsError).Select(d => (d.Id, d.Line)).ToList();
        Assert.Equal([("reserved-word", 1)], errors);
    }

    [Theory]
    // Q14 of the product pass, comment 7397062869 (the owner, 2026-12-04, issue 713, comment 7406714338): a type slot that the type of
    // no expression slot names, at the slot
    [InlineData("keyword show <type K> <int x> {\n    List<K> xs = []\n    print(x + xs.Count)\n}\n\nshow 1\n", "syntax", 1,
        "is named in the type of no expression slot, from which a use would give it its type: write `K` in the type of an expression slot, `<K x>`")]
    // a limit on a type slot (Q16 of the product pass, comment 7397062869: a type slot takes T19's limits, the owner, 2026-12-04, issue
    // 713, comment 7406714338, "Limits and defaults"; assumed: a limit of this build, which reads none on a type slot) and a type slot in an optional part (Q17, the owner, 2026-12-04, issue 713, comment
    // 7406714338, "`not supported`"), at the slot
    [InlineData("keyword show <type K: Shape> <K x> {\n    List<K> xs = [x]\n    print(xs.Count)\n}\n", "not supported", 1,
        "write `<type K>` with no limit, or an expression slot of the limit's type, whose members the template reaches")]
    [InlineData("keyword show <int n> [as <type K>] <K x> {\n    List<K> xs = [x]\n    print(n + xs.Count)\n}\n", "not supported", 1,
        "a type slot in an optional part of a keyword's pattern: write `<type K>` among the slots outside the part")]
    // J2: a use writes nothing for a type slot, so the expression slots on its two sides follow each other (the build's error, Q3 of the
    // product pass of issue 39, comment 7404855596, "The build's error, stated", comment 7406616704, and the owner, 2026-12-09, issue 39,
    // comment 7543506745, which takes Q-B2 (a) of comment 7535242988)
    [InlineData("keyword show <K a> <type K> <K b> {\n    List<K> xs = [a, b]\n    print(xs.Count)\n}\n", "syntax", 1,
        "the expression slots `a` and `b` of `show` follow each other, with no fixed word to end the first")]
    // assumed: T19's reading of a type parameter with no limit, where the answer on Q16 gives a type slot T19's limits and this slot writes none
    // (the limit of this build is a written limit, `not supported` at the slot): at the declaration `K` is a type parameter with no limit,
    // which has no member, though the use's `string` has `ToUpper`
    [InlineData("keyword shout <type K> <K x> {\n    K y = x\n    print(y.ToUpper())\n}\n\nshout \"abc\"\n", "unknown-name", 3, "`K` has no member `ToUpper`")]
    // assumed: the same reading of T19: so `==` takes no two values of `K` (T18), and a map keyed by `K` is not supported (M9), at the template's line
    [InlineData("keyword same <type K> <K x> {\n    K y = x\n    print(y == x)\n}\n\nsame 1\n", "type-mismatch", 3, "`==` takes no `K` and `K`")]
    // assumed: the same reading of T19: nor do `print` and a string's hole take a value of `K`, `no-text` (A4), at the template's line, though the use's `int` has a text
    [InlineData("keyword say <type K> <K x> {\n    K y = x\n    print(y)\n}\n\nsay 1\n", "no-text", 3, "a `K` has no text to print")]
    [InlineData("keyword say <type K> <K x> {\n    K y = x\n    print(\"got {y}\")\n}\n\nsay 1\n", "no-text", 3, "a `K` has no text to put into a string")]
    [InlineData("keyword index <type K> <K x> {\n    mut m = Map<K, int>()\n    m[x] = 1\n    print(m.Count)\n}\n\nindex 1\n", "not supported", 2,
        "a map with keys of type `K`")]
    // J7: a variable of the template that takes the type slot's name, at its line (V9; Q28 of issue 713, comment 7398321535, the owner,
    // 2026-12-04, comment 7406714338, "As built")
    [InlineData("keyword show <type K> <K x> {\n    K = 1\n    List<K> xs = [x]\n    print(xs.Count + K)\n}\n\nshow 1\n", "redeclared", 2,
        "`K` is a type parameter")]
    // Q15: two types for one type slot, at the use, each named
    [InlineData("keyword both <type K> <K a> and <K b> {\n    List<K> xs = [a, b]\n    print(xs.Count)\n}\n\nboth 1 and \"a\"\n", "type-mismatch", 6,
        "give its type slot `K` two types, `int` and `string`, where it takes one: give them values of one type")]
    // two classes of one base are two types, as built, not their base (Q27 of issue 713, comment 7406714338, "`type-mismatch`, as built")
    [InlineData("class Animal(string Name)\n\nclass Dog(int Age) : Animal\n\nkeyword both <type K> <K a> and <K b> {\n    List<K> xs = [a, b]\n    print(xs.Count)\n}\n\n"
        + "both Dog(\"Rex\", 3) and Animal(\"Cat\")\n", "type-mismatch", 10, "give its type slot `K` two types, `Dog` and `Animal`, where it takes one")]
    // and one value whose own slot's type names `K` twice gives it two types, which its type names
    [InlineData("data Two<A, B>(A First, B Second)\n\nkeyword both <type K> <Two<K, K> t> {\n    List<K> ks = [t.First, t.Second]\n    print(ks.Count)\n}\n\n"
        + "both Two<int, string>(1, \"a\")\n", "type-mismatch", 8,
        "is a `Two<int, string>`, which gives its type slot `K` two types in `Two<K, K>`, where it takes one: give the slot a value")]
    // Q14: `[]` and `null` give a type slot no type, and nor does `5` in `List<K>`, as T27 reads `Take(5)`, at the use
    [InlineData("keyword count <type K> <List<K> keys> {\n    List<K> more = keys\n    print(more.Count)\n}\n\ncount []\n", "cannot-infer", 6,
        "since `[]` and `null` give none, alone or in a list, and a use writes none: give a slot whose type names `K` a value of a type, a list with an item of a type")]
    [InlineData("keyword hold <type K> <K? x> {\n    List<K?> more = [x]\n    print(more.Count)\n}\n\nhold null\n", "cannot-infer", 6,
        "since `[]` and `null` give none, alone or in a list, and a use writes none: give a slot whose type names `K` a value of a type, a list with an item of a type or a value that is not `null`")]
    // nor do they inside a list, `[null]` and `[[]]`, read by the type that came out: the bare refusal's id and line (Q2 of issue 39,
    // comment 7404855596, "The bare refusal's id", comment 7406616704)
    [InlineData("keyword hold <type K> <List<K?> xs> {\n    List<K?> more = xs\n    print(more.Count)\n}\n\nhold [null]\n", "cannot-infer", 6,
        "since `[]` and `null` give none, alone or in a list, and a use writes none")]
    [InlineData("keyword count <type K> <List<K> keys> {\n    List<K> more = keys\n    print(more.Count)\n}\n\ncount [[]]\n", "cannot-infer", 6,
        "since `[]` and `null` give none, alone or in a list, and a use writes none")]
    [InlineData("keyword count <type K> <List<K> keys> {\n    List<K> more = keys\n    print(more.Count)\n}\n\ncount 5\n", "cannot-infer", 6,
        "and a use writes none: give a slot whose type names `K` a value whose type fits that slot's, not `[]` or `null`")]
    // a type slot that only the expression slot of an optional part gives has no type at a use that leaves the part out, at the use (Q26 of
    // issue 713, comment 7398321535)
    [InlineData("keyword pair <type K> <int n> [xs <K b>] {\n    mut List<K> xs = []\n    [xs = [b]]\n    print(n + xs.Count)\n}\n\npair 1 xs 2\npair 1\n", "cannot-infer", 8,
        "and a use writes none: write the optional part whose expression slot names `K` in its type, with a value of a type")]
    public void A_type_slot_is_held_to_its_rules(string program, string id, int line, string text)
    {
        // J2, J5, J8: a type slot, `<type K>`, which a use's expression slots give (record section 9, the owner, 2026-12-03, issue 713,
        // comment 7383735208, Q9 (a), with the defaults of comment 7383088207), each reading of the product pass's defaults marked. E2
        // holds a corpus case to an error's id and line alone; a test of the checker holds a piece of a text, as `CheckerTests` do (the
        // owner, 2026-12-09, issue 39, comment 7543506745, which takes Q-B1 (a) of comment 7535242988): here the piece that names the
        // types, or what the author or the user can do, which every refusal of the type slot's own says, the name `K` as the template
        // wrote it at a use too (J7)
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((id, line), (error.IsNotSupported ? "not supported" : error.Id, error.Line));
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_with_null_beside_a_value_gives_a_type_slot_the_list_s_own_type()
    {
        // J5: `[null, 1]` given to a type slot is a `List<int?>`, so that `K` is `int?` in `List<K>` and `int` in `List<K?>` (the owner's
        // instruction, issue 39, comment 7543506745, for Q-A3 (a) of comment 7533471023, as C# infers `int?` for `new[] { null, (int?)1 }`)
        var program = "keyword count <type K> <List<K> keys> {\n    List<K> more = keys\n    print(more.Count)\n}\n\n"
            + "keyword hold <type K> <List<K?> xs> {\n    List<K?> more = xs\n    print(more.Count + 1)\n}\n\ncount [null, 1]\nhold [null, 1, 2]\n";
        Assert.Equal(["2", "4"], Printed(program, "keyword-type-slot-null-beside"));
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

        // a `[` right after an expression, a name, a `)` or a `]`, on the same line, is an index though its first word starts the
        // optional part `note`, at a use that writes the part and at one that does not, where a group would take `note]` out of the code
        // (record section 9, the owner, 2026-12-02, issue 39, comment 7338240726, Q-G1 (a)); a line break between them is a token, so a
        // `[` first on its line starts a group
        var index = "keyword act <block body> [note <block extra>] {\n    note = 1\n    xs = [5, 6]\n    print(xs[note])\n"
            + "    print((xs)[note] + [7, 8][note])\n    body\n    extra\n}\n\nact {\n    print(3)\n}\n\nact {\n    print(3)\n} note {\n    print(4)\n}\n";
        Assert.Equal(["6", "14", "3", "6", "14", "3", "4"], Printed(index, "keyword-group-index"));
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
        // 7258061080, item 5); a word that two parts start with names no one part, `syntax` at the group (the owner, 2026-12-02, issue 667,
        // comment 7338241330), and a group that no `]` closes is `syntax` too, and the template is read at its declaration with every group's
        // code in it, so that an error that read finds is the declaration's, with no use (assumed: the build's readings). A corpus case pins an
        // error's id and line alone (E2): each `syntax` of a group shares both with the `syntax` a list that starts with `else` gets, at the
        // group's line, so a piece of the text is what tells them apart, and the `not supported` of a group inside a group, which no corpus
        // case expects, is held here by its line and a piece of its text
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((id, line), (error.IsNotSupported ? "not supported" : error.Id, error.Line));
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    // read: the group is the right operand of `+`, so the code without it is `print(1 + )`
    [InlineData("int note(int n) {\n    return n\n}\n\nkeyword act <block body> [note <block extra>] {\n    print(1 + [note(1)])\n    body\n    extra\n}\n\n"
        + "act {\n    print(2)\n}\n", "syntax", 6, "the part `note`")]
    // checked: the group declares `y`, which the code after it reads; the error is found by the set {note} and by {note, then}, and named
    // once, with the smaller set, and the use that leaves `note` out reports nothing more
    [InlineData("void note(string s) {\n    print(s)\n}\n\nvoid then(int n) {\n    print(n)\n}\n\nkeyword act <block body> [note <block extra>] [then <block more>] {\n"
        + "    [note(\"a\")\n    y = 2]\n    print(y)\n    body\n    extra\n    [then(1)\n    more]\n}\n\nact {\n    print(1)\n}\n", "unknown-name", 12, "the part `note`")]
    // checked: a variable of the template's own that only the group reads is never read without it (V5)
    [InlineData("void note(int n) {\n    print(n)\n}\n\nkeyword act <block body> [note <block extra>] {\n    y = 2\n    body\n    [note(y)\n    extra]\n}\n",
        "unused-variable", 6, "the part `note`")]
    // checked: the parts hold expression slots, each read in its group, and the group `note` declares `y`, which the code after it reads
    [InlineData("void note(int n) {\n    print(n)\n}\n\nvoid then(int n) {\n    print(n)\n}\n\nkeyword act <block body> [note <int a>] [then <int b>] {\n"
        + "    [note(a)\n    y = a]\n    print(y)\n    body\n    [then(b)]\n}\n\nact {\n    print(1)\n}\n", "unknown-name", 12, "the part `note`")]
    // checked: the expression slot `g` of the part `gap`, which no group names, is read outside a group of its part, so the set that leaves
    // `gap` out binds no `g`, and the use that leaves it out reports nothing more (issue 713, comment 7385487426, Q12, "At the declaration")
    [InlineData("keyword show <int a> [gap <int g>] {\n    print(a + g)\n}\n\nshow 1\n", "unknown-name", 2, "the part `gap`")]
    // checked: the slot `a` of the part `lo` is read in the group of the part `hi`, so the set that leaves `lo` out and writes `hi` binds no `a`
    [InlineData("void hi(int n) {\n    print(n)\n}\n\nkeyword span <int n> [lo <int a>] [hi <int b>] {\n    [hi(a + b)]\n    print(n)\n}\n\nspan 1 hi 2\n",
        "unknown-name", 6, "the part `lo`")]
    // checked: the group's arm is what makes the `match` complete
    [InlineData("keyword pick <int n> <block body> [else <block rest>] {\n    match n {\n        1 => print(\"one\")\n        [else => print(\"other\")]\n    }\n\n"
        + "    body\n    rest\n}\n", "match-not-exhaustive", 2, "the part `else`")]
    public void A_template_is_read_and_checked_at_its_declaration_with_each_set_of_its_groups_left_out(string program, string id, int line, string part)
    {
        // J2: the code a use expands with a part left out is read and checked where the keyword is declared, with each set of the groups left
        // out, and an error such code has and the code with every group has not is the declaration's, at its line in the template (record
        // section 9, the owner, 2026-12-02, issue 39, comment 7338240726, Q-G3 (a), "Every combination"); the control is
        // A_template_whose_groups_each_leave_code_that_checks_builds_and_its_name_slot_is_the_use_s
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((id, line), (error.Id, error.Line));
        Assert.EndsWith($", where a use leaves out {part} (J2)", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    // a function `g` of the file, which was `syntax` at the read, a function standing where a value does (F11)
    [InlineData("int g() => 10\n\nkeyword show <int a> [gap <int g>] {\n    print(a + g)\n}\n\nshow 2 gap 3\n", 4, "g")]
    // a variable `g` of the top-level code
    [InlineData("int g = 10\nprint(g)\n\nkeyword show <int a> [gap <int g>] {\n    print(a + g)\n}\n\nshow 2 gap 3\n", 5, "g")]
    // a class `G` of the file, which was `syntax` at the read, a class standing where a value does (K1)
    [InlineData("class G(int N)\n\nkeyword show <int a> [gap <int G>] {\n    print(a + G)\n}\n\nshow 2 gap 3\n", 4, "G")]
    // the control: nothing of the file named `g`
    [InlineData("keyword show <int a> [gap <int g>] {\n    print(a + g)\n}\n\nshow 1\n", 2, "g")]
    // a member of the slot, read and called, beside a function `g` of the file, which had no such member (V10)
    [InlineData("data Point(int X)\n\nint g() => 10\n\nkeyword show <int a> [gap <Point g>] {\n    print(a + g.X)\n}\n\nshow 2 gap Point(3)\n", 6, "g")]
    [InlineData("data Point(int X) {\n    pub int Twice() => X * 2\n}\n\nint g() => 10\n\nkeyword show <int a> [gap <Point g>] {\n    print(a + g.Twice())\n}\n\n"
        + "show 2 gap Point(3)\n", 8, "g")]
    // a call of the slot, a function value, beside a function `h` of the file, which the call took
    [InlineData("int h(int n) => n\n\nkeyword show <int a> [gap <(int) => int h>] {\n    print(a + h(a))\n}\n\nshow 2 gap x => x + 1\n", 4, "h")]
    public void A_slot_of_a_part_left_out_read_outside_a_group_of_its_part_is_unknown_name_whatever_the_file_declares(string program, int line, string slot)
    {
        // J2, J5: the check of each set of parts left out binds no slot of a part it leaves out, so that the template's read of such a slot
        // outside a group of its part is `unknown-name` at its line in the template, once, its text naming the slot and its part, whatever
        // the file declares of the slot's name, and each use reports nothing more (record section 9, the owner, 2026-12-03, issue 713,
        // comment 7385487426, Q12, "At the declaration", for the read; for the file's names, the owner, 2026-12-04, issue 713, comment
        // 7406714338, Q29 of comment 7402637701, "The slot's name always"); the positive control is the slot read inside the group of its
        // part, beside a function of the file of its name, which builds. The text is held, beside the id and the line, since J2 says what
        // it names, the slot and its part (E2 asks a test of the checker nothing)
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("unknown-name", line), (error.Id, error.Line));
        Assert.StartsWith($"`{slot}` is a slot of the optional part `gap`, which a use may leave out: read it inside a group of that part, `[gap ...]`", error.Message, StringComparison.Ordinal);
        Assert.EndsWith(", where a use leaves out the part `gap` (J2)", error.Message, StringComparison.Ordinal);
        var control = "int g() => 10\n\nvoid gap(int n) {\n    print(n)\n}\n\nkeyword show <int a> [gap <int g>] {\n    print(a)\n    [gap(a + g)]\n}\n\nshow 2 gap 3\nshow 1\n";
        Assert.DoesNotContain(Compile(control).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
    }

    [Fact]
    public void A_keyword_used_in_a_template_reads_the_function_of_the_file_named_like_a_slot_of_a_part_left_out()
    {
        // J7, Q12: the template of `inner`, used in the template of `show`, calls the function `g` of the file, named like the slot `g` of
        // the optional part `gap` of `show`. In the set that writes `gap` the slot is a variable around the use that `inner`'s template
        // names, the use's `unknown-name` (J7); in the set that leaves `gap` out the name stays the function's, so that no error says the
        // template of `show` reads its slot outside a group of `gap`, which it does not. The control, the slot named `h`, builds. The texts
        // tell the two errors of one id, J7's and the slot's, apart (E2 asks a test of the checker nothing)
        var program = "int g() => 10\n\nvoid gap(int n) {\n    print(n)\n}\n\nkeyword inner <int v> {\n    print(v + g())\n}\n\n"
            + "keyword show <int a> [gap <int g>] {\n    inner a\n    [gap(a + g)]\n}\n\nshow 2 gap 3\nshow 1\n";
        var errors = Compile(program).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).ToList();
        Assert.Contains(errors, d => (d.Id, d.Line) == ("unknown-name", 12) && d.Message.Contains("the template of `inner` reads `g`", StringComparison.Ordinal));
        Assert.DoesNotContain(errors, d => d.Message.Contains("is a slot of the optional part", StringComparison.Ordinal));
        var control = program.Replace("<int g>", "<int h>", StringComparison.Ordinal).Replace("a + g)]", "a + h)]", StringComparison.Ordinal);
        Assert.DoesNotContain(Compile(control).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
    }

    [Theory]
    // the slot read in a value the template gives to another keyword's use
    [InlineData("int g() => 10\n\nkeyword inner <int v> {\n    print(v)\n}\n\nkeyword show <int a> [gap <int g>] {\n    print(a)\n    inner g\n}\n\n"
        + "show 2 gap 3\nshow 1\n", 9)]
    // the slot read in a block the template gives to another keyword's use
    [InlineData("int g() => 10\n\nkeyword inner <block body> {\n    body\n}\n\nkeyword show <int a> [gap <int g>] {\n    inner {\n        print(a + g)\n    }\n}\n\n"
        + "show 2 gap 3\nshow 1\n", 9)]
    public void A_slot_of_a_part_left_out_read_in_what_the_template_gives_another_keyword_s_use_is_unknown_name(string program, int line)
    {
        // J2, J7: a value or a block the template gives to another keyword's use is the template's own code, so that a read there of a slot
        // of a part left out is `unknown-name` at its line, whatever the file declares of its name, as it is anywhere else in the template;
        // only the other keyword's template reads the narrower names around its use (record section 9, the owner, 2026-12-04, issue 713,
        // comment 7406714338, Q29 of comment 7402637701, "The slot's name always")
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("unknown-name", line), (error.Id, error.Line));
        Assert.Contains("is a slot of the optional part `gap`", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    // a group, and two uses, one that writes its part and one that leaves it out: the error is found with every group in the template, and
    // was each use's, at the use's line, twice
    [InlineData("void note(int n) {\n    print(n)\n}\n\nkeyword act <block body> [note <block extra>] {\n    int x = \"a\"\n    print(x)\n    body\n"
        + "    [note(1)\n    extra]\n}\n\nact {\n    print(1)\n}\n\nact {\n    print(2)\n} note {\n    print(3)\n}\n", 6)]
    // no group and no use: the one set of the template, which built while no file used it
    [InlineData("keyword act <block body> {\n    int x = \"a\"\n    print(x)\n    body\n}\n\nprint(1)\n", 2)]
    public void An_error_of_the_template_with_every_group_in_it_is_the_declaration_s_once_and_no_use_reports_more(string program, int line)
    {
        // J2: the template is checked at its declaration with every set of its groups, 2^n sets, the set with every group among them, and an
        // error that check finds is the declaration's, once, at its line in the template, whether a file uses the keyword or not, and each
        // use reports nothing more (record section 9, the owner, 2026-12-02, issue 39, comment 7352165437, "The declaration's, once"); a
        // template with no group is checked so with its one set (assumed: the build's reading of 2^n with n = 0); the control is
        // A_template_whose_groups_each_leave_code_that_checks_builds_and_its_name_slot_is_the_use_s
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("type-mismatch", line), (error.Id, error.Line));
        Assert.DoesNotContain("where a use leaves out", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_template_whose_groups_each_leave_code_that_checks_builds_and_its_name_slot_is_the_use_s()
    {
        // J2, the control of the check with groups left out: the variable of the name slot `v`, which only a group reads, is no
        // `unused-variable` at the declaration, since the block of a use that writes `as` may read it (assumed: the build's reading),
        // and each use, with `then` and without it, runs (the owner, 2026-12-02, issue 39, comment 7338240726, Q-G3 (a), "Every
        // combination")
        var program = "void then(int x) {\n    print(\"then {x}\")\n}\n\nkeyword hold <int n> [as <name v>] <block body> [then <block more>] {\n    v = n\n    body\n"
            + "    [then(v)\n    more]\n}\n\nhold 5 as w {\n    print(w)\n} then {\n    print(\"m\")\n}\n\nhold 5 as w {\n    print(w)\n}\n";
        Assert.Equal(["5", "then 5", "m", "5"], Printed(program, "keyword-group-left-out"));

        // the stand-in of the expression slot `k`, which only a group reads, is read as a parameter, so it is no `unused-variable` at the
        // declaration either (V13; assumed: the build's reading), and the variable a use binds `k` to is none at a use that leaves the group
        // out, its value still evaluated once (J5; the owner, 2026-12-02, issue 39, comment 7352165437, "No error at the use")
        var slot = "void note(int n) {\n    print(n)\n}\n\nkeyword show <int k> <block body> [note <block extra>] {\n    body\n    [note(k)\n    extra]\n}\n\n"
            + "int Three() {\n    print(\"three\")\n    return 3\n}\n\nshow Three() {\n    print(1)\n}\n\nshow 4 {\n    print(2)\n} note {\n    print(5)\n}\n";
        Assert.DoesNotContain(Compile(slot).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(["three", "1", "2", "4", "5"], Printed(slot, "keyword-slot-left-out"));
    }

    [Fact]
    public void A_template_whose_groups_name_more_than_eight_parts_is_not_supported_at_its_declaration()
    {
        // J2: the language sets no bound on the parts that a template's groups name or that hold an expression slot, and this build checks
        // every set of at most eight, 256 checks, and says `not supported` at the declaration past them, a limit of this build (record section 9, the owner, 2026-12-02,
        // issue 39, comment 7348389166, "Build limit at 8"); the control is a template of eight parts, which builds; parts that each hold
        // an expression slot, which its group reads, are counted and checked so too (issue 713, comment 7383735208, Q9 (a)), and parts that
        // each hold an expression slot the template reads outside every group, whose sets the check takes too, so that where there are eight
        // each read is `unknown-name` at its line (issue 713, comment 7385487426, Q12, "At the declaration")
        static string Program(int parts, bool values, bool grouped) => string.Concat(Enumerable.Range(1, parts).Select(i => $"void p{i}(int n) {{\n    print(n)\n}}\n\n"))
            + "keyword act <block body> " + string.Concat(Enumerable.Range(1, parts).Select(i => values ? $"[p{i} <int v{i}>] " : $"[p{i} <block b{i}>] ")) + "{\n    body\n"
            + string.Concat(Enumerable.Range(1, parts).Select(i => !values ? $"    [p{i}({i})\n    b{i}]\n" : grouped ? $"    [p{i}(v{i})]\n" : $"    p{i}(v{i})\n"))
            + "}\n\nact {\n    print(0)\n}\n";
        foreach (var (values, grouped) in new[] { (false, true), (true, true), (true, false) })
        {
            var refused = Assert.Single(Compile(Program(9, values, grouped)).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
            Assert.Equal((true, 37), (refused.IsNotSupported, refused.Line));
            var expected = grouped ? new List<(string, int)>() : Enumerable.Range(1, 8).Select(i => ("unknown-name", 34 + i)).ToList();
            Assert.Equal(expected, Compile(Program(8, values, grouped)).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.Id, d.Line)).OrderBy(e => e.Line).ToList());
        }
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
    [InlineData("outer: for x in [1, 2] {\n    print(x)\n    repeat 2 {\n        break outer\n    }\n}\n", 11)]
    [InlineData("outer: for x in [1, 2] {\n    print(x)\n    repeat 2 {\n        continue outer\n    }\n}\n", 11)]
    public void A_jump_out_of_a_block_its_template_puts_in_a_loop_is_not_supported(string use, int line)
    {
        // J6: the `break` ends the loop around the use (Q3), and this build's expansion would make it act on the template's loop: not
        // supported at the jump (record section 9, the owner, 2026-11-28, issue 667, comment 7240123573, Q21 (b)); a jump with a label
        // to the loop around the use, as one without (C12)
        Assert.Equal(("not supported", line), Error(Repeat + use));
    }

    [Fact]
    public void A_jump_inside_a_loop_of_the_use_s_own_block_is_the_block_s()
    {
        Assert.Equal(["1"], Printed(Repeat + "repeat 1 {\n    for x in [1, 2] {\n        print(x)\n        break\n    }\n}\n", "keyword-own-loop"));

        // C12: a jump with a label that a loop of the use's own block carries
        Assert.Equal(["1"], Printed(Repeat + "repeat 1 {\n    inner: for x in [1, 2] {\n        print(x)\n        break inner\n    }\n}\n", "keyword-own-label"));
    }

    [Fact]
    public void A_jump_with_a_label_in_a_use_s_block_reaches_the_loop_that_carries_it_past_a_loop_around_the_use()
    {
        // J6, C12: with no loop of the template between, `continue outer` leaves the use's block and the loop around the use for the
        // loop that carries the label, as it does with no keyword (issue 720, Q3)
        var program = "keyword once <block body> {\n    body\n}\n\nouter: for x in [1, 2] {\n    for y in [5] {\n        once {\n            if x == 1 {\n                continue outer\n            }\n        }\n        print(x + y)\n    }\n}\n";
        Assert.Equal(["7"], Printed(program, "keyword-label-out"));
    }

    [Fact]
    public void A_label_of_a_loop_of_a_template_is_the_loop_s_as_written()
    {
        // C12, J6: a template's labels are not renamed as its names are: a loop of the use's block that carries one is `duplicate-label` at
        // the line of that loop in the block, and the template's loop at a use inside a loop that carries its label is `duplicate-label` at
        // the use's line (record section 8, the owner, 2026-12-04, issue 39, comment 7406616704, Q8, "One id each, with a case"); a jump of
        // the block that names one leaves the block from inside a loop of the template, `not supported`, the build's limit C12 and J6 state
        // for any such jump (assumed: the build's limit)
        const string labelled = "keyword rep <block body> {\n    outer: for i in [1, 2] {\n        body\n    }\n}\n\n";
        Assert.Equal((ErrorIds.DuplicateLabel, 8), Error(labelled + "rep {\n    outer: for j in [1] {\n        print(j)\n    }\n}\n"));
        Assert.Equal((ErrorIds.DuplicateLabel, 8), Error(labelled + "outer: for x in [1] {\n    rep {\n        print(x)\n    }\n}\n"));
        Assert.Equal(("not supported", 8), Error(labelled + "rep {\n    continue outer\n}\n"));
        Assert.Equal(["1", "1"], Printed(labelled + "rep {\n    inner: for j in [1] {\n        print(j)\n    }\n}\n", "keyword-label-own-loop")); // the positive control
    }

    [Theory]
    [InlineData("int F() {\n    apart {\n        return 1\n    }\n\n    return 0\n}\n\nprint(F())\n", 13)]
    [InlineData("for x in [1] {\n    apart {\n        break\n    }\n}\n", 13)]
    [InlineData("outer: for x in [1] {\n    apart {\n        break outer\n    }\n}\n", 13)]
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
    [InlineData("keyword twice <int a> <int b> {\n    a + b\n}\n\nint Sum(int a, int b) => a + b\n\nprint(Sum(twice 1, 2))\n", "syntax", 1)]
    public void A_use_as_an_expression_stands_where_its_template_s_shape_lets_it(string program, string id, int line)
    {
        // J11: a template whose last statement is no expression, a block slot or a declaration, is `keyword-place` at the use (Q11 (a),
        // Q16 (a)); one that ends in a call with no value gives a use with no value, which the place of a value refuses as it refuses such a
        // call, and a place that takes no such expression, a parameter's default, refuses it with its own error, as it refuses a `match`
        // (issue 667, comment 7248104738, Q2 and Q4, the owner's answer in comment 7253278614); a use of a keyword whose declaration has its error, a
        // pattern J2 refuses or a template that names a variable of the file (J7), reports nothing more (E1), and one whose pattern was
        // not read leaves the arguments after its `,` to the call around it
        Assert.Equal((id, line), Error(program));
    }

    [Fact]
    public void A_use_as_an_expression_whose_statements_end_ends_the_statement_that_holds_it()
    {
        // J11, F3: a use whose block returns on every path ends the statement around it, as a block statement that ends does, so that the
        // end of the function after it is never reached and needs no `return`; the control: a use whose block may complete does not
        const string program = "keyword orZero <block body> {\n    body\n    0\n}\n\nint F(int a) {\n    if a > 1 {\n        return a\n    }\n\n"
            + "    print(orZero {\n        return a + 10\n    } + 1)\n}\n\nprint(F(5))\nprint(F(0))\n";
        Assert.Equal(["5", "10"], Printed(program, "keyword-value-ends"));
        var completes = program.Replace("        return a + 10\n", "        if a > 0 {\n            return a + 10\n        }\n", StringComparison.Ordinal);
        Assert.NotEqual(program, completes);
        Assert.Equal(("missing-return", 6), Error(completes));

        // a list's items are not read for it (assumed: the build's reading, J11), so that a use that ends there leaves the statement
        // completing
        var inList = program.Replace("    print(orZero {\n        return a + 10\n    } + 1)\n", "    print([orZero {\n        return a + 10\n    }].Count)\n", StringComparison.Ordinal);
        Assert.NotEqual(program, inList);
        Assert.Equal(("missing-return", 6), Error(inList));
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
    [InlineData("every 30s after done {\n}\n", 1)]
    [InlineData("every 30s overlap queue {\n}\n", 1)]
    [InlineData("every 30s catchup {\n}\n", 1)]
    [InlineData("print(1)\n\nevery 5min on split run {\n    print(2)\n}\n", 3)]
    [InlineData("every 5min per node after done {\n}\n", 1)]
    public void A_form_of_section_10_beside_the_pattern_of_every_is_not_supported(string program, int line)
    {
        // J15: `after done`, `overlap queue`, `catchup` and `on split run` where the block was expected, after the interval or after
        // `per node`, are `not supported` at the use (record section 10, the owner, 2026-12-02, issue 667, comment 7350253807, E4); the use
        // is passed over with its block, so the program reports nothing more (E1)
        Assert.Equal(("not supported", line), Error(program));
    }

    [Theory]
    [InlineData("void Start() {\n    every 30s {\n        print(1)\n    }\n}\n\nStart()\n", 2)]
    [InlineData("class Pinger(int Id) {\n    pub void Start() {\n        every 30s {\n            print(Id)\n        }\n    }\n}\n\nPinger(1).Start()\n", 3)]
    [InlineData("actor Pinger {\n    pub void Start() {\n        every 30s {\n            print(1)\n        }\n    }\n}\n", 3)]
    [InlineData("f = () => {\n    every 30s {\n        print(1)\n    }\n}\n\nf()\n", 2)]
    [InlineData("every 1h {\n    every 30s {\n        print(1)\n    }\n}\n", 2)]
    [InlineData("retry 2 {\n    every 30s {\n        print(1)\n    }\n} else {\n    print(0)\n}\n", 2)]
    [InlineData("void Start() {\n    attempt {\n        every 30s {\n            print(1)\n        }\n    } else {\n        Crashed => print(0)\n    }\n}\n\nStart()\n", 3)]
    [InlineData("retry 2 {\n    attempt {\n        every 30s {\n            print(1)\n        }\n    } else {\n        Crashed => print(0)\n    }\n\n    print(2)\n} else {\n    print(0)\n}\n", 3)]
    [InlineData("keyword tick <detached block body> {\n    every 1h {\n        body\n    }\n}\n\nvoid Start() {\n    tick {\n        print(1)\n    }\n}\n\nStart()\n", 8)]
    [InlineData("keyword tick <detached block body> {\n    f = () => {\n        every 1h {\n            body\n        }\n    }\n\n    f()\n}\n\ntick {\n    print(1)\n}\n", 3)]
    [InlineData("keyword tick <detached block body> {\n    retry 2 {\n        every 1h {\n            body\n        }\n    } else {\n        print(0)\n    }\n}\n\nprint(1)\n", 3)]
    [InlineData("keyword tick <detached block body> {\n    attempt {\n        every 1h {\n            body\n        }\n    } else {\n        Crashed => print(0)\n    }\n}\n\nvoid Start() {\n    tick {\n        print(1)\n    }\n}\n\nStart()\n", 12)]
    [InlineData("keyword tick <detached block body> {\n    every 1h {\n        every 30s {\n            body\n        }\n    }\n}\n\ntick {\n    print(1)\n}\n", 3)]
    [InlineData("void Run(() => void f) {\n    f()\n}\n\nkeyword apart <detached block job> {\n    Run(() => {\n        job\n    })\n}\n\napart {\n    every 1h {\n        print(1)\n    }\n}\n", 12)]
    public void A_use_of_every_outside_the_top_level_code_is_not_supported(string program, int line)
    {
        // J15: a use stands in the top-level code alone; in a function, a method, an actor's among them, a lambda, the body of another
        // `every` or of `retry` it is `not supported` at the use (record section 10, the owner, 2026-12-02, issue 39, comment 7356547731,
        // "Top level only"; E4 of issue 667, comment 7350253807, for the actor), and so it is in the block of an `attempt` that stands in
        // one of them, the body of `retry` among them; in a keyword's template, one in a lambda of the template or in the body of `every`
        // or of `retry` there is refused where the keyword is declared, at its line in the template, whether or not a use stands (J2), and
        // one in the template's own code, a block of it or the block of an `attempt` there, at the line of each use of the keyword that
        // stands in one of them (B1 of issue 39, comment 7372015498, "Top-level code", and comment 7372074277, "Root's job"); one in a
        // block a use gives a detached block slot that the template runs in a lambda is refused at its line in that block (J6; assumed:
        // the build's reading)
        Assert.Equal(("not supported", line), Error(program));

        // the positive controls: a use in a block of the top-level code, an `if`'s and a `parallel` block's, built for Linux; such a use
        // builds (the owner, 2026-12-03,
        // issue 39, comment 7372015498, F1, "Builds", for the `if`'s; assumed for the `parallel` block's, which the question of F1,
        // comment 7359728864, did not name); a use in `retry`'s fallback, the arm of the `else` of the template's `attempt`,
        // which runs in the code around the use, as an arm of a postfix `else` does, and not in the `attempt`'s block (assumed: the
        // build's reading); a use in the block of an `attempt` that stands in the top-level code, in a block of it or in the block of
        // another such `attempt` (B1; assumed: the build's reading of a block in a block); and a use in a template whose use stands in
        // the top-level code (B1)
        foreach (var block in new[]
        {
            "if true {\n    every 1h {\n        print(1)\n    }\n}\n\nprint(2)\n", "parallel {\n    every 1h {\n        print(1)\n    }\n\n    print(2)\n}\n",
            "retry 2 {\n    print(1)\n} else {\n    every 1h {\n        print(2)\n    }\n}\n",
            "attempt {\n    every 1h {\n        print(1)\n    }\n} else {\n    Crashed => print(0)\n}\n",
            "if true {\n    attempt {\n        every 1h {\n            print(1)\n        }\n    } else {\n        Crashed => print(0)\n    }\n}\n",
            "attempt {\n    attempt {\n        every 1h {\n            print(1)\n        }\n    } else {\n        Crashed => print(0)\n    }\n\n    print(2)\n} else {\n    Crashed => print(0)\n}\n",
            "keyword tick <detached block body> {\n    every 1h {\n        body\n    }\n}\n\ntick {\n    print(1)\n}\n",
        })
        {
            var control = Builder.Compile(SourceText.FromString("program.kz", block), Granted, Builder.CheckRuntime(Target.Linux), testBuild: true);
            Assert.DoesNotContain(control.Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        }
    }

    [Fact]
    public void A_capture_of_every_s_body_crosses_into_its_job_as_an_argument_of_a_message_does()
    {
        // J15, U12: a capture of the body that reaches an instance of a class with a `mut` field is no change of a copy but
        // `send-needs-word` at the line where the use starts, once for each use, two such captures among them, and where a keyword's
        // template holds the use, at the line where the keyword's use starts, as such an argument of a message is (record section 10;
        // assumed: the build's reading), and a capture of a value crosses; all built for Linux
        static List<(string, int)> Errors(string program) =>
            [.. Builder.Compile(SourceText.FromString("program.kz", program), Granted, Builder.CheckRuntime(Target.Linux), testBuild: true)
                .Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line))];
        Assert.Equal([("send-needs-word", 6)], Errors("class Box {\n    pub mut int n = 0\n}\n\nb = Box()\nevery 1h {\n    b.n = 2\n}\n\nprint(b.n)\n"));
        Assert.Equal([("send-needs-word", 7)], Errors("class Box {\n    pub mut int n = 0\n}\n\nb = Box()\nd = Box()\nevery 1h {\n    print(\"x\")\n    print(b.n)\n    print(d.n)\n}\n"));
        Assert.Equal([("send-needs-word", 12)], Errors("class Box {\n    pub mut int n = 0\n}\n\nkeyword pulse <detached block body> {\n    every 1h {\n        body\n    }\n}\n\nb = Box()\npulse {\n    print(\"x\")\n    print(b.n)\n}\n"));

        // where templates hold one another, at the line of the use the code that is no template's writes, the outermost (assumed: the
        // build's reading)
        Assert.Equal([("send-needs-word", 18)], Errors("class Box {\n    pub mut int n = 0\n}\n\nkeyword pulse <detached block body> {\n    every 1h {\n        body\n    }\n}\n\n"
            + "keyword twice <detached block job> {\n    pulse {\n        job\n    }\n}\n\nb = Box()\ntwice {\n    print(b.n)\n}\n"));
        Assert.Empty(Errors("n = 1\nevery 1h {\n    print(n)\n}\n\nprint(n)\n"));
    }

    [Theory]
    [InlineData("for x in [1] {\n    every 10ms {\n        break\n    }\n}\n", 3)]
    [InlineData("for x in [1] {\n    every 10ms {\n        continue\n    }\n}\n", 3)]
    public void A_break_or_continue_in_the_body_of_every_is_keyword_jump(string program, int line)
    {
        // J15: the body is a block the job runs apart (J6), so a `break` or a `continue` that leaves it is `keyword-jump` at its line, as a
        // `return` is (corpus/keywords/every-jump.kz) (assumed: E10 of issue 667, comment 7350230053)
        Assert.Equal(("keyword-jump", line), Error(program));
    }

    [Theory]
    [InlineData("every 0ms {\n    print(1)\n}\n", 2)]
    [InlineData("d = -1s\nevery d {\n    print(1)\n}\n", 3)]
    public void An_interval_of_every_of_zero_or_less_is_every_interval_at_the_use(string program, int line)
    {
        // J15: an interval of zero or less, a literal among them, is `every-interval` at the use's file and line, before the job starts,
        // as `retry-count` is raised (assumed: E5 of issue 667, comment 7350230053); a build for Windows builds the reads of the clock the
        // job makes as Linux's does (S25), so the program runs on either
        var text = "print(\"before\")\n" + program;
        var windows = Builder.Compile(SourceText.FromString("program.kz", text), Granted, Builder.CheckRuntime(Target.Windows), testBuild: true);
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var compilation = Compile(text);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, $"keyword-every-interval-{line}"), "0", "1");
        Assert.Equal(1, run.Code);
        Assert.Equal(["before"], run.Output);
        Assert.StartsWith($"error: every-interval at program.kz:{line}\n", run.Error.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_tick_of_the_job_of_every_lies_an_interval_past_the_tick_it_ran_where_its_sleep_ended_early()
    {
        // J15: after a run the job sets its tick to whichever lies further, one interval after the tick it ran or the first whole number
        // of intervals after its start past the run's end, so that a sleep that ends before its tick runs no tick twice. The job of `std/`
        // is copied into the program, its sleep cut to 1 ms, its own queue of the tick after it taken out and a read of its tick put in,
        // and three runs that end at once, at under 60 s, leave the tick at 240 s, where a tick read from the run's end alone stays at
        // 60 s.
        static string Swap(string text, string old, string @new)
        {
            Assert.Contains(old, text, StringComparison.Ordinal);
            return text.Replace(old, @new, StringComparison.Ordinal);
        }

        var std = Encoding.UTF8.GetString(Runtime.Files.Single(f => f.Path == "std/std.kz").Bytes);
        var start = std.IndexOf("actor EveryJob(", StringComparison.Ordinal);
        Assert.True(start >= 0, "no `EveryJob` in `std/std.kz`");
        var job = std[start..(std.IndexOf("\n}\n", start, StringComparison.Ordinal) + 3)];
        job = Swap(job, "actor EveryJob(", "actor Job(");
        job = Swap(job, "Environment.Sleep(ahead)", "Environment.Sleep(1ms)");
        job = Swap(job, "        send Tick()\n", "");
        job = Swap(job, "    pub void Tick() {", "    pub duration Due() {\n        return due\n    }\n\n    pub void Tick() {");
        var program = job + "\nj = spawn Job(60s, () => print(\"ran\"))\nsend j.Tick()\nsend j.Tick()\nsend j.Tick()\nprint(j.Due() == 240s)\n";
        Assert.Equal(["ran", "ran", "ran", "true"], Printed(program, "keyword-every-early"));
    }

    /// <summary>A function that throws for an argument under 3, the line the program after it starts at, 10.</summary>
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
    public void The_count_of_retry_is_an_int_read_once_before_the_first_run()
    {
        // J5, J14: the count is bound once, where the use stands, before the template's code, as C# reads a loop's bound held in a local
        // (assumed: Q1 of the product pass, issue 39, comment 7355629429), so that a call in it runs once; a count that is no `int` is
        // `type-mismatch` at the use, as a value of another type in an expression slot is (J5; assumed: Q6 of the same pass)
        Assert.Equal(["counted", "work 1", "work 2", "0"], Printed("int Count() {\n    print(\"counted\")\n    return 2\n}\n\n" + Flaky + "x = retry Count() as k {\n    Work(k)\n} else {\n    0\n}\nprint(x)\n", "keyword-retry-once"));
        Assert.Equal(("type-mismatch", 2), Error("s = \"a\"\nretry s {\n    print(1)\n} else {\n    print(2)\n}\n"));
    }

    [Fact]
    public void A_use_of_retry_with_no_else_matches_no_pattern()
    {
        // J14: the part `else` is required, so that a use with no `else` is `keyword-no-match` where the use leaves the pattern (J3),
        // and the check of the template with its groups left out finds nothing in `std/` (record section 9, the owner, 2026-12-02,
        // issue 667, comment 7349234951, "Strict check; `else` required", which retired rule 6 of comment 7247937713)
        Assert.Equal(("keyword-no-match", 12), Error(Flaky + "x = retry 2 {\n    Work(1)\n}\nprint(x)\n"));
        Assert.Equal(("keyword-no-match", 12), Error(Flaky + "int | Crashed<string | RuntimeError> r = retry 2 {\n    Work(1)\n}\nprint(1)\n"));

        // the positive control: the same use with its `else`
        Assert.Equal(["work 1", "work 1", "0"], Printed(Flaky + "x = retry 2 {\n    Work(1)\n} else {\n    0\n}\nprint(x)\n", "keyword-retry-no-else"));
    }

    [Theory]
    [InlineData("retry 2 {\n    print(1)\n} else {\n    5\n}\n", 4)]
    [InlineData("retry 2 {\n    5\n} else {\n    print(0)\n}\n", 4)]
    [InlineData("mut n = 0\nretry 2 {\n    5\n} else {\n    n = 1\n}\nprint(n)\n", 5)]
    [InlineData("mut n = 0\nx = retry 2 {\n    5\n} else {\n    n = 1\n}\nprint(x + n)\n", 5)]
    [InlineData("mut n = 0\nretry 2 {\n    5\n} else {\n    print(0)\n    n = 1\n}\nprint(n)\n", 6)]
    [InlineData("mut n = 0\nx = retry 2 {\n    5\n} else {\n    print(0)\n    n = 1\n}\nprint(x + n)\n", 6)]
    [InlineData("retry 2 {\n    5\n} else {\n}\n", 3)]
    [InlineData("x = retry 2 {\n    5\n} else {\n}\nprint(x)\n", 3)]
    public void A_use_of_retry_whose_body_or_fallback_alone_gives_a_value_is_syntax(string program, int line)
    {
        // J14, J4: a use is checked as its template reads it, and there the fallback is the arm `Crashed` of an `attempt` around the body,
        // the value of a `break` of the template's `loop`, which a use as a statement drops (C11) but which is read all the same: so at a
        // use as a statement a fallback's value beside a body with none is a value on its own in the arm of a `void` success, no statement
        // (F5, E4), and a fallback with none beside a body with a value is a call with a `void` success where the arm recovers with the
        // body's type (O5, O10), each `syntax` at the fallback's line (assumed: the build's reading of J4 with O5 and O10, record section
        // 9); corpus/keywords/retry-body-no-value.kz and retry-fallback-no-value.kz hold the use as a value. A fallback with no value that
        // ends in no call, an assignment here, is `syntax` at its last statement, on a line of its own after a call too, and an empty one
        // at the line where its block opens, the line of `else`, at a use as a statement and as a value alike, an arm of `else` that
        // completes with no value (O5; assumed: the build's reading)
        Assert.Equal(("syntax", line), Error(program));

        // the positive control: a fallback that is a call with a value, beside a body with none, is a statement there, a call being one
        // and its value dropped (F5), as in an arm of `else` with a `void` success (O10; assumed: the build's reading of J14 with F5 and O10)
        Assert.DoesNotContain(Compile("int Compute() => 1\n\nretry 2 {\n    print(1)\n} else {\n    Compute()\n}\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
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

    /// <summary>An actor, functions that call it and one that does not, and the actor spawned as <c>c</c>; the program after it starts at line 19.</summary>
    private const string Counter = "actor Counter {\n    mut int count = 0\n\n    pub int Add(int n) {\n        count = count + n\n        return count\n    }\n\n    pub void Note(int n) {\n        count = count + n\n    }\n}\n\n"
        + "int Bump(Counter other) => other.Add(1)\nint Twice(Counter other) => Bump(other) + 1\nint Plain(int n) => n + 1\n\nc = spawn Counter()\n";

    [Theory]
    [InlineData("x = retry 2 {\n    c.Add(1)\n} else {\n    0\n}\nprint(x)\n")]
    [InlineData("retry 2 {\n    send c.Note(1)\n} else {\n    print(0)\n}\n")]
    [InlineData("x = retry 2 {\n    Bump(c)\n} else {\n    0\n}\nprint(x)\n")]
    [InlineData("x = retry 2 {\n    Twice(c)\n} else {\n    0\n}\nprint(x)\n")]
    [InlineData("retry (attempt { 2 } else { Crashed => 1 }) {\n    print(c.Add(1))\n} else {\n    print(0)\n}\n")]
    [InlineData("retry 2 {\n    print([1, 2].Select(x => c.Add(x)).Count)\n} else {\n    print(0)\n}\n")]
    public void A_message_to_an_actor_in_the_body_of_retry_is_not_supported(string use)
    {
        // J14: a call that waits or a `send` in the body, of its own or of a function of the file it calls at any depth, or of a lambda
        // literal passed to a call of `std/` or of the build, which runs it, is `not supported` at the body's call, line 20 (record section
        // 9, the owner, 2026-11-29, issue 667, comment 7247937713, "No actor messages in body"; assumed: the build's reading of the
        // literal), where the body is the one in the template's `loop`, not an `attempt` of the count
        Assert.Equal(("not supported", 20), Error(Counter + use));

        // the positive control: a body that calls a function that sends nothing, the actor's call outside it
        Assert.DoesNotContain(Compile(Counter + "x = retry 2 {\n    Plain(1)\n} else {\n    0\n}\nprint(x + c.Add(1))\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
    }

    [Fact]
    public void A_message_in_a_use_of_retry_inside_a_body_or_a_template_is_refused_once_where_its_code_is_written()
    {
        // J4, J14: the outer body and its copy hold the inner use, whose message is one `not supported` at its call, line 21
        Assert.Equal(("not supported", 21), Error(Counter + "retry 2 {\n    retry 2 {\n        print(c.Add(1))\n    } else {\n        print(0)\n    }\n} else {\n    print(0)\n}\n"));

        // a template of the file that ends in a use of `retry` is checked where it is declared, that use read as a use as a statement, whose
        // `loop` takes a body with no value (J2, C11; record section 9, the owner, 2026-12-03, issue 39, comment 7372015498, QB1, "As a
        // statement"), and a message its own code sends through `Ping` is refused there, at its line in the template, 21, once, with a use
        // or none, and at no use (the same comment, QB2, "Declaration, once")
        const string twice = "keyword twice <detached block job> {\n    retry 2 {\n        print(Ping())\n        job\n    } else {\n        print(0)\n    }\n}\n\n";
        const string ping = "\nint Ping() {\n    d = spawn Counter()\n    return d.Add(1)\n}\n\nprint(c.Add(1))\n";
        Assert.Equal([("not supported", 21)], Refusals(Counter + twice + "twice {\n    print(1)\n}\n\ntwice {\n    print(2)\n}\n" + ping));
        Assert.Equal([("not supported", 21)], Refusals(Counter + twice + "print(1)\n" + ping));

        // a message that a block a use writes sends is the use's, at its line, 28, where the template's own code sends none
        const string quiet = "keyword twice <detached block job> {\n    retry 2 {\n        job\n    } else {\n        print(0)\n    }\n}\n\n";
        Assert.Equal([("not supported", 28)], Refusals(Counter + quiet + "twice {\n    print(c.Add(1))\n}\n"));

        // the positive control: neither the template's code nor the use's block sends a message
        Assert.Empty(Refusals(Counter + quiet + "twice {\n    print(1)\n}\nprint(c.Add(1))\n"));

        // a keyword of the file whose template holds no use of `retry`, its code standing in the body of one: no declaration reads that
        // use, so the message is the use's, at the line of the keyword's use, 25 at the top level and 26 in a template, where it is that
        // template's declaration's (QB2)
        const string plain = "keyword k <block body> {\n    print(Ping())\n    body\n}\n\n";
        Assert.Equal([("not supported", 25)], Refusals(Counter + plain + "retry 2 {\n    k {\n        print(1)\n    }\n} else {\n    print(0)\n}\n" + ping));
        Assert.Equal([("not supported", 26)], Refusals(Counter + plain + "keyword t <detached block job> {\n    retry 2 {\n        k {\n            job\n        }\n    } else {\n        print(0)\n    }\n}\n\nt {\n    print(1)\n}\n" + ping));

        // a template of `std/` in the body: the use of `every` in the body of `retry` is refused once, J15's refusal of its place, and the
        // code of `every`'s template, which sends its job a message, adds no second refusal
        Assert.Equal([("not supported", 20)], Refusals(Counter + "retry 2 {\n    every 1h {\n        print(1)\n    }\n} else {\n    print(0)\n}\n\nprint(c.Add(1))\n"));

        // a keyword of the file used in another's template: the message of the inner template's own code is its declaration's alone, 21,
        // with a use of the outer keyword or none, and one the outer template writes into the inner's block is the outer's, 29 (QB2)
        const string outer = "keyword kk <detached block job> {\n    twice {\n        job\n    }\n}\n\n";
        Assert.Equal([("not supported", 21)], Refusals(Counter + twice + outer + "kk {\n    print(1)\n}\n" + ping));
        Assert.Equal([("not supported", 21)], Refusals(Counter + twice + outer + ping));
        Assert.Equal([("not supported", 29)], Refusals(Counter + quiet + "keyword kk <detached block job> {\n    twice {\n        print(Ping())\n        job\n    }\n}\n\nkk {\n    print(1)\n}\n" + ping));

        List<(string, int)> Refusals(string program) =>
            [.. Compile(program).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line))];
    }

    [Theory]
    [InlineData("(retry 2 { Bump(c) } else { 0 })[0] = 1\n", "not supported", 19)]
    [InlineData("mut xs = [1, 2]\nSet(mut xs[retry 2 { Bump(c) } else { 0 }])\nprint(xs[0])\n\nvoid Set(mut int x) {\n    x = 1\n}\n", "not supported", 20)]
    [InlineData("print(c.Add(1))\n\nnaked void F() {\n    print(retry 2 { Bump(spawn Counter()) } else { 0 })\n}\n", "naked-body", 22)]
    [InlineData("raw {\n    asm(\"mov {x}, {x}\", x = bad(reg) retry 2 { Bump(c) } else { 0 })\n}\n", "asm-operand", 20)]
    [InlineData("print(c.Add(1))\n\nstatic mut int s = 1\nstatic mut int s = retry 2 { Bump(spawn Counter()) } else { 0 }\n", "redeclared", 22)]
    [InlineData("print(c.Add(1))\n\nstatic mut int s = 1\nstatic mut int t = retry 2 { s + Bump(spawn Counter()) } else { 0 }\n", "static-state", 22)]
    [InlineData("mut int v = 1\nraw {\n    int* q = &v\n    int* r = &(q + retry 2 { Bump(c) } else { 0 })[0]\n    print(*r)\n}\n", "not supported", 22)]
    [InlineData("if true {\n    int F() {\n        return retry 2 { Bump(c) } else { 0 }\n    }\n}\n", "not supported", 20)]
    [InlineData("if true {\n    class K {\n        int F() => retry 2 { Bump(c) } else { 0 }\n    }\n}\n", "not supported", 20)]
    [InlineData("data User(List<int> Items)\n\nUser? Find() => null\n\nprint(Find()?.Items[retry 2 { Bump(c) } else { 0 }])\n", "not supported", 23)]
    [InlineData("keyword pick <int n> {\n    n + c.Add(0)\n}\n\nx = pick retry 2 { Bump(c) } else { 0 }\nprint(x)\n", "unknown-name", 20)]
    public void A_use_of_retry_read_where_what_it_reports_is_dropped_is_no_use_the_walk_for_messages_reads(string use, string id, int line)
    {
        // E1, J14: a use read where its reader drops what the read reports, the reader deciding it before the read or after it, reports
        // nothing of itself, so that the walk for messages reads no body of it and the reader's own error stands alone; the readers that
        // decide it before the read: a function and a type declared inside a block (F1, F6), the loose read of an index after `?.` (N5)
        // and a use as an expression of a keyword whose template names a variable of the file (J7)
        var diagnostics = Compile(Counter + use, ["keywords", "raw"]).Diagnostics;
        var errors = diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).ToList();
        Assert.True(errors.Count == 1, string.Join("; ", diagnostics.Sorted));
        Assert.Equal((id, line), (errors[0].IsNotSupported ? "not supported" : errors[0].Id, errors[0].Line));
    }

    [Fact]
    public void A_use_of_retry_in_a_field_initializer_the_build_folds_is_refused_once_at_the_initializer()
    {
        // J12, D16, E1, J14: the fold of a `data` value's body reads a copy of each field's initializer with what that reading reports
        // dropped, so that the copy's use of `retry` is no use the walk for messages reads: the message of its body is `not supported` once,
        // at the initializer's line 22, beside the entry the fold leaves to run time, `keyword-entry-value` at the use of line 31
        const string program = "print(c.Add(1))\n\ndata N(int X) {\n    int Twice = retry 2 { Bump(spawn Counter()) } else { 0 }\n}\n\n"
            + "keyword num <int n> into nums {\n    N(n)\n}\n\nList<N> nums\n\nnum 3\n\nprint(nums.Count)\n";
        var errors = Compile(Counter + program).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported)
            .Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line)).OrderBy(e => e.Line).ToList();
        Assert.Equal(new[] { ("not supported", 22), ("keyword-entry-value", 31) }, errors);
    }

    [Fact]
    public void A_use_of_retry_in_a_function_that_reads_its_type_is_refused_in_its_copies_alone()
    {
        // E1, J14 with T33, T34: the text of a function that reads `T.Fields` is read for its loops with what that reports dropped, so
        // that a function no call copies reports nothing, and a copy's use is refused at its body's call, line 26
        const string show = "print(c.Add(1))\n\nint Show<T>(T value) {\n    for f in T.Fields {\n        print(f.Name)\n    }\n\n    return retry 2 { Bump(spawn Counter()) } else { 0 }\n}\n";
        Assert.DoesNotContain(Compile(Counter + show).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("not supported", 26), Error(Counter + show + "\ndata P(int X)\n\nprint(Show(P(1)))\n"));
    }

    [Fact]
    public void A_call_of_a_lambda_value_in_the_body_of_retry_is_not_supported()
    {
        // J14: the walk for messages reads no lambda value, so that a call of one in the body is `not supported` at the call, line 21 (the
        // owner, 2026-12-02, issue 39, comment 7355261565, "Refuse the call"), and so is one in a function of the file the body calls
        // (`Run`, line 20; assumed: the build's reading, parked for the owner in issue 39, comment 7364469763), and a lambda value that is
        // no literal passed to a call of `std/` or of the build, which calls it (assumed: the build's reading of the call of `std/` or of
        // the build)
        const string functions = "\nint Run(() => int f) => f()\n\nvoid Keep(() => int f) {\n}\n\nprint(c.Add(1))\n";
        Assert.Equal(("not supported", 21), Error(Counter + "retry 2 {\n    f = () => 1\n    print(f())\n} else {\n    print(0)\n}\n" + functions));
        Assert.Equal(("not supported", 20), Error(Counter + "retry 2 {\n    print(Run(() => 1))\n} else {\n    print(0)\n}\n" + functions));
        Assert.Equal(("not supported", 21), Error(Counter + "retry 2 {\n    f = (int x) => x + 1\n    print([1, 2].Select(f).Count)\n} else {\n    print(0)\n}\n" + functions));

        // the positive controls: a lambda literal that sends, only defined and passed to a function that does not call it, and a literal
        // that sends nothing, passed to a call of the build
        Assert.DoesNotContain(Compile(Counter + "retry 2 {\n    f = () => c.Add(1)\n    Keep(f)\n    print(1)\n} else {\n    print(0)\n}\n" + functions).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.DoesNotContain(Compile(Counter + "retry 2 {\n    print([1, 2].Select(x => x + 1).Count)\n} else {\n    print(0)\n}\n" + functions).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
    }

    [Fact]
    public void An_error_of_the_body_of_retry_is_reported_once_and_a_jump_out_of_it_is_keyword_jump()
    {
        // J4, J14: the template runs the body in two `attempt`s, and its error is one error at its line (E1); the body is a detached
        // block, whose `return` is `keyword-jump` (J6; Q24 (a) of comment 7240123573)
        Assert.Equal(("unknown-name", 2), Error("retry 2 {\n    print(nope)\n} else {\n    print(0)\n}\n"));
        Assert.Equal(("keyword-jump", 3), Error("int F() {\n    x = retry 2 {\n        return 5\n    } else {\n        6\n    }\n\n    return x\n}\n\nprint(F())\n"));

        // what the copy reports again is dropped, and no more: the two errors of one line of the body, one for each `nope` (V10), stay two,
        // as outside a use
        static List<(string, int)> Errors(Compilation c) => c.Diagnostics.Sorted.Where(d => d.IsError).Select(d => (d.Id, d.Line)).ToList();
        Assert.Equal([(ErrorIds.UnknownName, 2), (ErrorIds.UnknownName, 2)], Errors(Compile("x = 1\nprint(nope + nope)\nprint(x)\n")));
        Assert.Equal([(ErrorIds.UnknownName, 2), (ErrorIds.UnknownName, 2)], Errors(Compile("retry 2 {\n    print(nope + nope)\n} else {\n    print(0)\n}\n")));

        // a syntax error in the body or the fallback is the developer's file's, one error at its line (E1)
        foreach (var (program, line) in new[] { ("print(0)\nretry 2 {\n    print(1 +)\n} else {\n    print(2)\n}\n", 3), ("print(0)\nretry 2 {\n    print(1)\n} else {\n    print(2 +)\n}\n", 5) })
        {
            var syntax = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError);
            Assert.Equal((ErrorIds.Syntax, line), (syntax.Id, syntax.Line));
        }
    }

    [Fact]
    public void A_jump_out_of_the_fallback_of_retry_is_keyword_jump()
    {
        // J6, J14: the fallback is a detached block too, so that a `return`, `break` or `continue` that would leave it is `keyword-jump` at
        // the jump, as one in the body is (the owner, 2026-12-02, issue 39, comment 7355261565, Q24 (a) of comment 7240123573)
        Assert.Equal(("keyword-jump", 5), Error("int F() {\n    x = retry 2 {\n        1\n    } else {\n        return 6\n    }\n\n    return x\n}\n\nprint(F())\n"));
        Assert.Equal(("keyword-jump", 5), Error("for i in [1, 2] {\n    retry 2 {\n        print(i)\n    } else {\n        break\n    }\n}\n"));
        Assert.Equal(("keyword-jump", 5), Error("for i in [1, 2] {\n    retry 2 {\n        print(i)\n    } else {\n        continue\n    }\n}\n"));

        // the positive control: a `break` of a loop inside the fallback leaves no block
        Assert.Equal(["1"], Printed("retry 2 {\n    print(1)\n} else {\n    for i in [1, 2] {\n        break\n    }\n}\n", "keyword-retry-fallback-loop"));
    }

    [Fact]
    public void An_attempt_or_a_use_of_retry_in_the_fallback_of_retry_is_the_fallback_s()
    {
        // J4, J14: the checker finds the two `attempt`s of the template's `loop` by their place, so that an `attempt` the fallback holds,
        // or a use of `retry` there, is the fallback's code, run where the last run crashed, and no third `attempt` of the template
        Assert.Equal(["work 1", "work 1", "work 5", "50"], Printed(Flaky + "x = retry 2 {\n    Work(1)\n} else {\n    attempt {\n        Work(5)\n    } else {\n        Crashed => 0\n    }\n}\nprint(x)\n", "keyword-retry-fallback-attempt"));
        Assert.Equal(["work 1", "work 1", "work 4", "40"], Printed(Flaky + "retry 2 {\n    print(Work(1))\n} else {\n    retry 2 {\n        print(Work(4))\n    } else {\n        print(0)\n    }\n}\n", "keyword-retry-fallback-retry"));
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
    [InlineData("every(3)", 1)]
    [InlineData("every 5min\n", 1)]
    [InlineData("every 5min\ncatchup = 1\nprint(catchup)\n", 1)]
    [InlineData("every 5min per {\n}\n", 1)]
    public void A_use_of_every_without_its_block_or_with_another_word_after_per_matches_no_pattern(string program, int line)
    {
        // J9, J15: a use of `every` that lacks its block is `keyword-no-match`, as a use of `retry` is (assumed: R3 of comment 7342498754,
        // read for `every` as for `retry`), a word of a form of section 10 on a line of its own among it; and `per` with no `node` is, since
        // `per node` is fixed words of the pattern (record section 10, the owner, 2026-12-02, issue 667, comment 7350292767, E11)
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
    [InlineData("x = retry + 1\nprint(x)\n", "reserved-word", 1)]
    [InlineData("x = retry == 1\nprint(x)\n", "reserved-word", 1)]
    [InlineData("x = retry\nprint(x)\n", "reserved-word", 1)]
    [InlineData("print(every)\n", "reserved-word", 1)]
    [InlineData("x = retry - 1\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("x = retry * 2\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("x = retry(3)\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("x = retry {\n    1\n}\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("n = 3\nx = retry n\nprint(x)\n", "keyword-no-match", 2)]
    [InlineData("x = retry true\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("x = retry if\nprint(x)\n", "syntax", 1)]
    [InlineData("x = retry 3\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("x = retry [1]\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("b = true\nx = retry !b\nprint(x)\n", "keyword-no-match", 2)]
    [InlineData("x = retry ~1\nprint(x)\n", "keyword-no-match", 1)]
    [InlineData("n = 3\nx = retry &n\nprint(x)\n", "keyword-no-match", 2)]
    public void A_use_of_a_word_of_std_starts_where_the_token_after_it_on_its_line_can_start_an_expression(string program, string id, int line)
    {
        // J3: where an expression stands, a use starts where the token after the word on its line is `{` or one that can start an
        // expression, a name, a core word, a literal, `(`, `[` or one of the prefix operators `-`, `!`, `~`, `*` and `&`, a row each, so
        // that such a use that lacks its parts is `keyword-no-match` (R3 of comment 7342498754), and one whose value does not parse, `if`
        // with no condition, is that value's `syntax`; after any other token, an infix operator
        // such as `+` or `==` among them, and at the line's end or `)`, no use starts and the word stands as a name, `reserved-word` at its
        // line (J9) (record section 9, the owner, 2026-12-04, issue 39, comment 7406616704, Q12 of the product pass, comment 7394845821,
        // read in comment 7396567255, "The build's list", against `-` starting no use, the product pass's default)
        Assert.Equal((id, line), Error(program));
    }

    [Theory]
    [InlineData("keyword if <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    [InlineData("keyword within <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    [InlineData("keyword parallel <block body> {\n    body\n}\n", "keyword-redefined", 1)]
    // `allow`, the word of the mark that silences a lint (E5), stands where a statement starts, so it is a word of a form
    [InlineData("keyword allow <block body> {\n    body\n}\n", "keyword-redefined", 1)]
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
    [InlineData("keyword twice [times <int n>] <int m> {\n    print(n + m)\n}\n", "syntax", 1)]
    [InlineData("keyword twice [times <int n> else <block b>] {\n    print(n)\n    b\n}\n", "syntax", 1)]
    [InlineData("keyword twice [times <int n> <int m>] {\n    print(n + m)\n}\n", "syntax", 1)]
    [InlineData("keyword twice <int n> <block body> {\n    n = 2\n    print(n)\n    body\n}\n\ntwice 1 {\n}\n", "assign-immutable", 2)]
    public void A_declaration_is_held_to_its_rules(string program, string id, int line)
    {
        // J9: no core word, no word of a form or of a keyword of `std/` (Q25 (a)), no keyword twice; J2: every slot named in the template,
        // a block slot alone on its line, an end for each expression slot, an optional part that starts with a word, and a use of a
        // keyword whose pattern was not read passed over (E1), an expression slot of an optional part ended in its part or past it (issue
        // 713, comment 7383735208, Q9 (a); assumed: the build's reading); J6: a plain block slot in an `attempt` of the template (Q24 (a)), and in a
        // lambda or a function of the template (assumed in record section 9 for both: the build's reading of Q3, comment 7229762585); J8: a keyword in its own template; J1: the top level; J2: a repeated part
        // and an optional part inside another are not supported by this build; J5: an expression slot's variable is declared
        // without `mut`, so the template cannot assign it (V7), at the line of the template that assigns it, which the check at the
        // declaration finds (J4; record section 9, the owner, 2026-12-02, issue 39, comment 7352165437, "The declaration's, once")
        Assert.Equal((id, line), Error(program));
    }

    [Fact]
    public void An_error_of_the_template_s_own_code_names_the_template_s_name_as_the_template_wrote_it()
    {
        // J7, record section 9, rule 4: the error points at what the developer wrote, `n`, and not at the name the expansion took for it.
        // The words are the checker's text of V7, `assign-immutable` in `Checker.cs`, which the summary of `Diagnostics.Items` gives as
        // rule 4's example; `n_1` is written out, the name that summary gives and the one fresh name the template's one name `n` takes,
        // so that the expectation is no name the code under test builds (issue 39, comment 7247942978). The check at the declaration finds
        // it, at the template's line, and the use reports nothing more (J4; record section 9, the owner, 2026-12-02, issue 39, comment
        // 7352165437, "The declaration's, once")
        const string program = "keyword twice <int n> <block body> {\n    n = 2\n    print(n)\n    body\n}\n\ntwice 1 {\n}\n";
        var diagnostics = Compile(program).Diagnostics;
        var error = Assert.Single(diagnostics.Items, d => d.IsError);
        Assert.Equal((ErrorIds.AssignImmutable, 2), (error.Id, error.Line));
        Assert.Contains("`n` was declared without `mut`", error.Message, StringComparison.Ordinal);
        Assert.Contains("n_1", diagnostics.Taken); // the fresh name of the slot's variable, written out and not read from the expansion
        Assert.DoesNotContain("n_1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_use_after_a_move_in_a_template_is_one_error()
    {
        // E1 with J7: the error names the template's `cart`, so the bag gives a copy of it, and the checker still finds the diagnostic it
        // added among the bag's to keep the first of the two reads alone (`DiagnosticBag.Holds`); the check at the declaration finds it, at
        // the template's line, and the use reports nothing more (J4; record section 9, the owner, 2026-12-02, issue 39, comment
        // 7352165437, "The declaration's, once")
        const string program = "class Cart(mut int Items)\n\nactor Shop {\n    pub void Add(Cart c) {\n        print(c.Items)\n    }\n}\n\n"
            + "keyword shop {\n    cart = Cart(1)\n    s = spawn Shop()\n    s.Add(move cart)\n    print(cart.Items)\n    print(cart.Items)\n}\n\nshop\n";
        Assert.Equal(("used-after-move", 13), Error(program));
    }

    [Theory]
    [InlineData("keyword show {\n    print(x)\n}\n\nfor x in [1, 2] {\n    show\n}\n", 2)]
    [InlineData("keyword show {\n    print(n)\n}\n\nvoid F(int n) {\n    show\n}\n\nF(1)\n", 2)]
    [InlineData("x = 1\nprint(x)\n\nkeyword show {\n    print(x)\n}\n\nshow\n", 5)]
    [InlineData("x = 1\nprint(x)\n\nkeyword show {\n    print(x)\n}\n\nvoid F() {\n    show\n}\n\nF()\n", 5)]
    public void A_template_reads_no_variable_of_the_file_or_around_its_use(string program, int line)
    {
        // J7: a name the template reads and does not declare is a function or a type of the file (record section 9, the owner, 2026-11-28,
        // issue 667, comment 7240123573, Q26 (a)): a variable around the use that it names is no capture but `unknown-name`, and a variable
        // of the file is `unknown-name` at the declaration; each at the line where the template writes it, the first found by the check at
        // the declaration (J2, J4; the owner, 2026-12-02, issue 39, comment 7352165437, "The declaration's, once"), each use of that
        // keyword reporting nothing more (E1)
        Assert.Equal(("unknown-name", line), Error(program));
    }

    [Fact]
    public void A_template_reads_a_function_of_the_file()
    {
        // J7: the control: a function's name is the one name a template reads that it does not declare, and no variable takes it (V9)
        Assert.Equal(["2"], Printed("int Two() => 2\n\nkeyword show {\n    print(Two())\n}\n\nshow\n", "keyword-function"));
    }

    /// <summary>J2: a keyword whose pattern holds the quoted tokens <c>"["</c> and <c>"]"</c>, on lines 1 to 4, the program's own lines from 5.</summary>
    private const string Index = """
        keyword index "[" <int i> "]" <block body> {
            print(i * 2)
            body
        }

        """;

    [Fact]
    public void A_quoted_token_of_a_pattern_is_matched_against_the_token_a_use_writes_bare()
    {
        // J2, J3: a string of the pattern holds one token, which a use writes bare, in the row of the pattern and in an optional part, as
        // Rust's `macro_rules!` matches the tokens its matcher writes (record section 9, the owner, 2026-12-03, issue 713, comment 7384769342,
        // Q10); a quoted word is the fixed word (assumed: issue 713, Q31, comment 7399211727, default (a)), and `","` after an expression slot
        // ends it, as no expression goes on with it (the owner, 2026-12-04, issue 713, comment 7406714338, Q49), and so does `"("` after a
        // fixed word that ends the slot, the control of comment 7400952134's `call 1 (2)`
        var program = Index + """
            keyword run <int n> "times" <block body> {
                mut k = 0
                while k < n {
                    body
                    k = k + 1
                }
            }

            keyword pair <int a> "," <int b> {
                print(a + b)
            }

            keyword call <int a> and "(" <int b> ")" {
                print(a * b)
            }

            void at(int i) {
                print("at {i}")
            }

            keyword pick <block body> [at "[" <int i> "]"] {
                body
                [at(i)]
            }

            index [3] {
                print("x")
            }

            run 2 times {
                print("r")
            }

            pair 1, 2
            call 4 and (5)
            pick {
                print("a")
            } at [4]

            pick {
                print("b")
            }

            """;
        Assert.Equal(["6", "x", "r", "r", "3", "20", "a", "at 4", "b"], Printed(program, "keyword-quoted"));
    }

    [Theory]
    [InlineData("keyword at \"\" <block body> {\n    body\n}\n", 1, "and \"\" holds none: write the token a use writes")]
    [InlineData("keyword at \"[ ]\" <block body> {\n    body\n}\n", 1, "and \"[ ]\" holds more: write one quoted token for each")]
    [InlineData("keyword at \"{1}\" <block body> {\n    body\n}\n", 1, "holds more: write one quoted token for each")]
    [InlineData("keyword pair <int a> \"[\" <int b> \"]\" {\n    print(a + b)\n}\n", 1, "the quoted token \"[\" after the expression slot `a` goes on from an expression as an index")]
    [InlineData("keyword pair <bool a> \"else\" <block b> {\n    print(a)\n    b\n}\n", 1, "the fixed word `else` after the expression slot `a`")]
    [InlineData("keyword pick <block body> [\"[\" <int i> \"]\"] {\n    body\n    [print(i)]\n}\n", 1, "the quoted token \"[\" is none: write a word before it")]
    [InlineData("keyword pick <block body> [at \"\"] {\n    body\n}\n", 1, "and \"\" holds none: write the token a use writes")]
    [InlineData("keyword pick <block body> [at <int i> \"[\" <int j> \"]\"] {\n    body\n}\n", 1, "the quoted token \"[\" after the expression slot `i` goes on from an expression as an index")]
    [InlineData("keyword call <int a> \"(\" <int b> \")\" {\n    print(a + b)\n}\n\ncall 1 (2)\n", 1, "the quoted token \"(\" after the expression slot `a` goes on from an expression as a call")]
    [InlineData("keyword call <int a> \".\" <int b> {\n    print(a + b)\n}\n\ncall 1 . 2\n", 1, "the quoted token \".\" after the expression slot `a` goes on from an expression as a member")]
    public void A_quoted_token_is_held_to_its_rules_at_the_declaration(string program, int line, string text)
    {
        // J2: a string that holds no token of the language or more than one, a hole among them, is `syntax` at the declaration (assumed: the
        // defaults of issue 713, comment 7384769342); `"["` right after an expression slot would go on from its expression, `syntax` as `else`
        // is there, and `"else"` is that `else` (the second default of that comment; assumed: issue 713, Q31 and Q33, comment 7399211727); an
        // optional part starts with a word and no quoted token (the owner, 2026-12-04, issue 713, comment 7406714338, Q30, "No, a part starts
        // with a word"); each text says what to write, and the refusals hold inside an optional part too; the probes of comment 7400952134,
        // `call 1 (2)` and its `"."`, whose uses were `keyword-no-match` and `syntax` before Q49, refused at the declaration, the use
        // reporting nothing more (E1)
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", line), (error.Id, error.Line));
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("(", "as a call")]
    [InlineData(".", "as a member")]
    [InlineData("?.", "as a member")]
    [InlineData("[", "as an index")]
    [InlineData("?", "as `c ? a : b`")]
    [InlineData("??", "as an operator")]
    [InlineData("||", "as an operator")]
    [InlineData("&&", "as an operator")]
    [InlineData("|", "as an operator")]
    [InlineData("^", "as an operator")]
    [InlineData("&", "as an operator")]
    [InlineData("==", "as an operator")]
    [InlineData("!=", "as an operator")]
    [InlineData("<", "as an operator")]
    [InlineData("<=", "as an operator")]
    [InlineData(">", "as an operator")]
    [InlineData(">=", "as an operator")]
    [InlineData("..", "as an operator")]
    [InlineData("..<", "as an operator")]
    [InlineData("<<", "as an operator")]
    [InlineData(">>", "as an operator")]
    [InlineData("+", "as an operator")]
    [InlineData("-", "as an operator")]
    [InlineData("+%", "as an operator")]
    [InlineData("-%", "as an operator")]
    [InlineData("*", "as an operator")]
    [InlineData("/", "as an operator")]
    [InlineData("%", "as an operator")]
    [InlineData("*%", "as an operator")]
    public void A_quoted_token_that_goes_on_from_an_expression_ends_no_expression_slot(string token, string how)
    {
        // J2: the list of what ends no expression slot takes every token that goes on from an expression, `(`, `.`, `?.`, `[` and each
        // binary operator, `??` among them, each `syntax` at the declaration (the owner, 2026-12-04, issue 713, comment 7406714338, Q49, "J2's
        // list takes every token that continues an expression"), and `?`, which goes on as `c ? a : b` (assumed: the build's reading of Q49),
        // with the text Q33 gave `"["` (assumed: issue 713, Q33, comment 7399211727); a row for each token; the controls, `","` after an
        // expression slot and `"("` after a fixed word, build in A_quoted_token_of_a_pattern_is_matched_against_the_token_a_use_writes_bare
        var error = Assert.Single(Compile($"keyword glue <int a> \"{token}\" <int b> {{\n    print(a + b)\n}}\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 1), (error.Id, error.Line));
        Assert.Equal($"the quoted token \"{token}\" after the expression slot `a` goes on from an expression {how}, so the slot would not end there: put a fixed word between them (J2)", error.Message);
    }

    [Theory]
    [InlineData("index \"[\" 3 \"]\" {\n}\n", "the token `[` was expected, and `\"[\"` stands there")]
    [InlineData("index (3) {\n}\n", "the token `[` was expected, and `(` stands there")]
    [InlineData("index [3 {\n}\n", "the token `]` was expected, and `{` stands there")]
    public void A_use_that_does_not_write_a_quoted_token_bare_matches_no_pattern(string use, string text)
    {
        // J3: the token in quotes is a string and no `[`, and another token is no `[` either: the use leaves the pattern there, at its line
        // (record section 9, Q16 (a); the owner, 2026-12-03, issue 713, comment 7384769342, Q10)
        var error = Assert.Single(Compile(Index + use).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("keyword-no-match", 5), (error.Id, error.Line));
        Assert.Contains(text, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_slot_the_template_reads_reads_what_the_use_s_name_names_where_the_use_stands()
    {
        // J7: a name slot that the template reads and does not declare reads what the use's name names where the use stands, as Rust's
        // `$c:ident` resolves where the macro is called (record section 9, the owner, 2026-12-03, issue 713, comment 7384769342, Q11), an
        // actor among them: the name of a `per node` actor and a variable that holds an actor (the owner, 2026-12-04, issue 713, comment
        // 7406714338, Q35, "Whatever an expression reads"); the corpus case `keywords/name-slot-read.kz` runs a variable, a parameter, a function, a read in a lambda and a use
        // that gives the name of the template's own variable
        var actors = "actor Counter per node {\n    mut int count = 0\n\n    pub void Add(int n) {\n        count = count + n\n    }\n\n    pub int Get() => count\n}\n\n"
            + "actor Box {\n    pub int Get() => 4\n}\n\nkeyword tally <name c> {\n    c.Add(2)\n    print(c.Get())\n}\n\nkeyword ask <name b> {\n    print(b.Get())\n}\n\n"
            + "tally Counter\ntally Counter\nbox = spawn Box()\nask box\n";
        Assert.Equal(["2", "4", "4"], Printed(actors, "keyword-read-actor"));

        // the control: a template that declares its name slot first, `c = 0`, gives its own variable the use's name, which a read reads
        // (Q6; the owner, 2026-12-04, issue 713, comment 7406714338, Q32, "From the template", and Q51, "The order rule, kept")
        Assert.Equal(["0", "1"], Printed("keyword show <name c> <block body> {\n    c = 0\n    print(c)\n    body\n}\n\nshow y {\n    print(y + 1)\n}\n", "keyword-read-declared"));
    }

    [Fact]
    public void A_name_a_use_gives_a_name_slot_the_template_reads_that_names_nothing_is_unknown_name_at_the_use_naming_the_slot()
    {
        // J7, V10: one error, at the use, for the two reads of the template, its text V10's with the slot's (the owner, 2026-12-03, issue 713,
        // comment 7384769342, Q11; assumed: issue 713, Q37, comment 7399211727); the control is
        // A_name_slot_the_template_reads_reads_what_the_use_s_name_names_where_the_use_stands
        var error = Assert.Single(Compile("keyword show <name c> {\n    print(c)\n    print(c + 1)\n}\n\nshow missing\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("unknown-name", 6), (error.Id, error.Line));
        Assert.Equal("no `missing` is visible where this use of `show` stands, the name it gives the slot `c`, which its template reads: declare `missing` before the use (J7, V10)", error.Message);

        // a call of the name, the other place the checker reads a name that names nothing
        var called = Assert.Single(Compile("keyword call <name f> {\n    print(f(6))\n}\n\ncall Missing\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("unknown-name", 5), (called.Id, called.Line));
        Assert.Contains("the slot `f`", called.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_template_that_assigns_a_name_slot_it_reads_is_syntax_at_its_declaration()
    {
        // J7: `c = 1` after a read of `c` assigns the use's name, which the template reads and does not declare, `syntax` at its line in the
        // template (the owner, 2026-12-04, issue 713, comment 7406714338, Q34, "No, `syntax` at the declaration"); the control is the
        // template that declares `c` before its read,
        // in A_name_slot_the_template_reads_reads_what_the_use_s_name_names_where_the_use_stands
        var error = Assert.Single(Compile("keyword bump <name c> {\n    print(c)\n    c = 1\n}\n\nmut x = 7\nbump x\nprint(x)\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 3), (error.Id, error.Line));
        Assert.Contains("assigns `c`, a name slot it reads and does not declare", error.Message, StringComparison.Ordinal);

        // the owner, 2026-12-08, issue 39, comment 7521864534: an assignment to an item or to a field through the slot and the slot
        // handed to a `mut` parameter are `syntax` at their line in the template, as `c = 1` is; the control of each reads the slot
        // at the same place and builds
        foreach (var (line, change, read, use) in new[]
        {
            (2, "c[0] = 1", "print(c[0])", "mut x = [7]\nbump x\n"),
            (2, "c.N = 1", "print(c.N)", "class Box(mut int N)\n\nmut x = Box(7)\nbump x\n"),
            (6, "Fill(mut c)", "print(c)", "mut x = 7\nbump x\n"),
        })
        {
            var head = line == 6 ? "void Fill(mut int n) {\n    n = 1\n}\n\n" : "";
            var through = Assert.Single(Compile(head + "keyword bump <name c> {\n    " + change + "\n}\n\n" + use).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
            Assert.Equal(("syntax", line), (through.Id, through.Line));
            Assert.Contains("`c`, a name slot it reads and does not declare", through.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Compile(head + "keyword bump <name c> {\n    " + read + "\n}\n\n" + use).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        }
    }

    [Fact]
    public void A_template_that_calls_a_changing_method_through_a_name_slot_it_reads_is_syntax_at_its_line_once_a_use_shows_it()
    {
        // J7: a call of a method that changes the value it is called on (M5), through a name slot the template reads, changes the use's
        // variable, `syntax` at the call's line in the template, which the checker reports where a use's expansion shows the call, once for
        // the template whatever the count of its uses (the owner, 2026-12-09, issue 39, comment 7543506745, Q-A2, "Checker, at first use
        // (Recommended)"; assumed: the line); the two uses stand on lines 7 and 9, and the text names the first
        const string Push = "keyword push <name c> {\n    print(c.Count)\n    c.Add(1)\n}\n\n";
        var error = Assert.Single(Compile(Push + "mut xs = [7]\npush xs\nmut ys = [8]\npush ys\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 3), (error.Id, error.Line));
        Assert.Contains("`Add` changes the list it is called on, as the use of `push` at line 7 shows", error.Message, StringComparison.Ordinal);

        // the cost the answer names: a template no use of which shows the call stays unreported
        Assert.DoesNotContain(Compile(Push + "mut xs = [7]\nprint(xs)\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);

        // the control: a call through the same slot of a method that changes nothing builds and runs
        Assert.Equal(["1", "0"], Printed("keyword find <name c> {\n    print(c.Count)\n    print(c.IndexOf(7))\n}\n\nxs = [7]\nfind xs\n", "keyword-read-call"));

        // a variable declared without `mut` is the template's error too, and no `mut-required` at the use follows it (E1)
        var plain = Assert.Single(Compile(Push + "xs = [7]\npush xs\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 3), (plain.Id, plain.Line));

        // a `mut` method of a `data` type, and a list reached through a field of the use's name, at the line of each call
        var data = Assert.Single(Compile("data Counter(int Start) {\n    pub mut int Count = Start\n\n    pub mut void Increment() {\n        Count = Count + 1\n    }\n}\n\nkeyword bump <name c> {\n    c.Increment()\n}\n\nmut n = Counter(5)\nbump n\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 10), (data.Id, data.Line));
        var field = Assert.Single(Compile("class Box(mut List<int> Items)\n\nkeyword grow <name c> {\n    c.Items.Add(1)\n}\n\nb = Box([7])\ngrow b\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 4), (field.Id, field.Line));

        // the code around the use is the use's own: a block and a value the use gives change the use's variable as any code does, on the
        // use's line too
        Assert.Equal(["2", "2", "3"], Printed("keyword twice <name c> by <int n> <block body> {\n    print(c.Count)\n    body\n    print(n)\n}\n\nint Grow(mut List<int> l) {\n    l.Add(1)\n    return l.Count\n}\n\nmut xs = [7]\ntwice xs by Grow(mut xs) { xs.Add(1) }\nprint(xs.Count)\n", "keyword-read-around"));
    }

    /// <summary>J7: a keyword whose optional part <c>note</c> holds a name slot that the template reads, on lines 1 to 12, a function of the file named by the part's word.</summary>
    private const string Note = """
        void note(int v) {
            print("note {v}")
        }

        keyword show <int n> [note <name c>] {
            print(n)
            [note(c)]
        }

        x = 5
        y = 7

        """;

    [Fact]
    public void A_name_slot_of_an_optional_part_that_the_template_reads_is_read_where_the_use_writes_the_part()
    {
        // J2, J7: the slot reads what the use's name names where the use writes the part, inside the group of its part, and a use that leaves
        // the part out runs nothing of the group (the owner, 2026-12-04, issue 713, comment 7406714338, Q50, "Read where the use gives the
        // part"); the probe of the build before it said `not supported` at the slot's line
        Assert.Equal(["1", "note 5", "2", "3", "note 7"], Printed(Note + "show 1 note x\nshow 2\nshow 3 note y\n", "keyword-optional-read"));
    }

    [Fact]
    public void A_name_slot_of_an_optional_part_read_outside_its_group_is_unknown_name_at_the_declaration()
    {
        // J2, J7: read outside the group of its part, the slot names nothing where a use leaves the part out, the error an expression slot of
        // a left-out part has: `unknown-name` at its line in the template, once, its text naming the part, and the uses report nothing more
        // (the owner, 2026-12-04, issue 713, comment 7406714338, Q50; and 2026-12-03, comment 7385487426, Q12, "At the declaration"); the
        // control is A_name_slot_of_an_optional_part_that_the_template_reads_is_read_where_the_use_writes_the_part
        var error = Assert.Single(Compile("keyword show <int n> [note <name c>] {\n    print(n)\n    print(c)\n}\n\nx = 5\nshow 1 note x\nshow 2\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("unknown-name", 3), (error.Id, error.Line));
        Assert.Equal("`c` is a slot of the optional part `note`, which a use may leave out: read it inside a group of that part, `[note ...]` (J2, J5), where a use leaves out the part `note` (J2)", error.Message);
    }

    [Theory]
    [InlineData("void Run() {\n    mut x = 5\n    k x {\n        print(\"in\")\n    }\n    print(x)\n}\n\nRun()\n", 8)]
    [InlineData("void Run() {\n    x = 5\n    k x {\n        print(\"in\")\n    }\n    print(x)\n}\n\nRun()\n", 8)]
    [InlineData("void Run(int x) {\n    k x {\n        print(\"in\")\n    }\n}\n\nRun(5)\n", 7)]
    [InlineData("class Box(mut int x) {\n    pub void Run() {\n        k x {\n            print(\"in\")\n        }\n        print(x)\n    }\n}\n\nb = Box(5)\nb.Run()\n", 8)]
    public void A_name_a_use_gives_a_slot_its_template_declares_that_names_something_where_it_stands_is_redeclared_at_the_use(string uses, int line)
    {
        // J7, V9: the template's `c = 1` declares its slot `c`, and the use's `x` names a variable, a `mut` one and an immutable one, a
        // parameter or a field where the use stands: `redeclared` at the use, as C#'s `out var x` is CS0128 there, where the build assigned
        // that variable or field, or said `assign-immutable` (the owner, 2026-12-04, issue 713, comment 7406714338, Q52, "`redeclared` at the
        // use"); the reads after it report nothing more (E1); each use stands in a function or a method, since at the top level the use
        // declares the name at the top level (J17, Q54 of that comment), where a top-level variable's name is J17's `redeclared`
        var error = Assert.Single(Compile("keyword k <name c> <block body> {\n    c = 1\n    body\n}\n\n" + uses).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("redeclared", line), (error.Id, error.Line));
        Assert.Equal("`x` is visible already where this use of `k` stands, and its template declares the slot `c`, which takes that name: give a name that is not visible there (J7, V9)", error.Message);

        // the control: a name that names nothing where the use stands is the template's variable, which the use's block reads
        Assert.Equal(["1"], Printed("keyword k <name c> <block body> {\n    c = 1\n    body\n}\n\nk y {\n    print(y)\n}\n", "keyword-declared-slot"));
    }

    [Fact]
    public void A_use_on_one_line_keeps_its_block_s_own_assignment_apart_from_the_template_s_declaration()
    {
        // J7, V9: the block of a use written on one line stands before the template's `c = 1` here, and its own `x = "a"` assigns the
        // variable `x` of the code around the use, a `string` to an `int`, `type-mismatch` (T1): the template's declaration alone is
        // `redeclared` at the use, though both statements stand on the use's line; the use stands in a function, since at the top level
        // the use declares the name at the top level (J17), where a top-level variable's name is J17's `redeclared` alone
        const string program = "keyword k <name c> <block body> {\n    body\n    c = 1\n}\n\nvoid Run() {\n    mut x = 5\n    k x { x = \"a\" }\n    print(x)\n}\n\nRun()\n";
        var errors = Compile(program).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.Id, d.Line)).ToList();
        Assert.Equal([("type-mismatch", 8), ("redeclared", 8)], errors);
    }

    [Fact]
    public void A_name_slot_named_only_as_a_member_or_read_by_its_own_declaration_is_an_error_at_the_template()
    {
        // J2, J7: a name slot written only after `.` names a member and no slot, so the slot is named nowhere in the template, `syntax`
        // at the declaration; the control names it as a name too, and the member keeps its own name
        var member = Assert.Single(Compile("data Point(int c)\n\nkeyword show <name c> <Point p> {\n    print(p.c)\n}\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("syntax", 3), (member.Id, member.Line));
        Assert.Contains("the slot `c` is named nowhere in the template of `show`", member.Message, StringComparison.Ordinal);
        Assert.Equal(["1", "2"], Printed("data Point(int c)\n\nkeyword show <name c> <Point p> {\n    c = 2\n    print(p.c)\n    print(c)\n}\n\nshow total Point(1)\n", "keyword-slot-member"));

        // J7, V10: a declaration of the slot whose value reads the slot's own name reads a name that nothing declares, `unknown-name` at
        // the template's line and nothing more; the control's value reads no name
        var own = Assert.Single(Compile("keyword bind <name c> {\n    c = c + 1\n    print(c)\n}\n\nbind total\n").Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal(("unknown-name", 2), (own.Id, own.Line));
        Assert.Equal(["1"], Printed("keyword bind <name c> {\n    c = 1\n    print(c)\n}\n\nbind total\n", "keyword-slot-own-name"));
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

    [Fact]
    public void A_use_as_an_expression_past_64_levels_leaves_the_call_around_it_the_arguments_after_its_comma()
    {
        // J8, J11, E1: a use as an expression past the depth, in a call's parentheses, ends where its pattern does and stands as an empty
        // expansion, which reports nothing more, so that the arguments after its `,` stay the call's, as they stay for a use whose pattern
        // was not read (issue 39, comment 7306859015, "in the `deep` case too"): one error, `keyword-depth` at the use in the first template
        var program = Chain(64).Replace("keyword k63 {\n    print(1)\n}", "keyword k63 {\n    print(Sum(k64 1, 2))\n}", StringComparison.Ordinal)
            + "keyword k64 <int n> {\n    n\n}\n\nint Sum(int a, int b) => a + b\n";
        Assert.DoesNotContain("print(1)", program, StringComparison.Ordinal);
        Assert.Equal(("keyword-depth", 2), Error(program));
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
    [InlineData("List<Route> routes\n\ny = route \"/e\" to x => x\n\nprint(routes.Count)\n", "keyword-entry", 8)]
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
    [InlineData("keyword say <string n> into said {\n    print(n)\n}\n\nList<string> said\n\nprint(said.Count)\n", "keyword-place", 1)]
    [InlineData("keyword stage <string n> into stages {\n    s = n\n}\n\nList<string> stages\n", "keyword-place", 1)]
    [InlineData("keyword neg <int n> into nums {\n    -n\n}\n\nList<int> nums\n\nneg 3\n\nprint(nums.Count)\n", "keyword-entry-value", 7)]
    [InlineData("keyword page <string p> into paths {\n    \"/{p}\"\n}\n\nList<string> paths\n\npage \"a\"\n\nprint(paths.Count)\n", "keyword-entry-value", 7)]
    [InlineData("data P(int X)\n\nkeyword px <P p> into xs {\n    p.X\n}\n\nList<int> xs\n\npx P(1)\n\nprint(xs.Count)\n", "keyword-entry-value", 9)]
    [InlineData("int Double(int k) => k * 2\n\ndata N(int X) {\n    int Twice = Double(X)\n}\n\nkeyword num <int n> into nums {\n    N(n)\n}\n\nList<N> nums\n\nnum 3\n\nprint(nums.Count)\n", "keyword-entry-value", 13)]
    [InlineData("keyword spin <int n> into nums {\n    loop {\n        break n\n    }\n}\n\nList<int> nums\n\nspin 3\n\nprint(nums.Count)\n", "keyword-entry-value", 9)]
    public void A_template_with_into_ends_in_a_value_the_build_computes(string program, string id, int line)
    {
        // J12: a template with `into` that ends in a declaration or a call with no value is `keyword-place` at its declaration, with J11's
        // text (record section 9, Q38 (a)), and so is one that ends in a `while` or a `for` loop (the owner, 2026-12-03, issue 39, comment
        // 7372015498, B2, "Entry-value at use", which reads Q38 (a)'s "loop" as those two), once for each keyword, whether or not the file uses it
        // (Q20 (a) of comment 7240123573, "At declaration, as now": a template "is read once where it is declared"); an entry that is a
        // call of a function, an operator on a name the use's expansion binds, a string with a hole, a member read or a `loop` whose
        // breaks give values, which ends its template in an expression, is `keyword-entry-value` at its use, as the build computes no
        // call, operator, hole or member read over such a name and no loop, while a name bound to a value it computes is such a value
        // (assumed: the build's reading of Q34 (a); for the `loop`, the owner, 2026-12-03, issue 39, comment 7372015498, B2, "Entry-value
        // at use"), and so is a `data` value whose body computes a field with a call, which folds to no constant (D16, J12; assumed: the
        // build's reading)
        Assert.Equal((id, line), Error(program));
    }

    [Fact]
    public void A_loop_none_of_whose_breaks_gives_a_value_at_a_template_s_end_is_syntax_at_each_use_of_its_value()
    {
        // J11, J12: a `loop` none of whose breaks gives a value, at a template's end, is read as a value, as one whose breaks give values
        // is (B2), and is `syntax` at the line of each use whose value is used, a use as an expression of a keyword without `into` and
        // every use of one with `into`, whose entry is that value, while a use as a statement of a keyword without `into` uses none and a
        // keyword that no use names is refused nowhere, where J12 reads the endings that are no expression once, at the declaration,
        // whether or not the file uses the keyword (Q20 (a) of comment 7240123573, "At declaration, as now") (C11, O10; record section 9,
        // the owner, 2026-12-04, issue 39, comment 7406616704, Q11 of the product pass, comment 7394845821, "`syntax` at each use whose
        // value is used"); a use written in another keyword's template, at its line there, once, at that template's declaration, whether
        // or not the file uses that keyword, and a `loop` with no `break` at all among such loops (assumed: the build's reading); a use as
        // an expression of a keyword with `into` whose template ends in a `loop` whose breaks give values is `keyword-entry` beside
        // `keyword-entry-value`, each at its line (B2, comment 7372015498, "Entry-value at use", and comment 7348389166, "Both, each at its
        // line", by the instruction of comment 7543506745 for Q11 of the product pass of comment 7631800525), and one whose `loop` gives no
        // value at its breaks, a `loop` inside it whose breaks give values among them, is `keyword-entry` beside `syntax`, each at the line
        // of the use, the use's two mistakes, as comment 7348389166 reports both (the owner, 2026-12-13, issue 39,
        // comment 7671176767, Q2 of the reading of pull request 792's round)
        const string spin = "keyword spin <int n> {\n    loop {\n        print(n)\n        break\n    }\n}\n\n";
        Assert.Equal([("syntax", 8), ("syntax", 9)], Errors(spin + "x = spin 3\ny = spin 4\nprint(x)\nprint(y)\n"));
        Assert.Empty(Errors(spin + "spin 3\n"));
        Assert.Empty(Errors(spin + "print(1)\n"));
        const string outer = "keyword outer <int m> {\n    x = spin m\n    print(x)\n}\n\n";
        Assert.Equal([("syntax", 9)], Errors(spin + outer + "outer 1\nouter 2\n"));
        Assert.Equal([("syntax", 9)], Errors(spin + outer + "print(1)\n"));
        Assert.Equal([("syntax", 7)], Errors("keyword forever <block b> {\n    loop {\n        b\n    }\n}\n\nx = forever {\n    print(1)\n}\nprint(x)\n"));

        const string into = "keyword spin <int n> into nums {\n    loop {\n        print(n)\n        break\n    }\n}\n\nList<int> nums\n\n";
        Assert.Equal([("syntax", 10)], Errors(into + "spin 3\n\nprint(nums.Count)\n"));
        Assert.Equal([("keyword-entry", 10), ("syntax", 10)], Errors(into + "x = spin 3\n\nprint(nums.Count)\n"));
        Assert.Empty(Errors(into + "print(nums.Count)\n"));
        Assert.Equal([("keyword-entry", 9), ("keyword-entry-value", 9)], Errors("keyword spin <int n> into nums {\n    loop {\n        break n\n    }\n}\n\nList<int> nums\n\nx = spin 3\n\nprint(nums.Count)\n"));
        Assert.Equal([("keyword-entry", 13), ("syntax", 13)], Errors("keyword spin <int n> into nums {\n    loop {\n        y = loop {\n            break n\n        }\n        print(y)\n        break\n    }\n}\n\nList<int> nums\n\nx = spin 3\n\nprint(nums.Count)\n"));

        List<(string, int)> Errors(string program) =>
            [.. Compile(program).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line))];
    }

    [Theory]
    [InlineData("keyword note <string t> into notes {\n    s = t\n}\n\nList<string> notes\n\ny = note \"a\"\n\nprint(notes.Count)\n", 7)]
    [InlineData("keyword spin <int n> into nums {\n    while n < 0 {\n        print(n)\n    }\n}\n\nList<int> nums\n\ny = spin 3\n\nprint(nums.Count)\n", 9)]
    [InlineData("keyword each <int n> into nums {\n    for i in [n] {\n        print(i)\n    }\n}\n\nList<int> nums\n\ny = each 3\n\nprint(nums.Count)\n", 9)]
    [InlineData("keyword say <string t> into notes {\n    print(t)\n}\n\nList<string> notes\n\ny = say \"a\"\n\nprint(notes.Count)\n", 7)]
    public void A_use_as_an_expression_of_a_template_with_into_that_ends_in_no_value_reports_both_errors(string program, int use)
    {
        // J12: a use of a keyword with `into` as an expression, whose template ends in a declaration, a `while` or a `for` loop, or a call
        // with no value, is `keyword-entry` at the use (Q35 (a), Q36 (a)) beside the declaration's `keyword-place` (Q38 (a)), each at its
        // line, for every ending (record section 9, the owner, 2026-12-02, issue 39, comment 7348389166, "Both, each at its line")
        var errors = Compile(program).Diagnostics.Items.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.Id, d.Line)).OrderBy(e => e.Line).ToList();
        Assert.Equal([("keyword-place", 1), ("keyword-entry", use)], errors);
    }

    [Fact]
    public void A_list_keywords_fill_is_constant_data_that_calls_loops_and_copies_read_and_never_free()
    {
        // J12: the list is laid out as constant data, a block that is never freed, its count marked as D8's constant is, its plain entries
        // written in its items and a `data` block an entry holds a constant of its own with the same mark, a lambda's entry its code and no
        // environment (record section 9, Q27 (a); the owner, 2026-12-01, issue 39, comment 7326739204, "Build it as data now"). The data
        // is read-only memory, so a count that a retain or a release changed, or a block freed, ends the run; the reads after calls, loops
        // and a copy that a `mut` variable changes print the entries
        const string program = "data User(int Id, string Name)\ndata Admin(int Level) : User\n"
            + "data Member(string Key, User Who, (int) => int Bump, int Weight = 2 * 3, string? Note = null, User? Boss = null)\n\n"
            + "keyword user <int id> named <string name> into members {\n    Member(name, User(id, name), x => x + 1)\n}\n\n"
            + "keyword admin <string name> rank <int level> into members {\n    who = Admin(-1, name, level)\n    Member(name, who, x => x * 2, 10, null, User(0, \"root\"))\n}\n\n"
            + "List<Member> members\n\nuser 1 named \"ann\"\nadmin \"bob\" rank 3\nuser 2 named \"cy\"\n\n"
            + "List<Member> Kept(List<Member> ms) => ms\n\n"
            + "int Total(List<Member> ms) {\n    mut t = 0\n    for m in ms {\n        bump = m.Bump\n        t = t + m.Weight + bump(m.Who.Id)\n    }\n\n    return t\n}\n\n"
            + "for round in [1, 2] {\n    print(Total(members))\n    kept = Kept(members)\n    print(kept.Count)\n}\n\n"
            + "mut more = members\nmore.Add(Member(\"dan\", User(4, \"dan\"), x => x))\nprint(more.Count)\n\n"
            + "for m in members {\n    note = m.Note ?? \"-\"\n    boss = m.Boss?.Name ?? \"-\"\n    print(\"{m.Key} {m.Who.Name} {m.Who.Id} {m.Weight} {note} {boss}\")\n}\n\nprint(members.Count)\n";
        var compilation = Compile(program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var ir = compilation.Program.Ir;
        Assert.Matches(@"= private unnamed_addr constant \{ i64, i32, i32, \[3 x %""d\.Member""\] \} \{ i64 -9223372036854775808, i32 3, i32 3, ", ir);
        Assert.Equal(4, Regex.Count(ir, @"= private unnamed_addr constant %""b\.[\w.]+"" \{ i64 -9223372036854775808, i32 [0-9]+, "));
        Assert.Equal(["25", "3", "25", "3", "4", "ann ann 1 6 - -", "bob bob -1 10 - root", "cy cy 2 6 - -", "3"], Printed(program, "keyword-into-data"));
    }

    [Fact]
    public void An_entry_of_a_generic_data_type_holds_a_block_of_its_type_argument_as_constant_data()
    {
        // J12: `Inner`, a base of another `data` type, is a block, held by the entry through the type parameter of `Box`, which is no
        // block, since a generic `data` type in a relation of inheritance is `not supported` (D6, T19); the block is constant data as
        // the entry is, so the reads after a call and a loop, which retain and release what they read, print its field and end the run
        // cleanly
        const string program = "data Inner(int X)\ndata Sub(int Y) : Inner\ndata Box<T>(T Item)\n\nkeyword box <int n> into boxes {\n    Box<Inner>(Inner(n))\n}\n\n"
            + "List<Box<Inner>> boxes\n\nbox 1\nbox 2\n\n"
            + "List<Inner> Held(List<Box<Inner>> bs) {\n    mut out = List<Inner>()\n    for b in bs {\n        out.Add(b.Item)\n    }\n\n    return out\n}\n\n"
            + "for round in [1, 2] {\n    held = Held(boxes)\n    print(held[1].X)\n}\n";
        Assert.Equal(["2", "2"], Printed(program, "keyword-into-generic"));
    }

    [Theory]
    [InlineData("List<GSub<int>> gs")]
    [InlineData("List<Inner> gs")]
    public void An_entry_of_a_generic_data_type_in_a_relation_of_inheritance_is_not_supported_at_the_use(string list)
    {
        // J12 with D6, T19: a generic `data` type in a relation of inheritance is `not supported` where code makes or lays out a value of
        // it, and not at its declaration, line 2, and so it is in an entry, as the list's item type and as a case of a base the list holds,
        // at the line of the use that adds it, a limit of this build (J12; issue 39, comment 7352542894, item 1, where the emitter stopped
        // on a type parameter it had not put in)
        var program = "data Inner(int X)\ndata GSub<T>(T Y) : Inner\n\nkeyword g <int n> into gs {\n    GSub<int>(n, 2)\n}\n\n"
            + list + "\n\ng 1\nprint(gs.Count)\n";
        Assert.Equal(("not supported", 10), Error(program));
    }

    [Fact]
    public void A_build_for_windows_says_not_supported_at_the_use_whose_lambda_entry_writes_a_response_that_runs_a_program()
    {
        // J12, S11, W8: the function of a lambda entry is queued with the line of the use that added it, as any queued function carries
        // the line that queued it, so that a refusal inside it names that use, the one line the program's use stands on alone; the
        // response's write runs a program first in the library the build is given (`HttpResponseTests.RunningProgram`), since a
        // write to a socket and a read of standard input build for Windows (comment 7659105967); the control: the unedited build for
        // Windows
        const string program = "print(1)\n\nkeyword reply into replies {\n    (TcpStream s) => {\n        HttpResponse.Text(200, \"hi\").Write(s) else {\n"
            + "            IoError e => print(e)\n        }\n    }\n}\n\nList<(TcpStream) => void> replies\n\nprint(2)\nreply\n\nprint(replies.Count)\n";
        var refused = Builder.Compile(SourceText.FromString("program.kz", program), Granted, HttpResponseTests.RunningProgram.Value, testBuild: true);
        Assert.Null(refused.Program);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((14, Emitter.CommandNotOnWindows), (diagnostic.Line, diagnostic.Message));
        var built = Builder.Compile(SourceText.FromString("program.kz", program), Granted, Builder.CheckRuntime(Target.Windows), testBuild: true);
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
    }

    [Fact]
    public void An_entry_in_a_union_s_room_and_the_fields_of_a_body_are_laid_out_as_data_that_calls_and_loops_read()
    {
        // J12: a value of a case of a union that keeps its tag is laid out as the case's number and the value at the room's offset, in a
        // structure of the union's layout, and each field of a body (D16) as the constant its initializer folds to with the fields before
        // it bound, as T35 binds a constant parameter (the owner, 2026-12-02, issue 39, comment 7338240726, on comment 7328350851, "Lay
        // out both as data"); a
        // value whose field is such a structure stands in a structure of the same layout, a list's items and a block's fields alike, and
        // the reads after calls and loops print every entry
        const string program = "data Tag(string? Text, int? Count, int Base) {\n    pub int Twice = Base * 2\n    pub long Big = Twice + 1\n}\n\n"
            + "data Shape(int? Side)\ndata Square(string? Name) : Shape\n\n"
            + "keyword tag <string t> count <int n> into tags {\n    Tag(t, n, n)\n}\n\n"
            + "keyword bare <int n> into tags {\n    Tag(null, null, n)\n}\n\n"
            + "keyword square <int s> named <string n> into shapes {\n    Square(s, n)\n}\n\n"
            + "List<Tag> tags\nList<Shape> shapes\n\ntag \"a\" count 3\nbare 5\ntag \"b\" count 4\nsquare 2 named \"sq\"\n\n"
            + "int Sum(List<Tag> ts) {\n    mut s = 0\n    for t in ts {\n        s = s + t.Twice + (t.Count ?? 0)\n    }\n\n    return s\n}\n\n"
            + "for round in [1, 2] {\n    print(Sum(tags))\n}\n\n"
            + "for t in tags {\n    text = t.Text ?? \"-\"\n    count = t.Count ?? -1\n    print(\"{text} {count} {t.Base} {t.Twice} {t.Big}\")\n}\n\n"
            + "for sh in shapes {\n    side = sh.Side ?? 0\n    print(side)\n}\n";
        var compilation = Compile(program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var data = string.Join("\n", compilation.Program.Ir.Split('\n').Where(l => l.Contains(".entries.", StringComparison.Ordinal) || l.Contains(".entry.", StringComparison.Ordinal)));
        Assert.True(Regex.IsMatch(data, @"= private unnamed_addr constant \{ i64, i32, i32, \{ \{ "), data); // the items of `tags`, a structure of their types
        Assert.True(Regex.IsMatch(data, @"\{ i8 [0-9]+, \[0 x i32\] zeroinitializer, i32 3, \[0 x i8\] zeroinitializer \}"), data); // `3` in the room of an `int?`
        Assert.True(Regex.IsMatch(data, @"= private unnamed_addr constant \{ i64, i32, \{ i8, \[0 x i32\], i32, \[0 x i8\] \}, "), data); // the block of `Square`
        Assert.Equal(["31", "31", "a 3 3 6 7", "- -1 5 10 11", "b 4 4 8 9", "2"], Printed(program, "keyword-into-rooms"));
    }

    [Fact]
    public void An_entry_of_a_union_where_another_union_is_required_is_not_supported_at_its_use()
    {
        // J12: an entry converts into its type as a constant converts, and a value of a union where another union is required is the one
        // conversion the build does not lay out as data; the same entry where the field is the union the name holds builds
        const string uses = "\n\nkeyword note <int n> into notes {\n    int | string y = n\n    M(y)\n}\n\nList<M> notes\n\nnote 3\n\nprint(notes.Count)\n";
        var error = Assert.Single(Compile("data M(int | string | bool V)" + uses).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((true, 10), (error.IsNotSupported, error.Line));
        Assert.Contains("which the build does not lay out as data (J12)", error.Message, StringComparison.Ordinal);
        Assert.Equal(["1"], Printed("data M(int | string V)" + uses, "keyword-into-union"));
    }

    [Fact]
    public void A_loop_that_takes_a_list_keywords_fill_empties_a_copy_of_it()
    {
        // J12: a loop whose body moves its variable takes its list and empties each item's place (U12), and the list keywords fill is
        // constant data that nothing writes, so the loop empties the places of a copy of it, as a write to a list other values hold copies
        // it first (M3; record section 9, Q39 (a), "a copy where code needs a list to change")
        const string program = "data User(int Id, string Name)\ndata Admin(int Level) : User\n\n"
            + "keyword user <int id> named <string name> into users {\n    User(id, name)\n}\n\n"
            + "keyword admin <int id> named <string name> into users {\n    Admin(id, name, 9)\n}\n\n"
            + "keyword tag <string t> into tags {\n    t\n}\n\n"
            + "List<User> users\nList<string> tags\n\nuser 1 named \"ann\"\nadmin 2 named \"bob\"\ntag \"x\"\ntag \"y\"\n\n"
            + "void Keep(move User u) {\n    print(\"{u.Id} {u.Name}\")\n}\n\nvoid Say(move string s) {\n    print(s)\n}\n\n"
            + "int Taken(move List<User> us) {\n    for u in us {\n        Keep(move u)\n    }\n\n    return 0\n}\n\n"
            + "for round in [1, 2] {\n    print(Taken(copy users))\n}\n\nfor t in tags {\n    Say(move t)\n}\n";
        Assert.Equal(["1 ann", "2 bob", "0", "1 ann", "2 bob", "0", "x", "y"], Printed(program, "keyword-into-taken"));
    }

    private const string Table = "keyword table <name n> from <int start> {\n    int n = start\n}\n\n";

    [Fact]
    public void A_use_at_the_top_level_whose_template_declares_a_name_declares_it_for_every_function_and_actor()
    {
        // J17: the name a use at the top level gives the name slot its template declares at its outermost level is a name of the top level,
        // which every function and actor reads (record section 9, the owner, 2026-12-03, issue 713, comment 7383735208, Q9), made from the
        // constants bound before it in the order of the uses (the owner, 2026-12-04, issue 713, comment 7406714338, Q41); the corpus case
        // `keywords/declares-name.kz` reads one from the top-level code before the use, a function and an actor. Here: a use whose code reads
        // a name an earlier use declares, a name slot read of one (Q11), two names of one use, a `double`, a `char`, a time, a value of an enum, a string with
        // an escape read in an actor, a read in a lambda, and a field of a class that hides the name inside its class (K7); the control
        // is a use whose template declares no name slot, which stays a block, so that the top-level code declares `k` after it (assumed:
        // issue 713, Q46, comment 7399823155)
        var program = Table + "keyword pair <name a> <name b> {\n    base = 10\n    a = base + 1\n    b = a + 1\n}\n\n"
            + "keyword alias <name n> of <name src> {\n    n = src\n}\n\nkeyword rate <name n> from <int start> {\n    double n = start\n}\n\n"
            + "keyword shade <name n> {\n    n = Color.Green\n}\n\nkeyword label <name n> <string text> {\n    n = text\n}\n\n"
            + "keyword mark <name n> {\n    n = 'k'\n}\n\nkeyword pause <name n> {\n    n = 2s\n}\n\n"
            + "keyword tally <name c> {\n    print(c + 1)\n}\n\nkeyword setup {\n    int k = 2\n    print(k)\n}\n\n"
            + "enum Color {\n    Red,\n    Green,\n}\n\n"
            + "table admins from 1\ntable users from admins + 1\nalias others of users\npair x y\nrate half from 2\nshade leaf\nlabel lines \"a\\tb\"\nmark second\npause part\nsetup\n\n"
            + "class Club {\n    pub int users = 9\n\n    pub int Count() => users\n}\n\nactor Reader {\n    pub string Get() => \"{lines} {others}\"\n}\n\n"
            + "void Show() {\n    tally users\n    f = () => x + y\n    print(f())\n    print(half / 4)\n    print(leaf)\n    print(second)\n    print(part)\n}\n\n"
            + "Show()\nc = Club()\nprint(c.Count())\nr = spawn Reader()\nprint(r.Get())\nk = 5\nprint(k)\n";
        Assert.Equal(["2", "3", "23", "0.5", "Green", "k", "2s", "9", "a\tb 2", "5"], Printed(program, "keyword-declares-names"));
    }

    [Fact]
    public void A_use_s_code_that_makes_its_names_runs_once_before_the_top_level_code()
    {
        // J17: a template with a block slot declares its name slot too, its block slot's statements running where the name is made (the
        // owner, 2026-12-04, issue 713, comment 7406714338, Q54), the statements beside the declaration run there once (Q55), and a value
        // that needs code at run time is made there, an `int`, a `bool`, a `char` and a time (Q60), in the order of the uses, a use reading the name of a use
        // before it, all before the first line of the top-level code (Q41); a parameter's default and a `static` field's value read a name
        // with a constant, which the build makes before them (Q59). The controls: a use of the template with a block slot in a function,
        // whose name slot names a variable for the use's block (J7), and `retry ... as n` at the top level, whose slot is written `mut` in
        // an optional part, both blocks (assumed: the build's reading, which Q44, Q54, Q56 and Q57 leave open together)
        var program = "int Compute() => 5\n\nbool Ready() => true\n\nchar Pick() => 'x'\n\nduration Wait() => 5s\n\n"
            + "keyword table <name n> from <int start> {\n    int n = start\n    print(\"made {n}\")\n}\n\n"
            + "keyword flag <name n> {\n    bool n = Ready()\n}\n\nkeyword k <name c> <block body> {\n    c = 1\n    body\n}\n\n"
            + "keyword plain <name n> from <int start> {\n    int n = start\n}\n\n"
            + "keyword letter <name n> {\n    char n = Pick()\n}\n\nkeyword span <name n> {\n    duration n = Wait()\n}\n\n"
            + "print(\"first\")\ntable users from Compute()\ntable more from users + 1\nflag ok\nk y {\n    print(\"in {y}\")\n}\nplain four from 4\nletter initial\nspan whole\n\n"
            + "int F(int v = four) => v\n\nclass Club {\n    pub static int Size = four\n}\n\n"
            + "void Show() {\n    print(users + more)\n    print(ok)\n    print(y)\n    k z {\n        print(\"z {z}\")\n    }\n    print(initial)\n    print(whole)\n}\n\n"
            + "Show()\nprint(F())\nprint(Club.Size)\nretry 2 as n {\n    print(\"run {n}\")\n} else {\n    print(\"none\")\n}\n";
        Assert.Equal(["made 5", "made 6", "in 1", "first", "11", "true", "1", "z 1", "x", "5s", "4", "4", "run 1"], Printed(program, "keyword-declares-by-code"));
    }

    [Theory]
    [InlineData(Table + "void F() {\n    table users from 1\n}\n\nF()\n", "keyword-place", 6, "`table` declares the name `users`, so it stands at the top level of a file (J17, Q44)")]
    [InlineData(Table + "if args.Count == 0 {\n    table users from 1\n}\n", "keyword-place", 6, "`table` declares the name `users`, so it stands at the top level of a file (J17, Q44)")]
    [InlineData(Table + "keyword outer {\n    if true {\n        table users from 1\n    }\n}\n", "keyword-place", 7, "`table` declares the name `users`, so it stands at the top level of a file (J17, Q44)")]
    [InlineData(Table + "keyword outer {\n    table users from 1\n}\n", "not supported", 6, "a use of `table`, which declares the name `users`, at the outermost level of the template of `outer` (J17, Q44)")]
    [InlineData(Table + "int users() => 1\n\ntable users from 2\nprint(users())\n", "redeclared", 7, "`users` is already declared: the use of `table` at line 7 declares a name that a function declares (J17, V9)")]
    [InlineData(Table + "table users from 1\ntable users from 2\nprint(users)\n", "redeclared", 6, "`users` is already declared: the use of `table` at line 6 declares a name that the use of `table` at line 5 declares (J17, V9)")]
    [InlineData(Table + "table users from 1\nint users = 2\nprint(users)\n", "redeclared", 5, "`users` is already declared: the use of `table` at line 5 declares a name that a top-level variable declares (J17, V9)")]
    [InlineData(Table + "data Users(int X)\n\ntable Users from 1\n", "redeclared", 7, "`Users` is already declared: the use of `table` at line 7 declares a name that a type declares (J17, V9)")]
    [InlineData(Table + "actor Users {\n    pub int Get() => 1\n}\n\ntable Users from 1\n", "redeclared", 9, "`Users` is already declared: the use of `table` at line 9 declares a name that an actor declares (J17, V9)")]
    [InlineData(Table + "table args from 1\n", "redeclared", 5, "`args` is already declared: the use of `table` at line 5 declares a name that the program's arguments take (J17, V9)")]
    [InlineData(Table + "table users from 1\n\nint F() {\n    int users = 3\n    return users\n}\n\nprint(F())\n", "redeclared", 8, "`users` is declared by the use of `table` at line 5, and no variable takes its name (J17, F16)")]
    [InlineData(Table + "table users from 1\n\nint F(int users) => users\n\nprint(F(2))\n", "redeclared", 7, "`users` is declared by the use of `table` at line 5, and no variable takes its name (J17, F16)")]
    [InlineData(Table + "table users from 1\n\nf = (int users) => users + 1\nprint(f(1))\n", "redeclared", 7, "`users` is declared by the use of `table` at line 5, and no variable takes its name (J17, F16)")]
    [InlineData(Table + "table users from 1\nusers = 2\nprint(users)\n", "assign-immutable", 6, "`users` is declared by a use of `table` and cannot be assigned (J17, V8)")]
    [InlineData(Table + "table users from 1\n\nvoid F() {\n    users = 3\n}\n\nF()\n", "assign-immutable", 8, "`users` is declared by a use of `table` and cannot be assigned (J17, V8)")]
    [InlineData(Table + "table users from 1\nusers.X = 2\n", "assign-immutable", 6, "`users` is declared by a use of `table` and cannot be assigned (J17, V8)")]
    [InlineData(Table + "table users from 1\n\nvoid Bump(mut int x) {\n    x = x + 1\n}\n\nBump(mut users)\n", "mut-required", 11, "`users` is declared by a use of `table`, whose value nothing changes, and cannot be passed as `mut` (J17, M7)")]
    [InlineData(Table + "table users from 4\nprint(users(1))\n", "type-mismatch", 6, "an `int` is no function and cannot be called (F11)")]
    [InlineData("class Box {\n    pub int V = 1\n}\n\nkeyword boxed <name n> {\n    n = Box()\n}\n\nboxed users\nprint(users.V)\n", "static-state", 9, "`users`, which the use of `boxed` declares, would hold an instance of `Box`, which lives in one actor's heap: a name a use declares at the top level holds an immutable value no actor owns (J17, K18)")]
    [InlineData("keyword lam <name n> {\n    (int) => int n = (int k) => k\n}\n\nlam users\nprint(users(1))\n", "static-state", 5, "`users`, which the use of `lam` declares, is of type `(int) => int`, which may hold a class instance whatever the program puts there: a name a use declares is read by its type (J17, K18)")]
    [InlineData("keyword many <name n> {\n    n = [1, 2]\n}\n\nmany users\nprint(users.Count)\n", "not supported", 5, "a name a use of `many` declares at the top level, `users`, of type `List<int>`: the checker reads one of a number, a `bool`, a `char`, a `string`, a time or a value of an enum, which a constant gives (J17, K18)")]
    [InlineData(Table + "x = 3\ntable users from x\nprint(users)\nprint(x)\n", "unknown-name", 6, "a use of `table` whose code reads `x`, a variable of the top-level code, which holds no value where the build makes the names a use declares, before any top-level code runs (J17, Q41)")]
    [InlineData("keyword table <name n> <block body> {\n    n = 1\n    body\n}\n\nx = 3\ntable users {\n    print(x)\n}\nprint(users)\nprint(x)\n", "unknown-name", 7, "a use of `table` whose code reads `x`, a variable of the top-level code, which holds no value where the build makes the names a use declares, before any top-level code runs (J17, Q41)")]
    [InlineData("keyword table <name n> <block body> {\n    n = 1\n    body\n}\n\nx = 3\ntable users {\n    c = 1\n    if c > 0 {\n        x = 2\n        print(x)\n    } else {\n        print(x)\n    }\n}\nprint(users)\nprint(x)\n", "unknown-name", 7, "a use of `table` whose code reads `x`, a variable of the top-level code, which holds no value where the build makes the names a use declares, before any top-level code runs (J17, Q41)")]
    [InlineData("keyword table <name n> <block body> {\n    n = 1\n    body\n}\n\nx = 3\ntable users {\n    for x in [1] {\n        print(x)\n    }\n    print(x)\n}\nprint(users)\nprint(x)\n", "unknown-name", 7, "a use of `table` whose code reads `x`, a variable of the top-level code, which holds no value where the build makes the names a use declares, before any top-level code runs (J17, Q41)")]
    [InlineData(Table + "table users from admins\ntable admins from 1\nprint(users)\n", "unknown-name", 5, "a use of `table` whose code reads `admins`, which the use of `table` at line 6 declares, before the build makes it (J17, Q41)")]
    [InlineData("keyword table <name n> from <int start> {\n    mut int n = start\n}\n\ntable users from 1\nprint(users)\n", "syntax", 2, "the template of `table` declares the name slot `n` with `mut`, and the name a use at the top level declares by it is immutable: declare it without `mut` (J17, Q40)")]
    [InlineData("keyword table <int start> [named <name n>] {\n    int n = start\n}\n\ntable 1 named users\nprint(users)\n", "syntax", 1, "the template of `table` declares `n`, a name slot of an optional part, and a use that leaves the part out would declare no name: take the slot out of the optional part (J17)")]
    [InlineData("keyword table <name n> [seed <int s>] {\n    [seed = s\n    n = seed]\n}\n\ntable users seed 1\nprint(users)\n", "syntax", 1, "the template of `table` declares the name slot `n` in the code of a group, which a use can leave out: declare it outside the group (J17, J2)")]
    [InlineData("keyword label <name n> <string text> {\n    n = text\n    print(\"made\")\n}\n\nlabel greeting \"hi\"\nprint(greeting)\n", "not supported", 6, "a name a use of `label` declares at the top level, `greeting`, a `string` whose value needs code at run time: this build makes a `string` from constants alone (J17)")]
    [InlineData("keyword user <int id> named <name n> into users {\n    n = id\n    id\n}\n\nList<int> users\nuser 1 named one\nprint(users.Count)\n", "not supported", 1, "a name slot that a template with `into` declares at its outermost level, `n` of `user`, whose use would add an entry and declare a name (J17, J12)")]
    [InlineData("keyword label <name n> <string text> {\n    n = text\n}\n\nlabel greeting \"hi\"\n\nvoid Take(move string s) {\n    print(s)\n}\n\nTake(move greeting)\n", "move-reachable", 11, "`move greeting` cannot end what it sends: `greeting` is declared by the use of `label` at line 5 of this file, an immutable value of the top level (J17); `copy` in place of `move` gives the parameter a copy (U12)")]
    [InlineData(Table + "keyword show {\n    print(users)\n}\n\ntable users from 4\n\nvoid F() {\n    show\n}\n\nF()\n", "unknown-name", 6, "no `users` is visible here (V10)")]
    [InlineData("keyword pair <name a> {\n    base = 10\n    a = base + 1\n}\n\npair x\n\nvoid F() {\n    print(base)\n}\n\nF()\n", "unknown-name", 9, "no `base` is visible here (V10)")]
    [InlineData("interface Shape {\n    int Area()\n}\n\nclass Sq : Shape {\n    pub int Area() => 4\n}\n\nkeyword shaped <name n> {\n    Shape n = Sq()\n}\n\nshaped users\nprint(users.Area())\n", "static-state", 13, "`users`, which the use of `shaped` declares, is of type `Shape`, which may hold a class instance whatever the program puts there: a name a use declares is read by its type (J17, K18)")]
    [InlineData("interface Shape {\n    int Area()\n}\n\nkeyword none <name n> {\n    Shape? n = null\n}\n\nnone users\nprint(users == null)\n", "static-state", 9, "`users`, which the use of `none` declares, is of type `Shape?`, which may hold a class instance whatever the program puts there: a name a use declares is read by its type (J17, K18)")]
    [InlineData("class Box {\n    pub int V = 1\n}\n\nkeyword hold <name n> <type K> <K x> {\n    K n = x\n}\n\nhold users Box()\nprint(users.V)\n", "static-state", 9, "`users`, which the use of `hold` declares, would hold an instance of `Box`, which lives in one actor's heap: a name a use declares at the top level holds an immutable value no actor owns (J17, K18)")]
    [InlineData(Table + "table users from users + 1\nprint(users)\n", "unknown-name", 5, "a use of `table` whose code reads `users`, which the use of `table` at line 5 declares, before the build makes it (J17, Q41)")]
    [InlineData("int Compute() => 5\n\n" + Table + "table four from Compute()\n\nint F(int v = four) => v\n\nprint(F())\n", "default-not-constant", 9, "a default value is a constant expression: a literal, a data value without fields or of constant arguments, or literals that T6 folds (F12)")]
    [InlineData("int Compute() => 5\n\n" + Table + "table four from Compute()\n\nclass Club {\n    pub static int Size = four\n}\n\nprint(Club.Size)\n", "not supported", 10, "the initial value of the `static` field `Size`, which is no constant: section 4 computes it at the field's first read, and section 14 holds that read's open items (K18)")]
    [InlineData("data NotFound\n\ndata Gone\n\nint | NotFound | Gone Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\nkeyword k <name c> <int id> {\n    c = Find(id) else {\n        NotFound => throw\n    }\n}\n\nk y 2\nprint(y)\n", "unlisted-case", 13, "the case `Gone` can leave the code of the template of `k`, which J2 reads at its declaration as code that passes no case on: handle every case at the call (O3, J2)")]
    [InlineData("int Peek() => b\n\n" + Table + "table a from Peek()\ntable b from Two()\n\nint Two() => 2\n\nprint(a + b)\n", "unknown-name", 7, "a use of `table` whose code calls `Peek`, which reads `b` at line 1, a name the use of `table` at line 8 makes by code, after this use's code runs: the build follows the calls of the code that makes a use's names and refuses a read of a name not made where the call runs (J17)")]
    [InlineData("int Deep() => b\n\nint Peek() => Deep()\n\n" + Table + "table a from Peek()\ntable b from Two()\n\nint Two() => 2\n\nprint(a + b)\n", "unknown-name", 9, "a use of `table` whose code calls `Peek`, which reads `b` at line 1, a name the use of `table` at line 10 makes by code, after this use's code runs: the build follows the calls of the code that makes a use's names and refuses a read of a name not made where the call runs (J17)")]
    [InlineData("int Show() => y\n\nint Two() => 2\n\nkeyword k <name c> <block body> {\n    c = Two()\n    body\n}\n\nk y {\n    print(Show())\n}\nprint(y)\n", "unknown-name", 10, "a use of `k` whose code calls `Show`, which reads `y` at line 1, a name this use makes by code, stored once its code ends: the build follows the calls of the code that makes a use's names and refuses a read of a name not made where the call runs (J17)")]
    [InlineData("keyword table <name n> from <int start> {\n    int n = start + x\n}\n\nx = 3\ntable users from 1\n\nint F(int v = users) => v\n\nprint(F())\nprint(x)\n", "unknown-name", 2, "`x` is a variable of the file, which the template of `table` does not read: a template reads the functions and the types of the file, and takes a value as a slot (J7)")]
    public void A_use_that_declares_a_name_is_refused_where_a_rule_or_this_build_says_so_once(string program, string id, int line, string text)
    {
        // J17: each refusal of a use that declares a name at the top level, its one diagnostic with its id, its line and its text (E1), by
        // the owner's answers of 2026-12-04 (issue 713, comment 7406714338): the place (Q44), a clash (Q42; assumed: Q45 of comment
        // 7399823155), an assignment, a declaration and a `mut` argument of the name (Q40, Q42), a call of its value (F11), a type a declared
        // name does not hold (Q40), code of the use that reads a variable of the top-level code, in a slot's value or in its block, or a name
        // made after it, `unknown-name` (Q58; assumed: the ids of Q56 to Q58), a template with no block slot (Q-d (a)) that declares its
        // slot with `mut`, in an optional part or in a group, `syntax` (Q56, Q57), and `move` of the name, a text of its own (Q62); and what this build says `not supported`
        // to: a `string` that needs code at run time and a type it does not hold, limits of this build, and a template with `into` that
        // declares a name slot, a limit of this build; a name a template uses and does not declare reads a function or a type alone (J7,
        // Q26 (a), and Q61). The last rows: a name of the template that no name slot gives, which a function does not read (Q39); a name of
        // an interface's type, refused by its type whichever class the value is, and one no class stands behind (Q40); a type slot given a
        // class, which a declaring template reads as every template reads its type slots (the owner's instruction, issue 39, comment
        // 7543506745, for Q1 (a) of comment 7531555680); a use whose code reads the name it declares before the statement that declares it
        // (Q58), and one whose code reads a variable of the top-level code beside a declaration of its name in a sibling scope, the other
        // branch of an `if` or a `for` loop's body, which is no scope of the read (Q58); a parameter's default and a `static` field's
        // value that read a name made by code, each with the id a value that is no
        // constant has there (assumed: the build's reading of Q59); a case no arm lists in the making code, at its line in the template
        // (assumed: the build's reading of Q63); a call of the making code that reads a name not made where it runs, through a second
        // function and from a block slot too (the owner, 2026-12-09, comment 7543424866 of pull request 747, Q-b, "Build-time refusal";
        // assumed: the id and the line); and a template refused at its declaration whose name a default reads, which a making before the
        // templates' turn reports no more of (E1). The controls are
        // A_use_at_the_top_level_whose_template_declares_a_name_declares_it_for_every_function_and_actor,
        // A_use_s_code_that_makes_its_names_runs_once_before_the_top_level_code and A_call_of_the_making_code_reads_a_name_made_before_it
        var error = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((id, line, text), (error.IsNotSupported ? "not supported" : error.Id, error.Line, error.Message));
    }

    [Fact]
    public void A_call_of_the_making_code_reads_a_name_made_before_it()
    {
        // J17, Q-b of pull request 747 ("Build-time refusal", comment 7543424866): the build follows the calls of the making code, and a
        // function it reaches reads a name made by code before the use and a name a constant gives, which a use after it declares; a call
        // of an interface's method is not followed, the cost the answer names, and the method it reaches, which reads a name not made so
        // far, ends the making code with `unknown-name` at that read's line (the owner, 2026-12-13, issue 39, comment 7671176767,
        // Q1 of the reading of pull request 792's round)
        var program = "int Compute() => 5\n\nint Early() => first\n\nint Fixed() => four\n\ninterface Shape {\n    int Area()\n}\n\n"
            + "class Sq : Shape {\n    pub int Area() => last\n}\n\nint Measure(Shape s) => s.Area()\n\n" + Table
            + "table first from Compute()\ntable second from Early() + Fixed()\ntable four from 4\ntable through from Measure(Sq())\ntable last from Compute()\n\n"
            + "print(\"{first} {second} {four} {through} {last}\")\n";
        var followed = program.Replace("table through from Measure(Sq())\n", "", StringComparison.Ordinal).Replace(" {through}", "", StringComparison.Ordinal);
        Assert.Equal(["5 9 4 5"], Printed(followed, "keyword-declares-calls"));
        Assert.Equal((1, "", "error: unknown-name at program.kz:12\n"), Failed(program, "keyword-declares-calls-unmade"));
    }

    [Fact]
    public void A_call_not_followed_that_reads_a_name_of_an_enum_not_made_so_far_ends_with_unknown_name_at_the_read()
    {
        // J17, Q-b of pull request 747 (comment 7543424866): a call of an interface's method is not followed, and the method's read of a
        // name of an enum before the code of its use made it, which would give the zero of its type, for an enum that numbers no value 0
        // a value no case names, ends the making code with `unknown-name` at that read's line, before any line is printed (the owner,
        // 2026-12-13, issue 39, comment 7671176767, Q1 of the reading of pull request 792's round)
        const string program = "enum Mode {\n    A = 1,\n    B = 2\n}\n\nkeyword modename <name n> from <Mode start> {\n    Mode n = start\n}\n\n"
            + "interface Shape {\n    int Area()\n}\n\nclass Sq : Shape {\n    pub int Area() {\n        print(chosen.Number)\n        print(\"{chosen}\")\n        return 1\n    }\n}\n\n"
            + "int Measure(Shape s) => s.Area()\n\nMode Pick() => Mode.B\n\n" + Table + "table early from Measure(Sq())\nmodename chosen from Pick()\n\nprint(early)\nprint(chosen)\n";
        Assert.Equal((1, "", "error: unknown-name at program.kz:16\n"), Failed(program, "keyword-declares-zero-enum"));
    }

    [Fact]
    public void A_read_of_a_name_not_made_so_far_inside_an_attempt_gives_it_a_crash_of_the_kind_UnknownName()
    {
        // J17, U30 (the owner, 2026-12-13, issue 39, comment 7671176767, Q1 of the reading of pull request 792's round; the reading of
        // pull request 798's round, entries 21 and 24): the stop at run time of a read of a name not made so far is raised as an
        // exception of the run-time table is, so that an `attempt` around it gives `Crashed`, whose `Reason` is a `RuntimeError` of the
        // kind `UnknownName` (std's `RuntimeErrorOf`), and the making code goes on to the names after it, where the standard library
        // threw for an id it did not name and ended the process; the control, the same `attempt` around an index past a list's end,
        // gives the kind `IndexOutOfRange`
        const string shapes = "int Compute() => 5\n\ninterface Shape {\n    int Area()\n}\n\nclass Sq : Shape {\n    pub int Area() => last\n}\n\n"
            + "int Measure(Shape s) => s.Area()\n\nint Code(RuntimeKind kind) {\n    if kind == RuntimeKind.UnknownName {\n        return -2\n    }\n\n"
            + "    if kind == RuntimeKind.IndexOutOfRange {\n        return -3\n    }\n\n    return -1\n}\n\n";
        const string safe = "int Safe() {\n    v = attempt {\n        return Measure(Sq())\n    } else {\n        Crashed c => Code(c.Reason.Kind)\n    }\n\n    return v\n}\n\n";
        const string names = "table through from Safe()\ntable last from Compute()\n\nprint(\"{through} {last}\")\n";
        Assert.Equal(["-2 5"], Printed(shapes + safe + Table + names, "keyword-declares-attempt-unmade"));
        var index = safe.Replace("return Measure(Sq())", "xs = [1]\n        return xs[xs.Count]", StringComparison.Ordinal);
        Assert.Equal(["-3 5"], Printed(shapes + index + Table + names, "keyword-declares-attempt-index"));
    }

    /// <summary>A program that builds and fails at run time: its exit code, what it printed and its error.</summary>
    private (int Code, string Output, string Error) Failed(string program, string name)
    {
        var compilation = Compile(program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, name), "0", "1");
        return (run.Code, string.Join("\n", run.Output), run.Error);
    }

    [Fact]
    public void A_declaring_use_reads_its_type_slots_the_constants_of_the_names_before_it_and_its_inner_names_as_its_own()
    {
        // J17: a declaring template reads its type slots, as every template does (J5; the owner's instruction, issue 39, comment
        // 7543506745, for Q1 (a) of comment 7531555680), from constants and by code; a use made by code reads the constant of a name a use
        // before it made from one, a `string` among them, at the names' turn as before it, where a default reads a declared name; and a
        // loop's variable and a lambda's parameter of the use's own code, named like a variable of the top-level code, are that code's own
        var types = "keyword hold <name n> <type K> <K x> {\n    K n = x\n}\n\nkeyword keep <name n> <type K> <K x> {\n    K n = x\n    print(\"kept\")\n}\n\n"
            + "hold users 1\nkeep rate 2.5\nprint(users)\nprint(rate)\n";
        Assert.Equal(["kept", "1", "2.5"], Printed(types, "keyword-declares-type-slot"));
        const string labels = "keyword label <name n> <string text> {\n    n = text\n}\n\nkeyword echo <name n> of <name src> {\n    n = src\n    print(\"echo\")\n}\n\n"
            + "label first \"a\"\necho second of first\nprint(second)\n";
        Assert.Equal(["echo", "a"], Printed(labels, "keyword-declares-string-at-turn"));
        Assert.Equal(["echo", "a", "a"], Printed(labels + "\nstring G(string s = first) => s\n\nprint(G())\n", "keyword-declares-string-early"));
        var inner = "keyword table <name n> <block body> {\n    n = 1\n    body\n}\n\nx = 3\ntable users {\n    for x in [1, 2] {\n        print(x)\n    }\n"
            + "    f = (int x) => x + 1\n    print(f(1))\n}\nprint(users)\nprint(x)\n";
        Assert.Equal(["1", "2", "2", "1", "3"], Printed(inner, "keyword-declares-inner-names"));
    }

    [Fact]
    public void State_outside_a_function_reads_a_declared_name_that_a_constant_gives()
    {
        // J17: state outside a function (R13) reads a declared name, which the build makes before it (the owner, 2026-12-04, issue 713,
        // comment 7406714338, Q59); its initial value is a constant expression (R13), so a name made by code is `static-state` there, the
        // id a value that is no constant has (assumed: the build's reading of Q59)
        const string state = "static mut int total = four\n\nvoid Add() {\n    raw {\n        total = total + 1\n    }\n}\n\nAdd()\nraw {\n    print(total)\n}\n";
        var constant = Compile(Table + "table four from 4\n\n" + state, ["raw", "keywords"]);
        Assert.True(constant.Program is not null, string.Join("; ", constant.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(constant.Program, "keyword-declares-state"), "0", "1");
        Assert.Equal((0, "5", ""), (run.Code, string.Join('\n', run.Output), run.Error));
        var error = Assert.Single(Compile("int Compute() => 5\n\n" + Table + "table four from Compute()\n\n" + state, ["raw", "keywords"]).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        Assert.Equal((ErrorIds.StaticState, 9, "the initial value of `static mut` is a constant expression, as F12 counts one for a default value (R13)"), (error.Id, error.Line, error.Message));
    }

    [Theory]
    [InlineData("data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\nkeyword k <name c> <int id> {\n    c = Find(id) else {\n        NotFound => throw\n    }\n}\n\nprint(\"first\")\nk y 2\nprint(y)\n", 1, "error: thrown at program.kz:17:\nNotFound\n")]
    [InlineData("int Zero() => 0\n\nkeyword k <name c> <int d> {\n    c = 10 / d\n}\n\nprint(\"first\")\nk y Zero()\nprint(y)\n", 1, "error: divide-by-zero at program.kz:8\n")]
    [InlineData("List<int> Few() => [1, 2]\n\nkeyword k <name c> <int i> {\n    c = Few()[i]\n}\n\nprint(\"first\")\nk y 5\nprint(y)\n", 1, "error: index-out-of-range at program.kz:8\n")]
    public void A_making_that_fails_stops_the_program_before_the_top_level_code_at_the_declaring_use_s_line(string program, int code, string written)
    {
        // J17: a making that fails, a `throw` or a crash, stops the program before the first line of the top-level code, which prints
        // nothing, with the exit code and the text such a failure has in the top-level code, the error line naming the file and the line of
        // the declaring use, which stands on a line of its own after the template (the owner, 2026-12-04, issue 713, comment 7406714338, Q63)
        var compilation = Compile(program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, "keyword-declares-fails"), "0", "1");
        Assert.Equal((code, "", written), (run.Code, string.Join('\n', run.Output), run.Error));
    }
}
