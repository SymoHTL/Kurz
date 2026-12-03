using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Contracts (chapter 23, record section 13): <c>requires</c> and <c>ensures</c> read as conditions (I1), each checked when the program
/// runs, a <c>requires</c> after the arguments and before the body and an <c>ensures</c> at each return, in the order written, and the
/// run-time error <c>contract-failed</c> at the clause's line, whose words name the clause's kind, its function and its condition (I2);
/// what a condition may call (I3) and where a contract may stand (I4), whose refused forms this build says <c>not supported</c> to.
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
        // `check` shows them (Y6), and the trace from the function to its caller (assumed: Q2 (a) and Q3 of the product pass of issue
        // 662, comment 7365843709)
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
        // (assumed: Q5 (a) of the product pass), and where the name means something else there the `ensures` that names it is
        // `redeclared` (assumed: Q4 (b))
        Assert.Equal((id, line), Refused(program));
    }

    [Fact]
    public void A_parameter_named_result_beside_an_ensures_that_does_not_name_it_is_no_error()
    {
        // I1: Q4 (b) refuses the `ensures` that names `result`, not the parameter
        Assert.Empty(Compile("int Twice(int result) ensures true => result * 2\n\nprint(Twice(2))\n").Diagnostics.Items);
    }

    [Theory]
    [InlineData("class C {\n    pub int F(int n) requires n > 0 => n\n}\n\nprint(1)\n", 2)]
    [InlineData("class P(int X) {\n    pub P() : this(0) requires true {\n    }\n}\n\nprint(1)\n", 2)]
    [InlineData("interface I {\n    int F(int n) requires n > 0\n}\n\nprint(1)\n", 2)]
    [InlineData("data D(int X) {\n    pub int F(int n) requires n > 0 => n\n}\n\nprint(1)\n", 2)]
    [InlineData("actor A {\n    pub int F(int n) requires n > 0 => n\n}\n\nprint(1)\n", 2)]
    [InlineData("data NotFound\n\nint | NotFound F(int n) ensures n > 0 => n\n\nprint(1)\n", 3)]
    [InlineData("class Cart(mut int Items)\n\nvoid Take(move Cart c) ensures c.Items > 0 {\n}\n\ncart = Cart(1)\nTake(move cart)\n", 3)]
    public void A_contract_where_the_owner_s_answer_is_pending_is_not_supported_at_its_clause(string program, int line)
    {
        // I4: this build reads a contract on a function of the file alone; on a method of a class, a constructor, a method of an
        // interface, of a `data` type or of an actor, on an `ensures` of a function with outcomes, and on one that reads a parameter
        // written `move`, it says `not supported` at the clause's line (assumed: Q5 and Q7 of the product pass, the owner's to answer)
        Assert.Equal(("not supported", line), Refused(program));
    }

    [Fact]
    public void A_contract_on_a_naked_function_is_not_supported()
    {
        // I4 with R12: a `naked` function's body is its every instruction, so no check stands before it
        Assert.Equal(("not supported", 1), Refused("naked long Seven() requires true {\n    asm(\"mov eax, 7\", \"ret\")\n}\n\nprint(Seven())\n", ["raw"]));
    }

    [Theory]
    [InlineData("bool Bumped(mut int n) {\n    n = n + 1\n    return true\n}\n\nint F(mut int n) requires Bumped(mut n) => n\n\nmut x = 1\nprint(F(mut x))\n", 6, "a `mut` argument in a contract")]
    [InlineData("bool Empty(move List<int> xs) => xs.Count == 0\n\nint F(move List<int> xs) requires !Empty(move xs) => 1\n\nmut items = [1]\nprint(F(move items))\n", 3, "a `move` argument in a contract")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nint F(Calc c) requires c.Get() > 0 => 1\n\ncalc = spawn Calc()\nprint(F(calc))\n", 5, "a message to an actor in a contract, which waits")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nint Read(Calc c) => c.Get()\n\nint F(Calc c) requires Read(c) > 0 => 1\n\ncalc = spawn Calc()\nprint(F(calc))\n", 7, "a message to an actor in a contract, through `Read`, which waits")]
    [InlineData("actor Calc {\n    pub int Get() => 1\n}\n\nclass Reader(Calc C) {\n    pub int Read() => C.Get()\n}\n\nint F(Reader r) requires r.Read() > 0 => 1\n\ncalc = spawn Calc()\nprint(F(Reader(calc)))\n", 9, "a message to an actor in a contract, through `Read`, which waits")]
    [InlineData("bool Holds((int) => bool f, int x) requires f(x) => true\n\nprint(Holds(n => n > 0, 1))\n", 1, "a call of a lambda value in a contract, whose body the walk")]
    [InlineData("bool Holds((int) => bool f, int x) => f(x)\n\nint F(int n) requires Holds(i => i > 0, n) => n\n\nprint(F(1))\n", 3, "a call of a lambda value in a contract, through `Holds`, whose body the walk")]
    public void A_condition_that_changes_a_place_or_waits_on_an_actor_is_not_supported(string program, int line, string words)
    {
        // I3: a `mut` or `move` argument, and a message to an actor that a condition sends, of its own or through a function or a
        // method of the file at any depth, are `not supported` at their line, with words that name the form (assumed: Q6 (c) of the
        // product pass, the owner's to answer); so is a call of a lambda value, of its own or through a function, whose body the walk
        // does not read, as J14's walk, which reads both (assumed: the build's readings)
        Assert.Equal(("not supported", line), Refused(program));
        var refused = Assert.Single(Compile(program).Diagnostics.Items, d => d.IsNotSupported);
        Assert.Contains(words, refused.Message, StringComparison.Ordinal);
    }
}
