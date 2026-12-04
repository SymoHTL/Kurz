using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The checker, rule by rule: the error id and the line each shape gets (E1, E2), the type each
/// declaration takes, and what it says <c>not supported</c> to. Every program stands inline; the
/// parser reads each one clean, since the checker reads a clean tree only.
/// </summary>
public sealed class CheckerTests
{
    /// <summary>The checker's reading of a program, with the grants a case's header line would give it, <c>raw</c>, <c>native</c> or both (R7).</summary>
    private static (DiagnosticBag Diagnostics, Checker Checker) Check(string program, string grants = "")
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        Assert.Empty(diagnostics.Items);
        var checker = Checker.Check(tree, diagnostics, grants.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return (diagnostics, checker);
    }

    [Theory]
    [InlineData("within 2 {\n}", "type-mismatch")]
    [InlineData("long x = 3\nwithin x {\n}", "type-mismatch")]
    [InlineData("longduration d = 2s\nwithin d {\n}", "type-mismatch")]
    [InlineData("duration? d = null\nwithin d {\n}", "nullable-unchecked")]
    [InlineData("duration d = 2s\nwithin d {\n}", null)]
    [InlineData("within 2s + 1ms {\n}", null)]
    [InlineData("void Stop() {\n}\n\nwithin Stop() {\n}", "syntax")]
    public void The_bound_of_a_within_is_a_duration(string program, string? id)
    {
        // U40: a bound of another type is `type-mismatch` at its line, a `longduration` among them; a nullable one is N2's
        // `nullable-unchecked`, and a call with a `void` success O10's `syntax`, as a condition's are (assumed in section 6, U40: the
        // forms of section 6 write a duration and name no other type)
        var line = program.Split('\n').Length - 1;
        Assert.Equal(id is null ? [] : [(id, line)], Errors(program));
    }

    [Theory]
    [InlineData("within 0s {\n}", "bound-not-positive")]
    [InlineData("within -1s {\n}", "bound-not-positive")]
    [InlineData("within 0ms {\n}", "bound-not-positive")]
    [InlineData("within (0s) {\n}", "bound-not-positive")]
    [InlineData("within 0 {\n}", "type-mismatch")]
    [InlineData("within 0.5ns {\n}", "inexact-literal")]
    [InlineData("within 0s + 0s {\n}", "bound-not-positive")]
    [InlineData("within 1s - 1s {\n}", "bound-not-positive")]
    [InlineData("within 2s * 0 {\n}", "type-mismatch")]
    [InlineData("within 5000000000s + 5000000000s {\n}", "constant-overflow")]
    [InlineData("within 1ns {\n}", null)]
    [InlineData("within 1s + 1s {\n}", null)]
    [InlineData("duration d = 0s\nwithin d {\n}", null)]
    public void A_bound_of_zero_or_less_that_the_checker_folds_is_bound_not_positive(string program, string? id)
    {
        // U40: a constant bound of 0 ns or less, as T25 reads a constant, a literal or one folded from literals (T6), its unary minus,
        // brackets, a sum and a difference among them, is `bound-not-positive` at its line (the owner, 2026-11-20, #519, comment
        // 7051492844, "T4 (2)"; assumed: T77 of comment 7055305138, and T79 of it as corrected on 2026-11-21), where 1 ns and a sum of 2 s
        // are bounds (the product pass's default, comment 7055304984); a literal of another type, and a product of a time and a number,
        // which `*` does not take (T18, T13), has its `type-mismatch`, and a literal or a fold with an error of its own that error, alone
        // (E1); a variable's name, whatever it was given, is read at run time (ActorTests)
        var line = program.Split('\n').Length - 1;
        Assert.Equal(id is null ? [] : [(id, line)], Errors(program));
    }

    [Fact]
    public void The_text_of_bound_not_positive_names_the_form_and_the_bound()
    {
        // U40, U41: the text names the form, a block's, a call's clause's or a declaration's, and the bound as written (assumed: T77 of
        // comment 7055305138)
        string Message(string program) => Assert.Single(Check(program).Diagnostics.Items).Message;
        Assert.Equal("the bound of `within` is 0s; a bound is positive (U40)", Message("within 0s {\n}"));
        Assert.Equal("the bound of `within` is (-1s); a bound is positive (U40)", Message("within (-1s) {\n}"));
        Assert.Equal("the bound of `within` is 1s - 1s; a bound is positive (U40)", Message("within 1s - 1s {\n}"));
        Assert.Equal("the bound of the call's `within` is 0ms; a bound is positive (U41, U40)", Message(Store + "print(s.Get() within 0ms)"));
        Assert.Equal("the bound of the declaration's `within` is -1s; a bound is positive (U41, U40)",
            Message("actor Store {\n    pub int Get() within -1s => 1\n}\n\ns = spawn Store()\nprint(s.Get())"));
    }

    /// <summary>An actor of two methods, <c>Get</c>, whose call waits, and <c>Run</c>, which a <c>send</c> takes, made in <c>s</c>: seven lines.</summary>
    private const string Store = "actor Store {\n    pub int Get() => 1\n    pub void Run() {\n    }\n}\n\ns = spawn Store()\n";

    [Theory]
    [InlineData(Store + "print(s.Get() within 2)", "type-mismatch")]
    [InlineData(Store + "long x = 3\nprint(s.Get() within x)", "type-mismatch")]
    [InlineData(Store + "longduration d = 2s\nprint(s.Get() within d)", "type-mismatch")]
    [InlineData(Store + "duration? d = null\nprint(s.Get() within d)", "nullable-unchecked")]
    [InlineData(Store + "void Stop() {\n}\n\nprint(s.Get() within Stop())", "syntax")]
    [InlineData(Store + "print(s.Missing() within 2)", "unknown-name")]
    [InlineData(Store + "duration d = 2s\nprint(s.Get() within d)", null)]
    [InlineData(Store + "print(s.Get() within (2s + 1ms))", null)]
    [InlineData(Store + "print(s.Get() within 2s + 1ms)", "type-mismatch")]
    [InlineData(Store + "print(s.Get() within 0s)", "bound-not-positive")]
    [InlineData(Store + "print(s.Get() within -1s)", "bound-not-positive")]
    [InlineData(Store + "print(s.Get() within (1s - 1s))", "bound-not-positive")]
    [InlineData(Store + "print(s.Get() within 1ns)", null)]
    public void The_bound_of_a_calls_clause_is_a_duration(string program, string? id)
    {
        // U39, U40: the clause's bound is read as a block's is: a value of another type is `type-mismatch` at its line, a nullable one
        // `nullable-unchecked` and a call with a `void` success `syntax` (O10); a call that reports its own error has its bound read with
        // no diagnostic of its own (E1); a constant of zero or less, a literal or one folded from literals in brackets, is
        // `bound-not-positive` (U41; the owner, 2026-11-20, "T4 (2)"; assumed: T77 and T80 of comment 7055305138, and T79 of it as corrected
        // on 2026-11-21), where 1 ns is a bound; the bound is a unary expression, so that `+ 1ms` adds to the call's `int` (assumed: T12 of
        // comment 6967625156)
        var line = program.Split('\n').Length;
        Assert.Equal(id is null ? [] : [(id, line)], Errors(program));
    }

    [Theory]
    [InlineData("print(s.Take(move xs) within Bound(xs))", "used-after-move")]
    [InlineData("print(s.Take(copy xs) within Bound(xs))", null)]
    [InlineData("print(s.Take(move xs) within Bound([3]))\nprint(xs.Count)", "used-after-move")]
    [InlineData("print(s.Both(move xs, s.Take([3]) within Bound(xs)))", "used-after-move")]
    public void The_bound_of_a_calls_clause_runs_after_its_arguments_and_reads_no_variable_they_moved(string tail, string? id)
    {
        // U39, U12, F12: the bound runs after the call's arguments, as a later argument does, so a read of what an argument moved is
        // `used-after-move` at the read's line, and so is a read in the clause of a call that a later argument makes
        var program = "actor Store {\n    pub int Take(List<int> items) => items.Count\n\n    pub int Both(List<int> items, int n) => items.Count + n\n}\n\n" +
            "duration Bound(List<int> ys) {\n    print(ys.Count)\n    return 1s\n}\n\ns = spawn Store()\nxs = [1, 2]\n" + tail;
        Assert.Equal(id is null ? [] : [(id, program.Split('\n').Length)], Errors(program));
    }

    [Theory]
    [InlineData("print(s.Take(xs, Count(mut xs)))", "changed-while-held")]
    [InlineData("print(s.Take(xs, 1) within Grow(mut xs))", "changed-while-held")]
    [InlineData("mut zs = [3]\nprint(s.Take(xs, 1) within Grow(mut zs))", null)]
    [InlineData("mut zs = [3]\nprint(s.Take(xs, 1) within Pair(zs, Count(mut zs)))", "changed-while-held")]
    public void The_bound_of_a_calls_clause_changes_nothing_its_arguments_still_hold(string tail, string? id)
    {
        // U39, M7, F12: the bound runs after the call's arguments, as a later argument does, so a change it makes of a value an argument
        // still holds is `changed-while-held` at the bound's line, as one an argument makes is, and the bound's own parts are read as a
        // call's are
        var program = "actor Store {\n    pub int Take(List<int> items, int n) => items.Count + n\n}\n\nint Count(mut List<int> ys) {\n    ys.Add(3)\n    return 1\n}\n\n" +
            "duration Grow(mut List<int> ys) {\n    ys.Add(3)\n    return 1s\n}\n\nduration Pair(List<int> ys, int n) {\n    print(ys.Count + n)\n    return 1s\n}\n\n" +
            "s = spawn Store()\nmut xs = [1, 2]\n" + tail;
        Assert.Equal(id is null ? [] : [(id, program.Split('\n').Length)], Errors(program));
    }

    [Theory]
    [InlineData("print(s.Get() within Swap(mut s))", "changed-while-held")]
    [InlineData("mut t = spawn Store()\nprint(s.Get() within Swap(mut t))\nprint(t.Get())", null)]
    [InlineData("mut ss = [s]\nprint(ss[0].Get() within Clear(mut ss))", "changed-while-held")]
    public void The_bound_of_a_calls_clause_changes_nothing_its_callee_was_read_from(string tail, string? id)
    {
        // U39, M7: the callee's reference is read before the arguments and the bound, so a bound that changes the variable it was read
        // from, or the list it was read from as an item, is `changed-while-held` at its line, as an argument that does is; `Swap`'s and
        // `Clear`'s parameters are named apart from the program's variables, so that the row has that one error (F16)
        var program = "actor Store {\n    pub int Get() => 1\n}\n\nduration Swap(mut Store other) {\n    other = spawn Store()\n    return 1s\n}\n\n" +
            "duration Clear(mut List<Store> held) {\n    held.Clear()\n    return 1s\n}\n\nmut s = spawn Store()\n" + tail;
        Assert.Equal(id is null ? [] : [(id, program.Split('\n').Length)], Errors(program));
    }

    [Theory]
    [InlineData(Store + "send s.Run() within 2s", 8)]
    [InlineData(Store + "send s.Run() within 2", 8)]
    [InlineData(Store + "duration d = 2s\nsend s.Run() within d", 9)]
    [InlineData("int F() => 1\n\nprint(F() within 2s)", 3)]
    [InlineData("class Box {\n    pub int Get() => 1\n}\n\nb = Box()\nprint(b.Get() within 2s)", 6)]
    [InlineData("actor Store {\n    pub int Get() => 1\n    pub int Twice() => Get() within 2s\n}", 3)]
    [InlineData("actor Store {\n    pub int Get() => 1\n    pub int Twice() => this.Get() within 2s\n}", 3)]
    public void A_clause_on_a_call_that_is_no_call_of_an_actors_method_that_waits_is_syntax(string program, int line)
    {
        // U39, U41: a clause bounds a call of an actor's method through a reference, which waits (U4); after `send` (U6), on a function's
        // call, a class's method's and an actor's own method called inside it it is `syntax`, as `send` before what is no call of an
        // actor's method is (U14) (U41; assumed: T11 of comment 6967625156), its bound read with no diagnostic, a variable it reads
        // counted as read and a bound of another type adding no `type-mismatch` (U41, E1; assumed: a reading of the build)
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Theory]
    [InlineData("int F() within 2s => 1\n\nprint(F())", 1)]
    [InlineData("class Box {\n    pub int Get() within 2s => 1\n}\n\nprint(Box().Get())", 2)]
    [InlineData("data Point(int X) {\n    pub int Twice() within 2s => X * 2\n}\n\nprint(Point(1).Twice())", 2)]
    [InlineData("interface Shape {\n    int Area() within 2s\n}", 2)]
    [InlineData("actor Store {\n    int Get() within 2s => 1\n    pub int Twice() => Get() + Get()\n}", 2)]
    public void A_clause_on_a_declaration_that_is_no_message_is_syntax(string program, int line)
    {
        // U39, U41: a declaration's clause bounds the calls through a reference of a message, a `pub` method of an actor (U4, U9); on a
        // function, a class's, a data type's or an interface's method and an actor's method without `pub` it is `syntax` (U41; assumed:
        // T11 of comment 6967625156)
        Assert.Equal([(ErrorIds.Syntax, line)], Errors(program));
    }

    [Theory]
    [InlineData("pub int Get() within 2 => 1", "type-mismatch")]
    [InlineData("pub int Get() within 2.5 => 1", "type-mismatch")]
    [InlineData("pub int Get() within 2mb => 1", "type-mismatch")]
    [InlineData("pub int Get() within 2s => 1", null)]
    [InlineData("pub int Get() within 0s => 1", "bound-not-positive")]
    [InlineData("pub int Get() within -1s => 1", "bound-not-positive")]
    [InlineData("pub int Get() within 0 => 1", "type-mismatch")]
    public void The_literal_of_a_declarations_clause_is_a_duration(string method, string? id)
    {
        // U39, U40, U41: the literal is read as a block's bound is, of another type `type-mismatch` at its line, zero or less
        // `bound-not-positive`, its sign included (U41; the owner, 2026-11-20, "T4 (2)"; assumed: T77 and T80 of comment 7055305138), the
        // literal standing alone (U41; assumed: T13 of comment 6967625156)
        Assert.Equal(id is null ? [] : [(id, 2)], Errors($"actor Store {{\n    {method}\n}}\n\ns = spawn Store()\nprint(s.Get())"));
    }

    [Fact]
    public void An_actor_the_checker_does_not_read_has_no_error_of_its_declarations_clauses()
    {
        // U41, U2, U1, E1: an actor with a constructor in its body has the one diagnostic of that constructor, and one with a `static`
        // method that method's `not supported`, its methods unread (U41; assumed: a reading of the build)
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("actor Store {\n    Store() {\n    }\n\n    pub int Get() within 2 => 1\n}"));
        NotSupportedAt(2, "U1", "actor Store {\n    static int F() => 1\n\n    pub int Get() within 2 => 1\n}");
    }

    /// <summary>The compile errors of a program the checker reads in full, by line.</summary>
    private static List<(string Id, int Line)> Errors(string program, string grants = "")
    {
        var (diagnostics, _) = Check(program, grants);
        Assert.DoesNotContain(diagnostics.Items, d => !d.IsError);
        return diagnostics.Sorted.Select(d => (d.Id, d.Line)).ToList();
    }

    /// <summary>The message of the one diagnostic of a program, which is an error.</summary>
    private static string ErrorText(string program)
    {
        var (diagnostics, _) = Check(program);
        var error = Assert.Single(diagnostics.Items);
        Assert.True(error.IsError, error.ToString());
        return error.Message;
    }

    /// <summary>What the checker does not read, as <c>line: construct</c>; the helper asserts that no diagnostic of the program is an error.</summary>
    private static List<string> NotSupported(string program, string grants = "")
    {
        var (diagnostics, _) = Check(program, grants);
        Assert.DoesNotContain(diagnostics.Items, d => d.IsError);
        Assert.NotEmpty(diagnostics.Items);
        return diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList();
    }

    /// <summary>The one diagnostic of a program, a <c>not supported</c> at the line given that names the rule given, whatever its wording.</summary>
    private static void NotSupportedAt(int line, string rule, string program)
    {
        var only = Assert.Single(NotSupported(program));
        Assert.StartsWith($"{line}: ", only);
        Assert.EndsWith($"({rule})", only);
    }

    /// <summary>The type of a top-level variable of a program the checker reads clean.</summary>
    private static string TypeOf(string program, string variable)
    {
        var (diagnostics, checker) = Check(program);
        Assert.Empty(diagnostics.Items);
        return checker.TopLevelVariables[variable].Text;
    }

    private static void Clean(string program, string grants = "")
    {
        var (diagnostics, _) = Check(program, grants);
        Assert.Empty(diagnostics.Items);
    }

    // ---- variables (chapter 2) ------------------------------------------------------------------

    [Theory]
    [InlineData("x = 4\nprint(x)", "x", "int")]
    [InlineData("mut x = 4\nx = 5\nprint(x)", "x", "int")]
    [InlineData("int x = 4\nprint(x)", "x", "int")]
    [InlineData("s = \"ok\"\nprint(s)", "s", "string")]
    [InlineData("yes = true\nprint(yes)", "yes", "bool")]
    [InlineData("c = 'a'\nprint(c)", "c", "char")]
    [InlineData("half = 0.5\nprint(half)", "half", "double")]
    [InlineData("f = 0.5f\nprint(f)", "f", "float")]
    [InlineData("m = 1.5m\nprint(m)", "m", "decimal")]
    [InlineData("d = 90min\nprint(d)", "d", "duration")]
    [InlineData("big = 4000000000\nprint(big)", "big", "long")]
    [InlineData("most = 18446744073709551615\nprint(most)", "most", "ulong")]
    [InlineData("xs = List<int>()\nprint(xs.Count)", "xs", "List<int>")]
    public void A_variable_takes_the_type_of_its_first_value(string program, string variable, string type)
    {
        // V1 to V4, T1: one type, fixed at the declaration; L10, L11, L14 for the literals
        Assert.Equal(type, TypeOf(program, variable));
    }

    [Fact]
    public void An_unused_variable_is_reported_at_its_declaration()
    {
        // V5: never read; V6: being assigned again does not count
        Assert.Equal([(ErrorIds.UnusedVariable, 2)], Errors("x = 1\ny = 2\nprint(x)"));
        Assert.Equal([(ErrorIds.UnusedVariable, 1)], Errors("mut x = 1\nx = 2"));
    }

    [Fact]
    public void A_variable_a_mut_method_a_path_assignment_or_a_mut_argument_reads_counts_as_used()
    {
        // M4: `p.X = 3` is short for `p = p with { X = 3 }`, which reads `p`; the add and the mut argument hand the value to code that reads
        // it; V6's second assignment of a whole value (above) reads nothing
        Clean("mut xs = List<int>()\nxs.Add(1)");
        Clean("data Point(int X, int Y)\n\nmut p = Point(1, 2)\np.X = 3");
        Clean("void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nmut numbers = List<int>()\nFill(mut numbers)");
    }

    [Fact]
    public void A_parameter_and_a_loop_variable_that_are_never_read_are_no_error()
    {
        // V13; a binding of a match arm too (the reading in the README: the arm declares it)
        Clean("int Three(int ignored) => 3\n\nfor i in 0..<2 {\n    print(Three(1))\n}");
        Clean("data Found(int Id)\ndata NotFound\n\nvoid Show(Found | NotFound v) {\n    match v {\n        Found f => print(1)\n        NotFound => print(0)\n    }\n}\n\nShow(NotFound)");
    }

    [Fact]
    public void An_error_in_a_construct_over_several_lines_is_reported_at_the_line_of_the_part_that_is_wrong()
    {
        // E1: an argument reports its own line, a binary operator its operator's line
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("int Add(int a, int b) => a + b\n\nprint(Add(1,\n    \"two\"))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(1 +\n    \"two\")"));
    }

    [Fact]
    public void A_second_assignment_without_mut_is_assign_immutable_at_the_assignment()
    {
        // V7; F8 for a parameter; C6's variable is immutable too (the reading)
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("x = 1\nprint(x)\nx = 2"));
        Assert.Equal([(ErrorIds.AssignImmutable, 2)], Errors("int Next(int n) {\n    n = n + 1\n    return n\n}\n\nprint(Next(1))"));
        Assert.Equal([(ErrorIds.AssignImmutable, 2)], Errors("for i in 0..<2 {\n    i = 5\n}"));
    }

    [Fact]
    public void An_assignment_inside_a_block_is_to_the_outer_variable_and_a_written_type_always_declares()
    {
        // V8, V9
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("x = 1\nif x > 0 {\n    x = 2\n}\nprint(x)"));
        Clean("mut x = 1\nif x > 0 {\n    x = 2\n}\nprint(x)");
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("x = 1\nint x = 2\nprint(x)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("x = 1\nmut x = 2\nprint(x)"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("x = 1\nif x > 0 {\n    mut int x = 2\n    print(x)\n}"));
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("x = \"a\"\nmut xs = List<int>()\nxs.Add(1)\nfor x in xs {\n    print(x + 1)\n}\nprint(x)")); // E1: the inner `x` is bound to no type, so `x + 1` is no second error and the outer `x` is untouched
    }

    [Fact]
    public void A_variable_is_visible_to_the_end_of_its_block()
    {
        // V10: not C#'s whole-block scope: the second `y` is a new variable
        Assert.Equal([(ErrorIds.UnknownName, 6)], Errors("x = 1\nif x > 0 {\n    y = x + 1\n    print(y + 1)\n}\nprint(y)"));
        Clean("x = 1\nif x > 0 {\n    y = x + 1\n    print(y)\n}\ny = 2\nprint(y)");
    }

    [Fact]
    public void A_declaration_named_as_a_function_a_type_or_print_is_redeclared()
    {
        // V9's reading: a function's and a type's name is visible in the whole file (F6), and so is `print` (A1)
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("int Add(int a, int b) => a + b\n\nAdd = 1\nprint(Add(1, 2))"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("data User(int Id)\n\nUser = 1\nprint(User(1).Id)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("print = 1\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("int F(int print) => print\n\nprint(F(1))")); // a parameter, as a local
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data List(int X)\n\nprint(1)")); // a type named as a built-in could never be named (M9, T17)
    }

    [Fact]
    public void A_call_of_a_function_refused_as_redeclared_reports_nothing_more()
    {
        // E1 with V9: the declaration is the one error, as for a variable named so; the call's arguments are still checked, and a
        // name another declaration has keeps that one's reading
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("int File() => 1\nprint(File())"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("int Sha256(int x) => x\nint y = Sha256(1, 2) + 1\nprint(y)"));
        Assert.Equal([(ErrorIds.Redeclared, 1), (ErrorIds.UnknownName, 2)], Errors("int File(int x) => x\nprint(File(nothing))")); // the argument's own defect
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.TypeMismatch, 3)], Errors("data User(int Id)\nint User() => 1\nprint(User(\"a\").Id)")); // the data type's construction
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.TypeMismatch, 4)], Errors("static mut long total = 0\nlong total() => 1\nraw {\n    print(total())\n}", grants: "raw")); // the state's call (F11)
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.Syntax, 3)], Errors("enum Color { Red }\nint Color() => 1\nprint(Color())")); // the enum's form (D18)
        Assert.Equal([(ErrorIds.Redeclared, 1), (ErrorIds.ArgumentMismatch, 2)], Errors("int print() => 1\nprint()")); // `print`'s one value (A1)
        Assert.Equal([(ErrorIds.Redeclared, 1), (ErrorIds.ArgumentMismatch, 2)], Errors("int List() => 1\nxs = List<int>(\"a\")\nprint(xs.Count)")); // M9
        Assert.Equal([(ErrorIds.Redeclared, 1), (ErrorIds.ArgumentMismatch, 2)], Errors("int Map() => 1\nm = Map<int, int>(1)\nprint(m.Count)")); // M9
        Assert.Equal([(ErrorIds.Redeclared, 1), (ErrorIds.ArgumentMismatch, 2)], Errors("int Bytes() => 1\nb = Bytes(1, 2)\nprint(b.Count)")); // M9
        Assert.Equal([(ErrorIds.Redeclared, 5), (ErrorIds.TypeMismatch, 7)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nint abs(int n) => n\nraw {\n    print(abs(\"a\"))\n}", grants: "raw native")); // the C call's argument (R16)

        // the bare name keeps the other declaration's reading too, a type's that no value stands for (D2), where a type every file sees
        // has it, whose name the text of the function's declaration says, with the rule that declares it, as a type's declaration of it does
        Assert.Equal([(ErrorIds.Redeclared, 1), (ErrorIds.Syntax, 5)], Errors("void IoError() {\n    print(1)\n}\n\nx = IoError\nprint(x)"));
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.Syntax, 6)], Errors("data User(int Id)\nvoid User() {\n    print(1)\n}\n\nx = User\nprint(x)"));
        Assert.Equal("`IoError` is a data type every file sees, declared before the file's own types (S1, V9)", Check("void IoError() {\n    print(1)\n}\n\nprint(1)").Diagnostics.Sorted.Single().Message);
        Assert.Equal("`IoKind` is an enum every file sees, declared before the file's own types (S1, V9)", Check("int IoKind() => 1\n\nprint(1)").Diagnostics.Sorted.Single().Message);
        Assert.Equal("the name `File` is declared already (V9)", Check("int File() => 1\nprint(File())").Diagnostics.Sorted.Single().Message);
    }

    [Fact]
    public void Args_given_a_value_among_the_top_level_statements_is_redeclared()
    {
        // S13 with V9: the checker's reading of the question S13 and section 14 of the record hold open, `assign-immutable` under V8 the
        // other; no corpus case stands on it
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("args = [\"a\"]\nprint(args)"));
    }

    // ---- literals and their reach (L10, L11, L14, L17) -------------------------------------------

    [Theory]
    [InlineData("byte b = 200\nprint(b)", "b", "byte")]
    [InlineData("long big = 2147483647 + 1\nprint(big)", "big", "long")]
    [InlineData("byte c = 200 + 50\nprint(c)", "c", "byte")]
    [InlineData("sbyte low = -100\nprint(low)", "low", "sbyte")]
    [InlineData("sbyte x = -128\nprint(x)", "x", "sbyte")]
    [InlineData("int y = -2147483648\nprint(y)", "y", "int")]
    [InlineData("double d = 1 / 2\nprint(d)", "d", "double")]
    [InlineData("float f = 1 + 2.5\nprint(f)", "f", "float")]
    [InlineData("decimal m = 1 + 2\nprint(m)", "m", "decimal")]
    [InlineData("byte b = 255 +% 1\nprint(b)", "b", "byte")]
    [InlineData("x = 1 + 2.5\nprint(x)", "x", "double")]
    [InlineData("x = 10 / 4.0\nprint(x)", "x", "double")]
    [InlineData("uint u = 5\nx = u + 1\nprint(x)", "x", "uint")]
    [InlineData("byte b = 1\nx = b + 1.5\nprint(x)", "x", "double")]
    [InlineData("byte b = 1\nx = b + 300.0\nprint(x)", "x", "double")]
    [InlineData("x = long(2147483647 + 1)\nprint(x)", "x", "long")]
    [InlineData("x = int(2.5)\nprint(x)", "x", "int")]
    [InlineData("f = float(1e300)\nprint(f)", "f", "float")]
    [InlineData("longduration l = 100000days\nprint(l)", "l", "longduration")]
    [InlineData("x = 2kb\nprint(x)", "x", "int")]
    [InlineData("short s = -(5)\nprint(s)", "s", "short")]
    [InlineData("short s = -(1 + 2)\nprint(s)", "s", "short")]
    [InlineData("byte m = ~0x0F\nprint(m)", "m", "byte")]
    [InlineData("x = byte(200) + byte(100)\nprint(x)", "x", "int")]
    public void A_written_or_expected_type_reaches_the_literals_of_a_constant_expression(string program, string variable, string type)
    {
        // L17: the whole expression when it is made of literals; an integer literal beside an operand that has a type takes that type, while
        // a fraction literal keeps its own (`b + 1.5` on a byte is a double); a conversion reaches the integer literals inside it and leaves a
        // fraction or exponent literal its own type, so `float(1e300)` converts a double to a float, which T26 makes an infinity and no error;
        // `-` and `~` before an expression of literals fold in the type the context reached it with, as the binary operators do, since T28's
        // promotion is for the operands of a run-time operation (L17), so `~0x0F` as a byte is 240; a conversion is no literal, so the sum of
        // two converted constants is promoted (T28) and `byte(200) + byte(100)` is the `int` 300
        Assert.Equal(type, TypeOf(program, variable));
    }

    [Theory]
    [InlineData("byte c = 300\nprint(c)", 1)]
    [InlineData("print(99999999999999999999)", 1)]
    [InlineData("byte c = 200 + 100\nprint(c)", 1)]
    [InlineData("byte c = 200 + 100 - 100\nprint(c)", 1)]
    [InlineData("byte b = 1\nprint(b + 300)", 2)]
    [InlineData("byte sum = 1\nprint(sum +% 300)", 2)]
    [InlineData("x = 2147483647 + 1\nprint(x)", 1)]
    [InlineData("x = 2147483647 + 1 +% 0\nprint(x)", 1)]
    [InlineData("x = 1e400\nprint(x)", 1)]
    [InlineData("x = 3.5e38f\nprint(x)", 1)]
    [InlineData("float f = 1e300\nprint(f)", 1)]
    [InlineData("float f = 400000000000000000000000000000000000000\nprint(f)", 1)]
    [InlineData("print(byte(300))", 1)]
    [InlineData("print(int(1e10))", 1)]
    [InlineData("print(int(1.0 / 0.0))", 1)]
    [InlineData("print(decimal(1e30))", 1)]
    [InlineData("uint u = -1\nprint(u)", 1)]
    [InlineData("print(-5U)", 1)]
    [InlineData("print(decimal(79228162514264337593543950336.0))", 1)]
    [InlineData("duration d = 200000days\nprint(d)", 1)]
    [InlineData("byte b = -(5)\nprint(b)", 1)]
    public void A_constant_that_does_not_fit_the_type_it_takes_is_constant_overflow(string program, int line)
    {
        // T6, L10, L11, L17, T29: wherever the literal stands, and one operation at a time; `b + 300` on a byte is 300 as a byte, since the
        // literal takes the other operand's type (L17) before the operation's type is found (T28); a `-` written directly before a literal
        // belongs to the literal (L17), so `uint u = -1` is the literal -1 under `uint` and `-5U` the literal -5, which fits none of the types
        // the suffix names (L10): neither is the `-` on a `uint` value that no rule gives a meaning (the not-supported theory below); `-(5)`
        // under a byte folds in the byte its literal takes (L17); the double that equals 2^96 lies one above the range of decimal
        Assert.Equal([(ErrorIds.ConstantOverflow, line)], Errors(program));
    }

    [Fact]
    public void An_integer_literal_beyond_the_range_of_double_that_a_floating_type_reaches_is_constant_overflow()
    {
        // T6, L11: the same bound as for a literal with an exponent
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("double d = 1" + new string('0', 310) + "\nprint(d)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("x = double(1" + new string('0', 310) + ")\nprint(x)"));
        // L11 at the edge, with T23's rounding to the nearest (assumed in T23: a tie to the even one, beyond the largest to an infinity):
        // the halfway point between the largest double and 2^1024 rounds to 2^1024, beyond the range, where a fold that cut it gave the
        // largest double; one below it rounds to the largest double, the control
        var half = System.Numerics.BigInteger.Pow(2, 1024) - System.Numerics.BigInteger.Pow(2, 970);
        var halfway = half.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var below = (half - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("double d = " + halfway + "\nprint(d)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("x = double(" + halfway + ")\nprint(x)"));
        Assert.Empty(Errors("double d = " + below + "\nprint(d)"));
        Assert.Empty(Errors("x = double(" + below + ")\nprint(x)"));
    }

    [Fact]
    public void MaxValue_and_MinValue_of_a_number_type_are_constants_that_fold()
    {
        // T2, T6: C#'s limits of every number type, each a constant: one past an integer's or a decimal's is constant-overflow, a floating
        // one folds to an infinity, and one is a parameter's default (F12); a type that is no number has neither
        foreach (var type in new[] { "sbyte", "byte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "decimal" })
        {
            Assert.Empty(Errors($"print({type}.MaxValue)\nprint({type}.MinValue)"));
        }

        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("print(int.MaxValue + 1)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("print(ulong.MinValue - 1)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("print(decimal.MaxValue + 1)"));
        Assert.Empty(Errors("print(int.MaxValue +% 1)"));
        Assert.Empty(Errors("print(double.MaxValue * 2)"));
        Assert.Empty(Errors("long x = long(int.MaxValue) + 1\nprint(x)"));
        Assert.Empty(Errors("void Show(int n = int.MaxValue) {\n    print(n)\n}\nShow()"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(int.Epsilon)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(bool.MaxValue)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(duration.MaxValue)"));
    }

    [Fact]
    public void A_fraction_literal_under_a_written_integer_type_is_type_mismatch_as_a_literal_under_a_string_is()
    {
        // L10, L17
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("int i = 1 + 2.5\nprint(i)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("string s = 300\nprint(s)"));
    }

    [Fact]
    public void A_wrapping_operator_folds_a_constant_by_wrapping_and_takes_integers_only()
    {
        // T6, T12: `2147483647 +% 1` is `-2147483648`; two literals of one type wrap in that type (L17), so `200 +% 100` as bytes is 44;
        // a floating-point operand is type-mismatch
        Clean("print(2147483647 +% 1)");
        Assert.Equal("byte", TypeOf("byte b = 200 +% 100\nprint(b)", "b"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("d = 1.0\nprint(d +% 1.0)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("byte sum = 1\nprint(sum +% 1.5)"));
    }

    [Fact]
    public void A_unit_literal_whose_fraction_falls_on_no_whole_nanosecond_or_byte_is_inexact_literal()
    {
        // L14
        Assert.Equal([(ErrorIds.InexactLiteral, 1)], Errors("print(0.0000000001s)"));
        Assert.Equal([(ErrorIds.InexactLiteral, 1)], Errors("print(1.3kb)"));
        Clean("print(1.5s)\nprint(0.5h)\nprint(1.5kb)\nprint(1.00025s)");
    }

    // ---- types and operators (chapter 3) ----------------------------------------------------------

    [Fact]
    public void A_value_of_another_type_is_type_mismatch()
    {
        // T1
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut x = 1\nx = \"one\"\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("int seconds = 30s\nprint(seconds)"));
    }

    [Fact]
    public void A_wider_integer_into_a_narrower_one_is_narrowing_conversion_and_the_other_way_widens()
    {
        // T7, T8, T23, T28
        Assert.Equal([(ErrorIds.NarrowingConversion, 2)], Errors("long big = 5\nint small = big\nprint(small)"));
        Assert.Equal([(ErrorIds.NarrowingConversion, 3)], Errors("byte a = 200\nbyte b = 100\nbyte c = a + b\nprint(c)"));
        Clean("int small = 5\nlong big = small\nprint(big)");
        Clean("byte b = 200\nint i = 5\nprint(b + i)\ndouble d = i\nprint(d / 2)");
        Clean("long big = 5\nint small = int(big)\nprint(small)");
    }

    [Theory]
    [InlineData("uint u = 200\nint i = 5\nprint(u + i)", 3)]
    [InlineData("int i = 5\nuint u = i\nprint(u)", 2)]
    [InlineData("ulong u = 1\nlong l = 1\nprint(u + l)", 3)]
    [InlineData("uint u = 1\nint i = 1\nprint(u < i)", 3)]
    [InlineData("byte a = 1\nsbyte b = 1\nprint(a +% b)", 3)]
    [InlineData("int a = 0\nuint n = 3\nfor i in a..<n {\n    print(i)\n}", 3)]
    [InlineData("sbyte s = 1\nuint u = 1\nprint(s + u)", 3)]
    [InlineData("short s = 1\nulong u = 1\nprint(s + u)", 3)]
    public void Signed_and_unsigned_do_not_meet(string program, int line)
    {
        // T9: judged on the two operand types as written, before the promotion of T28. Two narrow operands are an `int` whatever their
        // signedness, an unsigned narrow operand beside a `uint` or a `ulong` takes that type (T28), and T23 widens `uint` into `long`; what is
        // left is a `uint` or a `ulong` beside a signed type it does not widen into, a narrow signed one included: a signed narrow operand is
        // never promoted into an unsigned type, so `sbyte + uint` (a `long` in C#) and `short + ulong` are this error. The wrapping operators
        // mix no signedness whatever the widths (T28); `-` on a `uint` or a `ulong` value is not read (the not-supported theory below)
        Assert.Equal([(ErrorIds.SignMix, line)], Errors(program));
    }

    [Theory]
    [InlineData("byte a = 200\nbyte b = 100\nx = a + b\nprint(x)", "x", "int")]
    [InlineData("sbyte a = 1\nbyte b = 1\nx = a + b\nprint(x)", "x", "int")]
    [InlineData("uint u = 1\nbyte b = 1\nx = u + b\nprint(x)", "x", "uint")]
    [InlineData("long l = 1\nbyte b = 1\nx = l + b\nprint(x)", "x", "long")]
    [InlineData("ulong u = 1\nuint v = 1\nx = u + v\nprint(x)", "x", "ulong")]
    [InlineData("uint u = 1\nlong l = 1\nx = u + l\nprint(x)", "x", "long")]
    [InlineData("byte a = 1\nx = a << 1\nprint(x)", "x", "int")]
    [InlineData("byte a = 200\nbyte b = 100\nx = a +% b\nprint(x)", "x", "byte")]
    [InlineData("ushort c = 1\nbyte a = 1\nx = c +% a\nprint(x)", "x", "ushort")]
    [InlineData("byte a = 1\nx = -a\nprint(x)", "x", "int")]
    [InlineData("byte a = 1\nx = ~a\nprint(x)", "x", "int")]
    [InlineData("float f = 1\nint i = 1\nx = f * i\nprint(x)", "x", "float")]
    [InlineData("float f = 1\ndouble d = 1\nx = f * d\nprint(x)", "x", "double")]
    [InlineData("decimal m = 1\nint i = 1\nx = m * i\nprint(x)", "x", "decimal")]
    [InlineData("duration a = 1s\nduration b = 2s\nx = a + b\nprint(x)", "x", "duration")]
    [InlineData("longduration a = 1s\nduration b = 2s\nx = a - b\nprint(x)", "x", "longduration")]
    public void An_operation_has_the_common_type_of_its_operands_with_narrow_ones_promoted(string program, string variable, string type)
    {
        // T18, T28 (two narrow operands are an `int`, `sbyte + byte` among them; a narrow operand beside a `uint`, a `long` or a `ulong` takes
        // that type, so `uint + byte` is a `uint`; a shift on a narrow operand is an `int`; `-` and `~` promote too), T23 (`uint + long` is a
        // `long`, as `uint` widens into `long`), T12 (the wrapping operators do not promote), T29
        Assert.Equal(type, TypeOf(program, variable));
    }

    [Fact]
    public void A_decimal_beside_a_floating_point_operand_and_a_duration_under_a_product_are_type_mismatch()
    {
        // T18, T23 (C# refuses decimal with double); T13 (a duration is no integer)
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("decimal m = 1\ndouble d = 1\nprint(m + d)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("duration d = 1s\nprint(d * 2)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("duration d = 1s\nprint(d / 2)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("duration d = 1s\nprint(d % 2)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("duration d = 1s\nprint(d + 1)"));
        Clean("duration a = 1s\nduration b = 2s\nprint(a + b)\nprint(b - a)\nprint(a < b)");
    }

    [Fact]
    public void Operators_take_numbers_and_the_logical_ones_bools()
    {
        // T18: `+` on strings has no rule (an interpolation joins text); `&&` on numbers; `!` on a number
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(\"a\" + \"b\")"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(1 && 2)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(!1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(1 == \"a\")"));
        Clean("print(1 + 2 * 3)\nprint(7 / 2)\nprint(7 % 3)\nprint(1 < 2 && 2 < 3)\nprint(!(1 == 1) || 3 >= 3)\nprint(\"a\" == \"b\")\nprint(true != false)");
    }

    [Fact]
    public void Two_strings_take_the_order_and_a_string_beside_another_type_a_nullable_string_or_a_changed_operand_do_not()
    {
        // T32: two strings in the order of their code points; T18: a string beside another type; N2, N10: a `string?` not checked, and
        // N3 its narrowed form; M7: an operand a call on the other side changes
        Clean("bool F(string a, string b) => a < b && a <= b && b > a && b >= a\n\nprint(F(\"a\", \"b\"))");
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("bool F(string a) => a < 1\n\nprint(F(\"a\"))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("bool F(string a, char c) => a >= c\n\nprint(F(\"a\", 'a'))"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 1)], Errors("bool F(string? a) => a < \"y\"\n\nprint(F(\"x\"))"));
        Clean("bool F(string? a) {\n    if a != null {\n        return a < \"y\"\n    }\n\n    return false\n}\n\nprint(F(\"x\"))");
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("string Change(mut string t) {\n    t = \"{t}x\"\n    return \"b\"\n}\n\nmut s = \"{1}a\"\nprint(s < Change(mut s))"));
        Clean("string Change(mut string t) {\n    t = \"{t}x\"\n    return \"b\"\n}\n\nmut s = \"{1}a\"\nb = Change(mut s)\nprint(s < b)");
    }

    [Fact]
    public void Bit_operators_take_integers_and_a_shift_count_is_masked_in_a_constant()
    {
        // T22, T28: the count is taken modulo the width, 32 for a narrow left operand; two literals fold in the type they take (L17), and a
        // shift is not arithmetic in the sense of T6: the bits that leave the type are dropped at every width, so `1 << 31` is -2147483648,
        // `0x40000000 << 2` is 0 and `byte b = 1 << 9` is 0, none of them an error; a conversion is no literal, so `byte(1) << 9` is promoted to
        // `int` (T28); a narrow left operand that is no constant is promoted to `int`, so `1 << n` as a byte is narrowing
        Clean("print(6 & 3)\nprint(6 | 3)\nprint(6 ^ 3)\nprint(~6)\nprint(1 << 4)\nprint(-16 >> 2)\nprint(1 << 31)\nprint(1 << 33)\nprint(1 << -1)\nprint(0x40000000 << 2)");
        Clean("byte b = 1 << 7\nprint(b)");
        Assert.Equal("byte", TypeOf("byte b = 1 << 9\nprint(b)", "b"));
        Assert.Equal("int", TypeOf("x = byte(1) << 9\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.NarrowingConversion, 2)], Errors("n = 3\nbyte b = 1 << n\nprint(b)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(1.5 & 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(true | false)"));
    }

    [Theory]
    [InlineData("print(10 / 0)", 1)]
    [InlineData("print(10 % 0)", 1)]
    [InlineData("int x = 5\nprint(x / 0)", 2)]
    [InlineData("print(1 / (1 - 1))", 1)]
    [InlineData("print(1m / 0m)", 1)]
    public void A_division_by_a_constant_zero_is_constant_divide_by_zero(string program, int line)
    {
        // T25: for the integer types and decimal, whatever the dividend
        Assert.Equal([(ErrorIds.ConstantDivideByZero, line)], Errors(program));
    }

    [Fact]
    public void A_floating_point_division_by_a_constant_zero_is_no_error()
    {
        // T25: it yields an infinity or NaN
        Clean("print(1.0 / 0)\nprint(0.0 / 0.0)\nprint(1.0 % 0.0)");
    }

    [Fact]
    public void An_eprint_takes_what_a_print_takes_and_refuses_what_it_refuses()
    {
        // A17 with A1: `print`'s rules, each refusal naming `eprint`; V9 and F11: a name every file sees, and no value
        Clean("eprint(1)\nx = 2\neprint(\"text {x}\")\neprint(x)");
        Assert.Equal("`eprint` takes one value (A1)", ErrorText("eprint(1, 2)"));
        Assert.Equal("`eprint` changes nothing: no `mut` before its argument (M7)", ErrorText("mut x = 1\neprint(mut x)"));
        Assert.Equal([(ErrorIds.NoText, 2)], Errors("f = (int x) => x\neprint(f)"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Say() {\n}\neprint(Say())")); // O10
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("f = eprint\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("eprint = 1\nprint(1)"));
    }

    [Fact]
    public void A_conversion_is_a_call_of_a_number_type_with_one_argument()
    {
        // T10, T13, T20, T26, T29; L17: the target reaches the integer literals inside, so `double(1 / 2)` is 0.5; M7: `mut` before the argument
        Clean("long big = 5\nprint(int(big))\nprint(int(-2.5))\nprint(byte(255))\nduration d = 1s\nlongduration l = d\nprint(duration(l))");
        Assert.Equal("double", TypeOf("x = double(1 / 2)\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.MutAtCall, 2)], Errors("mut x = 1\nprint(int(mut x))"));
        Assert.Equal([(ErrorIds.MutAtCall, 1)], Errors("print(byte(mut 300))")); // E1: after the call's own error nothing more
        Assert.Equal([(ErrorIds.MutAtCall, 2)], Errors("f = (int x) => x\nprint(mut f)"));
        Clean("print(1m / (decimal(123456789.123456789) - 123456789.123457m))"); // T6: the double's value rounded to decimal's precision, not to 15 digits
        Clean("print(1m / (decimal(0.1) - 0.1m))");
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("print(int(1, 2))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(int(\"5\"))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(int(true))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("duration d = 1s\nprint(int(d))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("duration d = 1s\nprint(timestamp(d))"));
    }

    [Fact]
    public void A_string_is_indexed_through_bytes_or_chars()
    {
        // T15, T16, T21
        Assert.Equal([(ErrorIds.StringIndex, 2)], Errors("s = \"abc\"\nprint(s[0])"));
        Assert.Equal("Bytes", TypeOf("s = \"abc\"\nb = s.Bytes\nprint(b.Count)", "b")); // M9: the second name of a list of bytes
        Assert.Equal("List<char>", TypeOf("s = \"abc\"\nc = s.Chars\nprint(c.Count)", "c"));
        Assert.Equal("char", TypeOf("c = \"abc\".Chars[0]\nprint(c)", "c"));
        Assert.Equal("byte", TypeOf("b = \"abc\".Bytes[0]\nprint(b)", "b"));
        Clean("c = 'a'\nprint(c == 'a')\nd = 'b'\nprint(d == c)");
    }

    [Fact]
    public void Bytes_is_the_second_name_of_a_list_of_bytes()
    {
        // M9 (section 4, the owner, 2026-10-29, "Bytes = List<byte>"): one type under two names, which a message names `Bytes`
        Assert.Equal("Bytes", TypeOf("List<byte> b = Bytes()\nprint(b)", "b"));
        Assert.Equal("Bytes", TypeOf("Bytes b = List<byte>()\nprint(b)", "b"));
        Assert.Equal("List<int>", TypeOf("xs = List<int>()\nprint(xs)", "xs"));
        Clean("void Show(List<byte> b) => print(b)\n\nShow(\"ab\".Bytes)\nShow(Bytes())");
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("Bytes<byte> b = Bytes()\nprint(b)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("b = Bytes(1)\nprint(b)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data Bytes(int Count)"));
        var (diagnostics, _) = Check("int x = Bytes()\nprint(x)");
        Assert.Contains("`Bytes`", Assert.Single(diagnostics.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Bytes_become_a_string_through_FromUtf8_whose_other_case_is_InvalidUtf8()
    {
        // T15 (section 4, the owner, 2026-10-29, "Union, as Rust"): a union whose case leaves as every case does (O1, O3, O9)
        Clean("b = Bytes()\nmatch string.FromUtf8(b) {\n    string s => print(s)\n    InvalidUtf8 e => print(e.At)\n}");
        Clean("b = Bytes()\nprint(string.FromUtf8Lossy(b))");
        Clean("string | InvalidUtf8 Text(Bytes b) {\n    s = string.FromUtf8(b)\n    return \"<{s}>\"\n}\n\nmatch Text(\"ab\".Bytes) {\n    string s => print(s)\n    InvalidUtf8 e => print(e.At)\n}");
        Assert.Equal([(ErrorIds.UnlistedCase, 2)], Errors("string Text(Bytes b) {\n    return string.FromUtf8(b)\n}\n\nprint(Text(Bytes()))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 1)], Errors("print(string.FromUtf8(Bytes()))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nprint(string.FromUtf8Lossy(xs))"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data InvalidUtf8(int At)"));
    }

    [Fact]
    public void A_time_of_a_count_takes_a_number_that_widens_to_long_or_double_and_a_constant_that_does_not_fit_is_constant_overflow()
    {
        // T38 (section 4, the owner, 2026-11-08, issue 110, comment 6723644046, "Also a double, as C#"): an integer type that widens to
        // `long` takes the `long` form, any other number the `double` form, a `ulong` and a `float` among them, and a type that widens to
        // neither is type-mismatch
        Clean("int n = 5\nprint(duration.FromSeconds(n))\nprint(timestamp.FromUnixMilliseconds(n))");
        Clean("ulong u = 5\nprint(duration.FromMinutes(u))");
        Clean("float f = float(1.5)\nprint(duration.FromHours(f))");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("decimal d = 1m\nprint(duration.FromSeconds(d))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(timestamp.FromUnixSeconds(true))"));

        // T6: a constant count whose time does not fit is constant-overflow at the count's line, of a `long` and of a `double`; the
        // largest counts that fit are clean, and the next count of each is the error
        Clean("print(duration.FromDays(106751))\nprint(duration.FromSeconds(9223372036.854774))");
        Assert.Equal([(ErrorIds.ConstantOverflow, 2)], Errors("print(1s)\nprint(duration.FromDays(106752))"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("print(duration.FromSeconds(9223372036.854776))"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("print(timestamp.FromUnixSeconds(9223372037.0))"));

        // a `ulong` constant takes the `double` form and is decided by the double the program computes of it: 2^63 - 1 is 2^63 there,
        // which no duration holds, and 2^63 - 513 is 2^63 - 1024, the largest double below 2^63
        Clean("print(duration.FromNanoseconds(9223372036854775295UL))");
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("print(duration.FromNanoseconds(9223372036854775807UL))"));
        Assert.Contains("`long(...)`", ErrorText("print(duration.FromNanoseconds(9223372036854775807UL))"), StringComparison.Ordinal);

        // V10: the constructors of one type are no members of the other
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(timestamp.FromSeconds(5))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(duration.FromUnixSeconds(5))"));
    }

    [Fact]
    public void The_count_of_a_duration_is_a_double_in_each_unit_and_its_whole_nanoseconds_a_long_of_the_narrow_type_alone()
    {
        // T39 (section 4, the owner, 2026-11-25, issue 629, comments 7158347507 and 7159373153): a `TotalX` member for each unit of
        // `duration.FromX`, a `double`, on both widths; `WholeNanoseconds`, a `long`, on a `duration` alone
        Clean("d = 1s\ndouble a = d.TotalNanoseconds + d.TotalMicroseconds + d.TotalMilliseconds + d.TotalSeconds\nprint(a + d.TotalMinutes + d.TotalHours + d.TotalDays)");
        Clean("d = 1s\nlong n = d.WholeNanoseconds\nprint(n)");
        Clean("longduration w = 1s\ndouble x = w.TotalNanoseconds + w.TotalDays\nprint(x)");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("d = 1s\nlong n = d.TotalSeconds\nprint(n)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("longduration w = 1s\nprint(w.WholeNanoseconds)"));

        // a unit is one of `duration.FromX`: no bare `Total`, no timestamp's unit, and no member on a timestamp
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("d = 1s\nprint(d.Total)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("d = 1s\nprint(d.TotalUnixSeconds)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("t = timestamp.FromUnixSeconds(5)\nprint(t.TotalSeconds)"));

        // the help line of a refusal that asked for a count names the members (comment 7159373153, "Add a help line (Recommended)"):
        // `/` of two durations, `WholeNanoseconds` where neither is a `longduration`, and a duration converted to a number; a duration
        // divided by a number, a remainder of two durations, a timestamp converted to a number and a `/` of other types keep none
        const string Narrow = "read its count with a member: `.TotalMilliseconds` or another unit's, a `double`, or `.WholeNanoseconds`, the exact `long`";
        const string Wide = "read its count with a member: `.TotalMilliseconds` or another unit's, a `double`";
        Assert.Equal(Narrow, Assert.Single(Check("d = 1s\nprint(d / 1ms)").Diagnostics.Items).Help);
        Assert.Equal(Wide, Assert.Single(Check("longduration w = 1s\nprint(w / 1ms)").Diagnostics.Items).Help);
        Assert.Equal(Wide, Assert.Single(Check("longduration w = 1s\nprint(1ms / w)").Diagnostics.Items).Help);
        Assert.Equal(Narrow, Assert.Single(Check("d = 1s\nprint(long(d))").Diagnostics.Items).Help);
        Assert.Equal(Wide, Assert.Single(Check("longduration w = 1s\nprint(double(w))").Diagnostics.Items).Help);
        Assert.Null(Assert.Single(Check("d = 1s\nprint(d / 2)").Diagnostics.Items).Help);
        Assert.Null(Assert.Single(Check("d = 1s\nprint(d % 1ms)").Diagnostics.Items).Help);
        Assert.Null(Assert.Single(Check("t = timestamp.FromUnixSeconds(5)\nprint(long(t))").Diagnostics.Items).Help);
        Assert.Null(Assert.Single(Check("print(1 / \"a\")").Diagnostics.Items).Help);
    }

    [Fact]
    public void A_part_of_a_list_is_a_list_and_its_ends_are_a_range_s()
    {
        // M9 (section 4, the owner, 2026-10-29, "A List<T>, a value"), with C8's ends: integers of one sign, in order where both are literals
        Assert.Equal("List<int>", TypeOf("xs = List<int>()\nys = xs[0..<0]\nprint(ys)", "ys"));
        Assert.Equal("Bytes", TypeOf("ys = \"abc\".Bytes[1..2]\nprint(ys)", "ys"));
        Clean("xs = List<int>()\nlong a = 0\nprint(xs[a..<a])");
        Assert.Equal([(ErrorIds.ReversedRange, 2)], Errors("xs = List<int>()\nprint(xs[2..<1])"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nprint(xs[0..<1.5])"));
        Assert.Equal([(ErrorIds.SignMix, 4)], Errors("xs = List<int>()\nint a = 0\nuint u = 1\nprint(xs[a..<u])"));
        Assert.Equal([(ErrorIds.StringIndex, 1)], Errors("print(\"abc\"[0..<1])"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("x = 5\nprint(x[0..<1])"));
    }

    [Fact]
    public void A_member_a_type_does_not_have_is_unknown_name_at_the_dot()
    {
        // V10 gives `unknown-name` to a name that is not visible at the place it stands; a member no rule gives the type is such a name (the
        // reading in the README), and so is a member after the name of a type or a function (`int.TryParse`, `print.Count`): the name stands before
        // a dot, where the parser reads a member access (L12's reading), not where a value stands, so E4's reading for a function's or a type's
        // name as a value does not apply; a member of a union is `type-mismatch`, since a union is one of its cases only after a match (D9), and
        // the last case names a field one case has, so the id comes from D9 and not from a missing member
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("s = \"abc\"\nprint(s.Count)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("xs = List<int>()\nprint(xs.Size)"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("data User(int Id)\n\nprint(User(1).Name)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(int.TryParse(\"1\"))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(print.Count)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("data NotFound(int Id)\n\nint | NotFound Find(int id) => 10\n\nint | NotFound v = Find(1)\nprint(v.Id)"));
    }

    [Fact]
    public void A_list_has_add_count_where_and_an_index()
    {
        // M9, M5, T2 (an index is an int or a long)
        Clean("mut xs = List<int>()\nxs.Add(4)\nxs.Add(5)\nprint(xs.Count)\nprint(xs[1])\nprint(xs.Where(x => x > 1).Count)\nlong i = 0\nprint(xs[i])");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = List<int>()\nxs.Add(\"a\")"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nprint(xs[1.5])"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = List<int>()\nxs.Add(1, 2)"));
        Assert.Equal([(ErrorIds.CannotInfer, 1)], Errors("xs = List()\nprint(xs.Count)"));
    }

    [Fact]
    public void A_mut_method_on_a_value_not_reachable_through_a_mut_variable_is_mut_required()
    {
        // M2, M5; through a path of data fields from a mut variable it compiles (the reading of M4 for paths)
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("xs = List<int>()\nxs.Add(1)\nprint(xs.Count)"));
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("void Fill(List<int> xs) {\n    xs.Add(1)\n}\n\nFill(List<int>())"));
        Assert.Equal([(ErrorIds.MutRequired, 1)], Errors("List<int>().Add(1)"));
        Clean("data Bag(List<int> Items)\n\nmut b = Bag(List<int>())\nb.Items.Add(1)\nprint(b.Items.Count)");
        Assert.Equal([(ErrorIds.MutRequired, 4)], Errors("data Bag(List<int> Items)\n\nb = Bag(List<int>())\nb.Items.Add(1)\nprint(b.Items.Count)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nxs.Add(\"a\")")); // E1: after the call's own error the receiver is not judged
    }

    // ---- generics (T17, T19, T27) -------------------------------------------------------------------

    [Fact]
    public void A_type_argument_is_inferred_from_the_arguments_or_is_cannot_infer()
    {
        // T27: no widening between arguments; literals take what the others fix; literals alone take the type a constant of them has, so
        // `Pick(1, 2.5)` is a `double` as `1 + 2.5` is, `Pick(1, 2.5m)` a `decimal` (T23) and `Pick(1.5, 2.5m)` nothing (T18); a count of type
        // arguments that is neither none nor the count declared, `Pair<int>` for two, is text no rule gives a meaning (T19, E4), where none
        // written leaves them to be inferred (T19) and is T27's `cannot-infer` when nothing infers them (the test below); a type argument that
        // does not resolve is one error, whatever the overloads
        Clean("T First<T>(List<T> items) => items[0]\n\nmut xs = List<int>()\nxs.Add(4)\nprint(First(xs))");
        Clean("T Pick<T>(T a, T b) => a\n\nbyte small = 7\nbyte r = Pick(small, 1)\nprint(r)");
        Assert.Equal("int", TypeOf("T Pick<T>(T a, T b) => a\n\nx = Pick(1, 2)\nprint(x)", "x"));
        Assert.Equal("double", TypeOf("T Pick<T>(T a, T b) => a\n\nx = Pick(1, 2.5)\nprint(x)", "x"));
        Assert.Equal("decimal", TypeOf("T Pick<T>(T a, T b) => a\n\nx = Pick(1, 2.5m)\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.CannotInfer, 3)], Errors("T Pick<T>(T a, T b) => a\n\nprint(Pick(1.5, 2.5m))"));
        Assert.Equal([(ErrorIds.CannotInfer, 5)], Errors("T Pick<T>(T a, T b) => a\n\nbyte small = 1\nint i = 2\nprint(Pick(small, i))"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 4)], Errors("T Pick<T>(T a, T b) => a\n\nbyte small = 1\nprint(Pick(small, 300))"));
        Assert.Equal([(ErrorIds.CannotInfer, 3)], Errors("T Make<T>() => Make<T>()\n\nprint(Make())"));

        // T27: the text names the first argument whose type has no part where the type parameter that failed stands in its parameter,
        // so that it gives that type parameter nothing; where every argument gives it a type and they differ, where no argument stands
        // in a position, and for a lambda, which has no type of its own before the pick (F11), the text names no argument
        const string notInferable = "the type arguments are neither written nor inferable from the arguments";
        Assert.Equal(notInferable + ": argument 1 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)", Assert.Single(Check("int Count<T>(List<T> xs) => xs.Count\n\nprint(Count(5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 1 is a `List<int>` where a `List<List<T>>` is required, and gives `T` nothing (T27)", Assert.Single(Check("int Depth<T>(List<List<T>> xs) => xs.Count\n\nys = List<int>()\nprint(Depth(ys))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check("T Pick<T>(T a, T b) => a\n\nbyte small = 1\nint i = 2\nprint(Pick(small, i))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check("data User(string Name)\ndata Admin(int Level) : User\n\nT Put<T>(List<T> items, T item) => item\n\nprint(Put(List<Admin>(), User(\"b\")).Name)").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check("T Make<T>() => Make<T>()\n\nprint(Make())").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check("U Each<T, U>(T x, (T) => U f) => f(x)\n\nprint(Each(1, x => x + 1))").Diagnostics.Items).Message);
        // with two type parameters the argument named gives the one that failed nothing, never one that gives the other nothing where
        // another argument gives the other its type (#156, comment 6620467625), whether the inference ended where nothing gives it a type,
        // where its direct arguments differ, where a nested position contradicts the type an argument before bound (assumed, #156, comment
        // 6620846564), or where its list literals differ; where every argument gives the one that failed a type, the text names no
        // argument (the owner, 2026-11-04, #156, comment 6643376941)
        var pair = "int F<T, U>(List<U> a, U d, T b, List<T> c) => 1\n\nint G<T, U>(List<U> a, U d, List<T> c) => 1\n\n"
            + "int H<T, U>(T a, T b, List<U> c) => 1\n\nint P<T, U>(List<U> e, T a, T b, List<T> c) => 1\n\n"
            + "int K<T, U>(List<U> e, List<T> a, List<T> b, List<T> c) => 1\n\n";
        Assert.Equal([(ErrorIds.CannotInfer, 11), (ErrorIds.UnknownName, 11)], Errors(pair + "print(F(5, 1, nothing, 6))"));
        Assert.Equal(notInferable + ": argument 4 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Check(pair + "print(F(5, 1, nothing, 6))").Diagnostics.Items.First(d => d.Id == ErrorIds.CannotInfer).Message);
        Assert.Equal(notInferable + ": argument 3 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(Check(pair + "print(G(5, 1, 6))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check(pair + "int i = 1\nstring s = \"a\"\nprint(H(i, s, 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 4 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(Check(pair + "int i = 1\nstring s = \"a\"\nprint(P(6, i, s, 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 4 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(Check(pair + "List<int> xs = [1]\nList<string> ys = [\"a\"]\nprint(K(6, xs, ys, 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check(pair + "List<int> xs = [1]\nList<string> ys = [\"a\"]\nprint(K(6, xs, ys, ys))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 4 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(Check(pair + "int i = 1\nstring s = \"a\"\nprint(K(6, [i], [s], 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 3 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)", // `U` agrees, `T` is contradicted
            Assert.Single(Check("data Pair<A, B>(A First, B Second)\n\nint R<U, T>(Pair<U, T> a, Pair<U, T> b, List<T> c) => 1\n\np = Pair(\"k\", 1)\nq = Pair(\"k\", \"s\")\nprint(R(p, q, 5))").Diagnostics.Items).Message);
        // where none differs so, the position contradicts itself or an earlier binding at an occurrence after its first: the first in the
        // order of declaration whose occurrences there fail with every other type parameter left open (the owner, 2026-11-06, #156, comment
        // 6692304530; the fix the owner chose, #39, comment 6691280436)
        var contradicts = "data Pair<A, B>(A First, B Second)\n\ndata Quad<A, B, C, D>(A P, B Q, C R, D S)\n\nint Q<T>(Pair<T, T> a, List<T> c) => 1\n\n"
            + "int Q2<T>(List<T> z, Pair<T, T> a, List<T> c) => 1\n\nint S<T, U>(Pair<T, T> a, List<U> b) => 1\n\n"
            + "int W<T, U>(Quad<U, U, T, T> a, List<U> b, List<T> c) => 1\n\n";
        Assert.Equal(notInferable + ": argument 2 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(Check(contradicts + "print(Q(Pair<int, string>(1, \"s\"), 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", Assert.Single(Check(contradicts + "print(Q(Pair<int, string>(1, \"s\"), [1]))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 3 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)", // `T` agrees at its first occurrence
            Assert.Single(Check(contradicts + "print(Q2([1], Pair<int, string>(1, \"s\"), 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + " (T27)", // argument 2 gives `U` nothing, not `T`
            Assert.Single(Check(contradicts + "print(S(Pair<int, string>(1, \"s\"), 5))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 3 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)", // `T` before `U`, as declared
            Assert.Single(Check(contradicts + "print(W(Quad<int, string, int, string>(1, \"s\", 2, \"t\"), 5, 6))").Diagnostics.Items).Message);
        Assert.Equal(notInferable + ": argument 2 is an `int` where a `List<U>` is required, and gives `U` nothing (T27)", // `T` agrees with itself
            Assert.Single(Check(contradicts + "print(W(Quad<int, string, int, int>(1, \"s\", 2, 3), 5, 6))").Diagnostics.Items).Message);
        Assert.Equal(
            "the call fits none of the functions named `M` (F13):\n"
                + "  `int M<T, U>(List<U> a, U d, List<T> c, int e)` at line 1: its type arguments are neither written nor inferable from the arguments: argument 3 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)\n"
                + "  `int M<T, U>(List<U> a, U d, List<T> c, string e)` at line 2: its type arguments are neither written nor inferable from the arguments: argument 3 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(Check("int M<T, U>(List<U> a, U d, List<T> c, int e) => 1\nint M<T, U>(List<U> a, U d, List<T> c, string e) => 1\n\nprint(M(5, 1, 6, 7))").Diagnostics.Items).Message);
        // E1 with T27: an argument with an error of its own in a nested position, the `T` of a `List<T>`, gives `T` nothing and its own error
        // stands alone, as in a direct one; a result that does not name `T` stays, one that does reports nothing more (the owner, 2026-11-03,
        // #156, comment 6600034940); `T` that another argument fails to give a type is still `cannot-infer`
        var count = "int Count<T>(List<T> xs) => xs.Count\n\nint One(int a) => 1\n\n";
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors(count + "print(Count(nothing))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(count + "print(Count(null))"));
        Assert.Equal([(ErrorIds.Syntax, 5)], Errors(count + "print(Count(One))"));
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors(count + "int n = Count(nothing)\nprint(n + 1)"));
        Assert.Equal([(ErrorIds.UnknownName, 5), (ErrorIds.TypeMismatch, 5)], Errors(count + "string s = Count(nothing)\nprint(s)")); // the result is an `int`
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors(count + "print(Count(Nope()))")); // a call the checker could not type
        Assert.Equal([(ErrorIds.CannotInfer, 5)], Errors(count + "print(Count(x => x))")); // a lambda has no type of its own before the pick (F11)
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("T First<T>(List<T> xs) => xs[0]\n\nx = First(nothing)\nprint(x.Length)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("T? Opt<T>(T? x) => x\n\nprint(Opt(null))"));
        Assert.Equal([(ErrorIds.CannotInfer, 3), (ErrorIds.UnknownName, 3)], Errors("int Two<T, U>(List<T> a, U b) => 1\n\nprint(Two(5, nothing))"));
        // T27 with E1 on one `T`: an argument with no error of its own that gives `T` nothing keeps the `cannot-infer`, which names it, beside
        // another argument's own error, nested, direct, a `[]` or a literal's; with no such argument nothing more is reported (the owner,
        // 2026-11-03, #156, comment 6603205575)
        var two = "int Two<T>(List<T> a, List<T> b) => 1\n\nint Three<T>(T a, List<T> b) => 1\n\n";
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.UnknownName, 5)], Errors(two + "print(Two(5, nothing))"));
        Assert.Equal(notInferable + ": argument 1 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Check(two + "print(Two(5, nothing))").Diagnostics.Items.First(d => d.Id == ErrorIds.CannotInfer).Message);
        Assert.Equal([(ErrorIds.CannotInfer, 6), (ErrorIds.UnknownName, 6)], Errors(two + "int k = 5\nprint(Two(k, nothing))"));
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.TypeMismatch, 5)], Errors(two + "print(Two(\"a\", null))"));
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.UnknownName, 5)], Errors(two + "print(Three(nothing, 5))"));
        Assert.Equal(notInferable + ": argument 2 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Check(two + "print(Three(nothing, 5))").Diagnostics.Items.First(d => d.Id == ErrorIds.CannotInfer).Message);
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.CannotInfer, 5)], Errors(two + "print(Two([], 5))"));
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.ConstantOverflow, 5)], Errors(two + "print(Three(99999999999999999999, 5))"));
        Assert.Equal([(ErrorIds.UnknownName, 5), (ErrorIds.UnknownName, 5)], Errors(two + "print(Two(nothing, nothing))"));
        // T27 with F11 and E1: beside an argument with its own error, a lambda that fits no function type its parameter could be keeps the
        // `cannot-infer`, which names no argument; one that could fit leaves the own error alone (the owner, 2026-11-05, #156, comment
        // 6659026667), also under a bare `T`, which can be a function type (assumed, #156, comment 6659124253)
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.UnknownName, 5)], Errors(two + "print(Two(nothing, x => x))"));
        Assert.Equal(notInferable + " (T27)", Check(two + "print(Two(nothing, x => x))").Diagnostics.Items.First(d => d.Id == ErrorIds.CannotInfer).Message);
        Assert.Equal([(ErrorIds.CannotInfer, 5), (ErrorIds.UnknownName, 5)], Errors(two + "print(Three(nothing, x => x))")); // the own error direct
        Assert.Equal([(ErrorIds.TypeMismatch, 3), (ErrorIds.UnknownName, 3)], Errors("int Size<T>(List<T> xs, int n) => 1\n\nprint(Size(nothing, x => x))")); // no `T` there: T1
        var apply = "void Apply<T>(List<T> xs, (T) => void f) {\n    print(xs.Count)\n}\n\nvoid Apply2<T>(List<T> xs, (T, T) => void f) {\n    print(xs.Count)\n}\n\n"
            + "void ApplyN<T>(List<T> xs, ((T) => void)? f) {\n    print(xs.Count)\n}\n\nT Pick<T>(T a, T b) => a\n\n";
        Assert.Equal([(ErrorIds.UnknownName, 15)], Errors(apply + "Apply(nothing, x => print(x))"));
        Assert.Equal([(ErrorIds.CannotInfer, 15), (ErrorIds.UnknownName, 15)], Errors(apply + "Apply(nothing, (a, b) => print(a))")); // another count
        Assert.Equal([(ErrorIds.CannotInfer, 15), (ErrorIds.UnknownName, 15)], Errors(apply + "Apply2(nothing, x => print(x))"));
        Assert.Equal([(ErrorIds.UnknownName, 15)], Errors(apply + "ApplyN(nothing, x => print(x))")); // a nullable function type
        Assert.Equal([(ErrorIds.UnknownName, 15)], Errors(apply + "print(Pick(nothing, x => x))"));
        Assert.Equal([(ErrorIds.UnknownName, 6)], Errors(two + "List<int> xs = [1]\nprint(Two(xs, nothing))")); // `xs` gives `T` its type
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(two + "print(Two(5, [1]))")); // and so does the list literal
        Clean("T Pick<T>(T a, T b) => a\n\nprint(Pick<long>(1, 2))");
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("T Pick<T>(T a, T b) => a\n\nprint(Pick<int, int>(1, 2))"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("data Pair<A, B>(A First, B Second)\n\nPair<int> p = Pair(1, \"one\")\nprint(p.First)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("int<int> x = 1\nprint(x)"));
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors("T Pick<T>(T a, T b) => a\nT Pick<T>(T a, T b, T c) => a\n\nx = 1\nprint(Pick<Nope>(x, x))"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("T Pick<T>(T a, T b) => a\n\nprint(Pick(nope, 1))")); // E1: an argument that has no type fixes nothing and is no second error
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("void Show<T>(T item) {\n    print(item.Name)\n}\n\nShow(1)")); // only a limit gives a type parameter members (T19, A10)
    }

    [Fact]
    public void A_callee_without_type_parameters_takes_no_type_argument()
    {
        // T19 with E4: `print`, a conversion, a function value and a list's `Add` and `Where` declare no type parameter, so a type argument
        // written for one is a count the callee does not have, text no rule gives a meaning, as `int<int>` is in a type
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print<int>(1)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("x = 5\nprint(long<bool>(x))"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("f = (int x) => x\nprint(f<int>(1))"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("mut xs = List<int>()\nxs.Add<string>(1)\nprint(xs.Count)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("xs = List<int>()\nprint(xs.Where<int>(x => x > 1).Count)"));
    }

    [Theory]
    [InlineData("void Other<T>() {\n}\n\nOther<void>()", "4: `void` as a type argument of `Other`, which no value has (T17)")]
    [InlineData("List<void> a = List<void>()\nprint(a.Count)", "1: `void` as a type argument of `List`, which no value has (T17)|1: `void` as a type argument of `List`, which no value has (T17)")]
    [InlineData("m = Map<string, void>()\nprint(m.Count)", "1: `void` as a type argument of `Map`, which no value has (T17)")]
    [InlineData("m = Map<void, int>()\nprint(m.Count)", "1: `void` as a type argument of `Map`, which no value has (T17)")]
    [InlineData("void Count(Map<void, int> m) {\n    print(m.Count)\n}", "1: `void` as a type argument of `Map`, which no value has (T17)")]
    [InlineData("void Count(Map<string, void> m) {\n    print(m.Count)\n}", "1: `void` as a type argument of `Map`, which no value has (T17)")]
    [InlineData("data Box<T>(T Value)\n\nvoid Show(Box<void> b) {\n}", "3: `void` as a type argument of `Box`, which no value has (T17)")]
    [InlineData("data Box<T>(T Value)\n\nb = Box<void>(1)", "3: `void` as a type argument of `Box`, which no value has (T17)")]
    [InlineData("xs = List<List<void>>()\nprint(xs.Count)", "1: `void` as a type argument of `List`, which no value has (T17)")]
    [InlineData("List<void> Make() {\n    return List<int>()\n}", "1: `void` as a type argument of `List`, which no value has (T17)")]
    [InlineData("data Bag(Map<string, void> Items)", "1: `void` as a type argument of `Map`, which no value has (T17)")]
    [InlineData("void Other<T>() {\n}\n\nvoid Other<T>(int x) {\n}\n\nOther<void>()", "7: `void` as a type argument of `Other`, which no value has (T17)")]
    public void Void_as_a_type_argument_is_refused_where_it_is_written(string program, string expected)
    {
        // T17: `void` is no type argument, as C# refuses it (CS1547), of a generic function, a generic data type, `List` and `Map`,
        // where it is written, with an id of its own and no other error after it, before the emitter writes a copy of it
        var (diagnostics, _) = Check(program);
        Assert.All(diagnostics.Items, d => Assert.Equal(ErrorIds.VoidTypeArgument, d.Id));
        Assert.Equal(expected.Split('|'), diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList());
    }

    [Fact]
    public void Void_inside_a_type_argument_stands()
    {
        // T17, F11: the result of a function type is no type argument, so a list of `void` functions and a call's `void` lambda stand
        Clean("fs = List<(int) => void>()\nprint(fs.Count)");
        Clean("void Run<T>(T x, (T) => void f) {\n    f(x)\n}\n\nRun<int>(1, x => print(x))");
    }

    [Fact]
    public void A_lambda_argument_fixes_no_type_parameter()
    {
        // T27 with F11 (the reading in the README): a lambda is typed by the parameter it lands on, after the other arguments fixed the type
        // arguments, so a type parameter that only the lambda's result could fix is cannot-infer
        Clean("U Each<T, U>(T x, (T) => U f) => f(x)\n\nprint(Each<int, int>(1, x => x + 1))");
        Assert.Equal([(ErrorIds.CannotInfer, 3)], Errors("U Each<T, U>(T x, (T) => U f) => f(x)\n\nprint(Each(1, x => x + 1))"));
    }

    [Fact]
    public void A_generic_data_type_names_its_type_arguments_or_infers_them()
    {
        // T17, T19, T27, D1: T19 says a use names the type arguments or leaves them to be inferred (T27), the part of T19 the checker reads
        // beside the limit of a type parameter; a written type that leaves them has no argument to infer them from, so
        // `Pair p` is T27's `cannot-infer`, as `List()` is, where `Pair<int> p`, a count that is neither, is `syntax` (the test above)
        Clean("data Pair<A, B>(A First, B Second)\n\np = Pair<int, string>(1, \"one\")\nprint(p.First)\nprint(p.Second)");
        Assert.Equal("Pair<int, string>", TypeOf("data Pair<A, B>(A First, B Second)\n\np = Pair(1, \"one\")\nprint(p.First)", "p"));
        Assert.Equal([(ErrorIds.CannotInfer, 3)], Errors("data Pair<A, B>(A First, B Second)\n\nPair p = Pair<int, string>(1, \"one\")\nprint(p.First)"));
    }

    [Fact]
    public void Where_one_data_argument_derives_from_the_other_the_parameter_takes_the_base()
    {
        // T27: where one argument's data type is the base of the others' (D6) the parameter takes the base, in whatever order the arguments
        // stand; two derived types with a common base that no argument has are cannot-infer
        Assert.Equal("User", TypeOf("data User(string Name)\ndata Admin(int Level) : User\n\nT Pick<T>(T a, T b) => a\n\nx = Pick(Admin(\"a\", 1), User(\"b\"))\nprint(x.Name)", "x"));
        Assert.Equal("User", TypeOf("data User(string Name)\ndata Admin(int Level) : User\n\nT Pick<T>(T a, T b) => a\n\nx = Pick(User(\"b\"), Admin(\"a\", 1))\nprint(x.Name)", "x"));
        var shapes = "data Shape(int Id)\ndata Circle(int R) : Shape\ndata Square(int S) : Shape\n\nT Pick<T>(T a, T b, T c) => a\n\n";
        Assert.Equal("Shape", TypeOf(shapes + "x = Pick(Circle(1, 2), Shape(1), Square(1, 3))\nprint(x.Id)", "x"));
        Assert.Equal("Shape", TypeOf(shapes + "x = Pick(Circle(1, 2), Square(1, 3), Shape(1))\nprint(x.Id)", "x"));
        Assert.Equal([(ErrorIds.CannotInfer, 6)], Errors("data User(string Name)\ndata Admin(int Level) : User\ndata Guest(int N) : User\n\nT Pick<T>(T a, T b) => a\nprint(Pick(Admin(\"a\", 1), Guest(\"b\", 2)).Name)"));
        var put = "data User(string Name)\ndata Admin(int Level) : User\n\nT Put<T>(List<T> items, T item) => item\n\nmut users = List<User>()\nusers.Add(User(\"b\"))\n";
        Assert.Equal("User", TypeOf(put + "got = Put(users, Admin(\"a\", 1))\nprint(got.Name)", "got")); // the list fixes `User`, and the derived argument meets it there
        Assert.Equal([(ErrorIds.CannotInfer, 6)], Errors("data User(string Name)\ndata Admin(int Level) : User\n\nT Put<T>(List<T> items, T item) => item\n\nprint(Put(List<Admin>(), User(\"b\")).Name)")); // a list of the derived type fixes it, and the base is no `Admin`
    }

    // ---- limits of type parameters (T19) -----------------------------------------------------------

    /// <summary>An interface and a class that implements it, on lines 1 to 8, so that a program after it starts at line 9.</summary>
    private const string Limited = "interface Shape {\n    int Area()\n}\n\nclass Square(int Side) : Shape {\n    pub int Area() => Side * Side\n}\n\n";

    /// <summary>An interface whose only member is <c>string Text()</c> (A10), on lines 1 to 4, so that a program after it starts at line 5.</summary>
    private const string Texty = "interface Texty {\n    string Text()\n}\n\n";

    /// <summary>A class with a <c>virtual</c> method and a class derived from it that overrides it, on lines 1 to 8, so that a program after it starts at line 9.</summary>
    private const string Animals = "class Animal {\n    pub virtual string Sound() => \"quiet\"\n}\n\nclass Dog : Animal {\n    pub override string Sound() => \"woof\"\n}\n\n";

    [Fact]
    public void A_limit_names_an_interface_or_a_class_and_any_other_type_is_limit_not_interface()
    {
        // T19 (Q5 and Q6 of issue 605, comment 7051071380): an interface and a class, which can have derived classes (K6), stand as a
        // limit; a number type, a type parameter, a data type, an enum and an actor are `limit-not-interface` at the limit, and so are a
        // union and a function type the parser reads there (a reading of Q6); the limit is then not read, so its members and its calls
        // report nothing more (E1)
        Clean(Animals + "string Speak<T: Animal>(T a) => a.Sound()\n\nprint(Speak(Dog()))");
        Assert.Equal([(ErrorIds.LimitNotInterface, 9)], Errors(Limited + "int F<T: int>(T item) => item.Area()\n\nprint(F(1))"));
        Assert.Equal("`int` is neither an interface nor a class that can have derived classes, which a limit names (T19)", ErrorText(Limited + "int F<T: int>(T item) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 9)], Errors(Limited + "U F<T: Shape, U: T>(U item) => item\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 3)], Errors("data Shape\n\nint AreaOf<T: Shape>(T item) => 1\n\nprint(AreaOf(5))"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 2)], Errors("data Shape\ndata Box<T: Shape>(T Item)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 3)], Errors("enum Color { Red, Green }\n\nint F<T: Color>(T item) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 4)], Errors("actor Counter {\n}\n\nint F<T: Counter>(T item) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 9)], Errors(Limited + "int F<T: Shape | Square>(T item) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 9)], Errors(Limited + "int F<T: Shape?>(T item) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.LimitNotInterface, 9)], Errors(Limited + "int F<T: (int) => int>(T item) => 1\n\nprint(1)"));
    }

    [Fact]
    public void Several_limits_are_joined_by_plus_and_one_named_twice_is_syntax()
    {
        // T19 (Q4 and Q19 of issue 605, comment 7051071380): `T: Shape + Named` joins two limits (`&` there is the parser's `syntax`,
        // ParserTests); `T: Shape + Shape` and `T: Animal + Animal` are `syntax` at the second name, and `T` keeps the limit
        Clean(Limited + "interface Named {\n    string Name()\n}\n\nstring F<T: Shape + Named>(T item) => \"{item.Name()} {item.Area()}\"\n\nprint(1)");
        Assert.Equal([(ErrorIds.Syntax, 9)], Errors(Limited + "int AreaOf<T: Shape + Shape>(T item) => item.Area()\n\nprint(AreaOf(Square(2)))"));
        Assert.Equal("`Shape` is named twice among the limits of `T` (T19)", ErrorText(Limited + "int AreaOf<T: Shape + Shape>(T item) => item.Area()\n\nprint(AreaOf(Square(2)))"));
        Assert.Equal("`Animal` is named twice among the limits of `T` (T19)", ErrorText(Animals + "string Speak<T: Animal + Animal>(T a) => a.Sound()\n\nprint(Speak(Dog()))"));
    }

    [Fact]
    public void A_second_class_or_a_class_after_an_interface_among_the_limits_is_not_supported()
    {
        // T19, a reading of the build, as a class's second base and its base after an interface are (K6, K7): `not supported` at the
        // limit, which is then not read (E1)
        Assert.Equal(["12: a second class, `Plant`, among the limits of `T` (T19)"], NotSupported(Animals + "class Plant {\n}\n\nstring N<T: Animal + Plant>(T a) => a.Sound()\n\nprint(1)"));
        Assert.Equal(["13: the class `Animal` after an interface among the limits of `T` (T19)"], NotSupported(Animals + "interface Named {\n    string Name()\n}\n\nstring N<T: Named + Animal>(T a) => a.Sound()\n\nprint(1)"));
    }

    [Fact]
    public void A_generic_interface_as_a_limit_is_not_supported_at_the_limit()
    {
        // T19 (Q15 of issue 605, comment 7051071380): a generic interface stands as a limit, which the build does not read: `not
        // supported` at the limit, beside the interface's own, with a text that names Q15, and the function's calls report nothing more (E1)
        Assert.Equal(
            ["1: a generic interface (T19, K6)", "5: a generic interface as a limit (Q15 of issue 605, T19)"],
            NotSupported("interface Comparable<T> {\n    int CompareTo(T other)\n}\n\nT Max<T: Comparable<T>>(T a, T b) => a.CompareTo(b)\n\nprint(Max(1, 2))"));
    }

    [Fact]
    public void A_limit_that_names_nothing_is_unknown_name_and_nothing_more()
    {
        // V10: the limit's name resolves as a type's does; the parameter's members, its text, the arguments for it and its value passed
        // to another limit report nothing more (E1), as an argument with no type reports nothing beside its own error
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("int F<T: Shap>(T item) => item.Area()\n\nprint(F(1))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("int F<T: Shap>(T item) => item.Side\n\nprint(F(1))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("int F<T: Shap>() => T.Create()\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("void Show<T: Shap>(T item) {\n    print(item)\n}\n\nShow(1)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("data Box<T: Shap>(T Item)\n\nb = Box(5)\nprint(b.Item)"));
        Assert.Equal([(ErrorIds.UnknownName, 11)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint Wrap<U: Shap>(U item) => AreaOf(item)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnknownName, 11)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(nope))")); // an argument with no type
    }

    [Fact]
    public void A_body_reaches_the_methods_of_its_limits_at_its_definition()
    {
        // T19 (Q1 and Q2 of issue 605, comment 7051071380): the body is checked once, on its text, whether a call reaches it or not: a
        // method of a limit, of either of two limits, is called; a method or a field of a class that implements it and an operator (T18,
        // Q3) are not; a method named without a call is `not supported`, as a class's is (K7, F11); a member of a `T?` needs its check
        // (N2); a member named through `T` itself that no limit declares as `static` names `T` and the member, on a `T` without a limit too
        Clean(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(Square(3)))");
        Clean(Limited + "interface Named {\n    string Name()\n}\n\nstring F<T: Shape + Named>(T item) => item.Name()\n\nprint(1)");
        Assert.Equal([(ErrorIds.UnknownName, 9)], Errors(Limited + "int Perim<T: Shape>(T item) => item.Perimeter()\n\nprint(1)"));
        Assert.Equal("a `T` has no member `Perimeter` (V10)", ErrorText(Limited + "int Perim<T: Shape>(T item) => item.Perimeter()\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnknownName, 9)], Errors(Limited + "int F<T: Shape>(T item) => item.Side\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnknownName, 9)], Errors(Limited + "int F<T: Shape>() => T.Create()\n\nprint(1)"));
        Assert.Equal("`T.Create` names no `static` member of a limit of `T` (V10, T19)", ErrorText(Limited + "int F<T: Shape>() => T.Create()\n\nprint(1)"));
        Assert.Equal("`T.Size` names no `static` member of a limit of `T` (V10, T19)", ErrorText(Limited + "int F<T: Shape>() => T.Size\n\nprint(1)"));
        Assert.Equal("`U.Create` names no `static` member of a limit of `U` (V10, T19)", ErrorText("int F<U>() => U.Create()\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(Limited + "bool Before<T: Shape>(T a, T b) => a < b\n\nprint(1)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Limited + "int F<T: Shape>(T? item) => item.Area()\n\nprint(1)"));
        Assert.Equal(["10: a method as a value, named without a call (K7, F11)"], NotSupported(Limited + "int F<T: Shape>(T item) {\n    g = item.Area\n    return 1\n}\n\nprint(1)"));
    }

    [Fact]
    public void A_class_limit_gives_its_methods_and_its_fields_properties_and_static_members_are_not_supported()
    {
        // T19 (Q5 and Q2 of issue 605, comment 7051071380): a value of `T: Animal` reaches the methods of `Animal` as a value of the class
        // does, a private one among them `not-visible` (F9); a property and a `static` member of the class, which Q2 gives a body, are
        // `not supported` with a text that names them and Q2; a field, which Q2 does not name, is `not supported` as a reading of the
        // build; a method of the class and one of an interface limit with the same parameters are `ambiguous-call`, as two interfaces'
        // are (a default of issue 605)
        Clean(Animals + "string Speak<T: Animal>(T a) => a.Sound()\n\nprint(Speak(Dog()))");
        Assert.Equal([(ErrorIds.UnknownName, 9)], Errors(Animals + "string Fly<T: Animal>(T a) => a.Fly()\n\nprint(1)"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class Animal {\n    string Secret() => \"s\"\n}\n\nstring S<T: Animal>(T a) => a.Secret()\n\nprint(1)"));
        Assert.Equal(["5: the field `Legs` of the limit `Animal` of `T`, read through a value of it (T19)"], NotSupported("class Animal(int Legs) {\n    pub string Sound() => \"quiet\"\n}\n\nint Legs<T: Animal>(T a) => a.Legs\n\nprint(1)"));
        Assert.Equal(["5: the property `Count` of the limit `Bag` of `T`, read through a value of it (Q2 of issue 605, T19)"], NotSupported("class Bag {\n    pub int Count => 1\n}\n\nint Size<T: Bag>(T b) => b.Count\n\nprint(1)"));
        Assert.Equal(["5: the `static` member `Create` of the limit `Maker`, reached through `T` (Q2 of issue 605, T19)"], NotSupported("class Maker {\n    pub static int Create() => 1\n}\n\nint Fresh<T: Maker>() => T.Create()\n\nprint(1)"));
        Assert.Equal(["5: the `static` member `Most` of the limit `Maker`, reached through `T` (Q2 of issue 605, T19)"], NotSupported("class Maker {\n    pub static int Most = 2\n}\n\nint Size<T: Maker>() => T.Most\n\nprint(1)"));
        Assert.Equal(["10: a method as a value, named without a call (K7, F11)"], NotSupported(Animals + "string S<T: Animal>(T a) {\n    f = a.Sound\n    return \"x\"\n}\n\nprint(1)"));
        var twin = "interface Named {\n    string Name()\n}\n\nclass Animal : Named {\n    pub string Name() => \"a\"\n}\n\nstring N<T: Animal + Named>(T a) => a.Name()\n\nprint(1)";
        Assert.Equal([(ErrorIds.AmbiguousCall, 9)], Errors(twin));
        Assert.Equal("`Name` is declared with the same parameters by the limits `Animal` and `Named` of `T`, so the call fits both (F13, T19)", ErrorText(twin));
    }

    [Fact]
    public void A_method_that_two_limits_declare_is_ambiguous_call()
    {
        // T19 with F13, as C#'s CS0121 (a default of issue 605, comment 7051071380), with a text that names the method and both limits;
        // two methods of the name with other parameters are picked by the arguments
        Assert.Equal([(ErrorIds.AmbiguousCall, 9)], Errors("interface A {\n    int M()\n}\n\ninterface B {\n    int M()\n}\n\nint Both<T: A + B>(T x) => x.M()\n\nprint(1)"));
        Assert.Equal(
            "`M` is declared with the same parameters by the limits `A` and `B` of `T`, so the call fits both (F13, T19)",
            ErrorText("interface A {\n    int M()\n}\n\ninterface B {\n    int M()\n}\n\nint Both<T: A + B>(T x) => x.M()\n\nprint(1)"));
        Clean("interface A {\n    int M(int n)\n}\n\ninterface B {\n    int M(string s)\n}\n\nint Both<T: A + B>(T x) => x.M(1) + x.M(\"s\")\n\nprint(1)");
    }

    [Fact]
    public void A_limit_of_a_text_alone_gives_the_text_and_its_call_and_no_conversion_through_it()
    {
        // A10 with T19 (Q21 of issue 605, comment 7051071380): a limit that declares `string Text()` gives `print`, and one whose only
        // member it is is met by every type with a text; a call of its method is a `string`, the text of the type each copy binds; a
        // conversion of the value to it stays `not supported`, since a type without the interface meets it
        Clean(Texty + "void Show<T: Texty>(T item) {\n    print(item)\n}\n\nShow(1)\nShow(\"a\")\nShow([1, 2])");
        Assert.Equal([(ErrorIds.NoText, 6)], Errors("interface Shape {\n    int Area()\n}\n\nvoid Show<T: Shape>(T item) {\n    print(item)\n}\n\nprint(1)"));
        Assert.Equal("string", TypeOf(Texty + "string Show<T: Texty>(T item) => item.Text()\n\nr = Show(1)\nprint(r)", "r"));
        Clean(Texty + "string Show<T: Texty>(T item) {\n    print(T.Kind)\n    return item.Text()\n}\n\nprint(Show(1))");
        Assert.Equal(["6: a value of `T` where its limit `Texty` is required, which a type meets by its text alone (A10, T19)"], NotSupported(Texty + "void Show<T: Texty>(T item) {\n    Texty t = item\n    print(t)\n}\n\nShow(1)"));
    }

    [Fact]
    public void A_type_argument_meets_a_limit_by_naming_the_interface()
    {
        // T19 (Q11 and Q17 of issue 605, comment 7051071380): a class that names the interface, itself or through a base (K6), and the
        // interface itself meet the limit; a class with the method that does not name it, a data type and a number type do not, at the
        // call's line
        Clean(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nShape s = Square(2)\nprint(AreaOf(s))");
        Clean(Limited + "class Base : Shape {\n    pub int Area() => 1\n}\n\nclass Big : Base {\n}\n\nint AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(Big()))");
        Assert.Equal([(ErrorIds.TypeMismatch, 15)], Errors(Limited + "class Dot {\n    pub int Area() => 0\n}\n\nint AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(Dot()))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(Limited + "data Point(int X)\n\nint AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(Point(1)))"));
        Assert.Equal("`int` does not implement `Shape`, the limit of `T` of `AreaOf` (T19)", ErrorText(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(5))"));
    }

    [Fact]
    public void A_type_argument_meets_a_class_limit_by_deriving_from_it()
    {
        // T19 (Q5 and Q8 of issue 605, comment 7051071380): the class and a class derived from it meet `T: Animal`, a value of either
        // static type; a class that does not derive from it, an interface type and a number type do not, with a text that says so (this
        // change's wording); a caller's `U: Dog` meets it, a caller's `U: Animal` does not meet `T: Dog`, and a caller's class limit
        // that names an interface meets that interface's limit; a data type's class limit holds at its uses
        Clean(Animals + "string Speak<T: Animal>(T a) => a.Sound()\n\nAnimal pet = Dog()\nprint(Speak(Dog()))\nprint(Speak(Animal()))\nprint(Speak(pet))");
        var rock = Animals + "class Rock {\n}\n\nstring Speak<T: Animal>(T a) => a.Sound()\n\nprint(Speak(Rock()))";
        Assert.Equal([(ErrorIds.TypeMismatch, 14)], Errors(rock));
        Assert.Equal("`Rock` does not derive from `Animal`, the limit of `T` of `Speak` (T19)", ErrorText(rock));
        Assert.Equal([(ErrorIds.TypeMismatch, 16)], Errors(Limited + "class Animal {\n    pub string Sound() => \"q\"\n}\n\nstring S<T: Animal>(T a) => a.Sound()\n\nShape s = Square(1)\nprint(S(s))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Animals + "string Speak<T: Animal>(T a) => a.Sound()\n\nprint(Speak(5))"));
        Clean(Animals + "string Speak<T: Animal>(T a) => a.Sound()\n\nstring Outer<U: Dog>(U d) => Speak(d)\n\nprint(Outer(Dog()))");
        var up = Animals + "string Fetch<T: Dog>(T d) => d.Sound()\n\nstring Outer<U: Animal>(U a) => Fetch(a)\n\nprint(1)";
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(up));
        Assert.Equal("`U` has no limit `Dog`, which `T` of `Fetch` requires (T19)", ErrorText(up));
        Clean(Limited + "class Base : Shape {\n    pub int Area() => 1\n}\n\nint AreaOf<T: Shape>(T item) => item.Area()\n\nint Wrap<U: Base>(U b) => AreaOf(b)\n\nprint(Wrap(Base()))");
        Assert.Equal("`int` does not derive from `Animal`, the limit of `T` of `Box` (T19)", ErrorText(Animals + "data Box<T: Animal>(T Item)\n\nb = Box(5)\nprint(1)"));
    }

    [Fact]
    public void A_type_parameter_of_the_caller_meets_a_limit_through_its_own_limits()
    {
        // T19 (Q8 of issue 605, comment 7051071380): `Wrap<U: Shape>` passes its `U` on, `Wrap<U>` does not, at its definition
        Clean(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint Wrap<U: Shape>(U item) => AreaOf(item)\n\nprint(Wrap(Square(3)))");
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint Wrap<U>(U item) => AreaOf(item)\n\nprint(1)"));
        Assert.Equal("`U` has no limit `Shape`, which `T` of `AreaOf` requires (T19)", ErrorText(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint Wrap<U>(U item) => AreaOf(item)\n\nprint(1)"));
        Clean(Texty + "interface Named {\n    string Text()\n}\n\nvoid Show<T: Texty>(T item) {\n    print(item)\n}\n\nvoid Pass<U: Named>(U item) {\n    Show(item)\n}\n\nPass(7)"); // A10: through a text
    }

    [Fact]
    public void A_union_or_a_nullable_type_meets_no_limit_but_a_text_alone()
    {
        // T19 (Q12 of issue 605, comment 7051071380): a union of two classes that implement the limit and a nullable one do not meet it;
        // the interface of a text alone is met by each, as by every type with a text (A10)
        Assert.Equal([(ErrorIds.TypeMismatch, 15)], Errors(Limited + "class Dot : Shape {\n    pub int Area() => 0\n}\n\nint AreaOf<T: Shape>(T item) => item.Area()\n\nint Use(Square | Dot u) => AreaOf(u)\n\nprint(Use(Dot()))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint Use(Square? s) => AreaOf(s)\n\nprint(Use(Square(3)))"));
        Clean(Texty + "void Show<T: Texty>(T item) {\n    print(item)\n}\n\nvoid Use(int | string u) {\n    Show(u)\n}\n\nint? n = null\nShow(n)\nUse(1)");
    }

    [Fact]
    public void An_unmet_limit_takes_its_function_out_of_the_pick()
    {
        // T19 with F13 (Q10 of issue 605, comment 7051071380): `F<int>`, the exact fit, does not meet its limit, so `F(long)` takes the
        // call; where no function fits, the call is `argument-mismatch` with the unmet limit as one function's reason
        Assert.Equal("string", TypeOf(Limited + "int F<T: Shape>(T x) => 1\n\nstring F(long n) => \"long\"\n\nr = F(5)\nprint(r)", "r"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 13)], Errors(Limited + "int F<T: Shape>(T x) => 1\n\nstring F(bool b) => \"bool\"\n\nprint(F(5))"));
        Assert.Contains("`int F<T>(T x)` at line 9: `int` does not implement `Shape`, the limit of `T` of `F` (T19)", ErrorText(Limited + "int F<T: Shape>(T x) => 1\n\nstring F(bool b) => \"bool\"\n\nprint(F(5))"), StringComparison.Ordinal);
    }

    [Fact]
    public void An_unmet_limit_is_reported_at_the_line_of_the_call_after_the_inference()
    {
        // T19 (Q9 and Q20 of issue 605, comment 7051071380): at the call's first line, for an inferred type argument and a written one;
        // T27's `cannot-infer` comes first, the limit taking no part in the inference (a default of issue 605)
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf(\n    5))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nprint(AreaOf<int>(5))"));
        Assert.Equal([(ErrorIds.CannotInfer, 11)], Errors(Limited + "int Count<T: Shape>() => 1\n\nprint(Count())"));
    }

    [Fact]
    public void The_limit_of_a_data_type_holds_at_every_use_and_is_never_implied()
    {
        // T19 (Q7, Q16 and Q20 of issue 605, comment 7051071380): a construction, a written type of a parameter or a field, and a
        // signature over `Box<U>` without the limit are `type-mismatch` at their line, the type declared after its use among them
        var box = Limited + "data Box<T: Shape>(T Item)\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(box + "b = Box(5)\nprint(b.Item)"));
        Assert.Equal("`int` does not implement `Shape`, the limit of `T` of `Box` (T19)", ErrorText(box + "b = Box(5)\nprint(b.Item)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(box + "b = Box<int>(5)\nprint(b.Item)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(box + "int Count(Box<int> b) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(box + "int Count<U>(Box<U> b) => 1\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(box + "class Holder(Box<int> B)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(Limited + "data Bag(Box<int> B)\ndata Box<T: Shape>(T Item)\n\nprint(1)"));
        Clean(box + "int Count<U: Shape>(Box<U> b) => b.Item.Area()\n\nprint(Count(Box(Square(2))))");
    }

    [Fact]
    public void A_value_of_a_type_parameter_converts_to_its_limits()
    {
        // T19, as C# converts it (a default of issue 605, comment 7051071380): to an interface among its limits and to no other; with a
        // class limit, to the class and its bases and to an interface the class implements, and to no class derived from it (a reading
        // of the build, as C# converts it)
        Clean(Limited + "int Describe(Shape s) => s.Area()\n\nint Pass<T: Shape>(T item) => Describe(item)\n\nprint(Pass(Square(3)))");
        Assert.Equal([(ErrorIds.TypeMismatch, 15)], Errors(Limited + "interface Named {\n    string Name()\n}\n\nint Describe(Named n) => 1\n\nint Pass<T: Shape>(T item) => Describe(item)\n\nprint(1)"));
        Clean(Animals + "string Hear(Animal a) => a.Sound()\n\nstring Pass<T: Dog>(T d) => Hear(d)\n\nprint(Pass(Dog()))");
        Clean(Limited + "class Base : Shape {\n    pub int Area() => 1\n}\n\nint Describe(Shape s) => s.Area()\n\nint Pass<T: Base>(T b) => Describe(b)\n\nprint(Pass(Base()))");
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Animals + "string Hear(Dog d) => d.Sound()\n\nstring Pass<T: Animal>(T a) => Hear(a)\n\nprint(1)"));
    }

    [Fact]
    public void A_copy_of_a_function_that_reads_its_type_reaches_the_limits_alone()
    {
        // T19 with T33 (Q13 of issue 605, comment 7051071380): through a parameter of `T`, a local written `T` and a local that takes one
        // of them, a copy for `Square` reaches `Area` and neither `Perimeter` nor `Side`, at the line of the copy's text; with a class
        // limit, a copy for `Dog` reaches the methods of `Animal` and not `Bark`, which `Dog` alone declares (Q5)
        var square = "interface Shape {\n    int Area()\n}\n\nclass Square(int Side) : Shape {\n    pub int Area() => Side * Side\n    pub int Perimeter() => 4 * Side\n}\n\nint Measure<T: Shape>(T item) {\n    print(T.Kind)\n";
        Clean(square + "    return item.Area()\n}\n\nprint(Measure(Square(3)))");
        Assert.Equal([(ErrorIds.UnknownName, 12)], Errors(square + "    return item.Perimeter()\n}\n\nprint(Measure(Square(3)))"));
        Assert.Equal([(ErrorIds.UnknownName, 12)], Errors(square + "    return item.Side\n}\n\nprint(Measure(Square(3)))"));
        Assert.Equal([(ErrorIds.UnknownName, 13)], Errors(square + "    T x = item\n    return x.Perimeter()\n}\n\nprint(Measure(Square(3)))"));
        Assert.Equal([(ErrorIds.UnknownName, 13)], Errors(square + "    x = item\n    return x.Perimeter()\n}\n\nprint(Measure(Square(3)))"));
        Assert.Equal("`T.Create` names no `static` member of a limit of `T` (V10, T19)", ErrorText(square + "    return T.Create()\n}\n\nprint(Measure(Square(3)))"));
        var dog = "class Animal {\n    pub virtual string Sound() => \"quiet\"\n}\n\nclass Dog : Animal {\n    pub string Bark() => \"woof\"\n}\n\nstring M<T: Animal>(T a) {\n    print(T.Kind)\n";
        Clean(dog + "    return a.Sound()\n}\n\nprint(M(Dog()))");
        Assert.Equal([(ErrorIds.UnknownName, 11)], Errors(dog + "    return a.Bark()\n}\n\nprint(M(Dog()))"));
    }

    [Fact]
    public void A_carrier_the_build_does_not_read_is_not_supported_with_its_limit_by_a_text_that_names_it()
    {
        // T19 (Q18 of issue 605, comment 7051071380): a generic class, interface and actor and a method with type parameters of its own
        // with a limit are `not supported` at their declaration, by the text that names the carrier, their limits unread (E1)
        Assert.Equal(["9: not supported: a generic class (T19, chapter 7)"], Check(Limited + "class Box<T: Shape>(T Item)\n\nprint(1)").Diagnostics.Sorted.Select(d => d.ToString()));
        Assert.Equal(["9: not supported: a generic interface (T19, K6)"], Check(Limited + "interface Store<T: Shape> {\n    int Count()\n}\n\nprint(1)").Diagnostics.Sorted.Select(d => d.ToString()));
        Assert.Equal(["9: not supported: a generic actor (U1, T19)"], Check(Limited + "actor Worker<T: Shape> {\n}\n\nprint(1)").Diagnostics.Sorted.Select(d => d.ToString()));
        Assert.Equal(["10: not supported: a method with type parameters of its own (section 4, T19)"], Check(Limited + "class Tool {\n    pub int Same<T: Shape>(T item) => 1\n}\n\nprint(1)").Diagnostics.Sorted.Select(d => d.ToString()));
    }

    [Fact]
    public void A_copy_passes_its_type_parameter_on_by_its_own_limits()
    {
        // T19 with T33 (Q22 and Q8 of issue 605, comment 7051071380): a function that reads its type passes its `T` on to a limited
        // function by the limits it writes for `T`, whatever its copy binds: without the limit, every copy is Q9's `type-mismatch` for a
        // caller's type parameter at the inner call's line, through a parameter of `T`, a local written `T`, a parameter of `List<T>` and an item of one;
        // with it, the copy compiles
        var reader = Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint M<T>(T item) {\n    print(T.Kind)\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(reader + "    return AreaOf(item)\n}\n\nprint(M(Square(3)))"));
        Assert.Equal("`T` has no limit `Shape`, which `T` of `AreaOf` requires (T19)", ErrorText(reader + "    return AreaOf(item)\n}\n\nprint(M(Square(3)))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(reader + "    return AreaOf(item)\n}\n\nprint(M(5))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 14)], Errors(reader + "    T x = item\n    return AreaOf(x)\n}\n\nprint(M(Square(3)))"));
        Clean(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint M<T: Shape>(T item) {\n    print(T.Kind)\n    return AreaOf(item)\n}\n\nprint(M(Square(3)))");
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(Limited + "int Sum<U: Shape>(List<U> xs) => xs[0].Area()\n\nint M<T>(List<T> items) {\n    print(T.Kind)\n    return Sum(items)\n}\n\nmut squares = List<Square>()\nsquares.Add(Square(2))\nprint(M(squares))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(Limited + "int AreaOf<T: Shape>(T item) => item.Area()\n\nint M<T>(List<T> items) {\n    print(T.Kind)\n    return AreaOf(items[0])\n}\n\nmut squares = List<Square>()\nsquares.Add(Square(2))\nprint(M(squares))"));
    }

    [Fact]
    public void The_kind_of_an_interface_type_in_a_copy_is_not_supported_at_the_member()
    {
        // T33 with T19 (Q11 of issue 605): a value whose type is an interface gives a copy the interface type, whose kind T33 does not name,
        // so `T.Kind`, a `match` on it, a loop over `T.Fields` and `T.Make` are `not supported` there, with a limit and without one; the
        // copy for a class reads its kind
        const string Shape = "Shape s = Square(4)\n";
        Clean(Limited + "int Measure<T: Shape>(T item) {\n    print(T.Kind)\n    return item.Area()\n}\n\nprint(Measure(Square(4)))");
        const string Kind = "`T.Kind` where `T` is the interface type `Shape`, whose kind T33 does not name (T33)";
        Assert.Equal(["10: " + Kind], NotSupported(Limited + "int Measure<T: Shape>(T item) {\n    print(T.Kind)\n    return item.Area()\n}\n\nShape s = Square(4)\nprint(Measure(s))"));
        Assert.Equal(["10: " + Kind], NotSupported(Limited + "int Measure<T>(T item) {\n    print(T.Kind)\n    return 1\n}\n\nShape s = Square(4)\nprint(Measure(s))"));
        Assert.Equal(["9: " + Kind], NotSupported(Limited + "string Name<T: Shape>(T item) => match T.Kind {\n    TypeKind.Class => \"class\"\n    else => \"other\"\n}\n\n" + Shape + "print(Name(s))"));
        Assert.Equal(["10: `T.Fields` where `T` is the interface type `Shape`, whose kind T33 does not name (T33)"], NotSupported(Limited + "void Walk<T: Shape>(T item) {\n    for f in T.Fields {\n        print(f.Name)\n    }\n}\n\n" + Shape + "Walk(s)"));
        Assert.Equal(["9: `T.Make` where `T` is the interface type `Shape`, whose kind T33 does not name (T33)"], NotSupported(Limited + "T Fresh<T: Shape>(T item) => T.Make(f => 0)\n\n" + Shape + "print(Fresh(s).Area())"));
    }

    // ---- functions (chapter 8) ----------------------------------------------------------------------

    [Fact]
    public void A_function_with_a_result_whose_end_can_be_reached_is_missing_return_at_its_first_line()
    {
        // F3 with E1: the end that can be reached is a defect of the function, at its first line; a bare `return` in such a function is a
        // defect of that statement, at its line; F3 makes `return` with a value in a `void` function (F4) `type-mismatch`, reported where the
        // value itself is clean (E1), while a value as the expression body of one is E4's `syntax` (the reading in the README: F2 and F4 name
        // no id for that shape, where F3 names this one)
        Assert.Equal([(ErrorIds.MissingReturn, 1)], Errors("int Sign(int n) {\n    if n < 0 {\n        return -1\n    }\n}\n\nprint(Sign(3))"));
        Assert.Equal([(ErrorIds.MissingReturn, 2)], Errors("int Sign(int n) {\n    return\n}\n\nprint(Sign(3))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("void Show(int n) {\n    return n\n}\n\nShow(3)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("void Show(int n) {\n    return m\n}\n\nShow(3)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("int Sign(int n) {\n    return \"x\"\n}\n\nprint(Sign(3))"));
        Clean("int Max(int a, int b) {\n    if a > b {\n        return a\n    }\n    return b\n}\n\nprint(Max(2, 3))");
        Clean("int Sign(int n) {\n    if n > 0 {\n        return 1\n    } else if n < 0 {\n        return -1\n    } else {\n        return 0\n    }\n}\n\nprint(Sign(5))");
        Clean("string Name(int n) {\n    match n {\n        0 => return \"zero\"\n        else => return \"many\"\n    }\n}\n\nprint(Name(0))");
    }

    [Fact]
    public void A_bare_return_gives_the_void_case_of_the_result_and_a_bare_throw_in_the_arm_of_that_case_is_throw_needs_value()
    {
        // F3 (issue 641, assumed): a bare `return` gives the result's `void` case, the success or another, and is `missing-return` only
        // where the result holds none; the end of a function whose `void` case stands beside another success stays `missing-return`
        const string find = "data Circle(int R)\n\nCircle | void Find(bool b) {\n    if b {\n        return Circle(1)\n    }\n\n    return\n}\n\n";
        Clean(find + "print(1)");
        Assert.Equal([(ErrorIds.MissingReturn, 8)], Errors(find.Replace("Circle | void Find", "Circle | string Find") + "print(1)"));
        Assert.Equal("a bare `return` in a function whose result holds no `void` case (F3)", ErrorText(find.Replace("Circle | void Find", "Circle | string Find") + "print(1)"));
        Assert.Equal([(ErrorIds.MissingReturn, 3)], Errors(find.Replace("\n\n    return\n}", "\n}") + "print(1)"));

        // a lambda's bare `return` reads the lambda's result, as a function's does; the control's result holds no `void` case
        const string show = "data Circle(int R)\n\nstring Show((bool) => Circle | void f, bool b) {\n    return match f(b) {\n        Circle c => \"circle {c.R}\"\n"
            + "        void => \"none\"\n    }\n}\n\nprint(Show((b) => {\n    if b {\n        return Circle(2)\n    }\n\n    return\n}, true))";
        Clean(show);
        Assert.Equal([(ErrorIds.MissingReturn, 15)], Errors(show.Replace("Circle | void f", "Circle | string f").Replace("void => \"none\"", "string s => s")));

        // O7 (issue 641, assumed): the arm of a `void` case holds no value a bare `throw` could throw; the control's arm gives the `void`
        // case of its own function with a bare `return`
        const string take = "Circle | void Take(bool b) {\n    Circle c = Find(b) else {\n        void => throw\n    }\n\n    return c\n}\n\nprint(1)";
        Assert.Equal([(ErrorIds.ThrowNeedsValue, 13)], Errors(find + take));
        Assert.Equal("a bare `throw` throws the case its arm took, and a `void` case holds none (O7)", ErrorText(find + take));
        Clean(find + take.Replace("void => throw", "void => return"));
    }

    [Fact]
    public void A_bare_throw_in_an_else_arm_that_takes_the_void_case_is_throw_needs_value()
    {
        // O7 (issue 650, assumed): the arm `else` takes the cases no arm before it handled; where they hold the `void` case, a bare `throw`
        // there has no value to throw, as in the arm of a `void` case; the controls: an arm `void =>` before it leaves `else` the case
        // `NotFound` alone, and a result with no `void` case leaves `else` cases that each hold a value
        const string find = "data Circle(int R)\ndata NotFound\n\nCircle | void | NotFound Find(bool b) {\n    return Circle(1)\n}\n\n";
        const string get = "Circle Get(bool b) {\n    return Find(b) else {\n        else => throw\n    }\n}\n\nprint(Get(true).R)";
        Assert.Equal([(ErrorIds.ThrowNeedsValue, 10)], Errors(find + get));
        Assert.Equal("a bare `throw` throws the case its arm took, and `else` here takes the `void` case, which holds none (O7)", ErrorText(find + get));
        Clean(find + get.Replace("        else => throw", "        void => return Circle(0)\n        else => throw"));
        Clean(find.Replace("Circle | void | NotFound Find", "Circle | NotFound Find") + get);
    }

    [Fact]
    public void A_name_an_arm_of_the_void_case_binds_is_syntax_at_the_arm_and_the_arm_without_it_is_clean()
    {
        // F4: `void` is no type of a name an arm binds, of a `match` over a value or over a call or of `else` after a call (C4, O5), and the arm
        // is written `void =>` (the owner, 2026-11-25, issue 632, comment 7158347230); the name is an error, so a read of it carries no second
        // error, O10's text of a call among them (E1); each row's control is the same arm with no name
        const string Value = "data Circle(int R)\n\nstring D(Circle | void s) {\n    return match s {\n        Circle c => \"circle {c.R}\"\n        void v => \"none\"\n    }\n}\n\nprint(D(Circle(2)))";
        const string Call = "data Circle(int R)\n\nvoid | Circle Make(bool b) {\n    if b {\n        return Circle(1)\n    }\n}\n\nstring D(bool b) {\n    return match Make(b) {\n        Circle c => \"circle {c.R}\"\n        void v => \"none\"\n    }\n}\n\nprint(D(true))";
        const string Else = "data Circle(int R)\n\nCircle | void Find(bool b) {\n    return Circle(1)\n}\n\nint R(bool b) {\n    Circle c = Find(b) else {\n        void v => return 0\n    }\n    return c.R\n}\n\nprint(R(true))";
        const string Lost = "int R(bool b) {\n    int c = Lost(b) else {\n        void v => return 0\n    }\n    return c\n}\n\nprint(R(true))";
        Assert.Equal([(ErrorIds.Syntax, 6)], Errors(Value));
        Assert.Equal([(ErrorIds.Syntax, 6)], Errors("data Circle(int R)\n\nvoid | Circle P(Circle | void s) {\n    return match s {\n        Circle c => c\n        void v => v\n    }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 12)], Errors(Call));
        Assert.Equal([(ErrorIds.Syntax, 9)], Errors(Else));
        Assert.Equal([(ErrorIds.UnknownName, 2), (ErrorIds.Syntax, 3)], Errors(Lost));
        Clean(Value.Replace("void v =>", "void =>"));
        Clean(Call.Replace("void v =>", "void =>"));
        Clean(Else.Replace("void v =>", "void =>"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors(Lost.Replace("void v =>", "void =>")));
    }

    [Fact]
    public void The_end_of_a_while_true_is_reached_only_through_a_break_of_its_own()
    {
        // F3, as in C#: the end point of a `while` whose condition is the constant `true` is reached only through a `break` of that loop that
        // can be reached, so a function, a method or a lambda with a result that ends in one needs no `return` after it; a `break` of the loop
        // makes its end reachable again, a `break` of a loop inside it does not, nor one after a statement whose end cannot be reached
        const string Search = "int First(List<int> xs) {\n    mut i = 0\n    while true {\n        if xs[i] > 2 {\n            return xs[i]\n        }\n\n        i = i + 1\n    }\n}\n\nprint(First([1, 2, 3, 4]))";
        Clean(Search);
        Assert.Equal([(ErrorIds.MissingReturn, 1)], Errors(Search.Replace("        i = i + 1\n", "        if i == xs.Count {\n            break\n        }\n\n        i = i + 1\n")));
        Assert.Equal([(ErrorIds.MissingReturn, 1)], Errors(Search.Replace("    while true {", "    mut go = true\n    while go {")));
        // every condition whose value is a constant is read as that value, as C# reads it (section 4, the owner, 2026-11-08, "C#'s rule"):
        // in any number of parentheses, under `!`, `&&` and a comparison of constants; the branch it does not take is never reached
        Clean(Search.Replace("    while true {", "    while (true) {"));
        Clean(Search.Replace("    while true {", "    while ((true)) {"));
        Clean(Search.Replace("    while true {", "    while !false {"));
        Clean(Search.Replace("    while true {", "    while true && true {"));
        Clean(Search.Replace("    while true {", "    while 1 == 1 {"));
        Clean(Search.Replace("        i = i + 1\n", "        if false {\n            break\n        }\n\n        i = i + 1\n")); // never reached
        Clean("int One() {\n    if true {\n        return 1\n    }\n}\n\nprint(One())"); // its end never reached, as C#'s `if (true) return 1;`
        Clean("int Two() {\n    if false {\n        print(0)\n    } else {\n        return 2\n    }\n}\n\nprint(Two())");
        Assert.Equal([(ErrorIds.MissingReturn, 1)], Errors("int Zero() {\n    while false {\n        return 0\n    }\n}\n\nprint(Zero())")); // ends at once
        Assert.Equal([(ErrorIds.MissingReturn, 1)], Errors("int One() {\n    if false {\n        return 1\n    }\n}\n\nprint(One())"));
        // N3: the branch a constant condition does not take adds nothing to what holds after the `if`
        const string Flip = "mut string? s = \"a\"\nif false {\n    s = null\n}\n\nprint(s.Bytes.Count)";
        Clean(Flip);
        Assert.Equal([(ErrorIds.NullableUnchecked, 6)], Errors(Flip.Replace("if false", "if true")));
        Clean(Search.Replace("            return xs[i]\n", "            return xs[i]\n            break\n")); // after the `return`, never reached
        Clean("int Spin() {\n    while true {\n        while true {\n            return 1\n        }\n\n        break\n    }\n}\n\nprint(Spin())"); // after an endless loop
        Clean(Search.Replace("        i = i + 1\n", "        mut j = 0\n        while j < 3 {\n            if j == i {\n                break\n            }\n\n            j = j + 1\n        }\n\n        i = i + 1\n"));
        Clean("int Pick(bool b) {\n    if b {\n        while true {\n            return 1\n        }\n    } else {\n        return 2\n    }\n}\n\nprint(Pick(true))");
        Clean("class C(int N) {\n    pub int Get() {\n        while true {\n            return N\n        }\n    }\n}\n\nprint(C(1).Get())");
        Clean("f = (int n) => {\n    while true {\n        return n + 1\n    }\n}\n\nprint(f(1))");
        Clean(Search.Replace("    }\n}\n\nprint(First", "    }\n\n    return 0\n}\n\nprint(First")); // code after the loop stays accepted, as in C#
        // N3 reads the same flow: after an `if e == null` whose block ends in such a loop `e` is not null, and a `break` of the loop undoes it
        const string Size = "int Size(string? e) {\n    if e == null {\n        while true {\n            return 0\n        }\n    }\n\n    return e.Bytes.Count\n}\n\nprint(Size(\"ab\"))";
        Clean(Size);
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(Size.Replace("            return 0\n", "            break\n")));
        Clean(Size.Replace("            return 0\n", "            return 0\n            break\n")); // a `break` never reached leaves `e` as it was
        // N3: a `continue` after a statement whose end cannot be reached adds nothing to what holds at the loop's head, as a `break` adds
        // nothing to what holds after the loop; one that is reached brings back the `null` it saw
        const string Len = "int Len() {\n    mut string? s = \"abc\"\n    mut n = 0\n    while n < 3 {\n        n = n + 1\n        if n == 2 {\n            s = null\n            return 0\n            continue\n        }\n    }\n\n    return s.Bytes.Count\n}\n\nprint(Len())";
        Clean(Len);
        Assert.Equal([(ErrorIds.NullableUnchecked, 12)], Errors(Len.Replace("            return 0\n", "")));
    }

    [Fact]
    public void A_function_is_visible_in_the_whole_file_and_one_declared_inside_a_block_is_not_read()
    {
        // F6 makes a declaration of the file visible in the whole file and says nothing of one inside a block (the reading in the README):
        // inside its block the name of such a declaration is one the checker does not read, so a use of it there is no error of its own (E1),
        // and outside its block the name is not visible, `unknown-name` (V10), as a type's name and a function's name are where no type or
        // function of the file has it; its body is read with its diagnostics dropped, so that a variable around it that it reads counts as used
        Clean("print(Double(4))\n\nint Double(int n) => n * 2");
        Assert.Equal(["2: a function declared inside a block (F1, F6)"], NotSupported("void F() {\n    int G() => 1\n    print(G())\n}\n\nF()"));
        Assert.Equal(["2: a type declared inside a block (D1, F6)"], NotSupported("if true {\n    data P(int X)\n    print(P(1).X)\n}"));
        Assert.Equal(["3: a function declared inside a block (F1, F6)"], NotSupported("void F() {\n    n = 1\n    int G() => n\n    print(G())\n}\n\nF()"));
        var (outside, _) = Check("void F() {\n    int G() => 1\n    print(G())\n}\n\nF()\nprint(G())");
        Assert.Equal(["2: not supported: a function declared inside a block (F1, F6)", "7: error unknown-name: no `G` is visible here (V10)"], outside.Sorted.Select(d => d.ToString()));
        var (elsewhere, _) = Check("void F() {\n    if true {\n        data P(int X)\n        print(P(1).X)\n    }\n}\n\nint G(P p) => 1\n\nF()\nprint(G(1))");
        Assert.Equal([(ErrorIds.UnknownName, 8)], elsewhere.Sorted.Where(d => d.IsError).Select(d => (d.Id, d.Line)));
        var (asType, _) = Check("void F() {\n    int G() => 1\n    G x = G()\n    print(x)\n}\n\nF()");
        Assert.Equal([(ErrorIds.UnknownName, 3)], asType.Sorted.Where(d => d.IsError).Select(d => (d.Id, d.Line))); // a function's name is no type
    }

    [Fact]
    public void A_lambda_takes_the_function_type_expected_of_it_or_needs_typed_parameters()
    {
        // F7, F11, T27; F11 makes a lambda whose body is a call with a `void` success, under a function type whose result is not `void`,
        // `type-mismatch` at the lambda, where O10 makes a `void` call elsewhere where a value stands `syntax`; a parameter of a lambda of the
        // top-level code reserves no name in a top-level function, `x` beside `Show(int x)` (F16, the owner, 2026-10-21); a written
        // parameter type that does not fit is the one error of the lambda, which is then read with it error-typed (E1)
        Clean("int Apply((int) => int f, int n) => f(n)\n\nprint(Apply(x => x + 1, 4))");
        Assert.Equal([(ErrorIds.CannotInfer, 1)], Errors("f = x => x * 2\nprint(f(2))"));
        Assert.Equal("(int) => int", TypeOf("f = (int x) => x * 2\nprint(f(2))", "f"));
        Assert.Equal("() => int", TypeOf("mut n = 1\nfirst = () => n\nn = 2\nprint(first())", "first"));
        Assert.Equal("(int) => void", TypeOf("f = (int x) => print(x)\nf(1)", "f"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("int Apply((int) => int f, int n) => f(n)\n\nvoid Show(int x) {\n}\nprint(Apply(x => Show(x), 4))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("int Apply((int) => int f, int n) => f(n)\n\nprint(Apply((x, y) => x, 4))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("y = 5\nint Apply((int) => int f, int n) => f(n)\n\nprint(Apply((a, b) => y, 4))")); // the body is read after the error: `y` counts as read
        Clean("void Run((int) => void f) {\n    f(1)\n}\n\nRun(x => print(x))");
        // F11 with O10: under a result whose first case is `void`, a lambda whose body is a call with a `void` success fits, as its block
        // form does, under a nullable function type and beside more than one other case too; under a result whose first case is not
        // `void`, a body of another type and a function value of type `() => void` stay `type-mismatch` (the owner, 2026-11-05, #110,
        // comment 6659026217)
        var run = "data Oops\n\nvoid | Oops Run(() => void | Oops f) {\n    f()\n}\n\n";
        Clean(run + "Run(() => print(\"x\")) else {\n    Oops => print(\"oops\")\n}");
        Clean("void | IoError Run((int) => void | IoError f) {\n    f(1)\n}\n\nRun(n => print(n)) else {\n    IoError e => print(\"io\")\n}");
        Clean("data Oops\n\nvoid | Oops Run((() => void | Oops)? f) {\n    if f != null {\n        f()\n    }\n}\n\nRun(() => print(\"x\")) else {\n    Oops => print(\"oops\")\n}");
        Clean("data Oops\ndata Nope\n\nvoid | Oops | Nope Run(() => void | Oops | Nope f) {\n    f()\n}\n\nRun(() => print(\"x\")) else {\n    Oops => print(\"oops\")\n    Nope => print(\"nope\")\n}");
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(run + "Run(() => 5) else {\n    Oops => print(\"oops\")\n}"));
        // the refusals that stay: the lambda's names the rule that lets a `void` call fit, and a function value's names the lambda written
        // at the call that fits, its parameters by the first names nothing here takes, the other arguments as a default is written and a
        // member's callee in full (the owner, 2026-11-05, #110, comment 6664353093; the forms beyond `Run(() => say())` assumed); a
        // function value that such a lambda would not make fit gets no hint
        string Said(string program) => string.Join("|", Check(program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
        var fits = "; a `void` call fits only where the first case is `void` (F11, O10, T1)";
        Assert.Equal("5: type-mismatch: the lambda's result is `void` where `(int) => int` requires an `int`" + fits, Said("int Apply((int) => int f, int n) => f(n)\n\nvoid Show(int x) {\n}\nprint(Apply(x => Show(x), 4))"));
        var get = "data Oops\n\nint | Oops Get(() => int | Oops f) => f()\n\n";
        Assert.Equal("5: type-mismatch: the lambda's result is `void` where `() => (int | Oops)` requires an `int | Oops`" + fits, Said(get + "x = Get(() => print(\"x\")) else {\n    Oops => 0\n}\nprint(x)"));
        var hint = " where a `() => (void | Oops)` is required; write a lambda at the call: ";
        Assert.Equal("8: type-mismatch: a `() => void`" + hint + "`Run(() => say())` (T1)", Said(run + "say = () => print(\"x\")\nRun(say) else {\n    Oops => print(\"oops\")\n}")); // a function value
        Assert.Equal("8: type-mismatch: a `() => void`" + hint + "`Run(() => g())` (T1)", Said(run + "void | Oops Twice(() => void g) {\n    Run(g)\n}\n\nTwice(() => print(\"x\")) else {\n    Oops => print(\"oops\")\n}"));
        Assert.Equal("8: type-mismatch: a `() => void`" + hint + "`Run(f: () => say())` (T1)", Said(run + "say = () => print(\"x\")\nRun(f: say) else {\n    Oops => print(\"oops\")\n}"));
        Assert.Equal("11: type-mismatch: a `() => void`" + hint + "`r.Go(() => say())` (T1)", Said("data Oops\n\nclass Runner {\n    pub void | Oops Go(() => void | Oops f) {\n        f()\n    }\n}\n\nr = Runner()\nsay = () => print(\"x\")\nr.Go(say) else {\n    Oops => print(\"oops\")\n}"));
        var each = "data Oops\n\nvoid | Oops Each(int n, (int) => void | Oops f) {\n    f(n)\n}\n\n";
        Assert.Equal("10: type-mismatch: a `(int) => void` where a `(int) => (void | Oops)` is required; write a lambda at the call: `Each(3, y => show(y))` (T1)", Said(each + "x = 1\nprint(x)\nshow = (int n) => print(n)\nEach(3, show) else {\n    Oops => print(\"oops\")\n}"));
        Assert.Equal("8: type-mismatch: a `(int, string) => void` where a `(int, string) => (void | Oops)` is required; write a lambda at the call: `Pair((x, y) => both(x, y))` (T1)", Said("data Oops\n\nvoid | Oops Pair((int, string) => void | Oops f) {\n    f(1, \"a\")\n}\n\nboth = (int n, string s) => print(s)\nPair(both) else {\n    Oops => print(\"oops\")\n}"));
        Assert.Equal("8: type-mismatch: a `() => int` where a `() => (void | Oops)` is required (T1)", Said(run + "five = () => 5\nRun(five) else {\n    Oops => print(\"oops\")\n}"));
        Assert.Equal("8: type-mismatch: a `(string) => void` where a `(int) => (void | Oops)` is required (T1)", Said(each + "show = (string s) => print(s)\nEach(3, show) else {\n    Oops => print(\"oops\")\n}"));
        Assert.Equal("6: type-mismatch: a `() => void` where a `() => (int | Oops)` is required (T1)", Said(get + "say = () => print(\"x\")\nx = Get(say) else {\n    Oops => 0\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("int Apply((int) => int f, int n) => f(n)\n\nprint(Apply((string s) => 1, 4))"));
    }

    [Fact]
    public void A_lambda_cannot_change_a_variable_around_it()
    {
        // F11: an assignment, a path assignment, a mut method and a mut argument on a captured variable are capture-assign
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors("mut total = 0\nmut xs = List<int>()\nxs.Add(1)\nbig = xs.Where(x => {\n    total = total + x\n    return x > 0\n})\nprint(big.Count)\nprint(total)"));
        Assert.Equal([(ErrorIds.CaptureAssign, 2)], Errors("mut ys = List<int>()\nf = (int x) => ys.Add(x)\nf(1)\nprint(ys.Count)"));
        Assert.Equal([(ErrorIds.CaptureAssign, 4)], Errors("data Point(int X)\n\nmut p = Point(1)\nf = (int x) => { p.X = x }\nf(2)\nprint(p.X)"));
        Assert.Equal([(ErrorIds.CaptureAssign, 6)], Errors("void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nmut numbers = List<int>()\nf = (int x) => Fill(mut numbers)\nf(1)\nprint(numbers.Count)"));
        Clean("limit = 1\nmut xs = List<int>()\nxs.Add(1)\nprint(xs.Where(x => x > limit).Count)");
    }

    [Fact]
    public void Two_functions_whose_parameters_do_not_differ_are_duplicate_function_at_the_second()
    {
        // F12: names, defaults and the mut marker make no difference; the call carries no second error
        Assert.Equal([(ErrorIds.DuplicateFunction, 5)], Errors("void Fill(List<int> xs) {\n    print(xs.Count)\n}\n\nvoid Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nFill(List<int>())"));
        Assert.Equal([(ErrorIds.DuplicateFunction, 2)], Errors("int F(int a) => a\nint F(int b = 1) => b\nprint(F(1))"));
        Assert.Equal([(ErrorIds.DuplicateFunction, 2)], Errors("int F(int a) => a\nint F<T>(int b) => b\nprint(F(1))")); // F12 names the parameters, not the type parameters
        Assert.Equal([(ErrorIds.DuplicateFunction, 2), (ErrorIds.TypeMismatch, 3)], Errors("int F(int a) => a\nint F(int b) {\n    return \"s\"\n}\nprint(F(1))")); // the duplicate's body is checked all the same
        Clean("void Show(int n) {\n    print(\"int {n}\")\n}\n\nvoid Show(string s) {\n    print(\"text {s}\")\n}\n\nvoid Show(int a, int b) {\n    print(\"pair {a} {b}\")\n}\n\nShow(4)\nShow(\"four\")\nShow(4, 5)");
    }

    [Fact]
    public void A_call_that_fits_more_than_one_function_none_exactly_is_ambiguous_call()
    {
        // F13: the function whose parameters have exactly the argument's types, with no default value used, wins, so `Show(int n)` beats
        // `Show(int a, int b = 0)`; the function without type parameters wins over a generic one. F14: a literal has its own type for the pick
        // of an overloaded function, `Show(4)` fits `Show(long)` and not `Show(short)`; where the function is not overloaded the parameter's
        // type reaches the literal (L17), so `H(1)` with one `H(byte b)` compiles and the same call with a second `H` does not
        var shows = "void Show(int n) {\n    print(\"int {n}\")\n}\n\nvoid Show(long n) {\n    print(\"long {n}\")\n}\n\n";
        Assert.Equal([(ErrorIds.AmbiguousCall, 10)], Errors(shows + "short s = 4\nShow(s)"));
        Clean(shows + "int i = 4\nlong big = 4\nShow(i)\nShow(big)\nShow(4)\nShow(4000000000)\nShow(4L)");
        Clean("void Show(short n) {\n    print(\"short {n}\")\n}\n\nvoid Show(long n) {\n    print(\"long {n}\")\n}\n\nShow(4)");
        Clean("void Show<T>(T x) {\n    print(1)\n}\n\nvoid Show(int n) {\n    print(n)\n}\n\nShow(4)");
        Clean("void Show(int n) {\n    print(\"int {n}\")\n}\n\nvoid Show(int a, int b = 0) {\n    print(\"two {a} {b}\")\n}\n\nint i = 4\nShow(i)");
        var h = "void H(byte b) {\n    print(b)\n}\n\n";
        Clean(h + "H(1)");
        Assert.Equal([(ErrorIds.ArgumentMismatch, 9)], Errors(h + "void H(string s) {\n    print(s)\n}\n\nH(1)"));
        // F13 with F14 (the owner, 2026-10-21): a call that fits none of several functions is argument-mismatch, whichever order the
        // declarations stand in (the test below)
        Assert.Equal([(ErrorIds.ArgumentMismatch, 9)], Errors("void H(string s) {\n    print(s)\n}\n\n" + h + "H(1)"));
    }

    [Fact]
    public void A_call_that_fits_none_of_several_functions_is_argument_mismatch_at_the_call_naming_each_function()
    {
        // F13 with F14 (the owner, 2026-10-21): one id, whatever kept each function from fitting, at the first line of the call, as E1 reports an
        // error of the whole construct (the record's reading); the message names each function and why it does not fit, and its words are not
        // pinned, since a test pins the id and the line of an error, never its message (E2), only its shape (the test below); a name with one
        // function keeps the error of its argument at the argument's line, and so does a name whose second function is a duplicate, which takes
        // no part in the pick (F12)
        var two = "void Show(int n) {\n    print(n)\n}\n\nvoid Show(string s) {\n    print(s)\n}\n\n";
        Assert.Equal([(ErrorIds.ArgumentMismatch, 10)], Errors(two + "long big = 5\nShow(big)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 9)], Errors(two + "Show(\n    true)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 9)], Errors(two + "Show(1, 2)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 9)], Errors(two + "Show<int>(1)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 4)], Errors("T Pick<T>(T a, T b) => a\nint Pick(int a) => a\n\nprint(Pick(1, \"a\"))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("void Take(int n) {\n    print(n)\n}\n\nTake(\n    true)"));
        Assert.Equal([(ErrorIds.DuplicateFunction, 2), (ErrorIds.TypeMismatch, 3)], Errors("int F(int a) => a\nint F(int b = 1) => b\nprint(F(true))"));
    }

    [Fact]
    public void The_message_of_a_call_that_fits_none_of_several_functions_has_a_line_per_function()
    {
        // F13: a head line and one line per function, each as its declaration writes it; a char or string default that the source writes with
        // an escape (L7, L16) stands as `...`, so that no line break or quote of its value splits the message
        var (diagnostics, _) = Check("void Show(char c = '\\n') {\n    print(c)\n}\n\nvoid Show(int n, string s = \"a\\\"b\") {\n    print(n)\n}\n\nShow(true)");
        var message = Assert.Single(diagnostics.Items).Message;
        Assert.Equal(3, message.Split('\n').Length);
        Assert.DoesNotContain("a\"b", message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_argument_with_an_error_of_its_own_leaves_the_pick_of_an_overload_open()
    {
        // E1: an argument the checker could not type, or a `void` call standing as one, which O10 makes `syntax` wherever the parameter is (the
        // reading in the README), carries its own error; a call that fits no function or more than one of them with it reports nothing more,
        // since the argument may have been meant for any of them
        var two = "void Show(int n) {\n    print(n)\n}\n\nvoid Show(string s) {\n    print(s)\n}\n\n";
        Assert.Equal([(ErrorIds.UnknownName, 9)], Errors(two + "Show(missing)"));
        Assert.Equal([(ErrorIds.Syntax, 11)], Errors(two + "void Note() {\n}\nShow(Note())"));
        Assert.Equal([(ErrorIds.Syntax, 7)], Errors("void Note() {\n}\nvoid Take(int n) {\n    print(n)\n}\n\nTake(Note())"));
    }

    [Theory]
    [InlineData("int Add(int a, int b) => a + b\n\nprint(Add(1))", 3)]
    [InlineData("int Add(int a, int b) => a + b\n\nprint(Add(1, 2, 3))", 3)]
    [InlineData("int Add(int a, int b) => a + b\n\nprint(Add(1, c: 2))", 3)]
    [InlineData("int Add(int a, int b) => a + b\n\nprint(Add(1, a: 2))", 3)]
    [InlineData("int Add(int a, int b) => a + b\n\nprint(Add(a: 1, 2))", 3)]
    [InlineData("data Item(int ProductId, int Count = 1)\n\nprint(Item(7, ProductId: 8).Count)", 3)]
    [InlineData("print(1, 2)", 1)]
    [InlineData("print()", 1)]
    public void An_argument_no_parameter_takes_is_argument_mismatch_at_the_call(string program, int line)
    {
        // D11, A1
        Assert.Equal([(ErrorIds.ArgumentMismatch, line)], Errors(program));
    }

    [Fact]
    public void Defaults_and_named_arguments_work_as_in_c_sharp_before_7_2()
    {
        // D11, F12
        Clean("void Greet(string name, string word = \"hello\") {\n    print(\"{word} {name}\")\n}\n\nGreet(\"Ann\")\nGreet(\"Ann\", \"bye\")\nGreet(\"Ann\", word: \"bye\")");
        Clean("data Item(int ProductId, int Count = 1)\n\na = Item(7)\nb = Item(Count: 5, ProductId: 7)\nprint(a.Count)\nprint(b.ProductId)");
    }

    [Fact]
    public void A_default_that_is_no_constant_is_default_not_constant_at_the_parameter()
    {
        // F12: a literal, a data value without fields, or literals that T6 folds
        Assert.Equal([(ErrorIds.DefaultNotConstant, 3)], Errors("string Pick() => \"hi\"\n\nvoid Greet(string name, string word = Pick()) {\n    print(\"{word} {name}\")\n}\n\nGreet(\"Ann\")"));
        Clean("data Empty\n\nvoid F(int n = 1 + 2, Empty e = Empty, double d = 1) {\n    print(n)\n    print(e)\n    print(d)\n}\n\nF()");
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("void F(int n = \"a\") {\n    print(n)\n}\n\nF()"));
    }

    [Fact]
    public void A_data_value_of_constant_arguments_is_a_constant_default()
    {
        // F12 (the owner, 2026-11-03): a data value made by its name whose arguments are constants, nested and named ones among them
        Clean("data Rate(int BytesPerSecond, duration Grace)\n\ndata Limits(int MaxLine = 8kb, Rate BodyRate = Rate(240, 5s), Rate Other = Rate(Grace: 1s, BytesPerSecond: 2))\n\nint PerSecond(Rate r = Rate(1, 1s)) => r.BytesPerSecond\n\nprint(Limits().BodyRate.BytesPerSecond)\nprint(PerSecond())");
        Clean("data Rate(int BytesPerSecond, duration Grace)\n\ndata Pair(Rate First, Rate Second)\n\nint Sum(Pair p = Pair(Rate(1, 1s), Rate(2, 2s))) => p.First.BytesPerSecond + p.Second.BytesPerSecond\n\nprint(Sum())");

        // an argument that is no constant, and an instance of a class, are no constant: the positive controls of the walk
        Assert.Equal([(ErrorIds.DefaultNotConstant, 5)], Errors("data Rate(int BytesPerSecond, duration Grace)\n\nint One() => 1\n\nint PerSecond(Rate r = Rate(One(), 1s)) => r.BytesPerSecond\n\nprint(PerSecond())"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 5)], Errors("data Rate(int BytesPerSecond, duration Grace)\n\ndata Pair(Rate First, Rate Second)\n\nint Sum(Pair p = Pair(Rate(1, 1s), Rate(One(), 2s))) => p.First.BytesPerSecond\n\nint One() => 1\n\nprint(Sum())"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 3)], Errors("class Counter(int Count)\n\nint Read(Counter c = Counter(1)) => c.Count\n\nprint(Read())"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 5)], Errors("class Counter(int Count)\n\ndata Holder(Counter C)\n\nint Read(Holder h = Holder(Counter(1))) => h.C.Count\n\nprint(Read())"));

        // the owner's own refusal, a variable among the arguments: a default is read with no variable in sight, so the parameter before it
        // is `unknown-name` (V10) beside the default's own error, which is why a corpus case, which expects one error, cannot show it
        Assert.Equal([(ErrorIds.UnknownName, 3), (ErrorIds.DefaultNotConstant, 3)], Errors("data Rate(int BytesPerSecond, duration Grace)\n\nint PerSecond(int n, Rate r = Rate(n, 1s)) => r.BytesPerSecond\n\nprint(PerSecond(1))"));

        // a generic data type, whose construction is a data value as any other
        Clean("data Box<T>(T Value)\n\nint Get(Box<int> b = Box(1)) => b.Value\n\nprint(Get())");

        // D11: a field's default that is no constant is refused where the field is declared, so a construction that leaves it out
        // is a constant, and the walk reads no field's default
        Assert.Equal([(ErrorIds.DefaultNotConstant, 1)], Errors("data H(List<int> Xs = [1])\n\nint F(H h = H()) => h.Xs.Count\n\nprint(F())"));
    }

    [Theory]
    [InlineData("mut count = 0\n\nint Next() => count + 1\n\ncount = Next()\nprint(count)", ErrorIds.UnknownName, 3)]
    [InlineData("mut count = 0\n\nvoid Reset() {\n    count = 0\n}\n\nReset()\nprint(count)", ErrorIds.Redeclared, 4)]
    [InlineData("mut count = 0\n\nint Next(int count) => count + 1\n\ncount = Next(count)\nprint(count)", ErrorIds.Redeclared, 3)]
    [InlineData("mut count = 0\n\nvoid Bump() {\n    count = count + 1\n}\n\nBump()\nprint(count)", ErrorIds.Redeclared, 4)]
    [InlineData("void Bump() {\n    for count in 0..<2 {\n        print(count)\n    }\n}\n\nmut count = 0\nBump()\nprint(count)", ErrorIds.Redeclared, 2)]
    [InlineData("count = 0\n\nvoid Bump() {\n    f = (int count) => count\n    print(f(1))\n}\n\nBump()\nprint(count)", ErrorIds.Redeclared, 4)]
    public void A_top_level_function_neither_reads_nor_declares_a_top_level_variable(string program, string id, int line)
    {
        // F16: the read is unknown-name, every declaration of the name is redeclared, the one error for `count = count + 1`, whether the variable
        // stands above or below the function; inside the function the parameter of a lambda is such a declaration too (the record's reading)
        Assert.Equal([(id, line)], Errors(program));
    }

    [Fact]
    public void Only_a_variable_at_the_outermost_level_of_the_top_level_code_reserves_its_name()
    {
        // F16 (the owner, 2026-10-21): a loop variable, a variable inside a block of the top-level code and a parameter of a lambda there (the
        // test of lambdas above) reserve no name in a top-level function; such a variable is not visible in the function either, so a read
        // of it there is unknown-name (V10). The name an arm of a top-level match binds, which lives in its arm, reserves none either (the
        // record's reading)
        Clean("string Email(int id) => \"a\"\n\nfor id in 0..2 {\n    print(Email(id))\n}");
        Clean("int Twice(int n) {\n    count = n * 2\n    return count\n}\n\nif true {\n    count = 1\n    print(Twice(count))\n}");
        Clean("data Found(int Id)\ndata NotFound\n\nint Show(int f) => f\n\nFound | NotFound v = Found(1)\nmatch v {\n    Found f => print(Show(f.Id))\n    NotFound => print(0)\n}");
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("int Get() => count\n\nif true {\n    count = 1\n    print(count)\n}\nprint(Get())"));
    }

    [Fact]
    public void A_lambda_at_the_top_level_reads_the_top_level_variables()
    {
        // F15: a lambda captures; F16 is about functions
        Clean("mut n = 1\nfirst = () => n\nn = 2\nprint(first())\nprint(n)");
    }

    [Fact]
    public void A_function_name_where_a_value_stands_and_a_value_on_its_own_as_a_statement_are_syntax()
    {
        // E4 gives one id, `syntax`, to text no rule gives a meaning, and names shapes of the checker's among them; these are the shapes the
        // checker reads under it (the reading in the README): F11 gives a function value through a lambda only, and T10 a type's name a
        // meaning as a conversion only; F5 lists what a statement is; C8 shows a range in `for` only; F2 and F4 give a `void` function's
        // expression body no value, and F11 a `void` lambda's; D8 writes a fieldless data type's value as the bare name, and declares the type
        // as the bare name too, `data Name`, so the declaration `data E()` with an empty field list is no shape of D8 or D1; D6 gives a data
        // type one base; C9 has an arm name a literal, and a `match` used as a value an arm with a value; O5 has an arm of `else` recover,
        // return or throw
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("int Double(int n) => n * 2\n\nf = Double\nprint(f(1))"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("x = 1\nx + 1"));
        Clean("void F() {\n}\n\n((F()))");
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("1..3"));
        Clean("for i in (1..3) {\n    print(i)\n}");
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(int)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("void F(int x) => x\n\nF(1)"));
        Clean("int One() => 1\nvoid F() => (One())\n\nF()");
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("void Run((int) => void h) {\n    h(1)\n}\nRun(x => x)"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("data Empty\n\nprint(Empty())"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("data A(int X)\ndata B(int Y)\ndata C(int Z) : A, B\n\nprint(C(1, 2).Z)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("data E()\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 6)], Errors("data P(int X)\n\np = P(1)\nn = 1\nmatch n {\n    p.X => print(1)\n    else => print(0)\n}")); // the parser reads a path as a pattern, for a value of an enum (D12); C9 names a literal
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("n = 1\nx = match n {\n    else => throw \"no\"\n}\nprint(x)"));
    }

    // ---- mut parameters (M7) --------------------------------------------------------------------------

    [Fact]
    public void A_mut_parameter_takes_a_mut_variable_marked_mut_at_the_call()
    {
        // M7: leaving mut out, writing it for a parameter that is not mut, or passing one variable twice is mut-at-call; an immutable variable is mut-required
        var fill = "void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\n";
        Clean(fill + "mut numbers = List<int>()\nFill(mut numbers)\nprint(numbers.Count)");
        Assert.Equal([(ErrorIds.MutAtCall, 6)], Errors(fill + "mut numbers = List<int>()\nFill(numbers)\nprint(numbers.Count)"));
        Assert.Equal([(ErrorIds.MutRequired, 6)], Errors(fill + "numbers = List<int>()\nFill(mut numbers)\nprint(numbers.Count)"));
        Assert.Equal([(ErrorIds.MutAtCall, 5)], Errors(fill + "Fill(mut List<int>())"));
        Assert.Equal([(ErrorIds.MutAtCall, 6)], Errors("void Fill(List<int> xs) {\n    print(xs.Count)\n}\n\nmut numbers = List<int>()\nFill(mut numbers)"));
        Assert.Equal([(ErrorIds.MutAtCall, 6)], Errors("void Swap(mut List<int> a, mut List<int> b) {\n    a.Add(b.Count)\n}\n\nmut xs = List<int>()\nSwap(mut xs, mut xs)"));
        Clean("data Bag(List<int> Items)\n\n" + fill + "mut b = Bag(List<int>())\nFill(mut b.Items)\nprint(b.Items.Count)");
        var two = "data P(List<int> A, List<int> B)\n\nvoid Two(mut List<int> a, mut List<int> b) {\n    a.Add(b.Count)\n}\n\nmut p = P(List<int>(), List<int>())\n";
        Clean(two + "Two(mut p.A, mut p.B)\nprint(p.A.Count)"); // two fields of one variable are two values
        Assert.Equal([(ErrorIds.MutAtCall, 8)], Errors(two + "Two(mut p.A, mut p.A)\nprint(p.A.Count)"));
        Assert.Equal([(ErrorIds.MutAtCall, 9)], Errors("data P(List<int> A)\n\nvoid Both(mut P q, mut List<int> a) {\n    a.Add(q.A.Count)\n}\n\nmut p = P(List<int>())\n\nBoth(mut p, mut p.A)")); // a path and one it is a prefix of; the parameter is not `p`, which F16 keeps for the top-level variable
        Assert.Equal([(ErrorIds.MutAtCall, 9)], Errors("data Inner(List<int> A)\ndata Outer(Inner In)\n\nvoid Pair(mut Inner i, mut List<int> a) {\n    a.Add(i.A.Count)\n}\n\nmut p = Outer(Inner(List<int>()))\nPair(mut p.In, mut p.In.A)")); // a path beside a longer path into it (`Overlaps`)
        Assert.Equal([(ErrorIds.MutAtCall, 6)], Errors("void FillB(mut List<byte> xs) {\n    xs.Add(1)\n}\n\nmut s = \"abc\"\nFillB(mut s.Bytes)")); // M7: a path of data fields, which `Bytes` is not
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("mut s = \"abc\"\ns.Bytes.Add(1)")); // M5 with M4: the same for a receiver
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("void Bump(mut int n) {\n    n = n + 1\n}\n\nmut short s = 1\nBump(mut s)\nprint(s)")); // M7: the callee writes an `int` back

        // M7 with K7: a `mut` field of the instance named alone in its method is passed as `mut`; one without `mut` is mut-required,
        // and one field twice is mut-at-call. Inside a lambda the same holds, since the lambda holds a reference to the instance
        // (F11 with K2: the owner, 2026-11-02)
        var box = "void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nvoid Two(mut List<int> a, mut List<int> b) {\n    a.Add(b.Count)\n}\n\n";
        Clean(box + "class Box(mut List<int> Items) {\n    pub void Grow() {\n        Fill(mut Items)\n    }\n}\n\nBox([]).Grow()");
        var (fixedField, _) = Check(box + "class Box(List<int> Items) {\n    pub void Grow() {\n        Fill(mut Items)\n    }\n}\n\nBox([]).Grow()");
        Assert.Equal(["11: `Items` is a field without `mut` and cannot be passed as `mut` (M7, K1)"], fixedField.Sorted.Select(d => $"{d.Line}: {d.Message}"));
        var (twice, _) = Check(box + "class Box(mut List<int> Items) {\n    pub void Grow() {\n        Two(mut Items, mut Items)\n    }\n}\n\nBox([]).Grow()");
        Assert.Equal([(ErrorIds.MutAtCall, "11: `Items` is passed as `mut` twice (M7)")], twice.Sorted.Select(d => (d.Id, $"{d.Line}: {d.Message}")));
        Clean(box + "class Box(mut List<int> Items) {\n    pub void Grow() {\n        f = () => Fill(mut Items)\n        f()\n    }\n}\n\nBox([]).Grow()"); // F11: a lambda's `this`
        var (fixedInLambda, _) = Check(box + "class Box(List<int> Items) {\n    pub void Grow() {\n        f = () => Fill(mut Items)\n        f()\n    }\n}\n\nBox([]).Grow()");
        Assert.Equal([(ErrorIds.MutRequired, "11: `Items` is a field without `mut` and cannot be passed as `mut` (M7, K1)")], fixedInLambda.Sorted.Select(d => (d.Id, $"{d.Line}: {d.Message}")));

        // M7 with R3: a `weak` field named alone given to a `mut weak T?` parameter is type-mismatch, as a path that ends at one is
        // (`values/mut-path-weak-field.kz`), since a read of the field is the strong `T?`; given to a strong `mut T?` the emitter says
        // `not supported` (the row of `ListTests` that holds "a `weak` field named alone passed as `mut`")
        var pet = "class Owner(string Name)\n\nvoid Drop(mut weak Owner? x) {\n    x = null\n}\n\nclass Pet(mut weak Owner? Keeper) {\n    pub void Swap() {\n        Drop(mut Keeper)\n    }\n}\n\no = Owner(\"a\")\np = Pet(o)\np.Swap()";
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(pet));
        Clean(pet.Replace("void Drop(mut weak Owner? x)", "void Drop(mut Owner? x)", StringComparison.Ordinal)); // the positive control: the checker lets the strong form through
    }

    [Fact]
    public void A_read_the_expression_still_holds_while_a_call_or_an_arm_changes_it_is_changed_while_held()
    {
        // M7 (the owner, 2026-10-24 and 2026-10-25), beside the corpus's cases: a call deeper inside, an arm, paths, one error for
        // each change (E1), what an arm's statement changes, a `mut` method's receiver, and the copied types
        var grow = "int Grow(mut List<int> xs) {\n    xs.Add(5)\n    return xs.Count\n}\n\nint Sum(List<int> xs, int n) => xs.Count + n\n\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(grow + "mut numbers = List<int>()\nprint(Sum(numbers, 1 + Grow(mut numbers)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(grow + "mut numbers = List<int>()\nk = 1\nprint(Sum(numbers, match k {\n    1 => Grow(mut numbers)\n    else => 0\n}))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(grow + "mut numbers = List<int>()\nk = 1\nmatch k {\n    1 => print(Sum(numbers, Grow(mut numbers)))\n    else => print(0)\n}")); // an arm's statement, read once
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(grow + "int Three(List<int> a, List<int> b, int n) => n\n\nmut numbers = List<int>()\nprint(Three(numbers, numbers, Grow(mut numbers)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11), (ErrorIds.ChangedWhileHeld, 11)], Errors(grow + "int Both(List<int> a, int m, int n) => m + n\n\nmut numbers = List<int>()\nprint(Both(numbers, Grow(mut numbers), Grow(mut numbers)))"));
        Clean(grow + "mut numbers = List<int>()\nprint(Sum(numbers, 0) + Grow(mut numbers))"); // the call around the read has ended

        var cart = "data Cart(List<int> Items, List<int> Seen)\n\nint Clear(mut Cart c) {\n    c = Cart(List<int>(), List<int>())\n    return 0\n}\n\nint Drop(mut List<int> xs) {\n    xs = List<int>()\n    return 0\n}\n\nint Count(List<int> xs, int n) => xs.Count + n\n\nint Size(Cart c, int n) => c.Items.Count + n\n\nmut cart = Cart(List<int>(), List<int>())\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 18)], Errors(cart + "print(Count(cart.Items, Clear(mut cart)))")); // a path into the variable
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 18)], Errors(cart + "print(Size(cart, Drop(mut cart.Items)))")); // the value that holds the path
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 18)], Errors(cart + "print(Count(cart.Items, Drop(mut cart.Items)))"));
        Clean(cart + "print(Count(cart.Seen, Drop(mut cart.Items)))"); // two fields of one variable are two values

        var name = "string Name(mut string t) {\n    t = \"b\"\n    return \"c\"\n}\n\nmut s = \"a\"\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors(name + "print(s == Name(mut s))")); // a `string` is not copied
        // a hole of a string holds it until the interpolation is made, as Rust's `format!` borrows its arguments (the owner,
        // 2026-10-29, "Refuse, as Rust"); a hole closes on its line, so what changes a place inside one is a `mut` argument
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors(name + "print(\"{s}{Name(mut s)}\")"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors(name + "print(\"{s}, {Name(mut s)}\")")); // text between them
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors(name + "print(\"{s}{\"{Name(mut s)}!\"}\")")); // a hole inside a hole
        Clean(name + "print(\"{Name(mut s)}{s}\")"); // the read after the change
        var card = "data Card(string Title, int Size)\n\nint Retitle(mut Card c) {\n    c = Card(\"b\", 1)\n    return 1\n}\n\nmut card = Card(\"a\", 2)\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(card + "print(\"{card.Title}{Retitle(mut card)}\")")); // a path into the variable
        Clean(card + "n = 1\nprint(\"{card.Size}{Retitle(mut card)}{n}\")"); // a hole of another type is made text where it stands
        var lone = "string Name(mut string t) {\n    t = \"b\"\n    return \"c\"\n}\n\nstring First(string a, string b) => a\n\nstring Three(string a, string b, string c) => a\n\nmut s = \"a\"\n";
        Clean(lone + "print(First(\"{s}\", Name(mut s)))"); // one hole of a string is a new value (the owner, 2026-10-29, "New value, as format!")
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(lone + "print(Three(\"{s}\", s, Name(mut s)))")); // beside the read of the variable itself
        Clean(grow + "mut numbers = List<int>()\nprint(\"{numbers}{Grow(mut numbers)}\")"); // the text of a list is made where it stands
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 12)], Errors("data End\ndata Node(int V, Node | End Next)\n\nint Cut(mut Node node) {\n    node = Node(0, End)\n    return 1\n}\n\nint Value(Node node, int n) => node.V + n\n\nmut first = Node(1, End)\nprint(Value(first, Cut(mut first)))")); // a data type that holds itself is not copied, as a Rust `Box`
        Clean("data Inner(int A)\ndata Outer(Inner X, Inner Y)\n\nint Cut(mut Outer o) {\n    o = Outer(Inner(0), Inner(0))\n    return 1\n}\n\nint Value(Outer o, int n) => o.Y.A + n\n\nmut first = Outer(Inner(1), Inner(2))\nprint(Value(first, Cut(mut first)))"); // a type met twice is no type that holds itself
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 13)], Errors("data Person(int Id)\ndata Member(List<int> Items) : Person\n\nint Reset(mut Person q) {\n    q = Person(2)\n    return 0\n}\n\nint Size(Person q, int n) => q.Id + n\n\nmut Person p = Member(1, List<int>())\nprint(p.Id)\nprint(Size(p, Reset(mut p)))")); // a type derived from it holds a list
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors("T Same<T>(mut T a) => a\n\nT Pick<T>(T a, T b) => a\n\nvoid Run<T>(mut T v) {\n    v = Pick(v, Same(mut v))\n}")); // a type parameter is not copied
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("string Reset(mut Command c) {\n    c = Command.New(\"b\")\n    return \"x\"\n}\n\nmut cmd = Command.New(\"a\")\ncmd = cmd.Arg(Reset(mut cmd))\n")); // a `Command` is not copied, so the chain appended in place (S17) reads the variable before its arguments
        Clean("int Later(mut duration d) {\n    d = d + 1ms\n    return 1\n}\n\nint Keep(duration d, int n) => n\n\nmut duration t = 1ms\nprint(Keep(t, Later(mut t)))"); // a time is copied
        Clean("int Swap(mut (int) => int g) {\n    g = x => x\n    return 1\n}\n\nint Keep((int) => int g, int n) => n\n\nmut (int) => int f = x => x + 1\nprint(Keep(f, Swap(mut f)))"); // a function value is copied (the owner, 2026-10-25, "Copied")
        Clean("data Rule((int) => int Step, int Limit)\n\nint Swap(mut Rule r) {\n    r = Rule(x => x, 0)\n    return 1\n}\n\nint Keep(Rule r, int n) => n\n\nmut rule = Rule(x => x + 1, 5)\nprint(Keep(rule, Swap(mut rule)))"); // and so is a data value of one and a copied type (the owner, 2026-10-25, "Copied too")
        Clean("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nint Swap(mut extern \"C\" (long) => long g) {\n    g = Twice\n    return 1\n}\n\nint Keep(extern \"C\" (long) => long g, int n) => n\n\nmut extern \"C\" (long) => long f = Twice\nprint(Keep(f, Swap(mut f)))", "native"); // the type of a C function is copied

        // the text names what is read and what changes it, and how to keep the value, as R11's messages name the change (the rest of
        // the text stays free to improve, E2)
        void Names(string program, string read, string change)
        {
            var error = Assert.Single(Check(program).Diagnostics.Items);
            Assert.Equal(ErrorIds.ChangedWhileHeld, error.Id);
            Assert.StartsWith(read + " is still in use while " + change + ",", error.Message, StringComparison.Ordinal);
            Assert.Contains("copy it into a variable of its own on a line before", error.Message, StringComparison.Ordinal);
        }

        Names(grow + "mut numbers = List<int>()\nprint(Sum(numbers, Grow(mut numbers)))", "`numbers`", "the call that takes `mut numbers` runs");
        Names(cart + "print(Count(cart.Items, Clear(mut cart)))", "`cart.Items`", "the call that takes `mut cart` runs");
        Names("int Clear(mut List<List<int>> all) {\n    all = List<List<int>>()\n    return 0\n}\n\nint Sum(List<int> row, int n) => row.Count + n\n\nmut rows = List<List<int>>()\nprint(Sum(rows[0], Clear(mut rows)))", "an item of `rows`", "the call that takes `mut rows` runs");
        Names(grow + "int Apply(() => int f, int n) => f() + n\n\nmut numbers = List<int>()\nprint(Apply(() => numbers.Count, Grow(mut numbers)))", "a lambda that reads `numbers`", "the call that takes `mut numbers` runs");

        // an assignment and a `mut` method in a statement of an `else` arm's block change what the expression holds, at their line
        var find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\n";
        var arm = find + "int Sum(List<int> xs, int n) => xs.Count + n\n\nmut numbers = List<int>()\nprint(Sum(numbers, Find(2) else {\n    NotFound => {\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 15)], Errors(arm + "        numbers = List<int>()\n        5\n    }\n}))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 15)], Errors(arm + "        numbers.Add(1)\n        5\n    }\n}))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 12)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\ndata Cart(List<int> Items)\n\nint Count(List<int> xs, int n) => xs.Count + n\n\nmut cart = Cart(List<int>())\nprint(Count(cart.Items, Find(2) else {\n    NotFound => {\n        cart.Items.Add(1)\n        5\n    }\n}))")); // a `mut` method on a path
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 17)], Errors(arm + "        k = 1\n        if k == 1 {\n            numbers = List<int>()\n        }\n        5\n    }\n}))"));
        // S16: and so does one in an arm of the `else` after a loop over a file's lines, in such a block, and a statement there that
        // changes nothing passes
        var lines = arm + "        f = File.Open(\"lines.txt\") else {\n            IoError => throw\n        }\n\n        for line in f.Lines() {\n            print(line)\n        } else {\n            IoError => CHANGE\n            InvalidUtf8 => print(0)\n        }\n\n        5\n    }\n}))";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 22)], Errors(lines.Replace("CHANGE", "numbers = List<int>()", StringComparison.Ordinal)));
        Clean(lines.Replace("CHANGE", "print(1)", StringComparison.Ordinal));
        Clean(arm + "        mut others = List<int>()\n        others.Add(1)\n        others.Count\n    }\n}))"); // a variable of the arm's own
        Clean(find + "mut numbers = List<int>()\nprint(Find(2) else {\n    NotFound => {\n        numbers = List<int>()\n        5\n    }\n})\nprint(numbers.Count)"); // an arm's change that nothing holds
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 12)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\ndata Cart(List<int> Items)\n\nint Count(List<int> xs, int n) => xs.Count + n\n\nmut cart = Cart(List<int>())\nprint(Count(cart.Items, Find(2) else {\n    NotFound => {\n        cart.Items = List<int>()\n        5\n    }\n}))")); // a path assignment
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 22)], Errors(grow + "int Foo(List<int> xs, int n) => n\n\n" + find + "mut numbers = List<int>()\nprint(Sum(numbers, Find(2) else {\n    NotFound => {\n        print(Foo(numbers, Grow(mut numbers)))\n        5\n    }\n}))")); // one change, two holders: one error

        // a read through `?.` takes a count of its own, as a call's result does, so the walk meets no held read of it (N5); a read of a
        // field of a variable known not null is the field (N3); a value of a type with a generic base is not read (T19)
        const string Cart = "data Cart(List<int> Items)\n\nint Count(List<int>? xs, int n) => n\n\nint Clear(mut Cart? c) {\n    c = null\n    return 0\n}\n\nmut Cart? cart = Cart(List<int>())\n";
        Clean(Cart + "print(Count(cart?.Items, Clear(mut cart)))");
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(Cart + "print(Count(cart.Items, Clear(mut cart)))"));
        Assert.Equal(["2: a generic data type as a base (T19)"], NotSupported("data Base<T>(T X)\ndata Derived(List<int> Items) : Base<int>\n\nint Reset(mut Base<int> b) {\n    b = Base(2)\n    return 0\n}\n\nint Size(Base<int> b, int n) => n\n\nmut Base<int> p = Base(1)\nprint(Size(p, Reset(mut p)))"));

        // `Add` changes its receiver after its argument ran, so a read of it there is held by nothing that the change meets (the
        // owner, 2026-10-25, "Allow, as Rust's clone"), but by a lambda the argument's value can keep (below); the receiver is
        // held while a call in its argument changes it
        Clean("mut rows = List<List<int>>()\nrows.Add(List<int>())\nrows.Add(rows[0])\nprint(rows.Count)");
        Clean("mut xs = List<int>()\nxs.Add(1)\nxs.Add(xs[0])\nxs.Add(xs.Count)\nprint(xs)");
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors("List<int> Take(mut List<List<int>> all) {\n    all = List<List<int>>()\n    return List<int>()\n}\n\nmut rows = List<List<int>>()\nrows.Add(List<int>())\nrows.Add(Take(mut rows))\nprint(rows.Count)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors("data Store(List<int> Names)\n\nint Reset(mut Store t) {\n    t = Store(List<int>())\n    return 0\n}\n\nmut s = Store(List<int>())\ns.Names.Add(Reset(mut s))\nprint(s)")); // a receiver that is a path of fields

        // a lambda in that argument that reads the receiver holds it while `Add` changes it, as its value or an arm's (the owner,
        // 2026-10-25, "Refuse, as Rust's borrow"); a copy on a line before passes
        var fs = "mut fs = List<() => int>()\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 2)], Errors(fs + "fs.Add(() => fs.Count)\nprint(fs.Count)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 2)], Errors(fs + "fs.Add((() => fs.Count))\nprint(fs.Count)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 3)], Errors(fs + "k = 1\nfs.Add(match k {\n    1 => () => fs.Count\n    else => () => 0\n})\nprint(fs.Count)"));
        Clean(fs + "n = fs.Count\nfs.Add(() => n)\nprint(fs.Count)");

        // and one that a value made around it can keep, a value of a type that can hold a function value: a call's result, a field
        // of one, a `with`; one given to a call whose result is an `int` holds nothing past it (the owner, 2026-10-25, "Refuse if
        // it can keep it")
        var wrap = "data Rule(() => int Step, int Limit)\n\n() => int Wrap(() => int g) => g\n\nint Count(() => int g) => g()\n\n" + fs;
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors(wrap + "fs.Add(Wrap(() => fs.Count))\nprint(fs.Count)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors(wrap + "fs.Add(Rule(() => fs.Count, 1).Step)\nprint(fs.Count)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(wrap + "r = Rule(() => 0, 1)\nfs.Add((r with { Step = () => fs.Count }).Step)\nprint(fs.Count)"));
        // a class holds one where a field of it can (M7, R9; section 4 assumes it): an instance made in the argument, or given by a
        // call, whose field keeps the lambda; one of a class whose fields hold none keeps nothing
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 4)], Errors("class Step(() => int Run)\n\n" + fs + "fs.Add(Step(() => fs.Count).Run)\nprint(fs.Count)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors("class Step(() => int Run)\n\nStep Keep(() => int g) => Step(g)\n\nmut ss = List<Step>()\nss.Add(Keep(() => ss.Count))\nprint(ss.Count)"));
        Clean("class Num(int V)\n\nNum Make(() => int g) => Num(g())\n\nmut ns = List<Num>()\nns.Add(Make(() => ns.Count))\nprint(ns.Count)");
        // and a value of a base class what an instance of a class derived from it holds, which K6 lets stand where its base does: the
        // base has no field, the derived class's keeps the lambda; a derived class whose fields hold none keeps nothing
        const string shape = "class Shape {\n    pub virtual int Area() => 0\n}\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(shape + "class Timed(() => int Run) : Shape()\n\nShape Keep(() => int g) => Timed(g)\n\nmut ss = List<Shape>()\nss.Add(Keep(() => ss.Count))\nprint(ss.Count)"));
        Clean(shape + "class Square(int Side) : Shape()\n\nShape Make(() => int g) => Square(g())\n\nmut ss = List<Shape>()\nss.Add(Make(() => ss.Count))\nprint(ss.Count)");
        Clean(wrap + "fs.Add(Wrap(() => 0))\nmut xs = List<int>()\nxs.Add(Count(() => xs.Count))\nprint(fs.Count + xs.Count)");

        // a value inside the argument that can hold no function value ends what the argument keeps (the owner, 2026-10-28, "Pass,
        // as Rust"); a generic type holds one where a type argument can, at any depth, and one that holds itself with other
        // arguments ends the walk
        Clean(wrap + "mut xs = List<int>()\nxs.Add(Count(Wrap(() => xs.Count)))\nprint(fs.Count + xs.Count)");
        var box = "data Box<T>(T V)\n\nint Count(() => int g) => g()\n\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors(box + "mut bs = List<Box<Box<() => int>>>()\nbs.Add(Box<Box<() => int>>(Box<() => int>(() => bs.Count)))\nprint(bs.Count)"));
        Clean(box + "mut cs = List<Box<Box<int>>>()\ncs.Add(Box<Box<int>>(Box<int>(Count(() => cs.Count))))\nprint(cs.Count)");
        var chain = "data P<T>(T V, List<P<List<T>>> Next)\n\nint Count(() => int g) => g()\n\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors(chain + "mut qs = List<P<() => int>>()\nqs.Add(P<() => int>(() => qs.Count, List<P<List<() => int>>>()))\nprint(qs.Count)"));
        Clean(chain + "mut ps = List<P<int>>()\nps.Add(P<int>(Count(() => ps.Count), List<P<List<int>>>()))\nprint(ps.Count)");

        // a data type holds what its type arguments hold, whether a field stores them or not (the owner, 2026-10-28, "Counts, as
        // Rust"): an argument no field uses, one that only the type itself uses, and a field whose type, met again, has such an
        // argument; a type whose arguments and fields hold none passes
        static string Kept(string data, string type) => $"{data}\n\nList<{type}> Keep(() => int g) => List<{type}>()\n\nmut qs = List<List<{type}>>()\nqs.Add(Keep(() => qs.Count))\nprint(qs.Count)";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors(Kept("data Q<T>(int X)", "Q<() => int>")));
        Clean(Kept("data Q<T>(int X)", "Q<int>"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors(Kept("data Q<T>(int X, List<Q<T>> N)", "Q<() => int>")));
        Clean(Kept("data Q<T>(int X, List<Q<T>> N)", "Q<int>"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors(Kept("data Q<T>(int X, List<Q<() => int>> N)", "Q<int>")));
        Clean(Kept("data Q<T>(int X, List<Q<int>> N)", "Q<int>"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 6)], Errors(Kept("data R<T>(T X, List<R<() => int>> N)", "R<int>")));
        Clean(Kept("data R<T>(T X, List<R<int>> N)", "R<int>"));
        Clean(fs + "mut others = List<int>()\nfs.Add(() => others.Count)\nprint(fs.Count)");
        Names(fs + "fs.Add(() => fs.Count)\nprint(fs.Count)", "a lambda that reads `fs`", "`Add` changes `fs`");
        Names(arm + "        numbers.Add(1)\n        5\n    }\n}))", "`numbers`", "`Add` changes `numbers`");
        Names(arm + "        numbers = List<int>()\n        5\n    }\n}))", "`numbers`", "an assignment changes `numbers`");
    }

    // ---- control flow (chapter 10) --------------------------------------------------------------------

    [Fact]
    public void A_condition_is_a_bool()
    {
        // C3, C5
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("x = 1\nif x {\n    print(\"yes\")\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("x = 1\nwhile x {\n    print(\"yes\")\n}"));
        Clean("x = 7\nif (x > 5) {\n    print(\"big\")\n}");
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Note() {\n}\nif Note() {\n    print(1)\n}")); // O10: a void call where a value stands, as everywhere but the body of a lambda with a result, which F11 makes type-mismatch
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Note() {\n}\nfor x in Note() {\n    print(1)\n}"));
    }

    [Fact]
    public void Break_and_continue_need_a_loop_around_them_and_a_lambda_has_none()
    {
        // C7: inside a match arm they mean the loop around the match
        Assert.Equal([(ErrorIds.BreakOutsideLoop, 2)], Errors("print(1)\nbreak"));
        Assert.Equal([(ErrorIds.BreakOutsideLoop, 2)], Errors("for i in 1..3 {\n    f = () => { continue }\n    f()\n}"));
        Clean("for i in 1..5 {\n    match i {\n        3 => break\n        else => print(i)\n    }\n}");
        Clean("mut xs = List<int>()\nxs.Add(1)\nfor x in xs {\n    if x == 2 {\n        continue\n    }\n    if x == 4 {\n        break\n    }\n    print(x)\n}");
    }

    [Fact]
    public void A_break_with_a_value_leaves_a_loop_alone_and_the_values_of_its_breaks_have_one_type()
    {
        // C11: the values fit the type written or expected, or have one type where none is
        Clean("mut n = 0\nx = loop {\n    n = n + 1\n    if n == 3 {\n        break n\n    }\n}\nprint(x)");
        Clean("long x = loop {\n    break 1\n}\nprint(x)");
        Clean("string? s = loop {\n    break null\n}\nprint(s ?? \"none\")");
        Clean("print(loop {\n    break 4\n})");
        Clean("loop {\n    break 4\n}"); // a statement drops the value
        Clean("loop = 2\nprint(loop)"); // a name where no `{` follows

        // a name before the block of an `if` and of a `while`, as `attempt` is (U28; assumed, the build's reading), so that no loop is read
        // there; a `{` on the line after it follows `loop` inside brackets alone, where the line break ends no statement, while a statement ends
        // at the line break after `loop`, a name there, and its `{` stands where no statement starts
        Clean("loop = true\nif loop {\n    print(\"if\")\n}\nwhile loop {\n    print(\"while\")\n    break\n}");
        Clean("print(loop\n{\n    break 4\n})");
        var parsed = new DiagnosticBag();
        Parser.Parse(SourceText.FromString("test.kz", "loop = 2\nx = loop\n{\n    print(\"block\")\n}\nprint(x)"), parsed);
        Assert.Equal([(ErrorIds.Syntax, 3)], parsed.Sorted.Select(d => (d.Id, d.Line)).ToList());
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors("mut n = 0\nx = loop {\n    n = n + 1\n    if n == 2 {\n        break \"two\"\n    }\n    break n\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("int x = loop {\n    break \"a\"\n}\nprint(x)"));

        // with no type written or expected, each `break null` is N6's `type-mismatch` and the breaks' types are then not joined, in either
        // order; otherwise the first `break` of a type the ones before it do not join is the one error
        const string breaks = "mut i = 0\nx = loop {\n    i = i + 1\n    if i == 1 {\n        break @1\n    }\n    if i == 2 {\n        break @2\n    }\n    break @3\n}\nprint(x)\n";
        string Breaks(string first, string second, string third) =>
            breaks.Replace("@1", first, StringComparison.Ordinal).Replace("@2", second, StringComparison.Ordinal).Replace("@3", third, StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(Breaks("1", "2.5", "null")));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(Breaks("null", "1", "2.5")));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(Breaks("1", "2.5", "\"three\"")));
        Assert.Equal([(ErrorIds.TypeMismatch, 5), (ErrorIds.TypeMismatch, 7)], Errors("mut i = 0\nx = loop {\n    i = i + 1\n    if i == 1 {\n        break null\n    }\n    break null\n}\nprint(x)\n"));

        // `break-value`: a value out of a `while` or a `for`, the innermost loop among them, and a `break` with none beside breaks with one
        Assert.Equal([(ErrorIds.BreakValue, 3)], Errors("mut i = 0\nwhile i < 3 {\n    break i\n}"));
        Assert.Equal([(ErrorIds.BreakValue, 2)], Errors("for i in 1..3 {\n    break i\n}"));
        Assert.Equal([(ErrorIds.BreakValue, 3)], Errors("x = loop {\n    while true {\n        break 1\n    }\n    break 2\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.BreakValue, 5)], Errors("mut n = 0\nx = loop {\n    n = n + 1\n    if n == 2 {\n        break\n    }\n    break n\n}\nprint(x)"));

        // a lambda has no loop around it (C7); a value of no type, and a `loop` that gives none where a value stands (O10, E4)
        Assert.Equal([(ErrorIds.BreakOutsideLoop, 2)], Errors("x = loop {\n    f = () => { break 1 }\n    f()\n    break 2\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("void Note() {\n}\nx = loop {\n    break Note()\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("x = loop {\n    break\n}\nprint(x)"));

        // C11: a `loop` used as a statement drops its value, so that a `break` of a call with no value runs the call and gives none, beside
        // a `break` of a value (J14: `retry`'s template; record section 9, the owner, issue 39, comment 7358749269, Q3, "State the build's")
        Clean("void Note() {\n}\nloop {\n    break Note()\n}");
        Clean("void Note() {\n}\nmut n = 0\nloop {\n    n = n + 1\n    if n == 2 {\n        break Note()\n    }\n    break n\n}");

        // a `Crashed` that such a `break` of an `attempt` with no `else` leaves stays a case no arm lists, `unlisted-case` at the `break`,
        // in a `void` function, one that lists other cases and not that `Crashed` among them (O3, O1; Q3 of that comment), and in a function
        // of any other success type whose return type does not list it (O3, O1; assumed: the build's reading beyond the top level and the
        // `void` function that Q3 named), while a function whose return type lists it passes it on (O2), a `void | Crashed<...>` one among
        // them, which narrows Q3's `void` function (assumed: the build's reading), and a `Crashed` listed with other type arguments,
        // narrower or wider, is no case that is its type, widens into it or derives from it (O3; assumed: Q13 of the product pass, issue
        // 39, comment 7394845821)
        const string boom = "data Bad(string Why)\n\nvoid Boom() {\n    throw Bad(\"boom\")\n}\n\n";
        Assert.Equal([(ErrorIds.UnlistedCase, 9)], ErrorsSeeingStd(boom + "int Count() {\n    loop {\n        break attempt { Boom() }\n    }\n\n    return 1\n}\n\nprint(Count())\n"));
        Assert.Empty(ErrorsSeeingStd(boom + "int | Crashed<Bad | RuntimeError> Count() {\n    loop {\n        break attempt { Boom() }\n    }\n\n    return 1\n}\n\nr = Count() else {\n    Crashed<Bad | RuntimeError> c => 0\n}\nprint(r)\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 9)], ErrorsSeeingStd(boom + "void Run() {\n    loop {\n        break attempt { Boom() }\n    }\n}\n\nRun()\n"));
        Assert.Empty(ErrorsSeeingStd(boom + "void | Crashed<Bad | RuntimeError> Run() {\n    loop {\n        break attempt { Boom() }\n    }\n}\n\nRun() else {\n    Crashed<Bad | RuntimeError> c => print(0)\n}\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], ErrorsSeeingStd(boom + "data NotFound\n\nvoid | NotFound Run() {\n    loop {\n        break attempt { Boom() }\n    }\n}\n\nRun() else {\n    NotFound => print(0)\n}\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 9)], ErrorsSeeingStd(boom + "void | Crashed<Bad> Run() {\n    loop {\n        break attempt { Boom() }\n    }\n}\n\nRun() else {\n    Crashed<Bad> c => print(0)\n}\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], ErrorsSeeingStd(boom + "data Other\n\nvoid | Crashed<Bad | RuntimeError | Other> Run() {\n    loop {\n        break attempt { Boom() }\n    }\n}\n\nRun() else {\n    Crashed<Bad | RuntimeError | Other> c => print(0)\n}\n"));
    }

    [Fact]
    public void A_label_names_the_loop_a_break_or_a_continue_leaves_or_goes_on_with()
    {
        // C12 (the owner, 2026-12-03, issue 720, Q3, "C# 15 spelling"): `continue outer` and `break outer` through a loop inside, on a
        // `for`, a `while` and a `loop` used as a statement, and `break outer v` out of a `loop` that gives a value
        Clean("outer: for i in 1..3 {\n    for j in 1..3 {\n        if j == 2 {\n            continue outer\n        }\n        if i == 3 {\n            break outer\n        }\n        print(i + j)\n    }\n}");
        Clean("mut i = 0\nrows: while i < 3 {\n    i = i + 1\n    loop {\n        continue rows\n    }\n}");
        Clean("mut i = 0\nouter: loop {\n    i = i + 1\n    for j in 1..2 {\n        if i == 2 {\n            break outer\n        }\n    }\n}");
        Clean("mut n = 0\nx = outer: loop {\n    while true {\n        n = n + 1\n        if n > 3 {\n            break outer n\n        }\n    }\n}\nprint(x)");

        // a value to a `while` or a `for` is `break-value`, as one without a label (C11)
        Assert.Equal([(ErrorIds.BreakValue, 3)], Errors("outer: for i in 1..3 {\n    loop {\n        break outer i\n    }\n}"));

        // a `break outer` with no value counts among the breaks of the `loop` it names, once, from a loop inside whose body is read more than
        // once (N3), and with the others giving values it is `break-value` (C11; assumed: the build's reading, the product pass of issue 39,
        // comment 7394845821, Q8)
        Assert.Equal([(ErrorIds.BreakValue, 6)], Errors("mut n = 0\nx = outer: loop {\n    for i in 1..5 {\n        n = n + i\n        if n == 3 {\n            break outer\n        }\n        if n > 5 {\n            break outer n\n        }\n    }\n}\nprint(x)"));

        // `unknown-label`: no loop around the jump carries the label, and a loop around a lambda is none of the lambda's (C7); a jump with
        // no loop of the function or the lambda around it is `break-outside-loop`, its label or none, and `unknown-label` needs such a loop
        // (C12, assumed: the build's order, the product pass of issue 39, comment 7394845821, Q10)
        Assert.Equal([(ErrorIds.UnknownLabel, 3)], Errors("for i in 1..3 {\n    if i == 2 {\n        continue cols\n    }\n}"));
        Assert.Equal([(ErrorIds.UnknownLabel, 4)], Errors("outer: for i in 1..3 {\n    f = () => {\n        for j in 1..2 {\n            continue outer\n        }\n    }\n    f()\n}"));
        Assert.Equal([(ErrorIds.BreakOutsideLoop, 2)], Errors("outer: for i in 1..3 {\n    f = () => { continue outer }\n    f()\n}"));
        Assert.Equal([(ErrorIds.BreakOutsideLoop, 1)], Errors("continue cols"));

        // `duplicate-label` in the function or the lambda being read alone (assumed: Q6 of the product pass); `label-not-loop` is the
        // parser's (ParserTests)
        Assert.Equal([(ErrorIds.DuplicateLabel, 2)], Errors("outer: for i in 1..2 {\n    outer: while true {\n        break outer\n    }\n}"));
        Clean("outer: for i in 1..2 {\n    f = () => {\n        outer: for j in 1..2 {\n            print(j)\n        }\n    }\n    f()\n}");
        Clean("outer: for i in 1..2 {\n    print(i)\n}\nouter: for j in 1..2 {\n    print(j)\n}");

        // after `break` a name that no loop around it carries, in the function or the lambda being read, starts the value (C12, assumed:
        // the build's reading), the lambda's own variable `outer` under a loop outside it that carries the label `outer` among them (C7)
        Clean("n = 4\nx = loop {\n    break n\n}\nprint(x)");
        Clean("outer: for i in 1..2 {\n    f = () => {\n        outer = i * 10\n        x = loop {\n            break outer\n        }\n        print(x)\n    }\n    f()\n}");

        // Z1: a jump with a label that leaves a statement of a `parallel` block is `not supported`, as one without a label is, while one
        // whose loop stands inside the statement is the loop's (assumed: Q7 of the product pass)
        NotSupportedAt(5, "Z1", "outer: for i in [1, 2] {\n    parallel {\n        for j in [1, 2] {\n            if i > 1 {\n                continue outer\n            }\n        }\n        m = i\n    }\n    print(m)\n}\n");
        Assert.Empty(Errors("parallel {\n    rows: for i in [1, 2] {\n        for j in [1, 2] {\n            if i > 1 {\n                break rows\n            }\n        }\n        print(i)\n    }\n    m = 1\n}\nprint(m)\n"));
    }

    [Fact]
    public void A_move_of_the_value_of_a_loop_ends_what_its_breaks_gave()
    {
        // U12, C11: a `loop` joins the regions of its breaks' values, as a `match` joins its arms', so that a `move` of its value ends the
        // variable a `break` gave, at the read after the `move`
        Assert.Equal([(ErrorIds.UsedAfterMove, 65)], Errors(MoveShop + "kept = Cart(5)\ngot = loop {\n    break kept\n}\nshop.Add(move got)\nprint(kept.Items)\n"));
        Clean(MoveShop + "kept = Cart(5)\ngot = loop {\n    break kept\n}\nshop.Add(move got)\n");
    }

    [Fact]
    public void A_change_in_a_loop_used_as_a_value_meets_what_the_expression_around_it_holds()
    {
        // M7, C11: the statements of a `loop` used as a value and the value of its `break` run while the expression around it holds what
        // it read, so a call among them that takes `mut numbers` is `changed-while-held`, at that call, as in a keyword's use (J11); the
        // same `loop` that reads `numbers` reports nothing
        const string grow = "int Grow(mut List<int> xs) {\n    xs.Add(5)\n    return xs.Count\n}\n\nint Sum(List<int> xs, int n) => xs.Count + n\n\nmut numbers = List<int>()\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors(grow + "print(Sum(numbers, loop {\n    Grow(mut numbers)\n    break 0\n}))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors(grow + "print(Sum(numbers, loop {\n    break Grow(mut numbers)\n}))"));
        Assert.Empty(Errors(grow + "print(Sum(numbers, loop {\n    print(numbers.Count)\n    break numbers.Count\n}))"));
    }

    [Fact]
    public void A_copy_of_a_function_that_reads_its_type_reads_the_value_of_a_loop_through_its_breaks()
    {
        // T19, C11: in a copy for `Square`, a `loop` whose `break` gives a parameter of `T` gives a value read through `T`'s limits, as
        // an arm's value is, so that it reaches `Area` and not `Perimeter`, which `Square` alone declares, at the line of the copy's text
        const string square = "interface Shape {\n    int Area()\n}\n\nclass Square(int Side) : Shape {\n    pub int Area() => Side * Side\n    pub int Perimeter() => 4 * Side\n}\n\nint Measure<T: Shape>(T item) {\n    print(T.Kind)\n    x = loop {\n        break item\n    }\n";
        Assert.Equal([(ErrorIds.UnknownName, 15)], Errors(square + "    return x.Perimeter()\n}\n\nprint(Measure(Square(3)))"));
        Clean(square + "    return x.Area()\n}\n\nprint(Measure(Square(3)))");
    }

    [Theory]
    [InlineData("for i in 3..2 {\n    print(i)\n}", ErrorIds.ReversedRange, 1)]
    [InlineData("for i in 3..<2 {\n    print(i)\n}", ErrorIds.ReversedRange, 1)]
    [InlineData("for i in 0..<1.5 {\n    print(i)\n}", ErrorIds.TypeMismatch, 1)]
    [InlineData("for i in 0..2.0 {\n    print(i)\n}", ErrorIds.TypeMismatch, 1)]
    [InlineData("long n = 3\nfor i in 0..<n {\n    int x = i\n    print(x)\n}", ErrorIds.NarrowingConversion, 3)]
    [InlineData("s = \"ab\"\nfor c in s {\n    print(c)\n}", ErrorIds.TypeMismatch, 2)]
    public void A_range_counts_integers_up_and_a_loop_walks_a_list_or_a_range(string program, string id, int line)
    {
        // C8, C6
        Assert.Equal([(id, line)], Errors(program));
    }

    [Fact]
    public void A_reversed_range_is_judged_on_ends_made_only_of_literals()
    {
        // C8: both ends expressions made only of literals; a named constant is the run time's `reversed-range-at-run-time`
        Assert.Equal([(ErrorIds.ReversedRange, 1)], Errors("for i in (2 + 1)..(1 - 1) {\n    print(i)\n}"));
        Clean("n = 3\nfor i in n..0 {\n    print(i)\n}");
    }

    [Theory]
    [InlineData("for i in 1..3 {\n    print(i)\n}", "int")]
    [InlineData("long n = 3\nfor i in 0..<n {\n    print(i)\n}", "long")]
    [InlineData("byte n = 3\nfor i in 0..<n {\n    print(i)\n}", "int")]
    [InlineData("for i in \"ab\".Chars {\n    print(i)\n}", "char")]
    public void The_loop_variable_has_the_type_of_the_range_or_the_element(string program, string type)
    {
        // C8: the common type of the ends, found as `+` finds it; C6
        var (diagnostics, checker) = Check(program);
        Assert.Empty(diagnostics.Items);
        Assert.Equal(type, Assert.Single(checker.Variables, v => v.Name == "i").Type.Text);
    }

    [Fact]
    public void Match_covers_every_case_or_ends_in_else()
    {
        // O8, C9, C4
        var find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\n";
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 10)], Errors(find + "match Find(2) {\n    int n => print(n)\n}"));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 2)], Errors("n = 3\nmatch n {\n    0 => print(\"zero\")\n}"));
        Clean(find + "match Find(2) {\n    int n => print(n)\n    NotFound => print(\"none\")\n}");
        Clean("n = 3\nmatch n {\n    0 => print(\"zero\")\n    else => print(\"many\")\n}");
        Clean("b = true\nmatch b {\n    true => print(1)\n    false => print(0)\n}");
        Clean("data Other\n\nvoid Show(bool | Other v) {\n    match v {\n        true => print(1)\n        false => print(0)\n        Other => print(2)\n    }\n}\n\nShow(true)"); // both literals cover a bool case of a union too
        Assert.Equal([(ErrorIds.UnreachableArm, 5)], Errors("b = true\nmatch b {\n    true => print(1)\n    false => print(0)\n    else => print(2)\n}"));

        // C9 with L17: the subject's type reaches the literal of an arm as an expected type does, a union by the literal's kind (T8 with D9, the
        // owner, 2026-10-21), so the one time case beside a number case reaches a duration literal, and one that does not fit it is
        // constant-overflow, not the type-mismatch of its own type, a `longduration`
        var span = "int | duration d = 5days\nmatch d {\n";
        Clean(span + "    5days => print(0)\n    int n => print(n)\n    duration t => print(t)\n}");
        Assert.Equal([(ErrorIds.ConstantOverflow, 3)], Errors(span + "    106752days => print(0)\n    int n => print(n)\n    duration t => print(t)\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Note() {\n}\nmatch Note() {\n    else => print(1)\n}")); // O10
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("n = 1\nmatch n {\n    \"one\" => print(1)\n}")); // E1: the arm that names no case is the one error, not the match
    }

    [Theory]
    [InlineData("data NotFound(int Id)\n\nvoid Show(int | NotFound v) {\n    match v {\n        int x => print(x)\n        0 => print(\"zero\")\n        NotFound n => print(n.Id)\n    }\n}\n\nShow(0)", ErrorIds.UnreachableArm, 6)]
    [InlineData("data Yes(int Count)\ndata No(string Why)\n\nvoid Show(Yes | No v) {\n    match v {\n        Yes y => print(y.Count)\n        No n => print(n.Why)\n        else => print(\"other\")\n    }\n}\n\nShow(Yes(1))", ErrorIds.UnreachableArm, 8)]
    [InlineData("data User(string Name)\ndata Admin(int Level) : User\ndata NotFound\n\nvoid Show(User | NotFound u) {\n    match u {\n        User x => print(\"user {x.Name}\")\n        Admin a => print(\"admin {a.Level}\")\n        NotFound => print(\"none\")\n    }\n}\n\nShow(Admin(\"Ann\", 2))", ErrorIds.UnreachableArm, 8)]
    [InlineData("n = 1\nmatch n {\n    1 => print(\"one\")\n    1 => print(\"again\")\n    else => print(\"many\")\n}", ErrorIds.UnreachableArm, 4)]
    [InlineData("data Yes\ndata No\n\nvoid Show(Yes | No v) {\n    match v {\n        Yes => print(1)\n        string s => print(s)\n        No => print(0)\n    }\n}\n\nShow(Yes)", ErrorIds.TypeMismatch, 7)]
    [InlineData("n = 1\nmatch n {\n    \"one\" => print(1)\n    else => print(0)\n}", ErrorIds.TypeMismatch, 3)]
    [InlineData("void Show(int | string v) {\n    match v {\n        byte b => print(b)\n        int n => print(n)\n        string s => print(s)\n    }\n}\n\nShow(1)", ErrorIds.TypeMismatch, 3)]
    public void An_arm_an_earlier_one_covers_is_unreachable_and_a_type_that_is_no_case_is_type_mismatch(string program, string id, int line)
    {
        // C4, C9: a derived data type before its base is fine, after it unreachable; a literal after the arm of its type; else after every
        // case; a type that only widens into a case (`byte` for `int`, T8) is no case
        Assert.Equal([(id, line)], Errors(program));
    }

    [Fact]
    public void A_match_used_as_a_value_has_the_type_its_arms_share()
    {
        // C9: where a type is written or expected each arm fits it; where none is, one type
        Clean("string Name(int n) => match n {\n    0 => \"zero\"\n    1 => \"one\"\n    else => \"many\"\n}\n\nprint(Name(0))");
        Assert.Equal("string", TypeOf("n = 1\ns = match n {\n    0 => \"zero\"\n    else => \"many\"\n}\nprint(s)", "s"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("n = 1\ns = match n {\n    0 => \"zero\"\n    else => 1\n}\nprint(s)")); // E1: at the first arm whose type differs
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("n = 1\nstring s = match n {\n    0 => \"zero\"\n    else => 1\n}\nprint(s)"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("for i in 1..3 {\n    s = match i {\n        0 => break\n        else => \"many\"\n    }\n    print(s)\n}")); // C9: an arm of a value is an expression
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("n = 1\nm = 2\nx = match n {\n    0 => {\n        print(m)\n    }\n    else => 1\n}\nprint(x)")); // the arm's body is read all the same: `m` counts as read
        Assert.Equal([(ErrorIds.Syntax, 5)], Errors("void Note() {\n}\nn = 1\nx = match n {\n    else => Note()\n}\nprint(x)")); // E1: the arm carries the error, the match no second one
        Clean("data User(string Name)\ndata Admin(int Level) : User\ndata NotFound\n\nvoid Show(User | NotFound u) {\n    match u {\n        Admin a => print(\"admin {a.Level}\")\n        User x => print(\"user {x.Name}\")\n        NotFound => print(\"none\")\n    }\n}\n\nShow(Admin(\"Ann\", 2))");
    }

    [Fact]
    public void A_match_that_opens_an_arm_that_gives_a_value_is_that_arm_s_value()
    {
        // C9, O5, issue 709 (comment 7354292191): a `match` at the start of an arm of a `match` used as a value, or of an arm of a postfix
        // `else`, is a `match` used as a value, its arms values in turn; a build of `main` read both as statements, `syntax` there
        var pick = "int | string Pick(int n) {\n    if n == 2 {\n        return \"two\"\n    }\n\n    return n\n}\n\n";
        Assert.Equal("int", TypeOf(pick + "x = match Pick(1) {\n    int i => match i {\n        1 => 1\n        else => 0\n    }\n    string => 2\n}\nprint(x)", "x"));
        Assert.Equal("int", TypeOf(pick + "x = match Pick(1) {\n    int i => match i {\n        1 => match i {\n            1 => 1\n            else => 3\n        }\n        else => 0\n    }\n    string => 2\n}\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(pick + "x = match Pick(1) {\n    int i => match i {\n        1 => 1\n        else => \"zero\"\n    }\n    string => 2\n}\nprint(x)")); // its arms share one type, as any `match` used as a value's
        Assert.Equal([(ErrorIds.Syntax, 11)], Errors(pick + "x = match Pick(1) {\n    int i => match i {\n        1 => print(1)\n        else => 0\n    }\n    string => 2\n}\nprint(x)")); // an arm of it is a value, O10
        var find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\n";
        Assert.Equal("int", TypeOf(find + "k = 2\nx = Find(3) else {\n    NotFound => match k {\n        2 => 1\n        else => 0\n    }\n}\nprint(x)", "x"));

        // a `match` that gives no arm a value, every arm leaving, and one in an arm of an `else` whose success is `void`, stay the statements a
        // build of `main` read them as; so does a `match` at the start of an arm of a `match` used as a statement
        Clean(find + "int Get(int n, int k) {\n    v = Find(n) else {\n        NotFound => match k {\n            1 => return 0\n            else => return -1\n        }\n    }\n\n    return v\n}\n\nprint(Get(1, 1))");

        // so does one whose arm opens with a `match` that gives no arm a value in turn, at any depth (MatchExpression.GivesValue)
        Clean(find + "int Get(int n, int k, int j) {\n    v = Find(n) else {\n        NotFound => match k {\n            1 => match j {\n                1 => return 0\n                else => return 1\n            }\n            else => return -1\n        }\n    }\n\n    return v\n}\n\nprint(Get(1, 1, 1))");
        Clean("data NotFound\n\nvoid | NotFound Save(int n) {\n    if n == 0 {\n        return\n    }\n\n    return NotFound\n}\n\nSave(1) else {\n    NotFound => match 1 {\n        1 => print(\"one\")\n        else => print(\"other\")\n    }\n}");
        Clean(pick + "match Pick(1) {\n    int i => match i {\n        1 => print(1)\n        else => print(0)\n    }\n    string => print(2)\n}");
    }

    [Fact]
    public void A_match_that_opens_an_arm_of_else_is_refused_where_the_success_type_and_its_arms_say()
    {
        // O5, C9, O10, issue 709 (comment 7354292191; assumed, §5: the build's reading): with a `void` success the `match` is a statement,
        // and an arm of it that is a value is `syntax` at that arm, whatever its other arm is
        var run = "data Bad\n\nvoid | Bad Run(int n) {\n    if n == 1 {\n        return Bad\n    }\n\n    return\n}\n\n";
        Assert.Equal([(ErrorIds.Syntax, 13)], Errors(run + "Run(1) else {\n    Bad => match 1 {\n        1 => 5\n        else => print(2)\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 16)], Errors(run + "Run(1) else {\n    Bad => match 1 {\n        1 => {\n            print(1)\n        }\n        else => 7\n    }\n}"));

        // with another success type and no arm an expression, the arm of `else` completes with none: `syntax` at the line of the `match`
        var get = "data Bad\n\nint | Bad Get(int n) {\n    if n == 1 {\n        return Bad\n    }\n\n    return n\n}\n\n";
        Assert.Equal([(ErrorIds.Syntax, 12)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => {\n            print(1)\n        }\n        else => {\n            print(2)\n        }\n    }\n}\nprint(x)"));

        // with another success type and one arm an expression, the `match` is a value, and each arm that gives none is `syntax` at that
        // arm: a call with a `void` success (O10), so that every arm of a `match` of such calls is, a block and a statement, an assignment
        // here (C9)
        Assert.Equal([(ErrorIds.Syntax, 13), (ErrorIds.Syntax, 14)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => print(1)\n        else => print(2)\n    }\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 14)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => 5\n        else => print(2)\n    }\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 14)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => 5\n        else => {\n            print(2)\n        }\n    }\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 15)], Errors(get + "mut k = 0\nx = Get(1) else {\n    Bad => match 1 {\n        1 => 5\n        else => k = 2\n    }\n}\nprint(x + k)"));

        // B4 (the owner, 2026-12-03, issue 39, comment 7372015498, "Every depth"): a `match` that opens an arm of that `match` reads the
        // same at depth two: with a `void` success, an arm of it that is a value is `syntax` at that arm; with another success type and
        // blocks at every depth, `syntax` at the line of the outer `match`; and an inner `match` with one arm a value is a value, whose
        // block arm is `syntax` at that arm (C9), and so is its arm that is a call with a `void` success (O10)
        Assert.Equal([(ErrorIds.Syntax, 14)], Errors(run + "Run(1) else {\n    Bad => match 1 {\n        1 => match 2 {\n            2 => 5\n            else => print(2)\n        }\n        else => print(3)\n    }\n}"));
        Assert.Equal([(ErrorIds.Syntax, 12)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => match 2 {\n            2 => {\n                print(1)\n            }\n            else => {\n                print(2)\n            }\n        }\n        else => {\n            print(3)\n        }\n    }\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 15)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => match 2 {\n            2 => 5\n            else => {\n                print(2)\n            }\n        }\n        else => 7\n    }\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 15)], Errors(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => match 2 {\n            2 => 5\n            else => print(2)\n        }\n        else => 7\n    }\n}\nprint(x)"));

        // the positive controls: every arm a value of the success type, at depth one and at depth two
        Clean(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => 5\n        else => 6\n    }\n}\nprint(x)");
        Clean(get + "x = Get(1) else {\n    Bad => match 1 {\n        1 => match 2 {\n            2 => 5\n            else => 6\n        }\n        else => 7\n    }\n}\nprint(x)");
    }

    // ---- outcomes (chapter 9) ---------------------------------------------------------------------------

    [Fact]
    public void A_call_yields_its_success_value_and_its_other_cases_have_to_be_listed()
    {
        // O1, O2, O3, O9
        var find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\n";
        Clean(find + "int | NotFound Twice(int id) {\n    value = Find(id)\n    return value * 2\n}\n\nmatch Twice(1) {\n    int n => print(n)\n    NotFound => print(\"none\")\n}");
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], Errors(find + "int Twice(int id) {\n    value = Find(id)\n    return value * 2\n}\n\nprint(Twice(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 10)], Errors(find + "value = Find(2)\nprint(value)"));
        Assert.Equal("int", TypeOf(find + "int | NotFound Twice(int id) => Find(id) * 2\n\nx = Twice(1) else {\n    NotFound => 0\n}\nprint(x)", "x"));

        // O4 keeps the cases only for the subject of a match and a written union type, so a call that a lambda returns without a written
        // result unwraps (O2), and the result F7 infers from the value lists no case (O3), the reading in the README
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], Errors(find + "f = (int id) => {\n    return Find(id)\n}\nprint(f(1))"));

        // O3 with O1 (the owner, 2026-10-21): a propagated case is listed as a case after the first one, so a return type that is the case itself,
        // or that names it first, lists it nowhere; a case after the first lists a case that widens into it (the owner, 2026-10-21) or derives
        // from it (the record's reading), and a case that would go to two cases after the first is unlisted-case, as a value that would go to two cases is
        // type-mismatch (the owner, 2026-10-21); a case that is a case after the first is that case, and no other fit is looked for (the owner,
        // 2026-10-21)
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], Errors(find + "NotFound Lost(int id) {\n    value = Find(id)\n    print(value)\n    return NotFound\n}\n\nprint(Lost(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], Errors(find + "NotFound | int Lost(int id) {\n    value = Find(id)\n    print(value)\n    return NotFound\n}\n\nmatch Lost(1) {\n    NotFound => print(0)\n    int n => print(n)\n}"));
        Clean("data User(string Name)\ndata Admin(int Level) : User\n\nint | Admin Get(int id) {\n    if id == 1 {\n        return 1\n    }\n    return Admin(\"a\", 2)\n}\n\nint | User Load(int id) {\n    return Get(id) + 1\n}\n\nmatch Load(1) {\n    int n => print(n)\n    User u => print(u.Name)\n}");
        Clean("string | int Get(int id) {\n    if id == 1 {\n        return \"one\"\n    }\n    return id\n}\n\nstring | long Load(int id) {\n    got = Get(id)\n    return got\n}\n\nmatch Load(1) {\n    string s => print(s)\n    long n => print(n)\n}");
        Assert.Equal([(ErrorIds.UnlistedCase, 9)], Errors("string | byte Get(int id) {\n    if id == 1 {\n        return \"one\"\n    }\n    return byte(id)\n}\n\nstring | short | int Load(int id) {\n    got = Get(id)\n    return got\n}\n\nmatch Load(1) {\n    string s => print(s)\n    short n => print(n)\n    int i => print(i)\n}"));
        Assert.Equal([(ErrorIds.UnlistedCase, 13)], Errors("data Person(string Name)\ndata User(int Id) : Person\ndata Admin(int Level) : User\n\nint | Admin Get(int id) {\n    if id == 1 {\n        return 1\n    }\n    return Admin(\"a\", 1, 2)\n}\n\nint | User | Person Load(int id) {\n    return Get(id) + 1\n}\n\nmatch Load(1) {\n    int n => print(n)\n    User u => print(u.Id)\n    Person p => print(p.Name)\n}"));
        Clean("string | short Get(int id) {\n    if id == 1 {\n        return \"one\"\n    }\n    return short(id)\n}\n\nstring | short | int Load(int id) {\n    got = Get(id)\n    return got\n}\n\nmatch Load(1) {\n    string s => print(s)\n    short n => print(n)\n    int i => print(i)\n}");

        // O3 with O1 (the owner, 2026-10-21): a propagated case is looked for among the cases after the first only, so a case that is the success
        // type of the calling function leaves as the case after the first it widens into or derives from
        Clean("bool | short Check(int id) {\n    if id == 1 {\n        return true\n    }\n    return short(id)\n}\n\nshort | int Load(int id) {\n    ok = Check(id)\n    print(ok)\n    return int(0)\n}\n\nmatch Load(2) {\n    short s => print(s)\n    int i => print(i)\n}");
        Clean("data User(string Name)\ndata Admin(int Level) : User\n\nbool | Admin Check(int id) {\n    if id == 1 {\n        return true\n    }\n    return Admin(\"a\", id)\n}\n\nAdmin | User Load(int id) {\n    ok = Check(id)\n    print(ok)\n    return User(\"b\")\n}\n\nmatch Load(2) {\n    Admin a => print(a.Level)\n    User u => print(u.Name)\n}");
    }

    [Fact]
    public void A_written_union_type_keeps_every_case_and_names_them_all()
    {
        // O4: the success case alone unwraps; a type the success converts to counts as the success
        var find = "data NotFound\ndata Rejected\n\nint | NotFound | Rejected Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    if id == 2 {\n        return Rejected\n    }\n    return NotFound\n}\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 14)], Errors(find + "int | NotFound result = Find(1)\nmatch result {\n    int n => print(n)\n    NotFound => print(\"none\")\n}"));
        Clean(find + "int | NotFound | Rejected result = Find(1)\nmatch result {\n    int n => print(n)\n    NotFound => print(\"none\")\n    Rejected => print(\"invalid\")\n}");
        Assert.Equal([(ErrorIds.UnlistedCase, 14)], Errors(find + "long result = Find(1)\nprint(result)"));

        // a `T?` of the success is a type the success converts to, and no list of cases (N8): the call unwraps there, and its other cases
        // leave the function, at the top level `unlisted-case` (O9)
        Assert.Equal("int?", TypeOf(find + "int | NotFound | Rejected Twice(int id) {\n    int? value = Find(id)\n    print(value)\n    return 2\n}\n\nx = Twice(1) else {\n    else => 0\n}\nprint(x)\nint? y = 1\nprint(y)", "y"));
        Clean(find + "int | NotFound | Rejected Twice(int id) {\n    int? value = Find(id)\n    print(value)\n    return 2\n}\n\nx = Twice(1) else {\n    else => 0\n}\nprint(x)");
        Assert.Equal([(ErrorIds.UnlistedCase, 14)], Errors(find + "int? result = Find(1)\nprint(result)"));
        Clean(find + "(int | NotFound | Rejected)? result = Find(1)\nprint(result)");
    }

    [Fact]
    public void A_parameter_of_a_written_union_keeps_every_case_of_a_call_passed_to_it()
    {
        // O4 (the owner, 2026-10-31, "Keep, like a variable"): a parameter, a field and a list's item type keep the cases where they name
        // them all; a parameter that names some is type-mismatch, as a variable is; a parameter of the success, of a type it converts to
        // and of a type parameter the call infers takes the success (O2), and a call inside an expression is unwrapped first
        var find = "data NotFound\ndata Rejected\n\nint | NotFound | Rejected Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    if id == 2 {\n        return Rejected\n    }\n    return NotFound\n}\n\n";
        var show = "void Show(int | NotFound | Rejected v) {\n    print(v)\n}\n\n";
        Clean(find + show + "Show(Find(1))\nShow(v: Find(2))\nShow((Find(3)))");
        Assert.Equal([(ErrorIds.TypeMismatch, 18)], Errors(find + "void Show(int | NotFound v) {\n    print(v)\n}\n\nShow(Find(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 18)], Errors(find + "void Show(int v) {\n    print(v)\n}\n\nShow(Find(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 18)], Errors(find + "void Show(int? v) {\n    print(v)\n}\n\nShow(Find(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 18)], Errors(find + show + "Show(Find(1) + 1)"));
        Clean(find + "void Show(int v) {\n    print(v)\n}\n\nint | NotFound | Rejected Twice(int id) {\n    Show(Find(id))\n    return 2\n}\n\nx = Twice(1) else {\n    else => 0\n}\nprint(x)");

        // F13 with O4 (the owner, 2026-10-31, "The union one"): the function whose parameter keeps the cases fits the whole result exactly,
        // and wins over the one of the success; with no union among them the success's exact fit wins, as before
        Clean(find + show + "void Show(int v) {\n    print(v)\n}\n\nShow(Find(1))");
        Assert.Equal([(ErrorIds.UnlistedCase, 22)], Errors(find + "void Show(int v) {\n    print(v)\n}\n\nvoid Show(long v) {\n    print(v)\n}\n\nShow(Find(1))"));

        // E1: a call that fits no function, or more than one with none of them exactly, reports that error alone, and no case of a call
        // among its arguments is passed on beside it, since no parameter decided whether it keeps them
        Assert.Equal([(ErrorIds.ArgumentMismatch, 22)], Errors(find + "void Show(string v) {\n    print(v)\n}\n\nvoid Show(bool v) {\n    print(v)\n}\n\nShow(Find(1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 18)], Errors(find + "void Show(string v) {\n    print(v)\n}\n\nShow(Find(1))"));
        Assert.Equal([(ErrorIds.AmbiguousCall, 22)], Errors(find + "void Show(long v) {\n    print(v)\n}\n\nvoid Show(double v) {\n    print(v)\n}\n\nShow(Find(1))"));

        // O4: a union that names no case of the call beyond its success is a type the success converts to (the owner, 2026-10-10, for a
        // variable), so the call unwraps there, at a parameter as at a variable (assumed, section 5: a reading the reviews of the O4
        // change left, pull requests 139 and 144, #39), and the other cases leave the function or are unlisted at the top
        var either = "void Show(int | string v) {\n    print(v)\n}\n\n";
        Clean(find + either + "int | NotFound | Rejected Twice(int id) {\n    Show(Find(id))\n    int | string w = Find(id)\n    print(w)\n    return 2\n}\n\nx = Twice(1) else {\n    else => 0\n}\nprint(x)");
        Assert.Equal([(ErrorIds.UnlistedCase, 18)], Errors(find + either + "Show(Find(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 14)], Errors(find + "int | string w = Find(1)\nprint(w)"));

        // F13 with O4 (the owner, 2026-10-31, "Exact fit first"): the success's exact fit wins over a union that keeps the cases with a
        // widening; two that keep them, neither exactly, are ambiguous (assumed, section 5: as F13 says of two that fit)
        Assert.Equal([(ErrorIds.UnlistedCase, 22)], Errors(find + "void Show(int v) {\n    print(v)\n}\n\nvoid Show(long | NotFound | Rejected v) {\n    print(v)\n}\n\nShow(Find(1))"));
        Assert.Equal([(ErrorIds.AmbiguousCall, 22)], Errors(find + "void Show(long | NotFound | Rejected v) {\n    print(v)\n}\n\nvoid Show(double | NotFound | Rejected v) {\n    print(v)\n}\n\nShow(Find(1))"));

        // O4 (the owner, 2026-10-31, "Keep, infer T = int"): a written union that holds a type parameter keeps the cases it names, and the
        // type parameter is the success; a list literal passed to a parameter takes the parameter's item type (assumed, section 5: a
        // reading the reviews of the O4 change left, pull requests 139 and 144, #39, as M11 reads a literal), and its items keep the
        // cases that item type names (the owner, 2026-10-31, "Keep, as the item type")
        Clean(find + "void Show<T>(T | NotFound | Rejected v) {\n    print(\"kept\")\n}\n\nShow(Find(1))");
        Assert.Equal("List<int>", TypeOf(find + "List<T> Wrap<T>(T | NotFound | Rejected v) => List<T>()\n\nxs = Wrap(Find(1))\nprint(xs)", "xs"));
        Clean(find + "void Show(List<int | NotFound | Rejected> xs) {\n    print(xs)\n}\n\nShow([Find(1), Find(2)])");

        // T27 with O4 (the owner, 2026-10-31, "Unwrap: T = int"): a type parameter the call infers takes the success, so the subject is an
        // `int` whose `else` arm nothing reaches; one a type argument writes as a union keeps the cases
        var same = "T Same<T>(T x) => x\n\n";
        Assert.Equal([(ErrorIds.UnlistedCase, 16), (ErrorIds.UnreachableArm, 18)], Errors(find + same + "match Same(Find(1)) {\n    int n => print(n)\n    else => print(\"none\")\n}"));
        Clean(find + same + "match Same<int | NotFound | Rejected>(Find(1)) {\n    int n => print(n)\n    else => print(\"none\")\n}");

        // a field, a list's items, a list's `Add`, a lambda's parameter and a function value's (the owner, 2026-10-31, "Keep, as any
        // parameter" and "Keep, as the item type"); a list literal with no list type around it infers its item type, the success
        Clean(find + "data Box(int | NotFound | Rejected Value)\n\nb = Box(Find(1))\nprint(b)");
        Clean(find + "List<int | NotFound | Rejected> xs = [Find(1), Find(2)]\nprint(xs)");
        Assert.Equal([(ErrorIds.UnlistedCase, 14)], Errors(find + "xs = [Find(1)]\nprint(xs)"));
        Clean(find + "mut List<int | NotFound | Rejected> xs = []\nxs.Add(Find(1))\nprint(xs)");
        Clean(find + "(int | NotFound | Rejected) => void f = v => print(v)\nf(Find(1))");
        Clean(find + "void Run((int | NotFound | Rejected) => void f) {\n    f(Find(1))\n}\n\nRun(v => print(v))");
    }

    [Fact]
    public void A_call_whose_argument_does_not_fit_reports_that_alone_and_passes_no_case_on()
    {
        // E1 with O2 and O9: an argument that does not fit its parameter is the call's one error, a list literal, a literal that its own
        // type reads and the parameter's does not, a `null` and a function's name, which the parameter types (M11, L17, N6, F11), as a
        // variable of another type, so no case of the call's result is passed on beside it, at the top level or in a function; a call whose
        // arguments fit passes its cases on, and so does one whose argument has an error of its own, which fits every parameter (E1), an
        // item of a list literal among them
        var find = "data NotFound\n\nint | NotFound Find(string s) {\n    if s == \"\" {\n        return NotFound\n    }\n    return 1\n}\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("x = Hex.Decode([1])\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("void F() {\n    x = Hex.Decode([1])\n    print(x)\n}\n\nF()"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("b = [1]\nx = Hex.Decode(b)\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(find + "x = Find([1])\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(find + "x = Find(2)\nprint(x)"));
        var apply = "data NotFound\n\nint | NotFound Apply((int) => int f) {\n    if f(1) == 0 {\n        return NotFound\n    }\n    return f(1)\n}\n\n";
        Assert.Equal([(ErrorIds.Syntax, 12)], Errors(apply + "int Two() => 2\n\nx = Apply(Two)\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(apply + "x = Apply(null)\nprint(x)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 10)], Errors("data NotFound\n\nint | NotFound F(byte b) {\n    if b == 0 {\n        return NotFound\n    }\n    return 1\n}\n\nx = F(300)\nprint(x)"));
        Assert.Equal([(ErrorIds.UnlistedCase, 1)], Errors("x = Hex.Decode(\"zz\")\nprint(x)"));
        Assert.Equal([(ErrorIds.UnlistedCase, 10)], Errors(find + "x = Find(\"a\")\nprint(x)"));
        Assert.Equal([(ErrorIds.UnknownName, 1), (ErrorIds.UnlistedCase, 1)], Errors("x = Hex.Decode(nothing)\nprint(x)"));
        Assert.Equal([(ErrorIds.UnknownName, 1), (ErrorIds.UnlistedCase, 1)], Errors("x = Hex.Decode([nothing])\nprint(x)"));
    }

    [Fact]
    public void A_type_parameter_inside_a_written_union_takes_what_the_union_does_not_name()
    {
        // O4 (the owner, 2026-11-01, "T = success only"): a call whose cases the union keeps gives the type parameter its success alone, and a
        // case the union does not name is type-mismatch at the argument, as for a variable of the union; "T = int | Rejected, as built": an
        // argument that is no call gives its own type less the cases the union names
        var find = "data NotFound\ndata Rejected\n\nint | NotFound | Rejected Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    if id == 2 {\n        return Rejected\n    }\n    return NotFound\n}\n\n";
        var wrap = "List<T> Wrap<T>(T | NotFound v) => List<T>()\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 16)], Errors(find + wrap + "xs = Wrap(Find(2))\nprint(xs)"));
        Assert.Equal("List<int>", TypeOf(find + "List<T> Wrap<T>(T | NotFound | Rejected v) => List<T>()\n\nxs = Wrap(Find(2))\nprint(xs)", "xs"));
        Assert.Equal("List<int | Rejected>", TypeOf(find + wrap + "int | NotFound | Rejected got = Find(2)\nxs = Wrap(got)\nprint(xs)", "xs"));

        // "Same shape first": a case of the argument whose shape a case holding the type parameter has is read through that case, and the rest
        // goes to the bare type parameter; the shapes are a list, a map, a data type of the same name and a function of the same count of
        // parameters (assumed, section 5: every shape the inference reads)
        var wide = "List<T> Wide<T>(T | List<T> x) => List<T>()\n\n";
        Assert.Equal("List<int>", TypeOf(wide + "List<int> xs = [1, 2]\nys = Wide(xs)\nprint(ys)", "ys"));
        Assert.Equal("List<int>", TypeOf(wide + "ys = Wide([1, 2])\nprint(ys)", "ys"));
        Assert.Equal("List<int>", TypeOf(wide + "int | List<int> both = 1\nys = Wide(both)\nprint(ys)", "ys"));
        Assert.Equal("List<List<int>>", TypeOf(wide + "List<int> xs = [1, 2]\nys = Wide<List<int>>(xs)\nprint(ys)", "ys"));
        Assert.Equal("List<List<string>>", TypeOf("List<T> Wide<T>(T | List<int> x) => List<T>()\n\nList<string> xs = [\"a\"]\nys = Wide(xs)\nprint(ys)", "ys"));
        Assert.Equal("List<bool>", TypeOf("List<V> Values<V>(V | Map<string, V> x) => List<V>()\n\nm = Map<string, bool>()\nvs = Values(m)\nprint(vs)", "vs"));
        Assert.Equal("List<int>", TypeOf("data Box<T>(T Value)\n\nList<T> Open<T>(T | Box<T> x) => List<T>()\n\nys = Open(Box<int>(1))\nprint(ys)", "ys"));
        Assert.Equal("List<string>", TypeOf("List<T> Call<T>(T | (T) => int f) => List<T>()\n\n(string) => int g = s => 1\nys = Call(g)\nprint(ys)", "ys"));

        // "Bind T = int in both": a union with a type parameter that names no case of the call beyond its success unwraps the call, and a
        // literal binds the type parameter to its own type, as at a bare one (T27); a literal of a case the union names gives it nothing, as a
        // variable of that type does, and a variable of a union gives its own type (assumed, section 5)
        var f = "List<T> F<T>(T | string x) => List<T>()\n\n";
        Clean(find + f + "int | NotFound | Rejected Run() {\n    List<int> ys = F(Find(1))\n    print(ys)\n    return 1\n}\n\nr = Run() else {\n    else => 0\n}\nprint(r)");
        Assert.Equal([(ErrorIds.TypeMismatch, 17)], Errors(find + f + "int | NotFound | Rejected Run() {\n    List<string> ys = F(Find(1))\n    print(ys)\n    return 1\n}\n\nr = Run() else {\n    else => 0\n}\nprint(r)"));
        Assert.Equal("List<int>", TypeOf(f + "ys = F(5)\nprint(ys)", "ys"));
        Assert.Equal("List<long>", TypeOf(f + "ys = F(5L)\nprint(ys)", "ys"));
        Assert.Equal([(ErrorIds.CannotInfer, 3)], Errors(f + "ys = F(\"a\")\nprint(ys)"));
        Assert.Equal([(ErrorIds.CannotInfer, 4)], Errors(f + "string s = \"a\"\nys = F(s)\nprint(ys)"));
        Assert.Equal("List<int | bool>", TypeOf(f + "int | bool got = 1\nys = F(got)\nprint(ys)", "ys"));

        // two type parameters in one union are cannot-infer, and are written at the call (assumed, section 5)
        Assert.Equal([(ErrorIds.CannotInfer, 18)], Errors(find + "void G<T, U>(T | U | NotFound x) {\n    print(\"g\")\n}\n\nG(Find(1))"));
    }

    [Fact]
    public void A_list_literal_of_calls_runs_the_function_whose_item_type_keeps_the_cases()
    {
        // O4 with F13 (the owner, 2026-11-01, "The union one"): a list literal of calls is read as such a call, so the function whose item type
        // keeps the cases fits it exactly and wins, and nothing of the call is passed on; a literal fits exactly by the whole result of each
        // call whose cases its item type keeps and by its own item type for the rest, so a value beside the call leaves the items one exact alone, an exact fit wins over a union with a widening, and two whose item types keep the cases
        // with a widening are ambiguous (assumed, section 5)
        var find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\n";
        var show = "int Show(List<int> xs) => 1\n\nstring Show(List<int | NotFound> xs) => \"union\"\n\n";
        static string Run(string statement) => "int | NotFound Run() {\n    " + statement + "\n    print(v)\n    return 1\n}\n\nr = Run() else {\n    else => 0\n}\nprint(r)";
        Clean(find + show + Run("string v = Show([Find(1)])"));
        Assert.Equal([(ErrorIds.TypeMismatch, 15)], Errors(find + show + Run("int v = Show([Find(1)])")));
        Clean(find + show + Run("string v = Show([Find(1), Find(2)])"));
        Clean(find + show + Run("int v = Show([Find(1), 2])"));
        Clean(find + show + "List<int> items = [1, 2]\nint v = Show(items)\nprint(v)");
        Clean(find + "int Show(List<int> xs) => 1\n\nstring Show(List<long | NotFound> xs) => \"union\"\n\n" + Run("int v = Show([Find(1)])"));
        Assert.Equal([(ErrorIds.AmbiguousCall, 15)], Errors(find + "int Show(List<long | NotFound> xs) => 1\n\nstring Show(List<double | NotFound> xs) => \"union\"\n\n" + Run("v = Show([Find(1)])")));
    }

    [Fact]
    public void Postfix_else_handles_the_listed_cases_at_the_call()
    {
        // O5, O7: an arm recovers with a value of the success type, returns another case, or throws; a case not listed propagates
        var find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\n";
        Clean(find + "int OrZero(int id) {\n    value = Find(id) else {\n        NotFound => 0\n    }\n    return value\n}\n\nprint(OrZero(1))");
        Clean(find + "data Missing(int Id)\n\nint | Missing Need(int id) {\n    value = Find(id) else {\n        NotFound => return Missing(id)\n    }\n    return value\n}\n\nmatch Need(2) {\n    int n => print(n)\n    Missing m => print(\"missing {m.Id}\")\n}");
        Clean(find + "print(\"before\")\nvalue = Find(2) else {\n    NotFound => throw\n}\nprint(value)");
        Clean(find + "value = Find(2) else {\n    NotFound => {\n        print(\"none\")\n        0\n    }\n}\nprint(value)");
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(find + "int OrZero(int id) {\n    value = Find(id) else {\n        NotFound => \"none\"\n    }\n    return value\n}\n\nprint(OrZero(1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(find + "int OrZero(int id) {\n    value = Find(id) else {\n        string s => 0\n    }\n    return value\n}\n\nprint(OrZero(1))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], Errors("data NotFound\ndata Rejected\n\nint | NotFound | Rejected Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\nvalue = Find(2) else {\n    NotFound => 0\n}\nprint(value)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors("data NotFound\ndata Rejected\ndata Other\n\nint | NotFound | Rejected Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\nvalue = Find(2) else {\n    Other => 0\n    NotFound => 0\n}\nprint(value)")); // E1: which case the wrong arm meant is unknown, so `Rejected` is not reported beside it
        Assert.Equal([(ErrorIds.UnreachableArm, 4)], Errors("int One() => 1\n\nx = One() else {\n    else => 0\n}\nprint(x)")); // a call with no case beside its success
        // an `else` with no arms after such a call is `unreachable-arm` at its line, as `else =>` there is, while after a call with cases it is
        // legal and every case propagates (section 5, the owner, 2026-11-02)
        Assert.Equal([(ErrorIds.UnreachableArm, 3)], Errors("int One() => 1\n\nx = One() else {\n}\nprint(x)"));
        Clean(find + "int | NotFound Run() {\n    x = Find(1) else {\n    }\n    return x\n}\n\nprint(1)");
        Assert.Equal([(ErrorIds.Syntax, 13)], Errors(find + "int OrZero(int id) {\n    value = Find(id) else {\n        NotFound => {\n            if id > 0 {\n                print(1)\n            }\n        }\n    }\n    return value\n}\n\nprint(OrZero(1))")); // O5: the arm neither recovers, returns nor throws
        Assert.Equal([(ErrorIds.Redeclared, 12)], Errors(find + "int OrZero(int id) {\n    value = Nope(id) else {\n        NotFound id => 0\n    }\n    return value\n}\n\nprint(OrZero(1))").Where(e => e.Item1 == ErrorIds.Redeclared).ToList()); // after a call that did not type, a binding is still checked
        Assert.Equal([(ErrorIds.UnknownName, 11)], Errors(find + "value = Find(2) else {\n    Nope => 0\n}\nprint(value)")); // E1: which case the arm meant is unknown, so no case is unlisted beside it
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors("data NotFound\nvoid Note() {\n}\n\nx = Nope() else {\n    NotFound => Note()\n}\nprint(x)")); // the success is unknown, and with a `void` one the arm is a statement (O10)
        Assert.Equal([(ErrorIds.Syntax, 11)], Errors(find + "value = Find(2) else {\n    0 => 0\n}\nprint(value)")); // O5: an arm of `else` names a case type, not a literal (E4)
    }

    [Fact]
    public void An_else_after_a_loop_with_no_case_to_reach_it_is_unreachable_and_one_after_a_collection_that_did_not_type_adds_no_error()
    {
        // S16 with section 5's answer of 2026-11-02: an `else` with no arms after a loop whose collection fails with no case is
        // `unreachable-arm` at the line of the `else`, not of the loop; after a loop over a file's lines it is legal, every case propagating
        Assert.Equal([(ErrorIds.UnreachableArm, 4)], Errors("xs = [1, 2]\nfor x in xs {\n    print(x)\n} else {\n}"));
        Assert.Equal([(ErrorIds.UnreachableArm, 3)], Errors("for i in 0..2 {\n    print(i)\n} else {\n}"));
        Clean("void | IoError | InvalidUtf8 Run(File f) {\n    for line in f.Lines() {\n        print(line)\n    } else {\n    }\n}\n\nprint(1)");

        // E1: where the collection did not type, its error is the one error, and the arms are read as after a call that did not type
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("for line in g.Lines() {\n    print(line)\n} else {\n    IoError e => print(e)\n}"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("for x in nope {\n    print(x)\n} else {\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("n = 5\nfor x in n {\n    print(x)\n} else {\n    IoError e => print(e)\n}"));
        // an `else` with no arms, or an `else` arm, after a call or a collection that did not type adds no error, while an arm's pattern type
        // and its body are still checked, each giving the error of its own construct (E1, proposed)
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("y = Nope() else {\n}\nprint(y)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("y = Nope() else {\n    else => 0\n}\nprint(y)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("for line in g.Lines() {\n    print(line)\n} else {\n    else => print(0)\n}"));
        Assert.Equal([(ErrorIds.UnknownName, 1), (ErrorIds.UnknownName, 4), (ErrorIds.BreakOutsideLoop, 5)], Errors("for line in g.Lines() {\n    print(line)\n} else {\n    Nope e => print(e)\n    IoError => break\n}"));
    }

    [Fact]
    public void A_wrong_arm_of_the_else_after_a_loop_names_the_loop_and_S16()
    {
        // S16: an arm of a type the loop's collection does not fail with is `type-mismatch` at the arm, in the words of the loop's
        // `unreachable-arm` text, over a file's lines, a list and a type's fields; after a call the text stays the call's (O5)
        var lines = "void | IoError Show(File f) {\n    for line in f.Lines() {\n        print(line)\n    } else {\n        HexError h => print(h)\n    }\n}\n\nprint(1)";
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(lines));
        Assert.Equal("`HexError` is no case a loop over a file's lines fails with (S16, T1)", ErrorText(lines));
        var list = "void Show(List<int> xs) {\n    for x in xs {\n        print(x)\n    } else {\n        IoError e => print(e)\n    }\n}\n\nShow([1])";
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(list));
        Assert.Equal("`IoError` is no case a loop over a `List<int>` fails with (S16, T1)", ErrorText(list));
        var fields = Fields + "void Show<T>(T value) {\n    for f in T.Fields {\n        print(f.Name)\n    } else {\n        IoError e => print(e)\n    }\n}\n\nShow(Order(\"a\", 1))";
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(fields));
        Assert.Equal("`IoError` is no case a loop over `T.Fields` fails with (S16, T1)", ErrorText(fields));
        var call = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\nint OrZero(int id) {\n    value = Find(id) else {\n        string s => 0\n    }\n    return value\n}\n\nprint(OrZero(1))";
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(call));
        Assert.Equal("`string` is no case the call can return beside its success (O5, T1)", ErrorText(call));
    }

    [Fact]
    public void A_bare_throw_stands_only_in_an_arm_of_else()
    {
        // O7; O6: a throw is an exception, which ends the actor and is no case of the result, so a function may throw a type its result does
        // not list, and the top level may throw
        Assert.Equal([(ErrorIds.ThrowNeedsValue, 2)], Errors("void Fail() {\n    throw\n}\n\nFail()"));

        // a lambda's body is code of its own, which can run after the arm that makes it, so a bare `throw` there is refused inside an
        // arm too (section 5, assumed there); the control throws in the arm itself
        var lookup = "data EBare\n\nint | EBare Lookup(int id) {\n    if id == 1 {\n        return 1\n    }\n\n    return EBare\n}\n\nint Recover(() => int f) => f()\n\n";
        Assert.Equal([(ErrorIds.ThrowNeedsValue, 16)], Errors(lookup + "int Use(int id) {\n    v = Lookup(id) else {\n        EBare => Recover(() => {\n            throw\n        })\n    }\n\n    return v\n}\n\nprint(Use(1))"));
        Clean(lookup + "int Use(int id) {\n    v = Lookup(id) else {\n        EBare => throw\n    }\n\n    return v\n}\n\nprint(Use(1))");

        // the arm is the arm again after the lambda's body: a bare `throw` that follows a lambda in the arm's last statement, in the
        // branches of an `if` whose condition makes it, throws the arm's case
        Clean(lookup + "bool Pick(() => bool f) => f()\n\nint Use(int id) {\n    v = Lookup(id) else {\n        EBare => {\n            if Pick(() => true) {\n                throw\n            } else {\n                throw\n            }\n        }\n    }\n\n    return v\n}\n\nprint(Use(1))");
        Clean("void Check(int n) {\n    if n < 0 {\n        throw \"negative\"\n    }\n}\n\nCheck(-1)");
        Clean("data ConfigMissing(string Path)\n\nthrow ConfigMissing(\"app.json\")");
        Clean("data NotFound\n\nint Find(int id) {\n    throw NotFound\n}\n\nprint(Find(1))");
    }

    [Fact]
    public void A_void_success_makes_the_call_a_statement_and_its_use_as_a_value_syntax()
    {
        // O10
        var remove = "data NotFound\n\nvoid | NotFound Remove(int id) {\n    if id != 1 {\n        return NotFound\n    }\n    print(\"removed\")\n}\n\n";
        Clean(remove + "Remove(1) else {\n    NotFound => print(\"none\")\n}");
        Assert.Equal([(ErrorIds.Syntax, 10)], Errors(remove + "x = Remove(1) else {\n    NotFound => print(\"none\")\n}"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Show() {\n}\nx = Show()"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Show() {\n}\nprint(Show())"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("void Show() {\n}\nprint(\"{Show()}\")"));
    }

    // ---- data (chapter 5) ---------------------------------------------------------------------------------

    [Fact]
    public void A_data_value_is_made_by_its_name_and_read_with_a_dot()
    {
        // D1, D2, D6, D7, D8, D9
        Clean("data User(int Id, string Name)\n\nu = User(1, \"Ann\")\nprint(u.Id)\nprint(u.Name)\nprint(u)\nprint(\"got {u}\")");
        Clean("data User(int Id, string Name)\ndata Admin(int Level) : User\n\nstring NameOf(User u) => u.Name\n\na = Admin(1, \"Ann\", 3)\nprint(a.Level)\nprint(NameOf(a))");
        Clean("data Empty\n\ne = Empty\nprint(e == Empty)");
        Clean("data Circle(int Radius)\ndata Square(int Side)\n\nvoid Describe(Circle | Square shape) {\n    match shape {\n        Circle c => print(\"circle {c.Radius}\")\n        Square s => print(\"square {s.Side}\")\n    }\n}\n\nDescribe(Circle(2))");
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data User(int Id)\n\nu = User(\"one\")\nprint(u.Id)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data User(int Id)\ndata Admin(int Level) : User\n\nAdmin a = User(1)\nprint(a.Level)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 3)], Errors("data Empty\n\nprint(Empty(1))"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("data User(int Id)\n\nprint(User)"));
    }

    [Fact]
    public void A_field_is_assigned_through_a_mut_variable_only()
    {
        // D4, M4: the variable decides, not the field; through a path too
        Assert.Equal([(ErrorIds.AssignImmutable, 4)], Errors("data Point(int X, int Y)\n\np = Point(1, 2)\np.X = 3\nprint(p.X)"));
        Clean("data Point(int X, int Y)\n\nmut p = Point(1, 2)\np.X = 3\nprint(p.X)");
        Clean("data Address(string City)\ndata Customer(string Name, Address Home)\n\nmut c = Customer(\"Ann\", Address(\"Graz\"))\nc.Home.City = \"Wien\"\nprint(c.Home.City)");
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data Point(int X, int Y)\n\nmut p = Point(1, 2)\np.X = \"a\"\nprint(p.X)"));
        Assert.Equal([(ErrorIds.AssignImmutable, 2)], Errors("mut xs = List<int>()\nxs.Count = 3")); // M9 gives a list `Count` to read, no field to assign (V7's reading in the README)
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("data Point(int X)\n\nPoint(1).X = 2"));
        Clean("data Address(string City)\ndata Customer(string Name, Address Home)\n\nmut c = Customer(\"Ann\", Address(\"Graz\"))\n(c.Home).City = \"Wien\"\nprint(c.Home.City)");
        Clean("data NotFound\ndata Box(int | NotFound Value)\n\nint | NotFound Find(int id) => id\n\nmut b = Box(1)\nb.Value = Find(2)\nprint(1)"); // O4: the field's union keeps every case
    }

    [Fact]
    public void With_copies_a_data_value_with_fields_replaced()
    {
        // D5
        Assert.Equal("User", TypeOf("data User(int Id, string Name)\n\na = User(1, \"Ann\")\nb = a with { Name = \"Bea\" }\nprint(b.Name)", "b"));
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors("data User(int Id, string Name)\n\na = User(1, \"Ann\")\nb = a with { Age = 3 }\nprint(b.Name)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data User(int Id, string Name)\n\na = User(1, \"Ann\")\nb = a with { Id = \"x\" }\nprint(b.Name)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("x = 1\ny = x with { A = 2 }\nprint(y)"));
    }

    [Fact]
    public void Data_values_compare_by_content_within_one_type()
    {
        // D3, D15: `==` between a derived value and its base compiles; between unrelated data types, and two types derived from one
        // base, it is type-mismatch
        Clean("data Point(int X, int Y)\n\nprint(Point(1, 2) == Point(1, 2))");
        Clean("data User(int Id)\ndata Admin(int Level) : User\n\nprint(Admin(1, 3) == User(1))");
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data A(int X)\ndata B(int X)\n\nprint(A(1) == B(1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data User(int Id)\ndata Admin(int Level) : User\ndata Guest(int Visits) : User\n\nprint(Admin(1, 3) == Guest(1, 3))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("data A(int X)\nprint(A(1) < A(2))"));
    }

    [Fact]
    public void A_data_type_declared_twice_and_a_field_declared_twice_are_redeclared()
    {
        // V9 for declarations in every form
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("data A(int X)\ndata A(int Y)\n\nprint(A(1).X)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data A(int X, int X)\n\nprint(A(1, 2).X)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("data User(int Id)\ndata Admin(int Id) : User\n\nprint(Admin(1, 2).Id)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("data A(int X)\nint A(int x) => x\n\nprint(A(1).X)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("int A(int x) => x\ndata A(int X)\n\nprint(A(1))")); // the later declaration, whichever kind it is
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.TypeMismatch, 3)], Errors("data A(int X)\nint A(int x) {\n    return \"s\"\n}\n\nprint(A(1).X)")); // the refused function's body is checked all the same
    }

    [Fact]
    public void A_cycle_of_bases_is_base_cycle_at_the_base_that_closes_it()
    {
        // D6 (the owner, 2026-10-21): the id base-cycle, at the base that closes the cycle, and the walk up the bases ends; that base is the base
        // of the declaration that completes the cycle where the files of the program are read in the order of their paths, of which the
        // checker reads one. Each file is read from its top, a type that is its own base is a cycle of one, a cycle is one error, and a type
        // that only derives from a cycle gets none (the record's reading)
        Assert.Equal([(ErrorIds.BaseCycle, 1)], Errors("data A(int X) : A\n\nprint(1)"));
        Assert.Equal([(ErrorIds.BaseCycle, 2)], Errors("data A(int X) : B\ndata B(int Y) : A\n\nprint(1)"));
        Assert.Equal([(ErrorIds.BaseCycle, 3)], Errors("data A(int X) : B\ndata B(int Y) : C\ndata C(int Z) : A\n\nprint(1)"));
        Assert.Equal([(ErrorIds.BaseCycle, 3)], Errors("data A(int X) : C\ndata B(int Y) : A\ndata C(int Z) : B\n\nprint(1)"));
        Assert.Equal([(ErrorIds.BaseCycle, 3)], Errors("data D(int W) : A\ndata A(int X) : B\ndata B(int Y) : A\n\nprint(D(1, 2, 3).W)"));
        Assert.Equal([(ErrorIds.BaseCycle, 2), (ErrorIds.BaseCycle, 4)], Errors("data A(int X) : B\ndata B(int Y) : A\ndata C(int Z) : D\ndata D(int W) : C\n\nprint(1)"));
    }

    [Fact]
    public void A_derived_data_type_without_fields_of_its_own_has_the_fields_of_its_base()
    {
        // D21 (decided, §4): `data Dot : Shape` has the fields of its base (D7), through every base above it, so its bare name stands for no
        // value (D2), `Dot(...)` binds the base's fields, a member on its name is no field of a value, and no text of D8 names it. Where no base
        // has a field, the bare name is the one value (D8), and an argument or `()` keeps D8's errors; a type of a cycle of bases has no base
        // and keeps its own fields
        var shape = "data Shape(int A, int B)\ndata Dot : Shape\ndata Spot : Dot\n\n";
        Clean(shape + "d = Dot(1, 2)\nprint(Spot(3, 4).B + d.A)");
        var bare = Assert.Single(Check(shape + "print(Dot)").Diagnostics.Sorted);
        Assert.Equal((ErrorIds.Syntax, 5, "`Dot` is a type, and no value stands here (D2; E4)"), (bare.Id, bare.Line, bare.Message));
        var member = Assert.Single(Check(shape + "print(Spot.A)").Diagnostics.Sorted);
        Assert.Equal((ErrorIds.UnknownName, 5, "`Spot` is a type and has no member `A` (D1, V10)"), (member.Id, member.Line, member.Message));
        foreach (var (call, text) in new[]
        {
            ("Dot()", "the parameter `A` gets no argument and has no default (D11)"),
            ("Dot(1)", "the parameter `B` gets no argument and has no default (D11)"),
            ("Spot(1, 2, 3)", "the call passes 3 arguments to 2 parameters (D11)"),
        })
        {
            var wrong = Assert.Single(Check(shape + $"print({call})").Diagnostics.Sorted);
            Assert.Equal((ErrorIds.ArgumentMismatch, 5, text), (wrong.Id, wrong.Line, wrong.Message));
        }

        var tag = "data Tag\ndata Mark : Tag\n\n";
        Clean(tag + "m = Mark\nprint(m == Mark)");
        Assert.Equal([(ErrorIds.ArgumentMismatch, 4)], Errors(tag + "print(Mark(1))"));
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors(tag + "print(Mark())"));
        Assert.Equal([(ErrorIds.BaseCycle, 2)], Errors("data A : B\ndata B : A\n\nprint(A == A)"));
    }

    [Fact]
    public void A_data_type_takes_the_data_type_among_its_bases_and_one_it_does_not_read_leaves_it_unread()
    {
        // D6 gives a data type one base, the data type among its bases wherever it stands, and a second one is `syntax` (E4); a type argument
        // on a base that is not generic is a count it does not have (T19, E4); a name that is no type is `unknown-name` (V10), and a type that
        // is no data type D6's `type-mismatch`, wherever it stands. An interface among the bases (K10), a generic base (T19) and the explicit
        // form (K17) are `not supported`, and the data type, with every one derived from it, is not read: its uses carry nothing more (E1)
        var shape = "interface Shape {\n    int Area()\n}\n\n";
        Assert.Contains("5: an interface a data type names (K10)", NotSupported(shape + "data Circle(int R) : Shape\n\nc = Circle(1)\nprint(c.R)"));
        Assert.Contains("6: an interface a data type names (K10)", NotSupported(shape + "data B(int X)\ndata A(int Y) : Shape, B\n\nprint(A(1, 2).Y)"));
        Assert.Equal(["2: a generic data type as a base (T19)"], NotSupported("data Box<T>(T Item)\ndata IntBox(int Extra) : Box<int>\ndata Big(int More) : IntBox\n\nb = Big(1, 2, 3)\nprint(b.More)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("data A(int X)\ndata B(int Y) : A<int>\n\nprint(B(1, 2).Y)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("data B(int X)\ndata A(int Y) : B, Nmae\n\nprint(A(1, 2).Y)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("data B(int X)\ndata A(int Y) : Nmae, B\n\nprint(A(1, 2).Y)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("data B(int X)\ndata A(int Y) : B, int\n\nprint(A(1, 2).Y)"));
    }

    [Fact]
    public void A_field_or_a_constructor_read_as_a_statement_is_not_supported()
    {
        // K7, K14: the parser reads a field and a constructor in a type body only, whose members the checker does not read (D16, chapter 7);
        // a tree that holds one among its statements, built here since the parser makes none, gets `not supported` and no error
        var field = new FieldDeclaration(1, Modifiers.None, null, "x", new BoolLiteral(1, true));
        var constructor = new ConstructorDeclaration(2, Modifiers.None, "P", [], null, null, new Block(2, [], 2));
        var diagnostics = new DiagnosticBag();
        Checker.Check(new ProgramSyntax([field, constructor]), diagnostics);
        Assert.Equal(["1: not supported: a field of a type body (K7)", "2: not supported: a constructor of a type body (K14)"], diagnostics.Sorted.Select(d => d.ToString()));
    }

    // ---- print and texts (A1 to A4, A8, A10 for a type parameter, A11, A12, A14) -------------------------------

    [Fact]
    public void Print_takes_a_value_with_a_text_and_a_type_parameter_without_a_limit_has_none()
    {
        // A1, A2 to A4, A8, A10, A11, A12, A14; a data value's text is its fields' (A3), so a function value two generic types deep has none
        Clean("print(1)\nprint(\"a\")\nprint(true)\nprint('c')\nprint(0.5)\nprint(90min)\nprint(1.5kb)\nxs = List<int>()\nprint(xs)");
        Assert.Equal([(ErrorIds.NoText, 2)], Errors("void Show<T>(T item) {\n    print(item)\n}\n\nShow(1)"));
        Assert.Equal([(ErrorIds.NoText, 2)], Errors("void Show<T>(T item) {\n    print(\"got {item}\")\n}\n\nShow(1)"));
        Assert.Equal([(ErrorIds.NoText, 2)], Errors("f = (int x) => x\nprint(f)"));
        Assert.Equal([(ErrorIds.NoText, 5)], Errors("data Box<T>(T Value)\n\nf = (int x) => x\nb = Box(Box(f))\nprint(b)"));
        Clean("data Node(int Value, List<Node> Children)\n\nprint(Node(1, List<Node>()))");
    }

    // ---- raw code (chapter 11; the grants of R7 and R16, given as a case's header line gives them) -------------------

    [Fact]
    public void A_grant_is_raw_or_native()
    {
        // R7: the header line takes `raw`, `native` or both; the checker takes no other grant
        Assert.Throws<ArgumentException>(() => Check("print(1)", grants: "network"));
    }

    [Fact]
    public void A_raw_block_needs_the_grant_and_its_body_is_checked()
    {
        // R7: a `raw` block compiles in a package granted `allow raw`, and a program without a project file has no grant; the body is
        // checked as any block's, with the grant or without it
        Clean("raw {\n    print(1)\n}", grants: "raw");
        Assert.Equal([(ErrorIds.RawNotAllowed, 1)], Errors("raw {\n    print(1)\n}"));
        Assert.Equal([(ErrorIds.RawNotAllowed, 1)], Errors("raw {\n    print(1)\n}", grants: "native"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("x = 1\nraw {\n    y = x + \"a\"\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.RawNotAllowed, 2), (ErrorIds.TypeMismatch, 3)], Errors("x = 1\nraw {\n    print(x + \"a\")\n}"));
        // the reading on R7 with E1 (README): each block without the grant is its own error, and a read through a pointer in it is no other
        Assert.Equal([(ErrorIds.RawNotAllowed, 1), (ErrorIds.RawNotAllowed, 2)], Errors("raw {\n    raw {\n        print(1)\n    }\n}"));
        Assert.Equal([(ErrorIds.RawNotAllowed, 2)], Errors("long* p = null\nraw {\n    print(*p)\n}"));
    }

    [Fact]
    public void A_pointer_stands_anywhere_and_a_read_or_a_write_through_it_stands_in_raw()
    {
        // R10: the type, `&x`, `p + n`, `p - q`, the comparisons and `null` need no `raw` block and no grant
        Clean("void Fill(byte* buf) {\n}\n\nprint(1)");
        Clean("long n = 5\np = &n\nq = p + 2\nd = q - p\nprint(d)\nprint(p < q)\nprint(p == null)");
        Assert.Equal("long*", TypeOf("long n = 5\np = &n\nprint(p == null)", "p"));
        Assert.Equal("long", TypeOf("long n = 5\np = &n\nd = (p + 2) - p\nprint(d)", "d"));
        // a read or a write through a pointer, `*p`, `p[i]` and `(*b).Next` among them, stands inside a `raw` block
        Clean("long n = 5\np = &n\nraw {\n    print(*p + 1)\n}", grants: "raw");
        Clean("mut long n = 5\np = &n\nraw {\n    *p = 7\n}\nprint(n)", grants: "raw");
        Clean("long* p = null\nraw {\n    print(p[2])\n}", grants: "raw");
        Clean("data B(long Next)\n\nmut b = B(1)\np = &b\nraw {\n    (*p).Next = 2\n}\nprint(b.Next)", grants: "raw");
        Assert.Equal([(ErrorIds.RawRequired, 3)], Errors("long n = 5\np = &n\nprint(*p + 1)"));
        Assert.Equal([(ErrorIds.RawRequired, 3)], Errors("mut long n = 5\np = &n\n*p = 7\nprint(n)"));
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("long* p = null\nprint(p[2])"));
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("long* p = null\np[1] = 3"));
        Assert.Equal([(ErrorIds.RawRequired, 4)], Errors("data B(long Next)\n\nB* b = null\nprint((*b).Next)"));
        // what is written through a pointer takes its pointee type (T1)
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("mut long n = 5\np = &n\nraw {\n    *p = \"x\"\n}\nprint(n)", grants: "raw"));
    }

    [Fact]
    public void A_pointer_points_to_a_type_that_holds_no_counted_reference()
    {
        // R10 (round 21): a number, a `bool`, a `char`, a time type, a `decimal`, another pointer and a `data` value without a counted
        // reference are pointees; a list, a string and a `data` value that holds one are `counted-pointee`, `&x` among them, and the
        // `null` of such a pointer carries nothing more (E1)
        Clean("data P(int X)\n\nchar* c = null\nduration* d = null\ndecimal* m = null\nbool* b = null\nlong** pp = null\nP* q = null\nprint(c == null)\nprint(d == null)\nprint(m == null)\nprint(b == null)\nprint(pp == null)\nprint(q == null)");
        Assert.Equal([(ErrorIds.CountedPointee, 2)], Errors("xs = List<int>()\np = &xs\nprint(1)"));
        Assert.Equal([(ErrorIds.CountedPointee, 1)], Errors("string* p = null\nprint(1)"));
        Assert.Equal([(ErrorIds.CountedPointee, 5)], Errors("data P(int X)\ndata Q(string S)\n\nP* a = null\nQ* b = null\nprint(a == null)\nprint(b == null)"));
        // a field's pointee is judged after every field is resolved, wherever its type stands (F6), and the field then carries no error
        // of its own (E1); a parameter whose pointer is the error takes `null` with none either
        Clean("data Node(Node* Next, long V)\nprint(1)");
        Assert.Equal([(ErrorIds.CountedPointee, 1)], Errors("data Node(Node* Next, string S)\nprint(1)"));
        Assert.Equal([(ErrorIds.CountedPointee, 1)], Errors("data A(B* Link)\ndata B(string S)\n\na = A(null)\nlong n = a.Link\nprint(n)"));
        Assert.Equal([(ErrorIds.CountedPointee, 1)], Errors("void F(string* p) {\n}\n\nF(null)"));
        // the reading on R10 with F11 (README): a function value holds what it captures, a counted reference
        Assert.Equal([(ErrorIds.CountedPointee, 3)], Errors("data H((long) => long F)\n\nH* p = null\nprint(p == null)"));
    }

    [Fact]
    public void An_offset_a_difference_and_an_address_take_what_R10_names()
    {
        // R10: an offset is an `int` or a `long`, `p - q` takes two pointers of one pointee type (T1); R14: `void*` takes no offset and
        // nothing is read through it; `&x` takes a variable, a field or an element, a function's name being text no rule gives a
        // meaning (E4); a pointer is no `long` (T1), and an unknown name under `*` or `&` is that name's error alone (V10)
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("long n = 5\np = &n\nprint(p + 1.5)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("long n = 5\nint m = 1\np = &n\nq = &m\nprint(p - q)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("void* v = null\nprint(v + 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("void* v = null\nraw {\n    print(*v)\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("int F() => 1\n\nprint(&F)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("long* p = null\nlong n = p\nprint(n)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(*q)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("p = &q"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("*q = 5"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("long n = 1\nint m = 2\np = &n\nq = &m\nprint(p < q)"));
        // the reading on R10 (README): `n + p` is the offset `p + n`, as C# writes both; `p - n` counts back
        Clean("long m = 64\np = Ptr<long>(m)\nq = 2 + p\nr = p - 1\nprint(q - r)");
        // an integer that widens into a `long` is an offset (T8, T23), a `ulong` is none, and a literal takes the type L10 gives it
        Clean("long* p = null\nuint u = 1\nq = p + u\nraw {\n    print(p[u])\n}\nprint(q == null)", grants: "raw");
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("long* p = null\nulong u = 1\nprint(p + u == null)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("long* p = null\nulong u = 1\nraw {\n    print(p[u])\n}", grants: "raw"));
        Clean("mut long* p = null\nraw {\n    print(p[3000000000])\n    p[3000000000] = 1\n}", grants: "raw");
        // every comparison takes `null` beside a pointer; a write through a pointer whose type was the error carries nothing more (E1)
        Clean("long* p = null\nprint(p < null)\nprint(null >= p)");
        Assert.Equal([(ErrorIds.CountedPointee, 2)], Errors("s = \"hi\"\np = &s\nraw {\n    p[0] = 1\n}", grants: "raw"));
        // the reading on R10 with E1 (README): a read and a write through a pointer outside `raw` are two, as Rust reports each
        Assert.Equal([(ErrorIds.RawRequired, 5), (ErrorIds.RawRequired, 5)], Errors("mut long n = 1\nlong m = 2\np = &n\nq = &m\n*p = *q\nprint(n)"));
    }

    [Fact]
    public void Inline_assembly_stands_in_raw_and_follows_the_rules_of_its_template()
    {
        // R11: an `asm` outside a `raw` block and outside a `naked` body is `raw-required`; an operand that writes a variable without
        // `mut` is `assign-immutable`
        Clean("mut long count = 1\nraw {\n    asm(\"add {r}, 1\", r = inout(reg) count)\n}\nprint(count)", grants: "raw");
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("mut long count = 1\nasm(\"add {r}, 1\", r = inout(reg) count)\nprint(count)"));
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("long count = 1\nraw {\n    asm(\"add {r}, 1\", r = inout(reg) count)\n}\nprint(count)", grants: "raw"));
        // Rust's template and words: `{{`, a position, a modifier, `options`, `clobber_abi`, `_` as an output, `=>`, `label`, `sym`
        // and `const`; the variables an operand and a `label` block use count as used
        Clean("raw {\n    asm(\"{{}} {0}\", in(reg) 1)\n    asm(\"inc {0:e}\", in(reg) 1)\n    asm(\"nop\", options(nomem, nostack), clobber_abi(\"C\"))\n    asm(\"{x}\", x = out(reg) _)\n}", grants: "raw");
        Clean("long a = 1\nmut long b = 2\nlong c = 3\nraw {\n    asm(\"{x}\", x = inout(reg) a => b, options(pure, nomem))\n    asm(\"jmp {l}\", l = label {\n        print(c)\n    })\n}\nprint(b)", grants: "raw");
        Clean("void G() {\n}\n\nraw {\n    asm(\"call {f}\", f = sym G)\n    asm(\"mov rax, {c}\", c = const 4)\n}", grants: "raw");
        // a breach of the template's rules is `asm-operand`, one for each defect, and a class or a modifier is read against x86-64
        Assert.Equal([(ErrorIds.AsmOperand, 3), (ErrorIds.AsmOperand, 3)], Errors("mut long count = 1\nraw {\n    asm(\"add {x}, 1\", r = inout(reg) count)\n}\nprint(count)", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 3)], Errors("mut long count = 1\nraw {\n    asm(\"nop\", r = inout(reg) count)\n}\nprint(count)", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 3)], Errors("mut long count = 1\nraw {\n    asm(\"add {r}, 1\", r = inout(freg) count)\n}\nprint(count)", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 2)], Errors("raw {\n    asm(\"inc {0:h}\", in(reg) 1)\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 2)], Errors("raw {\n    asm(\"nop\", options(fast))\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 2)], Errors("raw {\n    asm(\"nop\", clobber_abi(\"D\"))\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 2)], Errors("raw {\n    asm(\"{x}\", x = in(reg) _)\n}", grants: "raw"));
        // an operand of a class Rust takes only as a clobber is not read; outside a `raw` block the statement's `raw-required` is its one
        // diagnostic (E1)
        Assert.Equal(["3: the class `kreg0`, which Rust takes only as a clobber (R11)"], NotSupported("mut long n = 1\nraw {\n    asm(\"{x}\", x = out(kreg0) n)\n}\nprint(n)", grants: "raw"));
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("mut long n = 0\nasm(\"mov {x}, 1\", x = out(kreg0) n)\nprint(n)"));
        // Rust's block of a `label` is a context of its own, so a read through a pointer there stands in a `raw` block of its own
        Assert.Equal([(ErrorIds.RawRequired, 4)], Errors("long* p = null\nraw {\n    asm(\"jmp {l}\", l = label {\n        print(*p)\n    })\n}", grants: "raw"));
        Clean("long* p = null\nraw {\n    asm(\"jmp {l}\", l = label {\n        raw {\n            print(*p)\n        }\n    })\n}", grants: "raw");
    }

    [Theory]
    [InlineData("raw {\n    asm(\"inc {r:e }\", r = in(reg) 1)\n}")] // white space at the end of a modifier set aside
    [InlineData("raw {\n    asm(\"inc {r:}\", r = in(reg) 1)\n}")] // an empty modifier none
    [InlineData("raw {\n    asm(\"inc {r: }\", r = in(reg) 1)\n}")] // both
    [InlineData("raw {\n    asm(\"inc {a :e}\", a = in(reg) 1)\n}")] // white space at the end of the text before the `:` set aside
    [InlineData("raw {\n    asm(\"inc {a }\", a = in(reg) 1)\n}")] // a no-break space among the white space, Unicode's White_Space
    public void A_placeholder_is_read_as_Rusts_parser_reads_it(string program)
    {
        // R11 (assumed: Rust's reading of a template, as section 3 marks it): white space at the end of a placeholder's text before
        // its `:` and at the end of its modifier is set aside, as Rust's parser sets it aside before the `:` and before the `}`
        // (rustc_parse_format's `argument` and `next`), and an empty modifier is none, as Rust's `expand_preparsed_asm` reads it
        Clean(program, grants: "raw");
    }

    [Theory]
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x}\", x = inout(reg) a, x = in(reg) 2)\n}\nprint(a)", 3)] // each name on one operand
    [InlineData("raw {\n    asm(\"{x} {}\", x = in(reg) 1, in(reg) 2)\n}", 2)] // the operands without a name first
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x}\", x = out(reg) a, options(pure))\n}\nprint(a)", 3)] // `pure` with `nomem` or `readonly`
    [InlineData("raw {\n    asm(\"nop\", options(nomem, readonly))\n}", 2)] // not both
    [InlineData("raw {\n    asm(\"{c}\", c = const \"x\")\n}", 2)] // `const` an integer constant
    [InlineData("raw {\n    asm(\"{l}\", l = label 1)\n}", 2)] // `label` a block
    [InlineData("raw {\n    asm(\"{x}\", x = frobnicate(reg) 1)\n}", 2)] // Rust's words
    [InlineData("raw {\n    asm(\"{x}\", x = in(reg, reg) 1)\n}", 2)] // one class
    [InlineData("raw {\n    asm(\"{x}\", x = in(reg))\n}", 2)] // a value after the class
    [InlineData("mut long b = 1\nraw {\n    asm(\"{x}\", x = in(reg) 1 => b)\n}\nprint(b)", 3)] // `=>` after `inout` and `inlateout` alone
    [InlineData("mut string s = \"a\"\nraw {\n    asm(\"{x}\", x = inout(reg) s)\n}\nprint(s)", 3)] // a type the class takes
    [InlineData("int a = 1\nmut long b = 2\nraw {\n    asm(\"{x}\", x = inout(reg) a => b)\n}\nprint(b)", 4)] // two values of one width
    [InlineData("raw {\n    asm(\"{x}\", x = out(reg) 1 + 2)\n}", 2)] // a place to write
    [InlineData("raw {\n    asm(\"{s}\", s = sym 4)\n}", 2)] // `sym` a name
    [InlineData("long n = 1\nraw {\n    asm(\"{s}\", s = sym n)\n}\nprint(n)", 3)] // `sym` no variable
    [InlineData("raw {\n    asm(\"}\")\n}", 2)] // a brace written twice
    [InlineData("raw {\n    asm(\"{\")\n}", 2)] // a brace closed
    [InlineData("raw {\n    asm(\"inc {c:e}\", c = const 4)\n}", 2)] // a modifier after a register operand
    [InlineData("raw {\n    asm(\"nop\", o = options(nostack))\n}", 2)] // `options` with no name
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x}\", x = out(reg) a.Count)\n}\nprint(a)", 3)] // a field of a data value
    [InlineData("raw {\n    asm(\"nop\", options(pure, nomem))\n}", 2)] // `pure` an output
    [InlineData("raw {\n    asm(\"{x}\", x = out(reg) _, options(pure, nomem))\n}", 2)] // `pure` an output that is not `_`
    [InlineData("raw {\n    asm(\n        \"nop\",\n        options(pure, nomem)\n    )\n}", 4)] // at the line of the word the rule names
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x}\", x = out(reg) a, options(noreturn))\n}\nprint(a)", 3)] // `noreturn` no output
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x} {l}\", x = out(reg) a, l = label {\n    })\n}\nprint(a)", 3)] // a `label` no output
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x} {l}\", x = out(reg) a, l = label {\n    }, options(noreturn))\n}\nprint(a)", 3)] // `noreturn` beside a `label`: the label's rule alone
    [InlineData("mut long a = 1\nraw {\n    asm(\"{x}\", x = out(reg) a, clobber_abi(\"C\"))\n}\nprint(a)", 3)] // `clobber_abi` no output of a class
    [InlineData("mut long n = 0\nraw {\n    asm(\"mov {x:e}, 1\", x = out(vreg) n)\n}\nprint(n)", 3)] // a class x86-64 has, its modifier then not judged
    [InlineData("raw {\n    asm(\"{x y}\", in(reg) 1)\n}", 2)] // a placeholder that names no operand's way, and nothing more
    [InlineData("raw {\n    asm(\"} {x}\", x = in(reg) 1)\n}", 2)] // a brace written twice, and nothing more
    [InlineData("mut byte b = 0\nraw {\n    asm(\"{r}\", r = out(reg) b)\n}\nprint(b)", 3)] // `reg` no `byte`
    [InlineData("mut long b = 0\nraw {\n    asm(\"{r}\", r = out(reg_byte) b)\n}\nprint(b)", 3)] // `reg_byte` a byte
    [InlineData("raw {\n    asm(\"nop\", in(\"rzx\") 1)\n}", 2)] // a register of x86-64
    [InlineData("raw {\n    asm(\"nop\", in(\"rsp\") 1)\n}", 2)] // not the stack pointer
    [InlineData("raw {\n    asm(\"nop\", out(\"rbx\") _)\n}", 2)] // not LLVM's base pointer
    [InlineData("raw {\n    asm(\"nop\", in(\"ebp\") 1)\n}", 2)] // not the frame pointer
    [InlineData("raw {\n    asm(\"nop\", in(\"rip\") 1)\n}", 2)] // not the program counter
    [InlineData("mut long a = 1\nraw {\n    asm(\"nop\", inout(\"rax\") a,\n        in(\"eax\") 2)\n}\nprint(a)", 4)] // an `inout` an input
    [InlineData("mut long a = 1\nraw {\n    asm(\"nop\", inlateout(\"rcx\") a,\n        out(\"ecx\") _)\n}\nprint(a)", 4)] // an `inlateout` an output
    [InlineData("raw {\n    asm(\"nop\", in(\"rax\") 1,\n        out(\"eax\") _)\n}", 3)] // an `out` an input too, as it may write before the inputs are read
    [InlineData("string s = \"a\"\nraw {\n    asm(\"nop\", in(\"xmm0\") s)\n}", 3)] // the class of a vector register takes the type
    [InlineData("raw {\n    asm(\"nop\", in(\"rax\") 1,\n        in(\"eax\") 2)\n}", 3)] // a view of an input's register no second input
    [InlineData("mut byte b = 0\nraw {\n    asm(\"nop\", out(\"rax\") _,\n        out(\"al\") b)\n}\nprint(b)", 4)] // nor of an output's a second output
    [InlineData("raw {\n    asm(\"{}\", in(\"rdx\") 1,\n        in(reg) 2)\n}", 3)] // the operands without a name before the explicit registers
    [InlineData("raw {\n    asm(\"{0}\", in(\"rax\") 1)\n}", 2)] // the template names an explicit register nowhere
    [InlineData("long a = 1\nraw {\n    asm(\"nop\", in(\"al\") a)\n}", 3)] // the class of the register takes the type
    [InlineData("raw {\n    asm(\"{c}\", c = const {\n    })\n}", 2)] // `const` a value, not a block
    [InlineData("mut long x = 0\nraw {\n    asm(\"{c}\", c = const 4 => x)\n}\nprint(x)", 3)] // and nothing it writes
    [InlineData("raw {\n    asm(\"{f}\", f = sym {\n    })\n}", 2)] // `sym` a name, not a block
    [InlineData("void G() {\n}\n\nmut long x = 0\nraw {\n    asm(\"{f}\", f = sym G => x)\n}\nprint(x)", 6)] // and nothing it writes
    [InlineData("long* p = null\nmut int m = 0\nraw {\n    asm(\"{r}\", r = inout(reg) p => m)\n}\nprint(m)", 4)] // a pointer 64 bits wide
    public void A_breach_of_the_rules_of_an_asm_is_asm_operand(string program, int line)
    {
        // R11: the rest of Rust's rules of the template and of its words, for x86-64, each one `asm-operand` at the operand's or the
        // template's line
        Assert.Equal([(ErrorIds.AsmOperand, line)], Errors(program, grants: "raw"));
    }

    [Theory]
    [InlineData("raw {\n    asm(\"nop\", in(\"rzx\") 1)\n}", "name one of its registers, `rax` or `xmm0`, or a register class")]
    [InlineData("raw {\n    asm(\"nop\", in(\"rsp\") 1)\n}", "name another register")]
    [InlineData("raw {\n    asm(\"nop\", in(\"rax\") 1, in(\"eax\") 2)\n}", "give one of them another register")]
    [InlineData("raw {\n    asm(\"nop\", out(\"rax\") _, out(\"al\") _)\n}", "give one of them another register")]
    [InlineData("raw {\n    asm(\"nop\", out(\"rax\") _, in(\"eax\") 1)\n}", "write `lateout`, or give one of them another register")]
    [InlineData("raw {\n    asm(\"{c}\", c = const {\n    })\n}", "takes one value after it, `c = const 4`")]
    [InlineData("raw {\n    asm(\"{}\", in(\"rdx\") 1, in(reg) 2)\n}", "stands before the named ones and those in an explicit register")]
    public void An_asm_operand_message_names_what_to_change(string program, string remedy)
    {
        // R11: the message of each rule an operand in an explicit register, a `const` or a `sym` breaks names the change that keeps it
        var (diagnostics, _) = Check(program, "raw");
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal(ErrorIds.AsmOperand, error.Id);
        Assert.Contains(remedy, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_asm_that_follows_the_rules_is_clean_and_a_template_names_what_is_there()
    {
        // R11: `lateout`, `inlateout`, `reg_abcd` with `h`, `{}` in order, `sym` of state, the classes of a byte and a vector, and a
        // pointer in and a `long` out of one register; a name no operand has, or a position the `asm` has none at, leaves the operand
        // unused too, two breaches
        Clean("mut byte b = 0\nmut double d = 0.5\nraw {\n    asm(\"{x} {y}\", x = out(reg_byte) b, y = out(xmm_reg) d)\n}\nprint(b)\nprint(d)", grants: "raw");
        Clean("long* p = null\nmut long n = 0\nraw {\n    asm(\"{r}\", r = inout(reg) p => n)\n}\nprint(n)", grants: "raw");
        Clean("mut long a = 1\nraw {\n    asm(\"{x}\", x = lateout(reg) a)\n}\nprint(a)", grants: "raw");
        Clean("mut long a = 1\nraw {\n    asm(\"{x}\", x = inlateout(reg) a)\n}\nprint(a)", grants: "raw");
        Clean("raw {\n    asm(\"inc {0:h}\", in(reg_abcd) 1)\n}", grants: "raw");
        Clean("raw {\n    asm(\"{} {}\", in(reg) 1, in(reg) 2)\n}", grants: "raw");
        Clean("static mut long t = 0\n\nraw {\n    asm(\"lea rax, {s}\", s = sym t)\n}", grants: "raw");
        // R11: an operand in an explicit register, which the template names nowhere: a view of a register as the register, an input and
        // a `lateout` of one register, a clobber, a byte register and a vector register, after the operands without a name, and with
        // `clobber_abi`, whose outputs are explicit registers; a pointer goes into a vector register as Rust's 64-bit integer
        Clean("mut long n = 0\nraw {\n    asm(\"syscall\", in(\"rax\") 60, in(\"edi\") 0, lateout(\"rax\") n, out(\"rcx\") _, out(\"r11\") _)\n}\nprint(n)", grants: "raw");
        Clean("mut byte b = 0\nraw {\n    asm(\"{} {}\", in(reg) 1, in(reg) 2, out(\"al\") b, in(\"xmm0\") 1.5, in(\"r8d\") 3)\n}\nprint(b)", grants: "raw");
        Clean("void G() {\n}\n\nraw {\n    asm(\"call {f}\", f = sym G, clobber_abi(\"C\"), out(\"rax\") _)\n}", grants: "raw");
        Clean("long* p = null\nraw {\n    asm(\"{r}\", r = in(xmm_reg) p)\n}", grants: "raw");
        Clean("extern \"C\" {\n    int abs(int n)\n}\n\nraw {\n    asm(\"{r}\", r = in(xmm_reg) abs)\n}", grants: "raw native");
        Assert.Equal([(ErrorIds.AsmOperand, 2), (ErrorIds.AsmOperand, 2)], Errors("raw {\n    asm(\"{x}\", in(reg) 1)\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.AsmOperand, 2), (ErrorIds.AsmOperand, 2)], Errors("raw {\n    asm(\"{1}\", in(reg) 1)\n}", grants: "raw"));
        // R10: `&` of a field and of an element; an index that is no offset, and `*` of a value that is no pointer, are `type-mismatch`
        Clean("data P(long X)\n\nmut p = P(1)\nq = &p.X\nprint(q == null)");
        Clean("xs = List<long>()\nq = &xs[0]\nprint(q == null)");
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("long* p = null\nraw {\n    print(p[1.5])\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("long n = 1\nraw {\n    print(*n)\n}", grants: "raw"));
        // R16: `pub` on a C declaration, which another package may call; another modifier has no meaning there (E4); a result that
        // cannot cross to C and an argument in the place of `...` that C would widen or that cannot cross are `native-type`
        Clean("extern \"C\" {\n    pub int abs(int n)\n}\n\nprint(1)", grants: "native");
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("extern \"C\" {\n    static int abs(int n)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.NativeType, 2)], Errors("extern \"C\" {\n    string f()\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.NativeType, 7)], Errors("extern \"C\" {\n    int printf(byte* f, ...)\n}\n\nbyte b = 1\nraw {\n    print(printf(null, b))\n}", grants: "raw native"));
        Assert.Equal([(ErrorIds.NativeType, 6)], Errors("extern \"C\" {\n    int printf(byte* f, ...)\n}\n\nraw {\n    print(printf(null, \"x\"))\n}", grants: "raw native"));
        // R13: `void` is no type of state (F4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("static mut void t = 0\nprint(1)", grants: "raw"));
    }

    [Theory]
    [InlineData("raw {\n    asm(\"fldz\", out(\"st(0)\") _)\n}", "raw", "2: the register `st(0)`, of the class `x87_reg`, which Rust takes only as a clobber (R11)")]
    [InlineData("raw {\n    asm(\"nop\", in(\"ymm1\") 1.5)\n}", "raw", "2: the register `ymm1`, of the class `ymm_reg`, which Rust gives a target with the feature `avx`, a feature no rule of a build names (R11)")]
    [InlineData("raw {\n    asm(\"nop\", in(\"xmm16\") 1.5)\n}", "raw", "2: the register `xmm16`, of the class `zmm_reg`, which Rust gives a target with the feature `avx512f`, a feature no rule of a build names (R11)")]
    [InlineData("raw {\n    asm(\"nop\", in(\"k1\") 1)\n}", "raw", "2: the register `k1`, of the class `kreg`, which Rust gives a target with the feature `avx512f`, a feature no rule of a build names (R11)")]
    [InlineData("raw {\n    asm(\"nop\", out(\"k0\") _)\n}", "raw", "2: the register `k0`, of the class `kreg0`, which Rust takes only as a clobber (R11)")]
    [InlineData("raw {\n    asm(\"emms\", out(\"mm0\") _)\n}", "raw", "2: the register `mm0`, of the class `mmx_reg`, which Rust takes only as a clobber (R11)")]
    [InlineData("raw {\n    asm(\"nop\", out(\"tmm0\") _)\n}", "raw", "2: the register `tmm0`, of the class `tmm_reg`, which Rust takes only as a clobber (R11)")]
    [InlineData("raw {\n    asm(\"nop\", x = in(\"rax\") 1)\n}", "raw", "2: a name on an operand in an explicit register, which Rust's Reference allows and Rust's compiler refuses (R11)")]
    [InlineData("mut long k = 0\nraw {\n    asm(\"{z}\", z = out(kreg) k)\n}\nprint(k)", "raw", "3: the class `kreg`, which Rust gives a target with the feature `avx512f`, a feature no rule of a build names (R11)")]
    [InlineData("raw {\n    asm(\"{y}\", y = in(ymm_reg) 1.5)\n}", "raw", "2: the class `ymm_reg`, which Rust gives a target with the feature `avx`, a feature no rule of a build names (R11)")]
    [InlineData("long m = 64\np = Ptr<long>(m)\nq = &*p\nprint(q == null)", "", "3: the address of a place through a pointer, `&*p`, `&p[i]` or `&(*b).Next` (R10)")]
    [InlineData("long m = 64\np = Ptr<long>(m)\nq = &p[1]\nprint(q == null)", "", "3: the address of a place through a pointer, `&*p`, `&p[i]` or `&(*b).Next` (R10)")]
    [InlineData("data B(long Next)\n\nB* b = null\nq = &(*b).Next\nprint(q == null)", "", "4: the address of a place through a pointer, `&*p`, `&p[i]` or `&(*b).Next` (R10)")]
    [InlineData("void G() {\n}\n\nvoid G(int n) {\n}\n\nraw {\n    asm(\"call {f}\", f = sym G)\n}", "raw", "8: `sym` of a function with more than one overload or with type parameters (R11)")]
    [InlineData("static mut long t = 0\nq = &t\nprint(q == null)", "raw", "2: the address of state outside a function, `&` of a `static mut` (R10, R13)")]
    [InlineData("void F<T>(T* p) {\n}\n\nprint(1)", "", "1: a pointer to a type that holds a type parameter (R10, T19)")]
    [InlineData("void Run(extern \"C\" (string) => long f) {\n}\n\nprint(1)", "", "1: a type that cannot cross to C in the type of a C function (R17)")]
    [InlineData("extern \"C\" {\n    int printf(byte* f, ...)\n}\n\nraw {\n    print(printf(null, 1.5m))\n}", "raw native", "6: a `decimal` in the place of `...`, which no rule says crosses to C (R16)")]
    [InlineData("extern \"C\" long Id<T>(long x) {\n    return x\n}\n\nprint(1)", "native", "1: a function of the C calling convention with type parameters (R12, R16, T19)")]
    [InlineData("extern \"C\" long Inc(mut long x) {\n    return x\n}\n\nprint(1)", "native", "1: a `mut` parameter of a function of the C calling convention (R12, R16)")]
    [InlineData("extern \"C\" long F(long x) {\n    return x\n}\n\nlong F(int x) => 1\n\nprint(1)", "native", "1: a function of the C calling convention beside another function of its name (R12, R16, F12)")]
    [InlineData("extern \"C\" {\n    int printf(byte* f, ...)\n}\n\nf = printf\nprint(1)", "native", "5: the value of a C function that takes `...`, which the type of a C function does not write (R16, R17)")]
    [InlineData("long* p = null\nprint(p)", "", "2: the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)")]
    [InlineData("long* p = null\nprint(\"at {p}\")", "", "2: the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)")]
    [InlineData("data Block(long* Next)\n\nprint(Block(null))", "", "3: the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)")]
    [InlineData("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nextern \"C\" (long) => long f = Twice\nprint(f)", "native", "6: the text of a raw pointer or of a C function value, which no rule gives (A4, R10, R17)")]
    public void A_raw_form_no_rule_gives_an_id_is_not_supported(string program, string grants, string first)
    {
        // the README's list: what R10 to R17 leave open, each `not supported` at its line and nothing more (E1)
        Assert.Equal([first], NotSupported(program, grants));
    }

    [Fact]
    public void A_naked_function_needs_the_grant_and_its_body_is_one_asm()
    {
        // R12: `allow raw`, else `naked-not-allowed` alone; the body is one `asm` with `sym` and `const` operands alone, else
        // `naked-body`; a `naked extern "C"` function needs `allow native` too, both errors at its line in a package with neither grant
        Clean("naked void Switch() {\n    asm(\"ret\")\n}\n\nSwitch()", grants: "raw");
        Clean("naked void F() {\n    asm(\"call {f}\", f = sym G)\n}\n\nvoid G() {\n}\n\nprint(1)", grants: "raw");
        Assert.Equal([(ErrorIds.NakedNotAllowed, 1)], Errors("naked void Switch() {\n    asm(\"ret\")\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.NakedBody, 2)], Errors("naked void F() {\n    print(1)\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedBody, 3)], Errors("naked void F() {\n    asm(\"ret\")\n    asm(\"ret\")\n}\n\nprint(1)", grants: "raw"));
        // R12: an operand in an explicit register, or of a class the checker does not read, is `naked-body` there as any operand but `sym`
        // and `const`; the template names the first nowhere, and its rules hold the second as any operand of a class (below)
        Assert.Equal([(ErrorIds.NakedBody, 2)], Errors("naked void F() {\n    asm(\"ret\", in(\"rax\") 1)\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedBody, 2), (ErrorIds.AsmOperand, 2)], Errors("naked void F() {\n    asm(\"ret\", out(kreg0) _)\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedBody, 1)], Errors("naked void F() {\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedBody, 2), (ErrorIds.AsmOperand, 2)], Errors("naked void F() {\n    asm(\"ret\", in(reg) 1)\n}\n\nprint(1)", grants: "raw"));
        // R11 counts `clobber_abi` and `options` among the words of the operands, so there they are operands other than `sym` and
        // `const`; and an output or a `label` there is `naked-body` alone, with no rule of the outputs beside it
        Assert.Equal([(ErrorIds.NakedBody, 2)], Errors("naked void F() {\n    asm(\"ret\", clobber_abi(\"C\"))\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedBody, 2)], Errors("naked void F() {\n    asm(\"ret\", options(att_syntax))\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedBody, 2), (ErrorIds.NakedBody, 2)], Errors("naked void F() {\n    asm(\"ret {x} {l}\", x = out(reg) _, l = label {\n    })\n}\n\nprint(1)", grants: "raw"));
        Clean("naked extern \"C\" void F() {\n    asm(\"ret\")\n}\n\nprint(1)", grants: "raw native");
        Assert.Equal([(ErrorIds.NativeNotAllowed, 1)], Errors("naked extern \"C\" void F() {\n    asm(\"ret\")\n}\n\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.NakedNotAllowed, 1), (ErrorIds.NativeNotAllowed, 1)], Errors("naked extern \"C\" void F() {\n    asm(\"ret\")\n}\n\nprint(1)"));
        // the `asm` of a `naked` body takes no `raw` block, and one beside it in the top-level code does
        Assert.Equal([(ErrorIds.RawRequired, 6)], Errors("naked void F() {\n    asm(\"ret\")\n}\n\nmut long n = 1\nasm(\"{x}\", x = inout(reg) n)\nprint(n)", grants: "raw"));
    }

    [Theory]
    // R11 (the owner, 2026-11-13, "Refuse as Rust"): a label an `asm` defines by name is `named-asm-label` at its line, and a local label is
    // clean (the control); a label of only 0 and 1 is `binary-asm-label`, of several digits too, `12:` none, and under `att_syntax` none
    [InlineData("mut long n = 3\nraw {\n    asm(\"again:\", \"dec {n}\", \"jnz again\", n = inout(reg) n)\n}\nprint(n)", "named-asm-label 3")]
    [InlineData("mut long n = 3\nraw {\n    asm(\"2:\", \"dec {n}\", \"jnz 2b\", n = inout(reg) n)\n}\nprint(n)", "")]
    [InlineData("raw {\n    asm(\"1: jmp 1b\")\n}", "binary-asm-label 2")]
    [InlineData("raw {\n    asm(\"10: jmp 10b\")\n}", "binary-asm-label 2")]
    [InlineData("raw {\n    asm(\"12: jmp 12b\")\n}", "")]
    [InlineData("raw {\n    asm(\"1: jmp 1b\", options(att_syntax))\n}", "")]
    // Rust's reading (rustc_lint's `AsmLabels`): a statement ends at `;` and at a line break; its text from `//` on is set aside, which
    // changes no label the checker reports, as no label holds a `/` outside a placeholder's braces, and a `//` inside them leaves the
    // template unread, `{x // }`, or stands after the `:` of a modifier, which ends the label before it; a name starts with an ASCII
    // letter, `.` or `_` and goes on with ASCII letters, digits, `_` and `$`; every label of a statement counts, up to the first text
    // before a `:` that is none; a placeholder in a label names it, `{0` of `{0:e}` among them, where the text before its first `{` is
    // empty, a name or the digits 0 and 1 alone, `1{0}:`, and none where it starts otherwise, `2{0}:`, and outside the braces a `{` opens
    // another placeholder, `a{0}{1}:`; in a `"""` block the error stands at the label's own line; and an `asm` one of whose templates
    // cannot be read, `{x // }`, `{` and `{a b}` among them, is read for no label, as Rust's `asm!` is then no expression
    // (rustc_builtin_macros' `asm.rs`), so its `asm-operand` stands in place of the label's error, and for no template after it, as Rust's loop over the templates
    // returns at the first it cannot read, so `{` and `}` are one `asm-operand`; white space at the end of a placeholder's text before its
    // `:` or its `}` is set aside, as Rust's parser sets it aside after the operand (rustc_parse_format's `argument`), so `{ }:` and
    // `{a }:` are read and name a label (assumed: Rust's reading of a template, as section 3 marks it)
    [InlineData("raw {\n    asm(\"nop; done: nop\")\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"nop\\ndone: nop\")\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"{x // }: nop\")\n}", "asm-operand 2")]
    [InlineData("raw {\n    asm(\"2bar: done: nop\")\n}", "")]
    [InlineData("raw {\n    asm(\"a: b: nop; .Lc: nop\")\n}", "named-asm-label 2; named-asm-label 2; named-asm-label 2")]
    [InlineData("raw {\n    asm(\"_x$1: nop\")\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"ab cd: nop\")\n    asm(\"mov rax, qword ptr fs:[0]\")\n}", "")]
    [InlineData("raw {\n    asm(\"{}: nop\", const 10)\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"{0:e}\", in(reg) 1)\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"\"\"\n        nop\n        done:\n        \"\"\")\n}", "named-asm-label 4")]
    [InlineData("raw {\n    asm(\"{: nop\")\n}", "asm-operand 2")]
    [InlineData("raw {\n    asm(\"{a b}: nop\")\n}", "asm-operand 2")]
    [InlineData("raw {\n    asm(\"{ }: nop\", const 10)\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"{a }: nop\", a = const 10)\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"{\", \"}\")\n}", "asm-operand 2")]
    [InlineData("raw {\n    asm(\"1{0}: nop\", const 10)\n}", "named-asm-label 2")]
    [InlineData("raw {\n    asm(\"2{0}: nop\", const 10)\n}", "")]
    [InlineData("raw {\n    asm(\"a{0}{1}: nop\", const 1, const 2)\n}", "named-asm-label 2")]
    // R12: a `naked` function may define any label, as Rust's lint exempts a naked function that is not generic; the checker reads no
    // `naked` function with type parameters, which R12 and R16 leave open (compiler/README.md)
    [InlineData("naked long Seven() {\n    asm(\"jmp done\", \"ret\", \"done:\", \"0:\", \"mov eax, 7\", \"ret\")\n}\n\nprint(Seven())", "")]
    public void A_label_an_asm_defines_is_read_as_Rusts_lint_reads_it(string program, string errors) =>
        Assert.Equal(errors, string.Join("; ", Errors(program, grants: "raw").Select(e => $"{e.Id} {e.Line}")));

    [Fact]
    public void A_placeholder_names_a_label_outside_options_raw_alone()
    {
        // R11, Rust's reading: under `options(raw)` a brace is a character of the text, which no label holds (the control: the same
        // template without `options(raw)`)
        Assert.Contains(ErrorIds.NamedAsmLabel, Errors("raw {\n    asm(\"x{y}: nop\", y = const 10)\n}", grants: "raw").Select(e => e.Id));
        Assert.DoesNotContain(ErrorIds.NamedAsmLabel, Errors("raw {\n    asm(\"x{y}: nop\", y = const 10, options(raw))\n}", grants: "raw").Select(e => e.Id));
    }

    [Fact]
    public void State_outside_a_function_is_read_and_written_in_raw()
    {
        // R13: `static mut` and `thread static mut` at the top level, in a package granted `allow raw`, reached by every function inside
        // a `raw` block; never read, it is no `unused-variable` (V5)
        Clean("static mut long total = 0\n\nvoid Add() {\n    raw {\n        total = total + 1\n    }\n}\n\nAdd()", grants: "raw");
        Clean("static mut long total = 0\nthread static mut long depth = 0\nstatic mut long* head = null\nprint(1)", grants: "raw");
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("static mut long total = 0\nprint(total)", grants: "raw"));
        // `static-state`: without the grant, with `pub`, of a type that holds a counted reference, without an initial value or with one
        // that is no constant (F12)
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("static mut long total = 0\nprint(1)"));
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("pub static mut long t = 0\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("static mut string s = \"\"\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("static mut long t\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("thread static mut long t\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.StaticState, 3)], Errors("long Seed() => 1\n\nstatic mut long t = Seed()\nprint(1)", grants: "raw"));
        // the reading on R13 with F12 (README): the initial value sees no variable of the top-level code, as a default does not
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("long n = 1\nstatic mut long t = n\nprint(n)", grants: "raw"));
        // a `static` without `mut`, and one inside a block or a function, has no meaning on a variable (V2, V4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("static long total = 0\nprint(total)", grants: "raw"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("if true {\n    static mut long total = 0\n    print(total)\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("void F() {\n    static mut long total = 0\n    print(total)\n}\n\nF()", grants: "raw"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("void F() {\n    static mut long t\n    print(t)\n}\n\nF()", grants: "raw"));
        // the state is visible in every function, so a parameter of its name is `redeclared` (V9), and a write there goes to the parameter
        Assert.Equal([(ErrorIds.Redeclared, 3), (ErrorIds.AssignImmutable, 4)], Errors("static mut long total = 0\n\nvoid F(long total) {\n    total = 2\n}\n\nF(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("static mut long t = 0\nstatic mut long t = 1\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("static mut long t = 0\nstatic mut string t = \"\"\nraw {\n    t = 1\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("void total() {\n}\n\nstatic mut long total = 0\nraw {\n    total = 1\n    print(total)\n}", grants: "raw"));
        // the state of the file is visible to each initial value and to each default, in either order (F6), and a read of it is no
        // constant: the value's one error (F12, E1)
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("static mut long a = b\nstatic mut long b = 0\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("static mut long a = 0\nstatic mut long b = a + 1\nprint(1)", grants: "raw"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 3)], Errors("static mut long total = 0\n\nvoid F(long n = total) {\n    print(n)\n}\n\nF()", grants: "raw"));
        Assert.Equal(["1: `thread static` before a function, which R13 states before state alone (R13)"], NotSupported("thread static void F() {\n}\n\nF()", grants: "raw"));
    }

    [Fact]
    public void Inside_its_class_a_member_hides_the_state_of_its_name()
    {
        // the reading on R13 with K7 (README): inside its class a field, a `static` field or a method hides the state of its name, as a
        // method hides a top-level function there (section 4): in a method, inside `raw` and outside it, in a lambda inside one, in a
        // default of the class body and in the initial value of a `static` field
        const string State = "thread static mut long left = 7\n\n";
        Clean(State + "class C(long left) {\n    pub long Get() => left\n}\n\nprint(C(3).Get())", grants: "raw");
        Clean(State + "class C(mut long left) {\n    pub void Set() {\n        left = 5\n    }\n\n    pub long Get() => left\n}\n\nc = C(3)\nc.Set()\nprint(c.Get())", grants: "raw");
        Clean(State + "class C(string left) {\n    pub string Get() {\n        raw {\n            return left\n        }\n    }\n}\n\nprint(C(\"f\").Get())", grants: "raw"); // the field's type, not the state's
        Clean(State + "class C(long V) {\n    pub static long left = 3\n\n    pub static long Get() => left\n}\n\nprint(C.Get())", grants: "raw");
        Clean(State + "class C(long V) {\n    pub long left() => 3\n\n    pub long Get() => left()\n}\n\nprint(C(1).Get())", grants: "raw");
        Clean(State + "class C(long left) {\n    pub long Get() {\n        f = () => left\n        return f()\n    }\n}\n\nprint(C(3).Get())", grants: "raw");
        Clean(State + "class C(long left) {\n    long Twice = left * 2\n\n    pub long Get() => Twice\n}\n\nprint(C(3).Get())", grants: "raw");
        Clean(State + "class C(long V) {\n    pub static long left = 3\n    pub static long Twice = left * 2\n}\n\nprint(C.Twice)", grants: "raw"); // a constant's read (K18)
        // in a `static` method a field of the instance of that name is `static-mismatch`, as every such read there is (K19)
        Assert.Equal([(ErrorIds.StaticMismatch, 4)], Errors(State + "class C(long left) {\n    pub static long Get() => left\n}\n\nprint(C.Get())", grants: "raw"));
        // outside the class, and in a class with no member of the name, the state is reached as before: inside `raw` alone (R13), and a
        // variable named as it is `redeclared` (V9)
        Assert.Equal([(ErrorIds.RawRequired, 7)], Errors(State + "class C(long left) {\n    pub long Get() => left\n}\n\nlong F() => left\n\nprint(C(1).Get() + F())", grants: "raw"));
        Assert.Equal([(ErrorIds.RawRequired, 4)], Errors(State + "class C(long V) {\n    pub long Get() => left\n}\n\nprint(C(1).Get())", grants: "raw"));
        Clean(State + "class C(long V) {\n    pub long Get() {\n        raw {\n            return left\n        }\n    }\n}\n\nprint(C(1).Get())", grants: "raw");
        Assert.Equal([(ErrorIds.Redeclared, 5)], Errors(State + "class C(long V) {\n    pub long Get() {\n        long left = 3\n        return left\n    }\n}\n\nprint(C(1).Get())", grants: "raw"));
    }

    [Theory]
    [InlineData("static mut long t = 0\nprint(1)", "", "grant")]
    [InlineData("pub static mut string s = \"\"\nprint(1)", "raw", "counted reference")]
    [InlineData("static mut string s\nprint(1)", "raw", "counted reference")]
    [InlineData("pub static mut long t\nprint(1)", "raw", "takes an initial value")]
    [InlineData("long Seed() => 1\n\npub static mut long t = Seed()\nprint(1)", "raw", "constant expression")]
    [InlineData("pub static mut long t = 0\nprint(1)", "raw", "no `pub`")]
    public void State_is_judged_in_the_order_R13_lists_its_causes(string program, string grants, string cause)
    {
        // the reading on R13 (README): the grant, the type, the initial value, `pub`; one `static-state` a declaration, naming the first
        var (diagnostics, _) = Check(program, grants);
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal(ErrorIds.StaticState, error.Id);
        Assert.Contains(cause, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_conversion_of_a_pointer_and_the_size_of_a_type_need_no_raw()
    {
        // R14: `Ptr<T>(x)` of a pointer or a `long`, `long(p)` and `SizeOf<T>()`, a `long`, without a `raw` block or a grant
        Clean("long m = 64\np = Ptr<long>(m)\nprint(long(p + 3) - long(p))");
        Clean("int* p = null\nq = Ptr<long>(p)\nv = Ptr<void>(long(q))\nprint(v == null)");
        // T10 with R14: `Ptr<T>(x)` takes one value, as a conversion does; the parser reads no other count as a conversion
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("p = Ptr<long>()\nprint(p == null)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("p = Ptr<long>(1, 2)\nprint(p == null)"));
        Assert.Equal("long*", TypeOf("long m = 64\np = Ptr<long>(m)\nprint(p == null)", "p"));
        Assert.Equal("long", TypeOf("s = SizeOf<long>()\nprint(s)", "s"));
        Assert.Equal([(ErrorIds.CountedPointee, 1)], Errors("print(SizeOf<string>())"));
        Assert.Equal([(ErrorIds.CountedPointee, 2)], Errors("long m = 64\nprint(Ptr<string>(m) == null)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(SizeOf<void>())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(Ptr<long>(\"x\"))"));
        // the reading on R14 (README): an integer that widens into a `long` is one there (T8, T23), a `ulong` none; `void*` takes no
        // `p - n` and no `p - q`, as no `p + n`
        Clean("int m = 64\np = Ptr<long>(m)\nprint(p == null)");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("ulong m = 64\nprint(Ptr<long>(m) == null)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("void* v = null\nprint(v - 1 == null)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("void* v = null\nvoid* w = null\nprint(v - w)"));
        // another count of type arguments or arguments is no form of R14, `syntax` (E4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(SizeOf())"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(SizeOf<long>(1))"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("long m = 64\nprint(long(Ptr(m)))"));
    }

    [Fact]
    public void The_memory_of_a_string_and_a_list_shows_in_raw()
    {
        // R15: `s.Pointer`, `l.Pointer`, `string.Allocate`, `string.FromRaw` and `List<T>.FromRaw` inside a `raw` block, `raw-required`
        // outside it, and a list of a type that holds a counted reference is `counted-pointee`; the first and the third program hand
        // `FromRaw` memory from anywhere else, which the checker takes: a misuse of `raw` code (R15)
        Clean("s = \"ab\"\nraw {\n    p = s.Pointer\n    print(string.FromRaw(p, 2))\n}", grants: "raw");
        Clean("raw {\n    byte* p = string.Allocate(2)\n    p[0] = 104\n    p[1] = 105\n    print(string.FromRaw(p, 2))\n}", grants: "raw");
        Clean("xs = List<long>()\nraw {\n    p = xs.Pointer\n    ys = List<long>.FromRaw(p, 0)\n    print(ys.Count)\n}", grants: "raw");
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("s = \"ab\"\nprint(s.Pointer == null)"));
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("byte* p = null\nprint(string.FromRaw(p, 0))"));
        Assert.Equal([(ErrorIds.RawRequired, 1)], Errors("print(string.Allocate(2) == null)"));
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("xs = List<long>()\nprint(xs.Pointer == null)"));
        Assert.Equal([(ErrorIds.RawRequired, 2)], Errors("long* p = null\nys = List<long>.FromRaw(p, 0)\nprint(ys.Count)"));
        Assert.Equal([(ErrorIds.CountedPointee, 3)], Errors("xs = List<string>()\nraw {\n    print(xs.Pointer == null)\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.CountedPointee, 2)], Errors("raw {\n    xs = List<string>.FromRaw(Ptr<long>(64), 1)\n    print(xs.Count)\n}", grants: "raw"));
        // the reading on R14 with R15 (README): `void` has no size, so a list of its elements counts none, `type-mismatch` as `SizeOf<void>()`
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("raw {\n    xs = List<void>.FromRaw(Ptr<void>(64), 2)\n    print(xs.Count)\n}", grants: "raw"));

        // `List<T>.Allocate`, the room `List<T>.FromRaw` takes over, and both through `Bytes` (section 3, the owner, 2026-10-29)
        Clean("raw {\n    long* p = List<long>.Allocate(4)\n    ys = List<long>.FromRaw(p, 0)\n    print(ys.Count)\n}", grants: "raw");
        Clean("raw {\n    byte* p = Bytes.Allocate(2)\n    p[0] = 104\n    b = Bytes.FromRaw(p, 1)\n    print(b)\n}", grants: "raw");
        Assert.Equal([(ErrorIds.RawRequired, 1)], Errors("print(List<long>.Allocate(4) == null)"));
        Assert.Equal([(ErrorIds.RawRequired, 1)], Errors("print(Bytes.Allocate(4) == null)"));
        Assert.Equal([(ErrorIds.CountedPointee, 2)], Errors("raw {\n    print(List<string>.Allocate(1) == null)\n}", grants: "raw"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("raw {\n    print(List<void>.Allocate(1) == null)\n}", grants: "raw"));
    }

    [Fact]
    public void A_C_function_is_declared_with_the_native_grant_and_called_in_raw()
    {
        // R16: a block needs `allow native` and a call of its functions a `raw` block, which needs `allow raw`; a declaration takes
        // defaults, `null` among them (F12), and its call named arguments; a block names its library after `in`
        Clean("extern \"C\" {\n    int abs(int n)\n}\n\nraw {\n    print(abs(-3))\n}", grants: "raw native");
        Clean("extern \"C\" {\n    long write(int fd, byte* buf = null, long n = 0)\n}\n\nraw {\n    print(write(1, n: 2))\n}", grants: "raw native");
        Clean("extern \"C\" in \"m\" {\n    double cos(double x)\n}\n\nprint(1)", grants: "native");
        Assert.Equal([(ErrorIds.NativeNotAllowed, 1)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.RawRequired, 5)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nprint(abs(-3))", grants: "raw native"));
        Assert.Equal([(ErrorIds.RawNotAllowed, 5)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nraw {\n    print(abs(-3))\n}", grants: "native"));
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nraw {\n    print(abs(\"x\"))\n}", grants: "raw native"));
        // a type that cannot cross to C, a `mut` parameter, and an argument in the place of `...` that C would widen are `native-type`
        Assert.Equal([(ErrorIds.NativeType, 2)], Errors("extern \"C\" {\n    int f(string s)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.NativeType, 2)], Errors("extern \"C\" {\n    int f(mut int s)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.NativeType, 2)], Errors("extern \"C\" {\n    int f(mut long* p)\n}\n\nmut long* q = null\nraw {\n    print(f(mut q))\n    print(f(q))\n}", grants: "raw native"));
        Assert.Equal([(ErrorIds.NativeType, 6), (ErrorIds.NativeType, 6)], Errors("extern \"C\" {\n    int printf(byte* f, ...)\n}\n\nraw {\n    print(printf(null, 1, true, 2.5f))\n}", grants: "raw native"));
        // a function of the package's own in the C calling convention is called with no `raw` block and needs `allow native`
        Clean("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nprint(Twice(4))", grants: "native");
        Assert.Equal([(ErrorIds.NativeNotAllowed, 1)], Errors("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nprint(Twice(4))"));
        // after a grant's error, what R12 and R16 leave open in the declaration is not read and says nothing more (E1)
        Assert.Equal([(ErrorIds.NativeNotAllowed, 1)], Errors("extern \"C\" long Len(string s) {\n    return 1\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.NakedNotAllowed, 1)], Errors("naked void F<T>() {\n    asm(\"ret\")\n}\n\nprint(1)"));
        // what no rule says crosses to C is not read
        Assert.Equal(["2: a `decimal` in a C declaration, which no rule says crosses to C (R16)"], NotSupported("extern \"C\" {\n    int f(decimal d)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal(["1: a type that cannot cross to C in a function of the C calling convention (R12, R16)"], NotSupported("extern \"C\" long Len(string s) {\n    return 1\n}\n\nprint(Len(\"a\"))", grants: "native"));
    }

    [Fact]
    public void A_C_declaration_whose_name_is_taken_is_redeclared_at_the_second()
    {
        // R16 with V9: in either order, in one block and across two, against a type and a built-in; the body of the other function is
        // checked all the same
        Assert.Equal([(ErrorIds.Redeclared, 5)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nint abs(int n) => n", grants: "native"));
        Assert.Equal([(ErrorIds.Redeclared, 6)], Errors("long abs(long n) {\n    return n\n}\n\nextern \"C\" {\n    int abs(int n)\n}\n\nprint(abs(1))", grants: "native"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("extern \"C\" {\n    int abs(int n)\n    long abs(long n)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.Redeclared, 6)], Errors("extern \"C\" {\n    int abs(int n)\n}\n\nextern \"C\" {\n    long abs(long n)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("extern \"C\" {\n    int print(int n)\n}\n\nprint(1)", grants: "native"));
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("data Point(int X)\n\nextern \"C\" {\n    int Point(int n)\n}\n\nprint(Point(1).X)", grants: "native"));
        Assert.Equal([(ErrorIds.UnknownName, 2), (ErrorIds.Redeclared, 6)], Errors("long abs(long n) {\n    return m\n}\n\nextern \"C\" {\n    int abs(int n)\n}", grants: "native"));
    }

    [Fact]
    public void A_value_of_a_C_function_type_is_the_name_of_a_C_function()
    {
        // R17: the type stands where a pointer stands, without a grant; its value is the name of a function of the C calling convention,
        // the package's own or a declared one, and a call through it stands in a `raw` block; a lambda or a Kurz function is `type-mismatch`
        Clean("void Run(extern \"C\" (long) => long f) {\n}\n\nprint(1)");
        Clean("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nextern \"C\" (long) => long f = Twice\nraw {\n    print(f(4))\n}", grants: "raw native");
        Clean("extern \"C\" {\n    int abs(int n)\n}\n\nextern \"C\" (int) => int f = abs\nraw {\n    print(f(-3))\n}", grants: "raw native");
        Clean("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nvoid Run(extern \"C\" (long) => long f) {\n}\n\nRun(Twice)", grants: "native");
        Assert.Equal([(ErrorIds.RawRequired, 6)], Errors("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\nextern \"C\" (long) => long f = Twice\nprint(f(4))", grants: "native"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors("extern \"C\" long Twice(long x) {\n    return x * 2\n}\n\n(extern \"C\" (long) => long)? Pick() => Twice\n\nf = Pick()\nraw {\n    print(f(4))\n}", grants: "raw native")); // N2: its nullable form is called with no check (R17)
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("void Run(extern \"C\" (long) => long f) {\n}\n\nRun((long x) => x * 2)", grants: "native"));
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("long Twice(long x) => x * 2\n\nvoid Run(extern \"C\" (long) => long f) {\n}\n\nRun(Twice)", grants: "native"));
        Assert.Equal(["1: a data type in C's layout, `extern \"C\" data` (R17)"], NotSupported("extern \"C\" data Point(int X, int Y)\nprint(Point(1, 2).X)", grants: "native"));
    }

    // ---- enums (D12, D18, D20) ------------------------------------------------------------------

    [Theory]
    [InlineData("enum Plan { Free = 1.5, Pro = 2 }\n\nprint(Plan.Pro)", "type-mismatch", 1)] // a constant of another type: T1's id (section 4, an assumption there)
    [InlineData("enum Plan { Free = 1u, Pro = 2 }\n\nprint(Plan.Pro)", "sign-mix", 1)]
    [InlineData("int One() {\n    return 1\n}\n\nenum Plan { Free = One(), Pro = 2 }\n\nprint(Plan.Pro)", "enum-number", 5)] // no constant
    [InlineData("enum Plan { Free, Pro }\n\nprint(Plan.From(1))", "enum-number", 3)]
    [InlineData("enum Plan { Free, Pro }\n\nprint(Plan.Free >= Plan.Pro)", "enum-number", 3)]
    [InlineData("enum Plan { Free = 1, Pro = 2 }\n\nprint(Plan(2))", "syntax", 3)]
    [InlineData("enum Plan { Free, Pro }\n\nprint(Plan)", "syntax", 3)] // the reading on E4 (compiler/README.md)
    [InlineData("enum Plan { Free = 1, Pro = 2 }\n\nf = Plan.From\nprint(1)", "syntax", 3)] // the reading on E4
    [InlineData("extern \"C\" enum Plan { Free, Pro }\n\nprint(Plan.Free)", "syntax", 1)] // the reading on E4
    [InlineData("enum Plan { Free, Pro }\n\nprint(Plan.Gold)", "unknown-name", 3)]
    [InlineData("enum Plan { Free, Pro }\n\nprint(Plan.Free == 0)", "type-mismatch", 3)] // a value is not an integer (D12)
    [InlineData("enum Plan { Free, Pro }\nenum Tier { Free, Pro }\n\nprint(Plan.Free == Tier.Free)", "type-mismatch", 4)]
    [InlineData("enum Plan { Free, Pro }\n\nmatch Plan.Pro {\n    Plan.Free => print(1)\n    Plan.Free => print(2)\n    Plan.Pro => print(3)\n}", "unreachable-arm", 5)]
    [InlineData("enum Plan { Free, Pro }\n\nmatch Plan.Pro {\n    Plan p => print(p)\n    Plan.Free => print(2)\n}", "unreachable-arm", 5)]
    [InlineData("enum Plan { Free, Pro }\n\nmatch Plan.Pro {\n    Plan.Free => print(1)\n    Plan.Pro => print(2)\n    else => print(3)\n}", "unreachable-arm", 6)]
    [InlineData("enum Plan { Free = 1, Pro = 2 }\n\nvoid Show(int n) {\n    match Plan.From(n) {\n        Plan.Free => print(1)\n        Invalid => print(0)\n    }\n}\n\nShow(1)", "match-not-exhaustive", 4)]
    [InlineData("enum Plan { Free, Pro }\n\nextern \"C\" {\n    int abs(Plan p)\n}\n\nprint(1)", "native-type", 4)] // its layout is the compiler's (R16)
    public void An_enum_shape_the_rules_do_not_give_is_its_one_error(string program, string id, int line)
    {
        Assert.Equal([(id, line)], Errors(program, grants: "native"));
    }

    [Fact]
    public void An_enum_whose_declaration_was_reported_carries_no_second_error()
    {
        // E1 with D20: the numbers, `From` and an order of a declaration that broke D20 carry nothing more
        Assert.Equal([(ErrorIds.EnumNumber, 1)], Errors("enum Plan { Free = 1, Pro = 1 }\nprint(Plan.Pro.Number)\nprint(Plan.From(1))\nprint(Plan.Free < Plan.Pro)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("enum Plan { Free, Pro, Free }\nprint(Plan.Free)\nprint(Plan.Pro)"));
    }

    [Fact]
    public void A_match_on_an_enum_without_values_takes_no_arm_and_the_error_of_one_says_why()
    {
        // D12: no value reaches the arm of the type or `else`, as Rust 1.82 warns of either that it matches no values; with no arm above
        // it, the text names the `match` without arms and not "the arms above"
        Clean("enum Never {}\n\nvoid Show(Never n) {\n    match n {\n    }\n}\n\nprint(1)");
        foreach (var arm in new[] { "Never x => print(x)", "else => print(1)" })
        {
            var error = Assert.Single(Check($"enum Never {{}}\n\nvoid Show(Never n) {{\n    match n {{\n        {arm}\n    }}\n}}\n\nprint(1)").Diagnostics.Items);
            Assert.Equal((ErrorIds.UnreachableArm, 5), (error.Id, error.Line));
            Assert.Contains("a `match` with no arms covers it", error.Message);
        }

        // in a union the enum without values is one case of several, which a `match` with no arms does not cover
        var inUnion = Assert.Single(Check("enum Never {}\n\nvoid Show(Never | int n) {\n    match n {\n        Never x => print(x)\n        int i => print(i)\n    }\n}\n\nprint(1)").Diagnostics.Items);
        Assert.Equal((ErrorIds.UnreachableArm, 5), (inUnion.Id, inUnion.Line));
        Assert.DoesNotContain("no arms", inUnion.Message);

        // an enum with values keeps the texts of the arms above
        Assert.Contains("the arms above", Assert.Single(Check("enum Plan { Free }\n\nmatch Plan.Free {\n    Plan.Free => print(1)\n    Plan p => print(p)\n}").Diagnostics.Items).Message);
        Assert.Contains("after arms that cover every case", Assert.Single(Check("enum Plan { Free }\n\nmatch Plan.Free {\n    Plan.Free => print(1)\n    else => print(2)\n}").Diagnostics.Items).Message);
    }

    private const string PickOfTwo = "int | string Pick(int n) {\n    if n > 0 {\n        return n\n    }\n\n    return \"none\"\n}\n\n";

    private const string PickOfThree = "int | string | bool Pick(int n) {\n    if n > 0 {\n        return n\n    }\n\n    if n < 0 {\n        return true\n    }\n\n    return \"none\"\n}\n\n";

    [Fact]
    public void The_name_of_else_has_the_cases_no_arm_before_it_took()
    {
        // C9 and O5: `else v` binds the cases no arm before it took, one case being that case, as an arm's `int i` binds its case (section 5,
        // the owner, 2026-12-02, issue 706, comment 7353285204, Q1 and Q2): `v + 1` reads an `int`, and a `match` over `v` lists its cases
        // alone; with no arm before it, the subject's whole type, whose `v + 1` is an error
        Assert.Equal("int", TypeOf(PickOfTwo + "x = match Pick(1) {\n    string => 0\n    else v => v + 1\n}\nprint(x)", "x"));
        Clean(PickOfThree + "mut x = 0\nmatch Pick(1) {\n    bool => print(0)\n    else v => {\n        x = match v {\n            int i => i\n            string => 1\n        }\n    }\n}\nprint(x)");
        Assert.Equal("int | string", TypeOf(PickOfTwo + "x = match Pick(1) {\n    else v => v\n}\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(PickOfTwo + "x = match Pick(1) {\n    else v => v + 1\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 17)], Errors(PickOfThree + "mut x = 0\nmatch Pick(1) {\n    string => print(0)\n    else v => {\n        x = match v {\n            int i => i\n        }\n    }\n}\nprint(x)"));

        // over a `T?`, after the `null` arm the name is not null, as every arm after it knows (N3; assumed: Q8 of the product pass, comment
        // 7353272790), and before it the name is the nullable type
        const string say = "void Say(string t) {\n    print(t)\n}\n\n";
        Clean(say + "void Show(string? s) {\n    match s {\n        null => print(0)\n        else v => Say(v)\n    }\n}\n\nShow(\"a\")");
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(say + "void Show(string? s) {\n    match s {\n        else v => Say(v)\n    }\n}\n\nShow(\"a\")"));

        // in a postfix `else`, the cases no arm before it handled (Q2)
        const string find = "data NotFound\ndata Denied(string Who)\n\nint Len(Denied d) => 1\n\nint | NotFound | Denied Find(int id) {\n    if id == 1 {\n        return NotFound\n    }\n\n    return Denied(\"Ann\")\n}\n\n";
        Assert.Equal("int", TypeOf(find + "x = Find(1) else {\n    NotFound => 0\n    else v => Len(v)\n}\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.TypeMismatch, 15)], Errors(find + "x = Find(1) else {\n    else v => Len(v)\n}\nprint(x)"));
    }

    [Fact]
    public void The_name_of_else_is_refused_where_it_takes_void_and_no_case_is_left()
    {
        // C9 with O10: a `void` among the cases left holds no value for a name, `syntax` at the arm, as a call with a `void` success used as
        // a value is (section 5, the owner, 2026-12-02, issue 706, comment 7353285204, Q7), the name an error that a read of it does not
        // report again (E1); a bare `else` takes such cases
        const string remove = "data NotFound\n\nvoid | NotFound Remove(int id) {\n    if id == 1 {\n        return\n    }\n\n    return NotFound\n}\n\n";
        Assert.Equal([(ErrorIds.Syntax, 13)], Errors(remove + "match Remove(1) {\n    NotFound => print(0)\n    else v => print(v)\n}"));
        Assert.Contains("`void` case", ErrorText(remove + "match Remove(1) {\n    NotFound => print(0)\n    else v => print(v)\n}"));
        Clean(remove + "match Remove(1) {\n    NotFound => print(0)\n    else => print(1)\n}");

        // no case left: the arm is `unreachable-arm`, as a bare `else` there is (C4; assumed: Q5 of comment 7353272790), and the name reports
        // nothing more; a call that does not type leaves the name unknown, with the call's one error (E1)
        Assert.Equal([(ErrorIds.UnreachableArm, 12)], Errors(PickOfTwo + "match Pick(1) {\n    int i => print(i)\n    string s => print(s)\n    else v => print(v)\n}"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("x = Nope() else {\n    else v => v\n}"));
    }

    [Fact]
    public void A_declaration_of_a_built_in_data_type_names_the_rule_that_declares_it()
    {
        // V9 with D18, T15, S1, X7 and H7: no line of the file declares the type, so the error names the rule that does; the corpus pins the
        // id and the line (E2), and this the rule the text names
        foreach (var (text, rule) in new[]
        {
            ("data Invalid", "(D18, V9)"), ("data InvalidUtf8(int At)", "(T15, V9)"), ("data IoError(int Code)", "(S1, V9)"), ("enum IoKind { Lost }", "(S1, V9)"),
            ("data ParseError(int At)", "(X7, V9)"), ("enum ParseKind { Lost }", "(X7, V9)"), ("data HexError(int At)", "(H7, V9)"), ("enum HexKind { Lost }", "(H7, V9)"),
        })
        {
            var error = Assert.Single(Check(text).Diagnostics.Items);
            Assert.Equal((ErrorIds.Redeclared, 1), (error.Id, error.Line));
            Assert.EndsWith(rule, error.Message, StringComparison.Ordinal);
        }

        // a name the file declares twice names V9 alone
        Assert.EndsWith("(V9)", Assert.Single(Check("data Rejected\ndata Rejected").Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    // ---- the types of std/ every file sees (chapter 16) ------------------------------------------------

    /// <summary>The runtime and <c>std/</c> checked once, for the tests that read the types of the prelude from <c>std/</c>'s checker (W1).</summary>
    private static readonly Lazy<CheckedRuntime> StdRuntime = new(() => Builder.CheckRuntime(Target.Linux));

    /// <summary>The checker's reading of a program that sees the types of <c>std/</c> the prelude names, as a build reads it.</summary>
    private static (DiagnosticBag Diagnostics, Checker Checker) CheckSeeingStd(string program, CheckedRuntime? runtime = null, string grants = "")
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        Assert.Empty(diagnostics.Items);
        return (diagnostics, Checker.Check(tree, diagnostics, grants.Split(' ', StringSplitOptions.RemoveEmptyEntries), (runtime ?? StdRuntime.Value).StdChecker));
    }

    [Fact]
    public void A_type_of_std_that_the_prelude_names_is_std_s_own_in_the_file()
    {
        // W1: the file reads the symbols std/'s checker made, so that a value of one is of the same type in the file and in std/
        var runtime = StdRuntime.Value;
        var stdError = runtime.StdChecker.Model.DataTypeOf(runtime.Std.Statements.OfType<TypeDeclaration>().Single(t => t.Name == "HttpError"));
        var (diagnostics, checker) = CheckSeeingStd("e = HttpError(HttpKind.Protocol, \"no request line\")\nk = e.Kind\nprint(e.Detail)\nprint(k)\nprint(\"{e.Kind}: {e.Detail}\")\n");
        Assert.Empty(diagnostics.Items);
        Assert.Same(stdError, Assert.IsType<DataType>(checker.TopLevelVariables["e"]).Symbol);
        Assert.Same(Assert.IsType<EnumType>(stdError.Fields[0].Type).Symbol, Assert.IsType<EnumType>(checker.TopLevelVariables["k"]).Symbol);

        // the positive control: a checker given no std/ sees neither name
        Assert.Equal([(ErrorIds.UnknownName, 1), (ErrorIds.UnknownName, 1)], Errors("e = HttpError(HttpKind.Protocol, \"x\")"));
    }

    [Fact]
    public void A_class_of_std_that_the_prelude_names_is_std_s_own_in_the_file()
    {
        // W1, W4: a class of std/ on the list is the symbol std/'s checker made, its methods the ones std/ checked
        var runtime = StdRuntime.Value;
        var stdHeaders = runtime.StdChecker.Model.ClassOf(runtime.Std.Statements.OfType<TypeDeclaration>().Single(t => t.Name == "HttpHeaders"));
        var (diagnostics, checker) = CheckSeeingStd("void | HttpError Fill(HttpHeaders headers) {\n    headers.Add(\"Host\", \"a\")\n    headers.Set(\"Host\", \"b\")\n}\n\nh = HttpHeaders()\nFill(h) else {\n    HttpError e => print(e.Detail)\n}\nv = h.Get(\"host\")\nall = h.GetAll(\"HOST\")\nh.Remove(\"Host\")\nprint(v ?? \"\")\nprint(all)\n");
        Assert.Empty(diagnostics.Items);
        Assert.Same(stdHeaders, Assert.IsType<ClassType>(checker.TopLevelVariables["h"]).Symbol);
        Assert.Equal(new ListType(Types.String), checker.TopLevelVariables["all"]);

        // the positive control: a checker given no std/ does not see the class
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("h = HttpHeaders()"));
    }

    [Fact]
    public void A_type_every_file_sees_is_one_symbol_in_std_and_in_the_file()
    {
        // W1 with S1: `HttpRequest.Read` gives std/'s `IoError`, and the file's `IoError` is that symbol, so that a match names it as a
        // case and a function of the file that gives `IoError` passes it on (O2); two symbols of one name would be an unlisted case
        // and a type the function does not give
        var (diagnostics, _) = CheckSeeingStd("""
            void | IoError | HttpError Show(TcpStream s) {
                r = HttpRequest.Read(s)
                print(r.Method)
            }

            void Each(TcpStream s) {
                match HttpRequest.Read(s) {
                    HttpRequest r => print(r.Path)
                    IoError e => print(e.Kind)
                    HttpError e => print(e.Detail)
                }
            }

            print(IoError(IoKind.Other, 9, "").Code)
            """);
        Assert.Empty(diagnostics.Items);
    }

    [Fact]
    public void A_class_of_std_that_the_prelude_names_is_no_base_of_a_class_of_the_file()
    {
        // K6 with W1: std/'s checker judged the class with no class derived from it, so a class of the file that names it after `:` is
        // not supported, and std/'s symbol is left as it is
        var runtime = StdRuntime.Value;
        var stdHeaders = runtime.StdChecker.Model.ClassOf(runtime.Std.Statements.OfType<TypeDeclaration>().Single(t => t.Name == "HttpHeaders"));
        var (diagnostics, _) = CheckSeeingStd("class Mine : HttpHeaders {\n    pub int Size() => 1\n}\n\nprint(Mine().Size())\n");
        Assert.DoesNotContain(diagnostics.Items, d => d.IsError);
        Assert.Equal(["1: `HttpHeaders` after `:`, a class of `std/` the prelude brings into the file (K6, W1)"], diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}"));
        Assert.False(stdHeaders.Derived);

        // the positive control: a class of the file after `:` is read, with std/ seen
        var (own, _) = CheckSeeingStd("class Headers {\n    pub int Size() => 0\n}\nclass Mine : Headers {\n    pub int Count() => 1\n}\n\nprint(Mine().Count())\n");
        Assert.Empty(own.Items);
    }

    [Fact]
    public void A_class_of_the_file_may_hold_a_class_of_std_in_its_fields()
    {
        // R2 with W1: the cycle rule walks the fields of the file's classes, and a class of std/ the prelude names is no class of the
        // file: a field that holds one, `mut` or not, in a list or a nullable type, is no ring, and the walk passes over it
        var (diagnostics, _) = CheckSeeingStd("class Message(mut HttpHeaders Headers, List<HttpHeaders> Parts, HttpHeaders? Trailer)\n\nm = Message(HttpHeaders(), List<HttpHeaders>(), null)\nprint(m.Headers.Get(\"Host\") ?? \"none\")\n");
        Assert.Empty(diagnostics.Items);

        // the positive control: a ring of the file's own classes beside such a field is still one
        var (ring, _) = CheckSeeingStd("class Node(mut HttpHeaders Headers, mut Node? Next)\n\nprint(Node(HttpHeaders(), null).Next == null)\n");
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], ring.Items.Select(d => (d.Id, d.Line)));
    }

    [Theory]
    [InlineData("h = HttpHeaders()\nprint(h.names)\n")]
    [InlineData("print(1)\nprint(HttpHeaders.SameName(\"a\", \"A\"))\n")]
    public void A_member_of_a_class_of_std_without_pub_is_private_to_it(string program)
    {
        // W1 with F9: the file sees the class, and a member std/ declares without `pub` stays inside it,
        // a field (the first row) as a method (the second)
        var error = Assert.Single(CheckSeeingStd(program).Diagnostics.Items);
        Assert.Equal((ErrorIds.NotVisible, 2), (error.Id, error.Line));
    }

    [Theory]
    [InlineData("h = HttpHeaders()\nh.Add(\"Host\", \"a\")\n")]
    [InlineData("h = HttpHeaders()\nh.Set(\"Host\", \"a\")\n")]
    public void Add_and_Set_of_HttpHeaders_give_an_HttpError_that_top_level_code_handles(string program)
    {
        // W4, O9: `Add` and `Set` give `void | HttpError`, whose case top-level code has no caller to pass to
        var error = Assert.Single(CheckSeeingStd(program).Diagnostics.Items);
        Assert.Equal((ErrorIds.UnlistedCase, 2), (error.Id, error.Line));

        // the positive control: the same call with an `else` that handles the case
        Assert.Empty(CheckSeeingStd(program.TrimEnd('\n') + " else {\n    HttpError e => print(e.Detail)\n}\n").Diagnostics.Items);
    }

    [Fact]
    public void A_data_type_that_names_a_class_of_std_as_its_base_is_not_supported()
    {
        // D6 with W1: a data type's base is a data type, and `HttpHeaders` is a class of std/ that every file sees
        var refused = Assert.Single(CheckSeeingStd("data D(int X) : HttpHeaders\n\nprint(D(1).X)\n").Diagnostics.Items);
        Assert.Equal((true, 1, "a class a data type names (chapter 7)"), (refused.IsNotSupported, refused.Line, refused.Message));
    }

    [Theory]
    [InlineData("h = HttpHeaders()\nprint(h.names.Count)\n", "a field is visible outside that folder with `pub` (F9)")]
    [InlineData("print(1)\nprint(HttpHeaders.SameName(\"a\", \"A\"))\n", "a method is visible outside that folder with `pub` (F9)")]
    [InlineData("print(1)\nprint(HttpHeaders.Most)\n", "a field is visible outside that folder with `pub` (F9)")]
    [InlineData("h = HttpHeaders()\nprint(h.Size)\n", "a property is visible outside that folder with `pub` (F9)")]
    public void An_internal_member_of_a_class_of_std_is_visible_to_std_and_to_no_file(string program, string end)
    {
        // F9 with W1: a member std/ marks `internal`, a field, a `static` method, a `static` field and a property (K7), is visible to std/'s
        // own files, here a class beside HttpHeaders that reads the fields and the property and calls the method, which the edited std/
        // checks clean (Edited holds it to no error), and to no file of a program, which is another folder (the owner, 2026-11-03)
        var runtime = ListTests.Edited(
            ("std/std.kz", "    mut List<string> names = List<string>()", "    internal mut List<string> names = List<string>()"),
            ("std/std.kz", "    static bool SameName(string a, string b)", "    internal static bool SameName(string a, string b)"),
            ("std/std.kz", "pub class HttpHeaders {", "pub class HeadersProbe {\n    pub static bool Same(HttpHeaders h) => h.names.Count < HttpHeaders.Most && h.Size < HttpHeaders.Most && HttpHeaders.SameName(\"a\", \"A\")\n}\n\npub class HttpHeaders {\n    internal static int Most = 100\n    internal int Size => names.Count"));
        var error = Assert.Single(CheckSeeingStd(program, runtime).Diagnostics.Items);
        Assert.Equal((ErrorIds.NotVisible, 2), (error.Id, error.Line));
        Assert.Contains("is `internal` to the folder that declares its class", error.Message);
        Assert.EndsWith(end, error.Message);
    }

    [Theory]
    [InlineData("pub data HttpError(", "e = HttpError(HttpKind.Protocol, \"x\")\nprint(e.Detail)\n", "print(HttpKind.Protocol)\n")]
    [InlineData("pub enum HttpKind {", "print(HttpKind.Protocol)\n", "string Detail(HttpError e) => e.Detail\n\nprint(1)\n")]
    [InlineData("pub class HttpHeaders {", "h = HttpHeaders()\nprint(h.Get(\"a\") ?? \"\")\n", "print(HttpKind.Protocol)\n")]
    public void A_name_of_the_prelude_that_std_does_not_declare_pub_is_seen_by_no_file(string declaration, string uses, string other)
    {
        // W1 with F9: a type of std/ without `pub` is private to its folder, so the list does not bring it in; the other stays seen
        var runtime = ListTests.Edited(("std/std.kz", declaration, declaration["pub ".Length..]));
        Assert.Contains((ErrorIds.UnknownName, 1), CheckSeeingStd(uses, runtime).Diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Empty(CheckSeeingStd(uses).Diagnostics.Items); // the positive control: `pub` in std/ as it stands
        Assert.Empty(CheckSeeingStd(other, runtime).Diagnostics.Items);
    }

    [Theory]
    [InlineData("data HttpError(int Code)", "`HttpError` is a data type of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("enum HttpKind { Lost }", "`HttpKind` is an enum of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("int Same<HttpError>(HttpError x) => 1", "`HttpError` is a data type of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("data Box<HttpKind>(HttpKind V)", "`HttpKind` is an enum of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("int HttpError() => 1", "`HttpError` is a data type of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("class HttpHeaders(int N)", "`HttpHeaders` is a class of `std/` every file sees, declared before the file's own types (W1, V9)")]
    [InlineData("int Same<HttpHeaders>(HttpHeaders x) => 1", "`HttpHeaders` is a class of `std/` every file sees, declared before the file's own types (W1, V9)")]
    public void A_file_s_own_declaration_of_a_type_of_the_prelude_is_redeclared_and_names_W1(string text, string message)
    {
        var error = Assert.Single(CheckSeeingStd(text).Diagnostics.Items);
        Assert.Equal((ErrorIds.Redeclared, 1, message), (error.Id, error.Line, error.Message));
        Assert.Empty(Check(text).Diagnostics.Items); // the positive control: without std/ the file's own type is the only one
    }

    [Theory]
    [InlineData("print(e)")]
    [InlineData("print(\"error: {e}\")")]
    [InlineData("print(string.Join(\", \", [e]))")]
    [InlineData("print([e])")]
    [InlineData("int | HttpError u = e\nprint(u)")]
    [InlineData("mut m = Map<string, HttpError>()\nm[\"a\"] = e\nprint(m)")]
    [InlineData("mut m = Map<HttpError, int>()\nm[e] = 1\nprint(m)")]
    [InlineData("print(Held(e))")]
    [InlineData("print(e.Text())")]
    [InlineData("print(\"{e.Text()}!\")")]
    [InlineData("string | IoError | HttpError o = e\nprint(o)")]
    [InlineData("HttpError? n = null\nprint(n)\nprint(e)")]
    [InlineData("print(List<HttpError>())\nprint(e)")]
    public void The_text_of_an_HttpError_is_taken_wherever_a_text_is(string use)
    {
        // W2 (the owner, 2026-11-02, Q15 (a)): `std/` declares the `Text()` of `HttpError` in its body (A5, D16), so its text, and the text
        // of a value that holds one, is taken as any other's, and a call of that `Text()` is a call of a method of a data type
        Assert.Empty(CheckSeeingStd($"data Held(HttpError Error)\n\ne = HttpError(HttpKind.Protocol, \"no request line\")\n{use}\n").Diagnostics.Items);
    }

    [Fact]
    public void A_data_type_of_the_file_may_derive_from_a_data_type_of_std_with_a_body()
    {
        // D6 with D16: a data type of the file derives from every data type of std/ with a body, `HttpError` and `RegexError` among
        // them, as from one of its own (the owner, 2026-11-12, issue 457, comment 6833680029, "Every one"), and overrides the `Text()`
        // of `HttpError`, which std/ declares `virtual` ("Yes, virtual")
        Assert.Empty(CheckSeeingStd("data Mine(int Code) : HttpError {\n    pub override string Text() => \"{Code} {Detail}\"\n}\ndata Deeper(int More) : Mine\ndata Bad(string Pattern) : RegexError\n\nprint(Deeper(HttpKind.Status, \"bad\", 3, 4))\nprint(Bad(RegexKind.Syntax, 1, \"(\"))\n").Diagnostics.Items);

        // the checker reads the body of std/'s base as a base's: the `Text()` of `RegexError` is not `virtual`, so an override of it is
        // `override-without-virtual`, and a `Text()` of a type derived from `HttpError` without `override` is `hides-member` (K7)
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 2)], CheckSeeingStd("data Bad : RegexError {\n    pub override string Text() => \"bad\"\n}\n").Diagnostics.Items.Select(d => (d.Id, d.Line)));
        Assert.Equal([(ErrorIds.HidesMember, 2)], CheckSeeingStd("data Mine : HttpError {\n    pub string Text() => \"mine\"\n}\n").Diagnostics.Items.Select(d => (d.Id, d.Line)));

        // and a field of the derived type's primary constructor named like a field of `HttpError` is `redeclared`, as below a base of the
        // file (V9, D16); the first program, whose fields take names of their own, is its positive control
        Assert.Equal([(ErrorIds.Redeclared, 1)], CheckSeeingStd("data Mine(string Kind) : HttpError\n\nprint(Mine(HttpKind.Status, \"a\", \"b\"))\n").Diagnostics.Items.Select(d => (d.Id, d.Line)));
    }

    // ---- files (chapter 13) --------------------------------------------------------------------------------

    [Fact]
    public void The_names_of_files_and_sockets_are_names_every_file_sees_with_the_functions_and_members_their_rules_give()
    {
        // S2, S8, S9 with V9: a file's own declaration of one is `redeclared`
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data File"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data Directory"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data TcpStream"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data TcpListener"));

        // V10: a function of `File` and a member of a file that no rule gives
        const string Program = "void | IoError Use() {\n    f = File.Open(\"a\")\n    f.Close()\n    File.Delete(\"a\")\n}\n\nUse() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors(Program.Replace("File.Delete", "File.Remove", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors(Program.Replace("f.Close()", "f.Flush()", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_listener_accepts_and_has_a_port_and_a_stream_reads_writes_and_closes_as_a_file()
    {
        // S9 with V10: the functions and the members of a listener and a stream, every other one `unknown-name`
        const string Program = "void | IoError Serve() {\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    int port = l.Port\n    s = l.Accept()\n    mut buffer = Bytes()\n    s.Read(mut buffer, port)\n    s.Write(buffer)\n    s.Close()\n    l.Close()\n    c = TcpStream.Connect(\"localhost:{port}\")\n    c.Close()\n}\n\nServe() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors(Program.Replace("TcpListener.Bind", "TcpListener.Listen", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors(Program.Replace("l.Accept()", "l.Read()", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 8)], Errors(Program.Replace("s.Close()", "s.Accept()", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 11)], Errors(Program.Replace("c.Close()", "print(c.Port)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 10)], Errors(Program.Replace("TcpStream.Connect(\"localhost:{port}\")", "TcpStream.Connect(port)", StringComparison.Ordinal))); // F13: it fits neither form of `Connect`, the address alone nor the address and a time (S9)
    }

    [Fact]
    public void A_file_and_a_stream_seek_to_a_long_and_a_listener_does_not()
    {
        // S27: a file's and a stream's `Seek` take an offset that is a `long`, an `int` widened to it; a listener has no `Seek`, and an
        // offset of another type, a `string`, is `type-mismatch` against the `long` of `Seek`'s one form
        const string Program = "void | IoError Moved() {\n    f = File.Open(\"a\")\n    long at = 3\n    f.Seek(at)\n    f.Seek(1)\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    c = TcpStream.Connect(\"127.0.0.1:{l.Port}\")\n    c.Seek(0)\n}\n\nMoved() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.UnknownName, 9)], Errors(Program.Replace("c.Seek(0)", "c.Close()\n    l.Seek(0)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(Program.Replace("f.Seek(1)", "f.Seek(\"1\")", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_stream_sets_the_time_of_its_reads_and_writes_and_connect_has_a_second_form_with_a_time()
    {
        // S9: a stream's setters take a `duration?`, `null` for no bound, and `Connect`'s second form a `duration`; a listener and a file have
        // no read or write setter, and a time of another type, or `null` in the second form of `Connect`, fits no form
        const string Program = "void | IoError Bound() {\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    c = TcpStream.Connect(\"127.0.0.1:{l.Port}\", 2s)\n    c.SetReadTimeout(50ms)\n    c.SetWriteTimeout(null)\n    c.SetReadTimeout(timeout: 1s)\n    f = File.Open(\"a\")\n    f.Close()\n}\n\nBound() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors(Program.Replace("c.SetReadTimeout(50ms)", "l.SetReadTimeout(50ms)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors(Program.Replace("c.SetWriteTimeout(null)", "l.SetWriteTimeout(null)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 8)], Errors(Program.Replace("f.Close()", "f.SetReadTimeout(1s)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors(Program.Replace("c.SetReadTimeout(50ms)", "c.SetReadTimeout(50)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors(Program.Replace(", 2s)", ", null)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 3)], Errors(Program.Replace(", 2s)", ", 2s, 1)", StringComparison.Ordinal)));

        // M7: a setter's time that changes the stream it is set on is `changed-while-held`, as a read's count is
        const string Held = "duration Swap(mut TcpStream s, TcpStream other) {\n    s = other\n    return 1s\n}\n\nvoid | IoError Use() {\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    mut s = TcpStream.Connect(\"127.0.0.1:{l.Port}\")\n    t = TcpStream.Connect(\"127.0.0.1:{l.Port}\")\n    s.SetReadTimeout(Swap(mut s, t))\n}\n\nUse() else {\n    IoError e => print(e)\n}";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors(Held));
        Clean(Held.Replace("    s.SetReadTimeout(Swap(mut s, t))", "    d = Swap(mut s, t)\n    s.SetReadTimeout(d)", StringComparison.Ordinal)); // the positive control

        // F13: the misfit names both forms of `Connect`, each with why it does not fit
        var (diagnostics, _) = Check(Program.Replace("TcpStream.Connect(\"127.0.0.1:{l.Port}\", 2s)", "TcpStream.Connect(l.Port)", StringComparison.Ordinal));
        var misfit = Assert.Single(diagnostics.Items, d => d.Id == ErrorIds.ArgumentMismatch);
        Assert.Equal(3, misfit.Line);
        Assert.StartsWith("the call fits none of the forms of `Connect` (F13):", misfit.Message, StringComparison.Ordinal);
        Assert.Contains(" Connect(string address)`: ", misfit.Message, StringComparison.Ordinal);
        Assert.Contains(" Connect(string address, duration timeout)`: ", misfit.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_listener_sets_the_time_of_its_accept_and_a_stream_and_a_file_have_no_such_setter()
    {
        // S9: a listener's `SetAcceptTimeout` takes a `duration?`, `null` for no bound, as the stream's setters do; a stream and a file have
        // none, and a time of another type fits no form
        const string Program = "void | IoError Wait() {\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    l.SetAcceptTimeout(50ms)\n    l.SetAcceptTimeout(null)\n    c = TcpStream.Connect(\"127.0.0.1:{l.Port}\")\n    c.Close()\n    f = File.Open(\"a\")\n    f.Close()\n}\n\nWait() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.UnknownName, 6)], Errors(Program.Replace("c.Close()", "c.SetAcceptTimeout(1s)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 8)], Errors(Program.Replace("f.Close()", "f.SetAcceptTimeout(1s)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors(Program.Replace("l.SetAcceptTimeout(50ms)", "l.SetAcceptTimeout(50)", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_stream_ends_its_writes_and_a_listener_and_a_file_have_no_such_call()
    {
        // S9: a stream's `ShutdownWrite()` takes no argument and gives `void | IoError`, which its function passes on; a listener and a
        // file have none
        const string Program = "void | IoError Half() {\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    c = TcpStream.Connect(\"127.0.0.1:{l.Port}\")\n    c.ShutdownWrite()\n    f = File.Open(\"a\")\n    f.Close()\n}\n\nHalf() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors(Program.Replace("c.ShutdownWrite()", "l.ShutdownWrite()\n    c.Close()", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UnknownName, 6)], Errors(Program.Replace("f.Close()", "f.ShutdownWrite()", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 4)], Errors(Program.Replace("c.ShutdownWrite()", "c.ShutdownWrite(1)", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors(Program.Replace("c.ShutdownWrite()", "n = c.ShutdownWrite()\n    print(n)", StringComparison.Ordinal))); // O10: its success is `void`
    }

    [Fact]
    public void A_read_takes_its_list_as_mut_and_clear_changes_a_mut_list()
    {
        // S3 with M7: the list a read adds to is a `mut` argument, written so at the call
        const string Program = "void | IoError Use() {\n    f = File.Open(\"a\")\n    mut buffer = Bytes()\n    print(f.Read(mut buffer, 4))\n}\n\nUse() else {\n    IoError e => print(e)\n}";
        Clean(Program); // the positive control
        Assert.Equal([(ErrorIds.MutAtCall, 4)], Errors(Program.Replace("mut buffer, 4", "buffer, 4", StringComparison.Ordinal)));

        // M9 with M5: `Clear` changes the list it is called on
        Clean("mut xs = List<int>()\nxs.Clear()\nprint(xs.Count)");
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("xs = List<int>()\nxs.Clear()\nprint(xs.Count)"));
    }

    [Fact]
    public void An_enum_value_is_a_constant_and_a_copied_value()
    {
        // F12 with D12: a default can be a value of an enum (section 4, an assumption there)
        Clean("enum Plan { Free, Pro }\n\nvoid Show(Plan p = Plan.Pro) {\n    print(p)\n}\n\nShow()");

        // M7: a read of an enum value that a `mut` argument changes in the same expression is a copy, as a number's is; a string's is the error
        const string Program = "data Two(T A, int B)\n\nint Change(mut T p) {\n    p = V\n    return 1\n}\n\nmut q = W\nprint(Two(q, Change(mut q)))";
        Clean("enum Plan { Free, Pro }\n" + Program.Replace("T ", "Plan ", StringComparison.Ordinal).Replace("V", "Plan.Pro", StringComparison.Ordinal).Replace("W", "Plan.Free", StringComparison.Ordinal));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(Program.Replace("T ", "string ", StringComparison.Ordinal).Replace("V", "\"b\"", StringComparison.Ordinal).Replace("W", "\"a\"", StringComparison.Ordinal)));
    }

    // ---- flags (D13, D17, D19) ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("flags Access { Read, Write }\n\nprint(Access)", "syntax", 3)] // a type's name is no value, as an enum's (E4)
    [InlineData("flags Access { Read, Write }\n\nprint(Access(1))", "syntax", 3)] // D19: the set of a number is `From`
    [InlineData("flags Access { Read, Write }\n\nf = Access.From\nprint(1)", "syntax", 3)]
    [InlineData("extern \"C\" flags Access { Read, Write }\n\nprint(Access.Read)", "syntax", 1)]
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Run)", "unknown-name", 3)]
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Parse(1))", "unknown-name", 3)]
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Read == 1)", "type-mismatch", 3)] // a set is not an integer (D13, the owner, 2026-11-11, issue 452; its number is `Number`, D19)
    [InlineData("flags Access { Read, Write }\nflags Mode { Read, Write }\n\nprint(Access.Read == Mode.Read)", "type-mismatch", 4)] // `==` across two flags types is `type-mismatch` (D13, the owner, 2026-11-11, issue 452)
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Read < Access.Write)", "type-mismatch", 3)] // sets have no order (D13, the owner, 2026-11-11, issue 452)
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Read >= Access.Write)", "type-mismatch", 3)]
    [InlineData("flags Access { Read, Write }\n\nmut xs = [1]\nxs.SortBy(x => Access.Read)", "type-mismatch", 4)] // nor does a sort by a set (X8)
    [InlineData("flags Access { Read, Write }\nflags Mode { Read, Write }\n\nprint(Access.Read | Mode.Read)", "type-mismatch", 4)] // D17 combines sets of one type
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Read | 1)", "type-mismatch", 3)]
    [InlineData("flags Access { Read, Write }\n\nprint(Access.Read.Has(1))", "type-mismatch", 3)]
    [InlineData("flags Access { Read, Write }\nflags Mode { Read, Write }\n\nprint(Access.Read.Has(Mode.Read))", "type-mismatch", 4)]
    [InlineData("flags Access { Read, Write }\n\nmatch Access.Read {\n    Access.Read => print(1)\n    else => print(2)\n}", "syntax", 3)] // D13, at the `match`
    [InlineData("flags Access { Read, None }\n\nprint(Access.Read)", "flags-number", 1)] // D17 gives every flags type `None`
    [InlineData("flags Access { Read = 1, Write = 3 }\n\nprint(Access.Read)", "flags-number", 1)]
    [InlineData("flags Access { Read = 1, Write = 0 }\n\nprint(Access.Read)", "flags-number", 1)]
    [InlineData("flags Access { Read = 1, Write = -2 }\n\nprint(Access.Read)", "flags-number", 1)]
    [InlineData("flags Access { Read = 2, Write = 2 }\n\nprint(Access.Read)", "flags-number", 1)]
    [InlineData("flags Access { Read = 1, Write }\n\nprint(Access.Read)", "flags-number", 1)] // every name or none, as D20 says of an enum (D19, the owner, 2026-11-11, "All as built")
    [InlineData("int One() {\n    return 1\n}\n\nflags Access { Read = One(), Write = 2 }\n\nprint(Access.Read)", "flags-number", 5)] // no constant (D19, the owner, 2026-11-11, "All as built")
    [InlineData("long One() {\n    return 1L\n}\n\nflags Access { Read = One(), Write = 2 }\n\nprint(Access.Read)", "flags-number", 5)] // no constant, whatever its type (D19, the owner, 2026-11-11, "Constant first")
    [InlineData("flags Access { Read = 1.5, Write = 2 }\n\nprint(Access.Read)", "type-mismatch", 1)] // a constant of another type, as of an enum (D19, D20)
    [InlineData("flags Access { Read = 5L, Write = 2 }\n\nprint(Access.Read)", "narrowing-conversion", 1)] // as of an enum (D19, D20)
    [InlineData("flags Access { Read = 2u, Write = 4 }\n\nprint(Access.Read)", "sign-mix", 1)] // as of an enum (D19, D20)
    [InlineData("flags Access { Read = 1, Write = 2147483648 }\n\nprint(Access.Read)", "constant-overflow", 1)] // the bit of the sign, past the range of an `int` (D19, D20)
    [InlineData("flags Access { Read, Write }\n\ndata Grant(int N) : Access\n\nprint(Grant(1).N)", "type-mismatch", 3)] // the base of a data type is a data type (D6)
    [InlineData("flags Access { Read, Read }\n\nprint(Access.Read)", "redeclared", 1)]
    [InlineData("flags Access { Read }\nflags Access { Write }\n\nprint(Access.Read)", "redeclared", 2)]
    [InlineData("flags Access { Read }\nenum Access { Write }\n\nprint(1)", "redeclared", 2)]
    [InlineData("flags Access { Read }\n\nextern \"C\" {\n    int abs(Access p)\n}\n\nprint(1)", "native-type", 4)] // its layout is the compiler's (R16), as an enum's
    public void A_flags_shape_the_rules_do_not_give_is_its_one_error(string program, string id, int line)
    {
        Assert.Equal([(id, line)], Errors(program, grants: "native"));
    }

    [Fact]
    public void A_flags_type_has_31_names_at_most()
    {
        // D19: an `int` has 31 bits below its sign, one for each name; the 32nd name is the error
        Clean("flags Many { NAMES }\n\nprint(Many.F30)".Replace("NAMES", string.Join(", ", Enumerable.Range(0, 31).Select(i => $"F{i}")), StringComparison.Ordinal));
        Assert.Equal([(ErrorIds.FlagsNumber, 1)], Errors("flags Many { NAMES }\n\nprint(Many.F0)".Replace("NAMES", string.Join(", ", Enumerable.Range(0, 32).Select(i => $"F{i}")), StringComparison.Ordinal)));

        // the names are counted before their numbers are read (D19, the owner, 2026-11-11, "All as built"): 32 numbered names are the same error,
        // not the `constant-overflow` of the 32nd number, 2147483648
        Clean("flags Many { NAMES }\n\nprint(Many.F30)".Replace("NAMES", string.Join(", ", Enumerable.Range(0, 31).Select(i => $"F{i} = {1L << i}")), StringComparison.Ordinal));
        Assert.Equal([(ErrorIds.FlagsNumber, 1)], Errors("flags Many { NAMES }\n\nprint(Many.F0)".Replace("NAMES", string.Join(", ", Enumerable.Range(0, 32).Select(i => $"F{i} = {1L << i}")), StringComparison.Ordinal)));
    }

    [Fact]
    public void A_flags_type_reads_its_names_as_an_enum_does()
    {
        // D19: a name may be `From`, `Number` or `Has`, the place of the name telling which is meant, as D20 says of an enum (a
        // proposed reading there), and a flags type without names is a type whose one set is `None` (D19, the owner, 2026-11-11, "All as built")
        Clean("flags Access { From, Number, Has }\n\ns = Access.From | Access.Has\nprint(s.Number)\nprint(s.Has(Access.Has))\nprint(Access.Number)");
        Clean("flags Access { }\n\nprint(Access.None)");
    }

    [Fact]
    public void A_set_of_flags_is_a_value_of_its_type_with_its_number_and_its_test()
    {
        // D13, D17, D19: a name, a combination and `~` are sets of the type; `Number` is an `int`, `Has` a `bool`, and `From` the set or
        // `Invalid`
        const string Flags = "flags Access { Read, Write, Run }\n";
        Assert.Equal("Access", TypeOf(Flags + "p = Access.Read | Access.Write\nprint(p)", "p"));
        Assert.Equal("Access", TypeOf(Flags + "p = ~Access.Read & Access.Write ^ Access.None\nprint(p)", "p"));
        Assert.Equal("int", TypeOf(Flags + "n = (Access.Read | Access.Run).Number\nprint(n)", "n"));
        Assert.Equal("bool", TypeOf(Flags + "b = Access.Read.Has(Access.Read | Access.Run)\nprint(b)", "b"));
        Clean(Flags + "match Access.From(3) {\n    Access a => print(a.Has(Access.Read))\n    Invalid => print(0)\n}");
        Assert.Equal([(ErrorIds.UnlistedCase, 2)], Errors(Flags + "s = Access.From(3)\nprint(s)")); // `Invalid` is a case of the call (O9), as of an enum's `From`

        // F12: a default can be a set, the constant of a combination among them, as an enum's value
        Clean(Flags + "\nvoid Show(Access a = Access.Read | Access.Write) {\n    print(a)\n}\n\nShow()");

        // M7: a read of a set that a `mut` argument changes in the same expression is a copy, as an enum value's is
        Clean(Flags + "data Two(Access A, int B)\n\nint Change(mut Access p) {\n    p = Access.Run\n    return 1\n}\n\nmut q = Access.Read\nprint(Two(q, Change(mut q)))");
    }

    [Fact]
    public void The_match_on_a_set_of_flags_is_one_error_at_the_match()
    {
        // D13: the error is at the line of the `match`, with nothing more for its arms, which name no `else`
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("flags Access { Read, Write }\n\np = Access.Read\nmatch p {\n    Access.Read => print(1)\n    Access.Write => print(2)\n}"));
    }

    [Theory]
    [InlineData("print(Access.Read == Access.Write)\nprint(Access.Read != Access.None)")]
    [InlineData("m = Map<Access, int>()\nprint(m.Count)")]
    [InlineData("print([Access.Read].IndexOf(Access.Write))")]
    [InlineData("print(Grant(Access.Read) == Grant(Access.Write))")]
    [InlineData("m = Map<Grant, int>()\nprint(m.Count)")]
    public void A_set_of_flags_compares_by_its_names_and_is_a_key_of_a_map(string text)
    {
        // D13 (section 4, the owner, 2026-11-11, issue 452, "Equal by names, key, no order"): `==` and `!=` on two sets of one type, a
        // set as a map's key and in a list's `IndexOf`, and a field of a set in a `data` value that `==` compares and a map hashes; the
        // order of sets stays `type-mismatch` (the rows above); `Errors` holds the program to no `not supported` either
        Assert.Empty(Errors("flags Access { Read, Write }\ndata Grant(Access A)\n\n" + text));
    }

    // ---- null (chapter 4) --------------------------------------------------------------------------------------

    /// <summary>A function of a nullable result, on lines 1 to 7: a program after it starts on line 8.</summary>
    private const string Email = "string? Email(int id) {\n    if id == 1 {\n        return \"a\"\n    }\n    return null\n}\n\n";

    [Fact]
    public void A_conditional_is_one_of_its_sides_of_the_type_one_side_widens_to()
    {
        // T40: the type the other side widens to, the nullable type beside `null`, or the one written or expected around it
        Assert.Equal("double", TypeOf("n = 1\nx = n > 0 ? 1 : 2.5\nprint(x)", "x"));
        Assert.Equal("double", TypeOf("n = 1\nx = n > 0 ? 2.5 : n\nprint(x)", "x"));
        Assert.Equal("long", TypeOf("n = 1\nlong m = 2\nx = n > 0 ? n : m\nprint(x)", "x"));
        Assert.Equal("int?", TypeOf("n = 1\nx = n > 0 ? n : null\nprint(x ?? 0)", "x"));
        Assert.Equal("string?", TypeOf("n = 1\nx = n > 0 ? null : \"a\"\nprint(x ?? \"b\")", "x"));
        Assert.Equal("uint", TypeOf("uint u = 3\nx = u > 1 ? 1 : u\nprint(x)", "x")); // L17: a side of literals takes the other side's type
        Assert.Equal([(ErrorIds.ConstantOverflow, 2)], Errors("byte b = 3\nx = b > 1 ? 300 : b\nprint(x)")); // and holds to its range
        Assert.Equal("int?", TypeOf("n = 1\nx = n > 0 ? (null) : n\nprint(x ?? 0)", "x")); // `null` is read after the other side, in parentheses too
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("n = 1\nx = n > 0 ? null : null\nprint(x)")); // N6: two sides of no type
        Clean("n = 1\nlong x = n > 0 ? 1 : 2\nprint(x)");
        Clean("n = 1\nprint(n > 0 ? 1 : 2)");
        Clean("n = 1\nprint(n > 0 ? \"a\" : n < 0 ? \"b\" : \"c\")");
        Clean("n = 1\nprint(\"{(n > 0 ? 1 : 2)}\")");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("n = 1\nx = n > 0 ? 1 : \"a\"\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("n = 1\nx = n > 0 ? \"a\" :\n    2\nprint(x)")); // at the side after the `:`
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("n = 1\ns = \"a\"\nx = n > 0 ? s :\n    n +\n    1 +\n    2\nprint(x)")); // at its first line (E1)
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("n = 1\nint x = n > 0 ? 1 : 2.5\nprint(x)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("n = 1\nprint(n ? 1 : 2)")); // C3

        // a side of no value (O10); a value on its own is no statement (F5)
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("void Note() {\n}\nn = 1\nx = n > 0 ? Note() : 2\nprint(x)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("n = 1\nn > 0 ? n : 2"));

        // N3: each side is read with what the condition shows there, and after the conditional holds what both sides keep
        Clean("string? s = null\nprint(s != null ? s.Bytes.Count : 0)");
        Clean("string? s = null\nprint(s == null ? 0 : s.Bytes.Count)");
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("string? s = null\nprint(s == null ? s.Bytes.Count : 0)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 3)], Errors("string? s = null\nx = s != null ? s.Bytes.Count : 0\nprint(s.Bytes.Count + x)"));
    }

    [Fact]
    public void A_format_after_a_hole_s_colon_is_a_standard_numeric_format_of_a_number()
    {
        // X13 (issue 626, Q4, Q-G, Q-E/I, Q-M, Q4-B and Q4-D): D, E, F, G, N, P and X in either case, with a precision of 0 to 99 or none,
        // read by the build; D and X take an integer, the others every number type, and a nullable number takes its number's formats
        Clean("n = 5\nprint(\"{n:D3}|{n:x}|{n:E2}|{n:F}|{n:G0}|{n:n1}|{n:P99}|{n:X00}\")");
        Clean("d = 2.5\nfloat f = 1\nm = 1.5m\nprint(\"{d:F2}|{f:e}|{m:N0}|{d:G17}|{m:p}\")");
        Clean("int? n = null\ndouble? d = 1.5\nprint(\"{n:D3}|{d:F1}\")");
        Clean("ulong u = 7\nsbyte s = -1\nprint(\"{u:X16}|{s:X}|{(u > 1 ? 1 : 2):D2}\")");
        Clean("n = 5\nLog.Information(\"n {n:D3}\")");
        Assert.Equal([(ErrorIds.UnknownFormat, 2)], Errors("n = 5\nprint(\"{n:Q}\")"));
        Assert.Equal([(ErrorIds.UnknownFormat, 2)], Errors("n = 5\nprint(\"{n:F100}\")"));
        Assert.Equal([(ErrorIds.UnknownFormat, 2)], Errors("n = 5\nprint(\"{n:}\")"));
        Assert.Equal([(ErrorIds.UnknownFormat, 2)], Errors("n = 5\nprint(\"{n:C2}\")")); // Q-G: no C, which takes a culture
        Assert.Equal([(ErrorIds.UnknownFormat, 2)], Errors("n = 5\nprint(\"{n:F2 }\")"));
        Assert.Equal([(ErrorIds.UnknownFormat, 2)], Errors("n = 5\nprint(\"{n:0.00}\")")); // no custom format
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("s = \"a\"\nprint(\"{s:F2}\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("string? s = null\nprint(\"{s:F2}\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("b = true\nprint(\"{b:D}\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("d = 2.5\nprint(\"{d:D}\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("m = 2.5m\nprint(\"{m:x2}\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("double? d = null\nprint(\"{d:X}\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 3)], Errors("s = \"a\"\nprint(\n    \"{s:F2}\")")); // at the hole's line
        // in a `"""` block across lines, at the hole's line and not the block's first: a hole closes on its line (E4), which holds its
        // format, the line of `unknown-format`, and its value's node, the line of `format-mismatch` (E1's smallest part that is wrong)
        Assert.Equal([(ErrorIds.UnknownFormat, 3)], Errors("n = 5\nprint(\"\"\"\n    {n:Q}\n    \"\"\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 3)], Errors("s = \"a\"\nprint(\"\"\"\n    {s:F2}\n    \"\"\")"));
        Assert.Equal([(ErrorIds.FormatMismatch, 2)], Errors("s = \"a\"\nLog.Information(\"s {s:F2}\")")); // in a log call's template
    }

    [Fact]
    public void A_nullable_type_is_its_type_or_null_and_a_call_of_one_is_a_value_of_it()
    {
        // N1, N8: a call's nullable result is the value, not the success of an outcome list; N4: `??` gives the type it makes nullable
        // where its right side fits that, else the nullable type
        Assert.Equal("string?", TypeOf(Email + "e = Email(1)\nprint(e)", "e"));
        Assert.Equal("string", TypeOf(Email + "e = Email(1) ?? \"none\"\nprint(e)", "e"));
        Assert.Equal("string?", TypeOf(Email + "e = Email(1) ?? Email(2)\nprint(e)", "e"));
    }

    [Fact]
    public void A_union_and_a_function_type_have_their_nullable_form()
    {
        // N1 (section 4, the owner, 2026-10-30, "Nullable form, as Option"): `(int | string)?` is `int | string | null`, a test leaves
        // the union (N3), and `?.`, `?[` and a map's read give it; a lambda takes the types of a nullable function type, and a call of a
        // nullable function value is N2's, as a member read from one is
        const string Find = "(int | string)? Find() => null\n\n";
        Assert.Equal("(int | string)?", TypeOf(Find + "x = Find()\nprint(x)", "x"));
        Clean(Find + "x = Find()\nif x != null {\n    int | string y = x\n    print(y)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 4)], Errors(Find + "x = Find()\nint | string y = x\nprint(y)"));
        Assert.Equal("(int | string)?", TypeOf("data R(int | string V)\n\nR? G() => null\n\nx = G()?.V\nprint(x)", "x"));
        Assert.Equal("(int | string)?", TypeOf("List<int | string>? Items() => null\n\nx = Items()?[0]\nprint(x)", "x"));
        Assert.Equal("(() => int)?", TypeOf("m = Map<string, () => int>()\nx = m[\"a\"]\nprint(x == null)", "x"));
        Assert.Equal("(int | string)?", TypeOf("mut m = Map<string, int | string>()\nx = m.Remove(\"a\")\nprint(x)", "x"));
        const string Pick = "((int) => int)? Pick() {\n    return x => x * 2\n}\n\n";
        Clean(Pick + "f = Pick()\nif f != null {\n    print(f(1))\n}\nprint((Pick() ?? (x => x + 1))(2))");
        Assert.Equal([(ErrorIds.NullableUnchecked, 6)], Errors(Pick + "f = Pick()\nprint(f(1))"));
        Clean("int Apply(((int) => int)? f) {\n    if f != null {\n        return f(2)\n    }\n\n    return 0\n}\n\nprint(Apply(x => x + 1))"); // a lambda takes the function type
    }

    [Theory]
    [InlineData("x = null\nprint(x)", 1)] // no type to take
    [InlineData("int x = null\nprint(x)", 1)] // a type without `null`
    [InlineData("x = 1\nprint(x == null)", 2)] // a comparison with a value that is never null
    [InlineData("int? x = 1\nprint(x < null)", 2)] // an order, which `null` has none of
    [InlineData("T Id<T>(T x) => x\nprint(Id(null))", 2)] // a type parameter, which a nullable type could stand for
    public void Null_where_no_nullable_type_or_pointer_takes_it_is_a_type_mismatch(string program, int line)
    {
        // N6 (section 4, an assumption there): `null` has no type of its own
        Assert.Equal([(ErrorIds.TypeMismatch, line)], Errors(program));
    }

    [Theory]
    [InlineData("print(n + 1)")]
    [InlineData("print(-n)")]
    [InlineData("int m = n\nprint(m)")]
    [InlineData("if b.Flag {\n    print(1)\n}")]
    [InlineData("for i in b.Items {\n    print(i)\n}")]
    [InlineData("print(b.Items[0])")]
    [InlineData("print(b.Items.Count)")]
    [InlineData("print(b.Name.Bytes.Count)")]
    [InlineData("print(Maybe() with { Name = null })")]
    public void A_nullable_value_where_its_type_is_needed_without_a_check_is_nullable_unchecked(string statement)
    {
        // N2: an operator's operand, a value of the type it makes nullable, a condition, a loop's list, an index's list, a member's
        // value and the value `with` copies
        const string Program = "data Box(List<int>? Items, bool? Flag, string? Name)\n\nint? Find(int id) {\n    return null\n}\n\nBox? Maybe() => null\n\nn = Find(1)\nb = Box(null, null, null)\nprint(n)\nprint(b)\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 13)], Errors(Program + statement));
    }

    [Fact]
    public void A_test_narrows_where_it_holds_and_where_ways_meet_only_what_each_keeps_is_known()
    {
        // N3 as C# reads it (section 4, an assumption there): a test narrows the branch it guards, `!`, `&&` and `||` as they come out,
        // `else` and an early leave the code after them, and a declaration and an assignment of a value that is not null their target
        Clean(Email + "e = Email(1)\nif e != null {\n    print(e.Bytes.Count)\n}");
        Clean(Email + "e = Email(1)\nif e == null {\n    print(0)\n} else {\n    print(e.Bytes.Count)\n}");
        Clean(Email + "e = Email(1)\nif !(e == null) && e.Bytes.Count > 0 {\n    print(e.Bytes.Count)\n}");
        Clean(Email + "e = Email(1)\nif e == null || e.Bytes.Count == 0 {\n    print(0)\n} else {\n    print(e.Bytes.Count)\n}");
        Clean(Email + "void Show(string? e) {\n    if e == null {\n        return\n    }\n    print(e.Bytes.Count)\n}\n\nShow(Email(1))");
        Clean("string? d = \"x\"\nprint(d.Bytes.Count)");
        Clean(Email + "mut f = Email(1)\nif f == null {\n    f = \"x\"\n}\nprint(f.Bytes.Count)");
        Clean("data User(string? Email)\n\nmut u = User(null)\nu.Email = \"b\"\nprint(u.Email.Bytes.Count)");

        // where one way in leaves it nullable, it is: after an `if` whose one branch did not test it, and on `||`'s right side
        Assert.Equal([(ErrorIds.NullableUnchecked, 12)], Errors(Email + "e = Email(1)\nif e == null {\n    print(0)\n}\nprint(e.Bytes.Count)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Email + "e = Email(1)\nif e != null || e.Bytes.Count == 0 {\n    print(0)\n}"));
    }

    [Fact]
    public void A_loop_knows_at_its_head_what_every_round_keeps_and_after_it_what_each_way_out_keeps()
    {
        // N3, N7: a round that leaves it nullable at its end or at a `continue` reads the loop again from there; after the loop holds
        // what a false condition shows, joined with what holds at each `break`
        Clean(Email + "mut e = Email(1)\nwhile e != null {\n    print(e.Bytes.Count)\n    e = Email(2)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 12)], Errors(Email + "mut e = Email(1)\nif e != null {\n    mut i = 0\n    while i < 2 {\n        print(e.Bytes.Count)\n        e = Email(2)\n        i = i + 1\n    }\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 12)], Errors(Email + "mut e = Email(1)\nif e != null {\n    for i in 0..<2 {\n        if i == 1 {\n            print(e.Bytes.Count)\n        }\n        e = Email(2)\n    }\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 15)], Errors(Email + "mut e = Email(1)\nif e != null {\n    for i in 0..<2 {\n        if i == 1 {\n            e = Email(2)\n            continue\n        }\n        print(e.Bytes.Count)\n    }\n}"));
        Clean(Email + "mut e = Email(1)\nwhile true {\n    if e != null {\n        break\n    }\n    e = Email(1)\n}\nprint(e.Bytes.Count)");
        Clean(Email + "mut e = Email(1)\nwhile e == null {\n    e = Email(1)\n}\nprint(e.Bytes.Count)");
        Assert.Equal([(ErrorIds.NullableUnchecked, 15)], Errors(Email + "mut e = Email(1)\nwhile e == null {\n    if Email(2) == null {\n        break\n    }\n    e = Email(1)\n}\nprint(e.Bytes.Count)"));

        // the condition is read again with what its own `mut` argument ended, which every round after the first starts with
        const string Refill = "bool Refill(mut string? t) {\n    t = null\n    return true\n}\n\nmut string? s = \"abc\"\nmut n = 0\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(Refill + "while s.Bytes.Count > 0 && Refill(mut s) && n < 3 {\n    n = n + 1\n}\nprint(n)"));
        Clean(Refill + "while s != null && s.Bytes.Count > 0 && Refill(mut s) && n < 3 {\n    n = n + 1\n}\nprint(n)");

        // a `for` can run no round, so after it holds what its head holds, joined with each `break`
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors("mut xs = List<int>()\nmut string? y = null\nfor x in xs {\n    y = \"a\"\n    break\n}\nprint(y.Bytes.Count)"));
        Clean("mut xs = List<int>()\nmut string? y = \"b\"\nfor x in xs {\n    y = \"a\"\n    break\n}\nprint(y.Bytes.Count)");
    }

    [Fact]
    public void An_assignment_or_a_mut_argument_ends_what_was_known_of_its_target_and_of_every_path_through_it()
    {
        // N7: an assignment of a nullable value and a `mut` argument end it for the path and every path through it
        const string Reset = "void Reset(mut string? s) {\n    s = null\n}\n\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(Email + "mut e = Email(1)\nif e != null {\n    e = Email(2)\n    print(e.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 15)], Errors(Email + Reset + "mut e = Email(1)\nif e != null {\n    Reset(mut e)\n    print(e.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 6)], Errors("data User(string? Email)\n\nmut u = User(\"a\")\nif u.Email != null {\n    u = User(null)\n    print(u.Email.Bytes.Count)\n}"));

        // the right side of `&&` and `||` runs after the left side's test, so what it changes the test no longer shows on any way out
        const string Cleared = "bool Cleared(mut string? s) {\n    s = null\n    return true\n}\n\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 15)], Errors(Email + Cleared + "mut e = Email(1)\nif e != null && Cleared(mut e) {\n    print(e.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 17)], Errors(Email + Cleared + "mut e = Email(1)\nif e == null || Cleared(mut e) {\n    print(0)\n} else {\n    print(e.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 15)], Errors(Email + Cleared + "mut e = Email(1)\nwhile e != null && Cleared(mut e) {\n    print(e.Bytes.Count)\n}"));
        Clean(Email + Cleared + "mut e = Email(1)\nif Cleared(mut e) && e != null {\n    print(e.Bytes.Count)\n}");
        Clean(Email + Cleared + "mut e = Email(1)\nif e != null && Cleared(mut e) && e != null {\n    print(e.Bytes.Count)\n}");

        // a `mut` argument inside an operand of `??` or of a test ends it too: only a plain read there runs nothing that could change it
        const string Take = "string? Take(mut string? s) {\n    s = null\n    return null\n}\n\nmut string? x = \"abc\"\nif x != null {\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Take + "    print(Take(mut x) ?? \"d\")\n    print(x.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Take + "    print(Take(mut x) == null)\n    print(x.Bytes.Count)\n}"));
        Clean(Take + "    print(Take(mut x) ?? \"d\")\n    if x != null {\n        print(x.Bytes.Count)\n    }\n}");

        // a `mut` method or a `mut` argument on a path through a nullable variable or field not known not null (M5, M7)
        const string Box = "data Box(int N, List<int> Items)\n\nBox? Find() => null\n\nvoid Bump(mut int n) {\n    n = n + 1\n}\n\nmut b = Find()\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Box + "b.Items.Add(1)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Box + "Bump(mut b.N)"));

        // a variable passed as `mut` is read as its own type, which a `mut` parameter of the type it makes nullable does not take (M7)
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("void Set(mut string s) {\n    s = \"b\"\n}\n\nmut string? e = \"a\"\nSet(mut e)"));
    }

    [Fact]
    public void A_mut_method_on_a_path_through_a_nullable_value_changes_it_where_it_is_known_not_null_and_after_the_chain()
    {
        // issue 630 (section 4: the build of both forms the owner's answer, 2026-11-24, #624, comment 7135538740, and the place the
        // product pass's reading, comment 7161590400, assumed): a test's branch and `?.`, through a nullable variable, a nullable field
        // and a nullable `mut` parameter (N3, N5, M5)
        const string Config = "data Config(List<int> Items)\ndata Box(Config? Cfg)\n\nConfig? Find() => null\n\n";
        Clean(Config + "mut c = Find()\nif c != null {\n    c.Items.Add(1)\n}\nc?.Items.Add(2)\nc?.Items.Clear()");
        Clean(Config + "mut b = Box(Find())\nif b.Cfg != null {\n    b.Cfg.Items.Clear()\n}\nb.Cfg?.Items.Add(2)");
        Clean(Config + "void Grow(mut Config? c) {\n    if c != null {\n        c.Items.Add(1)\n    }\n    c?.Items.Add(2)\n}\n\nprint(1)");
        Clean(Config + "mut Config? n = Config(List<int>())\nn.Items.Add(1)");

        // the variable is `mut`, as on a path that is not nullable (M5), and a step not known not null is N2's at its read
        Assert.Equal([(ErrorIds.MutRequired, 7)], Errors(Config + "c = Find()\nc?.Items.Add(2)"));
        Assert.Equal([(ErrorIds.MutRequired, 8)], Errors(Config + "c = Find()\nif c != null {\n    c.Items.Add(1)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(Config + "mut c = Find()\nc.Items.Add(1)"));

        // a class instance on the way: its `mut` field changes, the variable need not be `mut` (K2), and a field without `mut` is
        // `mut-required`
        const string Shelf = "class Box {\n    pub mut List<int> Items = [1]\n    pub List<int> Fixed = [1]\n}\n\nclass Shelf(mut Box? B)\n\nint Drop(Shelf s) {\n    s.B = null\n    return 5\n}\n\nshelf = Shelf(Box())\n";
        Clean(Shelf + "if shelf.B != null {\n    shelf.B.Items.Add(1)\n}\nshelf.B?.Items.Add(2)");
        Assert.Equal([(ErrorIds.MutRequired, 14)], Errors(Shelf + "shelf.B?.Fixed.Add(2)"));

        // N9: a call in the arguments that can set a nullable field on the way to `null` is that field's read with the call on the
        // line before it, in the branch and after `?.`; the call run into a variable first stays allowed
        Assert.Equal([(ErrorIds.NullableUnchecked, 15)], Errors(Shelf + "if shelf.B != null {\n    shelf.B.Items.Add(Drop(shelf))\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 14)], Errors(Shelf + "shelf.B?.Items.Add(Drop(shelf))"));
        Assert.Equal("`Drop(shelf)` can set `shelf.B` to `null`: run it into a variable before this line", Assert.Single(Check(Shelf + "shelf.B?.Items.Add(Drop(shelf))").Diagnostics.Items).Help);
        Clean(Shelf + "n = Drop(shelf)\nshelf.B?.Items.Add(n)");
        Clean(Config + "int Two() => 2\n\nmut c = Find()\nc?.Items.Add(Two())");
    }

    [Fact]
    public void Coalescing_runs_its_right_side_only_where_the_left_is_null_and_a_chain_stops_at_the_first_null()
    {
        // N4, N5 as C# reads them: a right side of neither type is the mismatch; `?.` makes the member's type nullable, keeps a nullable
        // member's type, and goes on through the members after it, which read the member before as its own type, so that a nullable
        // one there is N2's; a parenthesis ends the chain; after a test, `?.` and `??` read the nullable type, as a second test does
        const string Find = "data User(string Name, string? Email)\n\nUser? Find(int id) => null\n\n";
        Assert.Equal("string?", TypeOf(Find + "n = Find(1)?.Name\nprint(n)", "n"));
        Assert.Equal("string?", TypeOf(Find + "n = Find(1)?.Email\nprint(n)", "n"));
        Assert.Equal("int?", TypeOf(Find + "n = Find(1)?.Name.Bytes.Count\nprint(n)", "n"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 5)], Errors(Find + "print(Find(1)?.Email.Bytes.Count)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 5)], Errors(Find + "print((Find(1)?.Name).Bytes.Count)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(Find + "print(Find(1)?.Name ?? 1)"));
        Clean(Find + "u = Find(1)\nif u != null {\n    print(u?.Name ?? u.Name)\n}");

        // N3: a member after `?.` reads the member before as a test showed that member's path, as C#'s analysis narrows it
        // (compiler/README.md), and as the path itself reads; where the test shows the path null, where it shows the root alone not
        // null, where an assignment ended it (N7), and where the test is of another variable's path, the nullable member is N2's
        Clean(Find + "u = Find(1)\nif u?.Email != null {\n    print(u?.Email.Bytes.Count)\n}");
        Clean(Find + "u = Find(1)\nif u?.Email != null {\n    print(u.Email.Bytes.Count)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(Find + "u = Find(1)\nif u?.Email == null {\n    print(u?.Email.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(Find + "u = Find(1)\nif u != null {\n    print(u?.Email.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(Find + "mut u = Find(1)\nif u?.Email != null {\n    u = Find(2)\n    print(u?.Email.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(Find + "u = Find(1)\nv = Find(2)\nif v?.Email != null {\n    print(u?.Email.Bytes.Count)\n}"));
    }

    [Theory]
    [InlineData("x = 1\nprint(x ?? 2)", 2)]
    [InlineData("data User(string Name)\n\nu = User(\"a\")\nprint(u?.Name)", 4)]
    [InlineData("xs = List<int>()\nprint(xs?[0])", 2)]
    [InlineData("xs = List<int>()\nprint(xs?[0..<1])", 2)]
    public void Coalescing_or_a_chain_on_a_value_that_is_not_nullable_is_a_type_mismatch(string program, int line)
    {
        // section 4, the owner, 2026-10-30, "Error, as Rust": `??` and `?.` on a value whose type has no `null`, and `?[` with them, a
        // part in it as well (an assumption there)
        Assert.Equal([(ErrorIds.TypeMismatch, line)], Errors(program));
    }

    [Fact]
    public void A_conditional_index_reads_the_item_of_a_nullable_list_and_goes_on_in_the_chain()
    {
        // N5 with section 4, the owner, 2026-10-30, "Add, as C#": `xs?[i]` is the item's type made nullable, or the item's own where it is
        // nullable; a member after it reads the item as its own type; the index is an integer; a string is indexed through its bytes
        const string Lists = "data User(string Name, string? Email)\n\nList<int>? Numbers() => null\nList<User>? Users() => null\nList<string?>? Names() => null\n\n";
        Assert.Equal("int?", TypeOf(Lists + "n = Numbers()?[0]\nprint(n)", "n"));
        Assert.Equal("string?", TypeOf(Lists + "n = Names()?[0]\nprint(n)", "n"));
        Assert.Equal("string?", TypeOf(Lists + "n = Users()?[0].Name\nprint(n)", "n"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(Lists + "print(Users()?[0].Email.Bytes.Count)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(Lists + "print(Numbers()?[\"a\"])"));
        Assert.Equal([(ErrorIds.StringIndex, 2)], Errors("string? s = \"a\"\nprint(s?[0])"));
        Clean(Lists + "xs = Numbers()\nif xs != null {\n    print(xs?[0] ?? xs[0])\n}");

        // N3: where `xs?[0]` is not null, neither is `xs`, as C#'s analysis reads `?[]`; where it is null, `xs` may be
        Clean(Lists + "xs = Numbers()\nif xs?[0] != null {\n    print(xs.Count)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Lists + "xs = Numbers()\nif xs?[0] == null {\n    print(xs.Count)\n}"));

        // the list is read before its index runs and held without a count, so an index that changes it is refused (M7)
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors("int Pop(mut List<string>? xs) {\n    xs = null\n    return 0\n}\n\nmut List<string>? names = List<string>()\nnames.Add(\"a\")\nprint(names?[Pop(mut names)])"));
    }

    [Fact]
    public void A_call_after_a_conditional_access_is_the_call_where_the_chain_did_not_stop()
    {
        // N5 with section 4, the owner, 2026-11-24, #624, comment 7130490403, "yes support calls after ?. like c#": the call's result
        // made nullable, a `T?` as it is, and `void` as it is; the chain goes on after the call, and a call after `?[` reads the item
        const string Note = "class Note {\n    pub int Size() => 1\n    pub string Text() => \"a\"\n    pub string? Name() => null\n    pub void Say() {\n    }\n}\n\nNote? Find() => null\nList<Note>? All() => null\n\n";
        Assert.Equal("int?", TypeOf(Note + "n = Find()?.Size()\nprint(n)", "n"));
        Assert.Equal("string?", TypeOf(Note + "n = Find()?.Name()\nprint(n)", "n"));
        Assert.Equal("int?", TypeOf(Note + "n = Find()?.Text().Bytes.Count\nprint(n)", "n"));
        Assert.Equal("int?", TypeOf(Note + "n = All()?[0].Size()\nprint(n)", "n"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 12)], Errors(Note + "print(Find()?.Name().Bytes.Count)"));
        Clean(Note + "Find()?.Say()");

        // O2, O3: a union result is read as the same call reads it without `?.`, its other cases leaving where the context does not
        // take them whole, against what a declared type takes; its words and its clause are that call's (U12, U41)
        const string Parser = "data Failed(string Why)\n\nclass Parser(int Limit) {\n    pub int | Failed Read(int n) {\n        if n > Limit {\n            return Failed(\"too big\")\n        }\n        return n\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.UnlistedCase, 13)], Errors(Parser + "void Go(Parser? p) {\n    x = p?.Read(9)\n    print(x)\n}\n\nGo(Parser(5))"));
        Clean(Parser + "void | Failed Go(Parser? p) {\n    int? x = p?.Read(3)\n    print(x)\n}\n\nGo(Parser(5)) else {\n    Failed f => print(f.Why)\n}");
        Clean("class Bag {\n    pub void Keep(move List<int> items) {\n        print(items)\n    }\n}\n\nactor Sink {\n    pub int Get() => 1\n}\n\nBag? Find() => Bag()\nSink? s = spawn Sink()\n\nmut xs = [1]\nxs.Add(2)\nFind()?.Keep(move xs)\nprint(s?.Get() within 2s)");

        // U12: a result moves as the same call's result does, from the region of the value it was called on
        Clean("class Box(mut int V)\n\nclass Maker {\n    pub Box Make() => Box(1)\n}\n\nactor Sink {\n    pub void Take(move Box box) {\n        print(box.V)\n    }\n}\n\ns = spawn Sink()\nMaker? mk = Maker()\nb = mk?.Make()\nif b != null {\n    send s.Take(move b)\n}\nprint(mk == null)");

        // U6: `send` before it sends where the chain did not stop, a method with a result being `send-result` as anywhere, and its
        // arguments' words are the call's (U12)
        const string Sink = "actor Sink {\n    pub int Get() => 1\n    pub void Take(move List<int> items) {\n        print(items)\n    }\n}\n\nSink? s = spawn Sink()\n";
        Assert.Equal([(ErrorIds.SendResult, 9)], Errors(Sink + "send s?.Get()"));
        Assert.Equal([(ErrorIds.Syntax, 12)], Errors(Note + "send Find()?.Say()"));
        Clean(Sink + "mut xs = [1]\nxs.Add(2)\nsend s?.Take(move xs)");

        // O5: the chain's value is a `T?`, which is no outcome list (N8), so `else` after it has no case to take, and its words are
        // read once, as the call's (U12)
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data Failed(string Why)\n\nvoid Go(string? s) {\n    x = s?.Trim() else {\n        Failed f => \"\"\n    }\n    print(x)\n}\n\nGo(null)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors("data Failed(string Why)\n\nclass Bag {\n    pub int Keep(move List<int> items) => items.Count\n}\n\nBag? Find() => Bag()\n\nmut xs = [1]\nxs.Add(2)\nn = Find()?.Keep(move xs) else {\n    Failed f => 0\n}\nprint(n)"));
    }

    [Fact]
    public void A_mut_call_after_a_conditional_access_changes_the_place_the_chain_names()
    {
        // N5, M5 with section 4, the owner, 2026-11-24, #624, comment 7131301981, "Write the place (Recommended)": a variable without
        // `mut` and a value that is no place are the errors the same call gets without `?.`, and a path through the chain's value is
        // what the same call in a test's branch is
        Clean("mut List<int>? xs = [1]\nxs?.Add(2)\nmut m = Map<string, List<int>>()\nm[\"k\"]?.Add(1)\nmut List<List<int>?> ls = [[1]]\nls[0]?.Add(2)");
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("List<int>? xs = [1]\nxs?.Add(2)"));
        Assert.Equal([(ErrorIds.MutRequired, 7)], Errors("class Box {\n    pub List<int> Copy() => [1]\n}\n\nBox? Find() => null\n\nFind()?.Copy().Add(1)"));
        Assert.Equal(["2: a `mut` method on an element of a list (M5, M9)"], NotSupported("mut List<List<int>>? ls = [[1]]\nls?[0].Add(1)"));

        // M7: the place is held while the arguments run, as the receiver of the same call without `?.`, of an entry the map, and
        // after `?[` the list the chain started from
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("int Pop(mut List<int>? ys) {\n    ys = null\n    return 1\n}\n\nmut List<int>? xs = [1]\nxs?.Add(Pop(mut xs))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors("int Clear(mut Map<string, List<int>> n) {\n    n = Map<string, List<int>>()\n    return 1\n}\n\nmut m = Map<string, List<int>>()\nm[\"k\"] = [1]\nm[\"k\"]?.Add(Clear(mut m))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors("class Note(int N) {\n    pub int Plus(int k) => N + k\n}\n\nint Pop(mut List<Note>? ys) {\n    ys = null\n    return 1\n}\n\nmut List<Note>? ns = [Note(1)]\nprint(ns?[0].Plus(Pop(mut ns)))"));
    }

    [Fact]
    public void A_write_into_a_path_a_call_can_change_after_a_call_in_its_arguments_is_nullable_unchecked()
    {
        // N5, N9 with section 4, the owner, 2026-11-24, #624, comment 7131654435, and #628, comment 7131654741, "Refuse it
        // (Recommended)": a `mut` call after `?.` on a path a call can change, whose arguments run a call, and the same call, an item
        // and an entry written in a test's branch, are the error each gets with that call on the line before it; a path no call
        // changes, a local variable, a path of `data` fields from one, a map one holds and a `mut` parameter, and a call with no call
        // in its arguments stay allowed, the refusal's text is the one N2 gives the same call in a test's branch, and a receiver the
        // build does not read keeps its `not supported` and a variable passed as `mut` in them M7's error alone
        const string Bag = "class Bag(mut List<int>? Items, mut Map<string, List<int>> M)\n\nint Drop(Bag b) {\n    b.Items = null\n    return 5\n}\n\nc = Bag([1], Map<string, List<int>>())\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Bag + "c.Items?.Add(Drop(c))"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Bag + "c.M[\"k\"]?.Add(Drop(c))"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Bag + "if c.Items != null {\n    c.Items.Add(Drop(c))\n}"));
        Clean(Bag + "c.Items?.Add(5)\nc.M[\"k\"]?.Add(5)\nif c.Items != null {\n    c.Items.Add(5)\n}");
        Clean("int Two() => 2\n\nmut List<int>? xs = [1]\nxs?.Add(Two())\nmut m = Map<string, List<int>>()\nm[\"k\"]?.Add(Two())");
        Clean("data Inner(List<int>? Items)\ndata Outer(Inner In)\n\nint Two() => 2\n\nmut o = Outer(Inner([1]))\no.In.Items?.Add(Two())");
        Assert.Equal("`Add` is read from a `List<int>?` without a check (N2)", ErrorText(Bag + "c.Items?.Add(Drop(c))"));

        // N9 with pull request 631, comment 7143447670, "Refuse it in the push (Recommended)": a call in the chain's index or key runs
        // before the place is taken and is counted as one in the arguments, where the item's position, checked against the list the
        // field held before the call, would be written into the list the call left; the call run into a variable first, and the same
        // index on a local list, stay allowed
        const string Rows = "class Box(mut List<List<int>?> L, mut Map<string, List<int>> M)\n\nint Swap(Box b) {\n    b.L = [null]\n    return 3\n}\n\nstring Key(Box b) => \"k\"\n\nx = Box([[1], [2], [3], [4]], Map<string, List<int>>())\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(Rows + "x.L[Swap(x)]?.Add(2)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(Rows + "x.M[Key(x)]?.Add(2)"));
        Assert.Equal("`Swap(x)` can set `x.L[Swap(x)]` to `null`: run it into a variable before this line", Assert.Single(Check(Rows + "x.L[Swap(x)]?.Add(2)").Diagnostics.Items).Help);
        Clean(Rows + "i = Swap(x)\nx.L[i]?.Add(2)");
        Clean("int Three() => 3\n\nmut List<List<int>?> ys = [[1], [2], [3], [4]]\nys[Three()]?.Add(2)");

        // section 4, the owner, 2026-11-24, #624, comment 7135538740, "A help line of its own (Recommended)": where a call in the
        // arguments or the written value ended the check, the help line names that call and the path, "a call in this line" where it
        // is no call of a function or a method (an assumption there), and every other `nullable-unchecked` keeps N2's, a call earlier
        // in its line among them
        const string Ended = "`Drop(c)` can set `c.Items` to `null`: run it into a variable before this line";
        Assert.Equal(Ended, Assert.Single(Check(Bag + "c.Items?.Add(Drop(c))").Diagnostics.Items).Help);
        Assert.Equal(Ended, Assert.Single(Check(Bag + "if c.Items != null {\n    c.Items.Add(Drop(c))\n}").Diagnostics.Items).Help);
        Assert.Equal("check it with `!= null`, or give a value for null with `??`", Assert.Single(Check(Bag + "print(Drop(c) + c.Items.Count)").Diagnostics.Items).Help);
        Assert.Equal("a call in this line can set `c.Items` to `null`: run it into a variable before this line", Assert.Single(Check("class Note {\n    pub string Text() => \"n\"\n}\n\nclass Bag(mut List<int>? Items)\n\nint Drop(Bag b) {\n    b.Items = null\n    return 5\n}\n\nc = Bag([1])\nn = Note()\nprint(Drop(c))\nif c.Items != null {\n    c.Items.Add(\"{n}\".Bytes.Count)\n}").Diagnostics.Items).Help);
        // issue 630: a nullable field of an instance on the way to the receiver, narrowed, which the call can set to `null`, is the
        // error of the field's read with the call on the line before it; with no call in the arguments the instance's field changes
        const string Nested = "class Inner(mut List<int> Items)\nclass Outer(mut Inner? In)\nint Drop(Outer o) {\n    o.In = null\n    return 5\n}\nOuter c = Outer(Inner([1]))\nif c.In != null {\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Nested + "    c.In.Items.Add(Drop(c))\n}"));
        Assert.Equal("`Drop(c)` can set `c.In` to `null`: run it into a variable before this line", Assert.Single(Check(Nested + "    c.In.Items.Add(Drop(c))\n}").Diagnostics.Items).Help);
        Clean(Nested + "    c.In.Items.Add(5)\n}");
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors("int Pop(mut List<int>? ys) {\n    ys = null\n    return 1\n}\n\nmut List<int>? xs = [1]\nif xs != null {\n    xs.Add(Pop(mut xs))\n}"));
        Clean("int Two() => 2\n\nvoid Grow(mut List<int>? xs) {\n    xs?.Add(Two())\n    if xs != null {\n        xs.Add(Two())\n    }\n}\n\nmut List<int>? ys = [1]\nGrow(mut ys)");

        const string Box = "class Box(mut List<int>? L, mut Map<string, int>? M)\n\nint Clear(Box b) {\n    b.L = null\n    return 7\n}\n\nx = Box([1], Map<string, int>())\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Box + "if x.L != null {\n    x.L[0] = Clear(x)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Box + "if x.M != null {\n    x.M[\"k\"] = Clear(x)\n}"));
        Assert.Equal("`Clear(x)` can set `x.L` to `null`: run it into a variable before this line", Assert.Single(Check(Box + "if x.L != null {\n    x.L[0] = Clear(x)\n}").Diagnostics.Items).Help);
        Clean(Box + "if x.L != null {\n    x.L[0] = 7\n}\nif x.M != null {\n    x.M[\"k\"] = 7\n}");
    }

    [Fact]
    public void A_part_of_a_nullable_list_and_a_nullable_index_are_nullable_unchecked()
    {
        // N2: a part of a nullable list, a nullable index of a list and the nullable index of `?[`, as an index of a nullable list is
        const string Lists = "int? Find(int id) => null\nList<int>? Numbers() => null\n\nxs = List<int>()\nn = Find(1)\nys = Numbers()\nprint(xs.Count)\nprint(n)\nprint(ys)\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Lists + "print(ys[0..<1])"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Lists + "print(xs[n])"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Lists + "print(ys?[n])"));
        Clean(Lists + "if n != null && ys != null {\n    print(ys[0..<1])\n    print(xs[n])\n    print(ys?[n])\n}");
    }

    [Fact]
    public void Equality_with_a_nullable_value_is_lifted_and_an_order_is_not()
    {
        // section 4, the owner, 2026-10-30, "Lift == and !=": a nullable side compares with a value or another nullable value of a type
        // its own compares with; `<` stays N2's; a side equal to a value that is not nullable is known not null where the test holds, as
        // C#'s analysis reads it, and one equal to a nullable value is not
        const string Find = "int? Find(int n) => null\n\n";
        Clean(Find + "print(Find(1) == 0)\nprint(Find(1) != Find(2))\nprint(1L == Find(1))");
        Clean(Email + "print(Email(1) == \"a\")\nprint(Email(1) != Email(2))");
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors(Find + "print(Find(1) == \"a\")"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 3)], Errors(Find + "print(Find(1) < 1)"));
        Clean("byte? Small() => null\nuint? Big() => null\n\nprint(Small() == 200)\nprint(Big() != 5)\nprint(5 == Big())"); // a literal takes the type of the nullable side's value
        Clean(Email + "e = Email(1)\nif e == \"a\" {\n    print(e.Bytes.Count)\n}");
        Clean(Email + "e = Email(1)\nif e != \"a\" {\n    print(0)\n} else {\n    print(e.Bytes.Count)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Email + "e = Email(1)\nif e == Email(2) {\n    print(e.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Email + "e = Email(1)\nif e != \"a\" {\n    print(e.Bytes.Count)\n}"));
    }

    [Fact]
    public void A_nullable_type_parameter_filled_with_a_nullable_type_is_that_type()
    {
        // section 4, the owner, 2026-10-30, "Flatten, as C#": `T?` of a `T` that is `int?` is `int?`
        const string First = "T? First<T>(List<T> xs) {\n    if xs.Count == 0 {\n        return null\n    }\n    return xs[0]\n}\n\n";
        Assert.Equal("int?", TypeOf(First + "items = List<int?>()\nn = First(items)\nprint(n)", "n"));
        Assert.Equal("int?", TypeOf(First + "items = List<int>()\nn = First(items)\nprint(n)", "n"));
        Clean("T Or<T>(T? a, T b) => a ?? b\n\nprint(Or(1, 2))");
    }

    [Fact]
    public void A_match_on_a_nullable_value_takes_a_null_arm_for_its_null()
    {
        // N1, C9, O8: an arm may name `null` (section 4, the owner, 2026-10-30, "Allow, as C#"), which covers the case `null` (section 4,
        // assumed: a reading of the answer, which named the arm itself)
        Clean(Email + "match Email(1) {\n    null => print(0)\n    string s => print(s.Bytes.Count)\n}");
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 8)], Errors(Email + "match Email(1) {\n    string s => print(s.Bytes.Count)\n}"));

        // the `null` arm tests the case, as `e == null` does, so a variable known not null is read as its nullable type there (N3)
        Clean(Email + "e = Email(1)\nif e != null {\n    match e {\n        null => print(0)\n        string s => print(s.Bytes.Count)\n    }\n}");
        Clean("mut string? d = \"x\"\nprint(match d {\n    null => 0\n    string s => s.Bytes.Count\n})");
    }

    [Fact]
    public void The_checker_and_the_emitter_read_a_null_arm_through_one_test()
    {
        // N1: the arm no value reaches has one definition, `Types.NullArmReachesNothing`, so that what the checker builds and what the
        // emitter branches past cannot drift apart: a line of the compiler's sources that tests an arm's `NullLiteral` and names the
        // subject's `cases` calls it, and these are the two such lines; a test of a `null` arm written in another form is not seen here
        var sources = Path.Combine(CorpusTests.Root, "compiler", "Kurz.Compiler");
        var tests = Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f).Select(line => (File: Path.GetFileName(f), Line: line)))
            .Where(x => x.Line.Contains("is NullLiteral", StringComparison.Ordinal) && x.Line.Contains("cases", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(["Checker.Match.cs", "Emitter.Unions.cs"], tests.Select(x => x.File).Order(StringComparer.Ordinal));
        Assert.All(tests, x => Assert.Contains("Types.NullArmReachesNothing(cases)", x.Line, StringComparison.Ordinal));

        Assert.True(Types.NullArmReachesNothing([Types.String]));
        Assert.True(Types.NullArmReachesNothing([Types.Int, Types.String]));
        Assert.False(Types.NullArmReachesNothing([Types.String, Types.Null]));
        Assert.False(Types.NullArmReachesNothing([new Semantics.PointerType(Types.Long)]));
        Assert.False(Types.NullArmReachesNothing([new Semantics.PointerType(Types.Long), Types.String]));
    }

    [Fact]
    public void A_null_arm_over_a_subject_with_no_null_is_an_arm_no_value_reaches()
    {
        // N1 (section 4, the owner, 2026-10-30, "Allow, as C#", a second answer): a `null` arm over a `string` or over a union without `null`
        // builds with no diagnostic, as C# compiles `case null` on a `string`, and covers nothing (O8); a second one is `unreachable-arm`, as
        // on a `T?` (C4; section 4, assumed: the default the answers' product pass took)
        Clean("void Show(string s) {\n    match s {\n        null => print(0)\n        string t => print(t.Bytes.Count)\n    }\n}\n\nShow(\"ab\")");
        Clean("int | string x = 1\nprint(match x {\n    null => 0\n    int i => i\n    string s => s.Bytes.Count\n})");
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 2)], Errors("void Show(string s) {\n    match s {\n        null => print(0)\n    }\n}\n\nShow(\"ab\")"));
        Assert.Equal([(ErrorIds.UnreachableArm, 4)], Errors("void Show(string s) {\n    match s {\n        null => print(0)\n        null => print(1)\n        string t => print(t.Bytes.Count)\n    }\n}\n\nShow(\"ab\")"));

        // a subject of a type parameter, which a nullable type can fill (N11), is no subject the answer named: its `null` arm stays
        // `type-mismatch`, as `null` where a `T` is required is (N6), and the case stands open (section 14)
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("void Show<T>(T x) {\n    match x {\n        null => print(0)\n        else => print(1)\n    }\n}\n\nShow(1)"));
    }

    [Fact]
    public void An_arm_no_null_reaches_knows_the_subject_not_null()
    {
        // N3 as C# reads a pattern: a type's arm, a literal's and an `else` after the `null` arm know the subject's variable not null,
        // and after the `match` holds what every arm that completes keeps
        Clean(Email + "e = Email(1)\nmatch e {\n    null => print(0)\n    string s => print(e.Bytes.Count)\n}");
        Clean(Email + "e = Email(1)\nmatch e {\n    null => print(0)\n    else => print(e.Bytes.Count)\n}");
        Clean(Email + "void Show(string? e) {\n    match e {\n        null => return\n        string s => print(s)\n    }\n    print(e.Bytes.Count)\n}\n\nShow(Email(1))");

        // the `null` arm, an `else` no `null` arm comes before, the code after a `null` arm that completes, and an arm that changes it
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(Email + "e = Email(1)\nmatch e {\n    null => print(e.Bytes.Count)\n    string s => print(s)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(Email + "e = Email(1)\nmatch e {\n    string s => print(s)\n    else => print(e.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 13)], Errors(Email + "e = Email(1)\nmatch e {\n    null => print(0)\n    string s => print(s)\n}\nprint(e.Bytes.Count)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 13)], Errors(Email + "mut e = Email(1)\nmatch e {\n    null => print(0)\n    string s => {\n        e = Email(2)\n        print(e.Bytes.Count)\n    }\n}"));
    }

    // ---- maps (M9) ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_map_gives_a_missing_key_as_null_and_takes_an_entry_through_a_mut_variable()
    {
        // M9: `Map<K, V>()` makes a map without entries, `m[k]` is a `V?` that is null for a missing key (N2), and `m[k] = v` changes the
        // variable (M4); a key takes what widens into the key type (T8), as an argument does; a map stands in a parameter, a `mut` one
        // among them, and in a field
        Assert.Equal("Map<string, int>", TypeOf("m = Map<string, int>()\nprint(m)", "m"));
        Assert.Equal("int?", TypeOf("m = Map<string, int>()\nn = m[\"a\"]\nprint(n)", "n"));
        Clean("mut m = Map<long, string>()\nint k = 1\nm[k] = \"a\"\nprint(m[k] ?? \"none\")");
        Clean("void Fill(mut Map<char, bool> m) {\n    m['a'] = true\n}\n\nmut seen = Map<char, bool>()\nFill(mut seen)\nprint(seen)");
        Clean("data Index(Map<string, int> Ids)\n\ni = Index(Map<string, int>())\nprint(i.Ids[\"a\"] ?? 0)");
        Clean("int Bump(mut Map<string, int> t) {\n    t[\"b\"] = 2\n    return 1\n}\n\nmut m = Map<string, int>()\nm[\"a\"] = Bump(mut m)\nprint(m)"); // M4: the value is made before the write

        Assert.Equal([(ErrorIds.AssignImmutable, 2)], Errors("m = Map<string, int>()\nm[\"a\"] = 1"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut m = Map<string, int>()\nm[1] = 1")); // T1: a key
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut m = Map<string, int>()\nm[\"a\"] = \"b\"")); // a value
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("m = Map<string, int>()\nprint(m[1] ?? 0)")); // a key read
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut m = Map<string, int>()\nm[\"a\"] = null")); // N6
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("m = Map<string, int>()\nprint(m[\"a\"] + 1)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("Map<string, int>? m = null\nprint(m[\"a\"] ?? 0)")); // a nullable map, read
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("mut Map<string, int>? m = null\nm[\"a\"] = 1\nprint(m)")); // and written
        Clean("mut Map<string, int>? m = Map<string, int>()\nif m != null {\n    m[\"a\"] = 1\n}\nprint(m)"); // N3: known not null
        Assert.Equal([(ErrorIds.CaptureAssign, 2)], Errors("mut m = Map<string, int>()\nf = (int x) => { m[\"a\"] = x }\nf(1)\nprint(m)")); // F11
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("m = Map<string>()\nprint(m)")); // T17
        Assert.EndsWith("(M9, T17; E4 for another count)", Assert.Single(Check("m = Map<string>()\nprint(m)").Diagnostics.Items).Message, StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.CannotInfer, 1)], Errors("m = Map()\nprint(m)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("m = Map<string, int>(1)\nprint(m)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("m = Map<Map<int, int>, int>(1)\nprint(m)")); // E1: no key error after the call's own
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("xs = List<Nope>(1)\nprint(xs)")); // a type it cannot find comes first, and nothing more (E1)
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("m = Map<Nope, int>(1)\nprint(m)"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(nope?[0..<1])")); // a part after `?[` on a target that failed: its error alone (E1)
        Assert.Equal([(ErrorIds.NoText, 4)], Errors("data Rule(() => int Step)\n\nm = Map<string, Rule>()\nprint(m)")); // A7: the text of its values
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("a = Map<string, int>()\nb = Map<string, int>()\nprint(a == b)")); // T18, M9: a map takes no `==`
        Assert.Equal([(ErrorIds.StaticState, 1)], Errors("thread static mut Map<string, int> m = Map<string, int>()\nprint(1)", grants: "raw")); // F12
    }

    [Fact]
    public void A_write_into_a_map_a_call_still_holds_is_changed_while_held()
    {
        // M7: an arm's assignment and a `mut` argument change the map the call's first argument holds, or the map a read reads
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nint Size(Map<string, int> m, int n) => n\n\nmut ages = Map<string, int>()\nprint(Size(ages, Find(2) else {\n    NotFound => {\n        ages[\"a\"] = 1\n        5\n    }\n}))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors("int Fill(mut Map<string, int> m) {\n    m[\"a\"] = 1\n    return 1\n}\n\nint Size(Map<string, int> m, int n) => n\n\nmut ages = Map<string, int>()\nprint(Size(ages, Fill(mut ages)))"));
        Clean("int Fill(mut Map<string, int> m) {\n    m[\"a\"] = 1\n    return 1\n}\n\nint Size(Map<string, int> m, int n) => n\n\nmut ages = Map<string, int>()\nprint(Size(ages, 0) + Fill(mut ages))"); // the call around the read has ended
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("int Fill(mut Map<int, int> t) {\n    t[1] = 1\n    return 1\n}\n\nmut ages = Map<int, int>()\nprint(ages[Fill(mut ages)] ?? 0)")); // a read whose key changes the map
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("int Fill(mut Map<int, int> t) {\n    t[1] = 1\n    return 1\n}\n\nmut ages = Map<int, int>()\nprint(ages.ContainsKey(Fill(mut ages)))")); // a lookup whose key changes the map
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 2)], Errors("mut ages = Map<int, int>()\nprint(ages[ages.Remove(1) ?? 0] ?? 0)")); // a read whose key removes an entry
        var people = "data NotFound\n\nint | NotFound Find(int id) => NotFound\n\ndata People(Map<string, int> Ages, Map<string, int> Ids)\n\nint Size(Map<string, int> m, int n) => n\n\nmut p = People(Map<string, int>(), Map<string, int>())\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 12)], Errors(people + "print(Size(p.Ages, Find(2) else {\n    NotFound => {\n        p.Ages[\"a\"] = 1\n        5\n    }\n}))")); // a write through a path into the map the call holds
        Clean(people + "print(Size(p.Ids, Find(2) else {\n    NotFound => {\n        p.Ages[\"a\"] = 1\n        5\n    }\n}))"); // two fields of one variable are two values
    }

    [Fact]
    public void A_map_in_a_field_takes_an_entry_through_a_path_from_a_mut_variable()
    {
        // M4, M9: a path of data fields from a `mut` variable reaches the map it writes into, as a `mut` method reaches a list (M5), and
        // changes the variable; no member but a field is a map, and nothing reachable through a variable declared without `mut` changes
        const string box = "data Box(Map<string, int> M, int N)\ndata Outer(Box B)\n\n";
        Clean(box + "mut b = Box(Map<string, int>(), 0)\nb.M[\"a\"] = 1\nprint(b)");
        Clean(box + "mut o = Outer(Box(Map<string, int>(), 0))\no.B.M[\"a\"] = 1\nprint(o)");
        Clean(box + "void Put(mut Box x) {\n    x.M[\"a\"] = 1\n}\n\nmut b = Box(Map<string, int>(), 0)\nPut(mut b)\nprint(b)");
        Clean(box + "int Reset(mut Box x) {\n    x = Box(Map<string, int>(), 1)\n    return 2\n}\n\nmut b = Box(Map<string, int>(), 0)\nb.M[\"a\"] = Reset(mut b)\nprint(b)"); // M4: the value is made before the write
        Assert.Equal([(ErrorIds.AssignImmutable, 5)], Errors(box + "b = Box(Map<string, int>(), 0)\nb.M[\"a\"] = 1"));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors(box + "mut b = Box(Map<string, int>(), 0)\nf = (int x) => { b.M[\"a\"] = x }\nf(1)\nprint(b)")); // F11
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(box + "mut b = Box(Map<string, int>(), 0)\nb.M[1] = 1")); // T1: a key
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(box + "mut b = Box(Map<string, int>(), 0)\nb.M[\"a\"] = \"b\"")); // a value
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(box + "Box? Find() => null\n\nmut b = Find()\nb.M[\"a\"] = 1")); // N2, where the path is read, and nothing more
        Clean("data Pocket(Map<string, int>? M)\n\nmut p = Pocket(Map<string, int>())\nif p.M != null {\n    p.M[\"a\"] = 1\n}\nprint(p)"); // N3: the last field known not null
        Assert.Equal([(ErrorIds.NullableUnchecked, 4)], Errors("data Pocket(Map<string, int>? M)\n\nmut p = Pocket(Map<string, int>())\np.M[\"a\"] = 1")); // and not known
    }

    [Fact]
    public void A_map_s_key_is_any_type_that_compares_by_content()
    {
        // M9: a key is a value of a type `==` compares by content (section 4, the owner, 2026-10-30, "Any type with =="): an enum, a time,
        // a `data` value of such fields, a field of a union of them among them (D3), a list of such items, a type that holds itself
        // through a list; a map, a function value and a file take no `==` (T18), so they are no key
        Clean("enum Tier { Free, Pro }\n\nmut m = Map<Tier, int>()\nm[Tier.Pro] = 1\nprint(m[Tier.Pro] ?? 0)");
        Clean("data P(int X, string Name)\n\nmut m = Map<P, int>()\nm[P(1, \"a\")] = 1\nprint(m[P(1, \"a\")] ?? 0)");
        Clean("mut m = Map<List<string>, int>()\nmut k = List<string>()\nk.Add(\"a\")\nm[k] = 1\nprint(m[k] ?? 0)");
        Clean("data Tag(string? Note, List<int> Ids)\n\nm = Map<Tag, int>()\nprint(m)"); // a nullable field and a list field
        Clean("data Tree(int V, List<Tree> Kids)\n\nm = Map<Tree, int>()\nprint(m)");
        Clean("m = Map<duration, int>()\nprint(m)");
        Clean("data Pair<T>(T A, T B)\n\nm = Map<Pair<int>, int>()\nprint(m)");
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("m = Map<Map<int, int>, int>()\nprint(m)")); // `==` between two maps
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("m = Map<List<Map<int, int>>, int>()\nprint(m)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("m = Map<() => int, int>()\nprint(m)"));
    }

    [Fact]
    public void A_map_of_nullable_values_reads_a_missing_entry_and_a_null_one_alike()
    {
        // M9 with N1: `T?` of a nullable `T` is `T` (section 4, the owner, 2026-10-30, "Flatten, as C#"), so `m[k]` and `Remove` give `int?`
        Assert.Equal("int?", TypeOf("m = Map<string, int?>()\nn = m[\"a\"]\nprint(n)", "n"));
        Assert.Equal("string?", TypeOf("mut m = Map<int, string?>()\nn = m.Remove(1)\nprint(n)", "n"));
        Clean("mut m = Map<string, int?>()\nm[\"a\"] = null\nm[\"b\"] = 2\nprint(m[\"a\"] ?? 0)");
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("m = Map<string, int?>()\nprint(m[\"a\"] + 1)"));
        // N11: values of a type parameter, whose `T?` is the type that fills it where that type is nullable already
        Clean("T? ValueAt<T>(Map<string, T> m, string k) => m[k]\n\nmut ages = Map<string, int?>()\nprint(ValueAt(ages, \"a\") ?? -1)");
        Assert.Equal([(ErrorIds.NoText, 3)], Errors("void F<T>(T x) {\n    m = Map<string, T>()\n    print(m)\n}\n\nF(1)")); // A7: `T` declares no text
    }

    [Fact]
    public void A_map_has_Count_ContainsKey_Remove_and_Clear()
    {
        // M9: C#'s names and Rust's `Remove` (section 4, the owner, 2026-10-30, "C# names, Rust's Remove"); `Remove` and `Clear` change
        // the map (M5), `ContainsKey` and `Count` read it
        Assert.Equal("int", TypeOf("m = Map<string, int>()\nn = m.Count\nprint(n)", "n"));
        Assert.Equal("bool", TypeOf("m = Map<string, int>()\nb = m.ContainsKey(\"a\")\nprint(b)", "b"));
        Assert.Equal("int?", TypeOf("mut m = Map<string, int>()\nn = m.Remove(\"a\")\nprint(n)", "n"));
        Clean("mut m = Map<string, int>()\nm.Remove(\"a\")\nm.Clear()\nprint(m)");
        Clean("void Empty(mut Map<int, int> t) {\n    t.Clear()\n}\n\nmut m = Map<int, int>()\nEmpty(mut m)\nprint(m)");
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("m = Map<string, int>()\nm.Remove(\"a\")\nprint(m)"));
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("m = Map<string, int>()\nm.Clear()\nprint(m)"));
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("void F(Map<int, int> m) {\n    m.Clear()\n}\n\nF(Map<int, int>())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("m = Map<string, int>()\nprint(m.ContainsKey(1))")); // T1: a key
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut m = Map<string, int>()\nm.Remove(1)\nprint(m)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut m = Map<string, int>()\nm.Remove()\nprint(m)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut m = Map<string, int>()\nm.Clear(1)\nprint(m)"));
        Assert.Equal([(ErrorIds.CaptureAssign, 2)], Errors("mut m = Map<string, int>()\nf = () => m.Clear()\nf()\nprint(m)")); // F11
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("m = Map<string, int>()\nprint(m.Length)")); // V10
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("Map<string, int>? m = null\nprint(m.Count)")); // N2
    }

    [Fact]
    public void A_mut_method_of_a_map_changes_what_a_call_still_holds()
    {
        // M7: `Remove` and `Clear` change the map they are called on, in an arm's statement and against a `mut` argument of the same call;
        // a read of the map in `Remove`'s own key is a value of its own (M9), which holds nothing of the map, so whether `Add`'s exception
        // holds for another method, which section 14 leaves open, does not arise for it
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nint Size(Map<string, int> m, int n) => n\n\nmut ages = Map<string, int>()\nprint(Size(ages, Find(2) else {\n    NotFound => {\n        ages.Remove(\"a\")\n        5\n    }\n}))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nint Size(Map<string, int> m, int n) => n\n\nmut ages = Map<string, int>()\nprint(Size(ages, Find(2) else {\n    NotFound => {\n        ages.Clear()\n        5\n    }\n}))"));
        Clean("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nint Size(Map<string, int> m, int n) => n\n\nmut ages = Map<string, int>()\nprint(Size(ages, 0) + (Find(2) else {\n    NotFound => {\n        ages.Clear()\n        5\n    }\n}))"); // the call around the read has ended
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("string Key(mut Map<string, int> m) {\n    m[\"b\"] = 1\n    return \"a\"\n}\n\nmut ages = Map<string, int>()\nprint(ages.Remove(Key(mut ages)) ?? 0)"));
        Clean("mut names = Map<string, string>()\nnames[\"a\"] = \"b\"\nprint(names.Remove(names[\"a\"] ?? \"\") ?? \"\")"); // a read of the receiver in its own argument
    }

    [Fact]
    public void A_loop_over_a_map_names_its_entry_or_its_key_and_value()
    {
        // C6: `for e in map` gives `e.Key` and `e.Value`, `for k, v in map` names both under any two names (section 4, the owner,
        // 2026-10-30, "Key and Value, as C#"); two names over a list or a range are `type-mismatch` (C6, proposed: section 4 gives the
        // form over a map alone)
        Clean("m = Map<string, int>()\nfor e in m {\n    string k = e.Key\n    int v = e.Value\n    print(k)\n    print(v)\n}");
        Clean("m = Map<string, List<int>>()\nfor name, items in m {\n    string k = name\n    List<int> v = items\n    print(k)\n    print(v)\n}");
        Clean("mut m = Map<string, int>()\nfor k, v in m {\n    m.Remove(k)\n    m[k] = v + 1\n}\nprint(m)"); // the loop walks the map as it was (C6)
        Clean("m = Map<string, int>()\nfor k, v in m {\n    f = () => v + 1\n    print(f())\n}"); // a name of its own, which a lambda reads (F15)
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nfor a, b in xs {\n    print(a)\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("for a, b in 1..3 {\n    print(a)\n}"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("m = Map<string, int>()\nfor e in m {\n    print(e.Name)\n}")); // V10
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("m = Map<string, int>()\nfor k, v in m {\n    v = 1\n}"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("m = Map<string, int>()\nfor k, k in m {\n    print(k)\n}")); // V9
    }

    [Fact]
    public void Two_names_over_a_class_with_Count_NameAt_and_ValueAt_are_not_supported()
    {
        // C6: two names over an instance of a class walk it as the index loop `for i in 0..<p.Count { name = p.NameAt(i); value = p.ValueAt(i) }`
        // (section 4, the owner, 2026-11-04; section 12, the owner, 2026-11-02), which the build does not make: `not supported` at the
        // collection, and nothing more of the two names (E1), where that loop, read at the loop's place, finds a `Count` field or property
        // and methods `NameAt` and `ValueAt` that the call with one `int` fits, weighed as a call is, a default for a second parameter and
        // a widening of the `int` among them (section 4, the owner, 2026-11-06, #39, comment 6681669642), each of the instance and visible
        // there (F9; proposed, C6: a `Count` of an `int` and a result of each method); one name over such a class, and two names over a
        // class of another shape, stay `type-mismatch` (C6, proposed)
        const string Members = "    pub string NameAt(int i) => \"n\"\n\n    pub string ValueAt(int i) => \"v\"\n}\n\n";
        const string Walk = "p = Pairs()\nfor name, value in p {\n    int n = name\n    print(\"{n}={value}\")\n}";
        const string Text = "two names over a `Pairs`, the walk of a class by its `Count`, `NameAt` and `ValueAt` (C6)";
        Assert.Equal([$"10: {Text}"], NotSupported("class Pairs {\n    pub int Count => 2\n\n" + Members + Walk)); // a property
        Assert.Equal([$"10: {Text}"], NotSupported("class Pairs {\n    pub int Count = 2\n\n" + Members + Walk)); // a field
        Assert.Equal([$"12: {Text}"], NotSupported("class Base {\n    pub int Count => 2\n}\n\nclass Pairs : Base {\n" + Members + Walk)); // from the base
        Assert.Equal([$"9: {Text}"], NotSupported("class Pairs {\n    pub int Count => 2\n\n    string NameAt(int i) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n\n    pub void Show(Pairs p) {\n        for name, value in p {\n            print(\"{name}={value}\")\n"
            + "        }\n    }\n}\n\nPairs().Show(Pairs())")); // a private `NameAt`, inside its class

        // the controls: two names over a map are read, and the other shapes stay `type-mismatch`
        Clean("mut m = Map<string, int>()\nm[\"a\"] = 1\nfor key, value in m {\n    print(\"{key}={value}\")\n}");
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub int Count => 2\n\n" + Members + "p = Pairs()\nfor item in p {\n    print(item)\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors("class Pairs {\n    pub int Count => 2\n\n    pub string NameAt(int i) => \"n\"\n}\n\n" + Walk));
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub int Count() => 2\n\n" + Members + Walk)); // `Count` a method
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub int Count => 2\n\n    pub string NameAt(string i) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // `NameAt` of a `string`
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    int Count = 2\n\n" + Members + Walk)); // a private `Count` field
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    int Count => 2\n\n" + Members + Walk)); // a private `Count` property
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub string Count = \"2\"\n\n" + Members + Walk)); // a `Count` field of a `string`
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub string Count => \"2\"\n\n" + Members + Walk)); // a `Count` property of a `string`
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub int Count => 2\n\n    string NameAt(int i) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // a private `NameAt`, outside its class
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub int Count => 2\n\n    pub static string NameAt(int i) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // a `static` `NameAt`
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors("class Pairs {\n    pub int Count => 2\n\n    pub void NameAt(int i) {\n        print(i)\n    }\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // a `void` `NameAt`
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub static int Count = 2\n\n" + Members + Walk)); // a `static` field named `Count`
        Assert.Equal([$"12: {Text}"], NotSupported("class Pairs {\n    pub int Count => 2\n\n    pub string NameAt(string s) => s\n\n" + Members + Walk)); // one `NameAt` of two fits
        Assert.Equal([$"10: {Text}"], NotSupported("class Pairs {\n    pub int Count => 2\n\n    pub string NameAt(int i, int pad = 0) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // a default for a second parameter, as the call `p.NameAt(i)` takes it
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors("class Pairs {\n    pub int Count => 2\n\n    pub string NameAt(int i, int pad) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // its control: a second parameter with no default, which the call leaves without an argument
        Assert.Equal([$"10: {Text}"], NotSupported("class Pairs {\n    pub int Count => 2\n\n    pub string NameAt(long i) => \"n\"\n\n"
            + "    pub string ValueAt(int i) => \"v\"\n}\n\n" + Walk)); // a `long`, to which the `int` of the index widens (T8)
    }

    [Fact]
    public void A_double_or_a_float_key_compares_as_C_s_Equals()
    {
        // M9: a `double` or a `float` key, alone or in a field of a data key, NaN finding NaN and -0.0 finding 0.0 (section 4, the owner,
        // 2026-10-30, "As C#")
        Clean("mut m = Map<double, int>()\nm[1.5] = 1\nprint(m[1.5] ?? 0)");
        Clean("m = Map<float, string>()\nprint(m)");
        Clean("data P(int X, double Y)\n\nmut m = Map<P, int>()\nm[P(1, 0.5)] = 1\nprint(m)");
        Clean("data P(float? Y)\n\nm = Map<List<P>, int>()\nprint(m)"); // a field of a `float?`, in a list's items ("As plain double")
    }

    [Fact]
    public void Two_lists_compare_by_their_items()
    {
        // M9: `==` and `!=` on two lists of one type, equal counts and equal items in order, each pair by `==` (section 4, the owner,
        // 2026-10-30, "By items, as Rust"); items `==` does not take are `type-mismatch`, and a call that changes a list the other side
        // still holds is `changed-while-held` (M7)
        Clean("xs = List<int>()\nys = List<int>()\nprint(xs == ys)\nprint(xs != ys)");
        Clean("xs = List<List<string>>()\nprint(xs == List<List<string>>())");
        Clean("data P(int X, double Y)\n\nxs = List<P>()\nprint(xs == xs)");
        Clean("xs = List<double>()\nprint(xs == xs)"); // IEEE's `==` on each pair of items, as Rust
        Clean("enum Tier { Free, Pro }\n\nxs = List<Tier>()\nprint(xs == xs)");
        Clean("List<int> Grown(mut List<int> t) {\n    t.Add(9)\n    return t\n}\n\nmut xs = List<int>()\nprint(Grown(mut xs) == xs)"); // the call runs before the read
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("xs = List<int>()\nys = List<long>()\nprint(xs == ys)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nprint(xs == 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int>()\nprint(xs < xs)")); // no order
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<Map<int, int>>()\nprint(xs == xs)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<() => int>()\nprint(xs == xs)"));
        Clean("xs = List<int | string>()\nprint(xs == xs)"); // items of a union by their case and their value (section 4, "Case and value, as Rust")
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = List<int | () => int>()\nprint(xs == xs)")); // a case `==` does not take
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("List<int> Grown(mut List<int> t) {\n    t.Add(9)\n    return t\n}\n\nmut xs = List<int>()\nprint(xs == Grown(mut xs))")); // the record's `xs == F(mut xs)`
    }

    [Fact]
    public void A_data_value_that_holds_a_map_a_function_a_file_or_a_socket_takes_no_equality()
    {
        // D3, M9: `==` on a data value that holds a map or a function value, at any depth: a field, a field of a field, an item, a case of
        // a union and a derived type's field, is `type-mismatch` at the `==`, and such a value is no key (section 4, the owner, 2026-10-30,
        // "type-mismatch"); so is one that holds a file or a socket (section 4, the owner, 2026-10-30, "Handle ==": "type-mismatch")
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data Box(Map<string, int> M)\n\na = Box(Map<string, int>())\nb = Box(Map<string, int>())\nprint(a == b)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data Rule((int) => int Apply)\n\nr = Rule(x => x)\nprint(r != r)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data In(List<Map<int, int>> Ms)\ndata Out(int A, In I)\n\no = Out(1, In(List<Map<int, int>>()))\nprint(o == o)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data U(int | () => int V)\n\nu = U(1)\nprint(u == u)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data Shape(int Id)\ndata Tagged(Map<int, int> Tags) : Shape\n\nvoid Same(Shape a, Shape b) {\n    print(a == b)\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data Box(Map<string, int> M)\n\nxs = List<Box>()\nprint(xs == xs)")); // a list of them
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data Box(Map<string, int> M)\n\nm = Map<Box, int>()\nprint(m)")); // no key
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data Rule((int) => int Apply)\n\nm = Map<List<Rule>, int>()\nprint(m)"));
        Clean("data Box(List<int> Items)\n\na = Box(List<int>())\nprint(a == a)"); // a list compares by its items
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data H(File F)\n\nvoid Same(H a, H b) {\n    print(a == b)\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data H(List<TcpStream> Ss)\n\nvoid Same(H a, H b) {\n    print(a != b)\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data H(TcpListener? L)\n\nvoid Same(H a, H b) {\n    print(a == b)\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data H(File F)\n\nm = Map<H, int>()\nprint(m)")); // no key
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data H(TcpListener? L)\n\nm = Map<List<H>, int>()\nprint(m)"));

        // each instance of a generic data type is read with its own type arguments: `Box<int>`, read first, does not stand for
        // `Box<Map<int, int>>` or `Box<() => int>`
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data Box<T>(T V)\ndata K(Box<int> A, Box<Map<int, int>> B)\n\nm = Map<K, int>()\nprint(m)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data Box<T>(T V)\ndata P(Box<int> A, Box<() => int> B)\n\nvoid Same(P a, P b) {\n    print(a == b)\n}\n\nprint(1)"));
        Clean("data Box<T>(T V)\ndata K(Box<int> A, Box<string> B)\n\nm = Map<K, int>()\nprint(m)"); // both instances are keys

        // and an instance inside one of its own type through a type argument, the inner `Box` of `Box<Box<Map<int, int>>>`, is read too: the
        // walk stops at a data type whose fields name it, a generic one, which the build says `not supported` to whatever its type arguments
        // (D1, T19, in `DataTests`), or one that is not generic, whose fields the walk read where it met the type first
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data Box<T>(T V)\n\nm = Map<Box<Box<Map<int, int>>>, int>()\nprint(m)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("data Box<T>(T V)\n\nvoid Same(Box<Box<() => int>> a, Box<Box<() => int>> b) {\n    print(a == b)\n}\n\nprint(1)"));
        Clean("data Box<T>(T V)\n\nm = Map<Box<Box<int>>, int>()\nprint(m)");

        // so the walk stops at `Outer`, whose field names it, and reads no `Map` behind it, as a key and under `==`: the build says
        // `not supported` to `Outer<int>` (D1, T19, in `DataTests`)
        Clean("data Outer<T>(Outer<Map<int, int>>? O, T V)\n\nm = Map<Outer<int>, int>()\nprint(m)");
        Clean("data Outer<T>(Outer<Map<int, int>>? O, T V)\n\nvoid Same(Outer<int> a, Outer<int> b) {\n    print(a == b)\n}\n\nprint(1)");
    }

    [Fact]
    public void A_union_compares_by_its_case_and_its_value()
    {
        // section 4, the owner, 2026-10-30, "Case and value, as Rust": `==` on two values of a union compares the case, then the value,
        // alone, as an item and in a field; a union of cases `==` takes is a key, and one with a case `==` does not take is `type-mismatch`,
        // as a value and as a key; a union beside a value of one of its cases is `type-mismatch` on either side, as Rust refuses
        // `Some(5) == 5` (section 4, the owner, 2026-10-30, "Refuse, as Rust")
        Clean("int | string a = 1\nint | string b = \"1\"\nprint(a == b)\nprint(a != b)");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("int | string a = 1\nprint(a == 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("int | string a = 1\nprint(\"1\" != a)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("int | long a = 1\nprint(a == 1)")); // a value of one of its cases, refused as the rest (D3, "Refuse, as Rust")
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("List<int> l = List<int>()\nList<int> | Map<int, int> u = l\nprint(l == u)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("List<int> l = List<int>()\nList<int> | Map<int, int> u = l\nprint(u == l)"));
        Clean("m = Map<int | string, int>()\nprint(m)");
        Clean("m = Map<List<int | string>, int>()\nprint(m)");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("int | () => int a = 1\nprint(a == a)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("m = Map<int | Map<int, int>, int>()\nprint(m)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("int | string a = 1\nbool b = true\nprint(a == b)")); // a `bool` is no case of the union
    }

    [Fact]
    public void A_list_of_double_items_in_a_data_value_or_a_key_compares_as_C_s_Equals()
    {
        // D3, M9: a list of `double` or `float` items in a data value under `==`, or in a key, compares its items as C#'s `Equals`, so that
        // the value equals itself and the key is found again (section 4, the owner, 2026-10-30, "Equals inside data/keys")
        Clean("data P(List<double> Y)\n\na = P(List<double>())\nprint(a == a)");
        Clean("data P(List<List<float>> Y)\n\nm = Map<P, int>()\nprint(m)");
        Clean("m = Map<List<double>, int>()\nprint(m)");
        Clean("data P(List<double> Y)\n\nxs = List<P>()\nprint(xs == xs)");
    }

    [Fact]
    public void A_key_of_a_nullable_type_is_read_and_null_is_one_of_its_keys()
    {
        // M9 with N10: a key of a nullable type of a key's type, `null` one of its keys, compares as `==` compares two nullable values,
        // `null` equal to `null` alone, and a `double?` or a `float?` one's value as a `double` key's (section 4, the owner, 2026-10-30,
        // "As plain double"; for the other types an assumption there); so does a list of such items in a key, and a `data` key that holds one
        Clean("mut m = Map<int?, string>()\nm[null] = \"none\"\nm[1] = \"one\"\nint? k = null\nprint(m[k] ?? \"\")\nprint(m.ContainsKey(null))\nprint(m.Remove(1) ?? \"\")");
        Clean("m = Map<string?, int>()\nprint(m)");
        Clean("m = Map<char?, int>()\nprint(m)");
        Clean("mut m = Map<double?, int>()\nm[null] = 1\nm[0.5] = 2\nprint(m[0.5] ?? 0)");
        Clean("m = Map<float?, int>()\nprint(m)");
        Clean("enum Tier { Free, Pro }\n\nm = Map<Tier?, int>()\nprint(m)");
        Clean("data P(int X)\n\nm = Map<P?, int>()\nprint(m)");
        Clean("m = Map<List<int?>, int>()\nprint(m)");
        Clean("m = Map<List<int>?, int>()\nprint(m)");
        Clean("data P(List<double?> Xs)\n\nm = Map<P, int>()\nprint(m)");
        Clean("mut m = Map<int?, string>()\nm[2] = \"a\"\nfor k, v in m {\n    print(k ?? 0)\n    print(v)\n}");
    }

    [Fact]
    public void A_list_of_nullable_items_compares_each_pair_as_two_nullable_values()
    {
        // M9 with N10: `==` on two lists of nullable items compares each pair as `==` compares two nullable values, `null` equal to `null`
        // alone, a `double?` or a `float?` one's value by IEEE's `==` where the lists stand alone and as C#'s `Equals` in a `data` value
        // (section 4, the owner, 2026-10-30, "As plain double"; for the other types an assumption there)
        Clean("xs = List<int?>()\nprint(xs == xs)\nprint(xs != List<int?>())");
        Clean("xs = List<double?>()\nprint(xs == xs)");
        Clean("xs = List<List<string?>>()\nprint(xs == xs)");
        Clean("data P(int X)\n\nxs = List<P?>()\nprint(xs == xs)");
        Clean("xs = List<List<float>?>()\nprint(xs == xs)");
        Clean("data P(List<double?> Xs)\n\na = P(List<double?>())\nprint(a == a)");
    }

    [Theory]
    [InlineData("m = Map<Map<int, int>?, int>()\nprint(m)", 1)]
    [InlineData("m = Map<File?, int>()\nprint(m)", 1)]
    [InlineData("m = Map<List<Map<int, int>?>, int>()\nprint(m)", 1)]
    [InlineData("xs = List<Map<int, int>?>()\nprint(xs == xs)", 2)]
    [InlineData("xs = List<TcpStream?>()\nprint(xs == xs)", 2)]
    public void A_nullable_key_or_item_of_a_type_eq_does_not_take_is_type_mismatch(string program, int line)
    {
        // M9, T18: the nullable type of a map, a file or a socket compares by nothing, as its type does (section 4, assumed: the reading
        // for nullable keys and items; the type itself, the owner, 2026-10-30, "type-mismatch")
        Assert.Equal([(ErrorIds.TypeMismatch, line)], Errors(program));
    }

    [Fact]
    public void The_entry_of_a_loop_over_a_map_is_a_value_of_Entry()
    {
        // C6: `for e in map` names a value of the built-in data type `Entry<K, V>` with `Key` and `Value`, as C#'s `KeyValuePair` (section 4,
        // the owner, 2026-10-30, "A value, as C#"): it is printed, passed, kept, compared and read in a lambda, and its type is written;
        // a program's own `Entry` is `redeclared`, a reading section 4 marks assumed
        Clean("m = Map<string, int>()\nfor e in m {\n    print(e)\n}");
        Clean("void Show(Entry<string, int> e) {\n    print(e.Key)\n}\n\nm = Map<string, int>()\nfor e in m {\n    Show(e)\n}");
        Clean("m = Map<string, List<int>>()\nmut kept = List<Entry<string, List<int>>>()\nfor e in m {\n    kept.Add(e)\n}\nprint(kept)");
        Clean("m = Map<string, int>()\nfor e in m {\n    f = () => e.Value + 1\n    print(f())\n    print(e == e)\n}");
        Assert.Equal("List<Entry<string, int>>", TypeOf("m = Map<string, int>()\nmut kept = List<Entry<string, int>>()\nfor e in m {\n    kept.Add(e)\n}\nprint(kept)", "kept"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data Entry(int X)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("m = Map<string, int>()\nfor e in m {\n    int v = e\n    print(v)\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("m = Map<string, Map<int, int>>()\nfor e in m {\n    print(e == e)\n}")); // D3: it holds a map
    }

    [Fact]
    public void A_program_makes_an_Entry_by_its_name_and_copies_one_by_with()
    {
        // C6, D5: `Entry(k, v)` makes an `Entry<K, V>` and `e with { Value = v }` copies one, as every data type (section 4, the owner,
        // 2026-10-30, "Both, as a data type")
        Clean("x = Entry(\"a\", 1)\nprint(x)\nprint(x.Key)");
        Assert.Equal("Entry<string, int>", TypeOf("x = Entry(\"a\", 1)\nprint(x)", "x"));
        Clean("m = Map<string, int>()\nfor e in m {\n    print(Entry(e.Key, 2))\n    print(e with { Value = 2 })\n}");
        Clean("Entry<string, List<int>> y = Entry(Key: \"b\", Value: List<int>())\nprint(y with { Key = \"c\" })");
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("m = Map<string, int>()\nfor e in m {\n    print(e with { Value = \"two\" })\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("Entry<string, int> x = Entry(1, \"a\")\nprint(x)"));
    }

    [Fact]
    public void An_item_of_a_mut_list_is_written_through_its_index()
    {
        // M9, M4: `xs[i] = v` on a `mut` variable or parameter (section 4, the owner, 2026-10-30, "As C# and Rust"), the value first, so a
        // `mut` argument in the value changes the list before the write (M4); an arm's write changes what a call holds (M7)
        Clean("mut xs = List<int>()\nxs.Add(1)\nxs[0] = 2\nprint(xs)");
        Clean("void Set(mut List<string> ys) {\n    ys[0] = \"b\"\n}\n\nmut xs = List<string>()\nxs.Add(\"a\")\nSet(mut xs)\nprint(xs)");
        Clean("mut xs = List<long>()\nxs.Add(1)\nbyte i = 0\nxs[i] = 2\nprint(xs)"); // an index of any integer type, a value that widens (T8)
        Clean("int Grow(mut List<int> ys) {\n    ys.Add(5)\n    return 7\n}\n\nmut xs = List<int>()\nxs.Add(1)\nxs[0] = Grow(mut xs)\nprint(xs)");
        Clean("mut xs = List<List<int>>()\nxs.Add(List<int>())\nxs.Add(List<int>())\nxs[0] = xs[1]\nprint(xs)");
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("xs = List<int>()\nprint(xs)\nxs[0] = 1"));
        Assert.Equal([(ErrorIds.AssignImmutable, 2)], Errors("void Set(List<int> xs) {\n    xs[0] = 1\n}\n\nSet(List<int>())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = List<int>()\nxs[0] = \"a\""));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = List<int>()\nxs[\"a\"] = 1")); // T2: an index
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("mut List<int>? xs = null\nxs[0] = 1\nprint(xs)")); // N2
        Assert.Equal([(ErrorIds.NullableUnchecked, 2)], Errors("mut m = Map<string, List<int>>()\nm[\"a\"][0] = 1"));
        Clean("mut List<int>? xs = List<int>()\nif xs != null {\n    xs[0] = 1\n}\nprint(xs)"); // N3: known not null
        Assert.Equal([(ErrorIds.CaptureAssign, 2)], Errors("mut xs = List<int>()\nf = (int x) => { xs[0] = x }\nf(1)\nprint(xs)")); // F11
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nint Size(List<int> ys, int n) => n\n\nmut xs = List<int>()\nprint(Size(xs, Find(2) else {\n    NotFound => {\n        xs[0] = 1\n        5\n    }\n}))"));
    }

    [Fact]
    public void An_item_of_a_list_in_a_field_is_written_through_a_path_from_a_mut_variable()
    {
        // M4, M9: a path of data fields from a `mut` variable reaches the list whose item it writes, as it reaches a map's entry, and
        // changes the variable; a member that is no field is not assigned through, as in a path assignment
        const string box = "data Box(List<int> Items, int N)\ndata Outer(Box B)\n\n";
        Clean(box + "mut b = Box(List<int>(), 0)\nb.Items.Add(1)\nb.Items[0] = 2\nprint(b)");
        Clean(box + "mut o = Outer(Box(List<int>(), 0))\no.B.Items.Add(1)\no.B.Items[0] = 2\nprint(o)");
        Clean(box + "void Set(mut Box x) {\n    x.Items[0] = 1\n}\n\nmut b = Box(List<int>(), 0)\nb.Items.Add(0)\nSet(mut b)\nprint(b)");
        Assert.Equal([(ErrorIds.AssignImmutable, 5)], Errors(box + "b = Box(List<int>(), 0)\nb.Items[0] = 1"));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors(box + "mut b = Box(List<int>(), 0)\nf = (int x) => { b.Items[0] = x }\nf(1)\nprint(b)")); // F11
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(box + "mut b = Box(List<int>(), 0)\nb.Items[0] = \"a\""));
        Assert.Equal([(ErrorIds.AssignImmutable, 2)], Errors("mut s = \"ab\"\ns.Bytes[0] = 65\nprint(s)")); // T15: `Bytes` is no field
        Clean("data Pocket(List<int>? Items)\n\nmut p = Pocket(List<int>())\nif p.Items != null {\n    p.Items[0] = 1\n}\nprint(p)"); // N3: the last field known not null
        Assert.Equal([(ErrorIds.NullableUnchecked, 4)], Errors("data Pocket(List<int>? Items)\n\nmut p = Pocket(List<int>())\np.Items[0] = 1")); // and not known
    }

    // ---- list literals (M11) -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("xs = [1, 2]\nprint(xs)", "List<int>")]
    [InlineData("xs = [1, 2L]\nprint(xs)", "List<long>")]
    [InlineData("xs = [1.5, 2]\nprint(xs)", "List<double>")]
    [InlineData("xs = [\"a\", \"b{1}\"]\nprint(xs)", "List<string>")]
    [InlineData("xs = [[1], [2, 3]]\nprint(xs)", "List<List<int>>")]
    [InlineData("xs = [[1], []]\nprint(xs)", "List<List<int>>")]
    [InlineData("n = 5L\nxs = [n, 1]\nprint(xs)", "List<long>")]
    [InlineData("Bytes xs = [1, 255]\nprint(xs)", "Bytes")]
    [InlineData("List<int>? xs = [1]\nprint(xs)", "List<int>?")]
    [InlineData("List<int?> xs = [1, null]\nprint(xs)", "List<int?>")]
    [InlineData("List<int | string> xs = [1, \"a\"]\nprint(xs)", "List<int | string>")]
    public void A_list_literal_takes_the_list_type_where_one_stands_and_else_its_items_type(string program, string type)
    {
        // M11: the type where one stands (section 4, the owner, 2026-10-30, "[1, 2, 3], as C#"), and where none stands the type its
        // items give, as T27 infers a type parameter ("From its items"): a literal takes what the others fix, literals alone the type a
        // constant of them has, and an inner `[]` the type its sibling gives
        Assert.Equal(type, TypeOf(program, "xs"));
    }

    [Theory]
    [InlineData("x = []\nprint(x)", ErrorIds.CannotInfer, 1)]
    [InlineData("x = [1, \"a\"]\nprint(x)", ErrorIds.CannotInfer, 1)]
    [InlineData("x = [1, null]\nprint(x)", ErrorIds.TypeMismatch, 1)]
    [InlineData("Bytes b = [1, 300]\nprint(b)", ErrorIds.ConstantOverflow, 1)]
    [InlineData("List<int> xs = [1,\n    \"a\"]\nprint(xs)", ErrorIds.TypeMismatch, 2)]
    [InlineData("n = 5L\nList<int> xs = [n]\nprint(xs)", ErrorIds.NarrowingConversion, 2)]
    [InlineData("int x = [1]\nprint(x)", ErrorIds.TypeMismatch, 1)]
    [InlineData("xs = [1]\n[2]\nprint(xs)", ErrorIds.Syntax, 2)]
    [InlineData("void Fill(mut List<int> v) {\n    v.Add(1)\n}\n\nFill(mut [1])", ErrorIds.MutAtCall, 5)]
    public void A_list_literal_that_no_type_reaches_or_whose_items_do_not_fit_is_an_error(string program, string id, int line)
    {
        // M11 with T27 (`cannot-infer`), N6 (`null` with no nullable type to take), L17 (an item literal that does not fit), T1 and T7
        // (an item of another type), F5 (a value on its own is no statement) and M7 (a literal is no variable after `mut`)
        Assert.Equal([(id, line)], Errors(program));
    }

    [Fact]
    public void A_list_literal_that_nothing_types_has_its_own_cannot_infer_text()
    {
        // M11 with T27: `[]` and items of no one type keep the text of a list literal, which names no argument, where a call's text names
        // the argument that gives a type parameter nothing
        Assert.Equal("`[]` has no item type, and no list type stands where it does: `List<int> xs = []` (M11, T27)", Assert.Single(Check("x = []\nprint(x)").Diagnostics.Items).Message);
        Assert.Equal("the items have no one type, and no list type stands where the list does (M11, T27)", Assert.Single(Check("x = [1, \"a\"]\nprint(x)").Diagnostics.Items).Message);
    }

    [Fact]
    public void A_list_literal_argument_takes_its_parameter_s_type()
    {
        // M11: `Take([1, 2])` (the owner, 2026-10-30, "[1, 2, 3], as C#"): the literal is read under its parameter's type, as a number
        // literal is (L17), takes what the other arguments fix and fixes what they leave open (T27), and picks among functions of one
        // name by its items (F13, F14)
        Clean("int Count(Bytes b) => b.Count\nprint(Count([1, 2, 255]))");
        Clean("T First<T>(List<T> items) => items[0]\nprint(First([1, 2]))");
        Clean("T Pick<T>(T a, T c) => a\nBytes bytes = [1]\nprint(Pick(bytes, [2, 255]))\nprint(Pick([4], bytes))");
        Clean("int Apply(List<(int) => int> fs) => fs[0](2)\nprint(Apply([x => x + 1]))");
        Clean("void Show(List<int> v) {\n    print(1)\n}\n\nvoid Show(List<string> v) {\n    print(2)\n}\n\nShow([\"a\"])\nShow([1])");
        Assert.Equal([(ErrorIds.CannotInfer, 2)], Errors("T Pick<T>(T a, T c) => a\nprint(Pick([1], [2L]))"));
        Assert.Equal([(ErrorIds.CannotInfer, 1), (ErrorIds.CannotInfer, 1)], Errors("x = [[], []]\nprint(x)")); // each `[]` its own, and none for the list around them (E1)
        Assert.Equal([(ErrorIds.ConstantOverflow, 2)], Errors("int Count(Bytes b) => b.Count\nprint(Count([1, 256]))"));

        // in a parameter `List<T>` the items of a literal of literals alone count as literal arguments of `T` (T27, section 4, assumed), so
        // they take the type of `T`'s other literals; an item that is not a literal gives `T` its own type, as any argument does
        const string pair = "List<T> Pair<T>(T a, List<T> b) => b\nList<T> Both<T>(List<T> a, List<T> b) => b\n\n";
        Assert.Equal("List<long>", TypeOf(pair + "xs = Pair(1L, [1])\nprint(xs)", "xs"));
        Assert.Equal("List<long>", TypeOf(pair + "xs = Pair(1, [2L])\nprint(xs)", "xs"));
        Assert.Equal("List<long>", TypeOf(pair + "xs = Both([1], [2L])\nprint(xs)", "xs"));
        Assert.Equal("List<int>", TypeOf(pair + "xs = Pair(1, [2, 3])\nprint(xs)", "xs"));
        Assert.Equal([(ErrorIds.NarrowingConversion, 5)], Errors(pair + "x = 5\nprint(Pair(1L, [x]))"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 5)], Errors(pair + "byte small = 1\nprint(Pair(small, [300]))"));
    }

    [Fact]
    public void A_list_literal_holds_nothing_of_an_item_while_an_item_after_it_changes_its_variable()
    {
        // M11 with M7: the list counts each item as it is made, as `Add` counts its item, so the `mut` call of an item after it meets nothing
        // the literal holds; a call around the literal holds its own arguments while the literal's items run
        const string grow = "List<int> Grow(mut List<int> list) {\n    list.Add(2)\n    return list\n}\n\n";
        Clean(grow + "mut xs = [1]\nprint([xs, Grow(mut xs), xs])");
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors(grow + "int G(List<int> a, List<List<int>> b) => a.Count + b.Count\nmut xs = [1]\nprint(G(xs, [Grow(mut xs)]))"));
    }

    [Fact]
    public void An_arm_of_else_that_leaves_adds_nothing_to_what_holds_after_the_call()
    {
        // N3: what holds after `n = Find(1) else { ... }` is what every way that reaches it keeps, and an arm that returns or throws
        // reaches nothing there, as C#'s analysis reads a branch that returns
        const string Size = "data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nstring? Name() => \"a\"\n\nint Size() {\n    mut s = Name()\n    if s == null {\n        return 0\n    }\n\n    n = Find(1) else {\n        NotFound => {\n            s = null\n            return 0\n        }\n    }\n\n    return n + s.Bytes.Count\n}\n\nprint(Size())";
        Clean(Size);

        // the positive control: an arm that recovers with a value reaches what follows, its `s` null
        Assert.Equal([(ErrorIds.NullableUnchecked, 20)], Errors(Size.Replace("            return 0\n        }", "            5\n        }", StringComparison.Ordinal)));
    }

    // E2 leaves a message free: it cites N2 for a nullable value a check would make fit, T7 for a narrowing of an integer and T29 of a
    // time, T23 for the other signedness and T1 for the rest, after the rule of the place where the place has one; a row holds the
    // citations, the part the compiler decides, and leaves the wording free
    [Theory]
    [InlineData("string? Find() => null\n\nstring s = Find()\nprint(s)", "(N2)")]
    [InlineData("long l = 1\nint i = l\nprint(i)", "(T7)")]
    [InlineData("longduration l = 1s\nduration d = l\nprint(d)", "(T29)")]
    [InlineData("int i = 1\nuint u = i\nprint(u)", "(T23)")]
    [InlineData("int i = \"a\"\nprint(i)", "(T1)")]
    [InlineData("string? Find() => null\n\nstring Name() => Find()\n\nprint(Name())", "(F2, N2)")]
    [InlineData(
        "string? Find() => null\n\nvoid Show(string s) {\n    print(s)\n}\n\nvoid Show(bool b) {\n    print(b)\n}\n\nShow(Find())",
        "(F13)", "`void Show(string s)` at line 3: argument 1 is a `string?` where a `string` is required: a nullable value without a check (N2)",
        "`void Show(bool b)` at line 7: argument 1 is a `string?` where a `bool` is required: a value of another type (T1)")]
    public void A_value_that_does_not_fit_cites_the_rule_that_gives_its_id(string program, params string[] cited)
    {
        var message = Assert.Single(Check(program).Diagnostics.Items).Message;
        Assert.All(cited, c => Assert.Contains(c, message, StringComparison.Ordinal));
        Assert.Equal(cited.Length, Regex.Count(message, @"\(([A-Z]\d+)(, [A-Z]\d+)*\)")); // and no rule beside them
    }

    // a type's name with its article: "an" before a vowel letter, "a" before a `u` (Types.A)
    [Fact]
    public void A_text_writes_a_type_s_name_with_its_article()
    {
        Assert.Contains("a `long` where an `int` is required", Assert.Single(Check("long l = 1\nint i = l\nprint(i)").Diagnostics.Items).Message, StringComparison.Ordinal);
        Assert.Contains("an `int` where a `uint` is required", Assert.Single(Check("int i = 1\nuint u = i\nprint(u)").Diagnostics.Items).Message, StringComparison.Ordinal);
        Assert.Contains("an `Item` where an `int` is required", Assert.Single(Check("data Item(int N)\n\nint i = Item(1)\nprint(i)").Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    // each letter `Types.A` reads: the vowels but `u`, small and capital, take "an"; `u`, the other letters and an empty name "a"
    [Theory]
    [InlineData("int", "an `int`")]
    [InlineData("apple", "an `apple`")]
    [InlineData("elem", "an `elem`")]
    [InlineData("object", "an `object`")]
    [InlineData("IoError", "an `IoError`")]
    [InlineData("Array", "an `Array`")]
    [InlineData("Entry", "an `Entry`")]
    [InlineData("Order", "an `Order`")]
    [InlineData("uint", "a `uint`")]
    [InlineData("User", "a `User`")]
    [InlineData("string", "a `string`")]
    [InlineData("", "a ``")]
    public void The_article_is_an_before_a_vowel_letter_but_u(string name, string written) =>
        Assert.Equal(written, Types.A(name));

    // a type's name where a value stands cites the rule of the type, D2, D12 or T10, and E4 for its `syntax` id; D12: a value of the
    // enum by one of its names; S13: `Environment.Args()` puts the program's name first, where `args` does not; V10: a name every
    // file sees whose functions are called on it is no value, and its text cites the rules of those functions, as the text of a
    // function the name does not have cites them; a row holds the citations and leaves the wording free (E2)
    [Theory]
    [InlineData("data User(string Name)\n\nprint(User)", "`User`", "(D2; E4)")]
    [InlineData("enum Plan { Free, Pro }\n\nprint(Plan)", "`Plan.Free`", "(D12; E4)")]
    [InlineData("print(List)", "`List`", "(T10; E4)")]
    [InlineData("int Count() => args.Count\n\nprint(Count())", "`Environment.Args()`", "(S13, V10)")]
    [InlineData("print(File)", "`File`", "(S2, S6 to S9, S15, V10)")]
    [InlineData("print(Directory)", "`Directory`", "(S2, S6 to S9, S15, V10)")]
    [InlineData("print(TcpListener)", "`TcpListener`", "(S2, S6 to S9, S15, V10)")]
    [InlineData("print(TcpStream)", "`TcpStream`", "(S2, S6 to S9, S15, V10)")]
    [InlineData("print(Environment)", "`Environment`", "(S13, S14, V10)")]
    [InlineData("print(Log)", "`Log`", "(P1, V10)")]
    [InlineData("print(Hint)", "`Hint`", "(F18, V10)")]
    [InlineData("print(Sha256)", "`Sha256`", "(H1 to H4, V10)")]
    [InlineData("print(Md5)", "`Md5`", "(H1 to H4, V10)")]
    [InlineData("print(Crc32)", "`Crc32`", "(H1 to H4, V10)")]
    [InlineData("print(Hmac)", "`Hmac`", "(H1 to H4, V10)")]
    [InlineData("print(Hex)", "`Hex`", "(H2, H7, V10)")]
    [InlineData("print(FixedTime)", "`FixedTime`", "(H4, V10)")]
    public void The_text_of_a_type_s_name_or_of_args_where_no_value_of_it_stands_cites_its_rules(string program, string shown, string cited)
    {
        var message = Assert.Single(Check(program).Diagnostics.Items).Message;
        Assert.Contains(shown, message, StringComparison.Ordinal);
        Assert.EndsWith(cited, message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_every_file_sees_whose_functions_are_called_on_it_is_unknown_name_at_its_line_as_a_value()
    {
        // V10, as `Stdin` (S22) and the names of R18 are: the id and the line of the name, which its text does not change
        string[] names = ["File", "Directory", "TcpListener", "TcpStream", "Environment", "Log", "Hint", "Sha256", "Md5", "Crc32", "Hmac", "Hex", "FixedTime"];
        Assert.All(names, name => Assert.Equal([(ErrorIds.UnknownName, 2)], Errors($"print(1)\nx = {name}\nprint(2)")));
    }

    // ---- intrinsics (R18) ----------------------------------------------------------------------------------------

    /// <summary>A program between two vectors it makes and a line that reads them, so that no case is about V5.</summary>
    private static string Lanes(string program) => "v = Vector128.Create(1, 2, 3, 4)\nb = Vector128.Create(byte(1))\n" + program + "\nprint(v.GetElement(0) + b.GetElement(0))";

    [Theory]
    [InlineData("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 2))\n}")]
    [InlineData("while X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 2))\n    break\n}")]
    [InlineData("if X86.Sse41.IsSupported && X86.Sse41.Extract(v, 0) == 1 {\n    print(X86.Sse41.Extract(v, 1))\n}")]
    [InlineData("if !X86.Sse41.IsSupported || X86.Sse41.Extract(v, 0) == 1 {\n    print(1)\n}")]
    [InlineData("if !X86.Sse41.IsSupported {\n    print(0)\n} else {\n    print(X86.Sse41.Extract(v, 1))\n}")]
    [InlineData("if !X86.Sse41.IsSupported {\n    return\n}\n\nprint(X86.Sse41.Extract(v, 1))")]
    [InlineData("int Second(Vector128<int> lanes) {\n    if !X86.Sse41.IsSupported {\n        return lanes.GetElement(1)\n    }\n\n    return X86.Sse41.Extract(lanes, 1)\n}\n\nprint(Second(v))")]
    [InlineData("if X86.Sse41.IsSupported {\n    print(X86.Ssse3.Shuffle(b, b).GetElement(0))\n    print(X86.Sse2.Add(v, v).GetElement(0))\n}")]
    [InlineData("if X86.Sha.IsSupported && X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(X86.Sha.Sha256MessageSchedule1(v.AsUInt32(), v.AsUInt32()), 0))\n}")]
    [InlineData("if X86.Sse41.IsSupported {\n    f = () => X86.Sse41.Extract(v, 1)\n    print(f())\n}")]
    [InlineData("if Arm.AdvSimd.IsSupported {\n    print(Arm.AdvSimd.Add(v, v).GetElement(0))\n}")]
    [InlineData("print(X86.Sse2.IsSupported)\nprint(Arm.Sha256.IsSupported)\nok = X86.Sha.IsSupported\nprint(ok)")]
    [InlineData("print(v.GetElement(3) + Vector256.Create(1.5).GetElement(0))\nprint(Vector128.Create(byte(1)).AsUInt64().GetElement(1))")]
    public void An_intrinsic_that_a_test_of_its_class_or_of_one_derived_from_it_guards_is_clean(string program) => Clean(Lanes(program));

    [Fact]
    public void An_intrinsic_in_raw_needs_no_test()
    {
        Clean(Lanes("raw {\n    print(X86.Sse41.Extract(v, 2))\n}"), grants: "raw");
        Assert.Equal([(ErrorIds.IntrinsicUnguarded, 3)], Errors(Lanes("print(X86.Sse41.Extract(v, 2))"), grants: "raw"));
    }

    [Theory]
    [InlineData("print(X86.Sse41.Extract(v, 2))", 3)]
    [InlineData("print(X86.Sse2.Add(v, v).GetElement(0))", 3)]
    [InlineData("if X86.Sse41.IsSupported {\n    print(1)\n} else {\n    print(X86.Sse41.Extract(v, 2))\n}", 6)]
    [InlineData("if X86.Ssse3.IsSupported {\n    print(X86.Sse41.Extract(v, 2))\n}", 4)]
    [InlineData("if X86.Sha.IsSupported {\n    print(X86.Sse41.Extract(v, 2))\n}", 4)]
    [InlineData("if X86.Sse41.IsSupported {\n    print(1)\n}\n\nprint(X86.Sse41.Extract(v, 2))", 7)]
    [InlineData("if X86.Sse2.IsSupported || X86.Sse41.Extract(v, 0) == 1 {\n    print(1)\n}", 3)]
    [InlineData("ok = X86.Sse41.IsSupported\nif ok {\n    print(X86.Sse41.Extract(v, 2))\n}", 5)]
    [InlineData("int Second(Vector128<int> lanes) => X86.Sse41.Extract(lanes, 1)\n\nif X86.Sse41.IsSupported {\n    print(Second(v))\n}", 3)]
    [InlineData("if !X86.Sse41.IsSupported {\n    print(0)\n}\n\nprint(X86.Sse41.Extract(v, 1))", 7)]
    public void An_intrinsic_that_no_test_of_its_class_guards_is_intrinsic_unguarded(string program, int line) =>
        Assert.Equal([(ErrorIds.IntrinsicUnguarded, line)], Errors(Lanes(program)));

    [Theory]
    [InlineData("data Vector128(int X)\nprint(1)", "Vector128", 1)]
    [InlineData("enum Vector256 { One }\nprint(1)", "Vector256", 1)]
    [InlineData("X86 = 3\nprint(X86)", "X86", 1)]
    [InlineData("int Arm() => 2\n\nprint(Arm())", "Arm", 1)]
    [InlineData("int Twice(int X86) => X86 * 2\n\nprint(Twice(1))", "X86", 1)]
    [InlineData("int Read() {\n    Arm = 1\n    return Arm\n}\n\nprint(Read())", "Arm", 2)] // and its read reports nothing more (E1)
    [InlineData("print(1)\nf = (int Vector128) => Vector128 + 1\nprint(f(1))", "Vector128", 2)]
    public void A_files_own_x86_arm_vector128_or_vector256_is_redeclared_at_any_level(string program, string name, int line)
    {
        // R18 as S14 reads a file's own `Environment` (the owner, 2026-11-01): a type, a function, a variable or a parameter of the name
        Assert.Equal([(ErrorIds.Redeclared, line)], Errors(program));
        Clean(program.Replace(name, "Own", StringComparison.Ordinal)); // the positive control
    }

    [Theory]
    [InlineData("data Log(int Level)\nprint(1)", 1)]
    [InlineData("void Log() {\n}\n\nprint(1)", 1)]
    [InlineData("Log = 3\nprint(Log)", 1)]
    [InlineData("int Twice(int Log) => Log * 2\n\nprint(Twice(1))", 1)]
    [InlineData("print(1)\nf = (int Log) => Log + 1\nprint(f(1))", 2)]
    public void A_files_own_log_is_redeclared_at_any_level(string program, int line)
    {
        // P1: a type, a function, a variable or a parameter of the name, as S14 reads a file's own `Environment`
        Assert.Equal([(ErrorIds.Redeclared, line)], Errors(program));
        Clean(program.Replace("Log", "Own", StringComparison.Ordinal)); // the positive control
    }

    [Fact]
    public void A_member_named_log_of_a_type_is_no_redeclaration() =>
        // P1: a method and a field of the name; `LogTests` holds the log call in the method's type
        Clean("class A {\n    pub void Log() {\n        print(1)\n    }\n}\n\ndata P(int Log)\n\nA().Log()\nprint(P(2).Log)");

    [Theory]
    [InlineData("    pub void Run() {\n        Log.Foo(\"a\")\n    }", 13)] // in a method: a name that is no level, though the member's type has `Foo`
    [InlineData("    pub void Run() {\n        f = Log.Information\n        print(f)\n    }", 13)] // in a method: a log function used as a value
    [InlineData("    pub () => void Notice => () => Log.Foo(\"a\")", 12)] // in a property's lambda
    [InlineData("    () => void report = () => Log.Foo(\"a\")", 12)] // in a field's default's lambda
    [InlineData("    pub (string) => void Notice => Log.Information", 12)] // a property that gives a log function as a value
    [InlineData("    (string) => void report = Log.Information", 12)] // a field's default that is a log function as a value
    public void Inside_a_type_with_a_member_named_log_a_member_of_log_that_is_no_level_or_a_log_function_as_a_value_is_unknown_name(string member, int line)
    {
        // P1: `Log.<name>` stays the log functions' in the methods, the properties and the fields' defaults of a type with a member `Log`
        // whose type has a function of that name
        const string sink = "class Sink {\n    pub void Information(string s) {\n        print(s)\n    }\n\n    pub void Foo(string s) {\n        print(s)\n    }\n}\n\nclass Orders(Sink Log) {\n";
        const string end = "\n\n    pub void Pay() {\n        print(1)\n    }\n}\n\no = Orders(Sink())\no.Pay()";
        Assert.Equal([(ErrorIds.UnknownName, line)], Errors(sink + member + end));
        Clean(sink + "    pub void Run() {\n        s = Log\n        s.Foo(\"a\")\n    }" + end); // the positive control: the member by its name alone
    }

    [Theory]
    [InlineData("class Sink {\n    pub void Information(string s) {\n        print(s)\n    }\n}\n\nclass Orders(Sink Log) {\n    Sink Kept = this.Log\n\n    pub void Run() {\n        Kept.Information(\"a\")\n    }\n}\n\nOrders(Sink()).Run()", 8)] // `this.Log`
    [InlineData("class Audit {\n    string Tag = Log()\n\n    string Log() {\n        return \"m\"\n    }\n\n    pub void Run() {\n        print(Tag)\n    }\n}\n\nAudit().Run()", 2)] // `Log()` for a method named `Log`
    public void In_a_fields_default_of_a_type_with_a_member_named_log_this_log_and_a_method_log_are_unknown_name(string program, int line)
    {
        // P1 in a field's default, where K7 reads no `this` and no method of the instance
        Assert.Equal([(ErrorIds.UnknownName, line)], Errors(program));
        // the positive control: `Log` alone reaches a parameter of the primary constructor
        Clean("class Sink {\n    pub void Information(string s) {\n        print(s)\n    }\n}\n\nclass Orders(Sink Log) {\n    Sink Kept = Log\n\n    pub void Run() {\n        Kept.Information(\"a\")\n    }\n}\n\nOrders(Sink()).Run()");
    }

    [Theory]
    [InlineData("f = Log.Information\nprint(f)", ErrorIds.UnknownName)]
    [InlineData("y = Log\nprint(y)", ErrorIds.UnknownName)]
    [InlineData("x = Log.Information(\"a\")\nprint(x)", ErrorIds.Syntax)]
    [InlineData("Log.Information()", ErrorIds.ArgumentMismatch)]
    [InlineData("Log.Information(\"a\", \"b\")", ErrorIds.ArgumentMismatch)]
    [InlineData("Log.Information(1, \"b\")", ErrorIds.ArgumentMismatch)] // the count wins over a template that is no literal
    [InlineData("Log.Information(text: \"a\")", ErrorIds.ArgumentMismatch)] // another name than `template`
    [InlineData("Log.Information(template: 1)", ErrorIds.LogTemplate)] // the one argument, named, no literal
    [InlineData("Log.Information(text: 1)", ErrorIds.LogTemplate)] // the template is checked before the name
    public void A_log_function_is_called_with_its_one_template_and_gives_nothing(string program, string id)
    {
        // P1 and P2: `Log` and a log function are no values, a log call is a statement, and it takes one argument
        Assert.Equal([(id, 1)], Errors(program));
        Clean("Log.Information(template: \"a\")"); // the positive control: the one parameter, named
    }

    [Fact]
    public void A_field_takes_x86_arm_vector128_or_vector256_as_a_field_takes_envError() =>
        // R18 as S14 reads a field `EnvError` (the owner, 2026-11-01): a field takes the name, as H1 says
        Clean("data P(int X86, int Arm, int Vector128, int Vector256)\n\np = P(1, 2, 3, 4)\nprint(p.X86 + p.Arm + p.Vector128 + p.Vector256)");

    [Fact]
    public void An_intrinsic_under_arm_is_checked_although_its_test_is_false_on_x86_64()
    {
        Assert.Equal([(ErrorIds.ArgumentMismatch, 4)], Errors(Lanes("if Arm.AdvSimd.IsSupported {\n    print(Arm.AdvSimd.Add(v, b).GetElement(0))\n}")));
        Assert.Equal([(ErrorIds.IntrinsicUnguarded, 3)], Errors(Lanes("print(Arm.AdvSimd.Add(v, v).GetElement(0))")));
    }

    [Theory]
    [InlineData("List<Vector128<string>> xs = []\nprint(xs.Count)", ErrorIds.TypeMismatch, 3)]
    [InlineData("print(X86.Nope.IsSupported)", ErrorIds.UnknownName, 3)]
    [InlineData("print(X86.Sse41.IsSupported())", ErrorIds.TypeMismatch, 3)]
    [InlineData("print(X86.Sse41.Extract)", ErrorIds.Syntax, 3)] // a function of a type read as a value (F11; section 6, 2026-11-17, comment 6961064484, Q3; assumed for an intrinsic)
    [InlineData("print(Vector128.Create)", ErrorIds.Syntax, 3)] // the same (Q3)
    [InlineData("f = Vector256.Create\nprint(1)", ErrorIds.Syntax, 3)]
    [InlineData("print(X86.Sse41.Nope)", ErrorIds.UnknownName, 3)] // a member that is no function, the control of `print(X86.Sse41.Extract)` (V10)
    [InlineData("print(Vector128.Nope)", ErrorIds.UnknownName, 3)] // the control of `print(Vector128.Create)` (V10)
    [InlineData("print(X86)", ErrorIds.UnknownName, 3)]
    [InlineData("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 300))\n}", ErrorIds.ConstantOverflow, 4)]
    [InlineData("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, -1))\n}", ErrorIds.ConstantOverflow, 4)]
    [InlineData("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, \"2\"))\n}", ErrorIds.ArgumentMismatch, 4)]
    [InlineData("l = Vector128.Create(1L)\nif X86.Sse2.IsSupported {\n    print(X86.Sse2.CompareEqual(l, l).GetElement(0))\n}", ErrorIds.ArgumentMismatch, 5)] // SSE2 compares no 8-byte lanes; SSE4.1 does
    public void A_name_type_or_immediate_an_intrinsic_does_not_take_is_its_error(string program, string id, int line) =>
        Assert.Equal([(id, line)], Errors(Lanes(program)));

    [Fact]
    public void A_constant_lane_of_extract_past_the_lanes_of_its_vector_is_lane_out_of_range_at_its_line()
    {
        // section 13, the owner, 2026-11-02 (#39): refused at its line, as Rust's constant assertion refuses it, with an id of its own;
        // a constant that does not fit the parameter stays `constant-overflow`; the test pins the id and the line, never the text (section 8)
        Assert.Equal([(ErrorIds.LaneOutOfRange, 4)], Errors(Lanes("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 4))\n}")));
        Assert.Equal([(ErrorIds.LaneOutOfRange, 4)], Errors(Lanes("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(b, 16))\n}")));
        Assert.Equal([(ErrorIds.LaneOutOfRange, 4)], Errors(Lanes("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 255))\n}")));
        Clean(Lanes("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, 3))\n    print(X86.Sse41.Extract(b, 15))\n}")); // the last lanes, the positive control
    }

    // ---- atomic types (R19) ----------------------------------------------------------------------

    /// <summary>A view of each atomic type over a variable of its word, in lines 1 to 9, which read each view, before the program's own lines (R19).</summary>
    private static string Atomics(string program) =>
        "mut long w = 5\nmut bool b = false\nmut int i = 1\nmut long* slot = &w\na = AtomicLong.FromPtr(&w)\nc = AtomicBool.FromPtr(&b)\n"
        + "n = AtomicInt.FromPtr(&i)\np = AtomicPtr<long>.FromPtr(&slot)\nKeep(a, c, n, p)\n" + program
        + "\n\nvoid Keep(AtomicLong x, AtomicBool y, AtomicInt z, AtomicPtr<long> q) {\n    print(1)\n}\n";

    /// <summary>A compare-exchange of <c>a</c> with the orders given, its result matched, in lines 11 to 14 inside a <c>raw</c> block.</summary>
    private static string Exchange(string success, string failure) =>
        Atomics($"raw {{\n    match a.CompareExchange(5, 6, MemoryOrder.{success}, MemoryOrder.{failure}) {{\n        long found => print(found)\n        NotExchanged<long> missed => print(missed.Value)\n    }}\n}}");

    [Theory]
    [InlineData("raw {\n    print(a.Load(MemoryOrder.Release))\n}", 11)]
    [InlineData("raw {\n    print(a.Load(MemoryOrder.AcqRel))\n}", 11)]
    [InlineData("raw {\n    a.Store(1, MemoryOrder.Acquire)\n}", 11)]
    [InlineData("raw {\n    a.Store(1, MemoryOrder.AcqRel)\n}", 11)]
    [InlineData("raw {\n    Fence(MemoryOrder.Relaxed)\n}", 11)]
    [InlineData("raw {\n    print(a.Load((MemoryOrder.AcqRel)))\n}", 11)] // in parentheses, still written at the call
    [InlineData("raw {\n    print(1)\n    c.Store(true, order: MemoryOrder.Acquire)\n}", 12)]
    public void An_order_rusts_lint_refuses_written_at_an_atomic_call_is_invalid_ordering_at_its_argument(string program, int line)
    {
        // section 6, 2026-11-17, comment 6946657505, Q1, and the default assumed there: Rust's lint `invalid_atomic_ordering` refuses
        // these orders at compile time; the test pins the id and the line, never the text
        Assert.Equal([(ErrorIds.InvalidOrdering, line)], Errors(Atomics(program), "raw"));
    }

    [Fact]
    public void The_failure_order_of_an_atomic_compare_exchange_is_refused_as_rusts_lint_refuses_it_and_its_success_order_is_not()
    {
        Assert.Equal([(ErrorIds.InvalidOrdering, 11)], Errors(Exchange("SeqCst", "Release"), "raw"));
        Assert.Equal([(ErrorIds.InvalidOrdering, 11)], Errors(Exchange("SeqCst", "AcqRel"), "raw"));
        Clean(Exchange("Release", "Acquire"), "raw"); // a success order of `Release`, which Rust takes, the positive control
        Clean(Exchange("AcqRel", "Relaxed"), "raw");
    }

    [Fact]
    public void An_atomic_order_rust_takes_or_one_held_in_a_variable_is_no_compile_error()
    {
        // the order in a variable is read when the call runs (the emitter's choice among the instruction's forms)
        Clean(Atomics("o = MemoryOrder.Release\nraw {\n    print(a.Load(o))\n    print(a.Load(MemoryOrder.Acquire))\n    a.Store(1, MemoryOrder.Release)\n    Fence(MemoryOrder.Acquire)\n    print(a.Swap(2, MemoryOrder.AcqRel))\n}"), "raw");
    }

    [Theory]
    [InlineData("raw {\n    print(c.FetchAdd(true, MemoryOrder.SeqCst))\n}")] // no `fetch_add` on Rust's `AtomicBool`
    [InlineData("raw {\n    print(c.FetchSub(true, MemoryOrder.SeqCst))\n}")]
    [InlineData("raw {\n    print(p.FetchAdd(1, MemoryOrder.SeqCst))\n}")] // Rust's `AtomicPtr` adds through `fetch_ptr_add`, no member of the answer
    [InlineData("raw {\n    print(a.FetchMax(1, MemoryOrder.SeqCst))\n}")] // a member of Rust's the answer did not list
    [InlineData("print(AtomicLong.New(1))")]
    public void A_member_an_atomic_type_does_not_have_is_unknown_name_at_its_line(string program)
    {
        var line = program.StartsWith("raw", StringComparison.Ordinal) ? 11 : 10;
        Assert.Equal([(ErrorIds.UnknownName, line)], Errors(Atomics(program), "raw"));
    }

    [Fact]
    public void The_members_rust_gives_each_atomic_type_are_read_with_their_word_types()
    {
        // the positive control of the members' test: `FetchAnd`, `FetchOr` and `FetchXor` on all four, an `AtomicPtr`'s taking a `long`
        Clean(Atomics("raw {\n    print(c.FetchXor(true, MemoryOrder.SeqCst))\n    print(n.FetchSub(1, MemoryOrder.SeqCst))\n    print(long(p.FetchOr(1, MemoryOrder.SeqCst)))\n"
            + "    print(n.FetchAnd(3, MemoryOrder.SeqCst))\n    print(a.FetchXor(3, MemoryOrder.SeqCst))\n    print(*p.Swap(&w, MemoryOrder.SeqCst))\n}"), "raw");
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(Atomics("raw {\n    print(long(p.FetchOr(&w, MemoryOrder.SeqCst)))\n}"), "raw"));
    }

    [Fact]
    public void A_member_of_an_atomic_type_and_fence_stand_in_a_raw_block_and_from_ptr_anywhere()
    {
        // lines 5 to 8 make the views outside a `raw` block, the positive control (R19, as `Ptr<T>(x)` of R14)
        Assert.Equal([(ErrorIds.RawRequired, 10), (ErrorIds.RawRequired, 11)], Errors(Atomics("print(a.Load(MemoryOrder.SeqCst))\nFence(MemoryOrder.SeqCst)\nraw {\n    print(a.Swap(1, MemoryOrder.SeqCst))\n}"), "raw"));
    }

    [Fact]
    public void From_ptr_of_an_atomic_type_takes_a_pointer_to_its_word()
    {
        Assert.Equal([(ErrorIds.TypeMismatch, 11), (ErrorIds.TypeMismatch, 12)], Errors(Atomics("raw {\n    print(AtomicInt.FromPtr(&w).Load(MemoryOrder.SeqCst))\n    print(*AtomicPtr<int>.FromPtr(&slot).Load(MemoryOrder.SeqCst))\n}"), "raw"));
        Assert.Equal([(ErrorIds.TypeMismatch, 16)], Errors(Atomics("void Take(AtomicPtr<int> x) {\n    raw {\n        print(*x.Load(MemoryOrder.SeqCst))\n    }\n}\n\nTake(p)"), "raw")); // AtomicPtr<long> is no AtomicPtr<int>
        Clean(Atomics("raw {\n    print(AtomicLong.FromPtr(&w).Load(MemoryOrder.SeqCst))\n    print(*AtomicPtr<long>.FromPtr(&slot).Load(MemoryOrder.SeqCst))\n}"), "raw");
    }

    [Fact]
    public void The_t_atomic_ptrs_from_ptr_does_not_write_is_inferred_from_its_argument()
    {
        // R19 with T27 (the fix of T2 of the reading of issue 39, comment 6957856856): `&slot`, a `long**`, gives the `T` of a `T**`
        // its `long`, so the view is an `AtomicPtr<long>`, which no `AtomicPtr<int>` takes
        Clean(Atomics("raw {\n    print(*AtomicPtr.FromPtr(&slot).Load(MemoryOrder.SeqCst))\n}\n\nKeep(a, c, n, AtomicPtr.FromPtr(&slot))"), "raw");
        Assert.Equal([(ErrorIds.TypeMismatch, 14)], Errors(Atomics("void Take(AtomicPtr<int> x) {\n    print(1)\n}\n\nTake(AtomicPtr.FromPtr(&slot))"), "raw"));
    }

    [Theory]
    [InlineData("enum MemoryOrder { Weak, Strong }\nprint(1)")]
    [InlineData("data NotExchanged(int X)\nprint(1)")]
    [InlineData("void Fence() {\n    print(1)\n}\n\nprint(2)")]
    [InlineData("data AtomicPtr(int X)\nprint(1)")]
    [InlineData("class AtomicLong {\n}\n\nprint(1)")]
    [InlineData("Fence = 1\nprint(Fence)")] // a variable (V9; the fix of T8 of the reading of issue 39, comment 6957856856)
    [InlineData("MemoryOrder = 2\nprint(MemoryOrder)")]
    [InlineData("void Take(int AtomicLong) {\n    print(AtomicLong)\n}\n\nTake(1)")] // a parameter
    public void A_files_own_declaration_of_a_name_of_the_atomic_types_is_redeclared(string program) =>
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors(program));

    [Fact]
    public void A_field_may_take_a_name_of_the_atomic_types() =>
        // R19, as R18's names (chapter 12, `redeclared`): a field so named, a parameter of a primary constructor among them, is no
        // declaration the names refuse, the control of `A_files_own_declaration_of_a_name_of_the_atomic_types_is_redeclared`
        Clean("class Box(int Fence)\n\ndata Pair(int AtomicLong, int NotExchanged)\n\nb = Box(3)\np = Pair(1, 2)\nprint(b.Fence + p.AtomicLong + p.NotExchanged)");

    [Fact]
    public void A_program_may_declare_its_own_ordering_beside_the_atomic_types_memory_order()
    {
        // section 6, 2026-11-17, comment 6948910734, Q7: the order's type is `MemoryOrder`, which leaves `Ordering` free for a
        // comparison's result, as Rust's `std::cmp::Ordering`
        Clean("enum Ordering { Less, Equal, Greater }\nmut long w = 1\na = AtomicLong.FromPtr(&w)\nraw {\n    print(a.Load(MemoryOrder.SeqCst))\n}\n\nprint(Ordering.Less == Ordering.Equal)", "raw");
    }

    // R19 (assumed in section 6, the fix of T2 and T3 of the reading of issue 39, comment 6957856856), each row by the rule it follows
    [Theory]
    [InlineData("void Take(AtomicPtr x) {\n    print(1)\n}\n\nprint(2)", ErrorIds.CannotInfer, 1)] // a type with no type argument, as `List` is (M9, T17)
    [InlineData("void Take(AtomicLong<int> x) {\n    print(1)\n}\n\nprint(2)", ErrorIds.Syntax, 1)] // a count of type arguments the type has not, as `List`'s (T17, E4)
    [InlineData("void Take(AtomicPtr<long, int> x) {\n    print(1)\n}\n\nprint(2)", ErrorIds.Syntax, 1)] // the same (T17, E4)
    [InlineData("raw {\n    Fence<long>(MemoryOrder.SeqCst)\n}", ErrorIds.Syntax, 2)] // a type argument to a function that has no type parameter (T19, E4)
    [InlineData("void Take(AtomicPtr<string> x) {\n    print(1)\n}\n\nprint(2)", ErrorIds.CountedPointee, 1)] // `T`, a type a pointer points to (R10)
    [InlineData("mut long w = 1\nraw {\n    print(long(AtomicPtr.FromPtr(&w).Load(MemoryOrder.SeqCst)))\n}", ErrorIds.CannotInfer, 3)] // a `long*` gives the `T` of a `T**` nothing (T27)
    [InlineData("raw {\n    print(long(AtomicPtr.FromPtr(&nowhere).Load(MemoryOrder.SeqCst)))\n}", ErrorIds.UnknownName, 2)] // the argument's own error alone (T27, E1)
    [InlineData("print(AtomicLong.FromPtr)", ErrorIds.Syntax, 1)] // a function of the type read as a value, as every function of a type (F11; section 6, 2026-11-17, comment 6961064484, Q3)
    [InlineData("f = AtomicBool.FromPtr\nprint(1)", ErrorIds.Syntax, 1)]
    [InlineData("print(AtomicLong.Nope)", ErrorIds.UnknownName, 1)] // a member the type has not, the control of `print(AtomicLong.FromPtr)` (V10)
    [InlineData("print(AtomicLong)", ErrorIds.Syntax, 1)] // a type where a value stands (T10, E4)
    [InlineData("print(Fence)", ErrorIds.Syntax, 1)] // a function where a value stands (F11)
    public void An_atomic_type_or_fence_written_as_no_atomic_type_takes_it_is_its_error(string program, string id, int line) =>
        Assert.Equal([(id, line)], Errors(program, "raw"));

    [Theory]
    [InlineData("print(a == a)")]
    [InlineData("print(a != a)")]
    public void Two_views_of_an_atomic_type_take_neither_equality_operator(string program) =>
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(Atomics(program), "raw")); // R19, as Rust's atomic types implement no `PartialEq`

    private const string PointerKeeper = "class Cart(mut int Items)\n\ndata Slot(long* P)\n\ndata Pair(Cart C, long* P)\n\nclass Counter(AtomicLong Word)\n\nint Look(long* q) => 1\n\n"
        + "actor Keeper {\n    pub void Keep(long* q) {\n        print(1)\n    }\n\n    pub void Put(AtomicLong a) {\n        print(1)\n    }\n\n"
        + "    pub void Take(move long* q) {\n        print(1)\n    }\n\n    pub void Hold(Slot s) {\n        print(1)\n    }\n\n"
        + "    pub void Views(List<AtomicLong> xs) {\n        print(xs.Count)\n    }\n\n    pub void Count(Counter c) {\n        print(1)\n    }\n\n"
        + "    pub void Run(() => int f) {\n        print(f())\n    }\n\n    pub void Both(long* q, Cart c) {\n        print(1)\n    }\n\n"
        + "    pub void Other(Cart c, long* q) {\n        print(1)\n    }\n\n    pub void Pairs(Pair p) {\n        print(1)\n    }\n\n"
        + "    pub long* Give() => null\n}\n\nmut long word = 5\nk = spawn Keeper()\n"; // the program's next line is 57

    // U12, R19 (section 6, the owner, 2026-11-17, #572, comment 6961064484, Q1, "Refuse with an id (Recommended)"): a pointer or a view
    // of an atomic type crosses into no actor, through each path the walk of a crossing takes; the id, the words, what a value reaches,
    // the result and the stage assumed there
    [Theory]
    [InlineData("k.Keep(&word)", 57)] // a message's argument
    [InlineData("send k.Put(AtomicLong.FromPtr(&word))", 57)] // a view, after `send`
    [InlineData("ptr = &word\nk.Take(move ptr)", 58)] // with `move`, which made the pointer cross before
    [InlineData("ptr = &word\nk.Keep(copy ptr)", 58)] // with `copy`
    [InlineData("ptr = &word\nk.Run(() => Look(ptr))", 58)] // a lambda's capture
    [InlineData("k.Hold(Slot(&word))", 57)] // a value that holds one: a `data` value
    [InlineData("k.Views([AtomicLong.FromPtr(&word)])", 57)] // a list
    [InlineData("k.Count(Counter(AtomicLong.FromPtr(&word)))", 57)] // a class instance
    [InlineData("k.Pairs(Pair(Cart(1), &word))", 57)] // one that reaches a mutable class instance too: no word makes it cross (assumed)
    [InlineData("k.Both(&word,\n    Cart(1))", 57)] // the first argument that does not cross (U16)
    [InlineData("got = k.Give()\nprint(got == null)\nprint(word)", 57)] // a message's result (assumed)
    public void A_pointer_or_a_view_of_an_atomic_type_crosses_into_no_actor_by_any_path(string program, int line) =>
        Assert.Equal([(ErrorIds.PointerCrosses, line)], Errors(PointerKeeper + program, "raw"));

    [Fact]
    public void A_pointer_crosses_into_no_actor_through_a_send_of_its_own_method() =>
        // U11: `send` of the actor's own method is a message, whose arguments cross (U12)
        Assert.Equal([(ErrorIds.PointerCrosses, 4)], Errors("actor Keeper {\n    pub void Start() {\n        mut long own = 5\n        send Keep(&own)\n    }\n\n    void Keep(long* q) {\n        print(1)\n    }\n}\n\nk = spawn Keeper()\nk.Start()", "raw"));

    [Fact]
    public void An_argument_before_a_pointer_that_does_not_cross_has_its_own_error() =>
        // the control of the row of `k.Both(&word, Cart(1))`: the first argument that does not cross is the one reported (U16)
        Assert.Equal([(ErrorIds.SendNeedsWord, 57)], Errors(PointerKeeper + "k.Other(Cart(1),\n    &word)", "raw"));

    [Theory]
    [InlineData("print(X86.Avx2.IsSupported)", "3: `X86.Avx2`, a class of C#'s whose intrinsics the compiler does not build (R18)")]
    [InlineData("T First<T>(Vector128<T> lanes) => lanes.GetElement(0)\n\nprint(1)", "3: a vector whose lanes are a type parameter, `Vector128<T>` (R18, T19)")]
    [InlineData("mut i = 2\nif X86.Sse41.IsSupported {\n    print(X86.Sse41.Extract(v, i))\n}", "5: `index` of `X86.Sse41.Extract` that is no constant: C# compiles it with a slower path, which the compiler does not build (R18)")]
    [InlineData("print(v + v)", "3: `+` on a `Vector128<int>`, as C# has it, which the compiler does not build (R18)")]
    [InlineData("print(v == v)", "3: `==` on a `Vector128<int>`, as C# has it, which the compiler does not build (R18)")]
    [InlineData("print(v)", "3: the text of a vector, which C# writes as its lanes and no rule gives (A4, R18)")]
    [InlineData("print([v])", "3: the text of a vector, which C# writes as its lanes and no rule gives (A4, R18)")]
    [InlineData("print(\"{v}\")", "3: the text of a vector, which C# writes as its lanes and no rule gives (A4, R18)")]
    [InlineData("print(v.WithElement(0, 5).GetElement(0))", "3: `WithElement` of a `Vector128<int>`, which the compiler does not build (R18)")]
    [InlineData("if X86.Sse41.IsSupported {\n    print(X86.Sse41.Min(v, v).GetElement(0))\n}", "4: `X86.Sse41.Min`, which the compiler does not build (R18)")]
    public void What_of_the_intrinsics_the_compiler_does_not_build_is_not_supported(string program, string expected) =>
        Assert.Equal([expected], NotSupported(Lanes(program)));

    // ---- classes (chapter 7; R2 and R4 judged by the types of the fields) ---------------------------------------------

    [Fact]
    public void A_class_has_the_fields_of_its_primary_constructor_and_methods_and_its_instance_is_a_reference()
    {
        // K1, K2, K7, K9: the fields of the primary constructor, `mut` where written, changed through every reference, an immutable
        // variable's among them; a method reads and changes them by their names and through `this`, and `Text()` gives the text (A5)
        Clean("class Counter(mut int Count, string Name) {\n    pub void Add(int n) {\n        Count = Count + n\n        this.Count = this.Count + 1\n    }\n\n    pub string Text() => \"{Name} {Count}\"\n}\n\nc = Counter(0, \"a\")\nc.Add(2)\nc.Count = 5\nprint(c)\nprint(\"{c}\")");
        Assert.Equal("Counter", TypeOf("class Counter(mut int Count)\n\nc = Counter(0)\nprint(c.Count)", "c"));
        Assert.Equal([(ErrorIds.AssignImmutable, 4)], Errors("class Counter(int Count)\n\nc = Counter(0)\nc.Count = 1"));
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("class Counter(int Count) {\n    pub void Reset() {\n        Count = 0\n    }\n}\n\nprint(Counter(1).Count)"));
        Assert.Equal([(ErrorIds.MutRequired, 4)], Errors("class Box(List<int> Items)\n\nb = Box(List<int>())\nb.Items.Add(1)"));
        Clean("class Box(mut List<int> Items)\n\nb = Box(List<int>())\nb.Items.Add(1)\nprint(b.Items.Count)");
        // K7: a field named alone is a step through `this`, so a `mut` method on a path from it that runs through instances is taken,
        // as it is through `this`
        Clean("class Node(mut List<int> Children)\nclass Tree(Node Root) {\n    pub void Grow() {\n        Root.Children.Add(1)\n        this.Root.Children.Add(2)\n    }\n}\n\nt = Tree(Node([]))\nt.Grow()\nprint(t.Root.Children.Count)");
    }

    [Fact]
    public void A_name_in_a_class_is_its_own_and_a_method_is_private_without_pub()
    {
        // V9 with K7: two fields of one name, a field and a method of one name, and a parameter of a method named as a field are
        // `redeclared`; F9: a method without `pub` is its class's own, and so is a `Text()` without it, which `print` cannot call (A9, A15)
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("class P(int X, int X)\n\nprint(P(1, 2).X)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("class P(int X) {\n    pub int X() => 1\n}\n\nprint(P(1).X)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("class P(int X) {\n    pub int Twice(int X) => X * 2\n}\n\nprint(P(1).Twice(2))"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class P(int X) {\n    int Secret() => X\n}\n\nprint(P(1).Secret())"));
        Clean("class P(int X) {\n    int Secret() => X\n\n    pub int Shown() => Secret()\n}\n\nprint(P(1).Shown())");
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class P(int X) {\n    string Text() => \"p\"\n}\n\nprint(P(1))"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class P(int X) {\n    string Text() => \"p\"\n}\n\nprint([P(1)])"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("data W<T>(W<P>? Inner, T V)\nclass P(int X) {\n    string Text() => \"p\"\n}\n\nprint(W<int>(null, 1))"));
        // the walks of what a value holds end on a data type that holds itself with other type arguments (D1)
        Assert.Empty(Errors("data Node<T>(int V, Node<List<T>>? Next)\n\nn = Node<int>(1, null)\nprint(\"{n}\")\nprint(n)"));
        Assert.Equal([(ErrorIds.NoText, 3)], Errors("class P(int X)\n\nprint(P(1))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(this)"));
    }

    [Fact]
    public void A_field_of_a_class_body_takes_its_default_and_is_private_without_pub()
    {
        // K7: defaults that read a field of the primary constructor, a field above and a function outside the class, a `string` and a
        // list among them, and a lambda over a field above; read and assigned by the methods, a `pub` one from outside (F9)
        Clean("int Three() => 3\n\nclass Box(int Side) {\n    int area = Side * Side\n    pub mut int count = Three()\n    string label = \"box {area}\"\n    List<int> big = [1, 5, 9].Where(x => x > Side)\n\n    pub int Area() => area + big.Count\n    pub string Label() => label\n\n    pub void Add() {\n        count = count + 1\n    }\n}\n\nb = Box(4)\nb.Add()\nb.count = 10\nprint(b.Area())\nprint(b.Label())");
        // K1, D11: a field of the body is no parameter of the constructor
        Assert.Equal([(ErrorIds.ArgumentMismatch, 5)], Errors("class C(int V) {\n    int a = 1\n}\n\nprint(C(1, 2).V)"));
        // F9: a field of the body without `pub` is its class's own, read, assigned, called or reached by a `mut` method from outside
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("class C {\n    mut int count = 0\n}\n\nc = C()\nprint(c.count)"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("class C {\n    mut int count = 0\n}\n\nc = C()\nc.count = 2"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("class C {\n    mut List<int> items = []\n}\n\nc = C()\nc.items.Add(1)"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("class C {\n    mut int count = 0\n}\n\nc = C()\nf = () => c.count\nprint(f())"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("class C {\n    () => int f = () => 1\n}\n\nc = C()\nprint(c.f())")); // a field of a function type, called (R9)
        // F9: a member marked `internal`, a field, a method, a `static` field and a `static` method, is visible to the files of its folder
        // (the owner, 2026-11-03), so its own file reads, assigns and calls it from outside the class; before a function at the top
        // `internal` says what no modifier says (assumed, section 8); the same members without it are the class's own, the control
        const string folder = "class Counter {\n    internal mut int count = 0\n    internal static int Start = 5\n\n    internal void Add() {\n        count = count + 1\n    }\n\n    internal static int Twice(int n) => n * 2\n}\n\ninternal int Three() => 3\n\nc = Counter()\nc.Add()\nc.count = 4\nprint(c.count)\nprint(Counter.Start)\nprint(Counter.Twice(Three()))";
        Clean(folder);
        Clean("internal class Box(int Side)\n\ninternal data Pair(int A)\n\nprint(Box(2).Side)\nprint(Pair(3).A)");
        Assert.Equal([(ErrorIds.NotVisible, 15), (ErrorIds.NotVisible, 16), (ErrorIds.NotVisible, 17), (ErrorIds.NotVisible, 18), (ErrorIds.NotVisible, 19)],
            Errors(folder.Replace("internal ", "")));
        // K1, K14: a field of the body without `mut` is assigned by nothing, from a method or from outside, and changed by no `mut` method (M5)
        Assert.Equal([(ErrorIds.AssignImmutable, 5)], Errors("class C(int V) {\n    int a = 1\n\n    pub void Set() {\n        a = 2\n    }\n}\n\nC(1).Set()"));
        Assert.Equal([(ErrorIds.AssignImmutable, 7)], Errors("class C {\n    pub int n = 3\n}\n\nc = C()\nprint(c.n)\nc.n = 4"));
        Assert.Equal([(ErrorIds.MutRequired, 5)], Errors("class C {\n    List<int> items = []\n\n    pub void Add() {\n        items.Add(1)\n    }\n}\n\nC().Add()"));
        // V9: a field of the body of the name of a field of the primary constructor, of another field or of a method is `redeclared`
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("class C(int V) {\n    int V = 2\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("class C {\n    int a = 1\n    int a = 2\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("class C(int V) {\n    int Get = 2\n\n    pub int Get() => 1\n}\n\nprint(1)"));
        // T1, T6: a default of another type, or out of the field's range, as a variable's
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("class C(int V) {\n    int a = \"s\"\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 2)], Errors("class C {\n    byte b = 300\n}\n\nprint(1)"));
        // R2: a field of the body takes part in the cycle rule as a field of the primary constructor does
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Node {\n    pub mut Node? next = null\n}\n\nprint(1)"));
        // F16: a default reads no top-level variable, as a method does not
        var (topLevel, _) = Check("x = 5\n\nclass C(int V) {\n    int a = x\n}\n\nprint(1)");
        Assert.Contains("4: `x` is a top-level variable, which a top-level function does not read (F16, V10)", topLevel.Sorted.Select(d => $"{d.Line}: {d.Message}"));
    }

    [Theory]
    [InlineData("class C(int V) {\n    int a = b\n    int b = 1\n\n    pub int A() => a\n}\n\nprint(C(1).A())", "2: `b` is not declared above `a`: a field's default reads the fields declared above it (K7, V10)")]
    [InlineData("class C(int V) {\n    int a = a + 1\n\n    pub int A() => a\n}\n\nprint(C(1).A())", "2: `a` is not declared above `a`: a field's default reads the fields declared above it (K7, V10)")]
    [InlineData("class C(int V) {\n    int a = Get()\n\n    pub int Get() => 1\n}\n\nprint(C(1).Get())", "2: `Get` is a method of `C`: a field's default reads no method of its instance (K7, V10)")]
    [InlineData("class C(int V) {\n    int b = Make()\n    int a = Get()\n\n    pub static int Make() => 3\n    pub int Get() => b\n}\n\nprint(C(1).Get())", "3: `Get` is a method of `C`: a field's default reads no method of its instance (K7, V10)")]
    [InlineData("int Get() => 9\n\nclass C(int V) {\n    int a = Get()\n\n    pub int Get() => 1\n}\n\nprint(C(1).Get())", "4: `Get` is a method of `C`: a field's default reads no method of its instance (K7, V10)")]
    [InlineData("int b() => 9\n\nclass C(int V) {\n    int a = b\n    int b = 1\n\n    pub int A() => a\n}\n\nprint(C(1).A())", "4: `b` is not declared above `a`: a field's default reads the fields declared above it (K7, V10)")]
    [InlineData("class C(int V) {\n    int a = this.V\n\n    pub int A() => a\n}\n\nprint(C(1).A())", "2: a field's default reads no `this`: its instance is being built (K7, V10)")]
    [InlineData("class C(int V) {\n    List<int> a = [1].Where(x => x > b)\n    int b = 1\n\n    pub int A() => a.Count\n}\n\nprint(C(1).A())", "2: `b` is not declared above `a`: a field's default reads the fields declared above it (K7, V10)")]
    public void A_name_a_field_default_does_not_read_is_unknown_name_and_says_why(string program, string expected)
    {
        // K7, V10: a field's default runs before the constructor's body, as C#'s initializer, which refuses an instance member there;
        // the product pass's Q4 default for the texts; a `static` method beside it is a name there (the owner, 2026-11-02)
        var (diagnostics, _) = Check(program);
        Assert.Equal([expected], diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList());
        Assert.All(diagnostics.Items, d => Assert.Equal(ErrorIds.UnknownName, d.Id));
    }

    [Theory]
    [InlineData("class C(int V) {\n    int b\n\n    pub int B() => b\n}\n\nprint(C(1).B())", "2: the field `b` takes no value: it has no `=`, and the constructor of `C` assigns no field of the body (K14)")]
    [InlineData("class C {\n    mut int b\n\n    pub int B() => b\n}\n\nprint(C().B())", "2: the field `b` takes no value: it has no `=`, and the constructor of `C` assigns no field of the body (K14)")]
    public void A_field_of_a_class_body_without_a_default_is_field_unassigned_at_the_field(string program, string expected)
    {
        // K14: the primary constructor, and the empty one of a class without one, assign no field of the body, `mut` or not; the
        // product pass's Q1 and Q2 defaults for the class without a constructor and for the line
        var (diagnostics, _) = Check(program);
        Assert.Equal([expected], diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList());
        Assert.All(diagnostics.Items, d => Assert.Equal(ErrorIds.FieldUnassigned, d.Id));
    }

    [Fact]
    public void A_constructor_of_a_class_body_assigns_each_field_without_a_default_once_on_every_path()
    {
        // K14: in a class without a primary constructor, a field of the body without `=` is assigned on every path of every constructor
        // that calls no other, once without `mut`: a branch each, a `throw` that leaves no path, a `return` after the assignments, a
        // `mut` field assigned again, the instance used once every field is assigned, a constructor that calls another, overloads
        // picked by their parameters, and a `while true` left by its `break` and a `match` whose every arm assigns
        Clean("class Point {\n    int x\n    mut int y\n    string s = \"p\"\n\n    pub Point(int v, bool flip) {\n        if v < 0 {\n            throw \"negative\"\n        }\n\n        if flip {\n            x = -v\n        } else {\n            x = v\n        }\n\n        y = x\n        y = y + 1\n        while y > 10 {\n            y = y - 10\n        }\n\n        print(Sum())\n        f = () => x + y\n        print(f())\n        print(this.s)\n    }\n\n    pub Point() : this(0, false) { }\n\n    pub Point(string label) {\n        x = 1\n        y = 2\n        if label == \"\" {\n            return\n        }\n\n        print(label)\n    }\n\n    pub int Sum() => x + y\n}\n\nprint(Point(3, true).Sum())\nprint(Point().Sum())\nprint(Point(\"a\").Sum())");
        Clean("enum Kind { A, B }\n\nclass Once {\n    int x\n\n    pub Once(Kind k) {\n        while true {\n            match k {\n                Kind.A => x = 1\n                Kind.B => x = 2\n            }\n\n            break\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(Once(Kind.B).X())");
        // a second assignment, after one or around a loop, is `assign-immutable`; a path that leaves the field unassigned, a branch
        // without it, a loop that may run no round or a `return` before it, is `field-unassigned` at the constructor
        Assert.Equal([(ErrorIds.AssignImmutable, 6)], Errors("class P {\n    int x\n\n    pub P() {\n        x = 1\n        x = 2\n    }\n\n    pub int X() => x\n}\n\nprint(P().X())"));
        Assert.Equal([(ErrorIds.FieldUnassigned, 4), (ErrorIds.AssignImmutable, 6)], Errors("class P {\n    int x\n\n    pub P(int n) {\n        for i in 0..<n {\n            x = i\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(P(1).X())"));
        Assert.Equal([(ErrorIds.FieldUnassigned, 4)], Errors("class P {\n    mut int x\n\n    pub P(bool b) {\n        if b {\n            x = 1\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(P(true).X())"));
        Assert.Equal([(ErrorIds.FieldUnassigned, 4)], Errors("class P {\n    int x\n\n    pub P(int v) {\n        if v < 0 {\n            return\n        }\n\n        x = v\n    }\n\n    pub int X() => x\n}\n\nprint(P(1).X())"));
        // `continue` carries what its path assigned to the loop's head, so the next round assigns again; `break` carries it past the
        // loop, so a `break` before the assignment leaves the field unassigned; a `match` joins its arms, so an arm without the
        // assignment leaves it unassigned; a `continue` and a `break` that reach the assignment with the field unassigned are clean
        Assert.Equal([(ErrorIds.FieldUnassigned, 4), (ErrorIds.AssignImmutable, 7)], Errors("class P {\n    int x\n\n    pub P(int n) {\n        for i in 0..<n {\n            if i == 2 {\n                x = 1\n                continue\n            }\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(P(3).X())"));
        Assert.Equal([(ErrorIds.FieldUnassigned, 4)], Errors("class P {\n    int x\n\n    pub P(bool b) {\n        while true {\n            if b {\n                break\n            }\n\n            x = 1\n            break\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(P(true).X())"));
        Assert.Equal([(ErrorIds.FieldUnassigned, 6)], Errors("enum Kind { A, B }\n\nclass Once {\n    int x\n\n    pub Once(Kind k) {\n        match k {\n            Kind.A => x = 1\n            Kind.B => print(2)\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(Once(Kind.B).X())"));
        Clean("class P {\n    int x\n\n    pub P(bool b) {\n        while true {\n            if b {\n                continue\n            }\n\n            x = 1\n            break\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(P(false).X())");
        // a read before the first assignment on every path is `field-unassigned` at the read
        Assert.Equal([(ErrorIds.FieldUnassigned, 8)], Errors("class P {\n    int x\n\n    pub P(bool b) {\n        if b {\n            x = 1\n        } else {\n            print(x)\n            x = 2\n        }\n    }\n\n    pub int X() => x\n}\n\nprint(P(true).X())"));
        // a lambda there assigns no field without `mut`, as a lambda anywhere does not
        Assert.Equal([(ErrorIds.AssignImmutable, 7)], Errors("class P {\n    int x\n\n    pub P() {\n        x = 1\n        f = () => {\n            x = 2\n        }\n        f()\n    }\n\n    pub int X() => x\n}\n\nprint(P().X())"));
        // a constructor that calls another assigns no field without `mut`, as a method does not
        Assert.Equal([(ErrorIds.AssignImmutable, 9)], Errors("class P {\n    int x\n\n    pub P(int v) {\n        x = v\n    }\n\n    pub P() : this(1) {\n        x = 2\n    }\n\n    pub int X() => x\n}\n\nprint(P().X())"));
        // a further constructor of a class with a primary constructor calls it, else `constructor-must-chain`; the arguments of
        // `: this(...)` read the parameters and no instance, so a field there is `static-mismatch` (the owner, 2026-11-09, #429,
        // comment 6752598091), the theory of `static-mismatch` holding its texts
        Assert.Equal([(ErrorIds.ConstructorMustChain, 2)], Errors("class C(int N) {\n    pub C() { }\n}\n\nprint(C().N)"));
        Assert.Equal([(ErrorIds.StaticMismatch, 2)], Errors("class C(int N) {\n    pub C() : this(N) { }\n}\n\nprint(C().N)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("class C(int N) {\n    pub C() : this() { }\n\n    pub C(string s) : this(1) { }\n}\n\nprint(C().N)"));
        // a class without a primary constructor that declares one has no empty one, as C# makes none
        Assert.Equal([(ErrorIds.ArgumentMismatch, 5)], Errors("class C {\n    pub C(int n) { }\n}\n\nprint(C() == C(1))"));
        // F9: a constructor without `pub` is its class's own; F12: two of one parameter types, the primary one's among them
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class C(int N) {\n    C() : this(0) { }\n}\n\nprint(C().N)"));
        Clean("class C(int N) {\n    C() : this(0) { }\n\n    pub static C Zero() => C()\n}\n\nprint(C.Zero().N)");
        Assert.Equal([(ErrorIds.DuplicateFunction, 3)], Errors("class C {\n    pub C(int a) { }\n    pub C(int b) { }\n}\n\nprint(C(1) == C(1))"));
        Assert.Equal([(ErrorIds.DuplicateFunction, 2)], Errors("class C(int N) {\n    pub C(int m) : this(m) { }\n}\n\nprint(C(1).N)"));
        // K10, K14: a class without a primary constructor builds its base with no arguments, a constructor of the base's body among them
        Clean("class A {\n    pub A() {\n        print(\"a\")\n    }\n}\n\nclass B : A {\n    pub B() {\n        print(\"b\")\n    }\n}\n\nclass C : A\n\nclass D(int N) : A()\n\nB()\nC()\nprint(D(1).N)");
        // K11: a constructor of the base's body receives no field, so a parameter of a base field's name that the explicit form passes
        // to it is `base-field-clash`, where the primary constructor receives it; F9: a base's constructor without `pub` is its class's
        // own, for a class derived from it too, the implied one and the explicit form's, as C# refuses it (CS0122)
        Assert.Equal([(ErrorIds.BaseFieldClash, 4)], Errors("class A(int X) {\n    pub A() : this(0) { }\n}\nclass B(int X) : A()\n\nprint(B(1).X)"));
        Clean("class A(int X) {\n    pub A() : this(0) { }\n}\nclass B(int X) : A(X)\n\nprint(B(1).X)");
        Assert.Equal([(ErrorIds.NotVisible, 4)], Errors("class A {\n    A() { }\n}\nclass B : A\n\nprint(1)"));
        Assert.Equal([(ErrorIds.NotVisible, 4)], Errors("class A {\n    A() { }\n}\nclass B(int N) : A()\n\nprint(1)"));
        // K14 (the owner, 2026-11-03): a constructor of a class without a primary constructor passes the arguments of its base with
        // `: base(...)`, which picks among the base's constructors as a construction does and reads the parameters and no instance, as
        // C# reads them; `base` is a name everywhere else (L18); a constructor without it runs the base's constructor that takes no
        // arguments, as C#'s implied `base()`, and so does the empty constructor of a class without one, the defaults of the base's
        // parameters given
        Clean("class A(string Name) {\n    pub A(int n) : this(\"n{n}\") { }\n}\n\nclass B : A {\n    pub B(int n) : base(n) {\n        print(Name)\n        print(this.Name)\n    }\n\n    pub B(string s) : base(s) { }\n\n    pub B() : this(\"b\") { }\n}\n\nclass P(string Name = \"p\")\n\nclass Q : P\n\nclass R : P {\n    pub R() {\n        print(Name)\n    }\n}\n\nbase = B(2)\nprint(base.Name)\nprint(B().Name)\nprint(Q().Name)\nprint(R().Name)");
        // where a call with no arguments reaches no constructor of the base, the defaults of its parameters given, a constructor
        // without `: base(...)` is `argument-mismatch` at its line,
        // and the empty constructor of a class without one at the class, as C# reports CS7036 at the constructor C# implies (the
        // owner, 2026-11-09, #409, comment 6737367678, for this id and for `syntax` below)
        Assert.Equal([(ErrorIds.ArgumentMismatch, 6)], Errors("class A {\n    pub A(int n) { }\n}\n\nclass B : A {\n    pub B() { }\n\n    pub B(int n) : base(n) { }\n}\n\nprint(B(1) == B(1))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 3)], Errors("class A(int N)\n\nclass B : A\n\nprint(1)"));
        // `: base(...)` in a further constructor of a class with a primary constructor is `constructor-must-chain`, without a
        // base class (the owner, 2026-11-09, #429, comment 6752598091) and with one (the owner, 2026-11-10, #435, comment
        // 6762144386), and in a class without a primary constructor and without a base class `syntax`; its arguments read no
        // field of the instance, a field of the base's among them, which is `static-mismatch` (#429, comment 6752598091), take
        // the types of the base's parameters, and reach no constructor of the base without `pub` (F9)
        Assert.Equal([(ErrorIds.ConstructorMustChain, 4)], Errors("class A(int N)\n\nclass B(int M) : A(M) {\n    pub B() : base(1) { }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.ConstructorMustChain, 2)], Errors("class B(int M) {\n    pub B() : base(1) { }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class C {\n    pub C() : base() { }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.StaticMismatch, 4)], Errors("class A(int N)\n\nclass B : A {\n    pub B() : base(N) { }\n}\n\nprint(1)"));
        // a constructor that must chain reports that error alone: the arguments of its `: base(...)` are not read, so `N` of the
        // base gives no `static-mismatch` there (assumed, the build's reading, which #441's walk names, issue 39, comment 6767149029)
        Assert.Equal([(ErrorIds.ConstructorMustChain, 4)], Errors("class A(int N)\n\nclass B(int M) : A(M) {\n    pub B() : base(N) { }\n}\n\nprint(1)"));
        // a `static` member of the class is read there as in a `static` method, and one of another class through its name *(assumed)*
        Clean("class C(int N) {\n    pub static int Four = 4\n\n    pub static int Twice(int n) => n * 2\n\n    pub C() : this(Four) { }\n\n    pub C(string s) : this(Twice(3)) { }\n}\n\nprint(C().N)\nprint(C(\"s\").N)");
        Clean("class Config {\n    pub static int Four = 4\n}\n\nclass A(int Legs)\n\nclass Dog : A {\n    pub Dog() : base(Config.Four) { }\n}\n\nprint(Dog().Legs)");
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("class A(int N)\n\nclass B : A {\n    pub B() : base(\"s\") { }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("class A {\n    A(int n) { }\n}\n\nclass B : A {\n    pub B() : base(1) { }\n}\n\nprint(1)"));
    }

    [Theory]
    [InlineData("class P {\n    int x\n\n    pub P() {\n        Show(this)\n        x = 1\n    }\n}\n\nvoid Show(P p) {\n}\n\nprint(1)", "5: `this` before the constructor assigns `x` on every path, which would reach a field with no value (K14)")]
    [InlineData("class P {\n    int x\n\n    pub P() {\n        Go()\n        x = 1\n    }\n\n    pub void Go() {\n    }\n}\n\nprint(1)", "5: a call of the method `Go` before the constructor assigns `x` on every path, which would reach a field with no value (K14)")]
    [InlineData("class P {\n    mut int x\n\n    pub P() {\n        f = () => x\n        x = 1\n        print(f())\n    }\n}\n\nprint(1)", "5: a lambda that reads `x` before the constructor assigns it on every path (K14, F15)")]
    [InlineData("class P {\n    mut int x\n\n    pub P() {\n        f = () => {\n            x = 1\n        }\n        x = 2\n        f()\n    }\n}\n\nprint(1)", "6: a lambda that assigns `x` before the constructor assigns it on every path (K14, F15)")]
    [InlineData("class P {\n    mut int x\n\n    pub P(bool b) {\n        if b {\n            x = 1\n        }\n\n        x = 2\n    }\n}\n\nprint(1)", "9: an assignment of the `mut` field `x` that one path to it reaches with the field assigned and another without (K14)")]
    [InlineData("class P {\n    int x\n    int y = x + 1\n\n    pub P() {\n        x = 1\n    }\n\n    pub int Y() => y\n}\n\nprint(P().Y())", "3: a default of `y` that reads `x`, a field a constructor's body assigns after every default has run (K7, K14)")]
    [InlineData("class A {\n    pub A() {\n        Go()\n    }\n\n    pub virtual void Go() {\n    }\n}\n\nclass B : A {\n    pub override void Go() {\n    }\n}\n\nprint(1)", "3: a call of the method `Go` in a constructor of `A`, a class another class derives from, where an override could read a field of the derived class while the constructor runs (K6, K14)")]
    [InlineData("class A(int N) {\n    pub A() : this(1) {\n        print(this.N)\n    }\n}\n\nclass B(int N) : A\n\nprint(1)", "3: `this` in a constructor of `A`, a class another class derives from, where an override could read a field of the derived class while the constructor runs (K6, K14)")]
    [InlineData("class P {\n    pub P() : this(1) { }\n\n    pub P(int n) : this() { }\n}\n\nprint(1)", "2: `: this(...)` calls that come back to this constructor of `P` through 2 calls, which would never end (K14)")]
    [InlineData("class P {\n    pub P(int n) : this(n) { }\n}\n\nprint(1)", "2: `: this(...)` calls that come back to this constructor of `P` through 1 call, which would never end (K14)")]
    [InlineData("class A(int N)\n\nclass B : A(1) {\n    pub B() { }\n}\n\nprint(1)", "3: arguments after the name of the base `A` for a class without a primary constructor, whose constructors pass them with `: base(...)` (K10, K14)")]
    public void What_a_constructor_of_a_class_body_reaches_before_the_instance_is_built_is_not_supported(string program, string expected)
    {
        // K14: the instance before every field is assigned (Swift's rule), `this` and a method of it in a class with derived classes,
        // `: this(...)` calls that come back to their constructor (C#'s CS0768), a `mut` field assigned where one path assigned it and
        // another did not, a default that reads a field a constructor's body assigns (the owner, 2026-11-03, against `field-unassigned`
        // at the read), and arguments after the name of the base of a class without a primary constructor, whose constructors pass them
        // with `: base(...)`; the one line is all: the helper finds no error beside it, so after the `mut` field's assignment the field
        // counts as assigned, and no `field-unassigned` follows at the constructor (E1)
        Assert.Equal([expected], NotSupported(program));
    }

    [Fact]
    public void A_static_method_has_no_instance_and_is_called_by_its_class_name()
    {
        // K7: `T.M(args)` from outside, `M(args)` alone inside the class, from a method of the instance and from another `static` one,
        // recursion as `T.M`, and a lambda of a `static` method that calls one (F11)
        Clean("class C(mut int V) {\n    pub static C Zero() => C(0)\n\n    pub static C From(int n) {\n        made = Zero()\n        made.V = Twice(n)\n        return made\n    }\n\n    pub int Doubled() => Twice(V)\n\n    pub static int Fact(int n) {\n        if n <= 1 {\n            return 1\n        }\n\n        return n * C.Fact(n - 1)\n    }\n\n    pub static () => int Later() => () => Fact(3)\n\n    static int Twice(int n) => n * 2\n}\n\nprint(C.From(3).Doubled())\nprint(C.Fact(5))\nprint(C.Later()())");
        // F9: a `static` method without `pub` is its class's own
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class C(int V) {\n    static int Hidden() => 1\n}\n\nprint(C.Hidden())"));
        // F13: a `static` and an instance method of one name with the same parameter types are `duplicate-function`, as two methods are
        Assert.Equal([(ErrorIds.DuplicateFunction, 3)], Errors("class C(int V) {\n    pub static int M() => 1\n    pub int M() => 2\n}\n\nprint(C.M())"));
        // A5: a `static` `Text()` gives an instance no text
        Assert.Equal([(ErrorIds.NoText, 5)], Errors("class C(int V) {\n    pub static string Text() => \"s\"\n}\n\nprint(C(1))"));
        // the product pass's Q2: inside its class, a `static` method hides a top-level function of its name, as a method of the instance does
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors("string Twice(string s) => s\n\nclass C(int V) {\n    static int Twice(int n) => n * 2\n\n    pub int Get() => Twice(V)\n    pub string Bad() => Twice(\"a\")\n}\n\nprint(C(1).Get())"));
    }

    [Fact]
    public void A_default_of_a_method_s_parameter_is_a_constant_that_fits_it_as_a_function_s_is()
    {
        // F12, D11: the default of a `static` and of an instance method, a literal and data values of constants, left out and by name
        Clean("data R(int A = 1)\n\nclass C(int V) {\n    pub static int F(R r = R()) => r.A\n\n    pub int G(int x = 2, R r = R(A: 3)) => V + x + r.A\n}\n\nprint(C.F())\nprint(C(1).G())\nprint(C(1).G(r: R(4)))");
        // F12: one that is no constant is `default-not-constant` at the parameter, and one of another type `type-mismatch`, as a function's
        Assert.Equal([(ErrorIds.DefaultNotConstant, 4)], Errors("int Other() => 1\n\nclass C(int V) {\n    pub static int F(int x = Other()) => x\n}\n\nprint(C.F(2))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("class C(int V) {\n    pub int G(int x = \"a\") => x\n}\n\nprint(C(1).G(2))"));
        // F12 with K7: the members of the class are in sight there, as C# reads it, and a field, a `static` field, a method or `this`
        // is no constant (CS1736); `this` or a field or a method of an instance in a `static` method's default is K19's error, as in its body
        Assert.Equal([(ErrorIds.DefaultNotConstant, 2)], Errors("class C(int A) {\n    pub int G(int x = A) => x\n}\n\nprint(C(1).G(2))"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 3)], Errors("class C(int V) {\n    pub static int Step = 1\n    pub static int F(int x = Step) => x\n}\n\nprint(C.F(2))"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 3)], Errors("class C(int V) {\n    pub static int One() => 1\n    pub int G(int x = One()) => x\n}\n\nprint(C(1).G(2))"));
        Assert.Equal([(ErrorIds.DefaultNotConstant, 2)], Errors("class C(int V) {\n    pub int G(C c = this) => c.V\n}\n\nprint(C(1).G())"));
        Assert.Equal([(ErrorIds.StaticMismatch, 2)], Errors("class C(int A) {\n    pub static int F(int x = A) => x\n}\n\nprint(C.F(2))"));
        Assert.Equal([(ErrorIds.StaticMismatch, 3)], Errors("class C {\n    pub int G() => 1\n    pub static int F(int x = G()) => x\n}\n\nprint(C.F(1))"));
        Assert.Equal([(ErrorIds.StaticMismatch, 2)], Errors("class C(int V) {\n    pub static int F(C c = this) => c.V\n}\n\nprint(C.F(C(1)))"));
        // F12: a call takes the default of the method its receiver's static type names, so an override without one has none on its
        // own type, while a call through the base takes the base's (the owner, 2026-11-05, #156, comment 6659240390)
        Assert.Equal([(ErrorIds.ArgumentMismatch, 10)], Errors("class A {\n    pub virtual int F(int x = 1) => x\n}\n\nclass B : A {\n"
            + "    pub override int F(int x) => x * 10\n}\n\nA a = B()\nprint(B().F() + a.F())"));
        Clean("class A {\n    pub virtual int F(int x) => x\n}\n\nclass B : A {\n    pub override int F(int x = 2) => x * 10\n}\n\n"
            + "A a = B()\nprint(B().F() + a.F(3))");
        // V10: no variable is in sight there, as none is in a function's default
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors("n = 1\n\nclass C(int V) {\n    pub int G(int x = n) => x\n}\n\nprint(C(1).G(2) + n)"));
    }

    [Fact]
    public void A_static_field_holds_a_constant_that_nothing_assigns()
    {
        // K18, K20: a constant of each type the checker reads, and one that reads a `static` field of its class declared above it, by its
        // name and as `T.F`; read by its name inside the class, in a method and a lambda, and as `T.F` outside it
        Clean("enum Kind { A, B }\n\nclass C(int V) {\n    pub static int Step = 2\n    static int Four = Step * 2\n    pub static int Eight = C.Four * 2\n    pub static string Name = \"c\"\n    pub static double Half = 0.5\n    pub static decimal Price = 1\n    pub static Kind K = Kind.B\n    pub static char Ch = 'A'\n    pub static bool Yes = true\n    pub static duration D = 5s\n\n    pub int Get() {\n        f = () => Step + V\n        return f() + Four\n    }\n}\n\nprint(C(1).Get() + C.Eight)\nprint(\"{C.Name} {C.Half} {C.Price} {C.K} {C.Ch} {C.Yes} {C.D}\")");
        // a read outside an initial value is a value of its type and no constant, as C#'s `static readonly`: no literal's reach (T7),
        // and no constant zero (T25)
        Assert.Equal([(ErrorIds.NarrowingConversion, 5)], Errors("class C(int V) {\n    pub static int A = 2\n}\n\nbyte b = C.A\nprint(b)"));
        Clean("class C(int V) {\n    pub static int Zero = 0\n}\n\nx = 5\nprint(x / C.Zero)");
        // T1, T6: an initial value of another type, or out of the written type's range, as a variable's
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("class C(int V) {\n    pub static int A = \"s\"\n}\n\nprint(C.A)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 2)], Errors("class C(int V) {\n    pub static byte B = 300\n}\n\nprint(C.B)"));
        // F11: a call of a `static` field is a call of its value, as `T.F()` and by its name inside the class
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("class C(int V) {\n    pub static int Step = 2\n}\n\nprint(C.Step())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("class C(int V) {\n    pub static int Step = 2\n\n    pub int Get() => Step()\n}\n\nprint(C(1).Get())"));
        // K18: nothing assigns a `static` field, as `T.F` or by its name inside the class
        Assert.Equal([(ErrorIds.AssignImmutable, 5)], Errors("class C(int V) {\n    pub static int Step = 2\n}\n\nC.Step = 3\nprint(C.Step)"));
        Assert.Equal([(ErrorIds.AssignImmutable, 4)], Errors("class C(int V) {\n    pub static int Step = 2\n    pub void Set() {\n        Step = 3\n    }\n}\n\nC(1).Set()"));
        // K18: `static mut` and a class held are `static-state`, and a read or an assignment of such a field carries nothing more (E1)
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("class C(int V) {\n    static mut int Total = 0\n\n    pub void Add() {\n        Total = Total + 1\n    }\n}\n\nC(1).Add()"));
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("class C(int V) {\n    pub static C? None = null\n}\n\nprint(C.None == null)"));
        Assert.Equal([(ErrorIds.StaticState, 4)], Errors("class C(int V)\n\nclass R {\n    pub static List<C> All = []\n}\n\nprint(1)"));
        // K18 (the owner, 2026-11-15, issue 519, comment 6891937666, "Written type, Rust"): an interface's type and a function type, read
        // by the field's written type whatever the program puts there, `I` with no class that implements it and a function that captures
        // nothing; no class's field names a type parameter, since a class takes none in this build (T19)
        Assert.Equal([(ErrorIds.StaticState, 5)], Errors("interface I {\n}\n\nclass C {\n    pub static I? None = null\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("class C {\n    pub static () => int One = () => 1\n}\n\nprint(1)"));
        // K18, K7: the type K18 reads is always written, a field being written `Type name`; `static mut` with no type, the one field the
        // front end reads without one (K7 with V2), is `static-state` by its `mut` where its value is of a type K18 admits, and one with
        // neither is `syntax` (ParserTests)
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("class C {\n    pub static mut One = 1\n}\n\nprint(1)"));
        // K18 (assumed in §4): a name no declaration gives in the written type is `unknown-name`, the type read whole before it is
        // judged, and an initial value not of that type gives way to `static-state`, the value read after the type
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors("interface I {\n}\n\nclass C {\n    pub static Map<I, Nope>? m = null\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.StaticState, 5)], Errors("interface I {\n}\n\nclass C {\n    pub static I x = \"a\"\n}\n\nprint(1)"));
        // V9: a `static` field of the name of another field or of a method is `redeclared`
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("class C(int V) {\n    pub static int A = 1\n    pub static int A = 2\n}\n\nprint(C.A)"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("class C(int V) {\n    pub static int V = 1\n}\n\nprint(C.V)"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("class C(int V) {\n    pub static int Step = 2\n    pub static int Step() => 1\n}\n\nprint(1)"));
        // F9: a `static` field without `pub` is its class's own
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class C(int V) {\n    static int Step = 2\n}\n\nprint(C.Step)"));
        // K18, K14: a `static` field without `=` takes no value, since no constructor assigns one, at the field
        var (unassigned, _) = Check("class C {\n    pub static int Step\n}\n\nprint(1)");
        Assert.Equal(["2: the `static` field `Step` takes no value: it has no `=`, and no constructor assigns a `static` field (K14, K18)"], unassigned.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList());
        Assert.All(unassigned.Items, d => Assert.Equal(ErrorIds.FieldUnassigned, d.Id));
    }

    /// <summary>
    /// K18 (the owner, 2026-11-15, issue 519, comment 6891937666, "Written type, Rust"): a <c>static</c> field whose written type holds an
    /// interface's type or a function type, through a list's items, a map's values or a data value's fields, is <c>static-state</c>.
    /// </summary>
    [Theory]
    [InlineData("interface I {\n}\n\nclass C {\n    pub static List<I>? Items = null\n}\n\nprint(1)", 5)] // a list's items
    [InlineData("class C {\n    pub static Map<string, () => int>? Fs = null\n}\n\nprint(1)", 2)] // a map's values
    [InlineData("interface I {\n}\n\ndata D(I X)\n\nclass C {\n    pub static D? Held = null\n}\n\nprint(1)", 7)] // a data value's fields
    public void A_static_field_whose_written_type_holds_an_interface_or_a_function_type_is_static_state(string program, int line) =>
        Assert.Equal([(ErrorIds.StaticState, line)], Errors(program));

    [Fact]
    public void The_initial_value_of_a_static_field_reads_any_static_field_and_a_cycle_among_them_is_static_cycle()
    {
        // K20 (the owner, 2026-11-02, "any class's static field, in any order, as Rust"): a field declared below, and one of a class
        // declared below that reads a field of the first, are the constants they hold, each read first; the field that reads them goes on
        // reading its own class's names after the other class's value
        Clean("class C(int V) {\n    pub static int A = D.E * B\n    pub static int B = 2\n}\n\nclass D(int V) {\n    pub static int E = C.B + 1\n}\n\nprint(C.A)");
        Clean("class C(int V) {\n    pub static int A = D.E * B\n    pub static int B = 2\n}\n\nclass D(int V) {\n    pub static int E = 3\n}\n\nprint(C.A)");
        // a read inside an initial value is the constant the field holds, of the field's type: a constant division by zero (T25), a
        // constant overflow (T6), and an `int` that does not go into a `byte` as an integer literal would (T7)
        Assert.Equal([(ErrorIds.ConstantDivideByZero, 2)], Errors("class C(int V) {\n    pub static int Q = 1 / Zero\n    pub static int Zero = 0\n}\n\nprint(C.Q)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 2)], Errors("class C(int V) {\n    pub static int Q = Big * 2\n    pub static int Big = 2000000000\n}\n\nprint(C.Q)"));
        Assert.Equal([(ErrorIds.NarrowingConversion, 2)], Errors("class C(int V) {\n    pub static byte B = D.Small\n}\n\nclass D(int V) {\n    pub static int Small = 100\n}\n\nprint(C.B)"));

        // a cycle is reported once, at its field that stands first in the file, naming the fields from there in the order they read each
        // other: a field that reads itself, two fields of two classes, three fields that a field above them reads, which carries nothing
        // more (E1), and a cycle whose first field in the file is read after the other
        static List<string> Cycles(string program)
        {
            var (diagnostics, _) = Check(program);
            Assert.All(diagnostics.Items, d => Assert.Equal(ErrorIds.StaticCycle, d.Id));
            return diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList();
        }

        const string Said = ": the initial values of `static` fields read each other in a cycle (K20)";
        Assert.Equal(["2: `C.A` reads `C.A`" + Said], Cycles("class C(int V) {\n    pub static int A = A + 1\n}\n\nprint(C.A)"));
        Assert.Equal(["2: `C.A` reads `D.B`, which reads `C.A`" + Said], Cycles("class C(int V) {\n    pub static int A = D.B + 1\n}\n\nclass D(int V) {\n    pub static int B = C.A * 2\n}\n\nprint(C.A)"));
        Assert.Equal(["3: `C.A` reads `C.B`, which reads `C.D`, which reads `C.A`" + Said], Cycles("class C(int V) {\n    pub static int Z = A + 1\n    pub static int A = B + 1\n    pub static int B = D + 1\n    pub static int D = A + 1\n}\n\nprint(C.Z)"));
        Assert.Equal(["3: `C.A` reads `C.B`, which reads `C.A`" + Said], Cycles("class C(int V) {\n    pub static int Z = B + 1\n    pub static int A = B * 2\n    pub static int B = A + 1\n}\n\nprint(C.Z)"));
        // two cycles through one field are one error, the second reaching a field the first refused (E1); two apart are one each
        Assert.Equal([(ErrorIds.StaticCycle, 2)], Errors("class C(int V) {\n    pub static int A = B + E\n    pub static int B = A + 1\n    pub static int E = A + 2\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.StaticCycle, 2), (ErrorIds.StaticCycle, 7)], Errors("class C(int V) {\n    pub static int B = A + 1\n    pub static int A = B + 1\n}\n\nclass D(int V) {\n    pub static int X = Y\n    pub static int Y = X\n}\n\nprint(1)"));
        // a cycle that closes on a field a reported cycle refused, the one under way or one read before it, adds no error, in any order (E1)
        string[] shared = ["    pub static int P = Q", "    pub static int Q = R + P", "    pub static int R = Q"];
        int[][] orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        foreach (var order in orders)
        {
            var program = "class C(int V) {\n" + string.Join("\n", order.Select(i => shared[i])) + "\n}\n\nprint(1)";
            Assert.Equal([ErrorIds.StaticCycle], Errors(program).Select(e => e.Id));
        }

        Assert.Equal([(ErrorIds.StaticCycle, 3)], Errors("class C(int V) {\n    pub static int X = Y\n    pub static int Y = Z\n    pub static int Z = Y + W\n    pub static int W = X\n}\n\nprint(1)"));
        // a field that reads one whose initial value is no constant carries nothing beyond that field's `not supported` (E1)
        Assert.StartsWith("4: ", Assert.Single(NotSupported("int Seven() => 7\n\nclass C(int V) {\n    pub static int X = Seven()\n    pub static int Y = X + 1\n}\n\nprint(C.Y)")));
    }

    [Fact]
    public void A_static_method_named_without_a_call_is_a_method_as_a_value()
    {
        // F11: a method as a value stays unread, through its class and by its name inside it; K19's `static-mismatch` is for a method of
        // an instance where no instance is (the theory below)
        Assert.Equal(["5: a method as a value, named without a call (K7, F11)"], NotSupported("class C(int V) {\n    pub static int Make() => 1\n}\n\nprint(C.Make)"));
        Assert.Equal(["3: a method as a value, named without a call (K7, F11)"], NotSupported("class C(int V) {\n    pub static int Make() => 1\n    pub static int Bad() => Make\n}\n\nprint(C.Bad())"));
        Assert.Equal(["3: a method as a value, named without a call (K7, F11)"], NotSupported("class C(int V) {\n    pub int Get() => V\n    pub int Bad() => Get\n}\n\nprint(C(1).Bad())"));
    }

    [Theory]
    [InlineData("class C(int V) {\n    pub int Get() => V\n}\n\nprint(C.Get())", "5: `Get` is a method of an instance of `C`, not of the class: call it on an instance (K7, K19)")]
    [InlineData("class C(int V) {\n    pub int Get() => V\n}\n\nprint(C.Get)", "5: `Get` is a method of an instance of `C`, not of the class: call it on an instance (K7, K19)")]
    [InlineData("class C(int V) {\n    pub int Get() => V\n    pub static int Bad() => Get\n}\n\nprint(C.Bad())", "3: a `static` member has no instance: `Get` is a method of an instance of `C` (K7, K19)")]
    [InlineData("class C(int V)\n\nprint(C.V)", "3: `V` is a field of an instance of `C`, not of the class: read it from an instance (K7, K19)")]
    [InlineData("class C(int V) {\n    pub static C Make() => C(1)\n}\n\nc = C(2)\nprint(c.Make().V)", "6: `Make` is a `static` method of `C`: call it as `C.Make(...)` (K7, K19)")]
    [InlineData("class C(int V) {\n    pub static int Step = 2\n}\n\nc = C(1)\nprint(c.Step)", "6: `Step` is a `static` field of `C`: read it as `C.Step` (K7, K19)")]
    [InlineData("class C(int V) {\n    pub static int Bad() => V\n}\n\nprint(C.Bad())", "2: a `static` member has no instance: `V` is a field of an instance of `C` (K7, K19)")]
    [InlineData("class C(int V) {\n    pub static int Bad() => this.V\n}\n\nprint(C.Bad())", "2: a `static` member has no instance, and so no `this` (K7, K19)")]
    [InlineData("class C(int V) {\n    pub int Get() => V\n    pub static int Bad() => Get()\n}\n\nprint(C.Bad())", "3: a `static` member has no instance: `Get` is a method of an instance of `C` (K7, K19)")]
    [InlineData("class C(mut int V) {\n    pub static int Bad() {\n        V = 3\n        return 1\n    }\n}\n\nprint(C.Bad())", "3: a `static` member has no instance: `V` is a field of an instance of `C` (K7, K19)")]
    [InlineData("class C(int V) {\n    pub static () => int Bad() => () => V\n}\n\nprint(1)", "2: a `static` member has no instance: `V` is a field of an instance of `C` (K7, K19)")]
    [InlineData("class C(int V) {\n    pub static int A = V\n}\n\nprint(C.A)", "2: a `static` member has no instance: `V` is a field of an instance of `C` (K7, K19)")]
    [InlineData("class A(int Legs)\n\nclass Dog : A {\n    pub Dog() : base(Legs) { }\n}\n\nprint(1)", "4: the arguments of `: base(...)` read the constructor's parameters, and no instance exists yet: `Legs` is a field of an instance of `Dog` (K14)")]
    [InlineData("class A(int Legs)\n\nclass Dog : A {\n    pub Dog() : base(this.Legs) { }\n}\n\nprint(1)", "4: the arguments of `: base(...)` read the constructor's parameters, and no instance exists yet, and so no `this` (K14)")]
    [InlineData("class A(int Legs)\n\nclass Dog : A {\n    pub Dog() : base(Count()) { }\n\n    pub int Count() => 4\n}\n\nprint(1)", "4: the arguments of `: base(...)` read the constructor's parameters, and no instance exists yet: `Count` is a method of an instance of `Dog` (K14)")]
    [InlineData("class C(int N) {\n    pub C() : this(N) { }\n}\n\nprint(C().N)", "2: the arguments of `: this(...)` read the constructor's parameters, and no instance exists yet: `N` is a field of an instance of `C` (K14)")]
    [InlineData("class C(int N) {\n    pub C() : this(F(() => N)) { }\n\n    pub static int F(() => int f) => f()\n}\n\nprint(C().N)", "2: the arguments of `: this(...)` read the constructor's parameters, and no instance exists yet: `N` is a field of an instance of `C` (K14)")]
    public void A_member_on_the_other_side_of_static_is_static_mismatch_and_names_its_side(string program, string expected)
    {
        // K19, the product pass's Q1 (b): one id for a member of an instance where no instance is, as C#'s CS0120 and CS0026, and for a
        // `static` member reached through an instance, as C#'s CS0176, its text saying on which side the member is; K14: the arguments
        // of a constructor's `: this(...)` and `: base(...)` are such a place, a lambda among them, with a text that says no instance
        // exists yet (the owner, 2026-11-09, #429, comment 6752598091)
        var (diagnostics, _) = Check(program);
        Assert.Equal([expected], diagnostics.Sorted.Select(d => $"{d.Line}: {d.Message}").ToList());
        Assert.All(diagnostics.Items, d => Assert.Equal(ErrorIds.StaticMismatch, d.Id));
    }

    [Fact]
    public void A_class_takes_the_fields_and_methods_of_its_base_and_overrides_what_the_base_marks_virtual()
    {
        // K6, K10: the short form takes the base's parameters first, the explicit form computes them; K11: a parameter with a base
        // field's name and type is that field; the base's methods are the class's, a `prot` one inside it (F9); a value of the class
        // stands where its base is required, a `weak` one too (R3), and `==` takes the two (K13)
        Clean("class User(string Name)\nclass Admin(int Level) : User\nclass Guest(int Number) : User(\"guest {Number}\")\nclass Owner(string Name, int Level) : User(Name)\n\nUser a = Admin(\"Ann\", 3)\nprint(a.Name)\nprint(Guest(7).Name)\nprint(Owner(\"Bo\", 1).Name)\nprint(a == Admin(\"Ann\", 3))");
        Clean("class User(string Name, string Mail)\nclass Admin(string Name, int Level) : User\n\nprint(Admin(\"a\", \"m\", 1).Level)");
        Clean("class Shape {\n    pub virtual int Area() => 0\n    prot int Twice(int x) => x * 2\n}\nclass Square(int Side) : Shape() {\n    pub override int Area() => Twice(Side * Side)\n}\n\nShape s = Square(2)\nprint(s.Area())");
        Clean("class A(int N)\nclass B(int M) : A\nclass Keep(weak A? W)\n\nb = B(1, 2)\nweak B? wb = b\nk = Keep(wb)\nA? a = k.W\nprint(a == b)");
        // a base method the class cannot see is hidden by nothing, and `override` can be overridden again (K7, assumed in the reference)
        Clean("class A {\n    int Get() => 1\n\n    pub int Use() => Get()\n}\nclass B : A {\n    pub int Get() => 2\n}\n\nprint(B().Get() + B().Use())");
        Clean("class A {\n    pub virtual int Get() => 1\n}\nclass B : A {\n    pub override int Get() => 2\n}\nclass C : B {\n    pub override int Get() => 3\n}\n\nA x = C()\nprint(x.Get())");
        // T1: a base's value is no derived class's; F9: a `prot` method outside the classes that derive from its class is `not-visible`
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("class A(int N)\nclass B(int M) : A\n\nB b = A(1)\nprint(b.M)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors("class A(int N)\nclass B(int M)\n\nprint(A(1) == B(1))"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class A {\n    prot int Get() => 1\n}\n\nprint(A().Get())"));
        // K16, K17: the errors of the two forms, each once, and no second error where the class is used
        Assert.Equal([(ErrorIds.BaseFieldClash, 2)], Errors("class User(string Name)\nclass Admin(int Name) : User(\"x\")\n\nprint(Admin(1).Name)"));
        Assert.Equal([(ErrorIds.BaseFieldClash, 2)], Errors("class User(string Name)\nclass Admin(string Name, int Level) : User(\"guest\")\n\nprint(Admin(\"a\", 1).Name)"));
        Assert.Equal([(ErrorIds.BaseFieldClash, 2)], Errors("class User(string Name)\nclass Admin(int Name) : User\n\nprint(Admin(\"Ann\", 1).Name)"));
        Assert.Equal([(ErrorIds.BaseFieldClash, 2)], Errors("class User(string Name, string Mail)\nclass Admin(string Mail, int Level) : User\n\nprint(Admin(\"a\", \"m\", 1).Level)"));
        Assert.Equal([(ErrorIds.BaseFieldClash, 3)], Errors("class User(string Name)\nclass Guest(int Number) : User(\"guest\")\nclass Admin(string Name, int Level) : Guest\n\nprint(Admin(7, \"a\", 1).Level)"));
        Assert.Equal([(ErrorIds.NoPrimaryConstructor, 4)], Errors("class Animal {\n    pub int Legs() => 4\n}\nclass Dog(string Name) : Animal\n\nprint(Dog(\"Rex\").Name)"));
        Clean("class Animal {\n    pub int Legs() => 4\n}\nclass Dog(string Name) : Animal()\n\nprint(Dog(\"Rex\").Legs())");
        // K7: an override without its marks, one of nothing or of a private method, and one of another return type, at the method
        const string animal = "class Animal {\n    pub virtual string Sound() => \"quiet\"\n    pub string Name() => \"animal\"\n    string Secret() => \"s\"\n}\n";
        Assert.Equal([(ErrorIds.HidesMember, 7)], Errors(animal + "class Dog : Animal {\n    pub string Sound() => \"woof\"\n}\n\nprint(Dog().Sound())"));
        Assert.Equal([(ErrorIds.HidesMember, 7)], Errors(animal + "class Dog : Animal {\n    pub string Name() => \"dog\"\n}\n\nprint(Dog().Name())"));
        // F9 with K7: a base method marked `internal` is one the derived class sees in its folder, so a method of its name and parameters hides it
        const string quiet = "class Animal {\n    internal string Quiet() => \"q\"\n}\n";
        Assert.Equal([(ErrorIds.HidesMember, 5)], Errors(quiet + "class Dog : Animal {\n    pub string Quiet() => \"d\"\n}\n\nprint(Dog().Quiet())"));
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 5)], Errors(quiet + "class Dog : Animal {\n    pub override string Quiet() => \"d\"\n}\n\nprint(Dog().Quiet())"));
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 7)], Errors(animal + "class Dog : Animal {\n    pub override string Name() => \"dog\"\n}\n\nprint(Dog().Name())"));
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 7)], Errors(animal + "class Dog : Animal {\n    pub override string Run() => \"run\"\n}\n\nprint(Dog().Run())"));
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 7)], Errors(animal + "class Dog : Animal {\n    pub override string Secret() => \"d\"\n}\n\nprint(Dog().Secret())"));
        Assert.Equal([(ErrorIds.OverrideReturnType, 7)], Errors(animal + "class Dog : Animal {\n    pub override int Sound() => 1\n}\n\nprint(Dog().Sound())"));
        Clean(animal + "class Dog : Animal {\n    pub override string Sound() => \"woof\"\n    pub string Name(int n) => \"dog\"\n    pub string Secret() => \"d\"\n}\n\nprint(Dog().Sound())\nprint(Dog().Name(1))\nprint(Dog().Secret())");
        // K7 with F9 (the owner, 2026-11-02, #110, "allowed as written"): an override is as visible as it writes; one without `pub` is
        // private to its class, reached by a call through the base and inside the class, and `not-visible` on the derived type outside
        // it; a `prot` one is `prot`, and a `pub` override of a `prot` method is `pub`; a class derived from the one with the private
        // override takes it as the method of that name *(assumed)*, inside it as outside, and its own `pub` override is `pub`
        const string bare = "class Dog : Animal {\n    override string Sound() => \"woof\"\n    pub string Bark() => Sound()\n}\n";
        Clean(animal + bare + "\nAnimal a = Dog()\nprint(a.Sound())\nprint(Dog().Bark())");
        Assert.Equal([(ErrorIds.NotVisible, 11)], Errors(animal + bare + "\nprint(Dog().Sound())"));
        Assert.Equal([(ErrorIds.NotVisible, 10)], Errors(animal + "class Dog : Animal {\n    prot override string Sound() => \"woof\"\n}\n\nprint(Dog().Sound())"));
        Clean("class A {\n    prot virtual int Get() => 1\n}\nclass B : A {\n    pub override int Get() => 2\n}\n\nprint(B().Get())");
        // an `internal` method is seen by a class derived from it in its folder (F9), so it is no private method that `virtual` is refused on
        Clean("class A {\n    internal virtual int Get() => 1\n}\nclass B : A {\n    internal override int Get() => 2\n}\n\nA x = B()\nprint(x.Get())\nprint(B().Get())");
        Assert.Equal([(ErrorIds.NotVisible, 9)], Errors("class A {\n    prot virtual int Get() => 1\n}\nclass B : A {\n    pub override int Get() => 2\n}\n\nA x = B()\nprint(x.Get())"));
        Assert.Equal([(ErrorIds.NotVisible, 12)], Errors(animal + bare + "class Puppy : Dog\n\nprint(Puppy().Sound())"));
        Assert.Equal([(ErrorIds.NotVisible, 11)], Errors(animal + bare + "class Puppy : Dog {\n    pub string Call() => Sound()\n}\n\nprint(Puppy().Call())"));
        Clean(animal + bare + "class Puppy : Dog {\n    pub override string Sound() => \"yip\"\n}\n\nAnimal p = Puppy()\nprint(p.Sound())\nprint(Puppy().Sound())");
        // K13: `==` on a base reads its derived classes, a field without `==` among them as D3 reads a data type's (`type-mismatch`)
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("class A(int N)\nclass B(Map<string, int> M) : A\n\nx = A(1)\nprint(x == x)"));
        Clean("class A(mut int N)\nclass B(Map<string, int> M) : A\n\nx = A(1)\nprint(x == x)");
        // R2, R4: a field of a base's type reaches every class derived from it *(assumed)*
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class A(mut Item? Next)\nclass Item(int V)\nclass Wrap(A Inner) : Item\n\nprint(1)"));
        Clean("class A(mut Item? Next)\nclass Item(int V)\nclass Wrap(A Inner)\n\nprint(1)");
        // C4, O5: an arm of the class that is the case, of a base class and of a class nothing derives from, is read; an arm of a
        // class derived from a case tests the instance's class at run time (the owner, 2026-11-02, #110, I6), in a `match` and in a
        // postfix `else`, over the class, a union and a `T?`; it covers no case, so the arms need `else` or the case's own arm after it
        // (O8), and one after the case's own arm is `unreachable-arm` (C4)
        Clean("class A\nclass B : A\nclass C\n\nint | A | C Pick(int n) {\n    if n > 0 {\n        return n\n    }\n    return B()\n}\n\nprint(match Pick(1) {\n    int n => n\n    A => 0\n    C => 1\n})\nx = Pick(0) else {\n    A => 2\n    C => 3\n}\nprint(x)");
        Clean("class A\nclass B : A\n\nA x = B()\nprint(match x {\n    B b => 1\n    else => 2\n})\nprint(match x {\n    B b => 1\n    A a => 2\n})");
        Clean("class A\nclass B : A\n\nA? x = B()\nprint(match x {\n    null => 0\n    B b => 1\n    else => 2\n})\nint | A y = B()\nprint(match y {\n    int n => n\n    B b => 1\n    A a => 2\n})");
        Clean("class A\nclass B : A\n\nint | A Pick(int n) {\n    if n > 0 {\n        return n\n    }\n    return A()\n}\n\nx = Pick(1) else {\n    B => 0\n    else => 1\n}\nprint(x)");
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 5)], Errors("class A\nclass B : A\n\nA x = B()\nprint(match x {\n    B b => 1\n})"));
        Assert.Equal([(ErrorIds.UnreachableArm, 7)], Errors("class A\nclass B : A\n\nA x = B()\nprint(match x {\n    A a => 1\n    B b => 2\n})"));
        Assert.Equal([(ErrorIds.UnreachableArm, 13)], Errors("class A\nclass B : A\n\nint | A Pick(int n) {\n    if n > 0 {\n        return n\n    }\n    return A()\n}\n\nx = Pick(1) else {\n    A => 0\n    B => 1\n}\nprint(x)"));
    }

    [Fact]
    public void A_class_implements_the_interfaces_it_names_with_pub_methods_of_its_own_or_of_its_base()
    {
        // K6, K7: an interface gives the signatures of its methods; a class names it after its base class and has a `pub` method of
        // each signature, its own or its base's; a value of the class, or of a class derived from it, stands where the interface is
        // required, is called through it, printed by the interface's `Text` (A10), compared, and used as a map's key (K13)
        const string shape = "interface Shape {\n    int Area()\n    string Text()\n}\n";
        Clean(shape + "class Dot(int R) : Shape {\n    pub int Area() => R\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot(1)\nprint(s.Area())\nprint(s)\nprint(s == Dot(1))\nmut m = Map<Shape, int>()\nm[s] = 1\nprint(m.Count)");
        Clean(shape + "class Base {\n    pub int Area() => 1\n}\nclass Dot : Base, Shape {\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(s.Area())");
        Clean(shape + "class Base : Shape {\n    pub virtual int Area() => 1\n    pub string Text() => \"b\"\n}\nclass Dot : Base {\n    pub override int Area() => 2\n}\n\nShape s = Dot()\nprint(s.Area())");
        Clean("interface Shape {\n    int Area()\n    int Area(int n)\n}\n\nprint(1)");
        // K7: the class's own `pub` method implements where its base has a private one of that signature, and a `mut` parameter
        // implements a `mut` one (the control of the `missing-member` rows of I5 below)
        Clean(shape + "class Base {\n    int Area() => 1\n\n    pub int Use() => Area()\n}\nclass Dot : Base, Shape {\n    pub int Area() => 2\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(s.Area() + Dot().Use())");
        Clean("interface Bump {\n    void Go(mut int n)\n}\nclass C : Bump {\n    pub void Go(mut int n) {\n        n = n + 1\n    }\n}\n\nmut x = 1\nBump b = C()\nb.Go(mut x)\nprint(x)");
        // K7: a method missing, of another return type or other parameter types, or inherited without `pub`, is `missing-member` at the
        // class; one of the class's own without `pub` is `interface-method-private` at the method; F12: one signature twice
        Assert.Equal([(ErrorIds.MissingMember, 5)], Errors(shape + "class Dot : Shape {\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        var (missing, _) = Check(shape + "class Dot : Shape {\n    pub string Text() => \"dot\"\n}\n\nprint(1)");
        Assert.Contains("`int Area()`", Assert.Single(missing.Items).Message, StringComparison.Ordinal); // K7: the message names the method
        Assert.Equal([(ErrorIds.MissingMember, 5)], Errors(shape + "class Dot : Shape {\n    pub long Area() => 1\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.MissingMember, 5)], Errors(shape + "class Dot : Shape {\n    pub int Area(int n) => n\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.MissingMember, 8)], Errors(shape + "class Base {\n    int Area() => 1\n}\nclass Dot : Base, Shape {\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.InterfaceMethodPrivate, 6)], Errors(shape + "class Dot : Shape {\n    int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        // K7 with M7: `mut` is part of the signature (the owner, 2026-11-02, #110, I5): a method whose `mut` parameters differ, either
        // way, implements nothing and the class is `missing-member`, its own without `pub` among them, which is no
        // `interface-method-private`, and the message names the `mut`
        Assert.Equal([(ErrorIds.MissingMember, 4)], Errors("interface Bump {\n    void Go(mut int n)\n}\nclass C : Bump {\n    pub void Go(int n) {\n    }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.MissingMember, 4)], Errors("interface Bump {\n    void Go(int n)\n}\nclass C : Bump {\n    pub void Go(mut int n) {\n        n = n + 1\n    }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.MissingMember, 4)], Errors("interface Bump {\n    void Go(mut int n)\n}\nclass C : Bump {\n    void Go(int n) {\n    }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.MissingMember, 8)], Errors("interface Bump {\n    void Go(mut int n)\n}\nclass B {\n    pub void Go(int n) {\n    }\n}\nclass C : B, Bump\n\nprint(1)"));
        var (bump, _) = Check("interface Bump {\n    void Go(mut int n)\n}\nclass C : Bump {\n    pub void Go(int n) {\n    }\n}\n\nprint(1)");
        Assert.Contains("`void Go(mut int)`", Assert.Single(bump.Items).Message, StringComparison.Ordinal);
        // K6 with K7: a property is no method, so a `pub` property of the class or of its base implements no method of an interface, as
        // `d.Area()` on a property calls the value it gives: the class is `missing-member`
        Assert.Equal([(ErrorIds.MissingMember, 5)], Errors(shape + "class Dot : Shape {\n    pub int Area => 1\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.MissingMember, 8)], Errors(shape + "class Base {\n    pub int Area => 1\n}\nclass Dot : Base, Shape {\n    pub string Text() => \"dot\"\n}\n\nprint(1)"));
        // K7: a `static` method takes no instance, so it implements no method of an interface, as C# refuses it (CS0736): the class is
        // `missing-member`
        Assert.Equal([(ErrorIds.MissingMember, 5)], Errors("interface Named {\n    string Greet(int n)\n}\n\nclass S(int V) : Named {\n    pub static string Greet(int n) => \"static {n}\"\n}\n\nNamed x = S(1)\nprint(x.Greet(5))"));
        // K7: a body of a method of an interface is `syntax` at its line, and the signature stands (the owner, 2026-11-02, #110, I1;
        // the id *(assumed)*): nothing else is reported, and the class implements the method as the signature gives it
        const string bodied = "interface Shape {\n    int Area()\n    string Text() => \"area\"\n}\n";
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors(bodied + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(s.Area())"));
        Assert.Equal([(ErrorIds.Syntax, 3), (ErrorIds.MissingMember, 5)], Errors(bodied + "class Dot : Shape {\n    pub int Area() => 1\n}\n\nShape s = Dot()\nprint(s.Area())"));
        Assert.Equal([(ErrorIds.Syntax, 2), (ErrorIds.Syntax, 3)], Errors("interface Shape {\n    int Area() => 1\n    int Size() {\n        return 2\n    }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.DuplicateFunction, 3)], Errors("interface Shape {\n    int Area()\n    int Area()\n}\n\nprint(1)"));
        // T1: an instance of a class that does not name the interface is no value of it, and a value of the interface is no class's;
        // V10: a value of the interface has the interface's members alone
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(shape + "class Dot {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(s.Area())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nDot d = s\nprint(d.Area())"));
        Assert.Equal([(ErrorIds.UnknownName, 12)], Errors(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n    pub int Size() => 2\n}\n\nShape s = Dot()\nprint(s.Size())"));
        // A10: an interface without `string Text()` gives its values no text, whatever their classes declare
        Assert.Equal([(ErrorIds.NoText, 10)], Errors("interface Sized {\n    int Size()\n}\nclass Dot : Sized {\n    pub int Size() => 1\n    pub string Text() => \"dot\"\n}\n\nSized s = Dot()\nprint(s)"));
        // R8: a field of an interface's type reaches every class of the program that implements it
        Assert.Equal([(ErrorIds.ReferenceCycle, 4)], Errors("interface Node {\n    int V()\n}\nclass Link(mut Node? Next) : Node {\n    pub int V() => 1\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 4)], Errors("interface Node {\n    int V()\n}\nclass Holder(mut Node? Next)\nclass Leaf(Holder H) : Node {\n    pub int V() => 1\n}\n\nprint(1)"));
        Clean("interface Node {\n    int V()\n}\nclass Holder(mut Node? Next)\nclass Leaf(int H) : Node {\n    pub int V() => 1\n}\n\nprint(1)");
        // the message of a ring with a step through an interface's type cites R8, one of plain fields R2
        Assert.EndsWith("nothing would free such a ring (R8)", ErrorText("interface Node {\n    int V()\n}\nclass Link(mut Node? Next) : Node {\n    pub int V() => 1\n}\n\nprint(1)"), StringComparison.Ordinal);
        Assert.EndsWith("nothing would free such a ring (R8)", ErrorText("interface Node {\n    int V()\n}\nclass Holder(mut Node? Next)\nclass Leaf(Holder H) : Node {\n    pub int V() => 1\n}\n\nprint(1)"), StringComparison.Ordinal);
        Assert.EndsWith("nothing would free such a ring (R2)", ErrorText("interface Node {\n    int V()\n}\nclass Link(mut Link? Next) : Node {\n    pub int V() => 1\n}\n\nprint(1)"), StringComparison.Ordinal);
        // with R9: a ring with a step through an interface's type and a step through a field that can hold a function value, which reaches
        // the class a lambda captures, cites both
        Assert.EndsWith("nothing would free such a ring (R8, R9)", ErrorText("interface Node {\n    int V()\n}\nclass Box(mut () => int F) : Node {\n    pub int V() => 1\n}\nclass Cell(int N, Node? Next)\n\nc = Cell(1, null)\nb = Box(() => c.N)\nprint(b.V())"), StringComparison.Ordinal);
        // and one without `mut` too, with the `mut` field elsewhere on the ring (R8, *assumed* for a field without `mut`)
        Assert.Equal([(ErrorIds.ReferenceCycle, 4)], Errors("interface Node {\n    int V()\n}\nclass Holder(Node N)\nclass Leaf(mut Holder? H) : Node {\n    pub int V() => 1\n}\n\nprint(1)"));
        Clean("interface Node {\n    int V()\n}\nclass Holder(Node N)\nclass Leaf(mut Holder? H)\nclass Dot : Node {\n    pub int V() => 1\n}\n\nprint(1)");
        // K13: `==` on an interface reads every class that implements it, a field without `==` among them (`type-mismatch`), and an
        // instance of a class that does not name it is no operand
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(shape + "class Dot(Map<string, int> M) : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot(Map<string, int>())\nprint(s == s)"));
        Clean(shape + "class Dot(mut Map<string, int> M) : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot(Map<string, int>())\nprint(s == s)");
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\nclass Other\n\nShape s = Dot()\nprint(s == Other())"));
        // C4, O5: an arm of the interface that is the case is read; an arm of a class that implements it tests the instance's class at
        // run time (the owner, 2026-11-02, #110, I6), and covers no case (O8); one after the interface's own arm is `unreachable-arm`,
        // and a class that does not implement it is no case (`type-mismatch`)
        Clean(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(match s {\n    Dot d => d.Area()\n    else => 2\n})");
        Clean(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nint | Shape Pick(int n) {\n    if n > 0 {\n        return n\n    }\n    return Dot()\n}\n\nx = Pick(1) else {\n    Dot => 0\n    else => 1\n}\nprint(x)");
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 11)], Errors(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(match s {\n    Dot d => d.Area()\n})"));
        Assert.Equal([(ErrorIds.UnreachableArm, 13)], Errors(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nShape s = Dot()\nprint(match s {\n    Shape t => 1\n    Dot d => 2\n})"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\nclass Other\n\nShape s = Dot()\nprint(match s {\n    Other o => 1\n    else => 2\n})"));
        Assert.EndsWith("`Other` is no case of `Shape`, derives from none and implements none, and no case derives from it (C4, K6, T1)", ErrorText(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\nclass Other\n\nShape s = Dot()\nprint(match s {\n    Other o => 1\n    else => 2\n})"), StringComparison.Ordinal);
        Clean(shape + "class Dot : Shape {\n    pub int Area() => 1\n    pub string Text() => \"dot\"\n}\n\nint | Shape Pick(int n) {\n    if n > 0 {\n        return n\n    }\n    return Dot()\n}\n\nprint(match Pick(1) {\n    int n => n\n    Shape s => s.Area()\n})\nx = Pick(0) else {\n    Shape s => s.Area()\n}\nprint(x)");
    }

    [Fact]
    public void An_arm_of_an_interface_or_a_base_class_covers_the_cases_that_implement_it_or_derive_from_it()
    {
        // C4 with K6: an arm of an interface over a union takes exactly the cases whose classes implement it, naming it or through a base,
        // as the program compiled whole decides, and counts for completeness (the owner, 2026-11-09, #408, comment 6737367326, "Accept, as
        // C#"); an arm of such a case after it, an arm of the interface whose every such case an earlier arm covers and an `else` after
        // arms that cover every case are `unreachable-arm`, and an arm that still takes a case is not, as C# reads a pattern earlier ones
        // subsume (comment 6737634153, "C#'s rule, as built"); an interface that no case implements is no case (`type-mismatch`)
        const string two = "interface Shape {\n    int Area()\n}\nclass Dot : Shape {\n    pub int Area() => 1\n}\nclass Box : Shape {\n    pub int Area() => 2\n}\nclass Other\n\n";
        Clean(two + "int Size(Dot | Box | int v) => match v {\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(3))");
        Clean(two + "int Size(Dot | Box | int v) => match v {\n    Dot d => 0\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(3))");
        Clean(two + "int Size(Dot d) => match d {\n    Shape s => s.Area()\n}\n\nprint(Size(Dot()))");
        Clean(two + "class Leaf : Dot\n\nint Size(Leaf | int v) => match v {\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(3))");
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 12)], Errors(two + "int Size(Dot | Other v) => match v {\n    Shape s => s.Area()\n}\n\nprint(Size(Dot()))"));
        Clean(two + "int Size(Dot | Other v) => match v {\n    Shape s => s.Area()\n    Other o => 0\n}\n\nprint(Size(Dot()))");
        Assert.Equal([(ErrorIds.UnreachableArm, 14)], Errors(two + "int Size(Dot | Box v) => match v {\n    Shape s => s.Area()\n    Box b => 3\n}\n\nprint(Size(Dot()))"));
        Assert.Equal([(ErrorIds.UnreachableArm, 15)], Errors(two + "int Size(Dot | Box | int v) => match v {\n    Dot d => 1\n    Box b => 2\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(3))"));
        Assert.EndsWith("the arms above cover every case of `Dot | Box | int` that implements `Shape` (C4, K6)", ErrorText(two + "int Size(Dot | Box | int v) => match v {\n    Dot d => 1\n    Box b => 2\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(3))"), StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.UnreachableArm, 14)], Errors(two + "int Size(Dot | Box v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(Dot()))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(two + "int Size(Other | int v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(1))"));
        Assert.EndsWith("`Shape` is no case of `Other | int`, and no case implements it (C4, K6, T1)", ErrorText(two + "int Size(Other | int v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(1))"), StringComparison.Ordinal);

        // the same for an arm of a class that cases derive from, directly or through a class between (comment 6737634153, "Same as
        // interface")
        const string kin = "class Animal(string Name)\nclass Dog(int Legs) : Animal\nclass Cat(int Lives) : Animal\nclass Other\n\n";
        Clean(kin + "string Say(Dog | Cat v) => match v {\n    Animal a => a.Name\n}\n\nprint(Say(Cat(\"tom\", 9)))");
        Clean(kin + "string Say(Dog | Cat v) => match v {\n    Dog d => \"dog\"\n    Animal a => a.Name\n}\n\nprint(Say(Cat(\"tom\", 9)))");
        Clean(kin + "class Puppy(bool Small) : Dog\n\nstring Say(Puppy | int v) => match v {\n    Animal a => a.Name\n    int n => \"{n}\"\n}\n\nprint(Say(1))");
        Clean(kin + "string Say(Dog d) => match d {\n    Animal a => a.Name\n}\n\nprint(Say(Dog(\"rex\", 4)))");
        Assert.Equal([(ErrorIds.UnreachableArm, 8)], Errors(kin + "string Say(Dog | Cat v) => match v {\n    Animal a => a.Name\n    Cat c => \"cat\"\n}\n\nprint(Say(Cat(\"tom\", 9)))"));
        Assert.Equal([(ErrorIds.UnreachableArm, 9)], Errors(kin + "string Say(Dog | Cat v) => match v {\n    Dog d => \"dog\"\n    Cat c => \"cat\"\n    Animal a => a.Name\n}\n\nprint(Say(Cat(\"tom\", 9)))"));
        Assert.EndsWith("the arms above cover every case of `Dog | Cat` that derives from `Animal` (C4, K6)", ErrorText(kin + "string Say(Dog | Cat v) => match v {\n    Dog d => \"dog\"\n    Cat c => \"cat\"\n    Animal a => a.Name\n}\n\nprint(Say(Cat(\"tom\", 9)))"), StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 6)], Errors(kin + "string Say(Dog | Other v) => match v {\n    Animal a => a.Name\n}\n\nprint(Say(Other()))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(kin + "string Say(Other | int v) => match v {\n    Animal a => a.Name\n    else => \"x\"\n}\n\nprint(Say(1))"));
        Assert.EndsWith("`Animal` is no case of `Other | int` and derived from none, and no case derives from it (C4, K6, T1)", ErrorText(kin + "string Say(Other | int v) => match v {\n    Animal a => a.Name\n    else => \"x\"\n}\n\nprint(Say(1))"), StringComparison.Ordinal);

        // the owner's three answers of 2026-11-09 (#408, comment 6748445211): an arm of a postfix `else` (O5) is read as an arm of `match`,
        // "Cover, as match does"; an arm of a `data` type covers the cases whose `data` types derive from it (D6), "Cover, as a base class";
        // and an arm of an interface over a case that is another interface tests the instance's class at run time where a class of the
        // program implements both, covering no case (O8), "Test at run time, as C#"
        const string call = "int | Dot | Box Find(int id) {\n    if id == 1 {\n        return Dot()\n    }\n    return 5\n}\n\nint Run() {\n    v = Find(1) else {\n";
        Clean(two + call + "        Shape s => s.Area()\n    }\n    return v\n}\n\nprint(Run())");
        Assert.Equal([(ErrorIds.UnreachableArm, 22)], Errors(two + call + "        Shape s => s.Area()\n        Dot d => 0\n    }\n    return v\n}\n\nprint(Run())"));
        Assert.Equal([(ErrorIds.UnreachableArm, 23)], Errors(two + call + "        Dot d => 0\n        Box b => 1\n        Shape s => s.Area()\n    }\n    return v\n}\n\nprint(Run())"));
        Assert.EndsWith("the arms above handle every case of the call that implements `Shape` (O5, C4, K6)", ErrorText(two + call + "        Dot d => 0\n        Box b => 1\n        Shape s => s.Area()\n    }\n    return v\n}\n\nprint(Run())"), StringComparison.Ordinal);
        const string partly = "int | Dot | Other Find(int id) {\n    if id == 1 {\n        return Dot()\n    }\n    return 5\n}\n\n";
        Clean(two + partly + "int | Other Run() {\n    v = Find(1) else {\n        Shape s => s.Area()\n    }\n    return v\n}\n\nx = Run() else {\n    Other o => 0\n}\nprint(x)");
        Assert.Equal([(ErrorIds.UnlistedCase, 20)], Errors(two + partly + "int Run() {\n    v = Find(1) else {\n        Shape s => s.Area()\n    }\n    return v\n}\n\nprint(Run())"));
        const string kinCall = "int | Dog | Cat Find(int id) {\n    if id == 1 {\n        return Dog(\"rex\", 4)\n    }\n    return 5\n}\n\nint Run() {\n    v = Find(1) else {\n";
        Clean(kin + kinCall + "        Animal a => 0\n    }\n    return v\n}\n\nprint(Run())");
        Assert.Equal([(ErrorIds.UnreachableArm, 16)], Errors(kin + kinCall + "        Animal a => 0\n        Cat c => c.Lives\n    }\n    return v\n}\n\nprint(Run())"));
        const string facts = "data Beast(string Name)\ndata Hound(int Legs) : Beast\ndata Lynx(int Lives) : Beast\n\n";
        Clean(facts + "string Say(Hound | Lynx v) => match v {\n    Beast b => b.Name\n}\n\nprint(Say(Lynx(\"tom\", 9)))");
        Clean(facts + "string Say(Hound | Lynx | int v) => match v {\n    Hound h => \"hound\"\n    Beast b => b.Name\n    int n => \"{n}\"\n}\n\nprint(Say(1))");
        Assert.Equal([(ErrorIds.UnreachableArm, 8)], Errors(facts + "string Say(Hound | Lynx v) => match v {\n    Hound h => \"hound\"\n    Lynx l => \"lynx\"\n    Beast b => b.Name\n}\n\nprint(Say(Lynx(\"tom\", 9)))"));
        Assert.EndsWith("`Beast` is no case of `int` and derived from none, and no case derives from it (C4, D6, T1)", ErrorText(facts + "string Say(int v) => match v {\n    Beast b => b.Name\n    else => \"x\"\n}\n\nprint(Say(1))"), StringComparison.Ordinal);
        const string faces = "interface Shape {\n    int Area()\n}\ninterface Named {\n    string Name()\n}\nclass Dot : Shape, Named {\n    pub int Area() => 1\n    pub string Name() => \"dot\"\n}\n\n";
        Clean(faces + "int Size(Named | int v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(Dot()))");
        Clean(faces + "int Size(Named v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(Dot()))");
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 12)], Errors(faces + "int Size(Named | int v) => match v {\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(1))"));
        Assert.Equal([(ErrorIds.UnreachableArm, 14)], Errors(faces + "int Size(Named | int v) => match v {\n    Named n => 0\n    Shape s => s.Area()\n    int n => n\n}\n\nprint(Size(1))"));
        // C4 with the rule of 2026-10-09: an arm whose type an earlier arm's type subsumes never runs, also where it tests an interface
        // case at run time; another interface after it still runs, and so does the same pair after a postfix `else` (O5)
        Assert.Equal([(ErrorIds.UnreachableArm, 14)], Errors(faces + "int Size(Named | int v) => match v {\n    Shape s => s.Area()\n    Shape t => t.Area()\n    else => 0\n}\n\nprint(Size(1))"));
        Assert.Equal([(ErrorIds.UnreachableArm, 14)], Errors(faces + "int Size(Dot | Named v) => match v {\n    Shape s => s.Area()\n    Shape t => t.Area()\n    else => 0\n}\n\nprint(Size(Dot()))"));
        Clean(faces + "int Size(Named | int v) => match v {\n    Shape s => s.Area()\n    Named n => n.Name().Bytes.Count\n    int i => i\n}\n\nprint(Size(1))");
        const string faceCall = "int | Named Find(int id) {\n    if id == 1 {\n        return Dot()\n    }\n    return 5\n}\n\nint Run() {\n    v = Find(1) else {\n        Shape s => s.Area()\n";
        Clean(faces + faceCall + "        Named n => n.Name().Bytes.Count\n    }\n    return v\n}\n\nprint(Run())");
        Assert.Equal([(ErrorIds.UnreachableArm, 22)], Errors(faces + faceCall + "        Shape t => t.Area()\n        Named n => n.Name().Bytes.Count\n    }\n    return v\n}\n\nprint(Run())"));
        const string apart = "interface Shape {\n    int Area()\n}\ninterface Named {\n    string Name()\n}\nclass Dot : Shape {\n    pub int Area() => 1\n}\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(apart + "int Size(Named | int v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(1))"));
        Assert.EndsWith("`Shape` is no case of `Named | int`, no case implements it, and no class implements both it and an interface that is a case (C4, K6, T1)", ErrorText(apart + "int Size(Named | int v) => match v {\n    Shape s => s.Area()\n    else => 0\n}\n\nprint(Size(1))"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_mut_marker_on_a_method_of_a_class_is_syntax()
    {
        // K9 gives the marker to the methods of values (M5); a method of a class changes its instance without one (E4)
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class C(mut int N) {\n    pub mut void Add() {\n        N = N + 1\n    }\n}\n\nC(0).Add()"));
        Clean("class C(mut int N) {\n    pub void Add() {\n        N = N + 1\n    }\n}\n\nC(0).Add()");
    }

    [Fact]
    public void A_path_through_a_mut_field_of_an_instance_stays_narrowed_up_to_the_next_call_or_assignment()
    {
        // N9: a test narrows it, and a call, `print` and an interpolation of an instance among them (A5), or an assignment ends that; an
        // assignment of a value without `null` narrows it again; a field without `mut` stays narrowed, and a lambda knows nothing of such a path
        Clean("class A(mut string? E)\n\na = A(\"x\")\nif a.E != null {\n    print(a.E.Bytes.Count)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors("class A(mut string? E)\n\nvoid Note() {\n}\n\na = A(\"x\")\nif a.E != null {\n    Note()\n    print(a.E.Bytes.Count)\n}"));
        Clean("class A(string? E)\n\nvoid Note() {\n}\n\na = A(\"x\")\nif a.E != null {\n    Note()\n    print(a.E.Bytes.Count)\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 6)], Errors("class A(mut string? E)\n\na = A(\"x\")\nif a.E != null {\n    print(1)\n    print(a.E.Bytes.Count)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors("class A(mut string? E) {\n    pub string Text() => \"a\"\n}\n\na = A(\"x\")\nif a.E != null {\n    s = \"{a}\"\n    print(a.E.Bytes.Count + s.Bytes.Count)\n}"));
        Clean("class A(mut string? E)\n\na = A(\"x\")\nif a.E != null {\n    n = a.E.Bytes.Count\n    s = \"{n}\"\n    print(a.E.Bytes.Count + s.Bytes.Count)\n}");
        Clean("class A(mut string? E)\n\nmut a = A(null)\na.E = \"x\"\nprint(a.E.Bytes.Count)");
        Assert.Equal([(ErrorIds.NullableUnchecked, 5)], Errors("class A(mut string? E)\n\na = A(\"x\")\nif a.E != null {\n    f = () => a.E.Bytes.Count\n    print(f())\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 6)], Errors("class A(mut string? E) {\n    pub int Size() {\n        if E != null {\n            n = E.Bytes.Count\n            Touch()\n            return n + E.Bytes.Count\n        }\n\n        return 0\n    }\n\n    void Touch() {\n    }\n}\n\nprint(A(null).Size())"));
        // N9 with M4: an assignment runs after its value, and a write into a list or a map after its value and then its index or key,
        // so a read there is still narrowed: of a field by its name, of a field through the instance, of a variable, of a data value's
        // path, of an item and of an entry through an instance; a call in the value runs before the index and ends the narrowing
        const string node = "class Node(int V, Node? Rest)\n";
        Clean(node + "class Holder(mut Node? Head) {\n    pub void Pop() {\n        if Head != null {\n            Head = Head.Rest\n        }\n    }\n}\n\nHolder(Node(1, null)).Pop()");
        Clean(node + "class Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nif h.Head != null {\n    h.Head = h.Head.Rest\n}\nprint(h.Head == null)");
        Clean(node + "class Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nmut x = 0\nif h.Head != null {\n    x = h.Head.V\n}\nprint(x)");
        Clean(node + "data P(int X)\nclass Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nmut p = P(0)\nif h.Head != null {\n    p.X = h.Head.V\n}\nprint(p)");
        Clean(node + "class Holder(mut Node? Head, mut List<int> Xs)\n\nh = Holder(Node(0, null), [1])\nif h.Head != null {\n    h.Xs[h.Head.V] = h.Head.V\n}\nprint(h.Xs)");
        Clean(node + "class Holder(mut Node? Head, mut Map<int, int> M)\n\nh = Holder(Node(0, null), Map<int, int>())\nif h.Head != null {\n    h.M[h.Head.V] = h.Head.V\n}\nprint(h.M)");
        Assert.Equal([(ErrorIds.NullableUnchecked, 13), (ErrorIds.NullableUnchecked, 16)], Errors(node + "class Holder(mut Node? Head) {\n    pub int Reset() {\n        Head = null\n        return 0\n    }\n}\n\nh = Holder(Node(0, null))\nmut xs = [1, 2]\nmut m = Map<int, int>()\nif h.Head != null {\n    xs[h.Head.V] = h.Reset()\n}\nif h.Head != null {\n    m[h.Head.V] = h.Reset()\n}\nprint(xs)"));
        // and each of those assignments does end the narrowing, after its value: of a field by its name, of a field through the
        // instance, of a variable, of a data value's path, of an item and of an entry through an instance
        Assert.Equal([(ErrorIds.NullableUnchecked, 6)], Errors(node + "class Holder(mut Node? Head, mut int N) {\n    pub int Get() {\n        if Head != null {\n            N = 1\n            return Head.V\n        }\n\n        return 0\n    }\n}\n\nprint(Holder(null, 0).Get())"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(node + "class Holder(mut Node? Head, mut int N)\n\nh = Holder(null, 0)\nif h.Head != null {\n    h.N = 1\n    print(h.Head.V)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(node + "class Holder(mut Node? Head)\n\nh = Holder(null)\nmut x = 0\nif h.Head != null {\n    x = 1\n    print(h.Head.V)\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(node + "data P(int X)\nclass Holder(mut Node? Head)\n\nh = Holder(null)\nmut p = P(0)\nif h.Head != null {\n    p.X = 1\n    print(h.Head.V)\n}\nprint(p)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(node + "class Holder(mut Node? Head, mut List<int> Xs)\n\nh = Holder(null, [1])\nif h.Head != null {\n    h.Xs[0] = 2\n    print(h.Head.V)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(node + "class Holder(mut Node? Head, mut Map<int, int> M)\n\nh = Holder(null, Map<int, int>())\nif h.Head != null {\n    h.M[0] = 2\n    print(h.Head.V)\n}"));
        // but a write into a list or a map that a variable holds, itself or through `data` fields, keeps the narrowing of a path with no
        // `weak` reference in it: it runs no code of the program, and the count it lets go of, an instance's among them, frees nothing a
        // path of strong references holds; a path with a `weak` reference in it is narrowed no more after it, since that count can be
        // the target's last (the owner, 2026-11-02, #156)
        Clean(node + "class Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nmut xs = [1]\nif h.Head != null {\n    xs[0] = 2\n    print(h.Head.V)\n}\nprint(xs)");
        Clean(node + "class Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nmut m = Map<int, int>()\nif h.Head != null {\n    m[0] = 2\n    print(h.Head.V)\n}\nprint(m)");
        Clean(node + "data P(List<int> Xs)\nclass Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nmut p = P([1])\nif h.Head != null {\n    p.Xs[0] = 2\n    print(h.Head.V)\n}\nprint(p)");
        Clean(node + "class Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nn = Node(6, null)\nmut ns = [Node(5, null)]\nif h.Head != null {\n    ns[0] = n\n    print(h.Head.V)\n}\nprint(ns.Count)");
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\no = Owner(\"Ann\")\np = Pet(o)\nmut xs = [1]\nif p.Keeper != null {\n    xs[0] = 2\n    print(p.Keeper.Name)\n}\nprint(o.Name)"));
        Clean("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\no = Owner(\"Ann\")\np = Pet(o)\nmut xs = [1]\nif p.Keeper != null {\n    print(p.Keeper.Name)\n}\nxs[0] = 2\nprint(o.Name)");
        // except where the map's key type compares by a clause: the read or the write runs that `==` and the key's hash, a call (the
        // owner, 2026-11-02, #110, comment 6586836827)
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(node + "class K(int Id) equal by Id\nclass Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nk = K(1)\nmut m = Map<K, int>()\nif h.Head != null {\n    m[k] = 2\n    print(h.Head.V)\n}\nprint(m.Count)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors(node + "class K(int Id) equal by Id\nclass Holder(mut Node? Head)\n\nh = Holder(Node(1, null))\nk = K(1)\nm = Map<K, int>()\nif h.Head != null {\n    v = m[k]\n    print(h.Head.V)\n    print(v ?? 0)\n}"));
        // and the assignment of a field without `mut`, which is refused, narrows nothing, by the field's name or through the instance
        // *(assumed)*
        Assert.Equal([(ErrorIds.AssignImmutable, 5), (ErrorIds.NullableUnchecked, 6)], Errors(node + "class Holder(Node? Head)\n\nh = Holder(null)\nh.Head = Node(1, null)\nprint(h.Head.V)"));
        Assert.Equal([(ErrorIds.AssignImmutable, 4), (ErrorIds.NullableUnchecked, 5)], Errors(node + "class Holder(Node? Head) {\n    pub int Get() {\n        Head = Node(1, null)\n        return Head.V\n    }\n}\n\nprint(Holder(null).Get())"));
    }

    [Fact]
    public void A_class_that_reaches_itself_through_strong_fields_with_a_mut_field_on_the_path_is_a_reference_cycle()
    {
        // R2, R4: judged by the types of the fields, once for each ring, at the class of the ring declared first; through a list, a map's
        // value and a data value; a ring without a `mut` field is no cycle
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Node(mut List<Node> Children)\n\nprint(Node(List<Node>()).Children.Count)"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class A(string N, mut List<B> Bs)\nclass B(A Owner)\n\nprint(A(\"a\", List<B>()).N)"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class A(mut B? Next)\nclass B(mut C? Next)\nclass C(A? Back)\n\nprint(A(null).Next == null)"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 2)], Errors("data Box(A Item)\nclass A(mut Map<string, Box> Boxes)\n\nprint(A(Map<string, Box>()).Boxes.Count)"));
        // a data type met again is read through the type arguments its fields reach: `W<int>` holds a `W<A>`, which holds an `A`
        Assert.Equal([(ErrorIds.ReferenceCycle, 2)], Errors("data W<T>(W<A>? Inner, T V)\nclass A(mut W<int>? N)\n\nprint(A(null).N == null)"));
        Clean("class Link(int V, Link? Next)\n\nprint(Link(1, Link(2, null)).Next?.V ?? 0)");
        Clean("class A(B? Next)\nclass B(mut int N, C? Next)\nclass C(int V)\n\nprint(A(null).Next == null)");
    }

    [Fact]
    public void A_field_of_a_function_type_reaches_every_class_an_instance_of_which_a_lambda_it_counts_captures()
    {
        // R9: a field whose type can hold a function value, `mut` or not, reaches every class an instance of which a lambda of the
        // program captures, of a lambda whose type it can hold (below), so the ring is judged after every body; the text names R9 beside
        // R2 (assumed)
        const string button = "class Button(string Name, mut () => void OnClick)\n\n";
        var (ring, _) = Check(button + "b = Button(\"ok\", () => print(\"clicked\"))\nb.OnClick = () => print(b.Name)\nb.OnClick()");
        Assert.Equal(["1: `Button` can reach itself through strong fields, `Button.OnClick` (mut), one of them `mut`, and nothing would free such a ring (R2, R9)"], ring.Sorted.Select(d => $"{d.Line}: {d.Message}"));
        // the positive control: no lambda captures an instance, so the field reaches no class; reassigned, called, and in a class body
        Clean(button + "b = Button(\"ok\", () => print(\"clicked\"))\nb.OnClick = () => print(\"again\")\nb.OnClick()");
        Clean("class Timer {\n    pub () => int Tick = () => 1\n}\n\nprint(Timer().Tick())");
        // the ring through a field without `mut`, `Holder.B` the `mut` field on it, at the class declared first; and a ring without a
        // function field keeps R2 alone
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Holder(mut Button? B)\nclass Button(string Name, () => void OnClick)\n\nh = Holder(null)\nb = Button(\"ok\", () => print(h.B?.Name ?? \"\"))\nh.B = b\nb.OnClick()"));
        Assert.EndsWith("(R2)", Assert.Single(Check("class Node(mut Node? Next)\n\nprint(1)").Diagnostics.Items).Message);
        // a lambda in a method captures `this` (K7, F15)
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Button(string Name, mut () => void OnClick) {\n    pub void Wire() {\n        OnClick = () => print(Name)\n    }\n}\n\nButton(\"ok\", () => print(1)).Wire()"));
        // a list, a map and a nullable type that hold function values count as a field of a function type (assumed)
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Bus(mut List<() => void> Handlers)\n\nbus = Bus(List<() => void>())\nf = () => print(bus.Handlers.Count)\nf()"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Bus(mut Map<string, () => void> Handlers)\n\nbus = Bus(Map<string, () => void>())\nf = () => print(bus.Handlers.Count)\nf()"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors("class Slot(mut (() => void)? Run)\n\ns = Slot(null)\nf = () => print(s.Run == null)\nf()"));
        // a lambda that captures a list of instances, or a value of a type parameter that a call gives an instance, captures the class
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + "bs = [Button(\"ok\", () => print(1))]\nf = () => print(bs.Count)\nf()"));
        const string hold = "T Hold<T>(T x) {\n    f = () => x\n    return f()\n}\n\n";
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + hold + "print(Hold(Button(\"ok\", () => print(1))).Name)"));
        Clean(button + hold + "print(Hold(1))");
        // R9a (the owner, 2026-11-02, #110): a `weak` reference a lambda captures reaches no class, as a `weak` field reaches none (R3);
        // a lambda that captures one beside a strong reference still reaches the strong one's class
        Clean(button + "b = Button(\"ok\", () => print(\"x\"))\nweak Button? w = b\nb.OnClick = () => print(w?.Name ?? \"gone\")\nb.OnClick()");
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + "b = Button(\"ok\", () => print(\"x\"))\nweak Button? w = b\nc = Button(\"c\", () => print(\"y\"))\nb.OnClick = () => print(\"{w?.Name ?? \"gone\"} {c.Name}\")\nb.OnClick()"));
        // R9b (the same answer): the type argument a call writes, a generic caller's type parameter, which reaches those of its own
        // calls, a type parameter inside a data value, and a call of the function itself, whose type parameter is read once
        const string made = "b = Button(\"ok\", () => print(\"x\"))\nb.OnClick()\n";
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + hold + made + "print(Hold<Button>(b).Name)"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + hold + "U Wrap<U>(U y) => Hold(y)\n\n" + made + "print(Wrap(b).Name)"));
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + "data Box<T>(T V)\n\nT Open<T>(Box<T> bx) {\n    f = () => bx.V\n    return f()\n}\n\n" + made + "print(Open(Box(b)).Name)"));
        const string deep = "int Deep<T>(T x, int n) {\n    f = () => x\n    if n > 0 {\n        return Deep(f(), n - 1)\n    }\n\n    return 0\n}\n\n";
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + deep + made + "print(Deep(b, 2))"));
        Clean(button + deep + made + "print(Deep(1, 2))");
        // the field counts the lambdas whose type it can hold (the owner, 2026-11-04, #110, comment 6643368937), through a nullable type
        // too: a `(int) => void` lambda reaches a nullable `(int) => void` field, a `() => void` one does not; the count below, which
        // takes a lambda of any type, is R9's assumed reading
        const string keyed = "class Pad(string Name, mut ((int) => void)? OnKey)\n\np = Pad(\"k\", null)\n";
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(keyed + "p.OnKey = (int k) => print(\"{p.Name}{k}\")\nprint(p.OnKey == null)"));
        Clean(keyed + "g = () => print(p.Name)\ng()");
        // a lambda that captures a value of a nullable type parameter can be or hold a lambda of any type, so every lambda counts (R9,
        // assumed); a nullable `int` names none
        const string wire = "void Wire<T>(Button t, T? x) {\n    t.OnClick = () => print(x == null)\n}\n\n" + made + "k = (int n) => print(\"{b.Name}{n}\")\nk(1)\n";
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], Errors(button + wire + "Wire<int>(b, null)"));
        Clean(button + wire.Replace("<T>", "", StringComparison.Ordinal).Replace("T? x", "int? x", StringComparison.Ordinal) + "Wire(b, null)");
    }

    [Fact]
    public void A_class_of_std_with_a_field_of_a_function_type_reaches_the_classes_the_file_s_lambdas_capture()
    {
        // R9 with W1: a class of std/ with a field of a function type is read by the file's walk too, since the file's lambdas reach
        // it; a ring of std/'s classes alone, which a lambda of the file closes, at that lambda's line (assumed), and one through a
        // class of the file at that class
        var runtime = ListTests.Edited(("std/std.kz", "pub class HttpHeaders {", "pub class HttpHeaders {\n    pub mut () => int OnChange = () => 0\n"));
        var (alone, _) = CheckSeeingStd("h = HttpHeaders()\nf = () => h.OnChange()\nprint(f())\n", runtime);
        Assert.Equal(["2: `HttpHeaders` can reach itself through strong fields, `HttpHeaders.OnChange` (mut), one of them `mut`, and nothing would free such a ring (R2, R9)"], alone.Sorted.Select(d => $"{d.Line}: {d.Message}"));
        // the line is that of the first lambda the field counts: an `(int) => int` lambda before it captures the class and closes nothing
        var (later, _) = CheckSeeingStd("h = HttpHeaders()\ng = (int k) => h.OnChange() + k\nf = () => h.OnChange()\nprint(f() + g(1))\n", runtime);
        Assert.Equal([(ErrorIds.ReferenceCycle, 3)], later.Items.Select(d => (d.Id, d.Line)));
        // a lambda of std/ that the field counts only through a function value a lambda of the file captures, at the line of that
        // lambda of the file, which captures no class of the ring itself; std/'s checker does not count it, so the file reports it
        var watched = ListTests.Edited(("std/std.kz", "pub class HttpHeaders {", "pub class HttpHeaders {\n    pub mut () => int OnChange = () => 0\n\n    pub (int) => int Watch() => (int k) => OnChange() + k\n"));
        var (via, _) = CheckSeeingStd("h = HttpHeaders()\nw = h.Watch()\nf = () => w(1)\nprint(f())\n", watched);
        Assert.Equal([(ErrorIds.ReferenceCycle, 3)], via.Items.Select(d => (d.Id, d.Line)));
        Assert.Empty(CheckSeeingStd("h = HttpHeaders()\nw = h.Watch()\nprint(w(1))\n", watched).Diagnostics.Items);
        // the least line of the file a lambda of std/ comes through, found in a later pass: `y` at line 4 is counted first and gives the
        // `(string) => int` lambda of std/ its line, `x` at line 3 only in the pass after, through `y`'s `(int) => int`, and its own
        // capture of that lambda lowers the line to 3
        var named = ListTests.Edited(("std/std.kz", "pub class HttpHeaders {", "pub class HttpHeaders {\n    pub mut () => int OnChange = () => 0\n\n    pub (string) => int Named() => (string k) => OnChange() + k.Bytes.Count\n"));
        var (lower, _) = CheckSeeingStd("h = HttpHeaders()\ns = h.Named()\nx = (int n) => s(\"a\") + n\ny = () => x(1) + s(\"b\")\nprint(y())\n", named);
        Assert.Equal([(ErrorIds.ReferenceCycle, 3)], lower.Items.Select(d => (d.Id, d.Line)));
        // a lambda of a generic function of the file that the field counts and that captures a value of its type parameter makes the
        // field count every lambda (R9, the owner, 2026-11-04, #110, comment 6643368937, a captured value's type read as on the way, R9,
        // assumed), so a lambda of std/ that captures the class closes the ring, reported at that lambda; without the type parameter
        // nothing in the file closes it
        var (open, _) = CheckSeeingStd("T Keep<T>(T x) {\n    f = () => x\n    return f()\n}\n\nprint(Keep(1))\n", named);
        Assert.Equal([(ErrorIds.ReferenceCycle, 2)], open.Items.Select(d => (d.Id, d.Line)));
        Assert.Empty(CheckSeeingStd("int Keep(int x) {\n    f = () => x\n    return f()\n}\n\nprint(Keep(1))\n", named).Diagnostics.Items);
        var (through, _) = CheckSeeingStd("class App(mut HttpHeaders? H)\n\nint Zero(App app) => 0\n\na = App(null)\nh = HttpHeaders()\nh.OnChange = () => Zero(a)\na.H = h\n", runtime);
        Assert.Equal([(ErrorIds.ReferenceCycle, 1)], through.Items.Select(d => (d.Id, d.Line)));
        // the positive control: no lambda of the file captures an instance
        Assert.Empty(CheckSeeingStd("h = HttpHeaders()\nh.OnChange = () => 1\nprint(h.OnChange())\n", runtime).Diagnostics.Items);
    }

    [Fact]
    public void A_lambda_whose_own_type_names_no_type_parameter_counts_by_the_value_of_one_it_captures()
    {
        // R9 (the owner, 2026-11-04, #110, comment 6643368937, a captured value's type read as on the way, assumed): that reading alone,
        // with no reading of the lambda's own type to stand on;
        // `() => One(x)` is of type `() => int` and captures `x` of type `T`, so the field counts every lambda, and the lambda of std/
        // that captures the class closes the ring, reported at the lambda of the file; without the type parameter nothing closes it
        var named = ListTests.Edited(("std/std.kz", "pub class HttpHeaders {", "pub class HttpHeaders {\n    pub mut () => int OnChange = () => 0\n\n    pub (string) => int Named() => (string k) => OnChange() + k.Bytes.Count\n"));
        var (captured, _) = CheckSeeingStd("int One<U>(U u) => 1\n\nint Keep<T>(T x) {\n    f = () => One(x)\n    return f()\n}\n\nprint(Keep(1))\n", named);
        Assert.Equal([(ErrorIds.ReferenceCycle, 4)], captured.Items.Select(d => (d.Id, d.Line)));
        Assert.Empty(CheckSeeingStd("int One<U>(U u) => 1\n\nint Keep(int x) {\n    f = () => One(x)\n    return f()\n}\n\nprint(Keep(1))\n", named).Diagnostics.Items);
    }

    [Fact]
    public void An_instance_is_a_counted_reference_that_no_pointer_and_no_state_outside_a_function_holds()
    {
        // R10, R13 with K2: an instance holds counted references as a list does
        Assert.Equal([(ErrorIds.CountedPointee, 3)], Errors("class C(int N)\n\nC* p = null\nprint(p == null)"));
        Assert.Equal([(ErrorIds.StaticState, 3)], Errors("class C(int N)\n\nstatic mut C? shared = null\nprint(1)", grants: "raw"));
    }

    [Fact]
    public void A_method_is_checked_as_a_function_and_a_field_as_a_variable_of_its_class()
    {
        // F4: `void` is no type of a field; K7: a method has a body; T19: a class takes no type arguments (E4)
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("class C(void N)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class C(int N) {\n    pub int Get()\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 3)], Errors("class C(int N)\n\nprint(C<int>(1).N)"));
        // O10: a `void` method's call assigned to a field, by its name and through the instance
        Assert.Equal([(ErrorIds.Syntax, 6)], Errors("class C(mut int N) {\n    pub void Go() {\n    }\n\n    pub void Set() {\n        N = Go()\n    }\n}\n\nC(1).Set()"));
        Assert.Equal([(ErrorIds.Syntax, 7)], Errors("class C(mut int N) {\n    pub void Go() {\n    }\n}\n\nc = C(1)\nc.N = c.Go()"));
        // F12: two methods with the same parameter types; F3: the end of a method reached without a `return`
        Assert.Equal([(ErrorIds.DuplicateFunction, 3)], Errors("class C(int N) {\n    pub int Get() => N\n    pub int Get() => 1\n}\n\nprint(C(1).N)"));
        // the message names F12, the rule that makes two methods of one name with the same parameters one too many, as a duplicate
        // function's message does (#156, item 12)
        Assert.EndsWith("(F12)", Check("class C(int N) {\n    pub int Get() => N\n    pub int Get() => 1\n}\n\nprint(C(1).N)").Diagnostics.Sorted.Single().Message, StringComparison.Ordinal);
        Assert.EndsWith("(F12)", Check("int F(int a) => a\nint F(int b) => b\nprint(F(1))").Diagnostics.Sorted.Single().Message, StringComparison.Ordinal);
        Clean("class C(int N) {\n    pub int Get() => N\n    pub int Get(int k) => N + k\n}\n\nprint(C(1).Get(2))");
        Assert.Equal([(ErrorIds.MissingReturn, 2)], Errors("class C(int N) {\n    pub int Get() {\n        if N > 0 {\n            return 1\n        }\n    }\n}\n\nprint(C(1).Get())"));
        // V9: a variable of a method named as a field; V10: a member and a method the class does not have
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("class C(int N) {\n    pub int Get() {\n        int N = 2\n        return N\n    }\n}\n\nprint(C(1).Get())"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("class C(int N)\n\nprint(C(1).M)"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("class C(int N)\n\nprint(C(1).M())"));
        // F11 with K2: a lambda changes a `mut` field of an instance it captured, by the field's name inside a method, through the
        // instance, through a `data` value that holds it (assumed) and through a method; the variable itself, a `data` value's field,
        // one that holds an instance among them, and a field without `mut` are not changed
        Clean("class C(mut int N) {\n    pub void Later() {\n        f = () => {\n            N = 1\n        }\n        f()\n    }\n}\n\nC(0).Later()");
        Clean("class C(mut int N)\n\nc = C(0)\nf = () => { c.N = 1 }\nf()\nprint(c.N)");
        Clean("class C(mut int N)\ndata D(C Item, int X)\n\nd = D(C(0), 1)\nf = () => { d.Item.N = 1 }\nf()\nprint(d.Item.N)");
        Clean("class C(mut int N) {\n    pub void Add() {\n        N = N + 1\n    }\n}\n\nc = C(0)\nf = () => c.Add()\nf()\nprint(c.N)");
        Assert.Equal([(ErrorIds.CaptureAssign, 4)], Errors("class C(mut int N)\n\nmut c = C(0)\nf = () => { c = C(1) }\nf()\nprint(c.N)"));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors("class C(mut int N)\ndata D(C Item, int X)\n\nmut d = D(C(0), 1)\nf = () => { d.X = 2 }\nf()\nprint(d.X)"));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors("class C(mut int N)\ndata D(C Item, int X)\n\nmut d = D(C(0), 1)\nf = () => { d.Item = C(2) }\nf()\nprint(d.Item.N)"));
        Assert.Equal([(ErrorIds.AssignImmutable, 4)], Errors("class C(int N)\n\nc = C(0)\nf = () => { c.N = 1 }\nf()\nprint(c.N)"));
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("class C(int N) {\n    pub void Later() {\n        f = () => { N = 1 }\n        f()\n    }\n}\n\nC(0).Later()"));
        // K2 with M4, M5: an item or an entry written into a collection a field holds, as a `mut` method on the field is
        Clean("class Note(mut Map<string, int> Counts, mut List<int> Xs) {\n    pub void Mark() {\n        Counts[\"a\"] = 1\n        this.Xs[0] = 2\n    }\n}\n\nn = Note(Map<string, int>(), [1])\nn.Mark()\nn.Counts[\"b\"] = 2\nn.Xs[0] = 3\nprint(n.Counts)");
        Assert.Equal([(ErrorIds.MutRequired, 4)], Errors("class Note(Map<string, int> Counts)\n\nn = Note(Map<string, int>())\nn.Counts[\"a\"] = 1"));
        Assert.Equal([(ErrorIds.MutRequired, 4)], Errors("class Box(List<int> Xs)\n\nb = Box([1])\nb.Xs[0] = 2"));
        // F11 with K2: a lambda writes into a collection a `mut` field of an instance it captured holds, as a `mut` method on the field
        // does, and one held by a field without `mut` stays unchanged
        Clean("class Box(mut List<int> Xs)\n\nb = Box([1])\nf = () => { b.Xs[0] = 2 }\nf()");
        Clean("class Box(mut List<int> Xs) {\n    pub void Later() {\n        f = () => {\n            Xs[0] = 2\n            Xs.Add(3)\n        }\n        f()\n    }\n}\n\nBox([1]).Later()");
        Clean("class Box(mut List<int> Xs)\n\nb = Box([1])\nf = () => b.Xs.Add(2)\nf()");
        Assert.Equal([(ErrorIds.MutRequired, 4)], Errors("class Box(List<int> Xs)\n\nb = Box([1])\nf = () => { b.Xs[0] = 2 }\nf()"));
        Assert.Equal([(ErrorIds.MutRequired, 4)], Errors("class Box(List<int> Xs)\n\nb = Box([1])\nf = () => b.Xs.Add(2)\nf()"));
        Assert.Equal(["5: an assignment into a value held by a field of an instance (K2, M4)"], NotSupported("data Bag(List<int> Items)\nclass P(mut Bag B)\n\np = P(Bag([1]))\np.B.Items[0] = 2"));
    }

    [Fact]
    public void A_weak_reference_reads_as_a_strong_nullable_whose_narrowing_ends_where_a_count_can_be_let_go_of()
    {
        // R3 (the owner, 2026-11-01, "Anywhere a type stands"): a field, a list's item, a variable, a parameter and a result, which
        // take a `T`, a `T?` and `null`
        Clean("class Owner(string Name)\nclass Pet(mut weak Owner? Keeper)\n\nweak Owner? Keep(weak Owner? w) {\n    return w\n}\n\no = Owner(\"Ann\")\nweak Owner? k = Keep(o)\np = Pet(k)\np.Keeper = null\nprint(k?.Name ?? \"gone\")\nprint(p.Keeper?.Name ?? \"gone\")");
        Clean("class Owner(string Name)\nclass Club(mut List<weak Owner?> Members)\n\no = Owner(\"Ann\")\nc = Club(List<weak Owner?>())\nc.Members.Add(o)\nc.Members.Add(null)\nfor m in c.Members {\n    print(m?.Name ?? \"gone\")\n}");
        // R3 (the owner, 2026-11-01, "A strong T?, held"): a read is a `T?`, which a `T?` variable and a `T?` parameter take as it is
        Clean("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\nstring NameOf(Owner? o) => o?.Name ?? \"gone\"\n\nx = Owner(\"Ann\")\np = Pet(x)\nOwner? k = p.Keeper\nprint(NameOf(k))\nprint(NameOf(p.Keeper))");
        // the same read through `?[` (N5), whose item a member, a `T?` variable and a `T?` parameter take
        Clean("class Owner(string Name)\n\nstring NameOf(Owner? o) => o?.Name ?? \"gone\"\n\nList<weak Owner?>? Club(Owner owner) {\n    mut ys = List<weak Owner?>()\n    ys.Add(owner)\n    return ys\n}\n\nx = Owner(\"Ann\")\nxs = Club(x)\nprint(xs?[0]?.Name ?? \"gone\")\nOwner? k = xs?[0]\nprint(NameOf(k))\nprint(NameOf(xs?[0]))");
        Assert.Equal([(ErrorIds.NullableUnchecked, 5)], Errors("class Owner(string Name)\n\no = Owner(\"Ann\")\nweak Owner? w = o\nprint(w.Name)"));

        // N9: a call between the test and the use ends what the test showed of a path through `weak`, as of one through a `mut` field
        const string Head = "class Owner(string Name)\nclass Pet(mut weak Owner? Keeper)\n\nbool Keep(Pet pet, Owner owner) {\n    pet.Keeper = owner\n    return true\n}\n\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 13)], Errors(Head + "o = Owner(\"Ann\")\np = Pet(o)\nif p.Keeper != null {\n    print(Keep(p, o))\n    print(p.Keeper.Name)\n}"));
        Clean(Head + "o = Owner(\"Ann\")\np = Pet(o)\nif p.Keeper != null {\n    print(p.Keeper.Name)\n}");
        // the same through a `weak` field without `mut`, which nothing assigns and a call can still free the target of
        Assert.Equal([(ErrorIds.NullableUnchecked, 10)], Errors("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\nbool Touch() => true\n\no = Owner(\"Ann\")\np = Pet(o)\nif p.Keeper != null {\n    print(Touch())\n    print(p.Keeper.Name)\n}"));
        // N9 (the owner, 2026-11-02, #156): a write into a list or a map that a variable holds, with no call in it, ends it too, since
        // the item or the entry it lets go of can hold the target's last count, while a path with no `weak` reference in it keeps its
        // narrowing there; the read before the write is narrowed
        const string Kept = "class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\nn = Owner(\"b\")\nmut xs = [Owner(\"a\")]\np = Pet(xs[0])\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(Kept + "if p.Keeper != null {\n    xs[0] = n\n    print(p.Keeper.Name)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\no = Owner(\"a\")\nmut m = Map<int, int>()\np = Pet(o)\nif p.Keeper != null {\n    m[0] = 1\n    print(p.Keeper.Name)\n}\nprint(m.Count)"));
        Clean(Kept + "if p.Keeper != null {\n    print(p.Keeper.Name)\n    xs[0] = n\n}");
        Clean("class Owner(string Name)\nclass Holder(mut Owner? Head)\n\nn = Owner(\"b\")\nmut xs = [Owner(\"a\")]\nmut m = Map<int, int>()\nh = Holder(n)\nif h.Head != null {\n    xs[0] = n\n    m[0] = 1\n    print(h.Head.Name)\n}\nprint(m.Count)");

        // N9 (the owner, 2026-11-01, "Those ends stop narrowing"): a test after a call in the same condition narrows neither the block
        // nor what the `if` leaves after it, since the condition's temporaries are let go of at its end, the case of the question; the
        // same test in a condition of its own narrows its block
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(Head + "p = Pet(null)\nif Keep(p, Owner(\"Ann\")) && p.Keeper != null {\n    print(p.Keeper.Name)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 14)], Errors(Head + "void Show(Pet p) {\n    if Keep(p, Owner(\"Ann\")) && p.Keeper == null {\n        return\n    }\n\n    print(p.Keeper.Name)\n}\n\nShow(Pet(null))"));
        Clean(Head + "p = Pet(null)\nif Keep(p, Owner(\"Ann\")) {\n    if p.Keeper != null {\n        print(p.Keeper.Name)\n    }\n}");
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(Head + "p = Pet(null)\nwhile Keep(p, Owner(\"Ann\")) && p.Keeper != null {\n    print(p.Keeper.Name)\n    p.Keeper = null\n}"));

        // N9 (the same answer): the end of a block that declares a variable ends it too, since the block lets go of its variables
        // there; a block that declares none keeps it
        Assert.Equal([(ErrorIds.NullableUnchecked, 13)], Errors("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\nvoid Show(Pet p) {\n    if p.Keeper != null {\n        if p.Keeper.Name != \"\" {\n            n = p.Keeper.Name\n            if n == \"x\" {\n                return\n            }\n        }\n\n        print(p.Keeper.Name)\n    }\n}\n\no = Owner(\"Ann\")\nShow(Pet(o))"));
        Clean("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\n\nvoid Show(Pet p) {\n    if p.Keeper != null {\n        if p.Keeper.Name == \"x\" {\n            return\n        }\n\n        print(p.Keeper.Name)\n    }\n}\n\no = Owner(\"Ann\")\nShow(Pet(o))");
    }

    [Fact]
    public void Two_instances_compare_by_identity_by_content_or_by_the_fields_a_clause_names()
    {
        // K4: by identity where a field is `mut`, by content where none is, and so in a list, a data value, a nullable value and a key;
        // K5, K8, K15: by the fields an `equal by` names, a `mut` one among them (K12); a field without `==` in a class that compares by
        // content is `type-mismatch`, as in a data value (D3), and in one that compares by identity or by its clause it counts for nothing
        // *(assumed)*
        Clean("class C(mut int N)\n\na = C(1)\nprint(a == C(1))\nprint(a != a)");
        Clean("class C(int N)\ndata P(C Item)\n\nxs = [C(1)]\nC? n = null\nprint(xs == [C(1)])\nprint(P(C(1)) == P(C(2)))\nprint(n == C(1))");
        Clean("class Link(int V, Link? Next)\n\nprint(Link(1, Link(2, null)) == Link(1, null))");
        Clean("class C(int N)\nclass Box(mut int N)\ndata K(C Item)\n\nmut m = Map<C, int>()\nm[C(1)] = 1\nmut b = Map<Box, int>()\nb[Box(1)] = 2\nmut k = Map<K, int>()\nk[K(C(1))] = 3\nprint(m.Count + b.Count + k.Count)");
        Clean("class User(int Id, mut string Name, Map<string, int> Seen) equal by Id\n\nmut m = Map<User, int>()\nm[User(1, \"a\", Map<string, int>())] = 1\nprint(m.Count)");
        Clean("class Tag(mut string Name, mut Map<string, int> Seen) equal by Name\n\nprint(Tag(\"a\", Map<string, int>()) == Tag(\"a\", Map<string, int>()))");
        Clean("class Box(mut Map<string, int> Seen)\n\nb = Box(Map<string, int>())\nprint(b == b)");
        // K4: a field whose type reaches a `weak` reference, in a list, a map, a nullable or a `data` value, makes the class compare
        // by identity and hash by its address, as a `weak` field does (the owner, 2026-11-02, #110, comment 6580085338); a class
        // in between compares as its own class does, so a `weak` behind it does not count
        Clean("class Owner(string Name)\nclass Club(List<weak Owner?> Members)\n\no = Owner(\"Ann\")\na = Club([o])\nprint(a == Club([o]))\nmut m = Map<Club, int>()\nm[a] = 1\nprint(m.Count)");
        Clean("class Owner(string Name)\ndata Tag(string Label, weak Owner? Keeper)\nclass Shelf(Tag T, Map<string, int> Seen)\n\ns = Shelf(Tag(\"x\", null), Map<string, int>())\nprint(s == s)");
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("class Owner(string Name)\nclass Pet(weak Owner? Keeper)\nclass Home(Pet P, Map<string, int> Seen)\n\nh = Home(Pet(null), Map<string, int>())\nprint(h == h)")); // a `weak` behind a class does not count
        // the text ends with the rules that make the field count: K4 where the class compares by content, K5 where its clause names
        // the field, and neither for a data value, the control
        foreach (var (source, rules) in new[]
        {
            ("class C(Map<string, int> M)\n\nc = C(Map<string, int>())\nprint(c == c)", "(T18, K4, D3, M9)"),
            ("class C(string Name, Map<string, int> M) equal by M\n\nc = C(\"a\", Map<string, int>())\nprint(c == c)", "(T18, K5, D3, M9)"),
            ("data C(Map<string, int> M)\n\nc = C(Map<string, int>())\nprint(c == c)", "(T18, D3, M9)"),
        })
        {
            var (result, _) = Check(source);
            var error = Assert.Single(result.Sorted);
            Assert.Equal((ErrorIds.TypeMismatch, 4), (error.Id, error.Line));
            Assert.EndsWith(rules, error.Message);
        }
        // K15: a name that is no field; K5: a method named `Equals` or `GetHashCode`, at the method; K12: the key type itself
        Assert.Equal([(ErrorIds.EqualByUnknown, 1)], Errors("class Key(int Id) equal by Id, Code\n\nprint(Key(1) == Key(1))"));
        Assert.Equal([(ErrorIds.EqualsMethod, 2), (ErrorIds.EqualsMethod, 3)], Errors("class User(int Id) {\n    pub bool Equals(User other) => Id == other.Id\n    pub int GetHashCode() => Id\n}\n\nprint(User(1) == User(1))"));
        Assert.Equal([(ErrorIds.MutableKey, 3)], Errors("class Tag(mut string Name) equal by Name\n\nmut m = Map<Tag, int>()\nm[Tag(\"a\")] = 1\nprint(m.Count)"));
        Clean("class Tag(mut string Name, string Kind) equal by Kind\n\nmut m = Map<Tag, int>()\nm[Tag(\"a\", \"k\")] = 1\nprint(m.Count)");
        Clean("class Key(int Id, int N) equal by Id, Id\n\nprint(Key(1, 1) == Key(1, 2))"); // a name given twice counts once *(assumed)*
        // N9 with K5: `==` on instances of a class that names its fields, and on a nullable, a list or a `data` value that holds one,
        // ends what is known of a path through a `mut` field, since such an `==` is a call everywhere (the owner, 2026-11-02, #110,
        // comment 6586836827); on instances that compare by content it does not
        const string holder = "class Node(int V)\nclass Holder(mut Node? Head)\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(holder + "class K(int Id) equal by Id\n\na = K(1)\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(holder + "class K(int Id) equal by Id\n\nK? a = K(1)\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 8)], Errors(holder + "class K(int Id) equal by Id\n\na = [K(1)]\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(holder + "class K(int Id) equal by Id\ndata P(K Item)\n\na = P(K(1))\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}"));
        // the inner `Pair<K>` of a `Pair<Pair<K>>` too, and the walk of a type that holds itself with other arguments ends (#39, comment
        // 6586837160)
        Assert.Equal([(ErrorIds.NullableUnchecked, 9)], Errors(holder + "class K(int Id) equal by Id\ndata Pair<T>(T A, T B)\n\na = Pair(Pair(K(1), K(2)), Pair(K(1), K(2)))\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}"));
        Clean(holder + "data Chain<T>(T V, Chain<List<T>>? Next)\n\na = Chain(1, null)\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}");
        Clean(holder + "class K(int Id)\n\na = K(1)\nh = Holder(Node(1))\nif h.Head != null && a == a {\n    print(h.Head.V)\n}");
    }

    [Theory]
    [InlineData("class Box<T>(T Item)\n\nprint(1)", "1: a generic class (T19, chapter 7)")]
    [InlineData("class Owner(string Name)\nclass Pet(string Name, weak Owner? Keeper) equal by Keeper\n\nprint(1)", "2: `equal by` that names `Keeper`, a field that holds a `weak` reference, which the record makes the error `equal-by-weak` (K8, R3)")]
    [InlineData("class Owner(string Name)\nclass Club(string Name, List<weak Owner?> Members) equal by Members\n\nprint(1)", "2: `equal by` that names `Members`, a field that holds a `weak` reference, which the record makes the error `equal-by-weak` (K8, R3)")]
    [InlineData("class C {\n    prot static int Step = 1\n}\n\nprint(1)", "2: the modifier `prot` of a `static` field (K7, K18, R13)")]
    [InlineData("class C {\n    pub static List<int> Steps = []\n}\n\nprint(1)", "2: a `static` field of type `List<int>`: the checker reads one of a number, a `bool`, a `char`, a `string`, a time or a value of an enum, which a constant gives (K18)")]

    [InlineData("int Two() => 2\n\nclass C {\n    pub static int Step = Two()\n}\n\nprint(C.Step)", "4: the initial value of the `static` field `Step`, which is no constant: section 4 computes it at the field's first read, and section 14 holds that read's open items (K18)")]
    [InlineData("class C {\n    mut n = 0\n}\n\nprint(1)", "2: a field of a class body without a written type (K7, V2)")]
    [InlineData("class C {\n    prot int n = 0\n}\n\nprint(1)", "2: the modifier `prot` of a field (K7, F9)")]
    [InlineData("class C(int N) {\n    prot C() : this(0) { }\n}\n\nprint(1)", "2: the modifier `prot` of a constructor (K14, F9)")]
    [InlineData("class C {\n    pub C(int a, mut int n) { }\n}\n\nprint(1)", "2: a `mut` parameter of a constructor (K14, M7)")]
    [InlineData("class C(int N) {\n    pub static int Make() => 1\n}\n\nf = C.Make\nprint(f())", "5: a method as a value, named without a call (K7, F11)")]
    [InlineData("class C(int N) {\n    extern \"C\" long Twice(long x) {\n        return x * 2\n    }\n}\n\nprint(1)", "2: the modifier `extern` of a method (K7, R16)")]
    [InlineData("class C(int N) {\n    pub T Same<T>(T x) => x\n}\n\nprint(C(1).Same(2))", "2: a method with type parameters of its own (section 4, T19)")]
    [InlineData("class Owner(string Name)\ndata Box<T>(T V)\nclass Pet(Box<weak Owner?> B)\n\nprint(1)", "3: a `weak` reference as a type argument of a data type (R3)")]
    [InlineData("class Owner(string Name)\nclass Pet(int | weak Owner? Keeper)\n\nprint(1)", "2: a nullable case of a union, `weak Owner?` (N1, D9)")]
    [InlineData("class Owner(string Name)\n\nvoid Keep<T>(weak T? w) {\n}\n\nprint(1)", "3: `weak` before `T`, which the checker does not read as a class (R5, T19, D9)")]
    [InlineData("class A(int N)\nclass B(int N)\nclass Pet(weak (A | B)? Keeper)\n\nprint(1)", "3: `weak` before `A | B`, which the checker does not read as a class (R5, T19, D9)")]
    [InlineData("class Owner(string Name)\nclass Pet(mut (weak Owner?) => void Call)\n\nprint(1)", "2: a `weak` reference as a parameter or the result of a function type (R3)")]
    [InlineData("class Owner(string Name)\n\nm = Map<string, weak Owner?>()\nprint(m.Count)", "3: a `weak` reference as a key or a value of a map (R3)")]
    [InlineData("class Owner(string Name)\n\nm = Map<weak Owner?, int>()\nprint(m.Count)", "3: a `weak` reference as a key or a value of a map (R3)")]
    [InlineData("class Owner(string Name)\ndata Tag(string Label, weak Owner? Keeper)\n\nm = Map<Tag, int>()\nprint(m.Count)", "4: a map with keys of type `Tag`: its field `Keeper`: a `weak Owner?` is no key the checker reads (M9)")]
    [InlineData("class Owner(string Name)\n\nm = Map<List<weak Owner?>, int>()\nprint(m.Count)", "3: a map with keys of type `List<weak Owner?>`: its items: a `weak Owner?` is no key the checker reads (M9)")]
    [InlineData("class Owner(string Name)\ndata Tag(string Label, weak Owner? Keeper)\n\nprint(Tag(\"x\", null) == Tag(\"x\", null))", "4: `==` on a `Tag`: its field `Keeper`: `==` on a `weak Owner?` is not read (D3, M9)")]
    [InlineData("class Tag(mut string Name) equal by Name\ndata K(Tag Item)\n\nm = Map<K, int>()\nprint(m.Count)", "4: a map with keys of type `K`: its field `Item`: `Tag` names a `mut` field in its `equal by`, and whether `mutable-key` reaches a key type that holds it is open (K12, section 14) (M9)")]
    [InlineData("class Tag(mut string Name) equal by Name\n\nm = Map<Tag?, int>()\nprint(m.Count)", "3: a map with keys of type `Tag?`: `Tag` names a `mut` field in its `equal by`, and whether `mutable-key` reaches a key type that holds it is open (K12, section 14) (M9)")]
    [InlineData("class Tag(mut string Name) equal by Name\n\nm = Map<List<Tag>, int>()\nprint(m.Count)", "3: a map with keys of type `List<Tag>`: its items: `Tag` names a `mut` field in its `equal by`, and whether `mutable-key` reaches a key type that holds it is open (K12, section 14) (M9)")]
    [InlineData("class C(int N) {\n    pub int Get() => N\n}\n\nc = C(1)\nf = c.Get\nprint(f())", "6: a method as a value, named without a call (K7, F11)")]
    [InlineData("data Pos(int X)\nclass P(mut Pos At)\n\np = P(Pos(0))\np.At.X = 1\nprint(p.At.X)", "5: an assignment into a value held by a field of an instance (K2, M4)")]
    [InlineData("data Bag(List<int> Items)\nclass P(mut Bag B)\n\np = P(Bag(List<int>()))\np.B.Items.Add(1)\nprint(p.B.Items.Count)", "5: a `mut` method on a value held by a field of an instance (K2, M5)")]
    [InlineData("data Bag(List<int> Items)\nclass P(mut Bag B) {\n    pub void Go() {\n        B.Items.Add(1)\n    }\n}\n\nP(Bag([1])).Go()", "4: a `mut` method on a value held by a field of an instance (K2, M5)")]
    [InlineData("class C(int N) {\n    data Inner(int X)\n}\n\nprint(C(1).N)", "2: a type declared in the body of a class (K7)")]
    [InlineData("class C(int N) {\n    class D(int M)\n}\n\nprint(C(1).N)", "2: a type declared in the body of a class (K7)")]
    [InlineData("interface Shape<T> {\n    T Area()\n}\n\nprint(1)", "1: a generic interface (T19, K6)")]
    [InlineData("interface Shape {\n    pub int Area()\n}\n\nprint(1)", "2: a modifier of a method of an interface (K7)")]
    [InlineData("interface Shape {\n    T Same<T>(T x)\n}\n\nprint(1)", "2: a method of an interface with type parameters of its own (section 4, T19)")]
    [InlineData("interface Shape {\n    int Area(int n = 1)\n}\n\nprint(1)", "2: a default of a parameter of a method of an interface (K7, F12)")]
    [InlineData("interface Shape {\n    int N\n}\n\nprint(1)", "2: a member of an interface other than a method (K7)")]
    [InlineData("interface Shape {\n    data D(int X)\n}\n\nprint(1)", "2: a member of an interface other than a method (K7)")]
    [InlineData("interface Shape {\n    int Area()\n}\nclass C(weak Shape? S)\n\nprint(1)", "4: `weak` before the interface `Shape`, which R3 and R5 do not name (K6)")]
    [InlineData("interface Shape {\n    int Area()\n}\nclass Dot : Shape, Shape {\n    pub int Area() => 1\n}\n\nprint(1)", "4: the interface `Shape` named twice after `:` (K6)")]
    [InlineData("interface Shape {\n    int Area()\n}\nclass A\nclass Dot : Shape, A {\n    pub int Area() => 1\n}\n\nprint(1)", "5: the base class `A` after an interface, where a class names its base class first (K7)")]
    [InlineData("interface Shape {\n    int Area()\n}\n\nprint(Shape)", "5: the interface `Shape` named where a value stands (K6)")]
    [InlineData("interface Shape {\n    int Area()\n}\n\nprint(Shape.Area)", "5: a member of the interface `Shape` read through its name (K6, K7)")]
    [InlineData("interface Shape {\n    int Area()\n}\n\nprint(Shape())", "5: a call of the interface `Shape`, which has no constructor (K6)")]
    [InlineData("interface Shape {\n    int Area()\n}\nclass Dot : Shape {\n    pub int Area() => 1\n}\n\nShape s = Dot()\nf = s.Area\nprint(f())", "9: a method as a value, named without a call (K7, F11)")]
    [InlineData("interface Shape {\n    int Area()\n}\nclass Dot : Shape {\n    pub int Area() => 1\n}\nclass Sq(mut int N) : Shape equal by N {\n    pub int Area() => N\n}\n\nm = Map<Shape, int>()\nprint(m.Count)", "11: a map with keys of type `Shape`: its implementer `Sq`: `Sq` names a `mut` field in its `equal by`, and whether `mutable-key` reaches a key type that holds it is open (K12, section 14) (M9)")]
    [InlineData("data D(int X)\nclass A : D\n\nprint(1)", "2: `D` after `:`, where a class names its base class and its interfaces (K6, K7)")]
    [InlineData("class A\nclass B\nclass C : A, B\n\nprint(1)", "3: a second base class, `B`, where a class inherits from one class (K6)")]
    [InlineData("class A : B\nclass B : A\n\nprint(1)", "2: the base `A`, which closes a cycle of bases (K6)")]
    [InlineData("class A : A\n\nprint(1)", "1: the base `A`, which closes a cycle of bases (K6)")]
    [InlineData("class A(int N) {\n    int m = 1\n}\nclass B(int N) : A\n\nprint(1)", "2: a field in the body or a `static` member of `A`, a class with a base or with classes derived from it (K6, K7, K18)")]
    [InlineData("class A(int N) {\n    pub static int Step = 1\n}\nclass B(int N) : A\n\nprint(1)", "2: a field in the body or a `static` member of `A`, a class with a base or with classes derived from it (K6, K7, K18)")]
    [InlineData("class A(int N)\nclass B(int N) : A {\n    pub static int Make() => 1\n}\n\nprint(1)", "3: a field in the body or a `static` member of `B`, a class with a base or with classes derived from it (K6, K7, K18)")]
    [InlineData("class A(int N)\nclass B(int N) : A {\n    mut int m = 1\n}\n\nprint(1)", "3: a field in the body or a `static` member of `B`, a class with a base or with classes derived from it (K6, K7, K18)")]
    [InlineData("class A\nclass B : A()\n\nprint(1)", "2: arguments after the name of the base `A` for a class without a primary constructor, whose constructors pass them with `: base(...)` (K10, K14)")]
    [InlineData("class A(string Name)\nclass B(mut string Name, int L) : A(Name)\n\nprint(1)", "2: `Name` with `mut`, unlike the field of the base `A` it is (K11, K17)")]
    [InlineData("class A(string Name)\nclass B(mut string Name, int L) : A\n\nprint(1)", "2: `Name` with `mut`, unlike the field of the base `A` it is (K11, K16)")]
    [InlineData("class A(string Name = \"a\")\nclass B(string Name = \"b\", int L) : A\n\nprint(1)", "2: a default on `Name`, which in the short form is the field of the base `A` with the base's default (K16)")]
    [InlineData("class A(int Id)\nclass B(int X) : A equal by X\n\nprint(1)", "2: `equal by` on a class whose base `A` has fields and no clause, where K13 does not say whether the base's fields count")]
    [InlineData("class A {\n    virtual int Get() => 1\n}\n\nprint(1)", "2: `virtual` on a private method, which no derived class sees (K7, F9)")]
    [InlineData("class A {\n    pub static virtual int F() => 1\n}\n\nprint(A.F())", "2: `virtual` on a `static` method, which has no instance to dispatch on (K7)")]
    [InlineData("class A {\n    pub static override int F() => 1\n}\n\nprint(A.F())", "2: `override` on a `static` method, which has no instance to dispatch on (K7)")]
    [InlineData("class A {\n    pub static virtual int F() => 1\n}\nclass B : A\n\nprint(1)", "2: a field in the body or a `static` member of `A`, a class with a base or with classes derived from it (K6, K7, K18)")]
    [InlineData("class A {\n    pub virtual int F() => 1\n}\nclass B : A {\n    pub static int F() => 2\n}\n\nprint(1)", "5: a field in the body or a `static` member of `B`, a class with a base or with classes derived from it (K6, K7, K18)")]
    [InlineData("class A {\n    pub virtual int Get() => 1\n}\nclass B : A {\n    pub virtual override int Get() => 2\n}\n\nprint(1)", "5: `virtual` and `override` on one method (K7)")]
    [InlineData("class A {\n    prot int Get() => 1\n}\nclass B : A {\n    pub int Peek(A other) => other.Get()\n}\n\nprint(1)", "5: the `prot` method `Get` called through an `A`, which is not the calling class or derived from it (F9)")]
    [InlineData("class Tag(int Id) equal by Id\nclass Sub(mut string Name) : Tag equal by Name\n\nm = Map<Tag, int>()\nprint(m.Count)", "4: a map with keys of type `Tag`: its derived class `Sub`: `Sub` names a `mut` field in its `equal by`, and whether `mutable-key` reaches a key type that holds it is open (K12, section 14) (M9)")]
    public void A_part_of_a_class_the_checker_does_not_read_is_not_supported(string program, string expected)
    {
        // generic classes (T19), of an interface its type parameters, the modifiers, type parameters and defaults of its
        // methods and a member that is no method (K7, T19), `weak` before it, arguments after it, it named twice or before the base
        // class, and its name where a value or a call stands (K6, K7), a constructor's modifier other than `pub` and its `mut` parameter
        // (K14), a field there without a written
        // type or of another modifier than `pub` and `mut` (K7), a `static` field of another modifier, of another type, or with an initial value that is no
        // constant (K18), a field in the body or a `static` member of a class in a chain (K6, K7, K18), a base that is no class, a
        // second one and a cycle of bases (K6), arguments after the name of the base of a class without a primary constructor (K10, K14), a passed-on
        // parameter whose `mut` differs from the base's field (K11, K16 in the short form, K17 in the explicit one) or that has a default
        // in the short form (K16), `equal by` over a base with
        // fields and no clause (K13), `virtual` on a private method, `virtual` with `override`, either on a `static` method, a `prot`
        // method through a reference of a base's type (K7, F9), a key type whose derived class or implementer names a `mut`
        // field in its clause (K12), a method that is `extern`, or has type parameters,
        // `weak` (R3) in a type argument of a data type, a function type or a map, before a type parameter or a union of classes, or as a
        // case of a union, whose nullable cases are open (section 14), a `weak` reference as a map's key or in a key type that compares
        // by content, `weak-key` in the record, and `==` on a `data` value whose field is `weak`, by its target's identity in the record (R3),
        // `equal by` that names a `weak` field, `equal-by-weak` in the record (K8, R3), a key type that holds a class whose `equal by`
        // names a `mut` field, open (section 14; K12), a method as a value, an assignment or a `mut` method into a value a field of an instance holds (K2, M4, M5), the field named alone
        // inside a method among them, and a type declared in the body (K7)
        Assert.Equal([expected], NotSupported(program));
    }

    // ---- properties (K7: section 4, the owner, 2026-11-03) -----------------------------------------------------------

    // K7: a class with a read-only property in nine lines and a blank one, so that the program after it starts at line 11
    private const string PropertyBag = "class Bag {\n    mut List<int> items = []\n\n    pub int Count => items.Count\n\n    pub void Add(int x) {\n        items.Add(x)\n    }\n}\n\n";

    [Fact]
    public void A_property_is_read_without_a_call_and_gives_its_type()
    {
        // K7 (section 4: the owner, 2026-11-03): `b.Count` runs the property's expression and gives its type, through an instance and
        // through `this`
        Assert.Equal("int", TypeOf(PropertyBag + "b = Bag()\nn = b.Count\nprint(n)\n", "n"));
        Clean("class C {\n    pub int One => 1\n\n    pub int Two() => this.One + 1\n}\n\nprint(C().Two())\n");

        // the positive control: a method of the same shape is no property, and named without its call it is a method as a value
        Assert.Equal(["5: a method as a value, named without a call (K7, F11)"], NotSupported("class C {\n    pub int One() => 1\n}\n\nn = C().One\nprint(n)\n"));
    }

    [Theory]
    [InlineData("b = Bag()\nb.Count = 3\nprint(b.Count)\n", 12)]
    [InlineData("b = Bag()\nb.Add(1)\nprint(b.Count)\n", 0)]
    [InlineData("class C {\n    pub int Count => 1\n\n    pub void Reset() {\n        Count = 0\n    }\n}\n\nC().Reset()\n", 5)]
    [InlineData("class C {\n    pub int Count => 1\n\n    pub void Reset() {\n        this.Count = 0\n    }\n}\n\nC().Reset()\n", 5)]
    [InlineData("class C {\n    pub string? Name => null\n\n    pub void Reset() {\n        Name = null\n    }\n}\n\nC().Reset()\n", 5)]
    [InlineData("class C {\n    pub string? Name => null\n\n    pub void Reset() {\n        this.Name = null\n    }\n}\n\nC().Reset()\n", 5)]
    public void A_property_has_no_setter(string program, int line)
    {
        // K7: a property is read-only, through an instance, through `this` and by its name inside its class: `assign-immutable` (the
        // product pass's question 1, at its default); the second row is the positive control, a change of the field the property reads;
        // the value assigned is read as the instance path reads it, by the name alone too, so a `null` adds no error of its own
        List<(string Id, int Line)> expected = line == 0 ? [] : [(ErrorIds.AssignImmutable, line)];
        Assert.Equal(expected, Errors(program.StartsWith("class", StringComparison.Ordinal) ? program : PropertyBag + program));
    }

    [Theory]
    [InlineData("b = Bag()\nprint(b.Count())\n", 12)]
    [InlineData("class C {\n    pub int Count => 1\n\n    pub int Twice() => Count() * 2\n}\n\nprint(C().Twice())\n", 4)]
    public void A_property_called_calls_the_value_it_gives(string program, int line)
    {
        // K7, F11: `b.Count()` calls the `int` the property gives, as a field's value is called (the product pass's question 2, at its
        // default)
        Assert.Equal([(ErrorIds.TypeMismatch, line)], Errors(program.StartsWith("class", StringComparison.Ordinal) ? program : PropertyBag + program));

        // the positive control: the value of a property of a function type is called, through an instance and by the name alone
        Clean("class C(int N) {\n    pub (int) => int Adder => (int x) => x + N\n\n    pub int Three() => Adder(2)\n}\n\nprint(C(1).Adder(2))\nprint(C(1).Three())\n");
    }

    [Fact]
    public void A_property_without_pub_is_private_to_its_class()
    {
        // F9 with K7: a property without `pub` is read inside its class alone; outside it is `not-visible`
        var program = "class C {\n    int Hidden => 1\n\n    pub int Shown() => Hidden + 1\n}\n\n";
        Assert.Equal([(ErrorIds.NotVisible, 7)], Errors(program + "print(C().Hidden)\n"));

        // the positive control: the read inside the class, by its name; and a property marked `internal` is read by the files of its
        // folder (F9, the owner, 2026-11-03), here its own file
        Clean(program + "print(C().Shown())\n");
        Clean(program.Replace("    int Hidden", "    internal int Hidden") + "print(C().Hidden)\n");
    }

    [Theory]
    [InlineData("class C {\n    int Count = 2\n    pub int Count => 1\n}\n\nprint(1)\n", 3)]
    [InlineData("class C(int Count) {\n    pub int Count => 1\n}\n\nprint(1)\n", 2)]
    [InlineData("class C {\n    pub int Count => 1\n    pub int Count(int x) => x\n}\n\nprint(1)\n", 3)]
    [InlineData("class C {\n    pub int Count(int x) => x\n    pub int Count => 1\n}\n\nprint(1)\n", 3)]
    [InlineData("class C {\n    pub int Count => 1\n    pub int Count => 2\n}\n\nprint(1)\n", 3)]
    public void A_property_and_a_member_of_its_name_are_redeclared(string program, int line)
    {
        // K7, V9: a property is the one member of its name, as a field is; a method of that name is no overload of it, and two
        // properties of one name are `redeclared`, not `duplicate-function`
        Assert.Equal([(ErrorIds.Redeclared, line)], Errors(program));

        // the positive control: names that differ in their case are two members
        Clean("class C {\n    int count = 2\n\n    pub int Count => count\n}\n\nprint(C().Count)\n");
    }

    [Fact]
    public void A_property_is_read_by_its_name_in_a_method_and_not_in_a_field_default()
    {
        // K7: inside its class a property stands by its name in a method and in another property, as a field does (the product pass's
        // question 4, at its default)
        Clean("class C {\n    pub int One => 1\n    pub int Two => One + One\n\n    pub int Three() => Two + One\n}\n\nprint(C().Three())\n");

        // in a field's default it is a member of the instance, `unknown-name` as a method of the instance is there (C#'s CS0236)
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("class C {\n    pub int One => 1\n    int two = One + 1\n\n    pub int Two() => two\n}\n\nprint(C().Two())\n"));

        // and so at a call of the value it gives
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("class C {\n    pub (int) => int Adder => (int x) => x + 1\n    int two = Adder(1)\n\n    pub int Two() => two\n}\n\nprint(C().Two())\n"));
    }

    [Fact]
    public void A_test_of_a_property_narrows_no_read_of_it()
    {
        // N9 with K7: a read of a property is a call, so a test of one read narrows no other (the product pass's readings)
        var program = "class C(string? N) {\n    pub string? Name => N\n}\n\nc = C(\"a\")\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 7)], Errors(program + "if c.Name != null {\n    print(c.Name.Bytes.Count)\n}\n"));

        // the positive control: the same test of the field narrows its read (N3)
        Clean(program + "if c.N != null {\n    print(c.N.Bytes.Count)\n}\n");
    }

    [Fact]
    public void A_read_of_a_property_ends_what_a_test_showed_of_a_mut_field()
    {
        // N9 with K7: a read of a property is a call, whose body can assign a `mut` field through another reference (K2), so it ends
        // what a test showed of a path through one, by the property's name inside its class (line 13) and through an instance (line 21);
        // each read stands alone in a statement, since a call around it, `print(Drop)`, would end the narrowing by itself
        var program = "class C {\n    pub mut string? F = \"a\"\n    pub int Drop => Clear()\n\n    int Clear() {\n        F = null\n        return 0\n    }\n\n    pub void Show() {\n        if F != null {\n            n = Drop\n            print(F.Bytes.Count + n)\n        }\n    }\n}\n\nc = C()\nif c.F != null {\n    m = c.Drop\n    print(c.F.Bytes.Count + m)\n}\nc.Show()\n";
        Assert.Equal([(ErrorIds.NullableUnchecked, 13), (ErrorIds.NullableUnchecked, 21)], Errors(program));

        // the positive control: without the reads the tests hold
        Clean(program.Replace("n = Drop", "n = 1").Replace("m = c.Drop", "m = 2"));
    }

    [Theory]
    [InlineData("class C {\n    pub int Count => 1\n}\n\nprint(C.Count)\n", 5)]
    [InlineData("class C {\n    pub int Count => 1\n\n    pub static int Twice() => Count * 2\n}\n\nprint(C.Twice())\n", 4)]
    public void A_property_is_a_member_of_an_instance(string program, int line)
    {
        // K7, K19: a property belongs to an instance, so it is read neither through the class's name nor by its name alone in a
        // `static` member, which has no instance: `static-mismatch`
        Assert.Equal([(ErrorIds.StaticMismatch, line)], Errors(program));

        // the positive control: the read through an instance
        Clean("class C {\n    pub int Count => 1\n}\n\nprint(C().Count)\n");
    }

    [Theory]
    [InlineData("    pub void Run() {\n        Bump(mut Count)\n    }\n", ErrorIds.MutAtCall)]
    [InlineData("    pub void Run() {\n        Items.Add(1)\n    }\n", ErrorIds.MutRequired)]
    [InlineData("    pub void Run() {\n        this.Items.Add(1)\n    }\n", ErrorIds.MutRequired)]
    [InlineData("    pub void Run() {\n        Bump(mut this.Count)\n    }\n", ErrorIds.MutAtCall)]
    [InlineData("    pub void Run() {\n        c = C()\n        Bump(mut c.Count)\n    }\n", ErrorIds.MutAtCall)]
    public void A_property_is_no_place_a_change_reaches(string method, string id)
    {
        // K7, M5, M7: the value of a property is a call's, so it is neither passed as `mut` nor changed by a `mut` method, by the name
        // alone, through `this` or through an instance; the rows of the name alone are the trap of a name without a variable, which the
        // emitter would find no place for
        var program = "void Bump(mut int n) {\n    n = n + 1\n}\n\nclass C {\n    mut List<int> items = []\n    mut int count = 0\n\n    pub List<int> Items => items\n    pub int Count => count\n\n" + method + "}\n\nC().Run()\n";
        Assert.Equal([(id, method.Contains("c = C()") ? 14 : 13)], Errors(program));

        // the positive control: the fields themselves are changed
        Clean(program.Replace("c = C()\n        Bump(mut c.Count)", "Bump(mut count)").Replace("mut this.Count", "mut count").Replace("mut Count", "mut count").Replace("Items.Add", "items.Add"));
    }

    [Fact]
    public void A_property_named_Text_gives_an_instance_no_text()
    {
        // A5: an instance's text is its class's method `Text()`, and a property of that name is no such method
        Assert.Equal([(ErrorIds.NoText, 5)], Errors("class C {\n    pub string Text => \"c\"\n}\n\nprint(C())\n"));

        // the positive control: the method gives it
        Clean("class C {\n    pub string Text() => \"c\"\n}\n\nprint(C())\n");
    }

    [Fact]
    public void A_property_takes_no_mut_marker()
    {
        // K7, K9: a property has no setter, and its body assigns the `mut` fields of its instance without a marker, as a method's does
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("class C {\n    pub mut int Count => 1\n}\n\nprint(C().Count)\n"));
    }

    [Theory]
    [InlineData("class C {\n    pub static int Count => 1\n}\n\nprint(1)\n", "2: a `static` property (K7, K19)")]
    [InlineData("class C {\n    pub virtual int Count => 1\n}\n\nprint(1)\n", "2: the modifier `virtual` of a property, which section 14 leaves open (K7)")]
    [InlineData("class C {\n    pub override int Count => 1\n}\n\nprint(1)\n", "2: the modifier `override` of a property, which section 14 leaves open (K7)")]
    [InlineData("class C {\n    prot int Count => 1\n}\n\nprint(1)\n", "2: the modifier `prot` of a property, which section 14 leaves open (K7)")]
    [InlineData("class C {\n    pub extern \"C\" int Count => 1\n}\n\nprint(1)\n", "2: the modifier `extern` of a property (K7, R16)")]
    [InlineData("interface I {\n    int Count => 1\n}\n\nprint(1)\n", "2: a property of an interface, which section 14 leaves open (K7)")]
    [InlineData("class C {\n    pub void Say => print(1)\n}\n\nprint(1)\n", "2: a property of `void` or of a type that lists cases beside its success (K7, O2, O10)")]
    [InlineData("class C {\n    pub int | IoError Count => 1\n}\n\nprint(1)\n", "2: a property of `void` or of a type that lists cases beside its success (K7, O2, O10)")]
    [InlineData("class C {\n    pub int Count => 1\n}\n\nC? Find() => null\n\nprint(Find()?.Count ?? 0)\n", "7: a property read after `?.` (K7, N5)")]
    [InlineData("class C {\n    pub int Count => 1\n}\n\nc = C()\np = &c.Count\nprint(1)\n", "6: a property read where the checker reads a field alone (K7)")]
    public void A_property_the_checker_does_not_read_is_not_supported(string program, string expected)
    {
        // K7: a `static`, `virtual`, `override` or `prot` property, one in an interface or in the body of a `data` type, and one of `void`
        // or of a type that lists cases are open (section 14, the product pass's questions 6 and 7 and #39's readings, at their defaults),
        // and `extern` is not supported on a property as on a method (R16); a read after `?.` is N5's and a read after `&` R10's, which
        // this checker does not take for a property; a property in a `data` type's body is open as one in a class (D16)
        Assert.Equal([expected], NotSupported(program));
    }

    [Fact]
    public void A_property_of_a_base_is_read_through_a_derived_instance()
    {
        // K7, K6 (assumed, #39's readings): an inherited property is read as C# reads one, through an instance of the derived class, through a
        // reference of the base's type and by its name alone in the derived class's methods
        Clean("class B(int X) {\n    pub int Count => X\n}\n\nclass D(int Y) : B {\n    pub int Twice() => Count * 2\n}\n\nd = D(1, 2)\nB b = d\nprint(d.Count + b.Count + d.Twice())\n");

        // one without `pub` is private to the base (F9): the derived class reads it neither by its name alone nor through an instance,
        // and the text names a property
        var hidden = Check("class B(int X) {\n    int Count => X\n}\n\nclass D(int Y) : B {\n    pub int Twice() => Count * 2\n}\n\nprint(D(1, 2).Twice())\n").Diagnostics.Sorted.Single();
        Assert.Equal((ErrorIds.NotVisible, 6), (hidden.Id, hidden.Line));
        Assert.Equal("`Count` of `B` is private to its class: a property is visible outside it with `pub` (F9)", hidden.Message);
        Assert.Equal([(ErrorIds.NotVisible, 8)], Errors("class B(int X) {\n    int Count => X\n}\n\nclass D(int Y) : B\n\nd = D(1, 2)\nprint(d.Count)\n"));
    }

    [Theory]
    [InlineData("class B(int X) {\n    pub int Count => X\n}\n\nclass D(int Y) : B {\n    pub int Count => 2\n}\n\nprint(D(1, 2).Count)\n", 6)]
    [InlineData("class B(int X) {\n    pub int Count => X\n}\n\nclass D(int Y) : B {\n    pub int Count(int y) => y\n}\n\nprint(D(1, 2).Count(2))\n", 6)]
    [InlineData("class B(int X) {\n    pub int Count => X\n}\n\nclass D(int Count) : B\n\nprint(D(1, 2).X)\n", 5)]
    [InlineData("class B(int X) {\n    pub int Count(int y) => y\n}\n\nclass D(int Y) : B {\n    pub int Count => 2\n}\n\nprint(D(1, 2).Count)\n", 6)]
    [InlineData("class A(int X) {\n    pub int Count => X\n}\n\nclass B(int Y) : A\n\nclass D(int Z) : B {\n    pub int Count() => 2\n}\n\nprint(D(1, 2, 3).Count())\n", 8)]
    public void A_member_of_a_derived_class_takes_no_name_of_a_property_it_inherits(string program, int line)
    {
        // K7 (the owner, 2026-11-05, #110, comment 6659026217): a property has no override, so a derived class gives no member of its own
        // the name of a property of a base it sees, a property, a method whatever its parameters or a field, two classes up the chain
        // too, and gives no property the name of a method of such a base: `hides-member`, at the member
        Assert.Equal([(ErrorIds.HidesMember, line)], Errors(program));

        // a property with the name of a field of a base is `redeclared` (assumed: the id of that case), the base's fields being the class's
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("class B(int Count)\n\nclass D(int Y) : B {\n    pub int Count => 2\n}\n\nprint(D(1, 2).Y)\n"));

        // the positive controls: a property of a base without `pub`, which the derived class does not see, is hidden by nothing (F9), by
        // a property, by a method, which the call on a derived instance picks, and by a field, which the read through one reads
        Clean("class B(int X) {\n    int Count => X\n}\n\nclass D(int Y) : B {\n    pub int Count => 2\n}\n\nprint(D(1, 2).Count)\n");
        Clean("class B(int X) {\n    int Count => X\n}\n\nclass D(int Y) : B {\n    pub int Count() => 2\n}\n\nprint(D(1, 2).Count())\n");
        Clean("class B(int X) {\n    int Count => X\n}\n\nclass D(int Count) : B\n\nprint(D(1, 2).Count)\n");
    }

    [Fact]
    public void A_field_of_the_class_stands_before_a_property_of_a_base_it_does_not_see_at_a_call()
    {
        // K7: a property of a base the class does not see stands behind the class's field of its name (F9), at a call by the name alone
        // and at a call through an instance as at a read: the call is the field's, whose `int` is no function (F11)
        const string Base = "class B(int X) {\n    int Count => X\n}\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors(Base + "class D(int Count) : B {\n    pub int Run() => Count()\n}\n\nprint(D(1, 2).Run())\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(Base + "class D(int Count) : B\n\nprint(D(1, 2).Count())\n"));

        // the positive control: where no field has the name, the call by the name alone is the base's property's, which the class does
        // not see
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors(Base + "class D(int Y) : B {\n    pub int Run() => Count()\n}\n\nprint(D(1, 2).Run())\n"));
    }

    [Theory]
    [InlineData("    pub int Run() => Count(3)\n", null)]
    [InlineData("    pub int Run() => Count + 1\n", "12: not supported")]
    [InlineData("    pub void Run() {\n        Count = 1\n    }\n", "13: error redeclared")]
    [InlineData("    pub void Run() {\n        Bump(mut Count)\n    }\n", "13: not supported")]
    [InlineData("    pub void Run() {\n        Count.Add(1)\n    }\n", "13: not supported")]
    public void A_method_of_the_class_stands_before_a_property_of_a_base_it_does_not_see(string use, string? expected)
    {
        // K7: a property of a base the class does not see stands behind the class's own method of its name (F9): the name alone is the
        // method's at a call, a read, an assignment, after `mut` and as the receiver of a change, as in a class with no such base
        const string Program = "void Bump(mut int n) {\n    n = n + 1\n}\n\nclass B(int X) {\n    int Count => X\n}\n\n";
        var body = "    pub int Count(int y) => y + Y\n\n" + use + "}\n\nprint(1)\n";
        static List<string> Said(string program) => Check(program).Diagnostics.Sorted.Select(d => d.ToString()).ToList();
        var said = Said(Program + "class D(int Y) : B {\n" + body);
        string[] heads = expected is null ? [] : [expected];
        Assert.Equal(heads, said.Select(s => s[..s.IndexOf(':', s.IndexOf(':') + 1)]));

        // the positive control: the same class with no base, whose method the name alone stands for, says the same, word for word
        Assert.Equal(Said(Program + "class D(int Y) {\n" + body), said);
    }

    [Theory]
    [InlineData("    int Count => X\n", "    pub long Run() => Count()\n", "D(1, 2).Run()", ErrorIds.ArgumentMismatch, 7, 6)]
    [InlineData("    int Count => X\n", "", "D(1, 2).Count()", ErrorIds.ArgumentMismatch, 9, 8)]
    [InlineData("    int Count() => X\n", "    pub long Run() => Count()\n", "D(1, 2).Run()", ErrorIds.ArgumentMismatch, 7, 6)]
    [InlineData("    int Count() => X\n", "", "D(1, 2).Count()", ErrorIds.ArgumentMismatch, 9, 8)]
    [InlineData("    int Count(int y) => y + X\n", "    pub long Run() => Count(3)\n", "D(1, 2).Run()", null, 0, 6)]
    [InlineData("    int Count(string s) => X\n", "    pub long Run() => Count(\"x\")\n", "D(1, 2).Run()", ErrorIds.TypeMismatch, 7, 6)]
    [InlineData("    int Count(string s) => X\n", "", "D(1, 2).Count(\"x\")", ErrorIds.TypeMismatch, 9, 8)]
    public void A_member_of_a_base_the_class_does_not_see_is_no_candidate_of_a_call_from_it(string member, string use, string call, string? id, int line, int hiddenLine)
    {
        // F13, F9 (the owner, 2026-11-06): a property or a method of a base the class does not see is no candidate of a call beside the
        // class's own method of its name, by the name alone and through an instance: a call that fits only the base's member is the
        // error of the class's own method, which takes a `long`; in the fifth row, where the base's method fits exactly and the class's
        // own with a widening, the call is the class's own and the program is clean; and in the last two, where the call fits only the
        // base's `Count(string s)`, the candidates are counted after the filter, so that the call is the misfit of the one method the
        // place sees, `type-mismatch` (T1), not the `argument-mismatch` of a name with more than one
        const string Own = "    pub long Count(long y) => y + Y\n";
        var program = "class B(int X) {\n" + member + "}\n\nclass D(int Y) : B {\n" + Own + use + "}\n\nprint(" + call + ")\n";
        (string, int)[] expected = id is null ? [] : [(id, line)];
        Assert.Equal(expected, Errors(program));

        // as the same class with no base says, four lines up
        var noBase = program[program.IndexOf("class D", StringComparison.Ordinal)..].Replace(" : B {", " {").Replace("D(1, 2)", "D(2)");
        Assert.Equal(expected.Select(e => (e.Item1, e.Item2 - 4)), Errors(noBase));

        // the positive control: the same class without its own method, where the call is the base's member's, which the class does not see
        Assert.Equal([(ErrorIds.NotVisible, hiddenLine)], Errors(program.Replace(Own, "")));
    }

    [Theory]
    [InlineData("    int Count(int y) => X + y\n", "    pub long Run() => Count(\"x\")\n", "D(1, 2).Run()", 6, ErrorIds.TypeMismatch)]
    [InlineData("    int Count(int y) => X + y\n", "    pub long Run() => Count(1, 2)\n", "D(1, 2).Run()", 6, ErrorIds.ArgumentMismatch)]
    [InlineData("    int Count(int y) => X + y\n", "", "D(1, 2).Count(\"x\")", 8, ErrorIds.TypeMismatch)]
    public void A_call_whose_place_sees_no_method_of_its_name_is_not_visible_whatever_its_arguments(string member, string use, string call, int line, string misfit)
    {
        // F13, F9 (the owner, 2026-11-06, (A)): where the place of a call sees no method of its name, the call is `not-visible` whatever
        // its arguments, as C#'s CS0122 reports a hidden method before its arguments: by the name alone in a derived class and through
        // an instance, with arguments that fit no method of the name
        var program = "class B(int X) {\n" + member + "}\n\nclass D(int Y) : B {\n" + use + "}\n\nprint(" + call + ")\n";
        (string, int)[] hidden = [(ErrorIds.NotVisible, line)];
        Assert.Equal(hidden, Errors(program));

        // the positive control: the same method with `pub`, which the place sees, is the misfit of the call's arguments
        (string, int)[] seen = [(misfit, line)];
        Assert.Equal(seen, Errors(program.Replace(member, "    pub " + member.TrimStart())));
    }

    [Fact]
    public void A_static_method_the_place_does_not_see_is_not_visible_whatever_its_arguments()
    {
        // F13, F9 (the owner, 2026-11-06, (A)): `T.M(...)` of a `static` method without `pub`, from outside its class, with an argument
        // that fits it not, is `not-visible` (a class with a `static` member has no derived class, K18)
        const string Program = "class B(int X) {\n    static int Count(int y) => y\n}\n\nprint(B.Count(\"x\"))\n";
        (string, int)[] hidden = [(ErrorIds.NotVisible, 5)];
        Assert.Equal(hidden, Errors(Program));

        // the positive control: with `pub` the call is the misfit of its argument
        (string, int)[] seen = [(ErrorIds.TypeMismatch, 5)];
        Assert.Equal(seen, Errors(Program.Replace("    static int", "    pub static int")));
    }

    [Fact]
    public void A_call_whose_place_sees_no_method_of_its_name_still_checks_its_arguments()
    {
        // F13 (the owner, 2026-11-06, (A)): the call is `not-visible`, and an argument's own defect is its own error beside it (E1)
        const string Program = "class B(int X) {\n    int Count(int y) => X + y\n}\n\nclass D(int Y) : B {\n    pub long Run() => Count(nope)\n}\n\nprint(D(1, 2).Run())\n";
        (string, int)[] expected = [(ErrorIds.NotVisible, 6), (ErrorIds.UnknownName, 6)];
        Assert.Equal(expected.Order(), Errors(Program).Order());

        // the positive control: an argument with no defect gives the one error
        (string, int)[] alone = [(ErrorIds.NotVisible, 6)];
        Assert.Equal(alone, Errors(Program.Replace("Count(nope)", "Count(1)")));
    }

    [Fact]
    public void A_call_whose_place_sees_no_method_of_its_name_names_the_nearest_of_them()
    {
        // F13, F9 (the owner, 2026-11-06, (A)): where the place sees no method of the name at two levels of the chain, the call is
        // `not-visible` at the nearest of them, the method of the base nearest the class
        const string Program = "class A(int X) {\n    int Count(int y) => X + y\n}\n\nclass B(int Z) : A {\n    int Count(int y, int z) => y + z\n}\n\nclass D(int Y) : B {\n    pub long Run() => Count(\"x\")\n}\n\nprint(D(1, 2, 3).Run())\n";
        var (diagnostics, _) = Check(Program);
        var error = Assert.Single(diagnostics.Items);
        Assert.Equal((ErrorIds.NotVisible, 10), (error.Id, error.Line));
        Assert.StartsWith("`Count` of `B` is private to its class", error.Message, StringComparison.Ordinal);

        // the positive control: without `B`'s method the nearest is `A`'s, which the error names
        var (farther, _) = Check(Program.Replace("    int Count(int y, int z) => y + z\n", ""));
        Assert.StartsWith("`Count` of `A` is private to its class", Assert.Single(farther.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_property_of_a_base_named_Text_gives_an_instance_no_text()
    {
        // A5, A9: the text of an instance is a method `Text()` of its class or of the nearest base, and a property of that name up the
        // chain is no such method
        Assert.Equal([(ErrorIds.NoText, 7)], Errors("class B {\n    pub string Text => \"b\"\n}\n\nclass D : B\n\nprint(D())\n"));

        // the positive control: the base's method gives it
        Clean("class B {\n    pub string Text() => \"b\"\n}\n\nclass D : B\n\nprint(D())\n");
    }

    // ---- what the checker does not read ---------------------------------------------------------------------

    [Theory]
    [InlineData("data User(List<int> Items)\n\nUser? Find() => null\n\nprint(Find()?.Items[0])", "5: an index after `?.` or `?[` (N5)")]
    [InlineData("List<int>? Find() => null\n\nprint(Find()?[0][1])", "3: an index after `?.` or `?[` (N5)")]
    [InlineData("List<int>? Find() => null\n\nprint(Find()?[0..<1])", "3: a part after `?[` (N5, M9)")]
    [InlineData("mut List<int>? xs = null\nxs?[0] = 1", "2: an assignment through `?[` (N5)")]
    [InlineData("class Cell {\n    pub int* At() => null\n}\n\nCell? c = Cell()\nprint(c?.At() == null)", "6: `?.` to an `int*`, which no `?` makes nullable (N1, N5)")]
    [InlineData("int? | string x = 1\nprint(x)", "1: a nullable case of a union, `int?` (N1, D9)")]
    [InlineData("void? F() {\n}\n\nprint(1)", "1: a nullable `void` (N1)")]
    [InlineData("data In(int X)\ndata Out(In? I)\n\nmut o = Out(In(1))\nif o.I != null {\n    o.I.X = 2\n}", "6: an assignment of a field through a nullable variable or field (N3, M4)")]
    [InlineData("Map<string, int>? m = null\nprint(m?[\"a\"] ?? -1)", "2: `?[` on a map (N5, M9)")]
    [InlineData("m = Map<decimal?, int>()\nprint(m)", "1: a map with keys of type `decimal?`: the hash of a `decimal`, which reads 1.5 and 1.50 as one value, is not built (M9)")]
    [InlineData("void F<T>(T x) {\n    xs = List<T?>()\n    print(xs == xs)\n}\n\nF(1)", "3: `==` on a `List<T?>`: its items: `==` on a `T` is not read (D3, M9)")]
    [InlineData("void F<T>(T x) {\n    xs = List<T>()\n    print(xs.Contains(x))\n}\n\nF(1)", "3: `Contains` on a `List<T>`: `==` on a `T` is not read (X14, X9, M9)")]
    [InlineData("m = Map<decimal, int>()\nprint(m)", "1: a map with keys of type `decimal`: the hash of a `decimal`, which reads 1.5 and 1.50 as one value, is not built (M9)")]
    [InlineData("void F<T>(T x) {\n    m = Map<T, int>()\n    print(m)\n}\n\nF(1)", "2: a map with keys of type `T`: a `T` is no key the checker reads (M9)")]
    [InlineData("data Base\ndata Derived<T>(T V) : Base\n\nvoid Same(Base a, Base b) {\n    print(a == b)\n}\n\nprint(1)", "5: `==` on a `Base`: its derived type `Derived`: its field `V`: `==` on a `T` is not read (D3, M9)")]
    [InlineData("data Base\ndata Derived<T>(T V) : Base\n\nmut m = Map<Base, int>()\nprint(m.Count)", "4: a map with keys of type `Base`: its derived type `Derived`: its field `V`: a `T` is no key the checker reads (M9)")]
    [InlineData("data Box(Map<string, int> M)\n\nmut bs = List<Box>()\nbs[0].M[\"a\"] = 1", "4: an assignment into a map reached through an item or a call, or into a path that goes on after the key (M4, M9)")]
    [InlineData("Map<string, int> Make() => Map<string, int>()\n\nMake()[\"a\"] = 1", "3: an assignment into a map reached through an item or a call, or into a path that goes on after the key (M4, M9)")]
    [InlineData("data P(int X)\n\nmut m = Map<string, P>()\nm[\"a\"].X = 1", "4: an assignment into a map reached through an item or a call, or into a path that goes on after the key (M4, M9)")]
    [InlineData("data Box(Map<string, int> M)\n\nmut Box? b = Box(Map<string, int>())\nif b != null {\n    b.M[\"a\"] = 1\n}", "5: an assignment into a path through a nullable variable or field (N3, M4)")]
    [InlineData("data In(Map<string, int> M)\ndata Out(In? I)\n\nmut o = Out(In(Map<string, int>()))\nif o.I != null {\n    o.I.M[\"a\"] = 1\n}", "6: an assignment into a path through a nullable variable or field (N3, M4)")]
    [InlineData("data In(int X)\ndata Out(In? I)\n\nvoid Bump(mut int n) {\n    n = n + 1\n}\n\nmut o = Out(In(1))\nif o.I != null {\n    Bump(mut o.I.X)\n}", "10: a path through a nullable variable or field passed as `mut` (N3, M7)")]
    [InlineData("data Config(List<int> Items)\n\nmut groups = Map<string, Config>()\nkey = \"a\"\ngroups[key]?.Items.Add(2)", "5: a `mut` method on a path through a nullable item, entry or call's result (N5, M5)")]
    [InlineData("data Config(List<int> Items)\n\nmut xs = List<Config?>()\nxs[0]?.Items.Add(2)", "4: a `mut` method on a path through a nullable item, entry or call's result (N5, M5)")]
    [InlineData("data Config(List<int> Items)\n\nConfig? Find() => null\n\nFind()?.Items.Add(2)", "5: a `mut` method on a path through a nullable item, entry or call's result (N5, M5)")]
    [InlineData("use tools\nprint(1)", "1: use (F10)")]
    [InlineData("use a/util\nprint(1)", "1: use (F10)")]
    [InlineData("print(string(1))", "1: a conversion to `string`, a type that is neither a number type nor a time type (T10, T29)")]
    [InlineData("data Box(List<int> Items)\n\nmut bs = List<Box>()\nbs[0].Items[0] = 1", "4: an assignment into a list reached through an item or a call, or into a path that goes on after the item (M4, M9)")]
    [InlineData("data In(List<int> Items)\ndata Out(In? I)\n\nmut o = Out(In(List<int>()))\nif o.I != null {\n    o.I.Items[0] = 1\n}", "6: an assignment into a path through a nullable variable or field (N3, M4)")]
    [InlineData("data P(int X)\n\nmut ps = List<P>()\nps[0].X = 1", "4: an assignment into a list reached through an item or a call, or into a path that goes on after the item (M4, M9)")]
    [InlineData("mut grid = List<List<int>>()\ngrid[0][0] = 1", "2: an assignment into a list reached through an item or a call, or into a path that goes on after the item (M4, M9)")]
    [InlineData("mut grid = List<List<int>>()\ngrid[0].Add(1)", "2: a `mut` method on an element of a list (M5, M9)")]
    [InlineData("data Box<T>(T Item)\ndata IntBox(int Extra) : Box<int>\n\nprint(1)", "2: a generic data type as a base (T19)")]
    [InlineData("data Box<T>(T Item)\ndata IntBox(int Extra) : Box<int>\n\nb = IntBox(1, 2)\nprint(b.Item)", "2: a generic data type as a base (T19)")]
    [InlineData("uint u = 1\nprint(-u)", "2: `-` on a `uint`, which no rule gives a meaning")]
    [InlineData("ulong u = 1\nprint(-u)", "2: `-` on a `ulong`, which no rule gives a meaning")]
    [InlineData("void Bump(mut int n) {\n    n = n + 1\n}\n\nmut xs = List<short>()\nBump(mut xs[0])", "6: an item of a list or an entry of a map, or a path through one, passed as `mut` (M7, M9)")]
    [InlineData("data Box(Map<string, List<int>> M)\n\nvoid Grow(mut List<int> xs) {\n    xs.Add(4)\n}\n\nmut b = Box(Map<string, List<int>>())\nGrow(mut b.M[\"k\"])", "8: an item of a list or an entry of a map, or a path through one, passed as `mut` (M7, M9)")]
    [InlineData("data Config(List<int> Items)\ndata Box(List<Config> Cs)\n\nvoid Grow(mut List<int> xs) {\n    xs.Add(4)\n}\n\nmut b = Box(List<Config>())\nGrow(mut b.Cs[0].Items)", "9: an item of a list or an entry of a map, or a path through one, passed as `mut` (M7, M9)")]
    [InlineData("void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nclass Box(mut List<int> Items)\n\nb = Box(List<int>())\nFill(mut b.Items)", "8: a path through a class instance passed as `mut` (M7)")]
    [InlineData("void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nclass Box(mut List<int> Items)\ndata Link(weak Box? To)\n\nb = Box(List<int>())\nmut l = Link(b)\nif l.To != null {\n    Fill(mut l.To.Items)\n}", "11: a path through a `weak` reference passed as `mut` (M7, R3)")]
    [InlineData("void Fill(mut List<int> xs) {\n    xs.Add(1)\n}\n\nclass Box(mut List<int> Items)\n\nb = Box(List<int>())\nmut weak Box? w = b\nif w != null {\n    Fill(mut w.Items)\n}", "10: a path through a `weak` reference passed as `mut` (M7, R3)")]
    [InlineData("static int Twice(int n) {\n    return \"x\"\n}\n\nprint(Twice(\"a\"))", "1: the modifier `static` of a method (K7, M6)")]
    [InlineData("data User(string Name)\n\nmut u = User(\"a\")\nu?.Name = \"b\"", "4: `?.` (N5)")]
    public void A_construct_of_a_chapter_the_checker_does_not_read_is_not_supported_and_carries_no_error(string program, string first)
    {
        // the helper asserts that no diagnostic is an error: what stands inside the construct is read with its diagnostics dropped, so that
        // the variables it uses count as used and nothing of it is reported (E1)
        Assert.Equal(first, NotSupported(program)[0]);
    }

    // ---- the body of a data type (D16) --------------------------------------------------------------------------

    [Theory]
    [InlineData(2, "D16, T19", "data W<T>(T Value) {\n    pub T Get() => Value\n}\n\nprint(1)")]
    [InlineData(2, "D16, K5", "data D(int X) {\n    pub bool Equals(D other) => true\n}\n\nprint(1)")]
    [InlineData(2, "D16, K5", "data D(int X) {\n    pub int GetHashCode() => 1\n}\n\nprint(1)")]
    [InlineData(2, "D8, D16", "data D {\n    pub int Y = 1\n}\n\nprint(1)")]
    [InlineData(2, "D16, K18", "data D(int X) {\n    pub static int Y = 1\n}\n\nprint(1)")]
    [InlineData(2, "D8, D16", "data D {\n    pub int Y\n}\n\nprint(1)")]
    [InlineData(2, "D16, K18", "data D(int X) {\n    pub static int Y\n}\n\nprint(1)")]
    [InlineData(2, "D16, F9", "data D(int X) {\n    internal int Y = 1\n}\n\nprint(1)")]
    [InlineData(2, "D16, V2", "data D(int X) {\n    mut Y = 1\n}\n\nprint(1)")]
    [InlineData(2, "D16, K14", "data D(int X) {\n    pub D() : this(1) { }\n}\n\nprint(1)")]
    [InlineData(2, "D16, F9", "data D(int X) {\n    prot int Get() => X\n}\n\nprint(1)")]
    [InlineData(2, "D16, A5", "data D(int X) {\n    pub mut string Text() => \"d\"\n}\n\nprint(1)")]
    [InlineData(2, "section 4, T19", "data D(int X) {\n    pub T Id<T>(T v) => v\n}\n\nprint(1)")]
    [InlineData(5, "D16, F11", "data C(int N) {\n    pub int Get() => N\n}\n\nprint(C(1).Get)")]
    [InlineData(8, "M5, M9", "data C(int N) {\n    pub mut void Inc() {\n        N = N + 1\n    }\n}\n\nmut cs = [C(1)]\ncs[0].Inc()")]
    [InlineData(2, "D16, K7", "data D(int X) {\n    pub int Twice => X * 2\n}\n\nprint(D(1).X)\n")]
    [InlineData(7, "D16, K19", "data Counter(int Count) {\n    pub mut void Increment() {\n        Count = Count + 1\n    }\n}\n\nprint(Counter.Increment)")]
    public void A_part_of_a_data_body_the_checker_does_not_read_is_not_supported_at_its_line(int line, string rule, string program)
    {
        // D16: what a body holds beside its methods and fields, a method or a field with what this build does not read, and a body it does
        // not read; section 14 leaves open a property, `Equals` and `GetHashCode`, and a `mut` method on an item of a list (question 1b);
        // a `static` method (question 3), a field of a type without a primary constructor, a `static` field, an `internal` one, one without
        // a written type, a constructor, `prot`, a method's own type parameters, a `mut` `Text`, the body of a generic type, a member read
        // through the type's name and a method named without a call are what this build does not read; such a field without `=` is `not
        // supported` too, before `field-unassigned`
        NotSupportedAt(line, rule, program);
    }

    [Fact]
    public void A_field_of_a_data_body_is_given_by_its_initializer_alone_which_reads_the_fields_above_it()
    {
        // D16 (§4, the owner, 2026-11-12, B1, B2, B7, B10 of issue 455, comment 6819137865, and the `with` of comment 6821275386): a field
        // of the body has an initializer, which reads the primary fields and the fields of the body above it and no field below it, no
        // method and no `this` (V10, as K7); one named like a field above it, or a method named like it, is `redeclared` (V9); `with`
        // names none of them, and one without `mut` is assigned by nothing, through a `mut` variable and in a `mut` method too, where one
        // with `mut` is; one without `pub` is read and assigned inside its type alone (F9), and its assignment outside the type is
        // `not-visible` where it has no `mut` too, its access read first (line 17, the order D16 assumes)
        const string order = "data Order(int Price, int Count) {\n    pub int Total = Price * Count\n    int Twice = Total * 2\n    pub mut int Seen = 0\n\n    pub int Get() => Twice\n\n    pub mut void Look() {\n        Seen = Seen + Twice\n    }\n}\n\n";
        Assert.Empty(Errors(order + "mut o = Order(3, 2)\no.Look()\no.Seen = 4\nprint(o.Total + o.Get() + o.Seen)\nprint(o with { Price = 1 })\n"));
        Assert.Equal([(ErrorIds.FieldUnassigned, 2)], Errors("data P(int A) {\n    pub int B\n}\n\nprint(P(1))\n"));
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.Redeclared, 4)], Errors("data P(int A) {\n    pub int A = 1\n    pub int B = A\n    pub int B() => 2\n}\n\nprint(P(1))\n"));

        // a lambda's parameter, a local of a lambda's block declared with its type and an arm's binding inside an initializer, named like a
        // field above it, are `redeclared` (V9), as inside a method, so that no name in an initializer that names a field above it binds
        // anything else, and the copy of the initializer, which reads each such name as the field, meets none; the same names not taken are
        // the control; and `B = 1` in a lambda's block there, the form that in a lambda of a method assigns the field, assigns it here too,
        // a change of the lambda's copy of `this`: `capture-assign` in both (F11, K7, D16)
        const string shadows = "data P(int A, List<int | string> Xs) {\n    pub int B = A * 2\n    pub int C = Xs.Where(A => true).Count\n    pub int D = Xs.Where(x => {\n        int B = 1\n        return B > 0\n    }).Count\n    pub int E = Xs.Where(x => {\n        match x {\n            int B => return B > 1\n            string s => return false\n        }\n    }).Count\n}\n\nprint(P(1, [1, \"a\"]))\n";
        Assert.Equal([(ErrorIds.Redeclared, 3), (ErrorIds.Redeclared, 5), (ErrorIds.Redeclared, 10)], Errors(shadows));
        var unshadowed = shadows.Replace("Where(A =>", "Where(a =>").Replace("int B => return B", "int n => return n");
        Assert.Empty(Errors(unshadowed.Replace("        int B = 1\n        return B", "        int b = 1\n        return b")));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors(unshadowed.Replace("        int B = 1\n", "        B = 1\n")));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors("data P(int A, List<int> Xs) {\n    pub int B = A\n\n    pub int Get() => Xs.Where(x => {\n        B = 1\n        return true\n    }).Count\n}\n\nprint(P(1, []).Get())\n"));
        Assert.Equal([(ErrorIds.UnknownName, 2), (ErrorIds.UnknownName, 3), (ErrorIds.UnknownName, 4)], Errors("data P(int A) {\n    pub int B = C + A\n    pub int C = this.A\n    pub int D = Get()\n\n    pub int Get() => A\n}\n\nprint(P(1))\n"));
        Assert.Equal([(ErrorIds.AssignImmutable, 14), (ErrorIds.AssignImmutable, 15), (ErrorIds.NotVisible, 16), (ErrorIds.NotVisible, 17)], Errors(order + "mut o = Order(3, 2)\no = o with { Total = 1 }\no.Total = 5\nprint(o.Twice)\no.Twice = 1\n"));
        Assert.Equal([(ErrorIds.AssignImmutable, 3)], Errors("data P(int A) {\n    pub mut void Set() {\n        B = 2\n    }\n\n    pub int B = A\n}\n\nmut p = P(1)\np.Set()\nprint(p)\n"));
        Assert.Empty(Errors("data P(int A) {\n    pub mut void Set() {\n        B = 2\n    }\n\n    pub mut int B = A\n}\n\nmut p = P(1)\np.Set()\nprint(p)\n"));
    }

    [Fact]
    public void A_data_body_under_inheritance_is_checked_as_a_class_body_its_override_as_mut_as_what_it_overrides()
    {
        // D16 (§4, the owner, 2026-11-12, issue 455, comment 6819137865, H1 (a), and H4 at its default): an `override` is `mut` exactly
        // when the method it overrides is, else `override-mut`, either way round; the rest as a class's (K7): a method with the name and
        // the parameter types of a base's `pub` one and no `override` is `hides-member`, an `override` of a method neither `virtual` nor
        // `override` is `override-without-virtual`, as is an `override` in a type without a base, with a type derived from it or without
        // one, another return type `override-return-type`; a private member of a base's body is visible to the base alone (F9), and a
        // member of the derived type's body may take the name of a private method of a base's body, which it does not see, and a method of
        // it the name of a private field of a base's body, whose receiver a call holds as any method's (§4, the owner, 2026-11-13, pull
        // request 521, comment 6847934004, "Allow, as C#"); an initializer
        // of a derived type's body reads the fields of every primary constructor and its own body's above it, and a base's field of the
        // body, computed after it in a class's order, is no name there (V10); a field of the derived type's body named like a field of a
        // base or a `pub` method of a base's body, a method of it named like a field of a base that it sees, and a field of its primary
        // constructor named like a base's field of the body, a private one among them, or a `pub` method of a base's body, are
        // `redeclared` (V9). The base and the control derive and
        // override as the rules let them, with no error.
        const string a = "data A(int X) {\n    pub int P = X * 2\n    int Hidden = 1\n\n    pub virtual mut void Bump() {\n        X = X + 1\n    }\n\n    pub virtual int Get() => X\n\n    pub int Plain() => X\n\n    pub int Shown() => Own() + Hidden\n\n    int Own() => 1\n}\n\n";
        const string tail = "}\n\nprint(B(1, 2))\n";
        Assert.Empty(Errors(a + "data B(int Y) : A {\n    pub int Q = X + Y\n\n    pub override mut void Bump() {\n        Y = Y + 1\n    }\n\n    pub override int Get() => Y + P\n}\n\nmut b = B(1, 2)\nb.Bump()\nprint(b.Get() + b.Plain() + b.Shown() + b.Q)\n"));
        Assert.Equal([(ErrorIds.OverrideMut, 19)], Errors(a + "data B(int Y) : A {\n    pub override void Bump() {\n        print(Y)\n    }\n" + tail));
        Assert.Equal([(ErrorIds.OverrideMut, 19)], Errors(a + "data B(int Y) : A {\n    pub override mut int Get() => Y\n" + tail));
        Assert.Equal([(ErrorIds.HidesMember, 19)], Errors(a + "data B(int Y) : A {\n    pub int Get() => Y\n" + tail));
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 19)], Errors(a + "data B(int Y) : A {\n    pub override int Plain() => Y\n" + tail));
        Assert.Equal([(ErrorIds.OverrideReturnType, 19)], Errors(a + "data B(int Y) : A {\n    pub override string Get() => \"y\"\n" + tail));
        Assert.Equal([(ErrorIds.NotVisible, 19)], Errors(a + "data B(int Y) : A {\n    pub int Peek() => Hidden\n" + tail));
        Assert.Equal([(ErrorIds.NotVisible, 19)], Errors(a + "data B(int Y) : A {\n    pub int Peek() => Own()\n" + tail));
        Assert.Equal([(ErrorIds.UnknownName, 19)], Errors(a + "data B(int Y) : A {\n    pub int Q = P + Y\n" + tail));
        Assert.Equal([(ErrorIds.Redeclared, 19)], Errors(a + "data B(int Y) : A {\n    pub int Get = 1\n" + tail));
        Assert.Equal([(ErrorIds.Redeclared, 19)], Errors(a + "data B(int Y) : A {\n    pub int P() => Y\n" + tail));
        Assert.Equal([(ErrorIds.Redeclared, 18)], Errors(a + "data B(int P) : A\n\nprint(B(1, 2))\n"));
        Assert.Empty(Errors(a + "data B(int Y) : A {\n    pub int Own = Y\n\n    pub int Next() => Own + 1\n" + tail));
        Assert.Equal([(ErrorIds.Redeclared, 19)], Errors(a + "data B(int Y) : A {\n    pub int Plain = Y\n" + tail));
        Assert.Equal([(ErrorIds.Redeclared, 18)], Errors(a + "data B(int Plain) : A\n\nprint(B(1, 2))\n"));
        Assert.Empty(Errors(a + "data B(int Own) : A\n\nprint(B(1, 2))\n"));
        Assert.Empty(Errors(a + "data B(int Y) : A {\n    pub int Hidden() => Y\n\n    pub int Twice() => Hidden() * 2\n}\n\nb = B(1, 2)\nprint(b.Hidden() + b.Twice() + b.Shown())\n"));
        Assert.Equal([(ErrorIds.Redeclared, 19)], Errors(a + "data B(int Y) : A {\n    pub int Hidden = Y\n" + tail));
        Assert.Equal([(ErrorIds.Redeclared, 18)], Errors(a + "data B(int Hidden) : A\n\nprint(B(1, 2))\n"));
        const string held = "data B(List<int> L) : A {\n    pub int NAME(int n) => L.Count + n\n}\n\nint Reset(mut B q) {\n    q = B(1, List<int>())\n    return 0\n}\n\nmut b = B(1, List<int>())\nprint(b.NAME(Reset(mut b)))\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 28)], Errors(a + held.Replace("NAME", "Peek")));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 28)], Errors(a + held.Replace("NAME", "Hidden")));

        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 2)], Errors("data R(int X) {\n    pub override int Get() => X\n}\n\ndata S(int Y) : R\n\nprint(S(1, 2).Get())\n"));
        Assert.Equal([(ErrorIds.OverrideWithoutVirtual, 2)], Errors("data R(int X) {\n    pub override int Get() => X\n}\n\nprint(R(1).Get())\n"));
        Assert.Empty(Errors("data R(int X) {\n    pub virtual int Get() => X\n}\n\ndata S(int Y) : R {\n    pub override int Get() => Y\n}\n\nprint(S(1, 2).Get())\n"));
        Assert.Empty(Errors("data R(int X) {\n    pub virtual int Get() => X\n}\n\nprint(R(1).Get())\n"));
    }

    [Fact]
    public void A_call_of_a_method_the_checker_refused_is_not_supported_at_the_call_too()
    {
        // D16, E1: the call reports `not supported` where the declaration did, and no error
        var lines = NotSupported("data D(int X) {\n    pub bool Equals(D other) => true\n}\n\nprint(D(1).Equals(D(1)))").Select(d => d.Split(':')[0]);
        Assert.Equal(["2", "5"], lines);

        // a `static` method, called after the type's name (K19)
        Assert.Equal(["2", "5"], NotSupported("data Counter(int Count) {\n    pub static Counter Zero() => Counter(0)\n}\n\nprint(Counter.Zero().Count)").Select(d => d.Split(':')[0]));
    }

    [Fact]
    public void A_member_no_body_declares_after_the_name_of_a_data_type_is_unknown_as_after_one_without_a_body()
    {
        // D1, V10, D16: after the name of a data type, a name its body does not declare is `unknown-name`, read or called, as after the
        // name of a type without a body; a name the body declares is `not supported` (K19, the theory above)
        const string types = "data Counter(int N) {\n    pub int Get() => N\n}\n\ndata Plain(int N)\n\n";
        Assert.Equal([(ErrorIds.UnknownName, 7), (ErrorIds.UnknownName, 8), (ErrorIds.UnknownName, 9), (ErrorIds.UnknownName, 10)], Errors(types + "print(Plain.Missing())\nprint(Counter.Missing())\nprint(Plain.Missing)\nprint(Counter.Missing)\n"));
        NotSupportedAt(7, "D16, K19", types + "print(Counter.Get())\n");
    }

    [Fact]
    public void A_lambda_in_the_expression_body_of_a_method_is_read_as_one_in_its_block_body()
    {
        // F11, D16: a lambda that assigns a field of the value is `capture-assign` whether the method's body is an expression or a block
        const string run = "void Run(() => void f) {\n    f()\n}\n\n";
        Assert.Equal([(ErrorIds.CaptureAssign, 7), (ErrorIds.CaptureAssign, 12)], Errors(run + "data C(int Count) {\n    pub mut void Set(int v) => Run(() => {\n        Count = v\n    })\n\n    pub mut void SetBlock(int v) {\n        Run(() => {\n            Count = v\n        })\n    }\n}\n\nmut c = C(0)\nc.Set(1)\nc.SetBlock(2)\nprint(c.Count)\n"));
        Assert.Empty(Errors(run + "data C(int Count) {\n    pub void Show(int v) => Run(() => {\n        print(Count + v)\n    })\n}\n\nC(0).Show(1)\n"));
    }

    [Fact]
    public void A_path_from_the_value_a_method_without_mut_was_called_on_counts_as_that_value()
    {
        // M5, M6, M7, D16 (assumed, the readings of issue 39's section on pull request 456): in a method without `mut`, an assignment
        // into a path of fields from its value is `assign-immutable`, and a `mut` method called on such a path, a field passed as `mut`
        // and a `mut` method of its own type called by its name alone are `mut-required`; in a `mut` method each of them is read
        const string types = "data In(int Count) {\n    pub mut void Inc() {\n        Count = Count + 1\n    }\n}\n\nvoid Bump(mut int n) {\n    n = n + 1\n}\n\n";
        const string methods = "data Out(In Inner, int N) {\n    pub void A() {\n        Inner.Count = 1\n    }\n\n    pub void B() {\n        Inner.Inc()\n    }\n\n    pub void C() {\n        Bump(mut N)\n    }\n\n    pub mut void Up() {\n        N = N + 1\n    }\n\n    pub void D() {\n        Up()\n    }\n}\n\nprint(Out(In(0), 0).N)\n";
        Assert.Equal([(ErrorIds.AssignImmutable, 13), (ErrorIds.MutRequired, 17), (ErrorIds.MutRequired, 21), (ErrorIds.MutRequired, 29)], Errors(types + methods));
        Assert.Empty(Errors(types + methods.Replace("pub void", "pub mut void")));
    }

    [Fact]
    public void A_method_of_a_data_body_without_a_body_is_syntax_as_one_of_a_class_body_is()
    {
        // D16, K7, F2: a body lists methods with their bodies, as a class's does; a call of such a method, and its name without a call,
        // carry no further diagnostic (E1)
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("data D(int X) {\n    pub int Get()\n}\n\nprint(D(1).X)\n"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("data D(int X) {\n    pub int Get()\n}\n\nprint(D(1).Get())\nprint(D(1).Get)\n"));
    }

    [Fact]
    public void A_method_of_a_data_type_changes_its_value_when_it_is_mut_and_its_value_is_reachable_through_a_mut_variable()
    {
        // M5, M6, D16: a method without `mut` assigns no field and calls no `mut` method on its value, and a `mut` one is called on a
        // `mut` variable, a path of data fields from one or a `mut` field of an instance (K2, which the fenced program of `ListTests`
        // calls), and on nothing else (the product pass of issue 455, questions 1 and 2, at their defaults); a body that keeps to that on
        // a `mut` variable and a path reports nothing
        const string counter = "data Counter(int Count) {\n    pub void Reset() {\n        Count = 0\n    }\n\n    pub void Again() {\n        Increment()\n    }\n\n    pub mut void Increment() {\n        Count = Count + 1\n    }\n}\n";
        const string fine = "data Counter(int Count) {\n    pub mut void Twice() {\n        Increment()\n        this.Increment()\n    }\n\n    pub mut void Increment() {\n        Count = Count + 1\n    }\n}\n";
        Assert.Equal([(ErrorIds.AssignImmutable, 3), (ErrorIds.MutRequired, 7), (ErrorIds.MutRequired, 16), (ErrorIds.MutRequired, 17)], Errors(counter + "\nc = Counter(0)\nc.Increment()\nCounter(1).Increment()\n"));
        Assert.Empty(Errors(fine + "data Outer(Counter C)\n\nmut c = Counter(0)\nc.Twice()\nmut o = Outer(c)\no.C.Increment()\nprint(c.Count + o.C.Count)\n"));
    }

    [Fact]
    public void A_method_or_the_text_of_a_data_type_without_pub_is_visible_inside_its_type_alone()
    {
        // F9, A9, A15, D16: a method without `pub` is called inside its type, and is `not-visible` outside it; a `Text()` without `pub`
        // is `not-visible` wherever `print` or an interpolation takes it, inside its type too, as a class's (the product pass of issue
        // 455, question 7)
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("data P(int X) {\n    int Hidden() => X\n    pub int Shown() => Hidden()\n}\n\nprint(P(1).Hidden())\nprint(P(1).Shown())\n"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("data P(int X) {\n    string Text() => \"p\"\n}\n\nprint(P(1))\n"));
        Assert.Equal([(ErrorIds.NotVisible, 3)], Errors("data P(int X) {\n    string Text() => \"p\"\n    pub string Show() => \"{this}\"\n}\n\nprint(P(1).Show())\n"));
        Assert.Empty(Errors("data P(int X) {\n    pub string Text() => \"p\"\n}\n\nprint(\"{P(1)}\")\n"));

        // A5, D16: the text its body declares stands for A3's, so a field of a type that has no text takes none from it
        Assert.Empty(Errors("class K(int X)\ndata F(K Item) {\n    pub string Text() => \"f\"\n}\n\nprint(F(K(1)))\n"));
    }

    [Fact]
    public void String_join_over_a_text_without_pub_is_not_visible_as_print_of_it_is()
    {
        // X6 with A9 and A15 (the owner, 2026-11-11, "(a) Join refuses it", issue 455, comment 6790380573): `string.Join` over items
        // whose `Text()` has no `pub` is `not-visible` at the call, for a data type and a class, with either separator, for an item
        // that holds such a value, and inside the type too, as `print` of them is; with `pub` the same calls are clean
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("data P(int X) {\n    string Text() => \"p\"\n}\n\nprint(string.Join(\", \", [P(1)]))\n"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("class P(int X) {\n    string Text() => \"p\"\n}\n\nprint(string.Join('/', [P(1)]))\n"));
        Assert.Equal([(ErrorIds.NotVisible, 5)], Errors("data P(int X) {\n    string Text() => \"p\"\n}\n\nprint(string.Join(\", \", [[P(1)]]))\n"));
        Assert.Equal([(ErrorIds.NotVisible, 3)], Errors("data P(int X) {\n    string Text() => \"p\"\n    pub string All(List<P> ps) => string.Join(\", \", ps)\n}\n\nprint(P(1).All([P(2)]))\n"));
        Assert.Empty(Errors("data P(int X) {\n    pub string Text() => \"p\"\n}\n\nprint(string.Join(\", \", [P(1)]))\n"));
        Assert.Empty(Errors("class P(int X) {\n    pub string Text() => \"p\"\n}\n\nprint(string.Join('/', [P(1)]))\n"));
    }

    [Fact]
    public void A_method_named_like_a_field_and_a_name_a_method_declares_like_a_member_are_redeclared()
    {
        // V9, D16: a method takes no name of a field of its type, and inside a method a parameter and a variable take no name of a
        // member, as in a class's method (the product pass of issue 455, question 9)
        Assert.Equal([(ErrorIds.Redeclared, 2), (ErrorIds.Redeclared, 3), (ErrorIds.Redeclared, 5)], Errors("data P(int X) {\n    pub int X() => 1\n    pub int Y(int X) => 2\n    pub int Z() {\n        int X = 2\n        return 3\n    }\n}\n\nprint(1)\n"));
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("data P(int X) {\n    pub int Y() => 1\n    pub int Z() {\n        int Y = 2\n        return 3\n    }\n}\n\nprint(1)\n"));

        // V9, E1: a type that is `redeclared` declares no method of its body, which would read another type's value as its own
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data File(int X) {\n    pub int Get() => X\n}\n"));
    }

    [Fact]
    public void A_mut_method_of_a_data_type_changes_its_value_while_its_arguments_hold_what_they_read()
    {
        // M7, D16: the receiver of a `mut` method of a data type changes while the call holds its arguments, as an argument after
        // `mut` does, so a string read from it is `changed-while-held`, and a number, which is copied, is not
        const string named = "data C(string Name, int N) {\n    pub mut void Set(string n) {\n        Name = n\n    }\n\n    pub mut void Count(int n) {\n        N = n\n    }\n}\n\nmut c = C(\"a\", 1)\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 12)], Errors(named + "c.Set(c.Name)\nc.Count(c.N)\nprint(c.Name)\n"));

        // M7, D16: a receiver without `mut` is held while its call runs, read from a variable or from an item of a list, so a `mut`
        // method on it among the arguments, or a `mut` argument that changes its list, is `changed-while-held`; the same calls with that
        // argument read on a line before report nothing
        const string shown = "data C(string Name) {\n    pub string Show(string s) => \"{Name}/{s}\"\n\n    pub mut string Renamed() {\n        Name = \"new\"\n        return \"r\"\n    }\n}\n\nmut c = C(\"old\")\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(shown + "print(c.Show(c.Renamed()))\n"));
        Assert.Empty(Errors(shown + "r = c.Renamed()\nprint(c.Show(r))\n"));
        const string cleared = "data D(string S) {\n    pub string Show(int n) => \"{S}{n}\"\n}\n\nint Clear(mut List<D> ys) {\n    ys = []\n    return 1\n}\n\nmut xs = [D(\"a\")]\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors(cleared + "print(xs[0].Show(Clear(mut xs)))\n"));
        Assert.Empty(Errors(cleared + "k = Clear(mut xs)\nprint(k)\nxs.Add(D(\"b\"))\nprint(xs[0].Show(k))\n"));
    }

    [Fact]
    public void The_searches_of_a_string_and_the_members_of_a_list_of_x9_take_their_forms_and_their_types()
    {
        // X1: a `bool`, or the position as an `int?`, of a `string` or of a `char`; X9: an item or a run, the literal widened to the one
        // form it fits (F14), and `AddRange` of the list itself, which stores its argument before the list changes, as `Add` does (M7)
        Assert.Equal("bool", TypeOf("s = \"ab\"\nc = s.Contains('a')\nprint(c)", "c"));
        Assert.Equal("int?", TypeOf("s = \"ab\"\np = s.IndexOf(\"b\")\nprint(p)", "p"));
        Assert.Equal("int?", TypeOf("xs = [[1], [2]]\np = xs.IndexOf([2])\nprint(p)", "p"));
        Assert.Equal("int?", TypeOf("List<long> xs = [1]\np = xs.IndexOf(1)\nprint(p)", "p"));
        Assert.Empty(Errors("mut xs = [1]\nxs.AddRange(xs)\nxs.Reverse()\nprint(xs)"));

        // F13: a call that fits neither form is `argument-mismatch`, with a line for each form as a declaration would write it
        var (diagnostics, _) = Check("s = \"ab\"\nprint(s.Contains(5))");
        Assert.Equal(
            "the call fits none of the forms of `Contains` (F13):\n"
                + "  `bool Contains(string value)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `string` is required: a value of another type (T1)\n"
                + "  `bool Contains(char value)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `char` is required: a value of another type (T1)",
            Assert.Single(diagnostics.Items).Message);

        // F14: `IndexOf` has two forms, so a literal keeps its own type, `int`, which fits no form of a list of bytes; a `byte` fits
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("b = \"ab\".Bytes\nprint(b.IndexOf(97))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.IndexOf('a'))")); // a `char` is no `int`
        Assert.Empty(Errors("b = \"ab\".Bytes\nprint(b.IndexOf(byte(97)))"));

        // M11 and E1: `[]` against a list of lists, where no one list type stands, is its own `cannot-infer`, and nothing is picked
        Assert.Equal([(ErrorIds.CannotInfer, 2)], Errors("grid = [[1]]\nprint(grid.IndexOf([]))"));

        // M9: items of a type `==` does not take
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("mut fs = List<() => int>()\nfs.Add(() => 1)\nprint(fs.IndexOf(() => 1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("ms = List<Map<string, int>>()\nprint(ms.IndexOf(Map<string, int>()))"));

        // an argument of the wrong type or count, type arguments, and a receiver that is not `mut` (M5)
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [1]\nxs.AddRange(1)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.Reverse(1)"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("xs = [1]\nprint(xs.IndexOf<int>(1))"));
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("xs = [1]\nxs.Reverse()"));

        // M7: an argument that changes the string or the list the search holds
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("string G(mut string t) {\n    t = \"c\"\n    return \"a\"\n}\n\nmut s = \"ab\"\nprint(s.Contains(G(mut s)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("int F(mut List<int> ys) {\n    ys.Add(1)\n    return 1\n}\n\nmut xs = [1]\nprint(xs.IndexOf(F(mut xs)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("List<int> G(mut List<int> ys) {\n    ys.Add(1)\n    return [1]\n}\n\nmut xs = [1]\nxs.AddRange(G(mut xs))"));

        // the parameters take C#'s names, as `Add`'s does
        Assert.Empty(Errors("s = \"ab\"\nprint(s.Contains(value: \"a\"))\nxs = [1]\nprint(xs.IndexOf(item: 1))\nmut ys = [1]\nys.AddRange(collection: xs)\nprint(ys)"));
    }

    [Fact]
    public void The_trims_splits_replaces_joins_and_ascii_cases_of_x3_to_x6_take_their_forms_and_their_types()
    {
        // X3 to X6: a string, or a list of strings for `Split`, of a `string` or of a `char` where a member takes either; `string.Join` of a
        // list of any item type that has a text
        Assert.Equal("string", TypeOf("s = \" a \"\nt = s.Trim()\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("s = \"xax\"\nt = s.Trim('x')\nprint(t)", "t"));
        Assert.Equal("List<string>", TypeOf("s = \"a,b\"\nt = s.Split(',')\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("s = \"ab\"\nt = s.Replace('a', \"c\")\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("s = \"ab\"\nt = s.Replace('a', 'c')\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("s = \"ab\"\nt = s.ToUpper()\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("s = \"xa\"\nt = s.TrimStart('x')\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("s = \"ax\"\nt = s.TrimEnd('x')\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("t = string.Join(',', [1, 2])\nprint(t)", "t"));
        Assert.Equal("string", TypeOf("t = string.Join(\"-\", [1.5, 2.5])\nprint(t)", "t"));
        Assert.Empty(Errors("s = \" aB \"\nprint(s.TrimStart())\nprint(s.TrimEnd())\nprint(s.TrimAscii())\nprint(s.TrimStartAscii())\nprint(s.TrimEndAscii())\nprint(s.ToLower())\nprint(s.ToUpper())\nprint(s.ToLowerAscii())\nprint(s.ToUpperAscii())\nprint(s.Split(\"a\"))\nprint(s.Replace(\"a\", \"b\"))"));
        Assert.Empty(Errors("data P(int X)\nint? n = null\nprint(string.Join(\", \", [P(1)]))\nprint(string.Join(\", \", [n]))\nprint(string.Join(\", \", [[\"a\"]]))\nprint(string.Join(\", \", List<string>()))"));

        // F13: a call that fits no form of a member of two is `argument-mismatch`, with a line for each form as a declaration would write it
        var (diagnostics, _) = Check("s = \"ab\"\nprint(s.Split(5))");
        Assert.Equal(
            "the call fits none of the forms of `Split` (F13):\n"
                + "  `List<string> Split(string separator)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `string` is required: a value of another type (T1)\n"
                + "  `List<string> Split(char separator)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `char` is required: a value of another type (T1)",
            Assert.Single(diagnostics.Items).Message);
        (diagnostics, _) = Check("s = \"ab\"\nprint(s.Trim(5))");
        Assert.Equal(
            "the call fits none of the forms of `Trim` (F13):\n"
                + "  `string Trim()`: the call passes 1 argument to 0 parameters (D11)\n"
                + "  `string Trim(char trimChar)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `char` is required: a value of another type (T1)",
            Assert.Single(diagnostics.Items).Message);
        (diagnostics, _) = Check("s = \"ab\"\nprint(s.Split(\"a\", \"b\"))");
        Assert.Contains("the call passes 2 arguments to 1 parameter (D11)", Assert.Single(diagnostics.Items).Message); // each count picks its noun
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.Trim('a', 'b'))"));

        // X5's three forms of `Replace` replace no `string` by a `char`, since the record names no such form (section 12); the
        // ASCII trims and the changes of case take no argument
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.Replace(\"a\", 'b'))"));
        (diagnostics, _) = Check("s = \"ab\"\nprint(s.Replace(1, 2))");
        Assert.Equal(
            "the call fits none of the forms of `Replace` (F13):\n"
                + "  `string Replace(string oldValue, string newValue)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `string` is required: a value of another type (T1)\n"
                + "  `string Replace(char oldChar, string newValue)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `char` is required: a value of another type (T1)\n"
                + "  `string Replace(char oldChar, char newChar)`: argument 1 is an `int`, the literal's own type for the pick (F14), where a `char` is required: a value of another type (T1)",
            Assert.Single(diagnostics.Items).Message);
        Assert.Empty(Errors("s = \"ab\"\nprint(s.Replace(\"a\", \"b\"))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.TrimEnd(5))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.TrimStartAscii('a'))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.ToLowerAscii(1))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.ToUpper(1))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"ab\"\nprint(s.ToUpperAscii(\"x\"))"));

        // X6: two forms, `Join<T>(string separator, List<T> values)` and `Join<T>(char separator, List<T> values)`; values that are no
        // list give `T` nothing to infer from in either form (T27), so the call fits neither, `argument-mismatch` (F13), as a separator
        // that is neither a `string` nor a `char`, and each form's line names the argument that gives `T` nothing; `[]` fits a form and
        // gives it no item type, `cannot-infer` (M11); items without a text are `no-text` (A4, A7)
        (diagnostics, _) = Check("print(string.Join(\", \", 5))");
        Assert.Equal(
            "the call fits none of the forms of `Join` (F13):\n"
                + "  `string Join<T>(string separator, List<T> values)`: its type arguments are neither written nor inferable from the arguments: argument 2 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)\n"
                + "  `string Join<T>(char separator, List<T> values)`: its type arguments are neither written nor inferable from the arguments: argument 2 is an `int` where a `List<T>` is required, and gives `T` nothing (T27)",
            Assert.Single(diagnostics.Items).Message);
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("print(string.Join(',', 5))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("print(string.Join(1, [\"a\"]))"));
        Assert.Equal([(ErrorIds.NoText, 2)], Errors("fs = List<() => int>()\nprint(string.Join(\", \", fs))"));
        Assert.Equal([(ErrorIds.CannotInfer, 1)], Errors("print(string.Join(\", \", []))"));
        Assert.Equal([(ErrorIds.CannotInfer, 1)], Errors("print(string.Join(',', []))"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(string.Join<int>(\", \", [1]))"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("s = \"ab\"\nprint(s.Trim<int>())"));

        // M7: an argument that changes the string a member holds, or a string an argument before it holds
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("string G(mut string t) {\n    t = \"c\"\n    return \"a\"\n}\n\nmut s = \"ab\"\nprint(s.Replace(G(mut s), \"x\"))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 8)], Errors("string G(mut string t) {\n    t = \"c\"\n    return \"a\"\n}\n\ns = \"ab\"\nmut o = \"a\"\nprint(s.Replace(o, G(mut o)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("string G(mut string t) {\n    t = \"c\"\n    return \",\"\n}\n\nmut s = \"a,b\"\nprint(s.Split(G(mut s)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("char H(mut string t) {\n    t = \"c\"\n    return 'a'\n}\n\nmut s = \"aba\"\nprint(s.Trim(H(mut s)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("char H(mut string t) {\n    t = \"c\"\n    return 'a'\n}\n\nmut s = \"aba\"\nprint(s.TrimStart(H(mut s)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("char H(mut string t) {\n    t = \"c\"\n    return 'a'\n}\n\nmut s = \"aba\"\nprint(s.TrimEnd(H(mut s)))"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("List<string> F(mut string t) {\n    t = \"c\"\n    return [\"a\", \"b\"]\n}\n\nmut o = \",\"\nprint(string.Join(o, F(mut o)))"));
        Assert.Empty(Errors("List<string> F(mut List<string> t) {\n    t.Add(\"c\")\n    return t\n}\n\nmut xs = [\"a\"]\nprint(string.Join(\",\", F(mut xs)))\nprint(xs)"));

        // the parameters take C#'s names
        Assert.Empty(Errors("s = \"a,b\"\nprint(s.Split(separator: \",\"))\nprint(s.Replace(newValue: \"c\", oldValue: \"a\"))\nprint(s.Trim(trimChar: 'a'))\nprint(string.Join(values: [1], separator: \"-\"))\nprint(s.Replace(newChar: 'b', oldChar: 'a'))\nprint(s.TrimEnd(trimChar: 'b'))\nprint(string.Join(separator: ',', values: [1]))"));
    }

    [Fact]
    public void A_cut_a_parse_and_a_decode_take_their_types_and_csharps_names()
    {
        // X2: `Substring` of two `int`s, a `string`, the one form the record names; X7: a number type's `Parse`, the number or the case
        // `ParseError`; H7: `Hex.Decode`, `Bytes` or the case `HexError`; the parameters take C#'s names
        Assert.Empty(Errors("s = \"hello\"\nstring t = s.Substring(1, 2)\nprint(t)"));
        Assert.Empty(Errors("long | ParseError a = long.Parse(\"1\")\nbyte | ParseError b = byte.Parse(\"1\")\nprint(a)\nprint(b)"));
        Assert.Empty(Errors("double | ParseError d = double.Parse(\"1.5\")\nfloat | ParseError f = float.Parse(s: \"1\")\ndecimal | ParseError m = decimal.Parse(\"2.50\")\nprint(d)\nprint(f)\nprint(m)"));
        Assert.Empty(Errors("Bytes | HexError h = Hex.Decode(\"ab\")\nprint(h)"));
        Assert.Empty(Errors("s = \"hello\"\nprint(s.Substring(length: 2, startIndex: 1))\nint | ParseError a = int.Parse(s: \"1\")\nBytes | HexError h = Hex.Decode(s: \"ab\")\nprint(a)\nprint(h)"));

        // O2, O3, O9: a parse and a decode a function's type lists unwrap, and their error leaves it; at the top level it has no caller
        Assert.Empty(Errors("long | ParseError Twice(string s) {\n    return long.Parse(s) * 2\n}\n\nBytes | HexError Key(string s) {\n    return Hex.Decode(s)\n}\n\nmatch Twice(\"2\") {\n    long n => print(n)\n    ParseError e => print(e)\n}\nmatch Key(\"ab\") {\n    Bytes b => print(b)\n    HexError e => print(e)\n}"));
        Assert.Equal([(ErrorIds.UnlistedCase, 1), (ErrorIds.UnlistedCase, 2), (ErrorIds.UnlistedCase, 3)], Errors("print(long.Parse(\"1\"))\nprint(Hex.Decode(\"ab\"))\nprint(decimal.Parse(\"1\"))"));
        Assert.Equal([(ErrorIds.UnlistedCase, 2)], Errors("long Twice(string s) {\n    return long.Parse(s) * 2\n}\n\nprint(Twice(\"2\"))"));
        Assert.Empty(Errors("double | ParseError Half(string s) {\n    return double.Parse(s) / 2.0\n}\n\nfloat | ParseError Twice(string s) {\n    return float.Parse(s) * 2f\n}\n\ndecimal | ParseError Cents(string s) {\n    return decimal.Parse(s) * 100m\n}\n\nmatch Half(\"3\") {\n    double d => print(d)\n    ParseError e => print(e)\n}\nmatch Twice(\"1\") {\n    float f => print(f)\n    ParseError e => print(e)\n}\nmatch Cents(\"0.5\") {\n    decimal m => print(m)\n    ParseError e => print(e)\n}"));
        Assert.Equal([(ErrorIds.UnlistedCase, 2), (ErrorIds.UnlistedCase, 6), (ErrorIds.UnlistedCase, 10)], Errors("double Half(string s) {\n    return double.Parse(s) / 2.0\n}\n\nfloat Twice(string s) {\n    return float.Parse(s) * 2f\n}\n\ndecimal Cents(string s) {\n    return decimal.Parse(s) * 100m\n}\n\nprint(Half(\"3\"))\nprint(Twice(\"1\"))\nprint(Cents(\"0.5\"))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("s = \"hello\"\nprint(s.Substring(1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("s = \"hello\"\nprint(s.Substring(\"a\", 1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print(long.Parse(5))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(Hex.Decode(xs))"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(long.Parse<int>(\"1\"))"));

        // M7: an argument that changes the string `Substring` holds
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors("int G(mut string t) {\n    t = \"c\"\n    return 0\n}\n\nmut s = \"ab\"\nprint(s.Substring(G(mut s), 1))"));
    }

    [Fact]
    public void A_sort_takes_a_mut_list_whose_items_or_keys_less_orders()
    {
        // X8: items and keys `<` orders, and their nullable forms, which X8 sorts null first though `<` takes no nullable operand; the
        // key's type comes from the lambda's body, as C#'s
        // `OrderBy` infers its `TKey` from its `keySelector`, and a function value stands for the key too
        Assert.Empty(Errors("mut xs = [3, 1]\nxs.Sort()\nxs.SortUnstable()\nprint(xs)"));
        Assert.Empty(Errors("mut List<int?> xs = [3, null]\nxs.Sort()\nprint(xs)"));
        Assert.Empty(Errors("enum Level { High = 2, Low = 1 }\nmut xs = [Level.High, Level.Low]\nxs.Sort()\nprint(xs)"));
        Assert.Empty(Errors("mut xs = [\"b\", \"a\"]\nxs.SortBy(s => s.Bytes.Count)\nxs.SortBy(keySelector: s => s)\nxs.SortBy((string s) => double(s.Bytes.Count) / 2.0)\nprint(xs)"));
        Assert.Empty(Errors("key = (string s) => s.Bytes.Count\nmut xs = [\"b\"]\nxs.SortBy(key)\nprint(xs)"));

        // T18 and D20: items or keys `<` does not order, and the values of an enum that numbers none, as `<` on two of them is, their
        // nullable form among them, as items and as keys (section 12)
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [true]\nxs.Sort()"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [[1]]\nxs.SortUnstable()"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy(x => x == 1)"));
        Assert.Equal([(ErrorIds.EnumNumber, 3)], Errors("enum Plan { Free, Pro }\nmut xs = [1]\nxs.SortBy(x => Plan.Free)"));
        Assert.Equal([(ErrorIds.EnumNumber, 3)], Errors("enum Plan { Free, Pro }\nmut List<Plan?> xs = [Plan.Free, null]\nxs.Sort()"));
        Assert.Equal([(ErrorIds.EnumNumber, 7)], Errors("enum Plan { Free, Pro }\nPlan? Pick(int x) {\n    return null\n}\n\nmut xs = [1]\nxs.SortBy(x => Pick(x))"));

        // the key: one argument, `keySelector`, a function of one item that gives a value (section 12, the owner, 2026-10-31, "As the
        // checker does"): a form of the call that fits none, a lambda of no parameter or of two among them, is `argument-mismatch`,
        // and a key of another type, a function value of two parameters, of another parameter type or that gives nothing among them,
        // `type-mismatch`
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy()"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy(x => x, x => -x)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy(key: x => x)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy((a, b) => a)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy(() => 1)"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("mut xs = [1]\nxs.Sort(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy(1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy((string s) => 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("key = (int a, int b) => a\nmut xs = [1]\nxs.SortBy(key)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("mut xs = [1]\nxs.SortBy(x => print(x))"));

        // M5: the list changes, so the variable that holds it is `mut`; M7: a key that reads the list is in use while the sort changes
        // it; F11: a key that changes the list changes a capture, beside reading it
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("xs = [1]\nxs.SortUnstable()"));
        Assert.Equal([(ErrorIds.MutRequired, 2)], Errors("xs = [1]\nxs.SortBy(x => x)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 2)], Errors("mut xs = [1]\nxs.SortBy(x => xs.Count - x)"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 2), (ErrorIds.CaptureAssign, 3)], Errors("mut xs = [1]\nxs.SortBy(x => {\n    xs.Add(1)\n    return x\n})"));
    }

    [Fact]
    public void A_query_of_a_list_takes_a_function_of_one_item_and_gives_a_new_list_or_a_value()
    {
        // X12: the queries beside `Where`, by place and by C#'s parameter names, on a list no `mut` variable holds, since none changes it,
        // a function value standing for a lambda, and a lambda that reads the list it is called on
        Assert.Empty(Errors("xs = [3, 1]\nprint(xs.Select(x => \"{x}\"))\nxs.ForEach(x => print(x))\nprint(xs.Any())\nprint(xs.Any(test: x => x > 1))\nprint(xs.All(x => x > 1))\nprint(xs.Sum())\nprint(xs.Sum(selector: x => double(x)))\nprint(xs.Min())\nprint(xs.Max(x => -x))\nprint(xs.Aggregate((a, b) => a + b))\nprint(xs.Aggregate(seed: \"\", func: (acc, x) => \"{acc}{x}\"))\nprint(xs.Aggregate(func: (acc, x) => acc + long(x), seed: 0L))\nprint(xs.OrderBy(keySelector: x => -x))"));
        Assert.Empty(Errors("f = (int x) => x * 2\nxs = [1]\nprint(xs.Select(f))\nprint(xs.Select(x => xs.Count + x))"));
        Assert.Empty(Errors("mut xs = [1]\nprint(xs.Select(x => xs.Count + x))"));

        // M7: an argument that changes the list a query is called on, read before the argument runs, is `changed-while-held`, as for a
        // search; the function it gives taken on a line before reports nothing (issue 39, comment 7310839439)
        const string picked = "(int) => int Pick(mut List<int> ys) {\n    ys = [0]\n    return x => x + 1\n}\n\nmut xs = [1]\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 7)], Errors(picked + "print(xs.Select(Pick(mut xs)))"));
        Assert.Empty(Errors(picked + "f = Pick(mut xs)\nprint(xs.Select(f))"));

        // the result types: a list of what the selector gives, the item type's sum, `T?` for `Min`, `Max` and the fold with no seed, the
        // seed's type for the fold from it, and the list's own type for `OrderBy`
        Assert.Empty(Errors("List<string> a = [1].Select(x => \"{x}\")\nint? b = [1].Min()\nlong c = [1L].Sum()\nList<int> d = [2, 1].OrderBy(x => x)\nstring e = [1].Aggregate(\"\", (acc, x) => \"{acc}{x}\")\nint? f = [1].Aggregate((p, q) => p + q)\nbool g = [1].Any()\nprint(a)\nprint(b)\nprint(c)\nprint(d)\nprint(e)\nprint(f)\nprint(g)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 1)], Errors("int b = [1].Min()\nprint(b)"));
        Assert.Equal([(ErrorIds.NullableUnchecked, 1)], Errors("int f = [1].Aggregate((p, q) => p + q)\nprint(f)"));

        // a form of the call that fits none is `argument-mismatch`, a lambda of another count of parameters among them, as `SortBy`'s
        // key is (X8)
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Select())"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Select(x => x, x => x))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Select(key: x => x))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Select((a, b) => a))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.OrderBy(selector: x => x))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Any(x => true, x => true))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.All())"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Aggregate())"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Aggregate(0, func: (a, b) => a, 1))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Aggregate(start: 0, func: (a, b) => a))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Aggregate(0, seed: (a, b) => a))"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("xs = [1]\nprint(xs.Select<int>(x => x))"));

        // a function of another type is `type-mismatch`: no function, another parameter type, one that gives nothing, a test that is no
        // `bool`, and a function of the fold that gives another type than the seed's
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Select(1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Select((string s) => 1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Select(x => print(x)))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Any(x => 1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Aggregate(\"\", (acc, x) => x))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Aggregate((a, b) => \"s\"))"));

        // `Sum` adds a number type alone, `Min` and `Max` order a type `Sort` orders (X8) but no nullable one, whose null would not say
        // whether the list was empty, and `OrderBy` sorts by a key `Sort` orders, its nullable form among them
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [\"a\"]\nprint(xs.Sum())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Sum(x => \"a\"))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("List<int?> xs = [1]\nprint(xs.Sum())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("List<int?> xs = [1]\nprint(xs.Min())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Max(x => x == 1))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [[1]]\nprint(xs.Min())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.OrderBy(x => [x]))"));
        Assert.Empty(Errors("int? Pick(int x) {\n    return null\n}\n\nprint([1].OrderBy(x => Pick(x)))"));
    }

    [Fact]
    public void A_fold_with_no_seed_refuses_a_list_of_a_nullable_item_type()
    {
        // X12: `Aggregate(func)` on a list of a nullable item type is `type-mismatch`, by place and by name, as `Min` and `Max` refuse that
        // list, since its null would not say whether the list was empty or the fold gave null (the owner, 2026-12-01, issue 39, comment
        // 7316469315, "Refuse, as Min/Max (Recommended)")
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("List<int?> xs = [1, null]\nprint(xs.Aggregate((a, b) => b))"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("List<int?> xs = [1, null]\nprint(xs.Aggregate(func: (a, b) => b))"));

        // the controls: the fold from a seed takes such a list, and the fold with no seed takes a list of a type that is not nullable
        Assert.Empty(Errors("List<int?> xs = [1, null]\nprint(xs.Aggregate(0, (acc, x) => acc + (x ?? 0)))"));
        Assert.Empty(Errors("List<int> xs = [1, 2]\nprint(xs.Aggregate((a, b) => a + b))"));
    }

    [Fact]
    public void A_member_or_a_function_no_rule_names_is_unknown()
    {
        // V10: a member or a function no rule names, and `Parse` on a type that is no number type
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("s = \"ab\"\nprint(s.Find(\"a\"))"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("xs = [1]\nprint(xs.Extend([2]))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(string.Concat(\"a\"))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(bool.Parse(\"true\"))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(Hex.Read(\"ab\"))"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("m = Map<string, int>()\nprint(m.IndexOf(\"a\"))"));
    }

    [Fact]
    public void A_value_the_checker_could_not_type_carries_no_further_error()
    {
        // E1: one defect, one diagnostic; the fields and members of an instance of a class the checker does not read are its chapter's business; a
        // list, a function or a data type with an error inside it is the error type as a whole, so one unknown element type is one error
        var (diagnostics, _) = Check("class Counter(mut int Count) {\n    pub void Add<T>() {\n        Count = Count + 1\n    }\n}\n\nc = Counter(0)\nc.Count = 2\nc.Add()\nprint(c.Count)");
        Assert.DoesNotContain(diagnostics.Items, d => d.IsError);
        Assert.Single(diagnostics.Items, d => !d.IsError);
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("xs = List<Nope>()\nList<int> ys = xs\nprint(ys.Count)"));
    }

    [Fact]
    public void A_union_stands_where_another_is_required_when_its_first_case_goes_to_the_first_and_each_other_case_to_one_after_the_first()
    {
        // D9 with O1 (the owner, 2026-10-21): `A | B` stands where `A | B | C` is required and not where `B | A` is, as an argument too; the
        // first case goes to the first case and each other case to one after the first, by being that type, widening into it (T8) or deriving from
        // it (D6), so a `long | NotFound` takes an `int | NotFound` and a `User | NotFound` no `User | Admin`, whose `Admin` would become a
        // success; a case after the first that is one of the cases after the first goes there, and no other fit is looked for (the owner,
        // 2026-10-21); one that would otherwise go to two cases after the first is type-mismatch, as a value that would go to two cases is
        // (T8 with D9; the record's reading)
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data A\ndata B\n\nA | B x = B\nB | A y = x\nprint(y)"));
        Clean("data A\ndata B\ndata C\n\nA | B x = B\nA | B | C y = x\nprint(y)");
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors("data A\ndata B\n\nvoid F(B | A v) {\n    print(v)\n}\n\nA | B x = A\nF(x)"));
        Clean("data User(string Name)\ndata Admin(int Level) : User\ndata NotFound\n\nAdmin | NotFound a = NotFound\nUser | NotFound u = a\nprint(u)");
        Clean("data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n    return NotFound\n}\n\nlong | NotFound r = Find(1)\nprint(r)");
        Clean("data User(string Name)\ndata Admin(int Level) : User\ndata NotFound\n\nNotFound | Admin a = NotFound\nNotFound | User u = a\nprint(u)");
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("data User(string Name)\ndata Admin(int Level) : User\ndata NotFound\n\nUser | Admin a = Admin(\"a\", 1)\nUser | NotFound u = a\nprint(u)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("byte b = 1\nint | byte x = b\nint | short | long y = x\nprint(y)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors("data Person(string Name)\ndata User(int Id) : Person\ndata Admin(int Level) : User\ndata NotFound\n\nNotFound | Admin a = NotFound\nNotFound | User | Person u = a\nprint(u)"));
        Clean("short s = 1\nint | short x = s\nint | short | long y = x\nprint(y)"); // a case after the first that is one there is that case (the owner, 2026-10-21)

        // D9 (the owner, 2026-10-21): the order of the cases after the first makes no other type, so `List<A | B | C>` and `List<A | C | B>` are one
        // type, and two functions of one name that take them do not differ (F12); another first case is another type, so `List<A | B>` and
        // `List<B | A>` are two
        Clean("data A\ndata B\ndata C\n\nA | B | C x = B\nA | C | B y = x\nprint(y)");
        Clean("data A\ndata B\ndata C\n\nvoid F(List<A | B | C> xs) {\n    print(xs.Count)\n}\n\nF(List<A | C | B>())");
        Assert.Equal([(ErrorIds.DuplicateFunction, 8)], Errors("data A\ndata B\ndata C\n\nvoid F(A | B | C v) {\n    print(v)\n}\nvoid F(A | C | B v) {\n    print(v)\n}\n\nF(A)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors("data A\ndata B\n\nvoid F(List<A | B> xs) {\n    print(xs.Count)\n}\n\nF(List<B | A>())"));
    }

    [Fact]
    public void A_union_stands_only_where_a_union_is_required()
    {
        // D9: a union is one of its cases only after a match (C4), so a value of one stands where no union is required in no other way, even
        // where every case would: a `byte | short` is no `int`, and a union of two derived types no value of their base (D6)
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("void Show(byte | short v) {\n    int i = v\n    print(i)\n}\n\nbyte b = 1\nShow(b)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors("data User(string Name)\ndata Admin(int Level) : User\ndata Guest(int N) : User\n\nstring NameOf(User u) => u.Name\n\nvoid Show(Admin | Guest v) {\n    print(NameOf(v))\n}\n\nShow(Guest(\"a\", 1))"));
    }

    [Fact]
    public void A_named_union_is_one_type_by_its_name_that_takes_a_value_of_each_of_its_cases()
    {
        // D22, D23 (the owner, 2026-12-03, issue 720, Q1, "Nominal, with methods", and Q4, "Strictly nominal"): a value of a case goes in by
        // D9's rules, and the union goes only where it or a union that lists it is required: `Cat | Dog | Bird` into `Pet`, `Pet` into
        // `Cat | Dog | Bird` or into a case, and one named union into another of the same cases are `type-mismatch`
        const string pets = "data Cat(string Name)\ndata Dog(string Name)\ndata Bird(string Song)\n\nunion Pet(Cat, Dog, Bird)\n\n";
        Clean(pets + "Pet p = Cat(\"Tom\")\nprint(p)");
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(pets + "Cat | Dog | Bird three = Bird(\"la\")\nPet p = three\nprint(p)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(pets + "Pet p = Cat(\"Tom\")\nCat | Dog | Bird three = p\nprint(three)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(pets + "Pet p = Cat(\"Tom\")\nCat c = p\nprint(c)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(pets + "union Kin(Cat, Dog, Bird)\n\nPet p = Cat(\"Tom\")\nKin k = p\nprint(k)"));

        // Q6, "Existing types, as C# 15", and Q7, "One case, Rust's nesting": a union that lists `Pet` takes it whole and a value of its case
        // through it, and a value that would go into two cases is `type-mismatch`, as D9's is (T8 with D9)
        Clean(pets + "data NotFound\n\nPet | NotFound v = Dog(\"Rex\")\nprint(v)");
        Clean(pets + "Pet p = Cat(\"Tom\")\nint | Pet v = p\nprint(v)");
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(pets + "union Small(Cat, Dog)\n\nPet | Small v = Cat(\"Tom\")\nprint(v)"));

        // Q8 of the product pass (assumed): `==` between two `Pet`s compares as D9's unions do, and a `Pet` beside a `Cat` is `type-mismatch`;
        // Q11 (assumed): `Pet?` and `List<Pet>` as of any type (N1, T17)
        Clean(pets + "Pet a = Cat(\"Tom\")\nPet b = Dog(\"Rex\")\nprint(a == b)");
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(pets + "Pet a = Cat(\"Tom\")\nprint(a == Cat(\"Tom\"))"));
        Clean(pets + "Pet? p = null\nList<Pet> all = [Cat(\"Tom\"), Bird(\"la\")]\nprint(p == null)\nprint(all.Count)");
    }

    [Fact]
    public void A_named_union_is_one_value_which_a_call_gives_whole_and_a_case_passed_on_goes_into_it()
    {
        // D23 (the owner, 2026-12-03, issue 720, Q5, "One value"): a call whose result is `Pet` gives it whole, so an `else` after it has no
        // case to take, and a function whose result is `Pet` lists no case a call in it passes on (O3)
        const string pets = "data Cat(string Name)\ndata Dog(string Name)\ndata Bird(string Song)\n\nunion Pet(Cat, Dog, Bird)\n\n";
        Assert.Equal("Pet", TypeOf(pets + "Pet Adopt() => Cat(\"Tom\")\n\nx = Adopt()\nprint(x)", "x"));
        Assert.Equal([(ErrorIds.UnreachableArm, 10)], Errors(pets + "Pet Adopt() => Cat(\"Tom\")\n\nx = Adopt() else {\n    else => Dog(\"Rex\")\n}\nprint(x)"));
        const string passes = "data NotFound\n\nCat | NotFound Find() => NotFound\n\nPet Get() {\n    c = Find()\n    return c\n}\n\nprint(Get())";
        Assert.Equal([(ErrorIds.UnlistedCase, 12)], Errors(pets + passes));

        // comment 7378527000, "One form": a `NotFound` a call inside `Get` passes on goes into `StoreError` without a word, as Rust's `?` with
        // `From`, and the handler matches nested; an arm of a case of `StoreError` over `User | StoreError` is `type-mismatch` (Q7), and the
        // nested `match` covers every case of `StoreError` (O8)
        const string store = "data User(string Name)\ndata NotFound\ndata Rejected(string Why)\n\nunion StoreError(NotFound, Rejected)\n\nUser | NotFound Find(int id) {\n    if id == 1 {\n        return User(\"ann\")\n    }\n    return NotFound\n}\n\nUser | StoreError Get(int id) {\n    u = Find(id)\n    return u\n}\n\n";
        Clean(store + "match Get(2) {\n    User u => print(u.Name)\n    StoreError e => match e {\n        NotFound => print(\"none\")\n        Rejected r => print(r.Why)\n    }\n}");
        Clean(store + "User | StoreError r = Rejected(\"no\")\nprint(r)");
        const string flat = "match Get(2) {\n    User u => print(u.Name)\n    NotFound => print(\"none\")\n    else => print(\"other\")\n}";
        Assert.Equal([(ErrorIds.TypeMismatch, 21)], Errors(store + flat));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 21)], Errors(store + "match Get(2) {\n    User u => print(u.Name)\n    StoreError e => match e {\n        NotFound => print(\"none\")\n    }\n}"));

        // Q9 of the product pass (assumed): a union that lists a named union keeps it as one case, never spread into its cases
        const string animals = "data Cat\ndata Dog\ndata Fish\n\nunion Pet(Cat, Dog)\nunion Animal(Pet, Fish)\n\nAnimal a = Cat\nstring s = match a {\n";
        Clean(animals + "    Pet => \"pet\"\n    Fish => \"fish\"\n}\nprint(s)");
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(animals + "    Cat => \"cat\"\n    else => \"other\"\n}\nprint(s)"));

        // the build's readings (assumed: Q3 of the product pass of issue 39, comment 7394845821): a case goes into a named union a union
        // lists, two levels down too, a case of a union too, and a case listed in the union itself first; that fit ranks with widening, so
        // a case two places take is `type-mismatch` for a value and `unlisted-case` for a case passed on; a written type that names a case
        // of the call beyond the success keeps the call's cases, one it lists only inside a named union going into it
        const string levels = "data Timeout\ndata Lost\ndata NotFound\n\nunion DbError(Timeout, Lost)\nunion StoreError(NotFound, DbError)\n\n";
        Clean(levels + "int | Timeout F() => Timeout\n\nint | StoreError H() {\n    x = F()\n    return x\n}\n\nint | StoreError v = Timeout\nprint(v)\nprint(H() else {\n    StoreError => 0\n})");
        Clean(levels + "int | NotFound F() => NotFound\n\nint | StoreError H() {\n    int | NotFound r = F()\n    return r\n}\n\nprint(H() else {\n    StoreError => 0\n})");
        Clean(levels + "int | NotFound F() => NotFound\n\nint | NotFound | StoreError H() {\n    x = F()\n    return x\n}\n\nprint(H() else {\n    else => 0\n})");
        const string twice = "data Cat\ndata Dog\ndata Bird\ndata X\n\nunion A(Cat, Dog)\nunion B(Cat, Bird)\nunion Small(short, X)\n\n";
        Assert.Equal([(ErrorIds.TypeMismatch, 10)], Errors(twice + "int | A | B v = Cat\nprint(v)"));
        Assert.Equal([(ErrorIds.UnlistedCase, 13)], Errors(twice + "int | Cat F() => Cat\n\nint | A | B H() {\n    x = F()\n    return x\n}\n\nprint(H() else {\n    else => 0\n})"));
        Assert.Equal([(ErrorIds.UnlistedCase, 13)], Errors(twice + "bool | short G() => true\n\nstring | int | Small H() {\n    b = G()\n    print(b)\n    return \"ok\"\n}\n\nprint(H() else {\n    else => \"\"\n})"));
        Clean("data User\ndata NotFound\ndata Rejected\ndata Other\n\nunion StoreError(Rejected, Other)\n\nUser | NotFound | Rejected F() => Rejected\n\nUser | NotFound | StoreError H() {\n    User | NotFound | StoreError v = F()\n    return v\n}\n\nprint(H() else {\n    else => User\n})");

        // D23: a call whose result is a named union gives it whole, so a written union keeps none of its cases (Q5); a call of `Cat | Dog`
        // with the same written type keeps them, the control
        var pet = Check("data Cat\ndata Dog\n\nunion Pet(Cat, Dog)\n\nPet p = Cat\nprint(p)").Checker.TopLevelVariables["p"];
        var written = new Semantics.UnionType(((Semantics.UnionType)pet).Cases);
        Assert.False(Types.KeepsCases(written, pet));
        Assert.True(Types.KeepsCases(written, new Semantics.UnionType(((Semantics.UnionType)pet).Cases)));
    }

    [Fact]
    public void A_method_of_a_named_union_reads_its_value_by_a_match_on_this()
    {
        // D24 (the owner, 2026-12-03, issue 720, Q1, "Nominal, with methods", and comment 7374070073, Q2, "match on this"): a method reaches the
        // case by `match this`, which covers every case (O8), and calls another method of the union by its name alone; a method without `pub`
        // is visible inside the union alone (F9); no member common to every case is a member of the union, `type-mismatch` (assumed: the
        // id, which no answer named), and a member some cases have, or none, gets that one id (assumed: Q4 of the product pass of issue
        // 39, comment 7394845821, the build's reading); `Count = 1` inside the method `Count` declares a name visible already (V9)
        const string pets = "data Cat(string Name)\ndata Dog(string Name)\n\nunion Pet(Cat, Dog) {\n    pub string Title() => match this {\n        Cat c => c.Name\n        Dog d => d.Name\n    }\n\n    string Secret() => Title()\n\n    pub string Both() => \"{Secret()} {this.Title()}\"\n}\n\n";
        Clean(pets + "Pet p = Cat(\"Tom\")\nprint(p.Title())\nprint(p.Both())");
        Assert.Equal([(ErrorIds.NotVisible, 16)], Errors(pets + "Pet p = Cat(\"Tom\")\nprint(p.Secret())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 16)], Errors(pets + "Pet p = Cat(\"Tom\")\nprint(p.Name)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 16)], Errors(pets + "Pet p = Cat(\"Tom\")\nprint(p.Name())"));
        Assert.Equal([(ErrorIds.TypeMismatch, 16)], Errors(pets + "Pet p = Cat(\"Tom\")\nprint(p.Legs)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors("data Cat(string Name)\ndata Dog(string Name, int Age)\n\nunion Pet(Cat, Dog)\n\nPet p = Cat(\"Tom\")\nprint(p.Age)"));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 5)], Errors("data Cat(string Name)\ndata Dog(string Name)\n\nunion Pet(Cat, Dog) {\n    pub string Title() => match this {\n        Cat c => c.Name\n    }\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 6)], Errors("data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    pub int Count() {\n        Count = 1\n        return 1\n    }\n}\n\nprint(1)"));

        // the union holds one value and no field (assumed: `syntax`), and a method has a body (K7, F2); a `mut` method, a `static` one and one
        // named `Text`, whose text is its case's (Q8 of the product pass, assumed), are `not supported`, the members whose reading D24 leaves
        // open; a use of a member refused where it is declared, read or called, carries no error of its own (E1)
        Assert.Equal([(ErrorIds.Syntax, 5)], Errors("data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    int count = 0\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 5)], Errors("data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    pub int Size()\n}\n\nprint(1)"));
        NotSupportedAt(5, "D24", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    mut void Touch() {\n    }\n}\n\nprint(1)");
        NotSupportedAt(5, "D24, K19", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    static int Make() => 1\n}\n\nprint(1)");
        NotSupportedAt(5, "D24, D9, A4", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    string Text() => \"t\"\n}\n\nprint(1)");
        NotSupportedAt(5, "D24", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    mut void Touch() {\n    }\n}\n\nPet p = Cat\np.Touch()\nprint(p)");
        NotSupportedAt(5, "D24, K19", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    static int Make() => 1\n}\n\nPet p = Cat\nprint(p.Make())");
        NotSupportedAt(5, "D24, D9, A4", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    pub string Text() => \"t\"\n}\n\nPet p = Cat\nprint(p.Text())");
        Assert.Equal([(ErrorIds.Syntax, 5)], Errors("data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    int Legs = 4\n}\n\nPet p = Cat\nprint(p.Legs)\nprint(p.Legs())"));
        NotSupportedAt(5, "D24", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog) {\n    virtual override string Name() => \"x\"\n}\n\nprint(1)");
    }

    [Fact]
    public void A_named_union_lists_two_or_more_types_each_once_and_never_itself()
    {
        // D22 (the product pass of issue 720, Q1, the new ids assumed): a case listed twice is `union-case-twice`, a union of one case
        // `union-one-case`, a union that lists itself, directly or through other named unions, `union-cycle` once, at the union of the cycle
        // declared last, and a case that is no type `unknown-name` (V10); a use of such a union carries no error of its own (E1), and a union
        // reached through a data type's field is no cycle
        Clean("data Cat\ndata Dog\n\nunion Pet(Cat, Dog)\n\nPet p = Cat\nprint(p)");
        Assert.Equal([(ErrorIds.UnionCaseTwice, 4)], Errors("data Cat\ndata Dog\n\nunion Pet(Cat, Dog, Cat)\n\nPet p = Cat\nprint(p)"));
        Assert.Equal([(ErrorIds.UnionOneCase, 3)], Errors("data Cat\n\nunion Pet(Cat)\n\nPet p = Cat\nprint(p)"));
        Assert.Equal([(ErrorIds.UnionCycle, 3)], Errors("data Cat\n\nunion Pet(Cat, Pet)\n\nPet p = Cat\nprint(p)"));
        Assert.Equal([(ErrorIds.UnionCycle, 5)], Errors("data Cat\ndata Dog\n\nunion A(Cat, B)\nunion B(Dog, A)\nunion C(Cat, A)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnionCycle, 5)], Errors("data Cat\ndata Dog\n\nunion A(Cat, B)\nunion B(Dog, A)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnionCycle, 5)], Errors("data Cat\ndata Dog\n\nunion B(Dog, A)\nunion A(Cat, B)\n\nprint(1)"));
        Clean("data Leaf(int Value)\ndata Node(Tree Left, Tree Right)\n\nunion Tree(Leaf, Node)\n\nint Sum(Tree tree) => match tree {\n    Leaf l => l.Value\n    Node n => Sum(n.Left) + Sum(n.Right)\n}\n\nprint(Sum(Node(Leaf(1), Leaf(2))))");
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("data Cat\n\nunion Pet(Cat, Fish)\n\nPet p = Cat\nprint(p)"));

        // a type's name taken twice is V9's `redeclared`, and `extern "C"` before `union` is text no rule gives a meaning, `syntax` (E4)
        Assert.Equal([(ErrorIds.Redeclared, 4)], Errors("data Cat\ndata Dog\n\nunion Cat(Dog, int)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("extern \"C\" union Pet(int, string)\n\nprint(1)"));

        // the build's readings (assumed: Q4 of the product pass of issue 39, comment 7394845821): a case listed after its first listing is
        // `union-case-twice` at each such listing, and that union no `union-one-case`; a union of one case that lists itself is both errors;
        // a union off a cycle that lists one on it gets no error of its own but `union-one-case` where that is its one case; a type listed
        // beside a named union that holds it is listed once; type arguments on a refused union carry no error of their own (E1)
        Assert.Equal([(ErrorIds.UnionCaseTwice, 3)], Errors("data Cat\n\nunion Pet(Cat, Cat)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnionCaseTwice, 7), (ErrorIds.UnionCaseTwice, 8)], Errors("data Cat\ndata Dog\n\nunion Pet(\n    Cat,\n    Dog,\n    Cat,\n    Cat\n)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnionOneCase, 1), (ErrorIds.UnionCycle, 1)], Errors("union Pet(Pet)\n\nprint(1)"));
        Assert.Equal([(ErrorIds.UnionCycle, 5), (ErrorIds.UnionOneCase, 7)], Errors("data Cat\ndata Dog\n\nunion A(Cat, B)\nunion B(Dog, A)\nunion Z(A, Dog)\nunion One(A)\n\nZ z = Dog\nprint(z)"));
        Clean("data Cat\ndata Dog\n\nunion A(Cat, Dog)\nunion B(A, Cat)\n\nB b = Cat\nprint(b)");
        Assert.Equal([(ErrorIds.UnionOneCase, 3)], Errors("data Cat\n\nunion Pet(Cat)\n\nPet<int> p = Cat\nprint(p)"));
        Assert.Equal([(ErrorIds.Syntax, 6)], Errors("data Cat\ndata Dog\n\nunion Pet(Cat, Dog)\n\nPet<int> p = Cat\nprint(p)"));

        // the build's readings (assumed: Q4 of that comment): a case is a type of any kind but those `not supported` here, and a named union
        // takes `pub`, as a `data` type does
        Clean("data Cat(string Name)\nclass Kennel {\n    pub int Size = 1\n}\nenum Plan { Free, Pro }\n\nunion Num(int, string)\nunion Many(Cat, List<int>, Map<string, int>, Kennel, Plan, Num)\n\nNum n = 5\nprint(n)");
        Clean("data Cat\ndata Dog\n\npub union Pet(Cat, Dog)\n\nPet p = Cat\nprint(p)");

        // a generic named union follows T17 (assumed), and is `not supported`; so are a nullable case, a case written with `|` and `void`
        NotSupportedAt(1, "D22", "union Option<T>(T, int)\n\nprint(1)");
        NotSupportedAt(4, "N1, D9", "data Cat\ndata Dog\n\nunion Pet(Cat, Dog?)\n\nprint(1)");
        NotSupportedAt(3, "D22, D9", "data Cat\n\nunion Pet(Cat, int | string)\n\nprint(1)");
        NotSupportedAt(3, "D22, O10", "data Cat\n\nunion Pet(Cat, void)\n\nprint(1)");
    }

    [Fact]
    public void A_value_goes_into_one_case_of_a_union_and_one_that_fits_two_is_type_mismatch()
    {
        // T8 with D9 (the owner, 2026-10-21): a value that is no case stands where a union is required when it widens into exactly one of its
        // cases, one that would widen into two is type-mismatch, as an argument too, and a conversion picks the case; a data value that
        // derives from two cases is type-mismatch as well (D6); a value that is a case, a data value among them, is that case, and no other
        // fit by widening or derivation is looked for (the owner, 2026-10-21)
        Clean("byte b = 1\nint | string v = b\nprint(v)");
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("byte b = 1\nshort | int v = b\nprint(v)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("void Show(short | int v) {\n    print(v)\n}\n\nbyte b = 1\nShow(b)"));
        Clean("byte b = 1\nshort | int v = short(b)\nprint(v)");
        Clean("int i = 1\nshort | int | long v = i\nprint(v)");
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("data Person(string Name)\ndata User(int Id) : Person\ndata Admin(int Level) : User\n\nUser | Person v = Admin(\"a\", 1, 2)\nprint(v)"));
        Clean("data Person(string Name)\ndata User(int Id) : Person\ndata Admin(int Level) : User\n\nUser | Person v = User(\"a\", 1)\nprint(v)");
        Clean("data Person(string Name)\ndata User(int Id) : Person\ndata Admin(int Level) : User\n\nUser u = Admin(\"a\", 1, 2)\nUser | Person v = u\nprint(v)");

        // L17 with T8 and D9 (the owner, 2026-10-21): a union with exactly one number case reaches a number literal, a time case being no number
        // case; with two or more the literal has its own type, so one whose cases it widens into twice is type-mismatch, and so is one that
        // widens into neither; a suffix, a fraction or a conversion picks the case
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("long | double x = 5\nprint(x)"));
        Clean("long | double x = 5L\nprint(x)");
        Clean("long | double x = 5.0\nprint(x)");
        Clean("byte | string x = 5\nprint(x)");
        Clean("byte | duration x = 5\nprint(x)");
        Clean("float | duration x = 1.5\nprint(x)");
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("byte | short x = 5\nprint(x)"));
        Clean("byte | short x = byte(5)\nprint(x)");

        // L17 with T8, D9 and T29 (the owner, 2026-10-21): a union with exactly one time case reaches a duration literal with that case, whatever
        // number cases it has, as a written `duration` does, so one that does not fit it is constant-overflow, not the type-mismatch of the
        // literal's own type, a `longduration`; with two or more time cases the literal keeps its own type
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("duration | string d = 106752days\nprint(d)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("int | duration d = 106752days\nprint(d)"));
        Clean("int | duration d = 5days\nprint(d)");
        Clean("duration | longduration d = 106752days\nprint(d)");
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("duration | timestamp d = 106752days\nprint(d)"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("duration d = 106752days\nprint(d)"));
    }

    [Fact]
    public void A_type_built_around_the_error_type_is_the_error_type()
    {
        // E1: a type parameter that only an argument without a type fixed is the error type, and so is a list of it, so the call's result
        // carries nothing more where a list is required
        Assert.Equal([(ErrorIds.UnknownName, 7)], Errors("List<T> Wrap<T>(T item) {\n    mut xs = List<T>()\n    xs.Add(item)\n    return xs\n}\n\nList<int> ys = Wrap(nope)\nprint(ys.Count)"));
    }

    [Theory]
    [InlineData("data P(int X)\n\nvoid Show<T>() {\n    fields = T.Fields\n}\n\nShow<P>()", "4: `T.Fields` anywhere but after `in` in a `for` loop (T33)")]
    [InlineData("data P(int X)\n\nvoid Show<T>() {\n    make = T.Make\n}\n\nShow<P>()", "4: reading a type in generic code, `T.Make` (T33)")]
    [InlineData("enum Shape { Round }\n\nvoid Show<T>() {\n    print(T.Values)\n}\n\nShow<Shape>()", "4: reading a type in generic code, `T.Values` (T33)")]
    [InlineData("void Show<T>() {\n    print(T.Item)\n}\n\nShow<List<int>>()", "2: reading a type in generic code, `T.Item` (T33)")]
    [InlineData("void Show<T>() {\n    print(T.Key)\n}\n\nShow<Map<string, int>>()", "2: reading a type in generic code, `T.Key` (T33)")]
    [InlineData("void Show<T>() {\n    print(T.Value)\n}\n\nShow<Map<string, int>>()", "2: reading a type in generic code, `T.Value` (T33)")]
    [InlineData("void Show<T>() {\n    print(T.Inner)\n}\n\nShow<int?>()", "2: reading a type in generic code, `T.Inner` (T33)")]
    [InlineData("void Show<T>() {\n    print(T.Cases)\n}\n\nShow<int | string>()", "2: reading a type in generic code, `T.Cases` (T33)")]
    public void Reading_a_type_beyond_its_kind_and_its_fields_is_not_supported_in_a_copy(string program, string expected) =>
        // T33: the members of a type parameter beyond `Kind`, `Fields` outside the head of a `for` and `Make` but in its call, at a member
        // and at a member's call, in the copy the call makes (E1)
        Assert.Equal([expected], NotSupported(program));

    [Theory]
    [InlineData("print(instant.Now + instant.Now)", "type-mismatch", 1)]
    [InlineData("print(-instant.Now)", "type-mismatch", 1)]
    [InlineData("longduration d = 5s\nprint(instant.Now + d)", "type-mismatch", 2)]
    [InlineData("longduration d = 5s\nprint(instant.Now - d)", "type-mismatch", 2)]
    [InlineData("print(instant.Now - timestamp.Now)", "type-mismatch", 1)]
    [InlineData("print(timestamp.Now - instant.Now)", "type-mismatch", 1)]
    [InlineData("print(instant.Now < timestamp.Now)", "type-mismatch", 1)]
    [InlineData("print(instant.Now == timestamp.Now)", "type-mismatch", 1)]
    [InlineData("print(instant.Now < 5s)", "type-mismatch", 1)]
    [InlineData("print(long(instant.Now))", "type-mismatch", 1)]
    [InlineData("print(instant(5))", "type-mismatch", 1)]
    [InlineData("print(instant(5s))", "type-mismatch", 1)]
    [InlineData("print(timestamp(instant.Now))", "type-mismatch", 1)]
    [InlineData("print(duration(instant.Now))", "type-mismatch", 1)]
    [InlineData("instant t = 5s\nprint(t)", "type-mismatch", 1)]
    [InlineData("int n = instant.Now\nprint(n)", "type-mismatch", 1)]
    [InlineData("print(1s - instant.Now)", "type-mismatch", 1)]
    [InlineData("print(instant.Now * 2)", "type-mismatch", 1)]
    [InlineData("print(instant.Now / 2)", "type-mismatch", 1)]
    [InlineData("print(instant.Now % 5s)", "type-mismatch", 1)]
    [InlineData("print(instant.Now / 5s)", "type-mismatch", 1)]
    [InlineData("longtimestamp w = timestamp.Now\nprint(instant.Now - w)", "type-mismatch", 2)]
    [InlineData("longtimestamp w = timestamp.Now\nprint(instant.Now < w)", "type-mismatch", 2)]
    [InlineData("print(instant.Now == null)", "type-mismatch", 1)]
    [InlineData("print(instant.Later)", "unknown-name", 1)]
    [InlineData("print(5s.Elapsed)", "unknown-name", 1)]
    public void A_reading_of_the_monotonic_clock_takes_only_what_its_rule_gives(string program, string id, int line)
    {
        // T36, S25 (section 12, the owner, 2026-11-04, the monotonic clock, Q1 to Q3 and their defaults, and the forms T36 assumes from
        // the other time types): no sum of two readings, no duration less a reading, no `*`, `/` or `%`, no unary `-`, no wide variant, no
        // mixing with a `timestamp`, a `longtimestamp` or a duration's order, no `null` (N6), no conversion into or out of it from another
        // type, no member but `Elapsed`; the type's name as a name is the parser's `reserved-word` (L19,
        // `corpus/source/instant-as-name.kz`)
        Assert.Equal([(id, line)], Errors(program));
    }

    [Fact]
    public void A_reading_of_the_monotonic_clock_takes_its_differences_sums_comparisons_and_places()
    {
        // T36: the positive control of the refusals above, with a reading in a `data` value, as a map's key, in a sorted list and
        // converted into its own type
        Clean("instant a = instant.Now\ninstant b = a + 5s - 1ns\nduration d = b - a\ninstant c = 1s + a\ninstant same = instant(a)\n"
            + "print(d < 5s && a < b && c >= a && a != c && a.Elapsed >= 0s)\ndata Mark(instant At)\nprint(Mark(a) == Mark(b))\n"
            + "mut seen = Map<instant, int>()\nseen[a] = 1\nmut readings = [b, a]\nreadings.Sort()\nprint(\"{a} {readings} {seen.Count} {same == a}\")");
    }

    [Fact]
    public void TypeKind_is_a_type_every_file_sees()
    {
        // T33: `TypeKind` is a built-in enum, a value for each built-in type and one for each other kind
        Clean("print(TypeKind.Data)\nprint(TypeKind.LongTimestamp)");
        Clean("void Show(TypeKind k) {\n    print(k)\n}\n\nShow(TypeKind.Pointer)");
    }

    private const string ShowKind = "data Order(string Id)\n\nvoid ShowKind<T>() {\n    match T.Kind {\n        TypeKind.Data => print(\"data\")\n        TypeKind.Int => print(\"int\")\n    }\n}\n\n";

    [Fact]
    public void A_match_on_T_Kind_reads_in_each_copy_the_arm_of_its_kind()
    {
        // T33, F-R7: not held to name every kind or end in `else` (O8, D12), since each copy reads the one arm that takes its kind
        Clean(ShowKind + "ShowKind<Order>()\nShowKind<int>()");
    }

    [Fact]
    public void A_copy_whose_kind_no_arm_takes_is_kind_not_read_at_the_call_outside_every_copy()
    {
        // T33, F-R7: at the call that made the outermost copy, which the text names with the type, its kind and the function; a
        // second call for the same type makes no copy and no second error
        var program = ShowKind + "void Outer<U>() {\n    ShowKind<U>()\n}\n\nShowKind<Order>()\nOuter<bool>()\nShowKind<bool>()";
        Assert.Equal([(ErrorIds.KindNotRead, 15)], Errors(program));
        Assert.Equal("`Outer<bool>`: `bool` is of the kind `TypeKind.Bool`, which no arm of the `match` on `T.Kind` in `ShowKind` takes (T33)", Check(program).Diagnostics.Items[0].Message);
    }

    [Theory]
    [InlineData("int", "Int")]
    [InlineData("char", "Char")]
    [InlineData("List<int>", "List")]
    [InlineData("Map<string, int>", "Map")]
    [InlineData("int?", "Nullable")]
    [InlineData("int | string", "Union")]
    [InlineData("Order", "Data")]
    [InlineData("Shape", "Enum")]
    [InlineData("Access", "Enum")] // a `flags` type, of C#'s `[Flags]` enum (T33, the owner, 2026-11-11, issue 452)
    [InlineData("(int) => int", "Function")]
    [InlineData("Counter", "Class")]
    [InlineData("duration", "Duration")]
    [InlineData("timestamp", "Timestamp")]
    [InlineData("longduration", "LongDuration")]
    [InlineData("longtimestamp", "LongTimestamp")]
    [InlineData("instant", "Instant")]
    [InlineData("File", "Class")]
    [InlineData("TcpListener", "Class")]
    [InlineData("TcpStream", "Class")]
    [InlineData("Sha256", "Class")]
    public void T_Kind_in_a_copy_is_the_constant_of_the_kind_of_its_type(string type, string kind)
    {
        // T33: each copy reads its type's kind, a constant of `TypeKind`, so that a `match` on it takes the arm of that value alone
        var program = $"data Order(string Id)\nenum Shape {{ Round }}\nflags Access {{ Read }}\nclass Counter(int Count)\n\nvoid Only<T>() {{\n    match T.Kind {{\n        TypeKind.{kind} => print(1)\n    }}\n}}\n\nOnly<{type}>()";
        Clean(program);
    }

    [Fact]
    public void A_function_that_reads_its_type_is_checked_in_its_copies_alone()
    {
        // T33 (section 4, "Only per copy, as Zig"): no call, no check; each copy checks it, and a fault of its text is reported once
        // however many copies read it, at its line
        var program = "void Read<T>() {\n    match T.Kind {\n        else => {\n            int x = \"text\"\n            print(x)\n        }\n    }\n}\n\n";
        Clean(program + "print(1)");
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors(program + "Read<int>()\nRead<bool>()"));
    }

    [Fact]
    public void A_generic_function_that_passes_its_type_parameter_to_a_reader_is_checked_in_its_copies_alone()
    {
        // T33: a type argument the call writes or the checker infers that names the caller's type parameter makes the caller a reader
        // too; a generic function that calls a reader with a type of its own is checked as any generic function
        var reader = "void Read<T>(T value) {\n    match T.Kind {\n        else => print(value)\n    }\n}\n\n";
        Clean(reader + "void Pass<U>(U u) {\n    Read(u)\n    int x = \"text\"\n    print(x)\n}\n\nprint(1)");
        Clean(reader + "void Pass<U>() {\n    Read<List<U>>([])\n    int x = \"text\"\n    print(x)\n}\n\nprint(1)");
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(reader + "void Fixed<U>(U u) {\n    Read(1)\n    int x = \"text\"\n    print(x)\n}\n\nprint(1)"));
    }

    [Fact]
    public void An_arm_that_takes_another_kind_is_not_checked_in_a_copy()
    {
        // T33: each copy checks the arm that takes its kind alone, so that an arm can do what only its kind allows
        var program = "void Show<T>(T value) {\n    match T.Kind {\n        TypeKind.Int => print(value + 1)\n        else => print(value)\n    }\n}\n\n";
        Clean(program + "Show(1)\nShow(\"text\")");
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors(program.Replace("TypeKind.Int", "TypeKind.String") + "Show(true)\nShow(\"text\")"));
    }

    [Fact]
    public void T_in_a_copy_is_its_type_argument()
    {
        // T33: the name of the type parameter stands for the copy's type argument, in its body and its lambdas
        Clean("int Twice<T>(T value) {\n    match T.Kind {\n        else => {\n            T held = value\n            f = (T x) => x\n            print(f(held))\n        }\n    }\n    return 2\n}\n\nprint(Twice(1))");
    }

    [Fact]
    public void A_name_that_an_arm_of_another_copy_reads_counts_as_read()
    {
        // T33: a use in an arm this copy does not read counts, as a use in a branch that never runs counts in Rust; a variable no arm
        // reads stays `unused-variable`
        var program = "void Show<T>(T value) {\n    label = \"kind\"\n    match T.Kind {\n        TypeKind.Data => print(\"{label} {value}\")\n        else => print(value)\n    }\n}\n\nShow(5)";
        Clean(program);
        Assert.Equal([(ErrorIds.UnusedVariable, 2)], Errors(program.Replace("print(\"{label} {value}\")", "print(value)")));
    }

    [Fact]
    public void The_arms_of_a_match_on_T_Kind_are_checked_as_the_arms_of_any_match()
    {
        // T33 with C4 and D12: in each copy, a value named twice is `unreachable-arm` and a name that is no value of `TypeKind` is
        // `unknown-name`
        var match = "void Show<T>() {{\n    match T.Kind {{\n        TypeKind.Int => print(1)\n        {0} => print(2)\n        else => print(3)\n    }}\n}}\n\nShow<int>()";
        Assert.Equal([(ErrorIds.UnreachableArm, 4)], Errors(string.Format(match, "TypeKind.Int")));
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors(string.Format(match, "TypeKind.Text")));
    }

    [Fact]
    public void A_chain_of_copies_deeper_than_the_build_reads_is_not_supported_at_its_first_call()
    {
        // T33: a reader that calls itself for a larger type each time makes a new copy at each call, which no build could end
        NotSupportedAt(7, "T33", "void Deep<T>() {\n    match T.Kind {\n        else => Deep<List<T>>()\n    }\n}\n\nDeep<int>()");
    }

    [Fact]
    public void A_chain_of_copies_that_branches_ends_at_the_bound_with_its_one_diagnostic()
    {
        // T33: once a chain reaches the bound, no copy of the same outer call is made, so a reader whose copy makes two larger
        // copies ends with the one `not supported`, not after a copy for each of about 2^64 chains; the check runs in a process of its
        // own, `kurz exec` started as the command's tests start it, whose limit of two minutes holds the start of the process and the
        // load of the compiler beside the check, and ends that process where the check does not end
        const string Branching = "data Box<T>(T A)\n\nvoid Deep<T>() {\n    match T.Kind {\n        else => {\n            Deep<List<T>>()\n"
            + "            Deep<Box<T>>()\n        }\n    }\n}\n\nDeep<int>()";
        var (code, output, error) = CommandTests.Kurz("exec", Branching);
        var streams = $"the output stream: \"{output}\"; the error stream: \"{error}\"";
        Assert.True(code == 1, $"`kurz exec` gave the code {code}, where 1 was expected within the limit of the command's tests; {streams}");
        Assert.True(output.Length == 0, $"`kurz exec` wrote to its output stream, where nothing was expected; {streams}");
        var bound = Assert.Single(error.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("exec:12: not supported: ", bound);
        Assert.EndsWith("(T33)", bound);
    }

    [Fact]
    public void A_build_stopped_at_the_bound_reports_the_copies_made_before_it_and_the_code_outside_the_copies()
    {
        // T33 (assumed, §4): the copies are made depth first, in the order of the calls in a copy's text, so the copy that a call
        // before the chain's call asks for is made and reports its error, while the one a call after it asks for is not made; the
        // error of the code outside the copies shows in both orders, since the bound stops no check of that code
        const string Program = "void Other<T>() {\n    match T.Kind {\n        TypeKind.Int => print(1)\n    }\n}\n\nvoid Deep<T>() {\n"
            + "    match T.Kind {\n        else => {\n            FIRST\n            SECOND\n        }\n    }\n}\n\nDeep<int>()\nprint(1 + \"two\")";
        static List<string> Reported(string first, string second) =>
            Check(Program.Replace("FIRST", first).Replace("SECOND", second)).Diagnostics.Sorted
                .Select(d => $"{d.Line}: {(d.IsNotSupported ? "not supported" : d.Id)}").Distinct().ToList();

        var before = Reported("Other<T>()", "Deep<List<T>>()"); // the control: the copies of `Other` for `List<int>` and larger are made
        Assert.Contains($"16: {ErrorIds.KindNotRead}", before);
        Assert.Contains("16: not supported", before);
        Assert.Contains($"17: {ErrorIds.TypeMismatch}", before);
        Assert.Equal(["16: not supported", $"17: {ErrorIds.TypeMismatch}"], Reported("Deep<List<T>>()", "Other<T>()"));
    }

    [Fact]
    public void The_calls_outside_every_copy_make_their_copies_in_the_bodies_of_functions_then_of_methods_then_in_the_top_level_code()
    {
        // T33 (assumed, §4): the calls outside every copy make their copies in the order the checker meets them, the bodies of
        // functions, then of methods, then the top-level code, and a copy made one time is in the chain of the call that made it
        // first, so that `kind-not-read` of the copy `A<int>` is reported at that call alone
        const string Readers = "void Bad<T>() {\n    match T.Kind {\n        TypeKind.Data => print(1)\n    }\n}\n\nvoid A<T>() {\n    Bad<T>()\n}\n\n";
        static List<string> Lines(string program) =>
            Check(Readers + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}").ToList();

        Assert.Equal([$"11: {ErrorIds.KindNotRead}"], Lines("A<int>()\n")); // the control: the top-level call alone reports at its line
        Assert.Equal([$"14: {ErrorIds.KindNotRead}"], Lines("A<int>()\n\nvoid Run() {\n    A<int>()\n}\n\nRun()\n"));
        Assert.Equal([$"18: {ErrorIds.KindNotRead}"],
            Lines("class Box(int X) {\n    pub void Show() {\n        A<int>()\n    }\n}\n\nvoid Run() {\n    A<int>()\n}\n\nBox(1).Show()\nRun()\n"));
        Assert.Equal([$"13: {ErrorIds.KindNotRead}"], Lines("class Box(int X) {\n    pub void Show() {\n        A<int>()\n    }\n}\n\nA<int>()\nBox(1).Show()\n"));
    }

    [Fact]
    public void Each_outer_call_whose_chain_reaches_the_bound_reports_its_own_not_supported()
    {
        // T33 (assumed, §4): the bound stops the chains of one outer call alone: another outer call still makes its copies, and each
        // one whose chain reaches the bound reports its own `not supported`; a call that asks for a copy already made makes no chain
        const string Readers = "void Other<T>() {\n    match T.Kind {\n        TypeKind.Data => print(1)\n    }\n}\n\n"
            + "void Deep<T>() {\n    match T.Kind {\n        else => {\n            Deep<List<T>>()\n        }\n    }\n}\n\n";
        static List<string> Lines(string program) =>
            Check(Readers + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {(d.IsNotSupported ? "not supported" : d.Id)}").ToList();

        Assert.Equal(["15: not supported"], Lines("Deep<int>()\n")); // the control: one outer call, one `not supported`
        Assert.Equal(["15: not supported", "16: not supported"], Lines("Deep<int>()\nDeep<bool>()\nDeep<int>()\n"));
        Assert.Equal(["15: not supported", $"16: {ErrorIds.KindNotRead}"], Lines("Deep<int>()\nOther<int>()\n"));
    }

    [Fact]
    public void A_chain_of_as_many_copies_as_the_build_reads_is_read_and_one_more_is_not_supported()
    {
        // T33: the bound the text names is the one the build keeps: a chain of 64 readers, each calling the next with its type, is read
        static string Chain(int readers) => string.Concat(Enumerable.Range(1, readers).Select(i =>
            $"void R{i}<T>() {{\n    match T.Kind {{\n        else => {(i < readers ? $"R{i + 1}<T>()" : "print(1)")}\n    }}\n}}\n\n")) + "R1<int>()";
        Clean(Chain(64));
        NotSupportedAt(391, "T33", Chain(65));
    }

    [Fact]
    public void A_type_argument_with_no_kind_is_refused_at_the_call_that_writes_it()
    {
        // T33 with T17: `void` has no value of `TypeKind`, and as any type argument it is `void-type-argument` at the call that writes it, so
        // a reader called with it, or a function that passes it on to one, gets that one error and no copy
        var reader = "void Only<T>() {\n    match T.Kind {\n        else => print(1)\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.VoidTypeArgument, 7)], Errors(reader + "Only<void>()"));
        Assert.Equal([(ErrorIds.VoidTypeArgument, 11)], Errors(reader + "void Outer<U>() {\n    Only<U>()\n}\n\nOuter<void>()"));
        Clean(reader + "Only<int>()");
    }

    [Fact]
    public void A_cycle_of_generic_calls_whose_type_argument_grows_is_refused_at_each_call_where_it_grows()
    {
        // T34: where the type parameters lead back along the calls of the generic bodies, a call that gives one a larger type is refused,
        // a written type argument, a map, a data type and a call in a lambda among them, and a call with two such type arguments one time;
        // a cycle that keeps, swaps or takes back a type, a union's case, and a larger type outside any cycle make a finite number of copies
        static List<string> Texts(string program) => [.. Check(program).Diagnostics.Sorted.Select(d => $"{d.Id} {d.Line}: {d.Message}")];
        const string Deep = "data Box<T>(T V)\n\nvoid Deep<T>(T x, int n) {{\n    if n > 0 {{\n        {0}\n    }}\n}}\n\nDeep(1, 3)";
        Assert.Equal(["growing-type-argument 5: `Deep` calls itself with `List<T>` for `T`, a type larger than its `T`, so each copy makes a larger one without end (T34)"],
            Texts(string.Format(Deep, "Deep([x], n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 5)], Errors(string.Format(Deep, "Deep<List<T>>([x], n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 5)], Errors(string.Format(Deep, "Deep(Map<string, T>(), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 5)], Errors(string.Format(Deep, "Deep(Box(x), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 5)], Errors(string.Format(Deep, "Deep<() => T>(() => x, n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 5)], Errors(string.Format(Deep, "f = () => Deep([x], n - 1)\n        f()")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 3)], Errors("void Deep<T>(T x, int n) {\n    if n > 0 {\n        Deep([x], n - 1)\n    }\n}"));

        var pingPong = "void Ping<T>(T x, int n) {{\n    if n > 0 {{\n        Pong([x], n - 1)\n    }}\n}}\n\nvoid Pong<U>(U y, int n) {{\n    Ping({0}, n)\n}}\n\nPing(1, 3)";
        Assert.Equal(["growing-type-argument 3: `Ping` calls `Pong` with `List<T>` for `U`, a type larger than its `T`, and the cycle `Ping` to `Pong` to `Ping` gives it back to `T`, so each copy makes a larger one without end (T34)"],
            Texts(string.Format(pingPong, "y")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 3), (ErrorIds.GrowingTypeArgument, 8)], Errors(string.Format(pingPong, "[y]")));
        Assert.Equal(["growing-type-argument 3: `F` calls `G` with `List<A>` for `U`, a type larger than its `A`, and the cycle `F` to `G` to `F` gives it back to `A`, so each copy makes a larger one without end (T34)"],
            Texts("void F<A>(A a, int n) {\n    if n > 0 {\n        G([a], 1, n - 1)\n    }\n}\n\nvoid G<U, V>(U u, V v, int n) {\n    if n > 0 {\n        G(v, u, n - 1)\n        F(v, n - 1)\n    }\n}\n\nF(1, 3)"));
        Assert.Equal(["growing-type-argument 3: `Swap` calls itself with `List<A>` for `B`, a type larger than its `A`, so each copy makes a larger one without end (T34)"],
            Texts("void Swap<A, B>(A a, B b, int n) {\n    if n > 0 {\n        Swap(b, [a], n - 1)\n    }\n}\n\nSwap(1, \"a\", 3)"));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 3)], Errors("void Two<A, B>(A a, B b, int n) {\n    if n > 0 {\n        Two([a], [b], n - 1)\n    }\n}\n\nTwo(1, 2, 3)"));

        Clean(string.Format(Deep, "Deep(x, n - 1)"));
        Clean("void Swap<A, B>(A a, B b, int n) {\n    if n > 0 {\n        Swap(b, a, n - 1)\n    }\n}\n\nSwap(1, \"a\", 3)");
        Clean("void Widen<T>(T x, int n) {\n    if n > 0 {\n        T | string y = x\n        Widen(y, n - 1)\n    }\n}\n\nWiden(1, 3)");
        Clean(string.Format(pingPong.Replace("Pong<U>(U y", "Pong<U>(List<U> y"), "y[0]"));
        Clean("List<T> Wrap<T>(T x) => [x]\n\nList<List<T>> Twice<T>(T x) => Wrap(Wrap(x))\n\nprint(Twice(1).Count)");

        // E1: a call with an error of its own takes no part in a cycle; T33: a function that passes its type parameter to one that reads its
        // type is read in its copies alone, and its chain of copies stays bounded
        Assert.Equal([(ErrorIds.UnknownName, 5)], Errors(string.Format(Deep, "Deep([nothing], n - 1)")));
        var passing = "void Only<T>() {\n    match T.Kind {\n        else => print(1)\n    }\n}\n\nvoid Outer<U>(U x, int n) {\n    Only<U>()\n    if n > 0 {\n        Outer([x], n - 1)\n    }\n}\n\nOuter(1, 3)";
        NotSupportedAt(14, "T33", passing);
        Clean("void Deep<T>() {\n    match T.Kind {\n        TypeKind.List => print(1)\n        else => Deep<List<T>>()\n    }\n}\n\nDeep<int>()");
    }

    [Fact]
    public void A_cycle_that_grows_through_a_loop_over_T_Fields_is_refused_at_the_call_in_the_loop_where_the_chain_of_copies_stops()
    {
        // T34 with T33: of a function that reads its type, the walk reads the calls in a loop over `T.Fields` on its text, called or not, and
        // refuses a cycle that grows there at that call (the owner, 2026-11-03, Q2 (b)); the chain of copies stops at that call, so that the
        // bound of T33 does not report the cycle too (Q3 (a)), and the copies before it report what else their bodies hold, in the same build
        // (comment 6603481343 on issue 156); a cycle that leaves the loop through a call outside it, which the walk does not read, keeps the
        // bound of T33; a type argument that is the field's type takes no part (Q4 (a))
        const string Deep = "data Box<T>(T A)\n\nvoid Deep<T>(T x, int n) {{\n    for f in T.Fields {{\n        {2}if n > 0 {{\n            {0}\n        }}\n    }}\n}}\n\n{1}";
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 6)], Errors(string.Format(Deep, "Deep(Box(x), n - 1)", "Deep(Box(1), 3)", "")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 6)], Errors(string.Format(Deep, "Deep(Box(x), n - 1)", "", "")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 6)], Errors(string.Format(Deep, "Deep<List<T>>([x], n - 1)", "Deep(Box(1), 3)", "")));

        // a refused call inside the value of `f.Get`, which a pass of a copy reads as the field, is copied with its origin, so the
        // chain stops at it too and the bound of T33 does not report it
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 6)], Errors("data Box<T>(T A)\n\nT Deep<T>(T x, int n) {\n    for f in T.Fields {\n        if n > 0 {\n"
            + "            f.Type part = f.Get(Deep(Box(x), n - 1).A)\n            print(\"{part}\")\n        }\n    }\n    return x\n}\n\nDeep(Box(1), 3)"));

        const string Other = "int y = \"a\"\n        ";
        Assert.Equal([(ErrorIds.TypeMismatch, 5), (ErrorIds.UnusedVariable, 5), (ErrorIds.GrowingTypeArgument, 7)],
            Errors(string.Format(Deep, "Deep(Box(x), n - 1)", "Deep(Box(1), 3)", Other)));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Box(x), n - 1)", "", Other)));

        var leaving = string.Format(Deep, "Wrap(Box(x), n - 1)", "void Wrap<U>(U y, int n) {\n    Deep(y, n)\n}\n\nDeep(Box(1), 3)", "");
        var bound = Assert.Single(NotSupported(leaving));
        Assert.StartsWith("15: ", bound);
        Assert.EndsWith("(T33)", bound);

        Clean("data Point(int X, int Y)\ndata Shape(string Name, Point Corner)\n\nstring Show<T>(T value) {\n    match T.Kind {\n        TypeKind.Data => {\n"
            + "            mut text = \"\"\n            for f in T.Fields {\n                f.Type part = f.Get(value)\n                shown = Show<f.Type>(part)\n"
            + "                text = \"{text}{f.Name}=({shown});\"\n            }\n            return text\n        }\n        else => return \"{value}\"\n    }\n}\n\n"
            + "print(Show(Shape(\"box\", Point(1, 2))))");
    }

    [Fact]
    public void A_type_argument_that_holds_the_field_s_type_beside_a_type_parameter_grows_by_that_parameter()
    {
        // T34: on the text, `f.Type` of a loop over `T.Fields` is a type of its own, no type parameter of the function, so a type argument
        // that holds it beside `T` inside a form grows by `T` and is refused at its call (the owner, 2026-11-04, comment 6643376941 on
        // issue 156); one that holds it with no type parameter takes no part, as the field's type alone does
        const string Deep = "data Point(int X, int Y)\ndata Pair<A, B>(A First, B Second)\n\nvoid Deep<T>(T x, int n) {{\n    for f in T.Fields {{\n"
            + "        if n > 0 {{\n            {0}\n        }}\n    }}\n}}\n\nDeep(Point(1, 2), 3)";
        // each form beside its control with `int` in place of the field's type, which the walk refused before
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Map<f.Type, T>(), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Map<int, T>(), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Pair<f.Type, T>(f.Get(x), x), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Pair<int, T>(1, x), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep([Pair<f.Type, T>(f.Get(x), x)], n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep([Pair<int, T>(1, x)], n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Pair<f.Type, List<T>>(f.Get(x), [x]), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Pair<int, List<T>>(1, [x]), n - 1)")));
        // a written type argument as an inferred one: `f.Get(x)` is of the field's type on the text, so `Pair`'s inferred type arguments hold
        // it beside `T`, and the error names the type argument as the checker infers it, with the field's type as the loop writes it
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Pair(f.Get(x), x), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep(Pair(1, x), n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep([Pair(f.Get(x), x)], n - 1)")));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors(string.Format(Deep, "Deep([Pair(1, x)], n - 1)")));
        Assert.Contains("`Pair<f.Type, T>`", Assert.Single(Check(string.Format(Deep, "Deep(Pair(f.Get(x), x), n - 1)")).Diagnostics.Sorted).Message);
        Assert.Contains("`List<Pair<f.Type, T>>`", Assert.Single(Check(string.Format(Deep, "Deep([Pair(f.Get(x), x)], n - 1)")).Diagnostics.Sorted).Message);
        // the field's type with no type parameter takes no part: `Pair<f.Type, int>` runs, and `List<f.Type>` and the field's type alone are
        // left to the copies, where `Deep<List<int>>` reads `T.Fields` of a list and `Deep<int>` those of an `int`, each `kind-not-read` at
        // the outer call
        Clean(string.Format(Deep, "Deep(Pair<f.Type, int>(f.Get(x), 1), n - 1)"));
        Assert.Equal([(ErrorIds.KindNotRead, 12)], Errors(string.Format(Deep, "Deep([f.Get(x)], n - 1)")));
        Assert.Equal([(ErrorIds.KindNotRead, 12)], Errors(string.Format(Deep, "Deep(f.Get(x), n - 1)")));
    }

    [Fact]
    public void An_inference_where_the_field_s_type_meets_another_type_gives_the_walk_no_type_argument_and_reports_in_each_copy_at_its_line()
    {
        // T34 (assumed, the record's section 4): an inference on the text where the field's type meets another type reports no error
        // there, and each copy infers the call with the field's real type and reports as any call does, at the call's own line (the walk
        // at the cap of pull request 370, comment 6698323204 on issue 39); the walk reads no type argument where such an inference gives
        // none, so the call takes no part (the walk at the cap of pull request 387, comment 6721393631 on issue 39, stated so, assumed, by
        // the owner's answer of 2026-11-08, comment 6722257772 there)
        const string Show = "data Point(int X, int Y)\n\nA Choose<A>(A a, A b) => a\n\nvoid Show<T>(T x) {{\n    for f in T.Fields {{\n"
            + "        print({0})\n    }}\n}}\n\nShow(Point(1, 2))";
        // the field is an `int` in the copy `Show<Point>`: an `int` beside it runs, a `string` is `type-mismatch` at the call's line, 7
        Clean(string.Format(Show, "Choose(f.Get(x), 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(string.Format(Show, "Choose(f.Get(x), \"s\")")));
        const string Deep = "data Point(int X, int Y)\n\nA Choose<A>(A a, A b) => a\n\nvoid Deep<T>(T x, int n) {{\n    for f in T.Fields {{\n"
            + "        if n > 0 {{\n            {0}\n        }}\n    }}\n}}\n\n{1}";
        // the field's type beside `T` gives no type on the text, so a function no call reaches is not refused for its cycle, where the same
        // call with `x` in place of the field's value is; called, the copy `Deep<Point>` infers it, where `int` meets `Point`, and is
        // `cannot-infer` at the call's line, 8, not at the outer call, in the list as without it
        Clean(string.Format(Deep, "Deep([Choose(f.Get(x), x)], n - 1)", "print(1)"));
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 8)], Errors(string.Format(Deep, "Deep([Choose(x, x)], n - 1)", "print(1)")));
        Assert.Equal([(ErrorIds.CannotInfer, 8)], Errors(string.Format(Deep, "Deep([Choose(f.Get(x), x)], n - 1)", "Deep(Point(1, 2), 3)")));
        Assert.Equal([(ErrorIds.CannotInfer, 8)], Errors(string.Format(Deep, "Deep(Choose(f.Get(x), x), n - 1)", "Deep(Point(1, 2), 3)")));
    }

    [Fact]
    public void A_call_in_an_arm_of_a_match_on_T_Kind_inside_a_loop_over_T_Fields_is_read_in_the_copies_alone()
    {
        // T34 with T33: each copy takes the one arm of its kind, so a call in an arm of a `match` on `T.Kind` takes no part in the walk,
        // the `match` inside a loop over `T.Fields` as outside it (the owner, 2026-11-03, comment 6603481343 on issue 156): an arm no copy takes is
        // clean, and one a copy takes that grows ends at the bound of T33, at the outer call; the same call outside the arm is refused
        const string Deep = "data Box(int A)\ndata Wrap<T>(T A)\n\nvoid Deep<T>(T x, int n) {{\n    for f in T.Fields {{\n{0}\n    }}\n}}\n\nDeep(Box(1), 3)";
        const string Arm = "        match T.Kind {{\n            TypeKind.{0} => Deep(Wrap(x), n - 1)\n            else => print(n)\n        }}";
        Clean(string.Format(Deep, string.Format(Arm, "List")));
        var bound = Assert.Single(NotSupported(string.Format(Deep, string.Format(Arm, "Data"))));
        Assert.StartsWith("13: ", bound);
        Assert.EndsWith("(T33)", bound);
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 6)], Errors(string.Format(Deep, "        Deep(Wrap(x), n - 1)")));

        // the arm nearest the call is the one the walk reads: an arm inside a loop opened inside another arm takes no part either, and its
        // chain ends at the bound of T33, at the outer call (the control is the Fact of a loop opened inside an arm, below)
        const string Nested = "data Wrap<T>(T A)\n\nvoid Deep<T>(T x, int n) {\n    match T.Kind {\n        TypeKind.Data => {\n            for f in T.Fields {\n"
            + "                match T.Kind {\n                    TypeKind.Data => Deep(Wrap(x), n - 1)\n                    else => print(n)\n                }\n            }\n        }\n"
            + "        else => print(n)\n    }\n}\n\nDeep(Wrap(1), 3)";
        var nested = Assert.Single(NotSupported(Nested));
        Assert.StartsWith("17: ", nested);
        Assert.EndsWith("(T33)", nested);
    }

    [Fact]
    public void A_call_in_a_loop_over_T_Fields_opened_inside_an_arm_of_a_match_on_T_Kind_is_read_as_a_call_of_that_loop()
    {
        // T34, its assumed reading: a loop over `T.Fields` opened inside an arm of a `match` on `T.Kind` is read as a loop's calls are,
        // and a cycle that grows there is refused at its call
        Assert.Equal([(ErrorIds.GrowingTypeArgument, 7)], Errors("data Wrap<T>(T A)\n\nvoid Deep<T>(T x, int n) {\n    match T.Kind {\n        TypeKind.Data => {\n"
            + "            for f in T.Fields {\n                Deep(Wrap(x), n - 1)\n            }\n        }\n        else => print(n)\n    }\n}\n\nDeep(Wrap(1), 3)"));
    }

    [Fact]
    public void A_member_named_as_a_type_reading_keeps_its_meaning_on_a_name_that_is_no_type_parameter()
    {
        // T33 reads the members of a type parameter alone: an enum's own value `Kind` stays a value of the enum
        Clean("enum Shape { Kind, Fields }\n\nprint(Shape.Kind)");
    }

    [Fact]
    public void A_file_s_own_TypeKind_is_redeclared()
    {
        // T33 with V9: a type, a function, a variable and a parameter of the name are each refused where they are declared, while a
        // field takes the name
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("enum TypeKind { Data }\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("int TypeKind() => 1\nprint(1)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("string TypeKind = \"a\"\nprint(TypeKind)"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("void Show(int TypeKind) {\n    print(TypeKind)\n}\n\nShow(1)"));
        Assert.Empty(Errors("data Found(int TypeKind)\n\nprint(Found(1).TypeKind)"));
    }

    private const string Fields = "data Order(string Id, int Count)\n\n";

    [Fact]
    public void A_loop_over_T_Fields_checks_its_body_once_for_each_field_in_order()
    {
        // T33 (section 4, "for f in T.Fields"): unrolled in each copy, a pass for each field of the primary constructor (D14), each
        // checked with the field's own type: a body that fits one field and not the other is refused once, in the pass that does not fit
        var loop = "void Show<T>(T value) {\n    for f in T.Fields {\n        print(f.Get(value) + 1)\n    }\n}\n\n";
        Clean("data Pair(int A, long B)\n\n" + loop + "Show(Pair(1, 2))");
        var late = "data Late(int Count, string Id)\n\n" + loop + "Show(Late(1, \"a\"))"; // the field that does not fit comes second
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(late));
        Assert.Equal(["`+` takes no `string` and `int` (T18, T13)"], Check(late).Diagnostics.Items.Select(d => d.Message));
        Clean("data Empty\n\n" + loop.Replace("f.Get(value) + 1", "nope") + "Show(Empty)"); // no field, no pass, nothing checked
    }

    [Fact]
    public void In_a_pass_f_Name_is_a_constant_string_and_f_Type_the_type_of_the_field()
    {
        // T33: `f.Name` is a constant `string`; `f.Type` stands as a type, in a declaration and as a type argument, and is the field's
        // type in each pass; `f.Get(value)` is the field's value, typed as the field
        var loop = "void Show<T>(T value) {{\n    for f in T.Fields {{\n        {0}\n    }}\n}}\n\nShow(Order(\"a\", 1))";
        Clean(Fields + string.Format(loop, "string name = f.Name\n        print(name)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(Fields + string.Format(loop, "int name = f.Name\n        print(name)")));
        Clean(Fields + string.Format(loop, "f.Type field = f.Get(value)\n        print(field)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(Fields + string.Format(loop, "int field = f.Get(value)\n        print(field)")));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors(Fields + string.Format(loop, "f.Type field = 1\n        print(field)")));
        Clean(Fields + "T Same<T>(T value) => value\n\n" + string.Format(loop, "print(Same<f.Type>(f.Get(value)))"));
    }

    [Fact]
    public void A_type_argument_f_Type_makes_a_copy_for_each_type_of_a_field()
    {
        // T33: a function that reads its type, called with `f.Type`, has a copy for each field's type, which reads that type's kind
        var program = "data Inner(bool On)\ndata Outer(string Name, Inner Part)\n\nvoid Read<T>(T value) {\n    match T.Kind {\n        TypeKind.Data => {\n            for f in T.Fields {\n                Read<f.Type>(f.Get(value))\n            }\n        }\n        TypeKind.String => print(value)\n    }\n}\n\nRead(Outer(\"o\", Inner(true)))";
        Assert.Equal([(ErrorIds.KindNotRead, 15)], Errors(program));
        Assert.Equal("`Read<Outer>`: `Outer.Part.On` of the type `bool` is of the kind `TypeKind.Bool`, which no arm of the `match` on `T.Kind` in `Read` takes (T33)",
            Check(program).Diagnostics.Items[0].Message);
        Clean(program.Replace("TypeKind.String => print(value)", "else => print(value)"));
    }

    [Fact]
    public void The_path_of_fields_starts_at_the_type_of_the_outermost_copy_and_passes_through_a_call_with_T()
    {
        // T33, F-R7 (section 4, "Fixed compile error"): the text names the path of fields that led to the type no arm takes, as the
        // record's `Json.Parse<Order>: Order.Source is a class`; a call that passes its own type parameter on keeps the path
        var program = "class Source(int X)\ndata Order(string Id, Source From)\n\nstring Read<T>(T value) => match T.Kind {\n    TypeKind.Data => ReadData(value)\n    TypeKind.String => value\n}\n\nstring Part<U>(U value) => Read<U>(value)\n\nstring ReadData<T>(T value) {\n    mut text = \"\"\n    for f in T.Fields {\n        part = Part<f.Type>(f.Get(value))\n        text = \"{text}{part}\"\n    }\n    return text\n}\n\nstring Parse<T>(T value) => Read(value)\n\nprint(Parse(Order(\"a\", Source(1))))";
        Assert.Equal([(ErrorIds.KindNotRead, 22)], Errors(program));
        Assert.Equal("`Parse<Order>`: `Order.From` of the type `Source` is of the kind `TypeKind.Class`, which no arm of the `match` on `T.Kind` in `Read` takes (T33)",
            Check(program).Diagnostics.Items[0].Message);
    }

    [Fact]
    public void T_Fields_in_a_copy_whose_type_is_no_data_type_is_kind_not_read()
    {
        // T33 (section 4, assumed with "Fixed compile error"): as Zig's `std.meta.fields` refuses a type without fields, at the call
        // outside every copy, with the path of fields where one led there
        var loop = "void Show<T>(T value) {\n    for f in T.Fields {\n        print(f.Name)\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.KindNotRead, 7)], Errors(loop + "Show(1)"));
        Assert.Equal("`Show<int>`: `int` is of the kind `TypeKind.Int`, and `T.Fields` in `Show` walks the fields of a `data` type alone (T33)",
            Check(loop + "Show(1)").Diagnostics.Items[0].Message);
        var nested = "data Order(string Id)\n\nvoid All<T>(T value) {\n    for f in T.Fields {\n        Show<f.Type>(f.Get(value))\n    }\n}\n\n" + loop + "All(Order(\"a\"))";
        Assert.Equal("`All<Order>`: `Order.Id` of the type `string` is of the kind `TypeKind.String`, and `T.Fields` in `Show` walks the fields of a `data` type alone (T33)",
            Assert.Single(Check(nested).Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("print(f)")]
    [InlineData("g = f")]
    [InlineData("print(f.Type)")]
    [InlineData("print(f.Value)")]
    [InlineData("print(f?.Name)")]
    [InlineData("print(f.Get(value, value))")]
    [InlineData("print(f.Name())")]
    [InlineData("show = () => print(f)")]
    public void F_stands_in_f_Name_f_Type_and_f_Get_alone(string line)
    {
        // T33 (section 4, assumed): `f` names a field of the type the loop walks and holds no value of its own, so anywhere else it is
        // `syntax`, as a class's name where a value stands (K1)
        var program = Fields + "void Show<T>(T value) {\n    for f in T.Fields {\n        " + line + "\n    }\n}\n\nShow(Order(\"a\", 1))";
        Assert.Contains((ErrorIds.Syntax, 5), Errors(program));
        Assert.Equal("`f` walks the fields of `T`, and stands only in `f.Name`, `f.Type` as a type and `f.Get(value)` (T33)",
            Check(program).Diagnostics.Items.First(d => d.Id == ErrorIds.Syntax).Message);
    }

    [Fact]
    public void F_Get_takes_a_value_of_the_type_the_loop_walks_or_one_derived_from_it()
    {
        // T33 (section 4, assumed): as C#'s `FieldInfo.GetValue` takes an instance of the field's type or of one derived from it, a
        // fault Kurz finds while it compiles; a value of another type, one with a field of that name among them, is `type-mismatch`
        var program = "data Person(string Name)\ndata User(int Id) : Person\ndata Other(string Name)\n\nvoid Show<T>(T value, {0} other) {{\n    for f in T.Fields {{\n        print(f.Get(other))\n    }}\n}}\n\nShow(Person(\"a\"), {1})";
        Clean(string.Format(program, "User", "User(\"b\", 1)"));
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(string.Format(program, "Other", "Other(\"b\")")));
        Assert.Equal("`f.Get` reads a field of a `Person`, not of an `Other` (T33, T1)",
            Check(string.Format(program, "Other", "Other(\"b\")")).Diagnostics.Items[0].Message);
    }

    [Fact]
    public void A_break_and_a_continue_of_a_loop_over_T_Fields_are_not_supported()
    {
        // T33: the loop is unrolled into its passes, which the emitter runs with no loop around them; a loop inside a pass keeps its own
        var loop = "void Show<T>(T value) {{\n    for f in T.Fields {{\n        {0}\n    }}\n}}\n\nShow(Order(\"a\", 1))";
        Assert.Equal(["5: `break` in a loop over `T.Fields`, which is unrolled (T33)"], NotSupported(Fields + string.Format(loop, "break")));
        Assert.Equal(["5: `continue` in a loop over `T.Fields`, which is unrolled (T33)"], NotSupported(Fields + string.Format(loop, "continue")));
        Clean(Fields + string.Format(loop, "for i in 0..<2 {\n            if i == 1 {\n                break\n            }\n\n            print(f.Name)\n        }"));
    }

    [Fact]
    public void A_dotted_name_as_a_type_but_f_Type_is_not_supported()
    {
        // T33 reads `f.Type` of a loop over `T.Fields` alone; a name of a package or a folder before a type's is F10's, which the
        // checker does not read
        Assert.Equal(["1: a dotted name as a type, `json.Value`, but `f.Type` of a loop over `T.Fields` (T33)"], NotSupported("json.Value v = 1\nprint(v)"));
        Assert.Equal(["5: a dotted name as a type, `g.Type`, but `f.Type` of a loop over `T.Fields` (T33)"],
            NotSupported(Fields + "void Show<T>(T value) {\n    for f in T.Fields {\n        g.Type x = f.Get(value)\n        print(x)\n    }\n}\n\nShow(Order(\"a\", 1))"));
    }

    [Fact]
    public void Two_names_over_T_Fields_are_a_type_mismatch()
    {
        // C6 with T33: two names walk the entries of a map alone
        var program = Fields + "void Show<T>(T value) {\n    for f, g in T.Fields {\n        print(1)\n    }\n}\n\nShow(Order(\"a\", 1))";
        Assert.Equal([(ErrorIds.TypeMismatch, 4)], Errors(program));
        Assert.Equal("two names walk the entries of a map, not the fields of `T` (C6, T33)", Check(program).Diagnostics.Items[0].Message);
    }

    [Fact]
    public void The_name_of_a_loop_over_T_Fields_is_redeclared_where_one_is_visible()
    {
        // V9 with T33: the loop's name is checked once, before the passes, as any loop's is, so a type with no fields, which makes no
        // pass, gets it too, and one with fields gets it once (E1)
        var program = Fields + "void Show<T>(T value) {\n    f = 1\n    for f in T.Fields {\n        print(f.Name)\n    }\n\n    print(f)\n}\n\nShow(Order(\"a\", 1))";
        Assert.Equal([(ErrorIds.Redeclared, 5)], Errors(program));
        Assert.Equal([(ErrorIds.Redeclared, 5)], Errors(program.Replace(Fields, "data Empty\n\n").Replace("Order(\"a\", 1)", "Empty")));
    }

    [Fact]
    public void An_else_after_a_loop_over_T_Fields_is_read_as_after_a_list()
    {
        // S16 with T33: the fields fail with no case, as a list's items, so an `else` after the loop is `unreachable-arm` at its line, and
        // an arm in it is refused as after a loop over a list, with a type that has fields and with one that has none
        var loop = "void Show<T>(T value) {\n    for f in T.Fields {\n        print(f.Name)\n    } else {\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.UnreachableArm, 6)], Errors(Fields + loop + "Show(Order(\"a\", 1))"));
        Assert.Equal([(ErrorIds.UnreachableArm, 6)], Errors("data Empty\n\n" + loop + "Show(Empty)"));
        var list = Errors("void Show(List<int> xs) {\n    for x in xs {\n        print(x)\n    } else {\n        IoError e => print(e)\n    }\n}\n\nShow([1])");
        Assert.NotEmpty(list);
        Assert.Equal(list.Select(e => (e.Id, e.Line + 2)).ToList(), Errors(Fields + loop.Replace("} else {\n", "} else {\n        IoError e => print(e)\n") + "Show(Order(\"a\", 1))"));
    }

    [Fact]
    public void F_Get_in_a_loop_over_T_Fields_inside_a_pass_keeps_its_check()
    {
        // T33: the outer pass's `f.Get(value)`, copied again for each pass of the inner loop, is still held to a value of `T`, one with a
        // field of that name included
        var program = "data Order(string Id, int Count)\ndata Other(string Id, int Count)\n\nvoid Show<T>(T value) {\n    for f in T.Fields {\n        for g in T.Fields {\n            print(f.Get(value))\n        }\n    }\n}\n\nShow(Order(\"a\", 1))";
        Clean(program);
        Assert.Equal([(ErrorIds.TypeMismatch, 7)], Errors(program.Replace("f.Get(value)", "f.Get(Other(\"b\", 2))")));
    }

    [Fact]
    public void A_change_in_a_pass_counts_against_what_an_earlier_part_holds()
    {
        // T33 with M7: the walk of the changes an arm makes reads the passes of a loop over `T.Fields`, which the checker read, and not
        // the loop's own body, which it did not
        var program = "data NotFound\ndata P(int A)\n\nint | NotFound Find(int id) => NotFound\n\nint Count(List<string> xs, int n) => xs.Count + n\n\nvoid Change<T>(T value) {\n    mut names = List<string>()\n    names.Add(\"a\")\n    print(Count(names, Find(2) else {\n        NotFound => {\n            for f in T.Fields {\n                names = List<string>()\n            }\n\n            5\n        }\n    }))\n}\n\nChange(P(1))";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 14)], Errors(program));
        Clean(program.Replace("        names = List<string>()", "        print(f.Name)"));
    }

    [Fact]
    public void A_name_that_only_a_loop_over_no_fields_reads_counts_as_read()
    {
        // T33: a type with no fields makes no pass, and what the body names counts as read, as a use in a branch that never runs
        var program = "data Empty\n\nvoid Show<T>(T value) {\n    label = \"field\"\n    for f in T.Fields {\n        print(label)\n    }\n}\n\nShow(Empty)";
        Clean(program);
        Assert.Equal([(ErrorIds.UnusedVariable, 4)], Errors(program.Replace("print(label)", "print(1)")));
    }

    // ---- constant type parameters (T35) -----------------------------------------------------------

    private const string Modes = "enum Mode { Plain, Loud }\nenum Color { Red }\n\n";

    [Fact]
    public void A_type_parameter_that_holds_a_constant_of_an_enum_is_read_in_each_copy()
    {
        // T35: the call writes the constant among its type arguments, a call that leaves it out takes its default, the body reads it as a
        // value of its enum, in a `match`, a lambda and a hole, a copy passes its own constant on, overloads that hold a constant of one
        // enum at a place are read as one, and a variable of the parameter's name is `redeclared` (V9); `const` is a name where L18 makes it no word
        Clean(Modes + "void Say<const Mode M>(string text) {\n    match M {\n        Mode.Plain => print(text)\n        Mode.Loud => print(\"{text}!\")\n    }\n}\n\n" +
            "void Twice<T, const Mode M = Mode.Plain>(T value) {\n    f = () => M\n    Say<M>(\"{value} {f()}\")\n}\n\nSay<Mode.Loud>(\"a\")\nTwice(1)\nTwice<string, Mode.Loud>(\"b\")\nTwice<bool>(true)\nprint(Color.Red)");
        Clean(Modes + "void Pick<const Mode M>() {\n    print(M)\n}\n\nvoid Pick<const Mode M>(int x) {\n    print(x)\n}\n\nPick<Mode.Plain>()\nPick<Mode.Loud>(1)");
        Assert.Equal([(ErrorIds.Redeclared, 6)], Errors(Modes + "void Shadow<const Mode M>() {\n    if true {\n        M = 3\n        print(M + 1)\n    }\n\n    print(M)\n}\n\nShadow<Mode.Loud>()"));
        Clean("const = 1\nprint(const)");
    }

    [Fact]
    public void A_type_parameter_that_holds_a_constant_of_an_integer_type_bool_or_char_takes_a_literal()
    {
        // T35: a call writes the constant as a literal among its type arguments, an integer with its `-`, `true` or a `char` (the owner,
        // 2026-11-02), a default is a literal too, or an expression in brackets that F12 folds, the body reads the parameter as a constant of its type, and a copy passes its own
        // constant on by name, to a parameter of its type or of a type it widens to, as T8 widens a value (the owner, 2026-11-03)
        Clean("int Scaled<const int N>(int x) => x * N\nbool Flag<const bool B>() => B\nchar Mark<const char C>() => C\n\n" +
            "void Show<const int N = 4>() {\n    print(\"{N}\")\n}\n\nvoid Pass<const int L>() {\n    Show<L>()\n    print(L + 1)\n}\n\n" +
            "print(Scaled<64>(2))\nprint(Flag<true>())\nprint(Flag<false>())\nprint(Mark<'x'>())\nShow()\nShow<-3>()\nPass<7>()");
        Clean("void Small<const byte B>() {\n    print(B)\n}\n\nSmall<255>()\nSmall<0>()");
        Clean("void Sum<const int N = (1 + 2)>() {\n    print(N)\n}\n\nSum()");
        Clean("void Wide<const long L>() {\n    print(L)\n}\n\nvoid Pass<const int N>() {\n    Wide<N>()\n}\n\nPass<7>()\nWide<7>()");
        Clean("bool Both(bool x, bool y) => x && y\n\na = 1\nc = 2\nd = 3\nprint(Both((a < 64), c > (d)))");
    }

    [Theory]
    [InlineData("void Bad<const Mode M = Color.Red>() {\n}\n\nBad()\nBad<Mode.Plain>()", "4: type-mismatch: the default is a `Color` where a `Mode` is required (T1)")]
    [InlineData("void Big<const byte N = 300>() {\n}\n\nBig()\nBig<1>()", "4: constant-overflow: 300 does not fit a `byte` (L10, T6)")]
    [InlineData("void Get<const int N = (F())>() {\n}\n\nint F() => 1\n\nGet()\nGet<1>()", "4: default-not-constant: a default value is a constant expression: a literal, a data value without fields or of constant arguments, or literals that T6 folds (F12)")]
    [InlineData("void Hold<T, const T N>() {\n}\n\nprint(1)", "4: syntax: `T` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)")]
    [InlineData("void Pair<const Mode M, const M N>() {\n}\n\nprint(1)", "4: unknown-name: no type named `M` is visible here: `M` holds a constant of `Mode` (V10, T35)")]
    [InlineData("void Show<const int N, const int M = N>() {\n    print(M)\n}\n\nShow<1>()", "4: unknown-name: no `N` is visible here (V10)")]
    [InlineData("void Name<const Unknown M>(M x) {\n    print(M)\n}\n\nName<1>(2)", "4: unknown-name: no type named `Unknown` is visible here (V10)")]
    [InlineData("void Pair<const Unknown M, const M N>() {\n}\n\nprint(1)", "4: unknown-name: no type named `Unknown` is visible here (V10)")]
    [InlineData("void Name<const Unknown M>() {\n    print(x)\n}\n\nName<1>()", "4: unknown-name: no type named `Unknown` is visible here (V10)|5: unknown-name: no `x` is visible here (V10)")]
    [InlineData("void Name<const string S>() {\n    print(S)\n}\n\nName<1>()", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)")]
    [InlineData("void Name<const string S>() {\n    print(x)\n}\n\nName<1>()", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)|5: unknown-name: no `x` is visible here (V10)")]
    [InlineData("void Name<const string S>() {\n}\n\nName<1, 2>()", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)|7: syntax: `Name` takes 1 type arguments (T19; E4 for another count)")]
    [InlineData("void Name<const string S>(int a) {\n    print(a)\n}\n\nName<1>(\"x\")", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)|8: type-mismatch: a `string` where an `int` is required (T1)")]
    [InlineData("void Name<const string S>() {\n}\n\nName()", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)|7: cannot-infer: the type arguments are neither written nor inferable from the arguments (T27)")]
    [InlineData("void Name<const string S = \"a\">() {\n}\n\nName()", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)")]
    [InlineData("void Name<const string S>() {\n}\n\nName<Missing>()", "4: syntax: `string` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<Missing>()", "7: unknown-name: no type named `Missing` is visible here (V10)")]
    [InlineData("void Real<const double D>() {\n}\n\nprint(1)", "4: syntax: `double` is no type of a constant type parameter, whose type is an integer type, `bool`, `char` or an `enum` (T35)")]
    [InlineData("void Late<const Mode M = Mode.Plain, T>(T x) {\n    print(x)\n}", "4: syntax: the type parameter `T` without a default follows one with a default (T35)")]
    [InlineData("void Typed<const Mode M>(M x) {\n}", "4: unknown-name: no type named `M` is visible here: `M` holds a constant of `Mode` (V10, T35)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<Color.Red>()", "7: type-mismatch: `Color.Red` is a value of `Color`, where `M` takes one of `Mode` (T35, T1)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<int>()", "7: type-mismatch: the type `int` stands where `M` takes a value of `Mode` (T35, T1)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<Mode.Nope>()", "7: unknown-name: `Mode` has no value `Nope` (D12, V10)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay()", "7: cannot-infer: the type arguments are neither written nor inferable from the arguments (T27)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<Mode.Plain, int>()", "7: syntax: `Say` takes 1 type arguments (T19; E4 for another count)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<Mode.Plain, Mode.Loud>()", "7: syntax: `Say` takes 1 type arguments (T19; E4 for another count)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nvoid Outer<const Mode M>() {\n    Say<M, M>()\n}\n\nOuter<Mode.Plain>()", "8: syntax: `Say` takes 1 type arguments (T19; E4 for another count)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<Mode.Plain, Nope>()", "7: syntax: `Say` takes 1 type arguments (T19; E4 for another count)")]
    [InlineData("void Two<T, const Mode M>(T x) {\n}\n\nTwo<int>(1)", "7: syntax: `Two` takes 2 type arguments (T19; E4 for another count)")]
    [InlineData("void Three<T, U, const Mode M = Mode.Plain>(T x, U y) {\n}\n\nThree<int>(1, 2)", "7: syntax: `Three` takes 2 or 3 type arguments (T19; E4 for another count)")]
    [InlineData("void Three<T, const int A = 1, const int B = 2>(T x) {\n}\n\nThree<int, 1, 2, 3>(1)", "7: syntax: `Three` takes 1 to 3 type arguments (T19; E4 for another count)")]
    [InlineData("void Other<T>() {\n}\n\nOther<Mode.Plain>()", "7: type-mismatch: `Mode.Plain` is a value of `Mode`, where a type stands (T35, T1)")]
    [InlineData("void Inner<const Color C>() {\n}\n\nvoid Outer<const Mode M>() {\n    Inner<M>()\n}\n\nOuter<Mode.Plain>()", "8: type-mismatch: `M` holds a value of `Mode`, where `C` takes one of `Color` (T35, T1)")]
    [InlineData("void Other<T>() {\n}\n\nvoid Outer<const Mode M>() {\n    Other<M>()\n}\n\nOuter<Mode.Plain>()", "8: type-mismatch: `M` holds a value of `Mode`, where a type stands (T35, T1)")]
    [InlineData("void Outer<const Mode M>() {\n    print(List<M>())\n}\n\nOuter<Mode.Plain>()", "5: type-mismatch: `M` holds a value of `Mode`, where a type stands (T35, T1)")]
    [InlineData("void Say<const Mode M>() {\n    int x = M\n    print(x)\n}\n\nSay<Mode.Plain>()", "5: type-mismatch: a `Mode` where an `int` is required (T1)")]
    [InlineData("int Scaled<const int N>(int x) => x * N\n\nprint(Scaled<true>(2))", "6: type-mismatch: `N` takes a constant of `int`, not a `bool` (T35, T1)")]
    [InlineData("void Say<const Mode M>() {\n}\n\nSay<1>()", "7: type-mismatch: `M` takes a constant of `Mode`, not an `int` (T35, T1)")]
    [InlineData("void Count<const int N>() {\n}\n\nCount<Mode.Plain>()", "7: type-mismatch: `Mode.Plain` is a value of `Mode`, where `N` takes one of `int` (T35, T1)")]
    [InlineData("void Count<const int N>() {\n}\n\nCount<int>()", "7: type-mismatch: the type `int` stands where `N` takes a value of `int` (T35, T1)")]
    [InlineData("T First<T>(List<T> items) => items[0]\n\nprint(First<64>(List<int>()))", "6: type-mismatch: a literal stands where a type is required, among a call's type arguments (T35, T1)")]
    [InlineData("void Inner<const int N>() {\n}\n\nvoid Outer<const long L>() {\n    Inner<L>()\n}\n\nOuter<1>()", "8: type-mismatch: `L` holds a value of `long`, where `N` takes one of `int` (T35, T1)")]
    [InlineData("void Small<const byte B>() {\n}\n\nSmall<300>()", "7: constant-overflow: 300 does not fit a `byte` (L10, T6)")]
    [InlineData("void Count<const uint N>() {\n}\n\nCount<-1>()", "7: constant-overflow: -1 does not fit a `uint` (L10, T6)")]
    [InlineData("bool f(bool x, bool y) => x && y\n\na = 1\nc = 2\nd = 3\nprint(f(a < 64, c > (d)))", "7: unused-variable: `c` is never read (V5)|9: argument-mismatch: the parameter `y` gets no argument and has no default (D11)|9: type-mismatch: an `int` is no function and cannot be called (F11)")]
    public void A_constant_type_argument_is_held_to_the_parameter_it_lands_on(string program, string expected)
    {
        // T35 with T1: a value of another enum or another type, a literal of another type, a type, and a constant, a literal or the
        // parameter's name among type arguments where a type stands are type-mismatch, as a value of another type for a parameter is and
        // as rustc refuses the three (E0747), and a literal that does not fit the parameter's integer type is its overflow (T6); the
        // parameter's name as a declaration's type is no type (V10, rustc's E0573); a call that writes no constant and leaves out one
        // with no default fixes nothing (T27), a count of type arguments names every count a call may write (T19), and a default before
        // a parameter with none is syntax, as Rust and C# refuse it; a constant of a type outside T35's list, a type parameter among them,
        // is syntax, where rustc gives an error of its own, and an earlier constant's name as its type is no type (V10); a default is
        // checked as a parameter's default value is, against the parameter's type (T1), its range (T6) and a constant (F12); a default, or a constant's type, that was not read gives the calls no second error, and the type of
        // a constant that names such a parameter none either, while a body whose constant's type was not read, or is outside the list, is read, and its own
        // error is reported, as before T35's refusals, and the uses of its constant none (E1); an argument past every type parameter, a
        // literal, an `enum`'s value, a constant's name or a type, carries the count alone (E1); a type argument at a constant whose type
        // was not read is not read, so its own error, an unknown name, is not reported, while a call that writes none takes the default
        // or is `cannot-infer` as for any call (T27, E1); the
        // constant is a value of its type in the body; `f(a < 64, c > (d))` is the call `a<64, c>(d)` (the owner, 2026-11-02)
        Assert.Equal(expected.Split('|'), Check(Modes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
    }

    [Theory]
    [InlineData("data Box<const Mode M>(int X)\n\nprint(1)", "4: a type parameter that holds a constant, of a `data` type (T35)")]
    [InlineData("data Box<const int N>(int X)\n\nb = Box<4>(1)\nprint(b.X)", "4: a type parameter that holds a constant, of a `data` type (T35)")]
    [InlineData("data Box<const Mode M>(int X)\n\nvoid Show(Box<Mode.Plain> b) {\n    print(b.X)\n}\n\ndata Outer(Box<Mode.Plain> B)\n\nprint(1)", "4: a type parameter that holds a constant, of a `data` type (T35)")]
    [InlineData("void F<const Mode M>(int x) {\n}\n\nvoid F<T>(T x, int y) {\n}\n\nF<int>(1, 2)", "10: overloads of `F` that hold a constant of `Mode` and a type at type argument 1 (T35, F12)")]
    [InlineData("void F<T>(T x, int y) {\n}\n\nvoid F<const Mode M>(int x) {\n}\n\nF<Mode.Plain>(1)", "10: overloads of `F` that hold a type and a constant of `Mode` at type argument 1 (T35, F12)")]
    [InlineData("void F<const Mode M>() {\n}\n\nvoid F<const Color C>(int x) {\n}\n\nF<Color.Red>(1)", "10: overloads of `F` that hold a constant of `Mode` and a constant of `Color` at type argument 1 (T35, F12)")]
    public void A_constant_type_parameter_of_a_data_type_and_overloads_that_mix_constants_are_not_supported(string program, string expected)
    {
        // T35: a `data` type's copies are no part of the build, so the type is not read and a use of it, in a call, a parameter's type
        // or a field's, carries no error of its own (E1), and a call's type argument is read before an overload is picked (F12), so
        // overloads that hold a type and a constant at one place, or constants of two types, are not read
        Assert.Equal(expected.Split('|'), NotSupported(Modes + program));
    }

    // ---- const assert (T37) -----------------------------------------------------------------------

    [Fact]
    public void A_function_named_assert_whose_type_is_named_const_is_clean()
    {
        // L18 with T37: `=>` after the `)` makes the line a function's declaration, which a call reads as any other
        Clean("data const(int A)\n\nconst assert(int x) => const(x)\n\nprint(assert(1).A)");
    }

    [Fact]
    public void A_const_assert_that_holds_is_clean()
    {
        // T37: a copy's `T.Kind`, its constant type argument and `f.Name` of a pass are known in each copy, and literals and operators
        // outside one; a generic function that no call reaches is checked in no copy; `assert` is a name elsewhere (L18)
        Clean(Modes + "data Point(int X, int Y)\n\nvoid Names<T>(T value) {\n    const assert(T.Kind == TypeKind.Data, \"{T}\")\n    for f in T.Fields {\n" +
            "        const assert(f.Name != \"Id\", \"{f.Name}\")\n    }\n}\n\nvoid Say<const Mode M>() {\n    const assert(M == Mode.Plain, \"{M}\")\n}\n\n" +
            "void Never<T>(T value) {\n    const assert(false, \"never\")\n}\n\nconst assert(-(2) < 0 && !false, \"two\")\nNames(Point(1, 2))\nSay<Mode.Plain>()\nassert = 1\nprint(assert)");
    }

    [Theory]
    [InlineData("void Need<T>(T value) {\n    const assert(T.Kind == TypeKind.Data, \"{T} is no data type\")\n}\n\nNeed(1)", "8: const-assert-failed: `Need<int>`: int is no data type (the `const assert` in `Need`, T37)")]
    [InlineData("void Say<const Mode M>() {\n    const assert(M == Mode.Plain, \"not {M}\")\n}\n\nSay<Mode.Plain>()\nSay<Mode.Loud>()", "9: const-assert-failed: `Say<Mode.Loud>`: not Loud (the `const assert` in `Say`, T37)")]
    [InlineData("void Buffer<const int N>() {\n    const assert(N > 0 && N <= 4096, \"a buffer of {N} items\")\n}\n\nBuffer<64>()\nBuffer<0>()", "9: const-assert-failed: `Buffer<0>`: a buffer of 0 items (the `const assert` in `Buffer`, T37)")]
    [InlineData("void Mark<const char C, const bool B>() {\n    const assert(B || C != 'x', \"{C} {B}\")\n}\n\nMark<'y', false>()\nMark<'x', true>()\nMark<'x', false>()", "10: const-assert-failed: `Mark<'x', false>`: x false (the `const assert` in `Mark`, T37)")]
    [InlineData("void Need<T>(T value) {\n    const assert(T.Kind == TypeKind.Data, \"{T}\")\n}\n\nvoid Outer<T>(T value) {\n    Need(value)\n}\n\nOuter(1)", "12: const-assert-failed: `Outer<int>`: int (the `const assert` in `Need`, T37)")]
    [InlineData("data Bad(int Id)\n\nvoid NoId<T>(T value) {\n    for f in T.Fields {\n        const assert(f.Name != \"Id\", \"{T}.{f.Name}\")\n    }\n}\n\nNoId(Bad(1))", "12: const-assert-failed: `NoId<Bad>`: Bad.Id (the `const assert` in `NoId`, T37)")]
    [InlineData("void Later<T>(T value) {\n    probe = () => {\n        const assert(T.Kind != TypeKind.Int, \"no {T}\")\n    }\n\n    probe()\n}\n\nLater(\"a\")\nLater(1)", "13: const-assert-failed: `Later<int>`: no int (the `const assert` in `Later`, T37)")]
    [InlineData("const assert(1 + 1 == 3, \"{1 + 1} {'x'} {true} {\"s\"} {Mode.Loud}\")", "4: const-assert-failed: 2 x true s Loud (T37)")]
    [InlineData("void Plain() {\n    const assert(false, \"plain\")\n}", "5: const-assert-failed: plain (T37)")]
    [InlineData("n = 2\nconst assert(n > 1, \"{n}\")", "5: const-assert-failed: the value of `n` is not known while the program compiles, in a condition of a `const assert` (T37)|5: const-assert-failed: the value of `n` is not known while the program compiles, in a hole of the text of a `const assert` (T37)")]
    [InlineData("void Need<T>(T value) {\n    const assert(value == value, \"x\")\n}\n\nNeed(1)", "5: const-assert-failed: the value of `value` is not known while the program compiles, in a condition of a `const assert` (T37)")]
    [InlineData("data Point(int X)\n\nvoid Show<T>(T value) {\n    for f in T.Fields {\n        const assert(true, \"{f.Get(value)}\")\n        const assert(f.Get(value) > 0, \"x\")\n    }\n}\n\nShow(Point(1))", "8: const-assert-failed: the value of `value` is not known while the program compiles, in a hole of the text of a `const assert` (T37)|9: const-assert-failed: the value of `value` is not known while the program compiles, in a condition of a `const assert` (T37)")]
    [InlineData("const assert(1, \"one\")", "4: type-mismatch: a condition is a `bool`, not an `int` (C3)")]
    [InlineData("const assert(nope > 1, \"{nope > 1}\")\nconst assert(false, \"{nope}\")", "4: unknown-name: no `nope` is visible here (V10)|4: unknown-name: no `nope` is visible here (V10)|5: unknown-name: no `nope` is visible here (V10)")]
    [InlineData("x = nope\nconst assert(x, \"a\")\nconst assert(true, \"{x}\")", "4: unknown-name: no `nope` is visible here (V10)")]
    [InlineData("void F<T>(T value) {\n    if true {\n        T = 1\n        const assert(true, \"{T}\")\n    }\n}\n\nF(1)", "6: redeclared: `T` is a type parameter of the function around it (V9)")]
    public void A_const_assert_stops_the_build_where_its_condition_is_false(string program, string expected)
    {
        // T37: a false one in a copy stops the build at the call that made the outermost copy, naming it and the function that holds
        // the `const assert`, with the text, its holes filled: a type parameter with the copy's type, a constant with its text (A2, A4);
        // outside a copy, at the statement, in a function no call reaches too; a variable or a parameter is not known while the program
        // compiles (Rust's E0435), a variable of a type parameter's name `redeclared` before its hole is read (V9), and `f.Get(value)` in a pass reads `value`, in the
        // condition and in a hole; the condition is a `bool` (C3), and a part's own
        // error is its one (E1), a variable whose type was reported included
        Assert.Equal(expected.Split('|'), Check(Modes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
    }

    [Theory]
    [InlineData("bool Check() => true\n\nconst assert(Check(), \"x\")", "6: a call in a `const assert`, which the build does not evaluate while the program compiles (T37)")]
    [InlineData("const assert([1, 2] == [1, 2], \"x\")", "4: a condition of a `const assert` beyond what the build evaluates while the program compiles: literals, constants, operators on them, `T.Kind`, `f.Name` and constant type arguments (T37)")]
    [InlineData("const assert(true, \"{1:D3}\")", "4: a format in a hole of the text of a `const assert`, `D3`, which the build writes when the program runs (X13, T37)")]
    [InlineData("const assert(true, \"{1.5}\")", "4: a hole of the text of a `const assert` beyond what the build evaluates while the program compiles: literals, constants, operators on them, `T.Kind`, `f.Name` and constant type arguments (T37)")]
    public void A_const_assert_beyond_what_the_build_evaluates_is_not_supported(string program, string expected)
    {
        // T37: the build evaluates no call while the program compiles, and of the other values those the checker folds alone
        Assert.Equal(expected.Split('|'), NotSupported(Modes + program));
    }

    [Fact]
    public void What_a_const_assert_with_a_call_names_counts_as_read()
    {
        // T37 with V5: a name in a `const assert` that the build does not evaluate is read, as in a branch that never runs (E1)
        var program = Modes + "bool Check(int x) => true\n\nn = 1\nconst assert(Check(n), \"x\")";
        Assert.Equal(["7: a call in a `const assert`, which the build does not evaluate while the program compiles (T37)"], NotSupported(program));
        Assert.Equal([(ErrorIds.UnusedVariable, 6)], Errors(program.Replace("Check(n)", "true")));
    }

    // ---- tests (Y1 to Y10; issue 586, comments 6992687784, 6993110710 and 7051499099) -------------------------------------------

    [Fact]
    public void A_second_test_of_one_name_is_syntax_at_its_line_naming_the_first()
    {
        // Y1 with E4: a test's name is its own in its file, compared by its value; the text of the second names the line of the first
        // (assumed: D3 of issue 586, comment 6992687784; for the value the owner's answers of 2026-11-20, comment 7051499099, Q10 (a)
        // of comment 6994632453)
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("test \"a\" {\n}\n\ntest \"a\" {\n}"));
        Assert.Contains("line 3", ErrorText("print(1)\n\ntest \"a\" {\n}\n\ntest \"a\" {\n}"), StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.Syntax, 6), (ErrorIds.Syntax, 8)], Errors("test \"a\" {\n}\n\ntest \"b\" {\n}\ntest \"a\" {\n}\ntest \"b\" {\n}"));
        Assert.Empty(Errors("test \"a\" {\n}\n\ntest \"b\" {\n}\n\ntest \"A\" {\n}"));
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("test \"A\" {\n}\n\ntest \"\\u0041\" {\n}")); // one name by its value
    }

    [Fact]
    public void A_check_narrows_nothing_after_it()
    {
        // Y6: after `check n != null` the variable is still nullable (N2), as Rust's `assert!` narrows no type; an `if` is the control
        // (the owner's answers of 2026-11-20, issue 586, comment 7051499099, Q9 (a) of comment 6994632453)
        Assert.Equal([(ErrorIds.NullableUnchecked, 3)], Errors("int? n = null\ncheck n != null\nprint(n + 1)"));
        Assert.Empty(Errors("int? n = null\nif n != null {\n    print(n + 1)\n}"));
    }

    [Fact]
    public void The_body_of_a_test_is_checked_as_a_function_s_body()
    {
        // Y5: a test is a function of the file with no parameter and a `void` result: it reads no top-level variable and declares none
        // (F16), sees no `args` (S13), and a case that can leave it is `unlisted-case` (O3) (assumed: D1 of issue 586, comment
        // 6992687784, and F17 and F18 of comment 6993110710)
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("x = 1\ntest \"a\" {\n    print(x)\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("x = 1\ntest \"a\" {\n    x = 2\n    print(x)\n}\nprint(x)"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], Errors("test \"a\" {\n    print(args.Count)\n}"));
        Assert.Equal([(ErrorIds.UnusedVariable, 2)], Errors("test \"a\" {\n    y = 2\n}"));
        Assert.Equal([(ErrorIds.UnlistedCase, 6)], Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\ntest \"a\" {\n    value = Find(1)\n    print(value)\n}"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("test \"a\" {\n    return 1\n}"));
        // controls: a function, a type and a constant of the file are read, and a variable of the test's own
        Assert.Empty(Errors("data Point(int X, int Y)\n\nint Twice(int n) => n * 2\n\ntest \"a\" {\n    y = Twice(2)\n    p = Point(y, 1)\n    print(p.X)\n    return\n}"));
        Assert.Empty(Errors("data NotFound\n\nint | NotFound Find(int id) => NotFound\n\ntest \"a\" {\n    value = Find(1) else {\n        NotFound => 0\n    }\n\n    print(value)\n}"));
    }

    [Theory]
    [InlineData("check 1", "type-mismatch")]
    [InlineData("check \"a\"", "type-mismatch")]
    [InlineData("bool? b = null\ncheck b", "nullable-unchecked")]
    [InlineData("void Stop() {\n}\n\ncheck Stop()", "syntax")]
    [InlineData("check true", null)]
    [InlineData("n = 2\ncheck n == 2 && n > 1", null)]
    [InlineData("bool? b = null\ncheck b != null", null)]
    public void The_condition_of_a_check_is_a_bool_as_a_condition_is(string program, string? id)
    {
        // Y6 with C3: a condition of another type is `type-mismatch` at its line, a nullable one N2's `nullable-unchecked`, and a call
        // with a `void` success O10's `syntax`, as Y6 reads a check's condition as a condition is read (the owner's answers of
        // 2026-11-20, issue 586, comment 7051499099, Q1 of comment 6992687784)
        var line = program.Split('\n').Length;
        Assert.Equal(id is null ? [] : [(id, line)], Errors(program));
    }

    [Fact]
    public void A_check_stands_in_any_code()
    {
        // Y6: in top-level code, a function, a method, a lambda and a test, in every build (the owner's answers of 2026-11-20, issue
        // 586, comment 7051499099, Q1 of comment 6992687784; assumed: F8 of comment 6993110710)
        Assert.Empty(Errors("int Twice(int n) {\n    check n >= 0\n    return n * 2\n}\n\nclass Box(int N) {\n    pub int Get() {\n        check N > 0\n        return N\n    }\n}\n\nf = (int x) => {\n    check x != 0\n    return x\n}\n\ncheck Twice(1) == 2\nprint(f(Box(1).Get()))\ntest \"a\" {\n    check Twice(2) == 4\n}"));
    }

    [Fact]
    public void The_model_keeps_each_test_in_its_order_and_each_check_s_text_and_the_types_its_failure_shows()
    {
        // Y5, Y6 with F10: the tests of the file in their order, each its function; a check's text, and for one of the six comparisons
        // whose two sides have a text (A4) the comparison and each side's type, which its failure line shows in parentheses (the owner's
        // answers of 2026-11-20, issue 586, comment 7051499099, Q1 of comment 6992687784, and F10 as comment 6994632453 said it back)
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", "class Box(int N)\n\nb = Box(1)\nnames = [\"a\"]\ncheck (names.Count == 1)\ncheck b == b\nprint(b.N)\ntest \"second\" {\n    check 1 + 1 == 2\n}\n\ntest \"first\" {\n    check \"a\" != \"b\" && true\n    check 2.5 < 3.0\n}"), diagnostics);
        var model = Checker.Check(tree, diagnostics, []).Model;
        Assert.Empty(diagnostics.Items);
        Assert.Equal(["\"second\"", "\"first\""], model.Tests.Select(t => t.Written));
        Assert.Equal(["second", "first"], model.Tests.Select(t => t.Name));
        Assert.All(model.Tests, t => Assert.Equal(Types.Void, model.TestOf(t).ReturnType));
        Assert.All(model.Tests, t => Assert.Same(t.Body, model.TestOf(t).Declaration!.BlockBody));
        Assert.All(model.Tests, t => Assert.Same(model.TestOf(t), model.FunctionOf(model.TestOf(t).Declaration!))); // the function a code generator reads

        var topLevel = tree.Statements.OfType<AssertionStatement>().ToList();
        var paren = model.AssertionOf(topLevel[0]);
        Assert.Equal("(names.Count == 1)", paren.Text);
        Assert.Same(((ParenthesizedExpression)topLevel[0].Condition).Inner, paren.Comparison);
        Assert.Equal(("int", "int"), (paren.Left!.Text, paren.Right!.Text));
        Assert.Equal(new Assertion("b == b", null, null, null), model.AssertionOf(topLevel[1])); // a class with no `Text()`

        var sum = (AssertionStatement)model.Tests[0].Body.Statements[0];
        Assert.Equal(new Assertion("1 + 1 == 2", (BinaryExpression)sum.Condition, Types.Int, Types.Int), model.AssertionOf(sum));
        var first = model.Tests[1].Body.Statements.Cast<AssertionStatement>().ToList();
        Assert.Equal(new Assertion("\"a\" != \"b\" && true", null, null, null), model.AssertionOf(first[0])); // `&&` is no comparison
        Assert.Equal(("double", "double"), (model.AssertionOf(first[1]).Left!.Text, model.AssertionOf(first[1]).Right!.Text));
    }

    [Fact]
    public void A_side_whose_value_no_print_shows_shows_none_in_the_failure()
    {
        // Y6 with F10: a side shows its value as a hole of an interpolation shows it (L6); a `Text()` without `pub` (A9, A15), a raw
        // pointer (R14) and a vector (R18), whose texts nothing shows, leave the condition its text alone; a `pub` one is the control
        // (assumed: F10 of issue 586, comment 6993110710)
        Assert.Null(Assertions("class Secret(int N) {\n    string Text() => \"s\"\n}\n\ns = Secret(1)\ncheck s == s").Single().Comparison);
        Assert.Null(Assertions("raw {\n    p = Ptr<long>(64)\n    check p == p\n}", "raw").Single().Comparison);
        Assert.Null(Assertions("v = Vector128.Create(1, 2, 3, 4)\ncheck v == v").Single().Comparison);
        var shown = Assertions("class Shown(int N) {\n    pub string Text() => \"s\"\n}\n\ns = Shown(1)\ntest \"a\" {\n    check Shown(2) != Shown(3)\n}\n\ncheck s == s").Select(a => a.Left?.Text).ToList();
        Assert.Equal(["Shown", "Shown"], shown);
    }

    /// <summary>The model's entry of each check of a program the checker reads with no error, at the top level, in a `raw` block and in a test, in their order.</summary>
    private static List<Assertion> Assertions(string program, string grants = "")
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        var model = Checker.Check(tree, diagnostics, grants.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Model;
        Assert.DoesNotContain(diagnostics.Items, d => d.IsError);
        return Flatten(tree.Statements).OfType<AssertionStatement>().Select(model.AssertionOf).ToList();

        static IEnumerable<Statement> Flatten(IEnumerable<Statement> statements) =>
            statements.SelectMany(s => s is RawBlock r ? Flatten(r.Body.Statements) : s is TestDeclaration t ? Flatten(t.Body.Statements) : [s]);
    }

    [Fact]
    public void A_change_in_a_check_meets_what_the_expression_around_it_holds()
    {
        // Y6 with the walk of `changed-while-held`: a call in a check's condition that takes `mut numbers`, in a statement of an `else`
        // arm's block, changes what the expression holds, at its line, as such a call in any statement does
        var program = "data NotFound\n\nint | NotFound Find(int id) => NotFound\n\nint Grow(mut List<int> xs) {\n    xs.Add(5)\n    return xs.Count\n}\n\nint Sum(List<int> xs, int n) => xs.Count + n\n\nmut numbers = List<int>()\nprint(Sum(numbers, Find(2) else {\n    NotFound => {\n        check CHECK\n        5\n    }\n}))";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 15)], Errors(program.Replace("CHECK", "Grow(mut numbers) == 1", StringComparison.Ordinal)));
        Assert.Empty(Errors(program.Replace("CHECK", "numbers.Count == 0", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_change_in_the_expansion_of_a_keyword_used_as_an_expression_meets_what_the_expression_around_it_holds()
    {
        // M7, J11: the statements of a use as an expression run while the expression around it holds what it read, so a call among them
        // that takes `mut numbers`, a slot's value bound in front (J5) or a statement of the use's block, is `changed-while-held`, as in a
        // statement of an `else` arm; the same uses that read `numbers` report nothing
        const string grow = "int Grow(mut List<int> xs) {\n    xs.Add(5)\n    return xs.Count\n}\n\nint Sum(List<int> xs, int n) => xs.Count + n\n\nmut numbers = List<int>()\n";
        var slot = "keyword twice <int n> {\n    m = n * 2\n    m\n}\n\n" + grow + "print(Sum(numbers, twice SLOT))";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 14)], Errors(slot.Replace("SLOT", "Grow(mut numbers)", StringComparison.Ordinal), "keywords"));
        Assert.Empty(Errors(slot.Replace("SLOT", "numbers.Count", StringComparison.Ordinal), "keywords"));
        var block = "keyword orZero <block body> {\n    body\n    0\n}\n\n" + grow + "print(Sum(numbers, orZero {\n    BODY\n}))";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 15)], Errors(block.Replace("BODY", "Grow(mut numbers)", StringComparison.Ordinal), "keywords"));
        Assert.Empty(Errors(block.Replace("BODY", "print(numbers.Count)", StringComparison.Ordinal), "keywords"));
    }

    [Fact]
    public void A_cluster_test_and_mock_are_not_supported()
    {
        // Y8: the cluster test of section 13, once at its line, its body unread; Y9: `mock`, whose answers of 2026-11-20 are not built,
        // once at its line, in a test or not (assumed: D7 of issue 586, comment 6992687784, and F20 of comment 6993110710 for `mock`)
        NotSupportedAt(1, "Y8", "test cluster 3 seed 42 {\n    a = spawn Store()\n    split 2 | 3\n    check a.Count() == 1\n}");
        Assert.Empty(Check("test cluster 3 seed 42 {\n}").Checker.Model.Tests); // no test of `kurz test`
        NotSupportedAt(2, "Y9", "test \"a\" {\n    mock Clock with FakeClock\n}");
        NotSupportedAt(1, "Y9", "mock Clock with FakeClock");
    }

    [Fact]
    public void Advance_stands_among_a_test_s_own_statements_alone()
    {
        // Y10 with F11 of issue 586, comment 6993110710: `advance` in a test's body and in a block nested in it, and nowhere else: a
        // function, the top-level code, and a lambda, a block of `on crash` and the block of an `attempt` inside a test, each read in a
        // frame of its own, are `advance-outside` at its line, with no other diagnostic, the duration's variables read (E1)
        Assert.Empty(Errors("test \"a\" {\n    d = 1s\n    advance d\n    if d > 0s {\n        advance d + 1ms\n    }\n}"));
        var worker = "actor Worker {\n    pub int Run() => 1\n}\n\n";
        foreach (var (program, line) in new[]
        {
            ("void Later() {\n    advance 1h\n}\n\ntest \"a\" {\n    Later()\n}", 2),
            ("d = 1s\nadvance d + 1ms", 2),
            ("test \"a\" {\n    f = () => {\n        advance 1h\n    }\n\n    f()\n}", 3),
            (worker + "test \"a\" {\n    w = spawn Worker() on crash (c) {\n        advance 1h\n        restart\n    }\n\n    check w.Run() == 1\n}", 7),
            (worker + "test \"a\" {\n    w = spawn Worker()\n    v = attempt {\n        advance 1h\n        return w.Run()\n    } else {\n        Crashed c => 0\n    }\n\n    check v == 1\n}", 8),
        })
        {
            Assert.Equal([(ErrorIds.AdvanceOutside, line)], ErrorsSeeingStd(program)); // `std/` declares `Crashed`, which the block and the `attempt` read
        }

        // the text the person reads at that line, which the product pass's Q6 chose (issue 655, comment 7178562787) and §11 writes:
        // the header of an error case holds the id and the line (E2), so this test holds the text
        Assert.Equal(
            ["advance-outside 2: `advance` stands among a `test` block's own statements alone (Y10)"],
            Check("void Later() {\n    advance 1h\n}\n\ntest \"a\" {\n    Later()\n}").Diagnostics.Sorted.Select(d => $"{d.Id} {d.Line}: {d.Message}"));

        // E1 with Y10: outside a test's own statements a duration of another type than `duration` gets its own error beside
        // `advance-outside`, at the one line
        Assert.Equal([(ErrorIds.TypeMismatch, 2), (ErrorIds.AdvanceOutside, 2)], Errors("void Later() {\n    advance 5\n}\n\ntest \"a\" {\n    Later()\n}"));

        // T8 with Y10: the duration is checked as any expression is, as the bound of `within` is (U40)
        foreach (var (program, id) in new[] { ("advance 1", ErrorIds.TypeMismatch), ("long n = 1\n    advance n", ErrorIds.TypeMismatch), ("duration? d = null\n    advance d", ErrorIds.NullableUnchecked) })
        {
            Assert.Equal([(id, program.Split('\n').Length + 1)], Errors($"test \"a\" {{\n    {program}\n}}"));
        }

        Assert.Equal([(ErrorIds.Syntax, 5)], Errors("void Stop() {\n}\n\ntest \"a\" {\n    advance Stop()\n}"));
    }

    [Fact]
    public void An_error_in_a_test_refuses_the_build_of_its_program()
    {
        // Y7: every command checks every test, so that an error in one refuses `kurz build` and `kurz run` of its file as an error
        // elsewhere does; the control has no error (the owner's answers of 2026-11-20, issue 586, comment 7051499099, Q5 of comment
        // 6992687784)
        var refused = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n    check 1\n}\n\nprint(1)"), [], StdRuntime.Value, testBuild: true);
        Assert.Null(refused.Program);
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], refused.Diagnostics.Items.Where(d => d.IsError).Select(d => (d.Id, d.Line)));
        var control = Builder.Compile(SourceText.FromString("program.kz", "test \"a\" {\n    check 1 == 1\n}\n\nprint(1)"), [], StdRuntime.Value, testBuild: true);
        Assert.DoesNotContain(control.Diagnostics.Items, d => d.IsError);
    }

    // ---- T.Make (T33) -------------------------------------------------------------------------------

    private const string Shapes = "data Point(int X, int Y)\ndata Named(string Name, long Size)\ndata Empty\ndata Box<T>(T Value)\ndata NotFound\n\n";

    [Fact]
    public void T_Make_is_a_call_of_the_primary_constructor_with_the_lambda_s_body_for_each_field()
    {
        // T33: an argument for each field in order, each the lambda's body checked with that field's type, `f.Name`, `f.Type` and
        // `f.Get(value)` read in it as in a pass of a loop over `T.Fields`; a generic type's own type arguments, a type with no fields,
        // a copy made in a pass for the field's type, and an outcome in an argument that leaves the function as from any call (O2); a
        // name the lambda's body reads counts as read in a copy of a type with no fields, as in a loop over no fields, so that
        // `unused-variable` does not depend on the copies (V5)
        Clean(Shapes + "T Zero<T>() => match T.Kind {\n    TypeKind.Data => T.Make(f => Zero<f.Type>())\n    TypeKind.Int => 0\n    TypeKind.Long => 0L\n    TypeKind.String => \"none\"\n}\n\n" +
            "T Copy<T>(T value) => T.Make(f => f.Get(value))\n\nint | NotFound Find(string key) => match key {\n    \"X\" => 1\n    else => NotFound\n}\n\n" +
            "T | NotFound Load<T>() => T.Make(f => Find(f.Name))\n\nT Blank<T>() => T.Make(f => 0)\n\nT Boxed<T>() => T.Make(f => 0)\n\n" +
            "print(Zero<Point>())\nprint(Zero<Named>())\nprint(Copy(Named(\"a\", 5L)))\nprint(Blank<Empty>())\nprint(Boxed<Box<long>>())\nprint(Load<Point>() else {\n    NotFound => Point(0, 0)\n})");
        Clean(Shapes + "T Blank<T>() {\n    n = 5\n    return T.Make(f => n)\n}\n\nprint(Blank<Empty>())"); // the body is made for no field, and `n` counts as read
        Clean(Shapes + "T Blank<T>() {\n    n = 5\n    return T.Make(f => n)\n}\n\nprint(Blank<Point>())"); // the positive control: read in each argument
        Assert.Equal([(ErrorIds.UnusedVariable, 8)], Errors(Shapes + "T Blank<T>() {\n    n = 5\n    return T.Make(f => 0)\n}\n\nprint(Blank<Empty>())")); // a name the body does not read
    }

    [Theory]
    [InlineData("class Maker {\n    pub int Make((int) => int f) => f(1)\n}\n\nT Odd<T>() {\n    if true {\n        T = Maker()\n        print(T.Make(f => f + 1))\n    }\n\n    return T.Make(f => 0)\n}\n\nprint(Odd<Point>())", "13: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("T Odd<T>() {\n    Maker T = Maker()\n    return T.Make(f => 0)\n}\n\nclass Maker {\n    pub int Make((int) => int f) => f(1)\n}\n\nprint(Odd<Point>())", "8: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>() {\n    T = 1\n    print(T)\n}\n\nShow<long>()", "8: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>(int T) {\n    print(T)\n}\n\nShow<long>(2)", "7: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>(List<int> items) {\n    for T in items {\n        print(T)\n    }\n}\n\nShow<long>([2])", "8: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>() {\n    (int) => int f = T => T + 1\n    print(f(1))\n}\n\nShow<long>()", "8: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>() {\n    (int) => int f = x => {\n        T = x\n        return T\n    }\n    print(f(1))\n}\n\nShow<long>()", "9: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("T Copy<T>(T value) => T.Make(T => 0)\n\nprint(Copy(Point(1, 2)))", "7: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("T Zero<T>(int T) => T.Make(f => 0)\n\nprint(1)", "7: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("T Zero<T>(int T) => T.Make(f => 0)\n\nprint(Zero<Point>(1))\nprint(Zero<Point>(2))", "7: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("int Twice<const int M>(int M) => M * 2\n\nprint(1)", "7: redeclared: `M` is a type parameter of the function around it (V9)")]
    [InlineData("void Each<T>(T value) {\n    for f in T.Fields {\n        T = 1\n        print(\"{T} {f.Get(value)}\")\n    }\n}\n\nEach(Point(1, 2))", "9: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Count<const int M>() {\n    M = 3\n    print(M)\n}\n\nCount<2>()", "8: redeclared: `M` is a type parameter of the function around it (V9)")]
    [InlineData("void Count<const int M>(int M) {\n    print(M)\n}\n\nCount<2>(1)", "7: redeclared: `M` is a type parameter of the function around it (V9)")]
    [InlineData("void Count<const int M>(List<int> items) {\n    for M in items {\n        print(M)\n    }\n}\n\nCount<2>([1])", "8: redeclared: `M` is a type parameter of the function around it (V9)")]
    [InlineData("void Count<const int M>() {\n    (int) => int f = M => M + 1\n    print(f(1))\n}\n\nCount<2>()", "8: redeclared: `M` is a type parameter of the function around it (V9)")]
    [InlineData("T Fill<T, const int M>(T value) => T.Make(M => 0)\n\nprint(Fill<Point, 2>(Point(1, 2)))", "7: redeclared: `M` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>(Map<string, int> ages) {\n    for name, T in ages {\n        print(\"{name} {T}\")\n    }\n}\n\nShow<long>(Map<string, int>())", "8: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Show<T>(int | string value) {\n    match value {\n        int T => print(T)\n        string s => print(s)\n    }\n}\n\nShow<long>(1)", "9: redeclared: `T` is a type parameter of the function around it (V9)")]
    [InlineData("void Count<const int M>(int | string value) {\n    match value {\n        int M => print(M)\n        string s => print(s)\n    }\n}\n\nCount<2>(1)", "9: redeclared: `M` is a type parameter of the function around it (V9)")]
    public void A_declaration_named_like_a_type_parameter_of_its_function_is_redeclared(string program, string expected)
    {
        // V9 with T19: a variable, inside a lambda too, a parameter, either variable of a loop, a binding of a `match` arm and a lambda's parameter cannot take
        // the name of a type parameter of the function around them, in its body and in a copy of it, one that holds a constant among them (T35), and a parameter of
        // the function from its text, where no call makes a copy too (the owner, 2026-11-07, "Refused always"), as C# refuses a method's parameter, local and `foreach`
        // variable so named (CS0412), and a lambda's parameter and a variable inside a lambda as C# did up to its language version 7.3, so `T.Make`, `T.Fields` and `T.Kind` always read the type a copy binds and `M` the constant; the declaration is the one error (E1)
        Assert.Equal(expected.Split('|'), Check(Shapes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
    }

    [Fact]
    public void A_parameter_named_like_the_type_parameter_is_what_its_name_reads_in_a_copy()
    {
        // T33, E1 (section 4, assumed with the build): in a copy, the parameter refused for the type parameter's name stands with no type, and the
        // name reads it, not the type the copy binds, in `T.Make`, in a loop over `T.Fields`, in a `match` on `T.Kind` and in `T.Kind` read as a
        // value, so that its `redeclared` is the one error; each type argument is one the bound reading refuses, and the same program without the
        // parameter is the control that shows it
        (string Program, string Control, string Bound)[] uses =
        [
            ("T Zero<T>(int T) => T.Make(f => 0)\n\nprint(Zero<Named>(1))", "T Zero<T>() => T.Make(f => 0)\n\nprint(Zero<Named>())", "7: type-mismatch: an `int` where a `string` is required (T1)"),
            ("void Each<T>(int T) {\n    for f in T.Fields {\n        print(f.Name)\n    }\n}\n\nEach<long>(1)", "void Each<T>() {\n    for f in T.Fields {\n        print(f.Name)\n    }\n}\n\nEach<long>()", "13: kind-not-read: `Each<long>`: `long` is of the kind `TypeKind.Long`, and `T.Fields` in `Each` walks the fields of a `data` type alone (T33)"),
            ("void Kind<T>(int T) {\n    match T.Kind {\n        TypeKind.Data => print(1)\n    }\n}\n\nKind<long>(1)", "void Kind<T>() {\n    match T.Kind {\n        TypeKind.Data => print(1)\n    }\n}\n\nKind<long>()", "13: kind-not-read: `Kind<long>`: `long` is of the kind `TypeKind.Long`, which no arm of the `match` on `T.Kind` in `Kind` takes (T33)"),
            ("void Show<T>(int T) {\n    bool b = T.Kind\n    print(b)\n}\n\nShow<long>(2)", "void Show<T>() {\n    bool b = T.Kind\n    print(b)\n}\n\nShow<long>()", "8: type-mismatch: a `TypeKind` where a `bool` is required (T1)"),
        ];
        foreach (var (program, control, bound) in uses)
        {
            Assert.Equal(["7: redeclared: `T` is a type parameter of the function around it (V9)"], Check(Shapes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
            Assert.Equal(bound.Split('|'), Check(Shapes + control).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
        }
    }

    [Fact]
    public void A_parameter_named_like_a_type_parameter_leaves_the_rest_of_a_copy_as_it_reads_without_it()
    {
        // T33, E1 (section 4, assumed with the build): in a copy the name of a constant's refused parameter reads that parameter, not the
        // constant's value, so that its `redeclared` is the one error, where the same program without the parameter reports the use
        Assert.Equal(["7: redeclared: `N` is a type parameter of the function around it (V9)"],
            Check(Shapes + "void F<const int N>(int N) {\n    string s = N\n    print(s)\n}\n\nF<1>(2)").Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
        Assert.Equal(["8: type-mismatch: an `int` where a `string` is required (T1)"],
            Check(Shapes + "void F<const int N>() {\n    string s = N\n    print(s)\n}\n\nF<1>()").Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));

        // the name in a type position reads the type parameter, the body of a loop over `T.Fields` and of a `match` arm on `T.Kind` are
        // checked as any block, and the copy is still made and checked, so that a loop over another type parameter's fields reports what
        // the type it binds gives: each program reports, beside the `redeclared`, what its control, the same program without the
        // parameter, reports
        (string Program, int Line, string Errors)[] rows =
        [
            ("void Zero<T>(int T) {\n    T r = 1\n    print(r)\n}\n\nZero<string>(1)", 7, "8: type-mismatch: an `int` where a `T` is required (T1)|9: no-text: a `T` has no text to print (A4, A7, A10)"),
            ("void Other<U>(U u) {\n    print(1)\n}\n\nvoid Pass<T>(int T) {\n    Other<T>(\"x\")\n}\n\nPass<long>(1)", 11, "12: type-mismatch: a `string` where a `T` is required (T1)"),
            ("void Opt<T>(int T) {\n    T? x = \"a\"\n    print(1)\n}\n\nOpt<long>(1)", 7, "8: type-mismatch: a `string` where a `T?` is required (T1)|8: unused-variable: `x` is never read (V5)"),
            ("void Each<T>(int T) {\n    for f in T.Fields {\n        int bad = \"a\"\n        print(bad)\n    }\n}\n\nEach<Named>(1)", 7, "9: type-mismatch: a `string` where an `int` is required (T1)"),
            ("void Kind<T>(int T) {\n    match T.Kind {\n        TypeKind.Data => {\n            int bad = \"a\"\n            print(bad)\n        }\n    }\n}\n\nKind<Named>(1)", 7, "10: type-mismatch: a `string` where an `int` is required (T1)"),
            ("void Each<T, U>(int T) {\n    for f in U.Fields {\n        print(f.Name)\n    }\n}\n\nEach<long, long>(1)", 7, "13: kind-not-read: `Each<long, long>`: `long` is of the kind `TypeKind.Long`, and `U.Fields` in `Each` walks the fields of a `data` type alone (T33)"),
        ];
        foreach (var (program, line, errors) in rows)
        {
            var control = program.Replace("(int T)", "()").Replace(">(1)", ">()");
            Assert.NotEqual(program, control);
            Assert.Equal([$"{line}: redeclared: `T` is a type parameter of the function around it (V9)", .. errors.Split('|')], Check(Shapes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
            Assert.Equal(errors.Split('|'), Check(Shapes + control).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
        }
    }

    [Fact]
    public void A_name_of_a_type_parameter_is_free_in_another_function()
    {
        // V9 with T19: the positive control of the test above; no declaration of its own function may take a type parameter's name,
        // while a variable of another function and a parameter of a function without type parameters may hold it, the name of one
        // that holds a constant too (T35); a variable at the outermost level of the top-level code may not share it, as F16 then
        // refuses the type parameter (the test below)
        Clean(Shapes + "T Same<T>(T value) => value\n\nvoid Show() {\n    T = 1\n    print(T)\n}\n\nvoid Echo(int T) {\n    print(T)\n}\n\nShow()\nEcho(2)\nK = 3\nprint(Same(K))");
        Clean(Shapes + "int Twice<const int M>() => M * 2\n\nint Thrice<const int N>() => N * 3\n\nvoid Show() {\n    M = 1\n    print(M)\n}\n\nShow()\nK = 3\nprint(Twice<2>() + Thrice<1>() + K)");
    }

    [Theory]
    [InlineData("int N = 3\n\nint Thrice<const int N>() => N * 3\n\nprint(N)", 9, "N")]
    [InlineData("N = 3\n\nint Thrice<const int N>() => N * 3\n\nprint(Thrice<2>() + N)", 9, "N")]
    [InlineData("int Thrice<const int N>() => N * 3\n\nmut N = 3\nprint(N)", 7, "N")]
    [InlineData("T = 1\n\nT Same<T>(T value) => value\n\nprint(Same(T))", 9, "T")]
    [InlineData("T = 1\n\nT Zero<T>() => T.Make(f => 0)\n\nprint(Zero<Point>())\nprint(T)", 9, "T")]
    [InlineData("K = 1\n\nV Pick<K, V>(K key, V value) => value\n\nprint(Pick(K, 2))", 9, "K")]
    public void A_type_parameter_takes_no_name_of_a_top_level_variable(string program, int line, string name)
    {
        // F16 with S13: a type parameter of a function, one that holds a constant among them (T35), takes no name that a variable at
        // the outermost level of the top-level code reserves, above the function or below it (F6), as a variable of the function takes
        // none (section 4, the owner, 2026-11-05); the refusal is of the declaration, with no call or with one, and the parameter's uses
        // in a copy report nothing more (E1)
        Assert.Equal([$"{line}: redeclared: `{name}` is a top-level variable, whose name a type or constant parameter of a function cannot take (S13, F16)"],
            Check(Shapes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
    }

    [Fact]
    public void A_type_parameter_may_take_the_name_of_a_variable_that_reserves_none()
    {
        // F16 (the owner, 2026-10-21): the positive control of the test above; a loop variable, a variable inside a block of the
        // top-level code and a lambda's parameter there reserve no name, so a type parameter may take it
        Clean(Shapes + "for N in [1, 2] {\n    print(N)\n}\n\nint Thrice<const int N>() => N * 3\n\nprint(Thrice<2>())");
        Clean(Shapes + "if true {\n    T = 1\n    print(T)\n}\n\nT Same<T>(T value) => value\n\nprint(Same(1))");
        Clean(Shapes + "(int) => int inc = N => N + 1\n\nint Thrice<const int N>() => N * 3\n\nprint(inc(Thrice<2>()))");
    }

    [Fact]
    public void A_copy_two_calls_share_reports_at_the_first_and_a_case_of_a_body_of_make_leaves_its_function()
    {
        // T33 (section 4, the owner, 2026-11-06): a later call with the same type arguments reads the copy the first call made, so an
        // error at the call shows at that first call alone; a case that a call in a body of `T.Make` gives beside the field's type
        // leaves the function that holds `T.Make`, as one of any argument of a call does (section 5), and is `unlisted-case` at that
        // call's line in the body, not at the function's line or at the calls that made the copies, once for the two copies that give
        // it, while a return type that lists it reads clean
        Assert.Equal([(ErrorIds.KindNotRead, 3)], Errors("T Bad<T>() => T.Make(f => 0)\n\nprint(Bad<int>())\nprint(Bad<int>())"));
        const string get = "data P(int A)\ndata Q(int B)\ndata NotFound\n\nint | NotFound Get(int x) => x\n\n";
        Assert.Equal([(ErrorIds.UnlistedCase, 8)], Errors(get + "T Build<T>() {\n    return T.Make(f => Get(1))\n}\n\nprint(Build<P>())\nprint(Build<Q>())"));
        Clean(get + "T | NotFound Build<T>() => T.Make(f => Get(1))\n\nmatch Build<P>() {\n    P p => print(p)\n    NotFound => print(\"nf\")\n}");
    }

    [Fact]
    public void The_first_call_in_the_order_the_checker_reads_makes_a_copy_and_a_fault_of_the_text_is_reported_once()
    {
        // T33 (section 4, the owner, 2026-11-06): a copy is made at the first call in the order the checker reads a file, the bodies
        // of its functions in the order of their declarations before the methods and the top-level code, so the error of a copy
        // shows at a call in a body below a call of the top-level code, in the body of the function declared first of two, at a call
        // in a method before one of the top-level code, at a call in a function before one in a method above it, in the method of the
        // class declared first of two, in the method declared first of two in one class and in the second overload of a method's name
        // before a method declared between the two overloads, as the overloads of one name are read at the first of them; with the build, a
        // fault of the function's text that two copies give is reported once, and one that differs between copies once for each
        const string bad = "void Bad<T>() {\n    match T.Kind {\n        TypeKind.Int => print(1)\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.KindNotRead, 5)], Errors("Bad<long>()\nRun()\n\nvoid Run() {\n    Bad<long>()\n}\n\n" + bad));
        Assert.Equal([(ErrorIds.KindNotRead, 6)], Errors("Bad<long>()\nA()\nB()\n\nvoid B() {\n    Bad<long>()\n}\n\nvoid A() {\n    Bad<long>()\n}\n\n" + bad));
        const string method = "class C {\n    pub void Go() {\n        Bad<long>()\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.KindNotRead, 7)], Errors("Bad<long>()\nc = C()\nc.Go()\n\n" + method + bad));
        Assert.Equal([(ErrorIds.KindNotRead, 13)], Errors("Bad<long>()\nc = C()\nc.Go()\nRun()\n\n" + method + "void Run() {\n    Bad<long>()\n}\n\n" + bad));
        const string go = " {\n    pub void Go() {\n        Bad<long>()\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.KindNotRead, 8)], Errors("c = C()\nc.Go()\nd = D()\nd.Go()\n\nclass D" + go + "class C" + go + bad));
        Assert.Equal([(ErrorIds.KindNotRead, 7)], Errors("c = C()\nc.A()\nc.B()\n\nclass C {\n    pub void B() {\n        Bad<long>()\n    }\n\n    pub void A() {\n        Bad<long>()\n    }\n}\n\n" + bad));
        Assert.Equal([(ErrorIds.KindNotRead, 16)], Errors("c = C()\nc.A()\nc.B(1)\nc.B(\"x\")\n\nclass C {\n    pub void B(int n) {\n        print(n)\n    }\n\n    pub void A() {\n        Bad<long>()\n    }\n\n    pub void B(string s) {\n        Bad<long>()\n    }\n}\n\n" + bad));
        Assert.Equal([(ErrorIds.KindNotRead, 7), (ErrorIds.KindNotRead, 8)], Errors(bad + "Bad<long>()\nBad<string>()"));
        Assert.Equal([(ErrorIds.Redeclared, 2)], Errors("void Show<T>() {\n    T = 1\n    print(T)\n}\n\nShow<long>()\nShow<int>()"));
    }

    [Theory]
    [InlineData("T Bad<T>() => T.Make(f => \"x\")\n\nprint(Bad<Point>())", "7: type-mismatch: a `string` where an `int` is required (T1)")]
    [InlineData("T Bad<T>() => T.Make(f => 0)\n\nprint(Bad<Named>())", "7: type-mismatch: an `int` where a `string` is required (T1)")]
    [InlineData("T Bad<T>() => T.Make(f => 0)\n\nprint(Bad<int>())", "9: kind-not-read: `Bad<int>`: `int` is of the kind `TypeKind.Int`, and `T.Make` in `Bad` makes a value of a `data` type alone (T33)")]
    [InlineData("data Pair(Point P, bool B)\n\nT Zero<T>() => match T.Kind {\n    TypeKind.Data => T.Make(f => Zero<f.Type>())\n    TypeKind.Int => 0\n}\n\nprint(Zero<Pair>())", "14: kind-not-read: `Zero<Pair>`: `Pair.B` of the type `bool` is of the kind `TypeKind.Bool`, which no arm of the `match` on `T.Kind` in `Zero` takes (T33)")]
    [InlineData("T Bad<T>() => T.Make((int f) => 0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make(f => 0, f => 1)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make((f, g) => 0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make(0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make<int>(f => 0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make(mut f => 0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make((mut f) => 0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make(x: f => 0)\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T.Make(mut (f => 0))\n\nprint(Bad<Point>())", "7: syntax: `T.Make` takes one lambda of one parameter with no type, `T.Make(f => ...)` (T33)")]
    [InlineData("T Bad<T>() => T?.Make(f => 0)\n\nprint(Bad<Point>())", "7: unknown-name: no `T` is visible here (V10)")]
    [InlineData("T Bad<T>() => T.Make(f => f)\n\nprint(Bad<Point>())", "7: syntax: `f` walks the fields of `T`, and stands only in `f.Name`, `f.Type` as a type and `f.Get(value)` (T33)")]
    [InlineData("int Grow(mut List<int> t) {\n    t.Add(9)\n    return 0\n}\n\nint Sum(List<int> xs, Point p) => p.X\n\nint Fill<T>(mut List<int> numbers) => Sum(numbers, T.Make(f => Grow(mut numbers)))\n\nmut list = List<int>()\nprint(Fill<Point>(mut list))", "14: changed-while-held: `numbers` is still in use while the call that takes `mut numbers` runs, and a `List<int>` is not copied: copy it into a variable of its own on a line before (M7)")]
    [InlineData("T Bad<T>(T value) => T.Make(value => 0)\n\nprint(Bad(Point(1, 2)))", "7: redeclared: `value` is visible already (V9)")]
    [InlineData("T Bad<T>(T value) => T.Make(f => f.Get(1))\n\nprint(Bad(Point(1, 2)))", "7: type-mismatch: `f.Get` reads a field of a `Point`, not of an `int` (T33, T1)")]
    public void T_Make_is_held_to_its_form_and_to_the_constructor_s_fields(string program, string expected)
    {
        // T33: each argument is checked as an argument of the constructor's call, against its field, once where several fields refuse
        // it alike; a type of another kind is `kind-not-read` at the call that made the copy, as for `T.Fields`, named by its path of
        // fields where a copy is made for a field's type, and a call with anything but one lambda of one parameter with no type is
        // `syntax`, as `f` is anywhere but its three forms, and `T?.Make` is no `T.Make` but a call after `?.`; the lambda's parameter
        // named like a variable already visible is `redeclared`, as a loop's variable is (V9); a change in an argument while the
        // expression around `T.Make` holds what it changes is `changed-while-held`, as in the constructor's call it became (M7)
        Assert.Equal(expected.Split('|'), Check(Shapes + program).Diagnostics.Sorted.Select(d => $"{d.Line}: {d.Id}: {d.Message}"));
    }

    [Fact]
    public void A_block_as_the_body_of_T_Make_s_lambda_is_not_supported()
    {
        // T33: an argument of a call is an expression, and no rule makes a block one
        Assert.Equal(["7: a block as the body of the lambda `T.Make` takes (T33)"], NotSupported(Shapes + "T Bad<T>() => T.Make(f => {\n    return 0\n})\n\nprint(Bad<Point>())"));
    }

    [Fact]
    public void Hint_BlackBox_gives_back_a_value_of_its_arguments_type_and_takes_no_type_arguments()
    {
        // F18: `T BlackBox<T>(T value)`, any value, `T` inferred from the argument (section 12, the owner, 2026-11-03, "Any value, as
        // Rust's"); type arguments are refused, as `string.Join` refuses them (assumed); `Hint` is a name every file sees, so a file's own
        // is `redeclared`, and a member of it other than `BlackBox` is no name (V10)
        Assert.Equal("int", TypeOf("n = Hint.BlackBox(1)\nprint(n)", "n"));
        Assert.Equal("byte", TypeOf("byte b = 3\nc = Hint.BlackBox(b)\nprint(c)", "c"));
        Assert.Equal("string", TypeOf("s = Hint.BlackBox(\"a\")\nprint(s)", "s"));
        Assert.Equal("List<int>", TypeOf("xs = Hint.BlackBox([1, 2])\nprint(xs)", "xs"));
        Assert.Equal("int?", TypeOf("int? x = null\ny = Hint.BlackBox(x)\nprint(y)", "y"));
        Assert.Equal("Point", TypeOf("data Point(int X, int Y)\n\np = Hint.BlackBox(Point(1, 2))\nprint(p.X)", "p"));
        Assert.Empty(Errors("n = Hint.BlackBox(value: 1)\nprint(n)"));
        Assert.Equal([(ErrorIds.Syntax, 1)], Errors("print(Hint.BlackBox<int>(1))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("print(Hint.BlackBox(1, 2))"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("print(Hint.BlackBox())"));
        Assert.Equal([(ErrorIds.CannotInfer, 1)], Errors("print(Hint.BlackBox([]))"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print(Hint.Opaque(1))"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("int Hint(int x) => x\nprint(Hint(1))"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("Hint = 1\nprint(Hint)"));
    }

    /// <summary>U1: an actor with a field, a `void` method, one with a result and a private one; a program after it starts at line 13.</summary>
    private const string ActorCounter = "actor Counter {\n    mut int count = 0\n\n    pub void Add(int n) {\n        count = count + n\n    }\n\n    pub int Get() => count\n\n    int Hidden() => count\n}\n\n";

    [Fact]
    public void An_actor_is_spawned_called_and_sent_to_in_the_top_level_statements_and_inside_an_actor()
    {
        // U2, U4, U6: the top-level statements, in a block of theirs too, spawn, wait on a call and send; U2, U6: an actor's method spawns and
        // sends (the relay); U10, U11: inside an actor its own method is called by name and through `this`, and sent to, one without `pub`
        // among them (Q23 of issue 519, comment 6881678834); U2: what follows `spawn Name(args)` applies to the reference (Q25)
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter()\nsend c.Add(1)\nprint(c.Get())\nif c.Get() > 0 {\n    c.Add(2)\n}\nfor i in 0..<2 {\n    send c.Add(i)\n}\n"));
        Assert.Empty(Errors(ActorCounter + "print(spawn Counter().Get())\n"));
        Assert.Empty(Errors(ActorCounter + "actor Maker(Counter Target) {\n    pub void Make() {\n        c = spawn Counter()\n        send c.Add(1)\n        send Target.Add(1)\n    }\n}\n\nm = spawn Maker(spawn Counter())\nm.Make()\n"));
        Assert.Empty(Errors("actor A {\n    mut int n = 0\n\n    pub void Go() {\n        Step()\n        this.Step()\n        send Step()\n        send this.Step()\n        n = this.n + 1\n    }\n\n    void Step() {\n        n = n + 1\n    }\n}\n\na = spawn A()\na.Go()\n"));
    }

    [Fact]
    public void The_arguments_of_a_spawn_are_read_as_a_calls_are()
    {
        // U2, M7: the arguments of an actor's constructor are a call's, so that one changed while another holds it is changed-while-held
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 11)], Errors("actor Keeper(List<int> Items, int N) {\n    pub int Count() => Items.Count + N\n}\n\nint Grow(mut List<int> l) {\n    l.Add(1)\n    return 1\n}\n\nmut numbers = List<int>()\nk = spawn Keeper(numbers, Grow(mut numbers))\nprint(k.Count())\n"));
    }

    [Fact]
    public void An_actors_name_called_without_spawn_is_spawn_required()
    {
        // U2: section 6, Q13
        Assert.Equal([(ErrorIds.SpawnRequired, 13)], Errors(ActorCounter + "c = Counter()\nprint(c.Get())\n"));
        Assert.Equal([(ErrorIds.SpawnRequired, 15)], Errors(ActorCounter + "actor Maker {\n    pub void Make() {\n        print(Counter().Get())\n    }\n}\n"));
    }

    [Fact]
    public void A_send_of_a_method_that_gives_a_result_is_send_result()
    {
        // U6: a result (Q12 of issue 519, comment 6847932993), through a reference and of its own method, and one that crosses no actor,
        // which a `send` drops (U12); U7: a `void` with cases beside it
        Assert.Equal([(ErrorIds.SendResult, 14)], Errors(ActorCounter + "c = spawn Counter()\nsend c.Get()\n"));
        Assert.Equal([(ErrorIds.SendResult, 8)], Errors("class Box(int N)\n\nactor A {\n    pub Box Make() => Box(1)\n}\n\na = spawn A()\nsend a.Make()\n"));
        Assert.Equal([(ErrorIds.SendResult, 4)], Errors("actor A {\n    pub int Get() => 1\n    pub void Go() {\n        send Get()\n    }\n}\n"));
        Assert.Equal([(ErrorIds.SendResult, 10)], Errors("data Full\n\nactor Store {\n    pub void | Full Add() {\n        return Full\n    }\n}\n\ns = spawn Store()\nsend s.Add()\n"));
    }

    [Fact]
    public void A_field_or_a_private_method_of_an_actor_through_its_reference_is_not_visible()
    {
        // U8: nothing outside an actor reaches its fields, read, assigned or called, those of its primary constructor among them; U9: a
        // call through a reference calls a `pub` method, waiting or sent
        Assert.Equal([(ErrorIds.NotVisible, 14)], Errors(ActorCounter + "c = spawn Counter()\nprint(c.count)\n"));
        Assert.Equal([(ErrorIds.NotVisible, 6)], Errors("actor Account(int Start) {\n    pub int Get() => Start\n}\n\na = spawn Account(1)\nprint(a.Start)\n"));
        Assert.Equal([(ErrorIds.NotVisible, 14)], Errors(ActorCounter + "c = spawn Counter()\nc.count = 1\n"));
        Assert.Equal([(ErrorIds.NotVisible, 14)], Errors(ActorCounter + "c = spawn Counter()\nc.count()\n"));
        Assert.Equal([(ErrorIds.NotVisible, 14)], Errors(ActorCounter + "c = spawn Counter()\nprint(c.Hidden())\n"));
        Assert.Equal([(ErrorIds.NotVisible, 14)], Errors(ActorCounter + "c = spawn Counter()\nsend c.Hidden()\n"));
        Assert.Equal([(ErrorIds.NotVisible, 15)], Errors(ActorCounter + "actor B(Counter Other) {\n    pub void Go() {\n        send Other.Hidden()\n    }\n}\n"));
    }

    private const string PerCache = "actor Cache per node {\n    mut int hits = 0\n\n    pub int Get() => hits\n\n    pub void Add(int n) {\n        hits = hits + n\n    }\n\n    int Hidden() => hits\n}\n\n";

    [Fact]
    public void A_per_node_actor_is_called_and_sent_to_by_its_name_from_any_code()
    {
        // U51, U52, U55 (assumed: T27, T31 and T33 of issue 519, comment 6983903100): the top-level statements, a function, another actor
        // and the actor's own methods call and send through the name, inside the actor as through `this`, which still gives a reference
        // there; its words after the name with `stack` and a policy, and `()` with no parameter, are read
        Assert.Empty(Errors(PerCache + "send Cache.Add(1)\nprint(Cache.Get())\n"));
        Assert.Empty(Errors(PerCache + "void Bump() {\n    send Cache.Add(1)\n    Cache.Add(2)\n}\n\nBump()\nprint(Cache.Get())\n"));
        Assert.Empty(Errors(PerCache + "actor Worker {\n    pub void Work() {\n        Cache.Add(3)\n        send Cache.Add(4)\n    }\n}\n\nw = spawn Worker()\nw.Work()\n"));
        Assert.Empty(Errors("actor Cache per node {\n    mut int hits = 0\n\n    pub int Get() => hits\n\n    pub void Bump() {\n        send Cache.Add(1)\n        hits = Cache.Get() + 1\n        me = this\n        print(me.Get())\n    }\n\n    pub void Add(int n) {\n        hits = hits + n\n    }\n}\n\nsend Cache.Bump()\n"));
        Assert.Empty(Errors("actor Cache per node stack 64kb on crash restart max 2 in 1s {\n    pub int Get() => 1\n}\n\nprint(Cache.Get())\n"));
        Assert.Empty(Errors("actor Cache() per node {\n    pub int Get() => 1\n}\n\nprint(Cache.Get())\n"));
    }

    [Fact]
    public void A_per_node_actors_name_stands_only_before_a_call_and_its_refusals_take_the_ids_of_their_forms()
    {
        // U51 (assumed: T31 and T32 of issue 519, comment 6983903100): `spawn` of it is `type-mismatch` (U14), a parameter of its
        // constructor and its name as a value `syntax` (E4), at the line of each, the parameter's on a line of its own, the
        // name's text naming U51 where a class's names K1; a field through
        // its name is `not-visible` (U8), and a method without `pub` (U9), as through a reference; `send` of a method with a result is
        // `send-result` (U6), as through a reference; an actor that is not `per node` keeps K7's `static-mismatch` for its name's call
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(PerCache + "c = spawn Cache()\nprint(c.Get())\n"));
        Assert.Equal([(ErrorIds.Syntax, 2)], Errors("actor Cache(\n    int Size\n) per node {\n    pub int Get() => Size\n}\n\nprint(Cache.Get())\n"));
        Assert.Equal([(ErrorIds.Syntax, 13)], Errors(PerCache + "c = Cache\nprint(c)\n"));
        Assert.EndsWith("(U51, U10; E4)", ErrorText(PerCache + "c = Cache\nprint(c)\n"), StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.Syntax, 14)], Errors(PerCache + "print(1)\nprint(Cache)\n"));
        Assert.Equal([(ErrorIds.NotVisible, 13)], Errors(PerCache + "print(Cache.hits)\n"));
        Assert.Equal([(ErrorIds.NotVisible, 13)], Errors(PerCache + "print(Cache.Hidden())\n"));
        Assert.Equal([(ErrorIds.SendResult, 13)], Errors(PerCache + "send Cache.Get()\n"));
        Assert.Equal([(ErrorIds.StaticMismatch, 13)], Errors(ActorCounter + "print(Counter.Get())\n"));
    }

    [Fact]
    public void A_per_node_actors_name_called_as_a_function_or_a_method_named_through_it_without_a_call_is_not_supported()
    {
        // U51 (assumed: a reading of the build, proposed with this record and not put to the owner): `Cache()` neither spawns nor calls,
        // and a method named without a call is a method as a value, as through a reference (U4, F11)
        Assert.StartsWith("14: ", Assert.Single(NotSupported(PerCache + "print(1)\nCache()\n")));
        Assert.StartsWith("14: ", Assert.Single(NotSupported(PerCache + "print(1)\nf = Cache.Get\n")));
    }

    [Fact]
    public void A_spawn_of_what_is_no_actor_is_type_mismatch_and_a_send_of_what_is_no_message_is_syntax()
    {
        // U14 (issue 519, comment 6866132292, Q3): `spawn` of a class, a data type or a function; a name nothing declares is
        // `unknown-name` (V10); `send` before a call of a function or of a class's method
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("class Box(int Size)\n\nb = spawn Box(1)\nprint(b.Size)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("data Box(int Size)\n\nb = spawn Box(1)\nprint(b.Size)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("int Box(int n) => n\n\nb = spawn Box(1)\nprint(b)\n"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("b = spawn Box(1)\nprint(b)\n"));
        Assert.Equal([(ErrorIds.Syntax, 5)], Errors("void Show(int n) {\n    print(n)\n}\n\nsend Show(1)\n"));
        Assert.Equal([(ErrorIds.Syntax, 7)], Errors("class Box {\n    pub void Show() {\n        print(1)\n    }\n}\n\nsend Box().Show()\n"));

        // U14: `spawn` on its own, its reference dropped, is a value on its own (F5, Q21 of issue 519, comment 6868154068); with a name it
        // is a declaration
        Assert.Equal([(ErrorIds.Syntax, 13)], Errors(ActorCounter + "spawn Counter()\n"));
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter()\nprint(c.Get())\n"));
    }

    [Theory]
    [InlineData(1, "U1", "actor A per Id {\n}\n")]
    [InlineData(1, "U1", "actor A stack 8mb per Id {\n}\n")]
    [InlineData(1, "U27, U28", "actor A per Id on crash (c) {\n    restart\n} {\n}\n")]
    [InlineData(1, "U1", "actor A per Id on crash stop {\n}\n")]
    [InlineData(1, "U1, U51", "actor A per cluster {\n}\n")]
    [InlineData(1, "U1", "actor A per node per node {\n}\n")]
    [InlineData(1, "U1", "actor A per node inbox drop {\n}\n")]
    [InlineData(1, "U27, U28", "actor A per node on crash (c) {\n    restart\n} {\n}\n")]
    [InlineData(1, "U1, T19", "actor A<T> per node {\n}\n")]
    [InlineData(1, "U1, T19", "actor A<T> {\n}\n")]
    [InlineData(1, "U1, T19", "actor Pair<T>(T First) {\n}\n\np = spawn Pair<int>(1)\nprint(p)\n")]
    [InlineData(2, "U1", "actor A {\n    static int X = 1\n}\n")]
    [InlineData(2, "U1", "actor A {\n    pub static int Get() => 1\n}\n")]
    [InlineData(2, "U9", "actor A {\n    prot void Go() {\n    }\n}\n")]
    [InlineData(1, "U1", "static actor A {\n}\n")]
    public void What_an_actor_declares_beyond_its_rules_is_not_supported(int line, string rule, string program)
    {
        // U1: the clauses after the name (section 6, Q1 of issue 519, comment 6866132292), but `stack` and the words of a policy (U27), so the
        // block of `on crash` and a `per` actor's policy among them (Q15 of 2026-11-13), a modifier of the actor, type parameters, which
        // Q26 of comment 6882624606 lets an actor declare and the build does not read; `static` members, which U1 reads
        // as K18 reads a class's and the build does not read; U9: a modifier of a method but `pub`, which Q26 lets a method take as a class's
        // does and the build does not read; `spawn` of an actor with type parameters, with its type arguments (U2, U14), its arguments read
        // loosely (E1)
        NotSupportedAt(line, rule, program);
    }

    private const string StoreFace = "interface Store {\n    long Get(string key)\n}\n\n";

    [Fact]
    public void An_actor_s_reference_is_a_value_of_an_interface_the_actor_implements()
    {
        // U1 (#519, comment 7211586386, I1 (a), chosen 2026-11-27, comment 7215317481): an actor names an interface after its name, and its
        // reference is a value of that interface and of no other; the interface declared before or after it, and its methods implemented
        // as a class implements them, `missing-member` where one lacks (K7) (assumed, as §6 marks them)
        const string cache = "actor Cache : Store {\n    pub long Get(string key) => 5\n}\n\n";
        Assert.Empty(Errors(StoreFace + cache + "long Read(Store s) => s.Get(\"a\")\n\nc = spawn Cache()\nprint(Read(c))\n"));
        Assert.Empty(Errors(cache + StoreFace + "Store s = spawn Cache()\nprint(s.Get(\"a\"))\n"));
        Assert.Equal([(ErrorIds.MissingMember, 5)], Errors(StoreFace + "actor Cache : Store {\n}\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(StoreFace + "actor Other {\n}\n\nStore s = spawn Other()\nprint(s.Get(\"a\"))\n"));

        // I2 (a), chosen 2026-11-27, comment 7215317481: every call through the interface waits, so `send` before one is `syntax`, its text naming the interface's method
        // (comment 7211645920, item 5), while `send` before the actor's own reference stands
        const string sink = "interface Logger {\n    void Note(string s)\n}\n\nactor Sink : Logger {\n    pub void Note(string s) {\n        print(s)\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.Syntax, 12)], Errors(sink + "Logger l = spawn Sink()\nsend l.Note(\"a\")\n"));
        Assert.Contains("`Logger.Note` is a call through an interface", ErrorText(sink + "Logger l = spawn Sink()\nsend l.Note(\"a\")\n"));
        Assert.Empty(Errors(sink + "k = spawn Sink()\nsend k.Note(\"a\")\n"));
    }

    [Fact]
    public void The_methods_of_an_interface_an_actor_implements_take_and_give_what_crosses_into_an_actor()
    {
        // U1 with U9 and U12 (#519, comment 7211586386, I3 (a), chosen 2026-11-27, comment 7215317481): a call through the interface on an actor is a message with no word
        // at its arguments but `move` where the parameter is written `move` (U12; #39, comment 7220200988, "Yes, it crosses"), and none
        // at its result, so the interface's methods are held at the actor's interface to what crosses with no word: a parameter not
        // written `move` and a result that cross (I3 (a)), a parameter whose type crosses only with `copy` or `move` and is not written
        // `move` being `send-needs-word`, and no `mut` parameter (assumed: a reading of I3), each refused at the line that names the
        // interface
        const string bag = "class Bag(mut int N)\n\n";
        Assert.Equal([(ErrorIds.SendNeedsWord, 7)], Errors(bag + "interface Filler {\n    void Fill(Bag b)\n}\n\nactor Worker : Filler {\n    pub void Fill(Bag b) {\n        print(b.N)\n    }\n}\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 7)], Errors(bag + "interface Maker {\n    Bag Make()\n}\n\nactor Worker : Maker {\n    pub Bag Make() => Bag(1)\n}\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 5)], Errors("interface Taker {\n    void Take(mut int n)\n}\n\nactor T : Taker {\n    pub void Take(mut int n) {\n        n = 1\n    }\n}\n"));
        Assert.Empty(Errors("interface Namer {\n    string Name(string prefix)\n}\n\nactor P : Namer {\n    pub string Name(string prefix) => prefix\n}\n"));

        // the texts: item 5 of the product pass (comment 7211645920), kept by the owner (Q8, comment 7215317481), for a parameter and,
        // with "gives", for a result; a type that never crosses keeps the same head with its reason, a result's text naming its way
        // back to the caller, as the result's `pointer-crosses` does (assumed)
        Assert.Equal("`Worker` implements `Filler`, whose method `Fill` takes `Bag`, which crosses into an actor only with `copy` or `move` (U12)",
            ErrorText(bag + "interface Filler {\n    void Fill(Bag b)\n}\n\nactor Worker : Filler {\n    pub void Fill(Bag b) {\n        print(b.N)\n    }\n}\n"));
        Assert.Equal("`Worker` implements `Maker`, whose method `Make` gives `Bag`, which crosses into an actor only with `copy` or `move` (U12)",
            ErrorText(bag + "interface Maker {\n    Bag Make()\n}\n\nactor Worker : Maker {\n    pub Bag Make() => Bag(1)\n}\n"));
        Assert.StartsWith("`Worker` implements `Caller`, whose method `Call` takes `(int) => int`, which never crosses into an actor: it reaches a function value",
            ErrorText("interface Caller {\n    void Call((int) => int f)\n}\n\nactor Worker : Caller {\n    pub void Call((int) => int f) {\n        print(f(1))\n    }\n}\n"));
        Assert.StartsWith("`Worker` implements `Shop`, whose method `Find` gives `Store`, which never crosses back to the caller: it reaches",
            ErrorText(StoreFace + "interface Shop {\n    Store Find()\n}\n\nclass Fixed : Store {\n    pub long Get(string key) => 7\n}\n\nactor Worker : Shop {\n    pub Store Find() => Fixed()\n}\n"));
        Assert.StartsWith("`n` of `Taker.Take` is a `mut` parameter, and a call through `Taker` on the actor `T` is a message",
            ErrorText("interface Taker {\n    void Take(mut int n)\n}\n\nactor T : Taker {\n    pub void Take(mut int n) {\n        n = 1\n    }\n}\n"));

        // the same interface on a class alone holds nothing to the crossing (K6)
        Assert.Empty(Errors(bag + "interface Filler {\n    void Fill(Bag b)\n}\n\nclass Worker : Filler {\n    pub void Fill(Bag b) {\n        print(b.N)\n    }\n}\n"));
    }

    [Fact]
    public void Each_parameter_and_result_of_an_interface_an_actor_implements_that_does_not_cross_gets_its_error()
    {
        // U1 with U16 (the owner, 2026-11-27, #39, comment 7220200988, "Each parameter, U16's order (Recommended)"): at the line that
        // names the interfaces, each parameter and each result that does not cross gets its one error, a second method's and a second
        // interface's too; on one parameter `send-needs-word` comes before `mut-in-message`, as on a call's argument, and
        // `pointer-crosses` before both
        const string worker = "class Bag(mut int N)\n\ninterface Filler {\n    void Fill(Bag b, mut int n)\n    Bag Make()\n}\n\ninterface Taker {\n    void Take(mut int n)\n}\n\n"
            + "actor Worker : Filler, Taker {\n    pub void Fill(Bag b, mut int n) {\n        n = b.N\n    }\n\n    pub Bag Make() => Bag(1)\n\n    pub void Take(mut int n) {\n        n = 1\n    }\n}\n";
        Assert.Equal([(ErrorIds.SendNeedsWord, 12), (ErrorIds.MutInMessage, 12), (ErrorIds.SendNeedsWord, 12), (ErrorIds.MutInMessage, 12)], Errors(worker));
        Assert.Equal([(ErrorIds.SendNeedsWord, 7)], Errors("class Bag(mut int N)\n\ninterface Filler {\n    void Fill(mut Bag b)\n}\n\nactor Worker : Filler {\n    pub void Fill(mut Bag b) {\n        b = Bag(1)\n    }\n}\n"));
        Assert.Equal([(ErrorIds.PointerCrosses, 5)], Errors("interface Keeper {\n    void Keep(mut long* q)\n}\n\nactor K : Keeper {\n    pub void Keep(mut long* q) {\n        print(1)\n    }\n}\n", "raw"));
    }

    [Fact]
    public void A_parameter_written_move_of_an_interface_an_actor_implements_crosses_with_the_move_at_the_call()
    {
        // U1 with U12 (the owner, 2026-11-27, #39, comment 7220200988, "Yes, it crosses (Recommended)"): a parameter written `move` of
        // the interface's method crosses, the call through the interface carrying `move` at its argument, as `move-at-call` asks; a
        // value that no word makes cross stays `send-needs-word` at the line that names the interface
        const string till = "class Cart(mut int Items)\n\ninterface Till {\n    void Add(move Cart c)\n}\n\nactor Shop : Till {\n    pub void Add(move Cart c) {\n        print(c.Items)\n    }\n}\n\nTill t = spawn Shop()\nk = Cart(1)\n";
        Assert.Empty(Errors(till + "t.Add(move k)\n"));
        Assert.Equal([(ErrorIds.MoveAtCall, 15)], Errors(till + "t.Add(k)\nprint(k.Items)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 5)], Errors("interface Caller {\n    void Call(move (int) => int f)\n}\n\nactor W : Caller {\n    pub void Call(move (int) => int f) {\n        print(f(1))\n    }\n}\n"));
    }

    [Fact]
    public void Arguments_after_an_interface_after_a_class_s_or_an_actor_s_name_are_syntax()
    {
        // K10 and U1 (the owner, 2026-11-27, #39, comment 7220200988, "syntax, a language error (Recommended)"): an interface has no
        // constructor to take arguments, after a class's name and after an actor's alike; the same lists without them stand
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("interface Shape {\n    int Area()\n}\nclass Dot : Shape() {\n    pub int Area() => 1\n}\n\nprint(1)"));
        Assert.Equal([(ErrorIds.Syntax, 4)], Errors("interface I {\n}\n\nactor A : I(1) {\n}\n"));
        Assert.Empty(Errors("interface Shape {\n    int Area()\n}\nclass Dot : Shape {\n    pub int Area() => 1\n}\n\nprint(Dot().Area())"));
        Assert.Empty(Errors("interface I {\n}\n\nactor A : I {\n}\n"));
    }

    [Fact]
    public void A_call_through_an_interface_an_actor_implements_waits_on_that_actor()
    {
        // U56 with U1 (T46 (a); #519, comment 7211586386, I1 (a), chosen 2026-11-27, comment 7215317481): a call through an interface reaches every actor that implements
        // it, so an actor's method that calls through it on another of its own actors is a loop, whose text names the interface's method
        // beside the actor's (comment 7211645920, Q7 (a), chosen the same day), and one whose interface only a class implements is not
        const string pinger = "interface Pinger {\n    int Ping()\n}\n\n";
        const string loop = pinger + "actor A : Pinger {\n    pub int Ping() => 1\n\n    pub int Go() {\n        Pinger p = spawn A()\n        return p.Ping()\n    }\n}\n";
        Assert.Equal([(ErrorIds.CallLoop, 10)], Errors(loop));
        Assert.StartsWith("`A.Go` waits on `A.Ping` through `Pinger.Ping` (line 10), a call of another `A`", ErrorText(loop));
        Assert.Empty(Errors(pinger + "class B : Pinger {\n    pub int Ping() => 1\n}\n\nactor A {\n    pub int Go() {\n        Pinger p = B()\n        return p.Ping()\n    }\n}\n"));
    }

    [Fact]
    public void An_arm_of_an_actor_s_type_tests_the_reference_a_value_of_its_interface_holds()
    {
        // C4 with U1 (#519, comment 7211586386, I4 (a), chosen 2026-11-27, comment 7215317481): an arm of an actor that implements the subject's interface takes the values
        // that hold its references, as a class's arm takes its instances, and covers no case (O8); an actor that does not implement it is no
        // case
        const string cache = "actor Cache : Store {\n    pub long Get(string key) => 5\n}\n\n";
        Assert.Empty(Errors(StoreFace + cache + "long Kind(Store s) => match s {\n    Cache c => c.Get(\"a\")\n    else => 0\n}\n\nprint(Kind(spawn Cache()))\n"));
        Assert.Empty(Errors(StoreFace + cache + "long Kind(Store | int s) => match s {\n    Cache c => c.Get(\"a\")\n    Store o => 1\n    int n => n\n}\n\nprint(Kind(3))\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(StoreFace + "actor Other {\n}\n\nlong Kind(Store s) => match s {\n    Other o => 1\n    else => 0\n}\n"));
    }

    [Fact]
    public void The_stack_clause_of_an_actor_is_a_literal_of_bytes_read_as_a_long()
    {
        // U1 (the owner, 2026-11-15, #519, comment 6892812780, Q3, "Build it now"): `stack` takes L14's literal of bytes, read as a `long`,
        // so that a fraction that falls on no byte is `inexact-literal` and a size past the largest `long` is `constant-overflow`, each
        // at the clause's line; any size a `long` holds is read, since the runtime rounds it up with no message (Q7)
        Assert.Empty(Errors("actor A stack 8mb {\n    pub int Get() => 1\n}\n\na = spawn A()\nprint(a.Get())\n"));
        Assert.Empty(Errors("actor A stack 1kb {\n}\n"));
        Assert.Empty(Errors("actor A stack 8gb {\n}\n")); // past the largest `int`
        Assert.Equal([(ErrorIds.InexactLiteral, 1)], Errors("actor A stack 0.1kb {\n}\n"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 1)], Errors("actor A stack 9000000000gb {\n}\n"));
    }

    [Fact]
    public void The_words_of_a_crash_policy_are_read_at_spawn_and_after_an_actors_name()
    {
        // U25, U27 (section 6, "Policy at `spawn`"; comment 6902210646, Q2 to Q4): `restart`, `stop` and `escalate` at `spawn` and after an
        // actor's name, the type's default, which a `spawn`'s own policy overrides, each read
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter() on crash stop\nprint(c.Get())\n"));
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter() on crash escalate\nprint(c.Get())\n"));
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter() on crash restart after 1ms max 2 in 1min\nprint(c.Get())\n"));
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter() on crash restart max 1 in 1ns after 30s\nprint(c.Get())\n")); // each bound itself
        Assert.Empty(Errors(ActorCounter + "print(spawn Counter() on crash stop)\n"));
        Assert.Empty(Errors("actor A stack 8mb on crash restart after 5ms max 3 in 1min {\n    pub int Get() => 1\n}\n\na = spawn A()\nprint(a.Get())\nb = spawn A() on crash stop\nprint(b.Get())\n"));
        Assert.Empty(Errors("actor A on crash escalate {\n}\n"));
    }

    [Theory]
    [InlineData("after 5")] // U26: the first pause is a duration (T1)
    [InlineData("after 5kb")]
    [InlineData("after 0.5")]
    [InlineData("after 0ms")] // U26: above 0 (assumed, as Akka's backoff supervisor)
    [InlineData("after -1ms")]
    [InlineData("after 31s")] // U26: at most the cap of 30 s (the owner, 2026-11-16, #519, comment 6919351399, "Compile error")
    [InlineData("max 0 in 1min")] // U26: a count of at least 1 (assumed, U26)
    [InlineData("max -2 in 1min")]
    [InlineData("max 2.5 in 1min")] // U26: the count is an `int` (T1)
    [InlineData("max 2kb in 1min")]
    [InlineData("max 2 in 5")] // U26: the window is a duration above 0 (assumed, as Erlang's period)
    [InlineData("max 2 in 0s")]
    [InlineData("after 1ms max 0 in 1min")]
    public void A_knob_of_a_crash_policy_that_is_no_value_of_its_kind_is_type_mismatch(string knobs)
    {
        // U26 (section 6, "Policy at `spawn`"): the duration of `after` and of `in` and the count of `max`, at `spawn` and after an actor's
        // name (U27), each at the line of its value
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(ActorCounter + $"c = spawn Counter() on crash restart {knobs}\nprint(c.Get())\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors($"actor A on crash restart {knobs} {{\n}}\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors($"actor A stack 8mb on crash restart {knobs} {{\n}}\n\na = spawn A() on crash stop\nprint(a)\n"));
    }

    [Fact]
    public void A_knob_of_a_crash_policy_keeps_the_errors_of_its_literal_and_is_read_after_the_arguments()
    {
        // U26, L10, L14: a literal's own error stands in a knob as it does elsewhere; U16 (Q27 of comment 6881678834): the policy, written
        // after the arguments, is read after them, so that an argument's error is the one reported
        Assert.Equal([(ErrorIds.InexactLiteral, 13)], Errors(ActorCounter + "c = spawn Counter() on crash restart after 0.5ns\nprint(c.Get())\n"));
        Assert.Equal([(ErrorIds.ConstantOverflow, 13)], Errors(ActorCounter + "c = spawn Counter() on crash restart max 3000000000 in 1min\nprint(c.Get())\n"));
        Assert.Equal([(ErrorIds.UnknownName, 4)], Errors("actor B(int N) {\n}\n\nb = spawn B(nope) on crash restart max 0 in 1min\nprint(b)\n"));
    }

    [Theory]
    [InlineData(3, "class B(int X)\n\nactor A : B {\n}\n")]
    [InlineData(4, "actor B {\n}\n\nactor A : B {\n}\n")]
    [InlineData(1, "actor A(int X) equal by X {\n}\n")]
    [InlineData(2, "actor A {\n    pub A() {\n    }\n}\n")]
    [InlineData(4, "actor A {\n}\n\nclass B : A\n")]
    [InlineData(1, "actor A : A {\n}\n")]
    [InlineData(1, "actor A : B {\n}\n\nactor B : A {\n}\n", 4)]
    [InlineData(1, "actor A<T>(int X) equal by X {\n}\n")]
    [InlineData(1, "actor A<T> : List<T> {\n}\n")]
    [InlineData(6, "interface IShape {\n}\n\nclass Box(int N)\n\nactor A : IShape, Box {\n}\n")]
    [InlineData(4, "interface IShape {\n}\n\nactor A(int X) : IShape equal by X {\n}\n")]
    public void What_no_actor_declares_is_syntax(int line, string program, int also = 0)
    {
        // U1: a base after an actor's name and an actor after a class's `:` (Q26 of issue 519, comment 6881678834, assumed: the id); U2:
        // `equal by` and a constructor in the body (Q26), since the actor's `==` and its constructor are U2's. An actor the file declares,
        // read or not, after an actor's name is a base, so that one that is its own base, and each of two that are each the other's, gets
        // it; the language's error of a declaration stands in place of the build's `not supported` of another part, its type parameters or
        // an interface (README, "What the checker does not read"); a type after the name that names the actor's type parameter is read in
        // its scope (T19)
        List<(string, int)> expected = [(ErrorIds.Syntax, line)];
        if (also != 0)
        {
            expected.Add((ErrorIds.Syntax, also));
        }

        Assert.Equal(expected, Errors(program));
    }

    [Fact]
    public void A_name_nothing_declares_after_an_actors_name_is_unknown_name()
    {
        // V10, as U14 reads a name after `spawn` that nothing declares; a type parameter of the actor that holds a constant names no type
        // (T35)
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("actor A : Nope {\n}\n"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("actor A<const int N> : N {\n}\n"));
    }

    [Fact]
    public void A_static_field_of_an_actor_that_is_mut_or_holds_a_class_is_static_state()
    {
        // U1, as K18 reads a class's `static` field (U1, assumed: K18's reading of `static` state); an immutable one of another type is the
        // build's limit (What_an_actor_declares_beyond_its_rules_is_not_supported)
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("actor A {\n    static mut int n = 0\n}\n"));
        Assert.Equal([(ErrorIds.StaticState, 4)], Errors("class Box(int N)\n\nactor A {\n    static Box b = Box(1)\n}\n"));
        Assert.Equal([(ErrorIds.StaticState, 4)], Errors("class Box(int N)\n\nactor A {\n    static List<Box> boxes = []\n}\n"));

        // K18 by its written type (the owner, 2026-11-15, issue 519, comment 6891937666, "Written type, Rust"): an interface's type that no
        // class implements, a function type, and the actor's type parameter, read in its scope (T19), no `unknown-name`; the language's
        // error stands in place of the build's `not supported` of a generic actor (E1)
        Assert.Equal([(ErrorIds.StaticState, 5)], Errors("interface I {\n}\n\nactor A {\n    static I? x = null\n}\n"));
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("actor A {\n    static () => int f = () => 1\n}\n"));
        Assert.Equal([(ErrorIds.StaticState, 2)], Errors("actor A<T> {\n    static List<T> xs = []\n}\n"));
    }

    [Fact]
    public void A_construct_that_breaks_two_rules_of_actors_is_the_first_error_read()
    {
        // U16 (Q27 of issue 519, comment 6881678834): its form, the name after `spawn`, whom the call reaches, its arguments, then its result;
        // the form is the parser's, `spawn Box` and `x = send c.Get()` among its rows (ParserTests) and the cases of U16. `spawn Box()` of a
        // class whose constructor takes an argument: the name's `type-mismatch`, not the arguments' `argument-mismatch`
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("class Box(int Size)\n\nb = spawn Box()\nprint(b)\n"));
        Assert.Equal([(ErrorIds.SpawnRequired, 5)], Errors("actor Counter(int Start) {\n    pub int Get() => Start\n}\n\nc = Counter(\"x\")\nprint(c.Get())\n"));
        Assert.Equal([(ErrorIds.NotVisible, 14)], Errors(ActorCounter + "c = spawn Counter()\nsend c.Hidden()\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 10)], Errors("actor A {\n    pub int Bump(mut int n) {\n        n = n + 1\n        return n\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Bump(mut x)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 4)], Errors("actor A {\n    pub void Go() {\n        mut x = 1\n        send Bump(mut x)\n        print(x)\n    }\n\n    int Bump(mut int n) {\n        n = n + 1\n        return n\n    }\n}\n"));

        // U16, its stage of the arguments: an argument's own error, then `send-needs-word` (U12) of a mutable class instance, one a field
        // reaches among them, of a function value, an interface's value and what reaches one (the owner, 2026-11-15, #519, comment
        // 6896192351, Q5), then `mut-in-message`, through a reference and in a `send` of the actor's own method (the owner, 2026-11-14,
        // #519, comment 6884160133, item 6); a lambda whose captures cross crosses, so that `mut-in-message` stands (Q5)
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors("actor A {\n    pub void Bump(mut int n, int k) {\n        n = n + k\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Bump(mut x, \"k\")\nprint(x)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors("class Box(mut int N)\n\nactor A {\n    pub void Take(Box b, int k) {\n        print(b.N + k)\n    }\n}\n\na = spawn A()\nsend a.Take(Box(1),\n    \"k\")\n")); // the second argument's own error before the first's `send-needs-word`
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors("class Box(mut int N)\n\nactor A {\n    pub void Take(mut int n, Box b) {\n        n = n + b.N\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Box(1))\nprint(x)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 6)], Errors("class Box(mut int N)\n\nactor A {\n    pub void Go() {\n        mut x = 1\n        send Take(mut x, Box(1))\n        print(x)\n    }\n\n    void Take(mut int n, Box b) {\n        n = n + b.N\n    }\n}\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 13)], Errors("class Cell(mut int N)\n\nclass Box(Cell C)\n\nactor A {\n    pub void Take(mut int n, Box b) {\n        n = n + b.C.N\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Box(Cell(1)))\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 9)], Errors("actor A {\n    pub void Run(mut int n, (int) => int f) {\n        n = f(n)\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Run(mut x, k => k + 1)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 4)], Errors("actor A {\n    pub void Go() {\n        mut x = 1\n        send Run(mut x, k => k + 1)\n        print(x)\n    }\n\n    void Run(mut int n, (int) => int f) {\n        n = f(n)\n    }\n}\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors("class Box(() => int F)\n\nactor A {\n    pub void Take(mut int n, Box b) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Box(() => 2))\nprint(x)\n")); // a class whose field holds a function value, by its written type
        Assert.Equal([(ErrorIds.SendNeedsWord, 6)], Errors("class Box(() => int F)\n\nactor A {\n    pub void Go() {\n        mut x = 1\n        send Take(mut x, Box(() => 2))\n        print(x)\n    }\n\n    void Take(mut int n, Box b) {\n        n = n + 1\n    }\n}\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 14)], Errors("class Cell(mut int N)\n\nclass Box(weak Cell? C)\n\nactor A {\n    pub void Take(mut int n, Box b) {\n        n = n + 1\n    }\n}\n\nc = Cell(1)\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Box(c))\nprint(x)\nprint(c.N)\n")); // a weak reference to a mutable class instance
        Assert.Equal([(ErrorIds.SendNeedsWord, 14)], Errors("interface I {\n}\n\nclass Box(int N) : I\n\nactor A {\n    pub void Take(mut int n, I b) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Box(1))\nprint(x)\n")); // an interface's type, read by its written type
        Assert.Equal([(ErrorIds.SendNeedsWord, 13)], Errors("class Base(int N)\n\nclass Cell(int K, mut int M) : Base(K)\n\nactor A {\n    pub void Take(mut int n, Base b) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Cell(1, 2))\nprint(x)\n")); // a class derived from the parameter's, with a `mut` field (K6)
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors("class Cell(mut int N)\n\nactor A {\n    pub void Take(mut int n, List<Cell> cs) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, [Cell(1)])\nprint(x)\n")); // a list's items
        Assert.Equal([(ErrorIds.SendNeedsWord, 13)], Errors("class Cell(mut int N)\n\ndata Pair(Cell C, int K)\n\nactor A {\n    pub void Take(mut int n, Pair p) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Pair(Cell(1), 2))\nprint(x)\n")); // a data value's fields
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors("class Cell(mut int N)\n\nactor A {\n    pub void Take(mut int n, Map<string, Cell> m) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Map<string, Cell>())\nprint(x)\n")); // a map's values
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors("class Cell(mut int N)\n\nactor A {\n    pub void Take(mut int n, int | Cell c) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Cell(1))\nprint(x)\n")); // a union's cases

        // U16 after `send-needs-word`: `move`, whose check passes for a variable of the code, and `mut-in-message`, the argument written
        // first first (the owner, 2026-11-15, issue 519, comment 6891937666, item 4; `move-reachable` against it,
        // Move_and_mut_in_message_are_read_by_argument_order_after_send_needs_word)
        const string Take = "class Box(mut int N)\n\nactor A {\n    pub void Take(Box bx, mut int n) {\n        n = n + bx.N\n    }\n\n    pub void Give(mut int n, Box bx) {\n        n = n + bx.N\n    }\n}\n\na = spawn A()\nmut x = 1\nb = Box(1)\n";
        Assert.Equal([(ErrorIds.MutInMessage, 16)], Errors(Take + "send a.Take(move b, mut x)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 16)], Errors(Take + "send a.Give(mut x, move b)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 17)], Errors(Take + "send a.Give(mut x,\n    b)\nprint(x)\n")); // `send-needs-word` before an earlier argument's `mut-in-message`
        Assert.Equal([(ErrorIds.MutInMessage, 16)], Errors(Take + "send a.Give(mut x, copy b)\nprint(x)\n"));
        // an argument's own `mut-at-call` (M7) stands alone, before the stage's `send-needs-word` and `mut-in-message`, a `move` or a
        // `copy` into a `mut` parameter among them (E1, U16)
        const string Set = "class Box(mut int N)\n\nactor A {\n    pub void Set(mut Box bx) {\n        bx.N = 2\n    }\n\n    pub void Take(Box bx) {\n        print(bx.N)\n    }\n}\n\na = spawn A()\n";
        Assert.Equal([(ErrorIds.MutAtCall, 15)], Errors(Set + "b = Box(1)\nsend a.Set(move b)\n"));
        Assert.Equal([(ErrorIds.MutAtCall, 15)], Errors(Set + "b = Box(1)\na.Set(copy b)\n"));
        Assert.Equal([(ErrorIds.MutAtCall, 15)], Errors(Set + "mut b = Box(1)\nsend a.Take(mut b)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 11)], Errors("class Node(int N, weak Node? Next)\n\nactor A {\n    pub void Take(mut int n, Node d) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Node(1, null))\nprint(x)\n")); // a class that reaches itself, read once
        Assert.Equal([(ErrorIds.MutInMessage, 13)], Errors("class Box(int N)\n\ndata Tree(Box B, List<Tree> Kids)\n\nactor A {\n    pub void Take(mut int n, Tree t) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Tree(Box(1), []))\nprint(x)\n")); // a data value that reaches itself, read once
        Assert.Equal([(ErrorIds.MutInMessage, 11)], Errors("class Box(int N)\n\nactor A {\n    pub void Take(mut int n, Box b) {\n        n = n + b.N\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(mut x, Box(1))\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 6)], Errors("class Box(int N)\n\nactor A {\n    pub void Go() {\n        mut x = 1\n        send Take(mut x, Box(1))\n        print(x)\n    }\n\n    void Take(mut int n, Box b) {\n        n = n + b.N\n    }\n}\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 12)], Errors("class Box(int N)\n\nactor A {\n    pub Box Bump(mut int n) {\n        n = n + 1\n        return Box(n)\n    }\n}\n\na = spawn A()\nmut x = 1\nb = a.Bump(mut x)\nprint(b.N)\nprint(x)\n")); // the result's crossing, of U16's stage of the result, after it

        // A declaration that breaks two rules: the error of the word read first, `pub` before `static` (the owner, 2026-11-14, #519, comment
        // 6884160133, item 7)
        Assert.Equal([(ErrorIds.ActorFieldPublic, 2)], Errors("actor A {\n    pub static mut int n = 0\n}\n"));
    }

    private const string MoveShop = "class Cart(mut int Items)\n\nclass Item(mut int N)\n\nclass Big(int Size) : Item\n\ndata Pair(Cart A, int K)\n\nactor Shop {\n    pub void Add(Cart c) {\n        print(c.Items)\n    }\n\n    pub void Two(Cart c, int n) {\n        print(c.Items + n)\n    }\n\n    pub void Name(string t) {\n        print(t)\n    }\n\n    pub void AddItem(Item i) {\n        print(i.N)\n    }\n\n    pub void AddPair(Pair p) {\n        print(p.K)\n    }\n\n    pub void Keep(move Cart c) {\n        print(c.Items)\n    }\n\n    pub void Count(move int k, mut int n) {\n        n = n + k\n    }\n\n    pub void TakeMut(Cart c, mut int n) {\n        n = n + c.Items\n    }\n\n    pub void GiveMut(mut int n, Cart c) {\n        n = n + c.Items\n    }\n}\n\nvoid Take(move Cart c) {\n    print(c.Items)\n}\n\nvoid Show(Cart c) {\n    print(c.Items)\n}\n\nvoid Keep(mut List<Cart> into, Cart k) {\n    into.Add(k)\n}\n\nshop = spawn Shop()\n";
    [Fact]
    public void A_use_of_what_a_move_ended_is_used_after_move_at_the_use()
    {
        // U12, section 6: a read of a variable a `move` ended, on any path, is `used-after-move` at the read (the owner, 2026-11-15, #519,
        // comment 6896192351, Q1), a call of a lambda that captured it and a capture after it among them; an assignment makes the variable
        // live again; a `move` in a loop that does not assign its variable again before the round ends is one at that `move`, read in an
        // earlier round, and a `break` after it leaves the loop; an argument after a `move` in the same call reads after it (D11), the error
        // standing at the read where the argument starts on a line before it (the error at the read, comment 6896192351, Q1; the later
        // argument and that place, section 6, assumed)
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "cart = Cart(1)\nshop.Add(move cart)\nprint(cart.Items)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 64)], Errors(MoveShop + "cart = Cart(1)\nif args.Count > 0 {\n    shop.Add(move cart)\n}\nprint(cart.Items)\n"));
        Clean(MoveShop + "mut cart = Cart(1)\nif args.Count > 0 {\n    shop.Add(move cart)\n    cart = Cart(2)\n}\nprint(cart.Items)\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "cart = Cart(1)\nfor i in 0..<2 {\n    shop.Add(move cart)\n}\n"));
        Clean(MoveShop + "mut cart = Cart(1)\nfor i in 0..<2 {\n    shop.Add(move cart)\n    cart = Cart(i)\n}\nprint(cart.Items)\n");
        Clean(MoveShop + "cart = Cart(1)\nwhile true {\n    shop.Add(move cart)\n    break\n}\n");
        Clean(MoveShop + "mut cart = Cart(1)\nshop.Add(move cart)\ncart = Cart(2)\nprint(cart.Items)\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "cart = Cart(1)\nshop.Two(move cart,\n    cart.Items)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "cart = Cart(1)\nshop.Two(move cart, 1 +\n    cart.Items)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 63)], Errors(MoveShop + "cart = Cart(1)\nf = () => cart.Items\nshop.Add(move cart)\nprint(f())\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "cart = Cart(1)\nshop.Add(move cart)\nf = () => cart.Items\nprint(f())\n"));
    }

    private const string MovedArm = "data Missing\n\nclass Cart(mut int Items)\n\nint | List<int> | Cart | Missing Plain(int id) {\n    if id == 1 {\n        return [id]\n    }\n\n    if id == 2 {\n        return Cart(id)\n    }\n\n    return Missing\n}\n\nint Use(move List<int> l) => l.Count\n\nint Take(move Cart c) => c.Items\n\nint Run(int id) {\n    v = Plain(id) else {\n";
    [Fact]
    public void A_bare_throw_after_a_move_of_its_arms_name_is_used_after_move_at_the_throw()
    {
        // O7, U12: a bare `throw` throws the case its arm took, a use of the arm's name, so that one after a `move` that may have ended the
        // name is `used-after-move` at the `throw`, naming the line of the `move` (the owner, 2026-11-20, issue 596, comment 7051500690): for
        // a list and for a class, whose region a `move` of another name ends, on a path the `move` reaches and in a guarded block (R18), while a `throw` on a path with
        // no `move`, one after a read and the bare `throw` of an arm inside it that binds no name rethrow, and the arm's own name holds again
        // after an `else` inside it (section 5, assumed: the readings of comment 7055001448)
        const string End = "        else => 0\n    }\n\n    return v\n}\n\nprint(Run(1))\n";
        Assert.Equal([(ErrorIds.UsedAfterMove, 25)], Errors(MovedArm + "        List<int> n => {\n            print(Use(move n))\n            throw\n        }\n" + End));
        Assert.Equal([(ErrorIds.UsedAfterMove, 26)], Errors(MovedArm + "        Cart n => {\n            m = n\n            print(Take(move m))\n            throw\n        }\n" + End));
        Assert.Equal([(ErrorIds.UsedAfterMove, 27)], Errors(MovedArm + "        List<int> n => {\n            if id > 0 {\n                print(Use(move n))\n            }\n            throw\n        }\n" + End));
        Assert.Equal([(ErrorIds.UsedAfterMove, 26)], Errors(MovedArm + "        List<int> n => {\n            print(Use(move n))\n            if X86.Sse41.IsSupported {\n                throw\n            } else {\n                throw\n            }\n        }\n" + End));
        Assert.Equal([(ErrorIds.UsedAfterMove, 29)], Errors(MovedArm + "        List<int> n => {\n            print(Use(move n))\n            w = Plain(id) else {\n                else => 0\n            }\n            print(w)\n            throw\n        }\n" + End));
        Clean(MovedArm + "        List<int> n => {\n            if id > 0 {\n                return Use(move n)\n            } else {\n                throw\n            }\n        }\n" + End);
        Clean(MovedArm + "        List<int> n => {\n            print(n.Count)\n            throw\n        }\n" + End);
        Clean(MovedArm + "        List<int> n => {\n            print(Use(move n))\n            w = Plain(id) else {\n                Missing => throw\n                else => 0\n            }\n            w\n        }\n" + End);
    }

    [Fact]
    public void A_print_of_a_base_without_a_text_is_no_text_where_a_derived_class_declares_one()
    {
        // A4, A7: whether a value has a text at a `print` or in an interpolation is decided by its type, so that a value of a base with no
        // `Text()` is `no-text` there whatever its instance, while a `throw` of it builds and shows the text of the instance's class (O7, the
        // owner, 2026-11-21, issue 598, comment 7060156252, Q9 of comment 7055578588)
        const string Animals = "class Animal(string Name)\n\nclass Dog(int Legs) : Animal {\n    pub string Text() => \"dog {Name}\"\n}\n\nAnimal a = Dog(\"rex\", 4)\n";
        Assert.Equal([(ErrorIds.NoText, 8)], Errors(Animals + "print(a)\n"));
        Assert.Equal([(ErrorIds.NoText, 8)], Errors(Animals + "print(\"got {a}\")\n"));
        Assert.Equal([(ErrorIds.NoText, 8)], Errors(Animals + "print([a])\n"));
        Clean(Animals + "print(Dog(\"tom\", 3))\nthrow a\n");
    }

    [Fact]
    public void A_print_of_an_interface_value_without_a_text_is_no_text_where_a_throw_of_it_builds()
    {
        // A10: whether a value of an interface has a text at a `print` or in an interpolation is decided by its interface, so that one whose
        // interface declares no `Text()` is `no-text` there whatever its instance's class declares, while a `throw` of it builds and shows
        // the text of the instance's class (O7, the owner, 2026-11-21, issue 621, comment 7067091007)
        const string Sized = "interface Sized {\n    int Size()\n}\n\nclass Dot : Sized {\n    pub int Size() => 1\n    pub string Text() => \"dot\"\n}\n\nSized s = Dot()\n";
        Assert.Equal([(ErrorIds.NoText, 11)], Errors(Sized + "print(s)\n"));
        Assert.Equal([(ErrorIds.NoText, 11)], Errors(Sized + "print(\"got {s}\")\n"));
        Clean(Sized + "print(Dot())\nthrow s\n");
    }

    [Fact]
    public void A_move_on_the_right_side_of_and_or_or_may_have_ended_its_variable_after_it()
    {
        // U12, section 6: the right side of `&&` runs where the left is true and of `||` where it is false (N3), so that a `move` there may
        // have ended its variable after the expression, as a branch's may (comment 6897444564, the points taken as following from the
        // record); a read on the left side runs before the `move`
        const string Done = "bool Done(move Cart c) => c.Items > 0\n\ncart = Cart(1)\n";
        Assert.Equal([(ErrorIds.UsedAfterMove, 66)], Errors(MoveShop + Done + "if args.Count > 0 && Done(move cart) {\n    print(1)\n}\nprint(cart.Items)\nsend shop.Name(\"x\")\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 66)], Errors(MoveShop + Done + "if args.Count > 0 || Done(move cart) {\n    print(1)\n}\nprint(cart.Items)\nsend shop.Name(\"x\")\n"));
        Clean(MoveShop + Done + "if cart.Items > 0 && Done(move cart) {\n    print(1)\n}\nsend shop.Name(\"x\")\n");
    }

    [Fact]
    public void A_move_ends_every_variable_its_region_reaches()
    {
        // U12, section 6: a `move` ends every path into the value it sends, by regions as Swift's SE-0414 keeps them: a call merges the regions
        // of its arguments, written `mut` or not, and of what it is called on, a field's read is in its value's region and `move pair.A` ends
        // `pair` whole, a binding of `match` joins its subject's, one of `else` the call's, and `with` joins both (comment 6897444564); a block
        // that ends an arm gives the region of its last expression, its own variables' as they stood at its end, as rustc reads a block's
        // tail; a value that crosses with no word joins no region, so that `move` before it ends the variable it names alone (comment
        // 6897778812, Q2 (a))
        Assert.Equal([(ErrorIds.UsedAfterMove, 64)], Errors(MoveShop + "cart = Cart(1)\nmut carts = [Cart(2)]\ncarts.Add(cart)\nshop.Add(move cart)\nprint(carts.Count)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 64)], Errors(MoveShop + "mut carts = [Cart(1)]\nkept = Cart(2)\nKeep(mut carts, kept)\nshop.Add(move kept)\nprint(carts.Count)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 63)], Errors(MoveShop + "pair = Pair(Cart(1), 2)\nfirst = pair.A\nshop.AddPair(move pair)\nprint(first.Items)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "pair = Pair(Cart(1), 2)\nshop.Add(move pair.A)\nprint(pair.K)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 75)], Errors(MoveShop + "Cart | Item Find(Cart c) {\n    if c.Items > 1 {\n        return Item(c.Items)\n    }\n    return c\n}\n\nother = Cart(3)\ngot = Find(other) else {\n    Item i => {\n        shop.AddItem(move i)\n        Cart(0)\n    }\n}\nprint(got.Items)\nprint(other.Items)\n"));
        Clean(MoveShop + "Cart | Item Find(Cart c) {\n    if c.Items > 1 {\n        return Item(c.Items)\n    }\n    return c\n}\n\nother = Cart(3)\ngot = Find(other) else {\n    Item i => {\n        shop.AddItem(move i)\n        Cart(0)\n    }\n}\nprint(got.Items)\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 75)], Errors(MoveShop + "Cart | Item Find(Cart c) {\n    if c.Items > 1 {\n        return Item(c.Items)\n    }\n    return c\n}\n\nkept = Cart(5)\ngot = Find(Cart(3)) else {\n    Item i => {\n        made = kept\n        made\n    }\n}\nshop.Add(move got)\nprint(kept.Items)\n"));
        Clean(MoveShop + "Cart | Item Find(Cart c) {\n    if c.Items > 1 {\n        return Item(c.Items)\n    }\n    return c\n}\n\nkept = Cart(5)\ngot = Find(Cart(3)) else {\n    Item i => {\n        made = kept\n        made\n    }\n}\nshop.Add(move got)\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 65)], Errors(MoveShop + "Item it = Big(1, 2)\nmatch it {\n    Big b => shop.AddItem(move b)\n    Item x => print(x.N)\n}\nprint(it.N)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 63)], Errors(MoveShop + "pair = Pair(Cart(1), 2)\nother = pair with { K = 3 }\nshop.AddPair(move other)\nprint(pair.K)\n"));
        Clean(MoveShop + "cart = Cart(1)\nlabel = \"a\"\ncount = cart.Items\nshop.Name(move label)\nshop.Add(move cart)\nprint(count)\n");
        Clean(MoveShop + "first = Pair(Cart(1), 2).A\nshop.Add(move first)\n"); // a field of a value the function made is in that value's region, a fresh one
        Assert.Equal([(ErrorIds.MoveReachable, 62)], Errors(MoveShop + "void Give(Shop s, Pair p) {\n    first = p.A\n    s.Add(move first)\n}\n\nGive(shop, Pair(Cart(1), 2))\n")); // a field of a parameter, outside
        Assert.Equal([(ErrorIds.UsedAfterMove, 62)], Errors(MoveShop + "label = \"a\"\nshop.Name(move label)\nprint(label)\n"));
    }

    [Fact]
    public void A_loop_whose_body_moves_its_variable_takes_its_list()
    {
        // U12: a loop whose body moves its variable takes its list, which is dead after the loop, and a list held outside the function is
        // `move-reachable` (the owner, 2026-11-15, #519, comment 6897778812, Q1 (b), "Rust: loop takes list")
        Clean(MoveShop + "carts = [Cart(1), Cart(2)]\nfor k in carts {\n    shop.Add(move k)\n}\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 64)], Errors(MoveShop + "carts = [Cart(1), Cart(2)]\nfor k in carts {\n    shop.Add(move k)\n}\nprint(carts.Count)\n"));
        Assert.Equal([(ErrorIds.MoveReachable, 62)], Errors(MoveShop + "void Send(Shop to, List<Cart> carts) {\n    for k in carts {\n        to.Add(move k)\n    }\n}\n\nSend(shop, [Cart(1)])\n"));

        // either of a loop's two names over a map is the loop's, whose `move` is `not supported`
        NotSupportedAt(63, "U12", MoveShop + "mut m = Map<string, Cart>()\nm[\"a\"] = Cart(1)\nfor k, v in m {\n    Take(move v)\n}\nsend shop.Name(\"x\")\n");
    }

    [Fact]
    public void A_move_of_a_loops_variable_that_crosses_with_no_word_takes_its_list_too()
    {
        // U12: the variable of a loop over a list, of an item that crosses with no word, ends with the list the loop takes, which is dead
        // after the loop and `move-reachable` where it is held outside the function (the owner, 2026-11-17, #561, comment 6945857315, Q1); a
        // loop over a range, either name of a loop over a map and a loop over a list of a type parameter's items are `not supported`, read
        // before the item's region is
        const string Say = "void Say(move string s) {\n    print(s)\n}\n\nvoid Num(move int n) {\n    print(n)\n}\n\n";
        Clean(Say + "names = [\"a\", \"b\"]\nfor s in names {\n    Say(move s)\n}\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 13)], Errors(Say + "names = [\"a\", \"b\"]\nfor s in names {\n    Say(move s)\n}\nprint(names)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 13)], Errors(Say + "nums = [1, 2]\nfor n in nums {\n    Num(move n)\n}\nprint(nums)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 6)], Errors("void Two(move string s, int n) {\n}\n\nnames = [\"a\"]\nfor s in names {\n    Two(move s, names.Count)\n    break\n}\n"));
        // each of the two errors names the loop that took the list by its line, 10 and 5, beside the line of the `move`, 11 and 6
        Assert.Contains("line 10", Assert.Single(Check(Say + "names = [\"a\", \"b\"]\nfor s in names {\n    Say(move s)\n}\nprint(names)\n").Diagnostics.Items).Message, StringComparison.Ordinal);
        Assert.Contains("line 5", Assert.Single(Check("void Two(move string s, int n) {\n}\n\nnames = [\"a\"]\nfor s in names {\n    Two(move s, names.Count)\n    break\n}\n").Diagnostics.Items).Message, StringComparison.Ordinal);
        // two loops over the list on two branches both reach the read after them, which names both loops by their lines, 11 and 15: the
        // plural and the two lines are held, not the words around them
        const string Branches = "names = [\"a\", \"b\"]\nif names.Count > 1 {\n    for s in names {\n        Say(move s)\n    }\n} else {\n    for s in names {\n        Say(move s)\n    }\n}\nprint(names)\n";
        Assert.Equal([(ErrorIds.UsedAfterMove, 19)], Errors(Say + Branches));
        Assert.Matches(@"\bloops\b\D*\b11\b\D*\b15\b", Assert.Single(Check(Say + Branches).Diagnostics.Items).Message);
        Assert.Equal([(ErrorIds.MoveReachable, 11)], Errors(Say + "void All(List<string> names) {\n    for s in names {\n        Say(move s)\n    }\n}\n\nAll([\"a\"])\n"));
        NotSupportedAt(10, "U12", Say + "for n in 0..<2 {\n    Num(move n)\n}\n");
        NotSupportedAt(12, "U12", Say + "mut m = Map<string, string>()\nm[\"a\"] = \"b\"\nfor k, v in m {\n    Say(move k)\n}\n");
        NotSupportedAt(12, "U12", Say + "mut m = Map<string, string>()\nm[\"a\"] = \"b\"\nfor k, v in m {\n    Say(move v)\n}\n");
        NotSupportedAt(12, "U12", Say + "void Each<T>(T a, (move T) => void f) {\n    xs = [a]\n    for x in xs {\n        f(move x)\n    }\n}\n\nEach(\"a\", t => print(t))\n");
    }

    [Fact]
    public void A_value_a_round_of_a_loop_makes_is_new_in_each_round()
    {
        // U12: a variable declared in the body is new each round (comment 6897444564, the points taken as following from the record), so
        // that what an earlier round's value was linked to holds no value of a later round, while what holds an earlier round's value stays
        // linked to all that holds it (section 6, assumed: the checker's reading of a round's value, which no answer named)
        Clean(MoveShop + "mut carts = [Cart(0)]\nfor i in 0..<2 {\n    c = Cart(i)\n    if i == 0 {\n        shop.Add(move c)\n    } else {\n        Keep(mut carts, c)\n    }\n}\nprint(carts.Count)\n");
        Assert.Equal([(ErrorIds.UsedAfterMove, 66)], Errors(MoveShop + "mut a = [Cart(0)]\nmut b = [Cart(0)]\nfor i in 0..<2 {\n    c = Cart(i)\n    if i == 1 {\n        shop.Add(move a[0])\n        print(b.Count)\n        break\n    }\n    Keep(mut a, c)\n    Keep(mut b, c)\n}\n"));
    }

    [Fact]
    public void A_move_of_what_the_region_outside_the_function_reaches_is_move_reachable()
    {
        // U12, section 6: a parameter not written `move`, `this` with its fields, a captured variable and a static form the region outside the
        // function, whose `move` is `move-reachable`, a value that crosses with no word among them (comment 6897778812, Q2 (a)); a parameter
        // written `move` starts a region of its own (comment 6897444564)
        Assert.Equal([(ErrorIds.MoveReachable, 61)], Errors(MoveShop + "void Give(Cart p) {\n    Take(move p)\n}\n\nGive(Cart(1))\nsend shop.Name(\"x\")\n"));
        Assert.Equal([(ErrorIds.MoveReachable, 61)], Errors(MoveShop + "void Say(Shop to, string t) {\n    to.Name(move t)\n}\n\nSay(shop, \"a\")\n"));
        Assert.Equal([(ErrorIds.MoveReachable, 61)], Errors(MoveShop + "cart = Cart(1)\ngive = () => shop.Add(move cart)\ngive()\n"));
        // 551 T6 146: each reading of a loop declares its body's variables again, so the lambda of a later reading holds no tag an
        // earlier reading ended; its `move` of the captured variable is `move-reachable` once, at the lambda's line
        Assert.Equal([(ErrorIds.MoveReachable, 62)], Errors(MoveShop + "for i in 0..<2 {\n    m = Cart(i)\n    give = () => shop.Add(move m)\n    give()\n}\n"));
        Clean(MoveShop + "void Pass(Shop to, move Cart c) {\n    to.Add(move c)\n}\n\nPass(shop, move Cart(1))\n");
    }

    [Fact]
    public void A_parameter_written_move_takes_move_or_copy_at_the_call()
    {
        // U12, section 6: an argument of a parameter written `move` is written `move`, or `copy`, whose copy is new; no word at a plain call is
        // `move-at-call` and at a message `send-needs-word` (the owner, 2026-11-15, #519, comment 6897778812, Q3 (a), "Swift/Rust: copy
        // fits"); `move` before a parameter not written `move` at a plain call is `move-at-call`, before what its caller holds too, since the
        // call's word is checked first (the reading of comment 6668638888); a lambda's parameter whose type is not written takes `move` from the
        // function type it is given for, one whose type is written without it is its caller's, and one written `move` where that type has
        // none is `type-mismatch` (2026-11-05, Q4)
        Clean(MoveShop + "cart = Cart(1)\nTake(copy cart)\nshop.Keep(copy cart)\nTake(move cart)\n");
        Assert.Equal([(ErrorIds.MoveAtCall, 61)], Errors(MoveShop + "cart = Cart(1)\nTake(cart)\nsend shop.Name(\"x\")\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 61)], Errors(MoveShop + "cart = Cart(1)\nshop.Keep(cart)\n"));
        Assert.Equal([(ErrorIds.MoveAtCall, 61)], Errors(MoveShop + "cart = Cart(1)\nShow(move cart)\nsend shop.Name(\"x\")\n"));
        Assert.Equal([(ErrorIds.MoveAtCall, 61)], Errors(MoveShop + "void Give(Cart p) {\n    Show(move p)\n}\n\nGive(Cart(1))\nsend shop.Name(\"x\")\n"));
        Clean(MoveShop + "void Run((move Cart) => void f) {\n    f(move Cart(1))\n}\n\nRun(k => shop.Add(move k))\n");
        Assert.Equal([(ErrorIds.MoveReachable, 64)], Errors(MoveShop + "void Run((move Cart) => void f) {\n    f(move Cart(1))\n}\n\nRun((Cart k) => shop.Add(move k))\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 64)], Errors(MoveShop + "void Plain((Cart) => void f) {\n    f(Cart(1))\n}\n\nPlain((move Cart k) => print(k.Items))\nsend shop.Name(\"x\")\n"));

        // a call of a function value reads the words of its type: no word before a parameter its type writes `move` is `move-at-call`
        Assert.Equal([(ErrorIds.MoveAtCall, 4)], Errors("class Cart(mut int Items)\n\nvoid Run((move Cart) => void f) {\n    f(Cart(1))\n}\n\nRun(k => print(k.Items))\n"));
    }

    [Fact]
    public void Move_and_mut_in_message_are_read_by_argument_order_after_send_needs_word()
    {
        // U16: a message's stage of the arguments after `send-needs-word`, by argument order: `move-reachable` and `move-at-call` against
        // `mut-in-message` (comment 6897778812, U16's order kept), and `send-needs-word` of a later argument before an earlier one's
        // `mut-in-message`
        Assert.Equal([(ErrorIds.MoveReachable, 62)], Errors(MoveShop + "void Give(Shop to, Cart p) {\n    mut x = 1\n    send to.TakeMut(move p, mut x)\n    print(x)\n}\n\nGive(shop, Cart(1))\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 62)], Errors(MoveShop + "void Give(Shop to, Cart p) {\n    mut x = 1\n    send to.GiveMut(mut x, move p)\n    print(x)\n}\n\nGive(shop, Cart(1))\n"));
        Assert.Equal([(ErrorIds.MoveAtCall, 61)], Errors(MoveShop + "mut x = 1\nsend shop.Count(1, mut x)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 62)], Errors(MoveShop + "mut x = 1\nsend shop.GiveMut(mut x,\n    Cart(1))\nprint(x)\n"));

        // an argument written `mut` whose variable a `move` ended on the line before, filling a `mut` parameter of a message, has
        // `used-after-move` and then `mut-in-message`, both at its line (section 6, U16, assumed: the checker's reading, which no answer named)
        const string Ended = "class Cart(mut int Items)\n\nvoid Take(move Cart c) {\n    print(c.Items)\n}\n\nactor Counter {\n    pub int Bump(mut Cart c) {\n        c.Items = c.Items + 1\n        return c.Items\n    }\n}\n\n";
        Assert.Equal([(ErrorIds.UsedAfterMove, 17), (ErrorIds.MutInMessage, 17)], Errors(Ended + "k = spawn Counter()\nmut cart = Cart(1)\nTake(move cart)\nprint(k.Bump(mut cart))\n"));

        // on one argument the checker reads `used-after-move` first, then `move-at-call`, then `move-reachable`, and the call has the one
        // error (section 6, U16, assumed: the checker's reading, which no answer named); `move-at-call` before `move-reachable` is the row
        // `Show(move p)` of the test of a parameter written `move`
        const string Both = "void Both(move Cart a, move Cart b) {\n    print(a.Items + b.Items)\n}\n\n";
        Assert.Equal([(ErrorIds.UsedAfterMove, 65)], Errors(MoveShop + Both + "cart = Cart(1)\nBoth(move cart, cart)\nsend shop.Name(\"x\")\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 71)], Errors(MoveShop + Both + "void Give(Cart p) {\n    c = Cart(1)\n    mut v = c\n    if p.Items > 0 {\n        v = p\n    }\n\n    Both(move c, move v)\n}\n\nGive(Cart(1))\nsend shop.Name(\"x\")\n"));
    }

    [Theory]
    [InlineData("int Read(Counter c) => c.Get()\n\nprint(Read(spawn Counter()))\n")]
    [InlineData("c = spawn Counter()\nf = () => c.Get()\nprint(f())\n")]
    [InlineData("actor B(Counter Other) {\n    pub int Read() => Other.Get()\n}\n")]
    [InlineData("void Go(Counter c) {\n    send c.Add(1)\n}\n\nGo(spawn Counter())\n")]
    [InlineData("class Box {\n    pub void Go(Counter c) {\n        send c.Add(1)\n    }\n}\n\nBox().Go(spawn Counter())\n")]
    [InlineData("Counter Make() => spawn Counter()\n\nprint(Make().Get())\n")]
    [InlineData("actor B {\n    Counter c = spawn Counter()\n}\n")]
    [InlineData("actor B(Counter Other) {\n    pub void Go() {\n        f = () => {\n            send Other.Add(1)\n        }\n        f()\n    }\n}\n")]
    public void A_message_or_a_spawn_stands_wherever_a_call_does(string program)
    {
        // U4: a call that waits, in a function, a lambda and an actor's method; U2, U6: `spawn` and `send` in a function, a class's method, a
        // field's default and a lambda in an actor's method, where a call that waits parks its message (section 6, "Own stack"; the owner,
        // 2026-11-15, #519, comment 6892835500)
        Assert.Empty(Errors(ActorCounter + program));
    }

    [Theory]
    [InlineData(13, "U46", "x = attempt {\n    print(1)\n}\n")]
    [InlineData(13, "J14", "x = retry 2 {\n    1\n} else {\n    0\n}\nprint(x)\n")]
    [InlineData(13, "J14", "retry 2 {\n    print(1)\n} else {\n    print(0)\n}\n")]
    [InlineData(13, "J15", "every 30s {\n    print(1)\n}\n")]
    [InlineData(13, "U30", "c = spawn Counter() on crash (c) {\n    stop\n}\nprint(c.Get())\n")]
    [InlineData(14, "U4, F11", "c = spawn Counter()\nf = c.Get\nprint(f())\n")]
    public void A_message_or_a_spawn_where_the_build_makes_none_is_not_supported(int line, string rule, string program)
    {
        // U46: `attempt { ... }` in a file read without `std/`, which declares `Crashed`; J14: a use of `retry`, as a value and as a
        // statement, there, and J15: a use of `every`, each its block read with what it reports dropped and its text naming its keyword's
        // rule (assumed: Q7 of the product pass, issue 39, comment 7355629429);
        // U30: the block of `on crash` in a file read without `std/`, which declares `Crashed`; U4 with F11: a method of an actor named without a call
        NotSupportedAt(line, rule, ActorCounter + program);
    }

    [Fact]
    public void A_file_read_without_std_that_declares_a_keyword_of_a_word_of_std_is_no_check_of_std()
    {
        // J14 with U46: the check of `std/` is the one whose file the parser was told is `std/`'s, so that a file read without `std/` that
        // declares `every` again, `keyword-redefined` at its line (J9), and types of the names of `std/`'s, reads no `attempt` with its own
        // `Crashed`: the `attempt` is `not supported` at its line, as in every file read without `std/`
        const string program = "data Crashed(string Reason)\ndata RuntimeError(string Kind)\n\nkeyword every <block body> {\n    body\n}\n\nx = attempt {\n    1\n}\nprint(x)\n";
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        Checker.Check(tree, diagnostics, ["keywords"]);
        Assert.Equal([("keyword-redefined", 4), ("not supported", 8)], diagnostics.Sorted.Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line)).ToList());
    }

    // ---- the block of `on crash` (U28 to U34) ----------------------------------------------------------------------------------

    /// <summary>A child whose code throws a <c>Lost</c>, and the line the program after it starts at, 11.</summary>
    private const string Thrower = "data Lost(int Code)\n\nactor Worker {\n    pub int Get() => 1\n\n    pub void Fail() {\n        throw Lost(1)\n    }\n}\n\n";

    /// <summary>The errors of a program that sees <c>std/</c>, by id and line, with the grants a case's header line would give it (R7).</summary>
    private static List<(string Id, int Line)> ErrorsSeeingStd(string program, string grants = "") =>
        CheckSeeingStd(program, grants: grants).Diagnostics.Sorted.Select(d => (d.Id, d.Line)).ToList();

    [Fact]
    public void The_block_reads_the_crash_with_its_reason_place_and_chain()
    {
        // U30: `c` is a `Crashed<R>`, whose `Reason` is what the child's code can throw and the runtime's error type, its `Place` the file
        // and the line, its `Chain` the chain's ID (section 5; S4 of comment 6907441402, assumed)
        Assert.Empty(ErrorsSeeingStd(Thrower + "w = spawn Worker() on crash (c) {\n    match c.Reason {\n        Lost l => print(l.Code)\n        RuntimeError e => print(e.Detail)\n    }\n\n    print(c.Place.File)\n    print(c.Place.Line)\n    print(c.Chain)\n    restart\n}\nprint(w.Get())\n"));

        // the Reason holds both: a `match` that leaves out the child's own type, or the runtime's, is not exhaustive
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 12)], ErrorsSeeingStd(Thrower + "w = spawn Worker() on crash (c) {\n    match c.Reason {\n        RuntimeError e => print(e.Detail)\n    }\n\n    stop\n}\nprint(w.Get())\n"));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 12)], ErrorsSeeingStd(Thrower + "w = spawn Worker() on crash (c) {\n    match c.Reason {\n        Lost l => print(l.Code)\n    }\n\n    stop\n}\nprint(w.Get())\n"));

        // a child that throws nothing of its own has the runtime's error type alone as its Reason
        Assert.Empty(ErrorsSeeingStd("actor Quiet {\n    pub int Get() => 1\n}\n\nq = spawn Quiet() on crash (c) {\n    print(c.Reason.Detail)\n    stop\n}\nprint(q.Get())\n"));

        // U30: the block names the runtime's error type and its kinds, which every file sees (W1), and a file's own type of that name is
        // `redeclared` (V9)
        Assert.Empty(ErrorsSeeingStd("actor Quiet {\n    pub int Get() => 1\n}\n\nq = spawn Quiet() on crash (c) {\n    if c.Reason.Kind == RuntimeKind.Overflow {\n        stop\n    }\n\n    restart\n}\nprint(q.Get())\n"));
        Assert.Equal([(ErrorIds.Redeclared, 1)], ErrorsSeeingStd("data RuntimeError(int Code)\n\nprint(1)\n"));
    }

    [Theory]
    [InlineData(11, "w = spawn Worker() on crash (c) {\n    print(c.Chain)\n}\nprint(w.Get())\n")]
    [InlineData(11, "w = spawn Worker() on crash (c) {\n    if c.Place.Line > 1 {\n        restart\n    }\n}\nprint(w.Get())\n")]
    [InlineData(11, "w = spawn Worker() on crash (c) {\n    match c.Reason {\n        Lost l => print(l.Code)\n        RuntimeError e => escalate\n    }\n}\nprint(w.Get())\n")]
    public void A_path_of_the_block_that_decides_nothing_is_missing_return(int line, string program)
    {
        // U29: each path of the block ends with `restart`, `stop`, `escalate` or a `throw`, and one that ends with none is `missing-return`,
        // as for a lambda whose path ends with no value (F3; issue 519, comment 6919351399, "missing-return error")
        Assert.Equal([(ErrorIds.MissingReturn, line)], ErrorsSeeingStd(Thrower + program));
    }

    [Theory]
    [InlineData("w = spawn Worker() on crash (c) {\n    if c.Place.Line > 1 {\n        restart\n    } else {\n        escalate\n    }\n}\nprint(w.Get())\n")]
    [InlineData("w = spawn Worker() on crash (c) {\n    match c.Reason {\n        Lost l => stop\n        RuntimeError e => throw e\n    }\n}\nprint(w.Get())\n")]
    [InlineData("w = spawn Worker() on crash (c) {\n    throw Lost(2)\n}\nprint(w.Get())\n")]
    [InlineData("w = spawn Worker() on crash (c) {\n    restart = 1\n    print(restart)\n    f = () => {\n        stop = 2\n        print(stop)\n    }\n    f()\n    escalate\n}\nprint(w.Get())\n")]
    public void Each_path_of_the_block_decides_or_throws(string program)
    {
        // U29: a decision ends its path, as `return` does; a throw ends it too, the supervisor's own crash (U32); before `=` and inside a
        // lambda in the block the words are names (U6)
        Assert.Empty(ErrorsSeeingStd(Thrower + program));
    }

    [Fact]
    public void The_block_at_spawn_reads_the_supervisor_and_takes_locals_by_value()
    {
        // U31: a block at `spawn` reads and assigns the fields of the actor whose code spawns, as a message of it, and takes the locals it
        // names by value, as a lambda does (F15; S7 of comment 6907441402, assumed)
        var boss = "actor Boss {\n    mut int crashes = 0\n\n    pub void Go() {\n        n = 1\n        w = spawn Worker() on crash (c) {\n            crashes = crashes + n\n            stop\n        }\n        print(w.Get())\n    }\n\n    pub int Crashes() => crashes\n}\n\nb = spawn Boss()\nb.Go()\nprint(b.Crashes())\n";
        Assert.Empty(ErrorsSeeingStd(Thrower + boss));
        Assert.Equal([(ErrorIds.CaptureAssign, 13)], ErrorsSeeingStd(Thrower + "mut n = 1\nw = spawn Worker() on crash (c) {\n    n = n + 1\n    stop\n}\nprint(w.Get())\nprint(n)\n"));
    }

    [Fact]
    public void The_block_after_an_actor_s_name_reads_c_and_what_a_top_level_function_reads()
    {
        // U31: the type's block reads `c` and what the body of a top-level function reads, no field of the actor and no top-level variable
        // (S6 of comment 6907441402, assumed)
        var own = "data Lost(int Code)\n\nint Twice(int n) => n * 2\n\nactor Worker on crash (c) {\n    print(Twice(c.Place.Line))\n    restart\n} {\n    pub int Get() => 1\n}\n\nw = spawn Worker()\nprint(w.Get())\n";
        Assert.Empty(ErrorsSeeingStd(own));
        Assert.Equal([(ErrorIds.UnknownName, 2)], ErrorsSeeingStd("actor Worker on crash (c) {\n    print(count)\n    restart\n} {\n    mut int count = 0\n\n    pub int Get() => count\n}\n\nw = spawn Worker()\nprint(w.Get())\n"));
        Assert.Equal([(ErrorIds.UnknownName, 2)], ErrorsSeeingStd("actor Worker on crash (c) {\n    print(k)\n    restart\n} {\n    pub int Get() => 1\n}\n\nk = 1\nw = spawn Worker()\nprint(w.Get() + k)\n"));
        Assert.Equal([(ErrorIds.MissingReturn, 1)], ErrorsSeeingStd("actor Worker on crash (c) {\n    print(c.Chain)\n} {\n    pub int Get() => 1\n}\n\nw = spawn Worker()\nprint(w.Get())\n"));
    }

    [Fact]
    public void A_reason_the_crossing_copy_does_not_copy_is_not_supported()
    {
        // U30 with U12: the copy that brings the child's throw into the supervisor's heap copies what crosses; a class of std/ is the build's
        // limit there, as at a message's argument
        var (diagnostics, _) = CheckSeeingStd("actor Worker {\n    pub int Get() => 1\n\n    pub void Fail() {\n        throw HttpHeaders()\n    }\n}\n\nw = spawn Worker() on crash (c) {\n    stop\n}\nprint(w.Get())\n");
        var only = Assert.Single(diagnostics.Items);
        Assert.False(only.IsError);
        Assert.Equal(9, only.Line);
        Assert.EndsWith("(U30, U12)", only.Message);

        // the positive control: a child whose throw crosses
        Assert.Empty(ErrorsSeeingStd(Thrower + "w = spawn Worker() on crash (c) {\n    stop\n}\nprint(w.Get())\n"));
    }

    [Fact]
    public void A_reason_that_grows_by_what_the_blocks_read_is_not_supported()
    {
        // U30: a block that throws its own `c`, whose child is the actor that spawns it, adds a `Crashed` of the `Reason` it reads to that
        // `Reason` at each reading, which settles at none; the program is read five times, the first and four more, and the block is `not
        // supported`, its message naming the five
        var (diagnostics, _) = CheckSeeingStd("actor A {\n    pub void Go() {\n        a = spawn A() on crash (c) {\n            throw c\n        }\n\n        send a.Go()\n    }\n}\n\nsend spawn A().Go()\n");
        var only = Assert.Single(diagnostics.Items);
        Assert.False(only.IsError);
        Assert.Equal(3, only.Line);
        Assert.EndsWith("(U30)", only.Message);
        Assert.Matches(@"\b5\b", only.Message);

        // the positive control: a block that throws a value of its own settles at the second reading
        Assert.Empty(ErrorsSeeingStd("data Again(int N)\n\nactor A {\n    pub void Go() {\n        a = spawn A() on crash (c) {\n            throw Again(1)\n        }\n\n        send a.Go()\n    }\n}\n\nsend spawn A().Go()\n"));
    }

    [Fact]
    public void A_reason_that_holds_an_actors_reference_settles_and_its_arm_matches_it()
    {
        // U30: a child that throws a reference to an actor has that actor's type in its `Reason`, the same type at every reading, so that
        // the readings settle and the block's arm of the type matches it (the reading of 558's round at the cap, `Translated`)
        const string Throwing = "actor Other {\n    pub int Ping() => 1\n}\n\nactor Worker {\n    pub void Fail() {\n        o = spawn Other()\n        throw o\n    }\n}\n\n";
        Assert.Empty(ErrorsSeeingStd(Throwing + "w = spawn Worker() on crash (c) {\n    stop\n}\nsend w.Fail()\n"));
        Assert.Empty(ErrorsSeeingStd(Throwing + "w = spawn Worker() on crash (c) {\n    match c.Reason {\n        Other o => print(o.Ping())\n        RuntimeError e => print(e.Kind)\n    }\n\n    stop\n}\nsend w.Fail()\n"));
    }

    /// <summary>A child, <c>Mid</c>, whose block of the crash of its own child throws an <c>EInner</c> (U32), and the line the program after it starts at, 19.</summary>
    private const string Middle = "data EInner(int Code)\n\nactor Grand {\n    pub void Fail() {\n        throw \"grand fails\"\n    }\n}\n\nactor Mid {\n    pub void Go() {\n        g = spawn Grand() on crash (c) {\n            throw EInner(3)\n        }\n\n        send g.Fail()\n    }\n}\n\n";

    [Fact]
    public void A_block_whose_errors_stand_on_a_reason_not_yet_settled_is_read_again_until_it_settles()
    {
        // U30, U32: `Mid`'s `Reason` gains `EInner` from the body of its block, which the first reading leaves out, so the second reading
        // reads the top-level block's arm `EInner e` against a `Reason` without it; a reading whose errors stand in blocks alone is read
        // again, and what is reported is the reading's where the `Reason`s settle: none here
        Assert.Empty(ErrorsSeeingStd(Middle + "m = spawn Mid() on crash (c) {\n    match c.Reason {\n        EInner e => print(e.Code)\n        string s => print(s)\n        RuntimeError e => print(e.Kind)\n    }\n\n    stop\n}\nsend m.Go()\n"));

        // an error of a block that stands where the `Reason`s settle is reported at its line: a `Mid` whose block throws nothing has no
        // `EInner` in its `Reason`
        var quiet = Middle.Replace("throw EInner(3)", "stop", StringComparison.Ordinal);
        Assert.Equal([(ErrorIds.TypeMismatch, 21)], ErrorsSeeingStd(quiet + "m = spawn Mid() on crash (c) {\n    match c.Reason {\n        EInner e => print(e.Code)\n        string s => print(s)\n        RuntimeError e => print(e.Kind)\n    }\n\n    stop\n}\nsend m.Go()\n"));

        // a block whose body holds an error is read again without its body in the sets, which read no part of it, and its error is reported
        Assert.Equal([(ErrorIds.UnknownName, 12)], ErrorsSeeingStd(Thrower + "w = spawn Worker() on crash (c) {\n    throw Nothing(1)\n}\nprint(w.Get())\n"));

        // an error outside the blocks ends the readings as it did, and is reported at its line
        Assert.Contains((ErrorIds.TypeMismatch, 29), ErrorsSeeingStd(Middle + "m = spawn Mid() on crash (c) {\n    match c.Reason {\n        EInner e => print(e.Code)\n        string s => print(s)\n        RuntimeError e => print(e.Kind)\n    }\n\n    stop\n}\nsend m.Go()\nint k = \"no\"\n"));
    }

    [Theory]
    [InlineData("class Box(int N)\n\nactor A {\n    pub void Take(Box b) {\n        print(b.N)\n    }\n}\n\na = spawn A()\nsend a.Take(Box(1))\n")]
    [InlineData("class Box(int N)\n\nactor A {\n    pub Box Make() => Box(1)\n}\n\na = spawn A()\nprint(a.Make().N)\n")]
    [InlineData("actor A {\n    pub void Run((int) => int f) {\n        print(f(1))\n    }\n}\n\na = spawn A()\nsend a.Run(n => n)\n")]
    [InlineData("class Box(int N)\n\ndata Pair(Box B)\n\nactor A {\n    pub void Take(Pair p) {\n        print(p.B.N)\n    }\n}\n\na = spawn A()\nsend a.Take(Pair(Box(1)))\n")]
    [InlineData("class Box(int N)\n\nactor A(Box B) {\n}\n")]
    [InlineData("class Box(int N)\n\nactor A {\n    pub void Go() {\n        send Take(Box(1))\n    }\n\n    void Take(Box b) {\n        print(b.N)\n    }\n}\n")]
    [InlineData("class Cell(mut int N)\n\nclass Box(weak Cell? C)\n\nactor A {\n    pub void Take(Box b) {\n        print(b.C == null)\n    }\n}\n\nc = Cell(1)\na = spawn A()\nsend a.Take(copy Box(c))\nprint(c.N)\n")]
    [InlineData("class Box(mut int N)\n\nactor A(Box B) {\n    pub int Get() => B.N\n}\n\nb = Box(1)\na = spawn A(copy b)\nprint(a.Get())\n")]
    [InlineData("actor A {\n    pub void Take(int n) {\n        print(n)\n    }\n}\n\na = spawn A()\nk = 2\nsend a.Take(copy 1)\nsend a.Take(copy k)\n")]
    [InlineData("class Box(int N)\n\nclass Node(weak Box? B)\n\nactor A {\n    pub void Take(Node d) {\n        print(d.B == null)\n    }\n}\n\nb = Box(1)\na = spawn A()\nsend a.Take(Node(b))\nprint(b.N)\n")]
    public void What_section_6_lets_cross_crosses(string program)
    {
        // U12: an immutable class instance, as an argument, a result or a constructor's argument, a lambda whose captures cross, a data value
        // that holds an immutable instance, in a message through a reference and in a `send` of the actor's own method (U11); a mutable
        // instance after `copy`, one a weak reference reaches among them, which points at the copy's target (the owner, 2026-11-15, #519,
        // comment 6896192351, Q3); `copy` before a value that crosses with no word, a number among them (U12); a weak reference to an
        // immutable instance, with no word
        Assert.Empty(Errors(program));
    }

    [Fact]
    public void A_mut_parameter_of_a_message_is_mut_in_message()
    {
        // U9: a method called through a reference, waiting or sent (Q6 of issue 519, comment 6866132292); U11: a `send` of the actor's own
        // method, U11's assumed reading of Q6; a direct call of its own method takes the place, as a class's does (U10)
        const string Bump = "actor A {\n    pub void Bump(mut int n) {\n        n = n + 1\n    }\n}\n\na = spawn A()\nmut x = 1\n";
        Assert.Equal([(ErrorIds.MutInMessage, 9)], Errors(Bump + "a.Bump(mut x)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 9)], Errors(Bump + "send a.Bump(mut x)\nprint(x)\n"));
        Assert.Equal([(ErrorIds.MutInMessage, 4)], Errors("actor A {\n    pub void Go() {\n        mut x = 1\n        send Bump(mut x)\n        print(x)\n    }\n\n    void Bump(mut int n) {\n        n = n + 1\n    }\n}\n"));
        Assert.Empty(Errors("actor A {\n    pub void Go() {\n        mut x = 1\n        Bump(mut x)\n        print(x)\n    }\n\n    void Bump(mut int n) {\n        n = n + 1\n    }\n}\n"));
    }

    [Fact]
    public void A_pub_field_or_a_pub_property_of_an_actor_is_actor_field_public()
    {
        // U8: nothing outside an actor reaches its state (Q4 of issue 519, comment 6866132292); a field and a property without `pub` are the
        // actor's own, as a method without `pub` is (U9)
        Assert.Equal([(ErrorIds.ActorFieldPublic, 2)], Errors("actor A {\n    pub int x = 1\n}\n"));
        Assert.Equal([(ErrorIds.ActorFieldPublic, 2)], Errors("actor A {\n    pub int X => 1\n}\n"));
        Assert.Equal([(ErrorIds.ActorFieldPublic, 3)], Errors("actor A {\n    mut int count = 0\n    pub mut int total = 0\n\n    pub int Get() => count + total\n}\n\na = spawn A()\nprint(a.Get())\n"));

        // In an actor the build does not read, the language's error in place of the build's `not supported` (U1, U16; compiler/README.md)
        Assert.Equal([(ErrorIds.ActorFieldPublic, 2)], Errors("actor A<T> {\n    pub int x = 1\n}\n"));
        Assert.Equal([(ErrorIds.ActorFieldPublic, 2)], Errors("actor A<T> {\n    pub int X => 1\n}\n"));
        Assert.Empty(Errors("actor A {\n    int x = 1\n\n    int Twice => x * 2\n\n    pub int Get() => Twice\n}\n\na = spawn A()\nprint(a.Get())\n"));
    }

    [Theory]
    [InlineData("List<Counter> xs = []\nprint(xs.Count)\n")]
    [InlineData("int Zero(List<Counter> xs) {\n    return 0\n}\n\nprint(Zero([]))\n")]
    [InlineData("Counter? c = null\nprint(c == null)\n")]
    [InlineData("c = spawn Counter()\nxs = [c]\nprint(xs.Count)\n")]
    [InlineData("c = spawn Counter()\nf = (Counter d) => d\nprint(f(c).Get())\n")]
    [InlineData("T Same<T>(T x) => x\n\nc = spawn Counter()\nprint(Same(c).Get())\n")]
    [InlineData("data Holder(Counter C)\n\nh = Holder(spawn Counter())\nprint(h.C.Get())\n")]
    [InlineData("class Holder(Counter C)\n\nh = Holder(spawn Counter())\nprint(h.C.Get())\n")]
    [InlineData("actor B {\n    pub void Take(List<Counter> cs, Map<Counter, int> m) {\n        send cs[0].Add(m[cs[0]] ?? 0)\n    }\n}\n\nc = spawn Counter()\nmut counts = Map<Counter, int>()\ncounts[c] = 1\nb = spawn B()\nb.Take([c], counts)\nprint(c.Get())\n")]
    public void An_actors_reference_stands_inside_another_type(string program)
    {
        // U12: a reference crosses, alone and inside a list, a `?`, a function type, a type argument, a map's key (the owner, 2026-11-14,
        // #519, comment 6880404917, Q10), a field of a class or a data type, and inside a message's argument
        Assert.Empty(Errors(ActorCounter + program));
    }

    [Fact]
    public void A_mutable_instance_crosses_with_a_word_alone()
    {
        // U12: `send-needs-word` at the argument, through a reference, in a `send` and at `spawn` of a constructor's argument, the argument named
        // in the text, by section 6's assumed point that each new compile error's text names its id, the argument and the fix in one line
        // (E2 holds a corpus case to an error's id and line, and this is no case), and `copy` before each makes it cross (the owner, 2026-11-15, #519, comment 6896192351, Q6), and `move` before each makes it cross too
        // (`corpus/actors/move-mutable.kz`), `move-reachable` and `move-at-call` where it cannot
        const string Box = "class Box(mut int N)\n\nactor A(Box B) {\n    pub void Take(Box b) {\n        print(b.N)\n    }\n}\n\nitem = Box(1)\n";
        Assert.Equal([(ErrorIds.SendNeedsWord, 10)], Errors(Box + "a = spawn A(item)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors(Box + "a = spawn A(copy item)\na.Take(item)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors(Box + "a = spawn A(copy item)\nsend a.Take(item)\n"));
        Assert.Empty(Errors(Box + "a = spawn A(copy item)\na.Take(copy item)\nsend a.Take(copy Box(2))\n"));
        Assert.Contains("`item`", ErrorText(Box + "a = spawn A(item)\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_result_that_reaches_a_mutable_instance_or_an_interfaces_value_is_send_needs_word_at_the_call()
    {
        // U12 (the owner, 2026-11-15, #519, comment 6896192351, Q4, "Rust: send-needs-word"): no word stands at a result, so a call that waits
        // and gives a mutable instance, an interface's value or a list of either is `send-needs-word` at the line of the call; an immutable
        // instance crosses back
        const string A = "interface I {\n}\n\nclass Box(mut int N) : I\n\nclass Label(string Text)\n\nactor A {\n    pub Box Make() => Box(1)\n\n    pub I Face() => Box(2)\n\n    pub List<Box> All() => [Box(3)]\n\n    pub Label Name() => Label(\"a\")\n}\n\nvoid Keep(I x) {\n}\n\na = spawn A()\n";
        Assert.Equal([(ErrorIds.SendNeedsWord, 22)], Errors(A + "print(a.Make().N)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 22)], Errors(A + "Keep(a.Face())\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 23)], Errors(A + "print(\n    a.All().Count)\n"));
        Assert.Empty(Errors(A + "print(a.Name().Text)\n"));

        // a function value as a result, read by its written type (comment 6896192351, Q5), and a `send` of such a method, which drops no
        // result (U6)
        Assert.Equal([(ErrorIds.SendNeedsWord, 6)], Errors("actor A {\n    pub () => int Job() => () => 1\n}\n\na = spawn A()\nf = a.Job()\nprint(f())\n"));
        Assert.Equal([(ErrorIds.SendResult, 6)], Errors("actor A {\n    pub () => int Job() => () => 1\n}\n\na = spawn A()\nsend a.Job()\n"));
    }

    [Fact]
    public void A_function_value_crosses_where_the_checker_sees_its_lambda()
    {
        // U12 (the owner, 2026-11-15, #519, comment 6896192351, Q5, "By written type"): a lambda that is the argument itself or bound to an
        // immutable local variable of the same function, whose captures cross, cross; a lambda that captures a mutable
        // instance, with a word or none, one bound to a `mut` variable and a parameter of a function type are `send-needs-word`
        const string Run = "class Box(mut int N)\n\nactor A {\n    pub void Run(() => int job) {\n        print(job())\n    }\n}\n\nint Two() => 2\n\na = spawn A()\nk = 1\nb = Box(1)\n";
        Assert.Empty(Errors(Run + "a.Run(() => k)\nf = () => k + 1\na.Run(f)\nprint(b.N + Two())\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 14)], Errors(Run + "a.Run(() => b.N + k)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 14)], Errors(Run + "a.Run(copy () => b.N + k)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 15)], Errors(Run + "f = () => b.N + k\na.Run(f)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 15)], Errors(Run + "mut f = () => k\na.Run(f)\nf = () => 3\nprint(f() + b.N)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 15)], Errors(Run + "void Pass(A target, () => int g) {\n    target.Run(g)\n}\n\nPass(a, () => b.N + k)\n"));

        // a field, an item and the value of a `match` are read by their written type too, whatever lambda they hold, a field written `move`
        // among them, the word changing nothing
        const string Held = "class Holder(() => int F)\n\nactor A {\n    pub void Run(() => int job) {\n        print(job())\n    }\n}\n\na = spawn A()\nk = 1\n";
        Assert.Equal([(ErrorIds.SendNeedsWord, 12)], Errors(Held + "h = Holder(() => k)\na.Run(h.F)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 12)], Errors(Held + "h = Holder(() => k)\na.Run(move h.F)\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 12)], Errors(Held + "List<() => int> fs = [() => k]\na.Run(fs[0])\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 11)], Errors(Held + "a.Run(match k > 0 {\n    true => () => k\n    false => () => 2\n})\n"));
    }

    [Fact]
    public void A_map_whose_keys_reach_a_class_instance_crosses_as_its_keys_and_values_do()
    {
        // U12 (the owner, 2026-11-16, #519, comment 6923513534, "Rehash each key (Recommended)"): the copy hashes each key again, so such a
        // map is no limit of the build: it crosses with `copy` where its keys hold a `mut` field, with no word where they hold none, and
        // stands after `copy` at a call that crosses nothing; with no word before keys that hold a `mut` field it is `send-needs-word`
        const string Take = "class Box(mut int N)\nclass Tag(string Name)\n\nactor A {\n    pub void Take(Map<Box, int> m, Map<Tag, int> t) {\n        print(m.Count + t.Count)\n    }\n}\n\nint Count(Map<Box, int> m) => m.Count\n\na = spawn A()\n";
        Assert.Empty(Errors(Take + "send a.Take(copy Map<Box, int>(), Map<Tag, int>())\nprint(Count(copy Map<Box, int>()))\n"));
        Assert.Equal([(ErrorIds.SendNeedsWord, 13)], Errors(Take + "send a.Take(Map<Box, int>(), Map<Tag, int>())\n"));
    }

    [Fact]
    public void What_this_build_does_not_make_cross_is_not_supported()
    {
        // U12: a hasher, a handle of section 12; `copy` at a plain call of a function value and of an interface's value, which no word makes
        // cross; an instance of a class of `std/`, whose classes the walk of the file's classes does not hold
        // (knowledge/a-class-of-std-is-no-class-of-the-file.md)
        NotSupportedAt(8, "U12", "actor A {\n    pub void Take(Sha256 h) {\n        print(1)\n    }\n}\n\na = spawn A()\nsend a.Take(Sha256.New())\n");
        // beside a later argument's `mut-in-message`, an error of the language, which the build's limit does not hide (E1, U16)
        Assert.Equal([(ErrorIds.MutInMessage, 9)], Errors("actor A {\n    pub void Take(Sha256 h, mut int n) {\n        n = 1\n    }\n}\n\na = spawn A()\nmut x = 1\nsend a.Take(Sha256.New(), mut x)\nprint(x)\n"));
        NotSupportedAt(5, "U12", "void Call(() => int f) {\n    print(f())\n}\n\nCall(copy () => 1)\n");
        NotSupportedAt(10, "U12", "interface I {\n}\n\nclass Box(int N) : I\n\nvoid Keep(I x) {\n}\n\nI y = Box(1)\nKeep(copy y)\n");
        var (diagnostics, _) = CheckSeeingStd("actor A {\n    pub void Take(HttpHeaders h) {\n        print(h.Get(\"a\") ?? \"\")\n    }\n}\n\na = spawn A()\nsend a.Take(HttpHeaders())\n");
        var only = Assert.Single(diagnostics.Sorted);
        Assert.False(only.IsError, only.ToString());
        Assert.Equal(8, only.Line);
        Assert.EndsWith("(U12)", only.Message, StringComparison.Ordinal);

        // after `move` the limit stands for a handle, a hasher, a command and a child process, whose copy would share the sender's block by
        // its count, held in the value, in a lambda's capture or in a field of a class of `std/`, `HttpRequest`'s body; it is set aside for
        // an instance of a class of `std/` that holds none of them, which the copy brings whole into the receiver's heap
        const string Give = "actor A {\n    pub void Take(@ x) {\n        print(1)\n    }\n}\n\nvoid Give(A a, move @ x) {\n    send a.Take(move x)\n}\n";
        NotSupportedAt(8, "U12", Give.Replace("@", "File", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", Give.Replace("@", "Sha256", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", Give.Replace("@", "Command", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", Give.Replace("@", "ChildProcess", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", "actor A {\n    pub void Run(() => string f) {\n        print(f())\n    }\n}\n\nvoid Give(A a, move Sha256 h) {\n    send a.Run(move () => \"{h}\")\n}\n");
        var (request, _) = CheckSeeingStd(Give.Replace("@", "HttpRequest", StringComparison.Ordinal));
        var refused = Assert.Single(request.Sorted);
        Assert.False(refused.IsError, refused.ToString());
        Assert.Equal(8, refused.Line);
        Assert.EndsWith("(U12)", refused.Message, StringComparison.Ordinal);
        Assert.Empty(CheckSeeingStd(Give.Replace("@", "HttpHeaders", StringComparison.Ordinal)).Diagnostics.Items);

        // the walk reads a list's items, a map's keys and values, a union's cases, a `?` among them, a data value's fields, a type argument
        // a data value met before holds, a class of the file's fields and a weak reference's target, in a list, since no parameter is
        // written `weak`
        NotSupportedAt(8, "U12", Give.Replace("@", "List<File>", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", Give.Replace("@", "Map<string, Sha256>", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", Give.Replace("@", "Map<Keeper, int>", StringComparison.Ordinal) + "\nclass Keeper(mut File F)\n"); // a key compared by identity (K4)
        NotSupportedAt(8, "U12", Give.Replace("@", "File?", StringComparison.Ordinal));
        NotSupportedAt(8, "U12", Give.Replace("@", "Holder", StringComparison.Ordinal) + "\ndata Holder(File F)\n");
        NotSupportedAt(8, "U12", Give.Replace("@", "Wrap<Wrap<File>>", StringComparison.Ordinal) + "\ndata Wrap<T>(T A)\n");
        NotSupportedAt(8, "U12", Give.Replace("@", "Keeper", StringComparison.Ordinal) + "\nclass Keeper(File F)\n");
        NotSupportedAt(8, "U12", Give.Replace("@", "List<weak Keeper?>", StringComparison.Ordinal) + "\nclass Keeper(File F)\n");

        // a value of a type parameter, read on its function's text, is the limit after `move` too, since the copy of the function for a
        // `Sha256` or a `File` would share the sender's block (probed: the sender's crash and restart, then the receiver's call of the
        // lambda, ended with exit 139 under the fenced allocator): captured by a lambda of a message, held in a list a lambda captures,
        // and captured by a lambda among a `spawn`'s arguments; a lambda that captures no such value crosses
        const string Generic = "actor A {\n    pub void Run(() => int f) {\n        print(f())\n    }\n}\n\nint One<T>(T x) => 1\n\n";
        NotSupportedAt(10, "U12", Generic + "void Give<T>(A a, move T x) {\n    send a.Run(move () => One(x))\n}\n");
        NotSupportedAt(11, "U12", Generic + "void Give<T>(A a, move T x) {\n    xs = [x]\n    send a.Run(move () => xs.Count)\n}\n");
        NotSupportedAt(13, "U12", Generic + "actor B(() => int F) {\n}\n\nvoid Start<T>(move T x) {\n    b = spawn B(move () => One(x))\n    print(b)\n}\n");
        Clean(Generic + "void Give<T>(A a, T x) {\n    n = One(x)\n    send a.Run(move () => n)\n}\n");
    }

    [Fact]
    public void An_actors_reference_has_a_text_and_compares_by_the_actor()
    {
        // U2: `print`, an interpolation, `==` and `!=` of two references to actors of one type (Q10 of issue 519, comment 6866132292); two
        // actors' types are type-mismatch, as two classes that no base joins are (T18, U2)
        Assert.Empty(Errors(ActorCounter + "c = spawn Counter()\nd = spawn Counter()\nprint(c)\nprint(\"{c} and {d}\")\nprint(c == c)\nprint(c != d)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 18)], Errors(ActorCounter + "actor Other {\n}\n\nc = spawn Counter()\no = spawn Other()\nprint(c == o)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 14)], Errors(ActorCounter + "c = spawn Counter()\nprint(c == 1)\n"));
    }

    [Fact]
    public void A_log_call_inside_an_actor_is_checked_as_one_outside_it()
    {
        // P8: a log call stands in an actor's method as in a class's (section 12, the owner, 2026-11-27, #274, comment 7216348897), its
        // template's holes, a field of the actor among them, and its level checked as anywhere else
        Assert.Empty(Errors("actor A {\n    int n = 1\n\n    pub void Go(int k) {\n        Log.Information(\"go {k} {n}\")\n    }\n}\n"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("actor A {\n    pub void Go() {\n        Log.Notice(\"go\")\n    }\n}\n"));
        Assert.Equal([(ErrorIds.UnknownName, 3)], Errors("actor A {\n    pub void Go() {\n        Log.Information(\"go {missing}\")\n    }\n}\n"));
    }

    [Fact]
    public void This_as_a_value_inside_an_actor_is_its_own_reference()
    {
        // U10: `this` as a value inside an actor is its reference, of the actor's type (Q7 of issue 519, comment 6866132292), which a message
        // takes as any reference (U12); before a member it reads the actor's own state
        Assert.Empty(Errors("actor A {\n    int n = 1\n\n    pub int Me() => Same(this) + this.n\n}\n\nint Same(A a) => 1\n"));
        Assert.Empty(Errors("actor B {\n    pub void Hello(A from) {\n        send from.Back()\n    }\n}\n\nactor A(B Peer) {\n    pub void Start() {\n        send Peer.Hello(this)\n    }\n\n    pub void Back() {\n        print(this == this)\n    }\n}\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 6)], Errors("class Box(int N)\n\nactor A {\n    int n = 1\n\n    pub Box Me() => this\n}\n"));
    }

    // ---- the block `attempt { ... }` (U46 to U50) ------------------------------------------------------------------------------

    /// <summary>A function that throws a <c>Bad</c> for a positive argument, and the line the program after it starts at, 11.</summary>
    private const string Throwing = "data Bad(string Why)\n\nint F(int n) {\n    if n > 0 {\n        throw Bad(\"big\")\n    }\n\n    return n\n}\n\n";

    /// <summary>The one diagnostic of a program that sees <c>std/</c>: <c>not supported</c>, at <paramref name="line"/>, naming <paramref name="rule"/> last.</summary>
    private static void NotSupportedSeeingStdAt(int line, string rule, string program)
    {
        var (diagnostics, _) = CheckSeeingStd(program);
        var only = Assert.Single(diagnostics.Items);
        Assert.False(only.IsError, only.Message);
        Assert.Equal(line, only.Line);
        Assert.EndsWith($"({rule})", only.Message);
    }

    [Fact]
    public void An_attempt_is_the_union_of_its_blocks_value_and_Crashed_read_as_a_calls_union()
    {
        // U46 (assumed: T18 of comment 6980152255): a postfix `else` handles the cases its arms name, `Crashed` with no type arguments
        // naming the case (a reading of the build), and a case it leaves propagates; a written union type keeps the cases; the case passes
        // through a signature that lists it
        Assert.Empty(ErrorsSeeingStd(Throwing + "v = attempt { F(1) } else {\n    Crashed c => -1\n}\nprint(v)\n"));
        Assert.Empty(ErrorsSeeingStd(Throwing + "int | Crashed<Bad | RuntimeError> v = attempt { F(1) }\nmatch v {\n    int n => print(n)\n    Crashed<Bad | RuntimeError> c => print(c.Place.Line)\n}\n"));
        Assert.Empty(ErrorsSeeingStd(Throwing + "int | Crashed<Bad | RuntimeError> Read(int n) {\n    v = attempt { F(n) }\n    return v\n}\n\nr = Read(1) else {\n    Crashed<Bad | RuntimeError> c => 0\n}\nprint(r)\n"));

        // with no `else` and no written type it propagates: the top-level code has no caller to pass it to (O9), and a function whose
        // signature lists no case beside its success cannot let it leave (O3)
        Assert.Equal([(ErrorIds.UnlistedCase, 11)], ErrorsSeeingStd(Throwing + "v = attempt { F(1) }\nprint(v)\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 12)], ErrorsSeeingStd(Throwing + "int Read(int n) {\n    v = attempt { F(n) }\n    return v\n}\n\nprint(Read(1))\n"));

        // every file sees `Crashed`, so that a signature names it (a reading of the build), and a file's own type of that name is
        // `redeclared` (V9)
        Assert.Equal([(ErrorIds.Redeclared, 1)], ErrorsSeeingStd("data Crashed(int Code)\n\nprint(1)\n"));
    }

    [Fact]
    public void The_reason_of_an_attempt_is_what_its_block_can_throw_and_the_runtimes_error_type()
    {
        // U46 (assumed: the small defaults of comment 6980152255): a `match` on the `Reason` that leaves out the type the block's code throws,
        // or the runtime's error type, is not exhaustive
        const string arms = "v = attempt { F(1) } else {\n    Crashed c => {\n        match c.Reason {\n@        }\n\n        -1\n    }\n}\nprint(v)\n";
        Assert.Empty(ErrorsSeeingStd(Throwing + arms.Replace("@", "            Bad b => print(b.Why)\n            RuntimeError e => print(e.Detail)\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 13)], ErrorsSeeingStd(Throwing + arms.Replace("@", "            Bad b => print(b.Why)\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.MatchNotExhaustive, 13)], ErrorsSeeingStd(Throwing + arms.Replace("@", "            RuntimeError e => print(e.Detail)\n", StringComparison.Ordinal)));

        // a block whose code throws nothing has the runtime's error type alone as its `Reason`
        Assert.Empty(ErrorsSeeingStd("v = attempt { 1 } else {\n    Crashed c => {\n        print(c.Reason.Detail)\n        -1\n    }\n}\nprint(v)\n"));
    }

    [Fact]
    public void The_block_of_an_attempt_takes_values_and_a_mutable_instance_only_after_copy()
    {
        // U47 (assumed: T19 of comment 6980152255): a value and an immutable instance with no word, a mutable instance after `copy`, and one
        // read bare is `capture-needs-word` at the name
        const string box = "class Box(mut int N)\nclass Point(int X)\n\nint Get(Box x) => x.N\n\n";
        Assert.Empty(ErrorsSeeingStd(box + "b = Box(1)\np = Point(2)\nn = 3\nv = attempt { Get(copy b) + p.X + n } else {\n    Crashed c => 0\n}\nprint(v)\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 9)], ErrorsSeeingStd(box + "b = Box(1)\nv = attempt {\n    x = 1\n    return b.N + x\n} else {\n    Crashed c => 0\n}\nprint(v)\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 9)], ErrorsSeeingStd(box + "b = Box(1)\nv = attempt {\n    x = Get(copy b)\n    return b.N + x\n} else {\n    Crashed c => 0\n}\nprint(v)\n"));

        // a read inside an `attempt` in the block is the inner block's, which reports it once
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 8)], ErrorsSeeingStd(box + "b = Box(1)\nv = attempt {\n    w = attempt { b.N } else {\n        Crashed c => 0\n    }\n\n    return w\n} else {\n    Crashed c => 0\n}\nprint(v)\n"));

        // the text names `copy` and `move`, in the words of a statement of a `parallel` block (Z5; the owner, 2026-12-04, issue 519, comment
        // 7406725057, AM3, "It names `move` too"), where the build takes `move`; for a variable of a loop and a field of the actor, which the
        // build takes with `copy` alone (`What_this_build_does_not_bring_into_or_out_of_the_child_of_an_attempt_is_not_supported`), and a
        // `retry`'s body, which reads `move` as `copy` (AM4), it names `copy` alone
        var error = Assert.Single(CheckSeeingStd(box + "b = Box(1)\nv = attempt { b.N } else {\n    Crashed c => 0\n}\nprint(v)\n").Diagnostics.Items);
        Assert.Equal((ErrorIds.CaptureNeedsWord, 7), (error.Id, error.Line));
        Assert.Contains("only with `copy` before it, for a deep copy, or with `move` before it, which hands it the instance and ends the variable at the block (U47, U12)", error.Message, StringComparison.Ordinal);
        string[] copyAlone =
        [
            box + "for b in [Box(1)] {\n    v = attempt { b.N } else {\n        Crashed c => 0\n    }\n    print(v)\n}\n",
            box + "actor A {\n    mut Box box = Box(1)\n\n    pub int Go() {\n        v = attempt { box.N } else {\n            Crashed c => 0\n        }\n\n        return v\n    }\n}\n\na = spawn A()\nprint(a.Go())\n",
            box + "b = Box(1)\nv = retry 2 {\n    b.N\n} else {\n    0\n}\nprint(v)\n",
        ];
        foreach (var program in copyAlone)
        {
            var only = Assert.Single(CheckSeeingStd(program).Diagnostics.Items);
            Assert.Equal(ErrorIds.CaptureNeedsWord, only.Id);
            Assert.EndsWith("only with `copy` before it, for a deep copy (U47, U12)", only.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>The functions of a pointer, of a view and of a value that holds a pointer; the program's next line is 11.</summary>
    private const string PointerAttempt = "data Slot(long* P)\n\nint Look(long* q) => 1\n\nint Peek(AtomicLong a) => 1\n\nint Use(Slot s) => 1\n\nlong* Give() => null\n\n";

    // U47, U12, R19 (the owner, 2026-11-21, #582, comment 7062996932, Q25 1): a pointer or a view of an atomic type that the block of an
    // `attempt` takes, at its first read in the block, or that the block's value reaches, at the `attempt`, is `pointer-crosses`, as for a
    // message's argument and result
    [Theory]
    [InlineData("mut long word = 5\nptr = &word\nv = attempt {\n    x = 1\n    return Look(ptr) + x\n} else {\n    Crashed c => 0\n}\nprint(v)\n", 15)] // a pointer the block takes, at its read
    [InlineData("mut long word = 5\nview = AtomicLong.FromPtr(&word)\nv = attempt { Peek(view) } else {\n    Crashed c => 0\n}\nprint(v)\n", 13)] // a view
    [InlineData("mut long word = 5\nslot = Slot(&word)\nv = attempt { Use(slot) } else {\n    Crashed c => 0\n}\nprint(v)\n", 13)] // a value that holds one
    [InlineData("v = attempt { Give() } else {\n    Crashed c => Give()\n}\nprint(v == null)\n", 11)] // the block's value
    [InlineData("v = attempt { Slot(Give()) } else {\n    Crashed c => Slot(Give())\n}\nprint(Use(v))\n", 11)] // a value that holds one
    public void A_pointer_or_a_view_that_the_block_of_an_attempt_takes_or_gives_back_is_pointer_crosses(string program, int line) =>
        Assert.Equal([(ErrorIds.PointerCrosses, line)], ErrorsSeeingStd(PointerAttempt + program, "raw"));

    [Fact]
    public void A_block_of_an_attempt_that_takes_and_gives_no_pointer_is_read_clean_beside_pointers()
    {
        // the positive controls of the rows of `pointer-crosses`: the pointer read outside the block, whose value alone the block takes, and
        // a block that reads a pointer of its own and gives a `bool`
        Assert.Empty(ErrorsSeeingStd(PointerAttempt + "mut long word = 5\nptr = &word\nn = Look(ptr)\nv = attempt { n + 1 } else {\n    Crashed c => 0\n}\nprint(v)\n", "raw"));
        Assert.Empty(ErrorsSeeingStd(PointerAttempt + "v = attempt { Give() == null } else {\n    Crashed c => false\n}\nprint(v)\n", "raw"));
    }

    [Fact]
    public void An_assignment_in_the_block_of_an_attempt_of_what_it_takes_is_capture_assign()
    {
        // U47 (assumed: T19 of comment 6980152255): a variable around the block, and a field of the actor whose method runs it, which the
        // block takes by value at its start; reading the field is no error
        Assert.Equal([(ErrorIds.CaptureAssign, 3)], ErrorsSeeingStd("mut n = 1\nv = attempt {\n    n = 2\n    return n\n} else {\n    Crashed c => 0\n}\nprint(v + n)\n"));
        const string actor = "actor A {\n    mut int count = 0\n\n    pub int Go() {\n        v = attempt {\n@        } else {\n            Crashed c => 0\n        }\n\n        return v\n    }\n}\n\na = spawn A()\nprint(a.Go())\n";
        Assert.Equal([(ErrorIds.CaptureAssign, 6)], ErrorsSeeingStd(actor.Replace("@", "            count = 1\n            return count\n", StringComparison.Ordinal)));
        Assert.Empty(ErrorsSeeingStd(actor.Replace("@", "            return count + 1\n", StringComparison.Ordinal)));
    }

    [Fact]
    public void Return_in_the_block_of_an_attempt_gives_its_value_and_in_an_arm_leaves_the_function()
    {
        // U48 (assumed: T20 of comment 6980152255): the block's `return`s give an `int`, its value, as a lambda's do, and the arm's `return`
        // gives the function's `string`
        Assert.Empty(ErrorsSeeingStd(Throwing + "string Read(int n) {\n    v = attempt {\n        if n > 1 {\n            return 2\n        }\n\n        return F(n)\n    } else {\n        Crashed c => return \"crashed\"\n    }\n\n    return \"{v}\"\n}\n\nprint(Read(1))\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], ErrorsSeeingStd("int Read(int n) {\n    v = attempt {\n        return \"two\"\n    } else {\n        Crashed c => return 0\n    }\n\n    return v\n}\n\nprint(Read(1))\n"));
    }

    [Fact]
    public void A_block_of_an_attempt_that_holds_one_block_alone_gives_that_block_s_value()
    {
        // U46 with J4, J14: the block a keyword's use fills, `retry`'s body, stands alone in its template's `attempt`, and a block of one
        // expression inside gives that expression's value (assumed: the build's reading); a block of more statements gives none. A file
        // writes no block alone as a statement, so the use of `std/`'s `retry` is what makes one
        Assert.Empty(ErrorsSeeingStd("v = retry 2 {\n    1\n} else {\n    0\n}\nprint(v)\n"));
        Assert.Equal([(ErrorIds.Syntax, 1), (ErrorIds.Syntax, 3)], ErrorsSeeingStd("v = retry 2 {\n    print(0)\n    1\n} else {\n    0\n}\nprint(v)\n"));
    }

    [Fact]
    public void What_this_build_does_not_bring_into_or_out_of_the_child_of_an_attempt_is_not_supported()
    {
        // U47: `this`, a method or a property of the class whose method runs the `attempt`; U46: a block whose value is a union
        const string actor = "actor A {\n    pub int Get() => 1\n\n    pub int Go() {\n        v = attempt { @ } else {\n            Crashed c => 0\n        }\n\n        return v\n    }\n}\n\na = spawn A()\nprint(a.Go())\n";
        NotSupportedSeeingStdAt(5, "U47", actor.Replace("@", "this.Get()", StringComparison.Ordinal));
        NotSupportedSeeingStdAt(5, "U47", actor.Replace("@", "Get()", StringComparison.Ordinal));
        NotSupportedSeeingStdAt(3, "U46", "int? Maybe() => null\n\nv = attempt { Maybe() } else {\n    Crashed c => 0\n}\nprint(v)\n");

        // U47 with Z5: a `move` in the block of what the build does not hand it, each at the `move`, with a text that names the form: a field
        // of the actor that runs the `attempt` (the owner, 2026-12-04, issue 519, comment 7406725057, AM2, "`not supported`"), the variable
        // of a loop, whose list holds the instance too (Z5), and, as the build's narrowest readings of AM4, AM6 and AM8, a chain of three
        // blocks, of `attempt`s alone, through a statement of a `parallel` block and through two of them, a `retry` inside a block that takes
        // the variable from around it, the block of an `attempt` and a statement, and an `attempt` inside the body of a `retry`
        const string grow = "class Cart(mut int Items)\n\nint Grow(move Cart c) {\n    c.Items = c.Items + 1\n    return c.Items\n}\n\n";
        const string chain = "`move cart` in the innermost of 3 blocks nested one in another, each the block of an `attempt` or a statement of a `parallel` block, of a variable from around the outermost, which this build hands on from a block to one block inside it alone";
        const string retryAround = "`move cart` in the body of a `retry` inside the block of an `attempt` or a statement of a `parallel` block, of a variable from around that block, which this build neither copies for each run nor hands on from block to block";
        (int Line, string Rule, string Text, string Program)[] moves =
        [
            (12, "U47", "`move box` of the field `box` of `Shop`, whose code runs the `attempt`, which the block takes by value at its start and this build does not take out of the instance",
                "actor Shop {\n    mut Cart box = Cart(1)\n\n    pub int Go() {\n        n = attempt { Grow(move box) } else {\n            Crashed c => 0\n        }\n\n        return n\n    }\n}\n\ns = spawn Shop()\nprint(s.Go())\n"),
            (9, "U47, Z5, U12", "`move cart` of the variable of a loop in the block of an `attempt`, whose list holds the instance too",
                "for cart in [Cart(1)] {\n    n = attempt { Grow(move cart) } else {\n        Crashed c => 0\n    }\n    print(n)\n}\n"),
            (11, "U47, Z5", chain,
                "cart = Cart(2)\nv = attempt {\n    w = attempt {\n        u = attempt { Grow(move cart) } else {\n            Crashed c => 0\n        }\n\n        return u\n    } else {\n        Crashed c => 0\n    }\n\n    return w\n} else {\n    Crashed c => 0\n}\nprint(v)\n"),
            (11, "U47, Z5", chain,
                "cart = Cart(2)\nparallel {\n    n = attempt {\n        w = attempt { Grow(move cart) } else {\n            Crashed c => 0\n        }\n\n        return w\n    } else {\n        Crashed c => 0\n    }\n    m = 1\n}\nprint(n + m)\n"),
            (12, "U47, Z5", chain,
                "cart = Cart(2)\nv = attempt {\n    parallel {\n        parallel {\n            w = Grow(move cart)\n            z = 1\n        }\n        y = 2\n    }\n\n    return w + z + y\n} else {\n    Crashed c => 0\n}\nprint(v)\n"),
            (10, "J14, U47, Z5", retryAround,
                "cart = Cart(2)\nv = attempt {\n    w = retry 2 { Grow(move cart) } else { 0 }\n    return w\n} else {\n    Crashed c => 0\n}\nprint(v)\n"),
            (10, "J14, U47, Z5", retryAround,
                "cart = Cart(2)\nparallel {\n    n = retry 2 { Grow(move cart) } else { 0 }\n    m = 1\n}\nprint(n + m)\n"),
            (10, "J14, U47, Z5", "`move cart` in an `attempt` or a `parallel` block inside the body of a `retry`, of a variable from outside the `retry`, which this build neither copies for each run nor hands on from block to block",
                "cart = Cart(2)\nv = retry 2 {\n    attempt { Grow(move cart) } else {\n        Crashed c => 0\n    }\n} else {\n    0\n}\nprint(v)\n"),
        ];
        foreach (var (line, rule, text, program) in moves)
        {
            NotSupportedSeeingStdAt(line, rule, grow + program);
            var only = Assert.Single(CheckSeeingStd(grow + program).Diagnostics.Items);
            Assert.True(only.IsNotSupported, only.ToString());
            Assert.Contains(text, only.Message, StringComparison.Ordinal);

            // the positive control of each: the same block with `copy` in place of `move`
            Assert.Empty(ErrorsSeeingStd(grow + program.Replace("(move ", "(copy ", StringComparison.Ordinal)));
        }

        // the positive control: the same actor whose block names a value of its own
        Assert.Empty(ErrorsSeeingStd(actor.Replace("@", "1", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_block_of_an_attempt_takes_a_variable_with_move_and_ends_it_at_the_attempt()
    {
        // U47 with Z5 (the owner, 2026-12-04, issue 519, comment 7406725057, AM1, "Follow Z5"): `move` of a variable around the block hands the block its instance, for
        // a parameter written `move`, for one not written so and in a message, and a parameter written `move` of the function around it is
        // the block's to take; `copy` keeps the variable
        const string grow = "class Cart(mut int Items)\n\nint Grow(move Cart c) {\n    c.Items = c.Items + 1\n    return c.Items\n}\n\nint Count(Cart c) => c.Items\n\n";
        Assert.Empty(ErrorsSeeingStd(grow + "a = Cart(1)\nb = Cart(2)\nv = attempt { Grow(move a) + Count(move b) } else {\n    Crashed c => 0\n}\nprint(v)\n"));
        Assert.Empty(ErrorsSeeingStd(grow + "actor Shop {\n    pub int Take(Cart c) => c.Items\n}\n\nshop = spawn Shop()\ncart = Cart(2)\nv = attempt { shop.Take(move cart) } else {\n    Crashed c => 0\n}\nprint(v)\n"));
        Assert.Empty(ErrorsSeeingStd(grow + "int F(move Cart p) {\n    v = attempt { Grow(move p) } else {\n        Crashed c => 0\n    }\n\n    return v\n}\n\nprint(F(move Cart(1)))\n"));
        const string after = "cart = Cart(2)\nv = attempt { Grow(@ cart) } else {\n    Crashed c => #\n}\nprint(v + cart.Items)\n";
        Assert.Empty(ErrorsSeeingStd(grow + after.Replace("@", "copy", StringComparison.Ordinal).Replace("#", "cart.Items", StringComparison.Ordinal)));

        // the variable ends where the block starts: a read after the `attempt`, and in its `else` arm, is `used-after-move`, whose text names
        // the `move` and the block, and a read of a value that reaches the instance is too (Z5, U12)
        var moved = after.Replace("@", "move", StringComparison.Ordinal);
        var error = Assert.Single(CheckSeeingStd(grow + moved.Replace("#", "0", StringComparison.Ordinal)).Diagnostics.Items);
        Assert.Equal((ErrorIds.UsedAfterMove, 14), (error.Id, error.Line));
        Assert.Equal("`cart` is used after `move cart` at line 11, in the block of an `attempt`, which takes `cart` where the block starts; `copy` in place of `move` keeps `cart`, or `cart` is assigned again before this use (U47, U12)", error.Message);
        Assert.Equal([(ErrorIds.UsedAfterMove, 12)], ErrorsSeeingStd(grow + "cart = Cart(2)\nv = attempt { Grow(move cart) } else {\n    Crashed c => cart.Items\n}\nprint(v)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 18)], ErrorsSeeingStd(grow + "class Holder(Cart C)\n\ncart = Cart(2)\nholder = Holder(cart)\nv = attempt { Grow(move cart) } else {\n    Crashed c => 0\n}\nprint(v)\nprint(holder.C.Items)\n"));

        // a loop around the `attempt` reaches the `move` of an earlier round, and a read in the block before the `move` is `capture-needs-word`
        Assert.Equal([(ErrorIds.UsedAfterMove, 12)], ErrorsSeeingStd(grow + "cart = Cart(2)\nfor i in 0..<2 {\n    n = attempt { Grow(move cart) } else {\n        Crashed c => 0\n    }\n    print(n + i)\n}\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 12)], ErrorsSeeingStd(grow + "cart = Cart(2)\nn = attempt {\n    x = cart.Items\n    return Grow(move cart) + x\n} else {\n    Crashed c => 0\n}\nprint(n)\n"));

        // a parameter not written `move` is the caller's: `move-reachable`, whose text names the block (U12)
        error = Assert.Single(CheckSeeingStd(grow + "int F(Cart p) {\n    v = attempt { Grow(move p) } else {\n        Crashed c => 0\n    }\n\n    return v\n}\n\nprint(F(Cart(1)))\n").Diagnostics.Items);
        Assert.Equal((ErrorIds.MoveReachable, 11), (error.Id, error.Line));
        Assert.Equal("`move p` cannot hand the block of an `attempt` what it names: `p` is a parameter not written `move`, which the function's caller still holds; `copy` in place of `move` gives the block a copy (U47, U12)", error.Message);
    }

    [Fact]
    public void A_move_of_a_variable_from_around_two_blocks_is_handed_on_from_the_outer_block_to_the_inner()
    {
        // U47 with Z5 (the owner, 2026-12-04, issue 519, comment 7406725057, AM6 and AM8, "Chained block to block"): `move` in an `attempt`
        // or a statement of a `parallel` block inside the block of an `attempt`, and in the block of an `attempt` inside a statement of a
        // `parallel` block, of a variable from around the outer block, builds; `copy` keeps the variable
        const string grow = "class Cart(mut int Items)\n\nint Grow(move Cart c) {\n    c.Items = c.Items + 1\n    return c.Items\n}\n\n";
        const string nested = "cart = Cart(2)\nv = attempt {\n    w = attempt { Grow(@ cart) } else {\n        Crashed c => 0\n    }\n\n    return w + #\n} else {\n    Crashed c => 0\n}\nprint(v + $)\n";
        const string inParallel = "cart = Cart(2)\nv = attempt {\n    parallel {\n        w = Grow(@ cart)\n        z = 1\n    }\n\n    return w + z + #\n} else {\n    Crashed c => 0\n}\nprint(v + $)\n";
        const string inStatement = "cart = Cart(2)\nparallel {\n    n = attempt { Grow(@ cart) } else {\n        Crashed c => #\n    }\n    m = 1\n}\nprint(n + m + $)\n";
        static string With(string program, string word, string inside, string after) => grow + program.Replace("@", word, StringComparison.Ordinal)
            .Replace("#", inside, StringComparison.Ordinal).Replace("$", after, StringComparison.Ordinal);
        foreach (var program in new[] { nested, inParallel, inStatement })
        {
            Assert.Empty(ErrorsSeeingStd(With(program, "move", "0", "1")));
            Assert.Empty(ErrorsSeeingStd(With(program, "copy", "0", "cart.Items")));
        }

        // with `copy`, a read in the outer block after the inner one, or in the statement, is that block's own bare read of the instance
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 14)], ErrorsSeeingStd(With(nested, "copy", "cart.Items", "1")));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 15)], ErrorsSeeingStd(With(inParallel, "copy", "cart.Items", "1")));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 11)], ErrorsSeeingStd(With(inStatement, "copy", "cart.Items", "1")));

        // the variable ends where the outer block starts, a read after it `used-after-move` naming the `move` and the block, and the inner
        // block takes it from the outer one, a read in the outer block after the inner one `used-after-move` too, and so in the `else` arm
        // of an `attempt` in a statement
        var error = Assert.Single(CheckSeeingStd(With(nested, "move", "0", "cart.Items")).Diagnostics.Items);
        Assert.Equal((ErrorIds.UsedAfterMove, 18), (error.Id, error.Line));
        Assert.Equal("`cart` is used after `move cart` at line 10, in the block of an `attempt`, which takes `cart` where the block starts; `copy` in place of `move` keeps `cart`, or `cart` is assigned again before this use (U47, U12)", error.Message);
        Assert.Equal([(ErrorIds.UsedAfterMove, 14)], ErrorsSeeingStd(With(nested, "move", "cart.Items", "1")));
        Assert.Equal([(ErrorIds.UsedAfterMove, 19)], ErrorsSeeingStd(With(inParallel, "move", "0", "cart.Items")));
        Assert.Equal([(ErrorIds.UsedAfterMove, 15)], ErrorsSeeingStd(With(inParallel, "move", "cart.Items", "1")));
        Assert.Equal([(ErrorIds.UsedAfterMove, 15)], ErrorsSeeingStd(With(inStatement, "move", "0", "cart.Items")));
        Assert.Equal([(ErrorIds.UsedAfterMove, 11)], ErrorsSeeingStd(With(inStatement, "move", "cart.Items", "1")));

        // `capture-needs-word` in the inner block names `move`, which the chain takes (AM3), and `copy` alone where a third block would hand it on
        const string bare = "cart = Cart(2)\nv = attempt {\n    w = attempt { cart.Items } else {\n        Crashed c => 0\n    }\n\n    return w\n} else {\n    Crashed c => 0\n}\nprint(v)\n";
        error = Assert.Single(CheckSeeingStd(grow + bare).Diagnostics.Items);
        Assert.Equal((ErrorIds.CaptureNeedsWord, 10), (error.Id, error.Line));
        Assert.EndsWith("only with `copy` before it, for a deep copy, or with `move` before it, which hands it the instance and ends the variable at the block (U47, U12)", error.Message, StringComparison.Ordinal);
        error = Assert.Single(CheckSeeingStd(grow + bare.Replace("attempt { cart.Items }", "attempt { attempt { cart.Items } else {\n        Crashed d => 0\n    } }", StringComparison.Ordinal)).Diagnostics.Items);
        Assert.Equal((ErrorIds.CaptureNeedsWord, 10), (error.Id, error.Line));
        Assert.EndsWith("only with `copy` before it, for a deep copy (U47, U12)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_move_in_the_body_of_a_retry_reads_as_copy_for_each_run_and_warns()
    {
        // U47, J14 (the owner, 2026-12-04, issue 519, comment 7406725057, AM4, "A copy for each run" and "The copy warning"): `move` in the
        // body of a `retry` of a variable from outside it reads as `copy` for each run, which leaves the variable as it was, and draws the
        // warning `move-copies` at the `move`, once for the body that the template's two `attempt`s hold, whose text names the `retry`, the
        // copy for each run and `copy cart`; a variable of a loop is read so too, and `copy` draws no warning
        const string grow = "class Cart(mut int Items)\n\nint Grow(move Cart c) {\n    c.Items = c.Items + 1\n    return c.Items\n}\n\nint Count(Cart c) => c.Items\n\n";
        const string retry = "cart = Cart(2)\nv = retry 2 {\n    @\n} else {\n    0\n}\nprint(v + cart.Items)\n";
        foreach (var body in new[] { "Grow(move cart)", "Count(move cart)" })
        {
            var (diagnostics, _) = CheckSeeingStd(grow + retry.Replace("@", body, StringComparison.Ordinal));
            var warning = Assert.Single(diagnostics.Items);
            Assert.Equal((DiagnosticKind.Warning, LintIds.MoveCopies, 12), (warning.Kind, warning.Id, warning.Line));
            Assert.Equal("`move cart` in the body of a `retry` reads as `copy cart`, a copy of the instance for each run, since each run reads `cart` from outside the body: write `copy cart` (J14, U47)", warning.Message);
            Assert.Empty(CheckSeeingStd(grow + retry.Replace("@", body.Replace("move", "copy", StringComparison.Ordinal), StringComparison.Ordinal)).Diagnostics.Items);
        }

        var loop = Assert.Single(CheckSeeingStd(grow + "for cart in [Cart(1)] {\n    v = retry 2 { Grow(move cart) } else { 0 }\n    print(v + cart.Items)\n}\n").Diagnostics.Items);
        Assert.Equal((DiagnosticKind.Warning, LintIds.MoveCopies, 11), (loop.Kind, loop.Id, loop.Line));
    }

    [Fact]
    public void A_statement_of_a_parallel_block_reads_no_variable_another_statement_assigns()
    {
        // Z2: the names the statements declare stand after the block, and in the top-level code a top-level function declares none of them
        // (F16); Z3: a read of another statement's variable, an earlier one's or one a statement written after it declares, in a block, a
        // lambda or a `parallel` block of the statement, is `sibling-read` at the read
        Assert.Empty(Errors("parallel {\n    a = 1\n    b = 2\n}\nprint(a + b)\n"));

        // Z2 with V9: a second declaration of a name in another statement is one error at it, `capture-assign` for `name = value` (Z4)
        // and `redeclared` for one written `mut` or with its type
        Assert.Equal([(ErrorIds.CaptureAssign, 3)], Errors("parallel {\n    a = 1\n    a = 2\n}\nprint(a)\n"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("parallel {\n    mut a = 1\n    mut a = 2\n}\nprint(a)\n"));
        Assert.Equal([(ErrorIds.Redeclared, 3)], Errors("parallel {\n    int a = 1\n    int a = 2\n}\nprint(a)\n"));
        Assert.Equal([(ErrorIds.Redeclared, 7)], Errors("parallel {\n    a = 1\n    b = 2\n}\n\nint F() {\n    a = 3\n    return a\n}\n\nprint(a + b + F())\n"));
        Assert.Equal([(ErrorIds.SiblingRead, 2)], Errors("parallel {\n    b = a + 1\n    a = 2\n}\nprint(a + b)\n"));
        Assert.Equal([(ErrorIds.SiblingRead, 5)], Errors("n = 3\nparallel {\n    a = 1\n    if n > 1 {\n        print(a)\n    }\n}\nprint(a)\n"));
        Assert.Equal([(ErrorIds.SiblingRead, 5)], Errors("int Apply(() => int f) => f()\n\nparallel {\n    a = 1\n    b = Apply(() => a)\n}\nprint(a + b)\n"));
        Assert.Equal([(ErrorIds.SiblingRead, 5)], Errors("parallel {\n    a = 1\n    parallel {\n        b = 2\n        c = a\n    }\n}\nprint(b + c)\n"));

        // a name a statement declares in a block of its own is the statement's, beside a statement after it that declares the same name
        Assert.Empty(Errors("n = 3\nparallel {\n    if n > 1 {\n        a = 1\n        print(a)\n    }\n    a = 2\n}\nprint(a)\n"));

        // and only there: a read in another branch of the statement reads the variable of the statement after it (Z3); a loop's
        // variable, a binding of an arm and a lambda's parameter of that name are the statement's too
        Assert.Equal([(ErrorIds.SiblingRead, 7)], Errors("n = 3\nparallel {\n    if n > 1 {\n        a = 1\n        print(a)\n    } else {\n        print(a)\n    }\n    a = 2\n}\nprint(a)\n"));
        Assert.Empty(Errors("parallel {\n    for a in [1, 2] {\n        print(a)\n    }\n    a = 3\n}\nprint(a)\n"));
        Assert.Empty(Errors("int | string v = 3\nparallel {\n    match v {\n        int a => print(a)\n        string s => print(s)\n    }\n    a = 2\n}\nprint(a)\n"));
        Assert.Empty(Errors("int Apply((int) => int f) => f(1)\n\nparallel {\n    print(Apply((int a) => a + 1))\n    a = 2\n}\nprint(a)\n"));
    }

    [Fact]
    public void Every_statement_of_a_parallel_block_starts_with_it_so_that_one_that_ends_leaves_the_others_reached()
    {
        // F3, N3 with Z1: the statement after a `throw` is reached, so what holds at its loop's `break` holds after the loop
        Clean(Email + "data Stop(int N)\n\nparallel {\n    throw Stop(1)\n    for i in [1] {\n        mut e = Email(i)\n        while true {\n            if e != null {\n                break\n            }\n            e = Email(1)\n        }\n        print(e.Bytes.Count)\n    }\n}\n");
    }

    [Fact]
    public void A_statement_of_a_parallel_block_assigns_no_variable_declared_before_it_or_by_another_statement()
    {
        // Z4 (assumed): an assignment, a change through a path and passing as `mut` of a variable from before the block or of another
        // statement are `capture-assign` at the change, in the block's own text; a variable of the statement's own changes as any does
        Assert.Equal([(ErrorIds.CaptureAssign, 3)], Errors("mut n = 0\nparallel {\n    n = 1\n    m = 2\n}\nprint(n + m)\n"));
        Assert.Equal("a statement of a `parallel` block cannot assign `n`, which is declared before the block or by another of its statements, since the statements run at once: give the statement a variable of its own, or change `n` after the block (Z4, F11)", ErrorText("mut n = 0\nparallel {\n    n = 1\n    m = 2\n}\nprint(n + m)\n"));
        Assert.Equal([(ErrorIds.CaptureAssign, 4)], Errors("parallel {\n    mut a = 1\n    b = 2\n    a = 3\n}\nprint(a + b)\n"));
        Assert.Equal([(ErrorIds.CaptureAssign, 5)], Errors("data P(int X)\n\nmut p = P(1)\nparallel {\n    p.X = 2\n    q = 1\n}\nprint(p.X + q)\n"));
        Assert.Equal([(ErrorIds.CaptureAssign, 7)], Errors("void Bump(mut int x) {\n    x = x + 1\n}\n\nmut n = 0\nparallel {\n    Bump(mut n)\n    m = 1\n}\nprint(n + m)\n"));
        Assert.Empty(Errors("parallel {\n    for i in [1, 2] {\n        mut x = i\n        x = x + 1\n        print(x)\n    }\n    y = 3\n}\nprint(y)\n"));
    }

    [Fact]
    public void A_statement_of_a_parallel_block_takes_values_and_a_mutable_instance_only_after_copy()
    {
        // Z5: a value and an immutable instance with no word, a mutable instance after `copy`, and one read bare is `capture-needs-word` at
        // the name; an instance the statement makes is its own; a read inside a `parallel` block of a statement reports once
        const string box = "class Box(mut int N)\nclass Point(int X)\n\nint Get(Box x) => x.N\n\n";
        Assert.Empty(Errors(box + "b = Box(1)\np = Point(2)\nn = 3\nparallel {\n    v = Get(copy b) + p.X + n\n    w = 1\n}\nprint(v + w)\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 9)], Errors(box + "b = Box(1)\nparallel {\n    v = Get(copy b)\n    w = b.N\n}\nprint(v + w)\n"));
        Assert.Empty(Errors(box + "parallel {\n    for i in [1] {\n        b = Box(i)\n        print(b.N)\n    }\n    w = 2\n}\nprint(w)\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 9)], Errors(box + "b = Box(1)\nparallel {\n    parallel {\n        v = b.N\n        w = 1\n    }\n    z = 2\n}\nprint(v + w + z)\n"));
    }

    [Fact]
    public void A_statement_of_a_parallel_block_takes_a_variable_with_move_and_ends_it_at_the_block()
    {
        // Z5 (section 6, the owner, 2026-12-03, issue 717, comment 7372016977, "No copy, as Rust"): `move` hands the one statement the
        // variable, into a parameter written `move` or not, and ends it at the block, so that a read after the block is `used-after-move`,
        // and so is a read in another statement, written before the moving one or after it, a second `move` among them (assumed: Q2 of
        // comment 7373993787); a `move` of a parameter of the function around the block that is not written `move` is `move-reachable` (U12)
        const string box = "class Box(mut int N)\n\nint Take(move Box x) => x.N\n\nint Get(Box x) => x.N\n\n";
        const string block = box + "b = Box(1)\nparallel {\n@}\nprint(v + w)\n";
        Assert.Empty(Errors(block.Replace("@", "    v = Take(move b)\n    w = 1\n", StringComparison.Ordinal)));
        Assert.Empty(Errors(block.Replace("@", "    v = Get(move b)\n    w = 1\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UsedAfterMove, 13)], Errors(block.Replace("@", "    v = Take(move b)\n    w = 1\n", StringComparison.Ordinal) + "print(b.N)\n"));
        Assert.Equal([(ErrorIds.UsedAfterMove, 9)], Errors(block.Replace("@", "    w = Get(copy b)\n    v = Take(move b)\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UsedAfterMove, 10)], Errors(block.Replace("@", "    v = Take(move b)\n    w = Get(copy b)\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UsedAfterMove, 10)], Errors(block.Replace("@", "    v = Take(move b)\n    w = Take(move b)\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.MoveReachable, 9)], Errors(box + "int F(Box p) {\n    parallel {\n        v = Take(move p)\n        w = 1\n    }\n\n    return v + w\n}\n\nprint(F(Box(1)))\n"));

        // a read with neither word in a statement written before the moving one is `capture-needs-word` and `used-after-move` at that
        // read, in that order, and of three statements that write `move` of one variable the first written takes it, each other `move`
        // being `used-after-move` at its line (assumed: the build's order, Q10 of the product pass of issue 39, comment 7394845821)
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 9), (ErrorIds.UsedAfterMove, 9)], Errors(block.Replace("@", "    w = b.N\n    v = Take(move b)\n", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.UsedAfterMove, 10), (ErrorIds.UsedAfterMove, 11)], Errors(box + "b = Box(1)\nparallel {\n    v = Take(move b)\n    w = Take(move b)\n    y = Take(move b)\n}\nprint(v + w + y)\n"));
        Assert.Contains("`b` is used after `move b` at line 9", ErrorText(block.Replace("@", "    v = Take(move b)\n    w = Take(move b)\n", StringComparison.Ordinal)), StringComparison.Ordinal);

        // a bare read's `capture-needs-word` names both words
        var bare = ErrorText(block.Replace("@", "    v = b.N\n    w = 1\n", StringComparison.Ordinal));
        Assert.Contains("`copy`", bare, StringComparison.Ordinal);
        Assert.Contains("`move`", bare, StringComparison.Ordinal);
    }

    [Fact]
    public void What_this_build_does_not_read_in_a_parallel_block_is_not_supported()
    {
        // Z1 (the owner, #525, comment 7253279135, Q14, "not supported (Recommended)"): a `return` or a `break` that leaves a statement, where one of a loop
        // inside the statement stays the loop's; Z5: `move` of the variable of a loop around the block, and a method of the actor around it
        NotSupportedAt(4, "Z1", "int F(int n) {\n    parallel {\n        if n > 1 {\n            return n\n        }\n        m = 1\n    }\n\n    return m\n}\n\nprint(F(1))\n");
        NotSupportedAt(4, "Z1", "for i in [1, 2] {\n    parallel {\n        if i > 1 {\n            break\n        }\n        m = i\n    }\n    print(m)\n}\n");
        Assert.Empty(Errors("parallel {\n    for i in [1, 2] {\n        if i > 1 {\n            break\n        }\n        print(i)\n    }\n    m = 1\n}\nprint(m)\n"));
        NotSupportedAt(7, "Z5, U12", "class Box(mut int N)\n\nint Take(move Box x) => x.N\n\nfor b in [Box(1)] {\n    parallel {\n        v = Take(move b)\n        w = 1\n    }\n    print(v + w)\n}\n");
        const string actor = "actor A {\n    pub int Get() => 1\n\n    pub int Go() {\n        parallel {\n            x = @\n            y = 1\n        }\n\n        return x + y\n    }\n}\n\na = spawn A()\nprint(a.Go())\n";
        NotSupportedSeeingStdAt(6, "Z5", actor.Replace("@", "Get()", StringComparison.Ordinal));
        NotSupportedSeeingStdAt(6, "Z5", actor.Replace("@", "this.Get()", StringComparison.Ordinal));
        NotSupportedSeeingStdAt(7, "Z5", "actor B {\n    int n = 1\n\n    pub int Go() {\n        parallel {\n            m = 2\n            x = n\n        }\n\n        return x + m\n    }\n}\n\nb = spawn B()\nprint(b.Go())\n");
        Assert.Empty(ErrorsSeeingStd(actor.Replace("@", "2", StringComparison.Ordinal)));

        // a pointer a statement takes from before the block, which this build does not take across (Z5, U12)
        var pointer = Assert.Single(NotSupported(PointerAttempt + "mut long word = 5\nptr = &word\nparallel {\n    x = Look(ptr)\n    y = 1\n}\nprint(x + y)\n", "raw"));
        Assert.StartsWith("14: a statement of a `parallel` block that takes `ptr`", pointer);
        Assert.EndsWith("(Z5, U12)", pointer);
    }

    [Fact]
    public void A_parallel_view_has_the_members_of_section_4_and_no_other()
    {
        // Z9: the members of section 4's meaning, each of the type its body gives or a list's member of the name has; another member is
        // `unknown-name`, `Sum` of what is no number `type-mismatch`, and a body of another form `argument-mismatch` or `type-mismatch`
        Assert.Equal("List<bool>", TypeOf("ys = [1, 2].Parallel().Select(x => x > 1).ToList()\nprint(ys.Count)\n", "ys"));
        Assert.Equal("int", TypeOf("n = [1, 2, 3].Parallel().Aggregate(0, (a, b) => a + b)\nprint(n)\n", "n"));
        // Z9: `Aggregate` in a list's two forms (X12), from the first item a `T?`, from the seed the seed's type, and with no function
        // `argument-mismatch`
        Assert.Equal("int?", TypeOf("n = [1, 2].Parallel().Aggregate((a, b) => a + b)\nprint(n ?? 0)\n", "n"));
        Assert.Equal("string", TypeOf("s = [1, 2].Parallel().Aggregate(\"\", (acc, x) => \"{acc}{x}\")\nprint(s)\n", "s"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 2)], Errors("xs = [1]\nprint(xs.Parallel().Aggregate())\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("xs = [1]\nprint(xs.Parallel().Aggregate(\"\", (acc, x) => x))\n"));
        Assert.EndsWith("(Z9, D11)", ErrorText("xs = [1]\nprint(xs.Parallel().Aggregate(start: 0, func: (a, b) => a + b))\n"));
        Assert.EndsWith("(F11)", ErrorText("xs = [1]\nprint(xs.Parallel().Aggregate(\"\", (int a, int b) => a + b))\n"));
        Assert.Equal("bool", TypeOf("b = [1, 2].Parallel().OrderBy(x => -x).All(x => x > 0)\nprint(b)\n", "b"));
        Assert.Empty(Errors("xs = [1, 2]\nxs.Parallel().ForEach(x => print(x))\n"));
        Assert.Equal([(ErrorIds.UnknownName, 1)], Errors("print([1].Parallel().Count())\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 1)], Errors("print([\"a\"].Parallel().Sum())\n"));
        Assert.Equal([(ErrorIds.ArgumentMismatch, 1)], Errors("print([1].Parallel().Select((a, b) => a).ToList())\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 5)], Errors("void Show(int x) {\n    print(x)\n}\n\nprint([1].Parallel().Select(x => Show(x)).ToList())\n"));
        // Q16: `Min` and `Max` of the items or of each item's result give a `T?`, of a type a sort orders, and of another `type-mismatch`
        Assert.Equal("int?", TypeOf("m = [3, 1].Parallel().Min()\nprint(m ?? 0)\n", "m"));
        Assert.Equal("string?", TypeOf("m = [3, 1].Parallel().Max(x => \"{x}\")\nprint(m ?? \"\")\n", "m"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("class Box(int N)\n\nprint([Box(1)].Parallel().Min() == null)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("class Box(int N)\n\nprint([1].Parallel().Max(x => Box(x)) == null)\n"));

        // Z9: `Min`, `Max` and `Aggregate` with no seed of a nullable item type are `type-mismatch` at the call, as a list's are (X12;
        // assumed: X12's reading for a view, from the reason of the owner's answer of issue 39, comment 7316469315, "Refuse, as
        // Min/Max"); the form with a seed folds such items
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("List<int?> ys = [null, 1]\n\nprint(ys.Parallel().Min() == null)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("List<int?> ys = [null, 1]\n\nprint(ys.Parallel().Max() == null)\n"));
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors("List<int?> ys = [null, 1]\n\nprint(ys.Parallel().Aggregate((a, b) => a) == null)\n"));
        Assert.Empty(Errors("List<int?> ys = [null, 1]\n\nprint(ys.Parallel().Aggregate(0, (acc, y) => acc + (y ?? 0)))\n"));
    }

    [Fact]
    public void A_body_of_a_parallel_view_takes_values_and_a_mutable_instance_only_after_copy()
    {
        // Z12: a body takes a value and an immutable instance with no word, a mutable instance, captured or as its item, after `copy`,
        // and one read bare is `capture-needs-word` at the name; an instance the body makes is its own; an assignment of a variable it
        // captured is a lambda's `capture-assign` (F11)
        const string box = "class Box(mut int N)\nclass Point(int X)\n\nint Get(Box x) => x.N\n\n";
        Assert.Equal([(ErrorIds.CaptureAssign, 3)], Errors("mut n = 0\nprint([1, 2].Parallel().Sum(x => {\n    n = x\n    return x\n}))\nprint(n)\n"));
        Assert.Empty(Errors(box + "n = 3\np = Point(2)\nb = Box(1)\nprint([1, 2].Parallel().Sum(x => x + n + p.X + Get(copy b)))\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 7)], Errors(box + "b = Box(1)\nprint([1, 2].Parallel().Sum(x => x + b.N))\n"));
        Assert.Equal("a body of a parallel view takes `b`, which reaches an instance of `Box`, whose field `N` is `mut`, only with `copy` before it, for a deep copy (Z12, U12)", ErrorText(box + "b = Box(1)\nprint([1, 2].Parallel().Sum(x => x + b.N))\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 7)], Errors(box + "bs = [Box(1)]\nprint(bs.Parallel().Any(b => b.N > 0))\n"));
        // the function of `Aggregate` is a body in either form (Z9)
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 7)], Errors(box + "b = Box(1)\nprint([1, 2].Parallel().Aggregate(0, (a, x) => a + b.N))\n"));
        Assert.Equal([(ErrorIds.CaptureNeedsWord, 7)], Errors(box + "b = Box(1)\nprint([1, 2].Parallel().Aggregate((a, x) => a + b.N) ?? 0)\n"));
        Assert.Empty(Errors(box + "b = Box(1)\nprint([1, 2].Parallel().Aggregate(0, (a, x) => a + Get(copy b)))\n"));
        Assert.Empty(Errors(box + "bs = [Box(1)]\nprint(bs.Parallel().Where(b => Get(copy b) > 0).Select(b => Get(copy b)).Sum())\n"));
        Assert.Empty(Errors(box + "print([1, 2].Parallel().Sum(x => Box(x).N))\n"));
    }

    [Fact]
    public void A_change_of_the_list_a_parallel_view_reads_in_an_argument_of_its_read_is_changed_while_held()
    {
        // M7, Z9: a view reads the list it was opened on at the read that ends it, so a seed of `Aggregate` that changes that list, through a
        // `Where` or `Select` between, is `changed-while-held` at the read, as the list's own `Aggregate` is; a seed that changes another
        // list is clean. Without the refusal the fold read the list's freed block (21 for [1, 2, 3] from a seed of 0)
        const string reset = "int Reset(mut List<int> ys, mut List<int> k) {\n    ys = [100, 200]\n    k = [7, 7, 7]\n    return 0\n}\n\n"
            + "mut keep = List<int>()\nmut xs = [1, 2, 3]\n";
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(reset + "print(xs.Aggregate(Reset(mut xs, mut keep), (a, b) => a + b))\n"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(reset + "print(xs.Parallel().Aggregate(Reset(mut xs, mut keep), (a, b) => a + b))\n"));
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 9)], Errors(reset + "print(xs.Parallel().Where(x => x > 1).Select(x => x * 2).Aggregate(Reset(mut xs, mut keep), (a, b) => a + b))\n"));
        Assert.Empty(Errors(reset + "mut other = [4]\nprint(xs.Parallel().Aggregate(Reset(mut other, mut keep), (a, b) => a + b))\nprint(other.Count)\n"));

        // Z10: a body runs where the view is read, after the seed, and reads what it captured in place, so a seed that changes a list a
        // body reads is `changed-while-held` too; a list the bodies read and the seed leaves is clean. The text is held as well, since
        // the id and the line are those of a hold of the list the view was opened on, and only the text names the body's capture
        Assert.Equal([(ErrorIds.ChangedWhileHeld, 10)], Errors(reset + "mut zs = [5]\nprint(xs.Parallel().Where(x => x > zs.Count).Aggregate(Reset(mut zs, mut keep), (a, b) => a + b))\n"));
        Assert.Contains("a lambda that reads `zs`", ErrorText(reset + "mut zs = [5]\nprint(xs.Parallel().Where(x => x > zs.Count).Aggregate(Reset(mut zs, mut keep), (a, b) => a + b))\n"), StringComparison.Ordinal);
        Assert.Empty(Errors(reset + "zs = [5]\nmut other = [4]\nprint(xs.Parallel().Where(x => x > zs.Count).Aggregate(Reset(mut other, mut keep), (a, b) => a + b))\nprint(other.Count)\n"));
    }

    [Fact]
    public void What_this_build_does_not_read_of_a_parallel_view_is_not_supported()
    {
        // Z10: a view stands only before a member and as the collection of a `for` loop, this build's own reading, marked assumed in Z10,
        // while its bodies run one after another on the caller's thread (Q15 (a), which the owner chose in issue 525, comment 7253279135);
        // Z9: `Sum` of a narrow integer and of a `decimal`; Z12: a body
        // that is a variable, a body that names a method or a field of the actor around it, and a pointer it takes, where `move` of the item is any lambda's
        // `move-reachable` (U12); Z13: a body of `Select`, `OrderBy`, `Sum`, `Min` or `Max` whose result is a union, a nullable type among
        // them, so that `Max` of a selector that gives an `int?` is Z13's
        NotSupportedAt(1, "Z10", "v = [1, 2].Parallel()\nprint(1)\n");
        NotSupportedAt(1, "Z10", "print([1, 2].Parallel())\n");
        NotSupportedAt(3, "Z10", "int Count(List<int> xs) => xs.Count\n\nprint(Count([1].Parallel()))\n");
        // a view made or read through `?.`, which the hold of the list it reads (M7) therefore never meets
        NotSupportedAt(2, "Z10", "List<int>? xs = [1, 2]\nprint(xs?.Parallel().Sum())\n");
        NotSupportedAt(2, "Z10", "xs = [1, 2]\nprint(xs.Parallel()?.Sum())\n");
        Assert.Empty(Errors("for x in [1, 2].Parallel() {\n    print(x)\n}\nprint(([1, 2].Parallel()).Sum())\n"));
        NotSupportedAt(2, "Z9", "byte a = 1\nprint([a].Parallel().Sum())\n");
        NotSupportedAt(2, "Z9", "decimal d = 1.5\nprint([d].Parallel().Sum())\n");
        Assert.Empty(Errors("long a = 1\nprint([a].Parallel().Sum())\nprint([1.5].Parallel().Sum(x => x * 2.0))\n"));
        NotSupportedAt(2, "Z12", "f = (int x) => x * 2\nprint([1, 2].Parallel().Sum(f))\n");
        NotSupportedAt(3, "Z12", "xs = [1]\nfold = (string a, int b) => \"{a}{b}\"\nprint(xs.Parallel().Aggregate(\"\", fold))\n");
        NotSupportedSeeingStdAt(4, "Z12", "actor A {\n    pub int Get() => 1\n\n    pub int Go() => [1, 2].Parallel().Sum(x => x + Get())\n}\n\na = spawn A()\nprint(a.Go())\n");
        NotSupportedSeeingStdAt(4, "Z12", "actor B {\n    int n = 1\n\n    pub int Go() => [1, 2].Parallel().Sum(x => x + n)\n}\n\nb = spawn B()\nprint(b.Go())\n");
        var pointer = Assert.Single(NotSupported(PointerAttempt + "mut long word = 5\nptr = &word\nprint([1].Parallel().Sum(x => Look(ptr)))\n", "raw"));
        Assert.StartsWith("13: a body of a parallel view that takes `ptr`", pointer);
        Assert.EndsWith("(Z12, U12)", pointer);
        Assert.Empty(Errors("int Twice(int x) => x * 2\n\nprint([1, 2].Parallel().Sum(x => Twice(x)))\n"));
        Assert.Equal([(ErrorIds.MoveReachable, 6)], Errors("class Box(mut int N)\n\nint Take(move Box x) => x.N\n\nbs = [Box(1)]\nprint(bs.Parallel().Sum(b => Take(move b)))\n"));
        Assert.Empty(Errors("class Box(mut int N)\n\nint Take(Box x) => x.N\n\nbs = [Box(1)]\nprint(bs.Parallel().Sum(b => Take(copy b)))\n"));
        const string union = "data NotFound\n\nint | NotFound r = NotFound\n";
        NotSupportedAt(4, "Z13", union + "print([1].Parallel().Select(x => r).ToList().Count)\n");
        NotSupportedAt(4, "Z13", union + "print([1].Parallel().OrderBy(x => r).ToList().Count)\n");
        NotSupportedAt(4, "Z13", union + "print([1].Parallel().Sum(x => r))\n");
        NotSupportedAt(4, "Z13", union + "print([1].Parallel().Min(x => r) == null)\n");
        NotSupportedAt(3, "Z13", "int? Maybe(int x) => x\n\nprint([1, 2].Parallel().Max(x => Maybe(x)) == null)\n");
    }
}
