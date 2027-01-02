using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Contracts (chapter 23, record section 13): <c>requires</c> and <c>ensures</c> read as conditions (I1), each checked when the program
/// runs, a <c>requires</c> after the arguments and before the body and an <c>ensures</c> at each return, in the order written, and the
/// run-time error <c>contract-failed</c> at the clause's line, whose words name the clause's kind, its function and its condition (I2);
/// what a condition may call (I3) and where a contract may stand (I4), with the forms this build says <c>not supported</c> to.
/// </summary>
public sealed class ContractTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private Compilation Compile(string program, string[]? grants = null) =>
        Builder.Compile(SourceText.FromString("program.kz", program), grants ?? [], toolchain.Runtime, testBuild: true);

    /// <summary>The one diagnostic of a program, its id or <c>not supported</c>, and its line (E1).</summary>
    private (string Id, int Line) Refused(string program, string[]? grants = null)
    {
        var refused = Assert.Single(Compile(program, grants).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
        return (refused.IsNotSupported ? "not supported" : refused.Id, refused.Line);
    }

    /// <summary>A program's run with its trace on: its exit code, what it printed, its error lines without the trace, and the trace.</summary>
    private (int Code, IReadOnlyList<string> Output, string Error, IReadOnlyList<string> Trace) Run(string program, string name)
    {
        var compilation = Compile(program);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, name), null);
        var (error, trace) = TraceTests.Split(run.Error.ReplaceLineEndings("\n"));
        return (run.Code, run.Output, error, trace);
    }

    [Fact]
    public void A_failed_requires_names_its_kind_its_function_and_its_condition_and_the_trace_names_the_call()
    {
        // I2: the error line at the clause's line, then its kind, its function and its condition, with the two sides of a comparison as
        // `check` shows them (Y6), and the trace from the function to its caller (assumed)
        var run = Run("int First(List<int> xs) requires xs.Count > 0 => xs[0]\n\nprint(First([7]))\nmut none = List<int>()\nprint(First(none))\nprint(\"after\")\n", "contract-requires");
        Assert.Equal(1, run.Code);
        Assert.Equal(["7"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nrequires of First: xs.Count > 0 (0 > 0)\n", run.Error);
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(["  at First in program.kz:1", "  at main in program.kz:5"], run.Trace);
        }
    }

    [Fact]
    public void A_failed_ensures_shows_the_result_it_read()
    {
        // I2: `result` holds the value returned, here of a `=>` body, and a condition that is no comparison shows its text alone (Y6)
        var half = Run("int Half(int n) ensures result * 2 == n => n / 2\n\nprint(Half(4))\nprint(Half(3))\n", "contract-ensures");
        Assert.Equal(1, half.Code);
        Assert.Equal(["2"], half.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nensures of Half: result * 2 == n (2 == 3)\n", half.Error);
        var odd = Run("bool Odd(int n) => n % 2 == 1\n\nint Next(int n) ensures Odd(result) {\n    return n + 1\n}\n\nprint(Next(2))\nprint(Next(3))\n", "contract-ensures-call");
        Assert.Equal(1, odd.Code);
        Assert.Equal(["3"], odd.Output);
        Assert.Equal("error: contract-failed at program.kz:3:\nensures of Next: Odd(result)\n", odd.Error);
    }

    [Theory]
    [InlineData("print(Pick(0, 0))", "requires of Pick: a > 0 (0 > 0)")]
    [InlineData("print(Pick(1, 0))", "requires of Pick: b > 0 (0 > 0)")]
    [InlineData("print(Pick(1, 1))", "ensures of Pick: result > 2 (2 > 2)")]
    public void The_clauses_are_checked_in_the_order_written_and_the_first_that_fails_raises(string call, string words)
    {
        // I2: every `requires` on entry in the order written, every `ensures` at the return, the first false one raising (assumed);
        // the `ensures` written before the second `requires` runs after it
        var run = Run($"int Pick(int a, int b) requires a > 0 ensures result > 2 requires b > 0 => a + b\n\n{call}\n", $"contract-order-{call[11]}{call[14]}");
        Assert.Equal(1, run.Code);
        Assert.Equal($"error: contract-failed at program.kz:1:\n{words}\n", run.Error);
    }

    [Fact]
    public void A_requires_runs_after_the_arguments_and_before_the_body()
    {
        // I2: the order at a call (assumed): the argument's print, then the check, and no print of the body
        var run = Run("int Arg(int n) {\n    print(\"argument\")\n    return n\n}\n\nint Show(int n) requires n > 0 {\n    print(\"body\")\n    return n\n}\n\nprint(Show(Arg(0)))\n", "contract-entry");
        Assert.Equal(1, run.Code);
        Assert.Equal(["argument"], run.Output);
        Assert.StartsWith("error: contract-failed at program.kz:6:\n", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void An_ensures_holds_at_each_return_a_return_in_a_loop_and_the_end_of_a_void_body_among_them()
    {
        // I2: each `return`, a `return` in a loop among them, and the end of a body that gives nothing, check every `ensures`; a query in a
        // condition reads `result` and the parameters, and a lambda in one, passed to a function of the program, as it captures any variable
        const string Find = "int Find(List<int> xs, int x) ensures result == -1 || (from y in xs any y == x && y == xs[result]) {\n    mut i = 0\n    for y in xs {\n        if y == x {\n            return i + 1\n        }\n\n        i = i + 1\n    }\n\n    return -1\n}\n\nprint(Find([4, 5], 9))\nprint(Find([4, 5], 4))\n";
        var find = Run(Find, "contract-return-loop");
        Assert.Equal(1, find.Code);
        Assert.Equal(["-1"], find.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nensures of Find: result == -1 || (from y in xs any y == x && y == xs[result])\n", find.Error);
        var clear = Run("void Clear(mut List<int> xs) ensures xs.Count == 0 {\n    if xs.Count == 0 {\n        return\n    }\n\n    xs.RemoveAt(0)\n}\n\nmut items = List<int>()\nClear(mut items)\nprint(items.Count)\nitems = [1, 2]\nClear(mut items)\n", "contract-void-end");
        Assert.Equal(1, clear.Code);
        Assert.Equal(["0"], clear.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nensures of Clear: xs.Count == 0 (1 == 0)\n", clear.Error);
        var least = Run("bool Each(List<int> xs, (int) => bool holds) => !(from x in xs any !holds(x))\n\nint Least(List<int> xs) ensures Each(xs, x => x >= result) => xs[0]\n\nprint(Least([1, 2]))\nprint(Least([3, 2]))\n", "contract-lambda");
        Assert.Equal(1, least.Code);
        Assert.Equal(["1"], least.Output);
        Assert.Equal("error: contract-failed at program.kz:3:\nensures of Least: Each(xs, x => x >= result)\n", least.Error);
    }

    [Fact]
    public void A_requires_of_a_generic_function_is_checked_in_each_copy()
    {
        // I2 with T33: each copy carries its function's clauses
        var run = Run("T First<T>(List<T> xs) requires xs.Count > 0 => xs[0]\n\nprint(First([\"a\"]))\nprint(First([1]))\nmut none = List<double>()\nprint(First(none))\n", "contract-generic");
        Assert.Equal(1, run.Code);
        Assert.Equal(["a", "1"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nrequires of First: xs.Count > 0 (0 > 0)\n", run.Error);
    }

    [Theory]
    [InlineData("int Half(int n) requires n => n / 2\n\nprint(Half(2))\n", "type-mismatch", 1)]
    [InlineData("int Half(bool? ok) requires ok => 1\n\nprint(Half(true))\n", "nullable-unchecked", 1)]
    [InlineData("int Half(int n) requires result > 0 => n / 2\n\nprint(Half(2))\n", "unknown-name", 1)]
    [InlineData("void Show(int n) ensures result > 0 {\n    print(n)\n}\n\nShow(1)\n", "unknown-name", 1)]
    [InlineData("int Twice(int result) ensures result > 0 => result * 2\n\nprint(Twice(2))\n", "redeclared", 1)]
    [InlineData("int result() => 1\n\nint Twice(int n) ensures result > 0 => n * 2\n\nprint(Twice(2))\n", "redeclared", 3)]
    [InlineData("class result(int Z)\n\nint Twice(int n) ensures result > 0 => n * 2\n\nprint(Twice(2))\n", "redeclared", 3)]
    [InlineData("class C {\n    pub int result = 1\n\n    pub int F() ensures result > 0 => 2\n}\n\nprint(C().F())\n", "redeclared", 4)]
    [InlineData("class C {\n    pub int result => 1\n\n    pub int F() ensures result > 0 => 2\n}\n\nprint(C().F())\n", "redeclared", 4)]
    [InlineData("class C {\n    pub static int result = 1\n\n    pub int F() ensures result > 0 => 2\n}\n\nprint(C().F())\n", "redeclared", 4)]
    [InlineData("class B(int Z) {\n    int result() => 1\n}\n\nclass C(int W) : B {\n    pub int F() ensures result > 0 => 2\n}\n\nprint(C(1, 2).F())\n", "redeclared", 6)]
    [InlineData("data Refused\n\nvoid | Refused Reset(int n) ensures result > 0 {\n    if n < 0 {\n        return Refused\n    }\n}\n\nprint(1)\n", "unknown-name", 3)]
    [InlineData("class P {\n    pub int X = 1\n\n    pub P() ensures result > 0 {\n    }\n}\n\nprint(P().X)\n", "unknown-name", 4)]
    public void A_condition_is_read_as_a_check_s_and_result_is_the_result_of_an_ensures_alone(string program, string id, int line)
    {
        // I1: a condition is a `bool`, read as a `check`'s (Y6); `result` stands in an `ensures` of a function that gives a value alone,
        // not of one whose success is `void` nor of a constructor (I4), and where the name means something else there, a field, a
        // property and a `static` field of its type and a private method of a base among them (a field in the body of a class with
        // classes derived from it is `not supported`), the `ensures` that names it is `redeclared` (assumed:
        // the names that count, a reading of the build)
        Assert.Equal((id, line), Refused(program));
    }

    [Theory]
    [InlineData("int Twice(int result) ensures true => result * 2\n\nprint(Twice(2))\n")]
    [InlineData("result = 3\n\nint F(int n) ensures result > n => n + 1\n\nprint(F(1))\nprint(result)\n")]
    [InlineData("int F(int n) ensures result == n + 1 {\n    result = n + 1\n    return result\n}\n\nprint(F(1))\n")]
    public void A_name_result_the_ensures_does_not_name_or_does_not_see_is_no_error(string program)
    {
        // I1: refused is the `ensures` that names `result`, not the parameter; a variable of the top-level code, which a function
        // does not see (S13), and a variable of the body, which the clause does not see, leave `result` the result (assumed: the build's)
        Assert.Empty(Compile(program).Diagnostics.Items);
    }

    [Theory]
    [InlineData("int F(int result) requires result > 0 => result\n\nprint(F(1))\nprint(F(0))\n", "requires of F: result > 0 (0 > 0)", "contract-result-requires")]
    [InlineData("void Show(int result) ensures result > 0 {\n    print(result)\n}\n\nShow(1)\nShow(0)\n", "ensures of Show: result > 0 (0 > 0)", "contract-result-void")]
    public void Where_result_is_no_result_it_is_a_name_as_any_other(string program, string words, string name)
    {
        // I1: in a `requires`, and in an `ensures` of a function that gives nothing, `result` reads what the name is there, a parameter
        // among them, and is `unknown-name` where it is nothing (assumed: a reading of the build)
        var run = Run(program, name);
        Assert.Equal(1, run.Code);
        Assert.Equal($"error: contract-failed at program.kz:1:\n{words}\n", run.Error);
    }

    [Fact]
    public void A_condition_ends_before_a_word_of_a_clause_that_follows_a_whole_expression()
    {
        // I1: the condition is the longest expression its tokens make, a word `requires` or `ensures` after it opening another clause, and
        // such a word where an operand stands is a name (assumed: a reading of the build)
        var run = Run("int F(bool ensures) requires ensures ensures result > 0 => 1\n\nprint(F(true))\nprint(F(false))\n", "contract-words");
        Assert.Equal(1, run.Code);
        Assert.Equal(["1"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nrequires of F: ensures\n", run.Error);
    }

    [Fact]
    public void An_ensures_reads_a_mut_parameter_and_a_field_at_the_return()
    {
        // I1, I4: the value at the return, not at the call (assumed: a reading of the build): of a field the method changes, and of a
        // `mut` parameter the function changes, whose first call holds only at the return and whose second fails with the value there
        var run = Run("class Counter {\n    pub mut int n = 0\n\n    pub void Add(int k) ensures n == k {\n        n = n + k\n    }\n}\n\nc = Counter()\nc.Add(2)\nprint(c.n)\nc.Add(3)\n", "contract-field-return");
        Assert.Equal(1, run.Code);
        Assert.Equal(["2"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:4:\nensures of Counter.Add: n == k (5 == 3)\n", run.Error);
        var bump = Run("void Bump(mut int n) ensures n == 1 {\n    n = n + 1\n}\n\nmut x = 0\nBump(mut x)\nprint(x)\nBump(mut x)\n", "contract-mut-return");
        Assert.Equal(1, bump.Code);
        Assert.Equal(["1"], bump.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nensures of Bump: n == 1 (2 == 1)\n", bump.Error);
    }

    [Fact]
    public void Each_side_of_a_comparison_in_a_condition_is_read_once_and_its_value_is_the_one_the_error_shows()
    {
        // I2 with Y6: a side whose call has effects runs once at each check, its value kept for the error's words
        var run = Run("int Tick(mut int k) {\n    k = k + 1\n    return k\n}\n\nint F(int n, mut int calls) requires Tick(mut calls) > n => n\n\nmut count = 0\nprint(F(0, mut count))\nprint(count)\nprint(F(5, mut count))\n", "contract-once");
        Assert.Equal(1, run.Code);
        Assert.Equal(["0", "1"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:6:\nrequires of F: Tick(mut calls) > n (2 > 5)\n", run.Error);
    }

    [Fact]
    public void A_condition_whose_call_crashes_raises_that_error_and_a_case_its_call_gives_leaves_the_function()
    {
        // I3: a run-time error in a condition is that error, no `contract-failed`, at the clause's line, and at the line that raises it in
        // a function the condition calls; a case a call in it gives leaves the function as one a call of its body gives (O3),
        // `unlisted-case` where the function lists none (assumed: a reading of the build)
        var crash = Run("int F(List<int> xs) requires xs[3] > 0 => 1\n\nprint(F([1, 2]))\n", "contract-crash");
        Assert.Equal(1, crash.Code);
        Assert.Equal("error: index-out-of-range at program.kz:1\n", crash.Error);
        var callee = Run("int At(List<int> xs) => xs[3]\n\nint F(List<int> xs) requires At(xs) > 0 => 1\n\nprint(F([1, 2]))\n", "contract-crash-callee");
        Assert.Equal(1, callee.Code);
        Assert.Equal("error: index-out-of-range at program.kz:1\n", callee.Error);
        const string Find = "data NotFound\n\nint | NotFound Find(int id) {\n    if id == 1 {\n        return 10\n    }\n\n    return NotFound\n}\n\n";
        var outcome = Run(Find + "int | NotFound F(int id) requires Find(id) > 0 => id\n\nmatch F(1) {\n    int n => print(n)\n    NotFound => print(\"none\")\n}\n\nmatch F(2) {\n    int n => print(n)\n    NotFound => print(\"none\")\n}\n", "contract-outcome");
        Assert.Equal(0, outcome.Code);
        Assert.Equal(["1", "none"], outcome.Output);
        Assert.Equal(("unlisted-case", 11), Refused(Find + "int F(int id) requires Find(id) > 0 => id\n\nprint(F(1))\n"));
    }

    [Theory]
    [InlineData("class C {\n    pub int F(int n) requires n > 0 => n\n}\n\nprint(C().F(1))\n")]
    [InlineData("class P(int X) {\n    pub P() : this(0) requires true ensures X == 0 {\n    }\n}\n\nprint(1)\n")]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\nclass C : I {\n    pub int F(int k) ensures result == k => k\n}\n\nI i = C()\nprint(i.F(1))\n")]
    [InlineData("data D(int X) {\n    pub int F(int n) requires n > X => n\n}\n\nprint(D(0).F(1))\n")]
    [InlineData("actor A {\n    pub int F(int n) requires n > 0 => n\n}\n\na = spawn A()\nprint(a.F(1))\n")]
    [InlineData("data NotFound\n\nint | NotFound F(int n) ensures result > 0 => n\n\nprint(1)\n")]
    public void A_contract_stands_on_a_method_a_constructor_a_method_of_an_interface_and_a_function_with_outcomes(string program)
    {
        // I4: a function, a method of a class and of an actor, a constructor and a method of an interface, a method of a `data` type
        // (assumed: a reading), and an `ensures` of a function with outcomes, which reads its success
        Assert.Empty(Compile(program).Diagnostics.Items);
    }

    [Theory]
    [InlineData("class Cart(mut int Items)\n\nvoid Take(move Cart c) ensures c.Items > 0 {\n}\n\ncart = Cart(1)\nTake(move cart)\n", 3, "an `ensures` that reads `c`, a parameter written `move`")]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\nclass B {\n    pub int F(int n) => n\n}\n\nclass C : B, I {\n}\n\nI i = C()\nprint(i.F(1))\n", 2, "a contract on a method of `I` that `C` implements by a method it inherits")]
    [InlineData("class B {\n    pub int F(int n) requires n > 0 => n\n}\n\ninterface I {\n    int F(int n)\n}\n\nclass C : B, I {\n}\n\nI i = C()\nprint(i.F(1))\n", 2, "a `requires` of `B.F` in a method `C` inherits, which implements the method of `I`")]
    public void A_contract_this_build_does_not_check_is_not_supported_at_its_clause(string program, int line, string words)
    {
        // I4: an `ensures` that reads a parameter written `move`, which the body may have moved, and a contract on a method of an
        // interface that a class implements by a method it inherits, whose code knows nothing of the interface, and a `requires` of such a
        // method where the interface's writes no clause, which a caller through the interface would not see; the words name the form
        Assert.Equal(("not supported", line), Refused(program));
        Assert.Contains(words, Assert.Single(Compile(program).Diagnostics.Items, d => d.IsNotSupported).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_class_that_implements_a_method_by_one_a_base_declares_for_the_same_interface_checks_its_clauses()
    {
        // I4: the base's method takes the interface's clauses and checks them where it runs, so a class that names the interface again
        // and inherits that method is no form this build refuses
        var run = Run("interface I {\n    int F(int n) requires n > 0\n}\n\nclass B : I {\n    pub int F(int n) => n\n}\n\nclass C : B, I {\n}\n\nI i = C()\nprint(i.F(1))\nprint(i.F(0))\n", "contract-inherited");
        Assert.Equal(1, run.Code);
        Assert.Equal(["1"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:2:\nrequires of I.F: n > 0 (0 > 0)\n", run.Error);
    }

    private const string TwoInterfaces = "interface I {\n    int F(int n) requires n > 0\n}\n\ninterface J {\n    int F(int n) requires n < 10\n}\n\nclass C : I, J {\n    pub int F(int n) => n\n}\n\nI i = C()\nprint(i.F(5))\n";

    private const string InterfaceAndBase = "interface I {\n    int F(int n) requires n > 0\n}\n\nclass B {\n    pub virtual int F(int n) requires n < 10 => n\n}\n\nclass C : B, I {\n    pub override int F(int n) => n\n}\n\n";

    [Theory]
    [InlineData(TwoInterfaces, 10)]
    [InlineData(InterfaceAndBase + "I i = C()\nprint(i.F(5))\n", 10)]
    [InlineData(InterfaceAndBase + "class D : C {\n    pub override int F(int n) => n + 1\n}\n\nI i = D()\nprint(i.F(5))\n", 10)]
    public void A_method_that_stands_for_more_than_one_method_with_a_requires_is_refused_where_they_meet(string program, int line)
    {
        // I4: a caller that reaches it through one of them would have to meet the `requires` of the others, so that it would ask more of
        // that caller; `several-requires` at the method that joins them, and at no override of it (against Eiffel's
        // `require else`)
        Assert.Equal(("several-requires", line), Refused(program));
        Assert.Contains("stands for `I.F` and ", Compile(program).Diagnostics.Items.Single(d => d.IsError).Message, StringComparison.Ordinal);
    }

    private const string RequiresAndPlainBase = "interface I {\n    int F(int n) requires n > 0\n}\n\nclass B {\n    pub virtual int F(int n) => n\n}\n\nclass C : B, I {\n    pub override int F(int n) => n\n}\n\n";

    [Theory]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\ninterface J {\n    int F(int n)\n}\n\nclass C : I, J {\n    pub int F(int n) => n\n}\n\nJ j = C()\nprint(j.F(-1))\n", "`J.F`")]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\ninterface J {\n    int F(int n) ensures result > 0\n}\n\nclass C : I, J {\n    pub int F(int n) => n\n}\n\nI i = C()\nprint(i.F(5))\n", "`J.F`")]
    [InlineData(RequiresAndPlainBase + "B b = C()\nprint(b.F(-1))\n", "`B.F`")]
    [InlineData(RequiresAndPlainBase + "class D : C {\n    pub override int F(int n) => n + 1\n}\n\nB b = D()\nprint(b.F(-1))\n", "`B.F`")]
    public void A_method_that_stands_for_a_method_with_a_requires_and_one_with_none_is_refused_where_they_meet(string program, string plain)
    {
        // I4: a caller that reaches it through the one with none would meet a `requires` the method it called does not write;
        // `several-requires` at the method that joins them, line 10, and at no override of it (against the `requires`
        // taken, as built before)
        Assert.Equal(("several-requires", 10), Refused(program));
        var message = Compile(program).Diagnostics.Items.Single(d => d.IsError).Message;
        Assert.Contains("stands for `I.F`, with a `requires`, and for " + plain + ", with none", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\nclass B : I {\n    pub virtual int F(int n) => n\n}\n\nclass C : B, I {\n    pub override int F(int n) => n + 1\n}\n\nI i = C()\nprint(i.F(1))\n")]
    public void A_method_that_reaches_one_method_with_a_requires_by_several_paths_takes_it(string program)
    {
        // I4: one `requires` among the methods it stands for, of one interface's method that it implements and that its base implements
        // too, asks a caller nothing more
        Assert.Empty(Compile(program).Diagnostics.Items);
    }

    [Theory]
    [InlineData(0, 10, "ensures of C.F: result > 0 (0 > 0)")]
    [InlineData(1, 2, "ensures of I.F: result > 1 (1 > 1)")]
    [InlineData(2, 6, "ensures of B.F: result > 2 (2 > 2)")]
    public void A_method_checks_its_own_ensures_then_those_of_its_interfaces_then_those_of_its_base(int n, int line, string words)
    {
        // I4: its own clauses in the order written, then those it takes, method by method: the methods of the interfaces it implements, in
        // the order its type names them, then the method it overrides, then the methods those stand for; the first that fails raises, and
        // the error names the method that writes the clause (assumed: a reading of the build)
        var run = Run($"interface I {{\n    int F(int n) ensures result > 1\n}}\n\nclass B {{\n    pub virtual int F(int n) ensures result > 2 => n\n}}\n\nclass C : B, I {{\n    pub override int F(int n) ensures result > 0 => n\n}}\n\nI i = C()\nprint(i.F({n}))\n", $"contract-taken-order-{n}");
        Assert.Equal(1, run.Code);
        Assert.Equal($"error: contract-failed at program.kz:{line}:\n{words}\n", run.Error);
    }

    [Fact]
    public void A_failed_clause_of_a_method_of_a_data_type_names_the_type()
    {
        // I4: the error names the type of the method that writes the clause, a `data` type's own and the base's one its override takes
        // (assumed: a reading)
        var own = Run("data Range(int Low, int High) {\n    pub int Width() ensures result >= 0 => High - Low\n}\n\nprint(Range(1, 4).Width())\nprint(Range(4, 1).Width())\n", "contract-data");
        Assert.Equal(1, own.Code);
        Assert.Equal(["3"], own.Output);
        Assert.Equal("error: contract-failed at program.kz:2:\nensures of Range.Width: result >= 0 (-3 >= 0)\n", own.Error);
        var taken = Run("data B(int X) {\n    pub virtual int F(int n) ensures result > 0 => n\n}\n\ndata C(int Y) : B {\n    pub override int F(int n) => n - 5\n}\n\nprint(C(1, 2).F(9))\nprint(C(1, 2).F(1))\n", "contract-data-override");
        Assert.Equal(1, taken.Code);
        Assert.Equal(["4"], taken.Output);
        Assert.Equal("error: contract-failed at program.kz:2:\nensures of B.F: result > 0 (-4 > 0)\n", taken.Error);
    }

    [Theory]
    [InlineData("class P {\n    pub int X = 5\n\n    pub P(int n) requires X == 5 {\n    }\n}\n\nprint(P(1).X)\n", "field-unassigned", 4)]
    [InlineData("class P(int X) {\n    pub P() : this(5) requires X == 5 {\n    }\n}\n\nprint(P().X)\n", "field-unassigned", 2)]
    [InlineData("class Box(int V)\n\nclass P {\n    pub Box B = Box(1)\n\n    pub P(int n) requires B.V == 1 {\n    }\n}\n\nprint(P(1).B.V)\n", "field-unassigned", 6)]
    [InlineData("class B(int X)\n\nclass C(int Y) : B {\n    pub C() : this(1, 2) requires X == 1 {\n    }\n}\n\nprint(C().X)\n", "field-unassigned", 4)]
    [InlineData("class P {\n    pub int X = 5\n\n    pub P(int n) requires Big() {\n    }\n\n    pub bool Big() => X > 1\n}\n\nprint(P(1).X)\n", "not supported", 4)]
    [InlineData("class P {\n    pub int X = 5\n\n    pub P(int n) requires Ok(this) {\n    }\n}\n\nbool Ok(P p) => true\n\nprint(P(1).X)\n", "not supported", 4)]
    [InlineData("class P {\n    pub int X = 5\n\n    pub P(int n) requires Holds(i => i < X, n) {\n    }\n}\n\nbool Holds((int) => bool f, int x) => f(x)\n\nprint(P(1).X)\n", "not supported", 4)]
    public void A_requires_of_a_constructor_reads_no_field_since_it_is_checked_before_the_constructor_assigns_any(string program, string id, int line)
    {
        // I4 with K14: the clause is checked before the constructor runs anything, the defaults of its class's fields and its `:
        // this(...)` among them, so a field read there is `field-unassigned`; the instance, through `this`, a method or a lambda that
        // reads a field, is `not supported`, a limit of this build (the read of a class's field there ended the program with a fault
        // before this refusal)
        Assert.Equal((id, line), Refused(program));
    }

    [Theory]
    [InlineData("interface I {\n    int F(int n)\n}\n\nclass C : I {\n    pub int F(int n) requires n > 0 => n\n}\n\nI i = C()\nprint(i.F(1))\n", 6)]
    [InlineData("class B {\n    pub virtual int F(int n) => n\n}\n\nclass C : B {\n    pub override int F(int n) ensures result > 0 requires n > 0 => n\n}\n\nprint(C().F(1))\n", 6)]
    [InlineData("data B(int X) {\n    pub virtual int F(int n) => n\n}\n\ndata C(int Y) : B {\n    pub override int F(int n) requires n > 0 => n\n}\n\nprint(C(1, 2).F(1))\n", 6)]
    public void A_method_that_implements_or_overrides_another_writes_no_requires(string program, int line)
    {
        // I4: it takes the `requires` of the method it implements or overrides, and may add an `ensures` alone, `added-requires` at
        // its first `requires`
        Assert.Equal(("added-requires", line), Refused(program));
    }

    [Fact]
    public void A_method_that_writes_a_requires_and_stands_for_two_with_one_gets_both_errors()
    {
        // I4: `added-requires` at its first `requires` and `several-requires` at its line, `added-requires` first where the two share a
        // line (assumed: a reading of the build)
        const string Program = "interface I {\n    int F(int n) requires n > 0\n}\n\ninterface J {\n    int F(int n) requires n < 10\n}\n\nclass C : I, J {\n    pub int F(int n) requires n > 1 => n\n}\n\nI i = C()\nprint(i.F(5))\n";
        Assert.Equal([("added-requires", 10), ("several-requires", 10)], Compile(Program).Diagnostics.Sorted.Select(d => (d.Id, d.Line)));
    }

    [Theory]
    [InlineData("requires n > 0", "I i = A(3)\nprint(i.F(1))\nprint(i.F(0))\n", "requires of I.F: n > 0 (0 > 0)")]
    [InlineData("requires n > 0", "print(A(\"a\").F(1))\nprint(A(\"a\").F(0))\n", "requires of I.F: n > 0 (0 > 0)")]
    [InlineData("ensures result > 0", "I i = A(3)\nprint(i.F(1))\nprint(i.F(0))\n", "ensures of I.F: result > 0 (0 > 0)")]
    public void A_method_of_a_generic_class_checks_the_clauses_of_the_interface_it_implements(string clause, string body, string words)
    {
        // I4, T19: each instance's method takes the clauses that the method of the class as declared takes (issue K1316)
        var run = Run($"interface I {{\n    int F(int n) {clause}\n}}\n\nclass A<T>(T V) : I {{\n    pub int F(int k) ensures result < 9 => k\n}}\n\n{body}", "contracts");
        Assert.Equal(1, run.Code);
        Assert.Equal(["1"], run.Output);
        Assert.Equal($"error: contract-failed at program.kz:2:\n{words}\n", run.Error);
    }

    [Fact]
    public void A_static_method_of_a_data_type_checks_its_clauses()
    {
        // I4, D16, K7: its clauses read its parameters, its result and another `static` method, and no value
        var run = Run("data Money(int Cents) {\n    static int Least() => 1\n\n    pub static Money Of(int units) requires units >= Least() ensures result.Cents > units => Money(units * 100)\n}\n\nprint(Money.Of(2).Cents)\nprint(Money.Of(0))\n", "contract-static-data");
        Assert.Equal(1, run.Code);
        Assert.Equal(["200"], run.Output);
        Assert.Equal("error: contract-failed at program.kz:4:\nrequires of Money.Of: units >= Least() (0 >= 1)\n", run.Error);
    }

    [Fact]
    public void A_method_checks_the_clauses_of_the_methods_it_implements_and_overrides_through_its_own_parameters()
    {
        // I4: the interface's `requires` reads the implementation's argument by its place, its `ensures` the implementation's result, and
        // an override checks the base's `ensures` with `this` as the base reads it; the error names the method that writes the clause
        var face = Run("interface I {\n    int F(int n) requires n > 0\n}\n\nclass C : I {\n    pub int F(int k) => k\n}\n\nI i = C()\nprint(i.F(2))\nprint(C().F(0))\n", "contract-interface");
        Assert.Equal(1, face.Code);
        Assert.Equal(["2"], face.Output);
        Assert.Equal("error: contract-failed at program.kz:2:\nrequires of I.F: n > 0 (0 > 0)\n", face.Error);
        var over = Run("class B {\n    pub int Floor() => 1\n\n    pub virtual int F(int n) ensures result >= Floor() => n\n}\n\nclass C : B {\n    pub override int F(int n) => n - 1\n}\n\nB b = C()\nprint(b.F(3))\nprint(b.F(1))\n", "contract-override");
        Assert.Equal(1, over.Code);
        Assert.Equal(["2"], over.Output);
        Assert.Equal("error: contract-failed at program.kz:4:\nensures of B.F: result >= Floor() (0 >= 1)\n", over.Error);
    }

    [Fact]
    public void A_contract_on_a_naked_function_is_not_supported()
    {
        // I4 with R12: a `naked` function's body is its every instruction, so no check stands before it
        const string Program = "naked long Seven() requires true {\n    asm(\"mov eax, 7\", \"ret\")\n}\n\nprint(Seven())\n";
        Assert.Equal(("not supported", 1), Refused(Program, ["raw"]));
        Assert.Contains("a contract on a `naked` function", Assert.Single(Compile(Program, ["raw"]).Diagnostics.Items, d => d.IsNotSupported).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bool Bumped(mut int n) {\n    n = n + 1\n    return true\n}\n\nint F(mut int n) requires Bumped(mut n) => n\n\nmut x = 1\nprint(F(mut x))\n")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nint F(Calc c) requires c.Get() > 0 => 1\n\ncalc = spawn Calc()\nprint(F(calc))\n")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nint Read(Calc c) => c.Get()\n\nint F(Calc c) requires Read(c) > 0 => 1\n\ncalc = spawn Calc()\nprint(F(calc))\n")]
    [InlineData("bool Holds((int) => bool f, int x) requires f(x) => true\n\nprint(Holds(n => n > 0, 1))\n")]
    [InlineData("bool Holds((int) => bool f, int x) => f(x)\n\nint F(int n) requires Holds(i => i > 0, n) => n\n\nprint(F(1))\n")]
    public void A_condition_may_call_anything_a_message_to_an_actor_and_a_mut_argument_among_them(string program)
    {
        // I3: any call, effects and waits included, as Rust's `assert!`: a `mut` argument, a message to an actor, of its own or through a
        // function of the file, and a call of a lambda value
        Assert.Empty(Compile(program).Diagnostics.Items);
    }

    [Fact]
    public void A_move_argument_in_a_condition_is_not_supported()
    {
        // I3: it hands over a value the function's caller or body still holds
        const string Program = "bool Empty(move List<int> xs) => xs.Count == 0\n\nint F(move List<int> xs) requires !Empty(move xs) => 1\n\nmut items = [1]\nprint(F(move items))\n";
        Assert.Equal(("not supported", 3), Refused(Program));
        Assert.Contains("a `move` argument in a contract", Assert.Single(Compile(Program).Diagnostics.Items, d => d.IsNotSupported).Message, StringComparison.Ordinal);
    }
}
