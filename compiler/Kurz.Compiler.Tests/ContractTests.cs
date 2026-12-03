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
        // `check` shows them (Y6), and the trace from the function to its caller (the owner, 2026-12-03, issue 662, comment 7372016197,
        // Q2; assumed: Q3 of the product pass, comment 7365843709)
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
        // I2: every `requires` on entry in the order written, every `ensures` at the return, the first false one raising (assumed: Q8 of
        // the product pass); the `ensures` written before the second `requires` runs after it
        var run = Run($"int Pick(int a, int b) requires a > 0 ensures result > 2 requires b > 0 => a + b\n\n{call}\n", $"contract-order-{call[11]}{call[14]}");
        Assert.Equal(1, run.Code);
        Assert.Equal($"error: contract-failed at program.kz:1:\n{words}\n", run.Error);
    }

    [Fact]
    public void A_requires_runs_after_the_arguments_and_before_the_body()
    {
        // I2: the order at a call (assumed: Q11 of the product pass): the argument's print, then the check, and no print of the body
        var run = Run("int Arg(int n) {\n    print(\"argument\")\n    return n\n}\n\nint Show(int n) requires n > 0 {\n    print(\"body\")\n    return n\n}\n\nprint(Show(Arg(0)))\n", "contract-entry");
        Assert.Equal(1, run.Code);
        Assert.Equal(["argument"], run.Output);
        Assert.StartsWith("error: contract-failed at program.kz:6:\n", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void An_ensures_holds_at_each_return_a_return_in_a_loop_and_the_end_of_a_void_body_among_them()
    {
        // I2: each `return`, a `return` in a loop among them, and the end of a body that gives nothing, check every `ensures`; a lambda in
        // a condition, passed to a call of the build, reads `result` and the parameters as it captures any variable
        const string Find = "int Find(List<int> xs, int x) ensures result == -1 || xs.Any(y => y == x && y == xs[result]) {\n    mut i = 0\n    for y in xs {\n        if y == x {\n            return i + 1\n        }\n\n        i = i + 1\n    }\n\n    return -1\n}\n\nprint(Find([4, 5], 9))\nprint(Find([4, 5], 4))\n";
        var find = Run(Find, "contract-return-loop");
        Assert.Equal(1, find.Code);
        Assert.Equal(["-1"], find.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nensures of Find: result == -1 || xs.Any(y => y == x && y == xs[result])\n", find.Error);
        var clear = Run("void Clear(mut List<int> xs) ensures xs.Count == 0 {\n    if xs.Count == 0 {\n        return\n    }\n\n    xs.RemoveAt(0)\n}\n\nmut items = List<int>()\nClear(mut items)\nprint(items.Count)\nitems = [1, 2]\nClear(mut items)\n", "contract-void-end");
        Assert.Equal(1, clear.Code);
        Assert.Equal(["0"], clear.Output);
        Assert.Equal("error: contract-failed at program.kz:1:\nensures of Clear: xs.Count == 0 (1 == 0)\n", clear.Error);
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
    public void A_condition_is_read_as_a_check_s_and_result_is_the_result_of_an_ensures_alone(string program, string id, int line)
    {
        // I1: a condition is a `bool`, read as a `check`'s (Y6); `result` stands in an `ensures` of a function that gives a value alone
        // (the owner, 2026-12-03, issue 662, comment 7372016197, Q5), and where the name means something else there the `ensures` that
        // names it is `redeclared` (the same comment, Q4)
        Assert.Equal((id, line), Refused(program));
    }

    [Fact]
    public void A_parameter_named_result_beside_an_ensures_that_does_not_name_it_is_no_error()
    {
        // I1: Q4 (b) refuses the `ensures` that names `result`, not the parameter
        Assert.Empty(Compile("int Twice(int result) ensures true => result * 2\n\nprint(Twice(2))\n").Diagnostics.Items);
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
        // I4: a function, a method of a class, of a `data` type and of an actor, a constructor and a method of an interface (the owner,
        // 2026-12-03, issue 662, comment 7372016197, Q7, "Plus interfaces"), and an `ensures` of a function with outcomes, which reads
        // its success (Q5, "Success only")
        Assert.Empty(Compile(program).Diagnostics.Items);
    }

    [Theory]
    [InlineData("class Cart(mut int Items)\n\nvoid Take(move Cart c) ensures c.Items > 0 {\n}\n\ncart = Cart(1)\nTake(move cart)\n", 3)]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\nclass B {\n    pub int F(int n) => n\n}\n\nclass C : B, I {\n}\n\nI i = C()\nprint(i.F(1))\n", 2)]
    public void A_contract_this_build_does_not_check_is_not_supported_at_its_clause(string program, int line)
    {
        // I4: an `ensures` that reads a parameter written `move`, which the body may have moved, and a contract on a method of an
        // interface that a class implements by a method it inherits, whose code knows nothing of the interface
        Assert.Equal(("not supported", line), Refused(program));
    }

    [Theory]
    [InlineData("interface I {\n    int F(int n)\n}\n\nclass C : I {\n    pub int F(int n) requires n > 0 => n\n}\n\nI i = C()\nprint(i.F(1))\n", 6)]
    [InlineData("class B {\n    pub virtual int F(int n) => n\n}\n\nclass C : B {\n    pub override int F(int n) ensures result > 0 requires n > 0 => n\n}\n\nprint(C().F(1))\n", 6)]
    [InlineData("data B(int X) {\n    pub virtual int F(int n) => n\n}\n\ndata C(int Y) : B {\n    pub override int F(int n) requires n > 0 => n\n}\n\nprint(C(1, 2).F(1))\n", 6)]
    public void A_method_that_implements_or_overrides_another_writes_no_requires(string program, int line)
    {
        // I4: it takes the `requires` of the method it implements or overrides, and may add an `ensures` alone (the owner, 2026-12-03,
        // issue 662, comment 7372252223, "C#: no requires on impl"), `added-requires` at its first `requires`
        Assert.Equal(("added-requires", line), Refused(program));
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
        Assert.Equal(("not supported", 1), Refused("naked long Seven() requires true {\n    asm(\"mov eax, 7\", \"ret\")\n}\n\nprint(Seven())\n", ["raw"]));
    }

    [Theory]
    [InlineData("bool Bumped(mut int n) {\n    n = n + 1\n    return true\n}\n\nint F(mut int n) requires Bumped(mut n) => n\n\nmut x = 1\nprint(F(mut x))\n")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nint F(Calc c) requires c.Get() > 0 => 1\n\ncalc = spawn Calc()\nprint(F(calc))\n")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nint Read(Calc c) => c.Get()\n\nint F(Calc c) requires Read(c) > 0 => 1\n\ncalc = spawn Calc()\nprint(F(calc))\n")]
    [InlineData("bool Holds((int) => bool f, int x) requires f(x) => true\n\nprint(Holds(n => n > 0, 1))\n")]
    [InlineData("bool Holds((int) => bool f, int x) => f(x)\n\nint F(int n) requires Holds(i => i > 0, n) => n\n\nprint(F(1))\n")]
    public void A_condition_may_call_anything_a_message_to_an_actor_and_a_mut_argument_among_them(string program)
    {
        // I3: any call, effects and waits included, as Rust's `assert!` (the owner, 2026-12-03, issue 662, comment 7372016197, Q6,
        // "Anything"): a `mut` argument, a message to an actor, of its own or through a function of the file, and a call of a lambda value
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
