using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// O12: a case of a function's result that stands only for some types, <c>void | Taken when (condition) Put&lt;V&gt;(V row)</c>, each program
/// checked as a build checks it, with the types of <c>std/</c> (W1).
/// </summary>
public sealed class CaseConditionTests
{
    /// <summary>
    /// The five forms of a function that can have such a case, one for each of <c>Shelf</c>, <c>Desk</c>, <c>Room</c>, <c>Fixed</c> and the file, a type for which each condition
    /// holds and one for which it does not; what a test adds starts at line 11.
    /// </summary>
    private const string Forms = """
        data UniqueAttribute : Attribute
        data User([Unique] string Name)
        data Product(string Name)
        data Taken
        data Shelf<V>(string At) { pub void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put(V row) { } }
        data Desk(string At) { pub void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row) { } }
        class Room { pub void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row) { } }
        // `Fixed` has a function that stands on the type
        data Fixed(string At) { pub static void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row) { } }
        void | Taken when (V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Put<V>(V row) { }

        """;

    private static List<Diagnostic> Read(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        if (!diagnostics.HasErrors)
        {
            Checker.Check(tree, diagnostics, [], CorpusTests.StdChecker.Value);
        }

        return diagnostics.Sorted.ToList();
    }

    private static List<(string Id, int Line)> Errors(string program)
    {
        var read = Read(program);
        Assert.DoesNotContain(read, d => !d.IsError);
        return read.Select(d => (d.Id, d.Line)).ToList();
    }

    /// <summary>The text of the one error of the program, which has the id and stands at the line.</summary>
    private static string ErrorText(string id, int line, string program)
    {
        var error = Assert.Single(Read(program));
        Assert.Equal((id, line, true), (error.Id, error.Line, error.IsError));
        return error.Message;
    }

    [Theory]
    [InlineData("Put(#)")]
    [InlineData("Shelf<@>(\"a\").Put(#)")]
    [InlineData("Desk(\"a\").Put(#)")]
    [InlineData("Room().Put(#)")]

    [InlineData("Fixed.Put(#)")]
    public void A_call_has_the_case_where_the_condition_holds_for_its_types_and_no_such_case_elsewhere(string call)
    {
        // a function, a method of a generic `data` type, one with type parameters of its own in a `data` type and in a class, and a `static` one
        var user = call.Replace("#", "User(\"ann\")").Replace("@", "User");
        var product = call.Replace("#", "Product(\"chair\")").Replace("@", "Product");
        Assert.Empty(Read(Forms + product + "\n" + user + " else { Taken => print(1) }\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 12)], Errors(Forms + product + "\n" + user + "\n")); // O9
        Assert.Equal([(ErrorIds.TypeMismatch, 12)], Errors(Forms + "print(0)\n" + product + " else { Taken => print(1) }\n")); // O5
    }

    [Fact]
    public void The_error_of_an_arm_for_a_case_the_call_does_not_have_says_where_it_stands()
    {
        Assert.Equal(
            "`Taken` is no case the call can return beside its success (O5, T1): `Shelf<Product>.Put` has it only where `V.Fields.Count(f => f.Has<UniqueAttribute>()) > 0` (O12)",
            ErrorText(ErrorIds.TypeMismatch, 11, Forms + "Shelf<Product>(\"a\").Put(Product(\"chair\")) else { Taken => print(1) }\n"));
        const string Two = "data A\ndata B\nint | A when (T.Kind == TypeKind.Int) | B Pick<T>(T x) => 1\n";
        Assert.Equal(
            "`A` is no case of `int | B` and derived from none, and no case derives from it (C4, D6, T1): `Pick<string>` has it only where `T.Kind == TypeKind.Int` (O12)",
            ErrorText(ErrorIds.TypeMismatch, 6, Two + "match Pick(\"a\") {\n    int n => print(n)\n    A => print(1)\n    B => print(2)\n}\n"));
        const string Classes = "class A { }\ndata B\nint | A when (T.Kind == TypeKind.Int) | B Pick<T>(T x) => 1\n";
        Assert.Equal(
            "`A` is no case of `int | B` and derived from none, and no case derives from it (C4, K6, T1): `Pick<string>` has it only where `T.Kind == TypeKind.Int` (O12)",
            ErrorText(ErrorIds.TypeMismatch, 6, Classes + "match Pick(\"a\") {\n    int n => print(n)\n    A => print(1)\n    B => print(2)\n}\n"));

        // of a result that is held first, the arm knows the type alone
        Assert.Equal(
            "`A` is no case of `int` and derived from none, and no case derives from it (C4, D6, T1)",
            ErrorText(ErrorIds.TypeMismatch, 6, "data A\nint | A when (T.Kind == TypeKind.Int) Pick<T>(T x) => 1\nr = Pick(\"a\")\nmatch r {\n    int n => print(n)\n    A => print(1)\n}\n"));
    }

    [Fact]
    public void Generic_code_that_passes_the_case_on_is_read_in_each_copy_with_the_types_of_its_call()
    {
        const string Outer = "void | Taken when (W.Fields.Count(f => f.Has<UniqueAttribute>()) > 0) Twice<W>(Shelf<W> shelf, W row) {\n    shelf.Put(row)\n    Put(row)\n}\n";
        Assert.Empty(Read(Forms + Outer + "Twice(Shelf<Product>(\"a\"), Product(\"chair\"))\nTwice(Shelf<User>(\"a\"), User(\"ann\")) else { Taken => print(1) }\n"));

        // a function that does not list the case is an error for the types that have it, in the copy the call makes (T33), and for no other type
        const string Silent = "void Quiet<W>(W row) {\n    Put(row)\n}\n";
        Assert.Empty(Read(Forms + Silent + "Quiet(Product(\"chair\"))\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 12)], Errors(Forms + Silent + "Quiet(Product(\"chair\"))\nQuiet(User(\"ann\"))\n"));

        // one that lists it without a condition has it for every type, and so has each of its callers
        const string Always = "void | Taken Each<W>(W row) {\n    Put(row)\n}\n";
        Assert.Empty(Read(Forms + Always + "Each(Product(\"chair\")) else { Taken => print(1) }\nEach(User(\"ann\")) else { Taken => print(1) }\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 14)], Errors(Forms + Always + "Each(Product(\"chair\"))\n"));
    }

    [Fact]
    public void A_copy_that_returns_a_case_its_condition_leaves_out_says_where_the_case_stands()
    {
        const string Always = "data Full\nint | Full when (T.Kind == TypeKind.Int) Count<T>(T x) {\n    return Full\n}\n";
        Assert.Empty(Read(Always + "print(Count(1) else { Full => 0 })\n"));
        Assert.Equal("a `Full` is returned where the result is an `int`, and `Count<string>` has `Full` only where `T.Kind == TypeKind.Int` (F3, O12, T1)", ErrorText(ErrorIds.TypeMismatch, 3, Always + "print(Count(\"a\"))\n"));

        // another value that does not fit has nothing to do with it
        Assert.Equal("a `string` is returned where the result is an `int` (F3, T1)", ErrorText(ErrorIds.TypeMismatch, 3, "data Full\nint | Full when (T.Kind == TypeKind.Int) Count<T>(T x) {\n    return \"b\"\n}\nprint(Count(\"a\"))\n"));
    }

    [Theory]
    [InlineData("int | A when (T.Kind == TypeKind.Int && T.Kind != TypeKind.Long) F<T>(T x) => 1", "F(1)", "F(1L)")]
    [InlineData("int | A when (N < 10) F<const int N>() => 1", "F<9>()", "F<10>()")]
    [InlineData("int | A when (T.Fields.Count(f => f.Is<K>()) == 1) F<T, K>(T x, K key) => 1", "F(Pair(1, \"a\"), 1)", "F(Pair(1, \"a\"), 1L)")]
    [InlineData("int | A when (T.Kind == TypeKind.Int) | B when (T.Kind == TypeKind.Int) F<T>(T x) => 1", "F(1)", "F(1L)")]
    public void A_condition_reads_what_a_copy_knows_of_its_types(string declared, string holds, string fails)
    {
        var program = "data A\ndata B\ndata Pair(int X, string Y)\n" + declared + "\n";
        Assert.Empty(Read(program + $"print({fails})\n"));
        Assert.Equal([(ErrorIds.UnlistedCase, 5)], Errors(program + $"print({holds})\n"));
    }

    [Theory]
    [InlineData("int | A when (n > 0 && T.Kind == TypeKind.Int) F<T>(T x, int n) => 1", ErrorIds.CaseCondition, "the value of the parameter `n` is not known while the program compiles, in the condition of the case `A` (O12)")]
    [InlineData("int | A when (T.Fields.Count(n => n.Is<int>()) > n) F<T>(T x, int n) => 1", ErrorIds.CaseCondition, "the value of the parameter `n` is not known while the program compiles, in the condition of the case `A` (O12)")]
    [InlineData("int | A when (1 < 2) F<T>(T x) => 1", ErrorIds.CaseCondition, "the condition of the case `A` reads no type parameter of `F`, so the case stands for every call or for none (O12)")]
    [InlineData("int | A when (1 < 2) F(int x) => 1", ErrorIds.CaseCondition, "`F` has no type parameter that the condition of the case `A` can read, so the case stands for every call or for none (O12)")]
    public void A_condition_that_no_type_decides_is_an_error_at_its_text(string declared, string id, string text)
    {
        // said once, where the function stands, with no call and beside one
        Assert.Equal(text, ErrorText(id, 2, "data A\n" + declared + "\n"));
        Assert.Equal([(id, 2)], Errors("data A\n" + declared + "\nint y = F(1" + (declared.Contains("int n") ? ", 2" : "") + ")\nprint(y)\n"));
    }

    [Fact]
    public void What_a_condition_reports_for_the_types_of_a_call_is_said_once()
    {
        const string Counted = "data A\nint | A when (T.Fields.Count(f => f.Is<int>()) > 0) F<T>(T x) => 1\n";
        Assert.Equal([(ErrorIds.KindNotRead, 3)], Errors(Counted + "print(F(1))\nprint(F(2))\n")); // T33: an `int` has no fields
        Assert.Equal([(ErrorIds.TypeMismatch, 2)], Errors("data A\nint | A when (T.Kind) F<T>(T x) => 1\nprint(F(1))\n")); // C3
    }

    [Theory]
    [InlineData("int when (T.Kind == TypeKind.Int) | A F<T>(T x) => 1", "the first case of a result takes no condition: it is what the call gives where nothing went wrong, and a call without it would give nothing (O12, O1)")]
    [InlineData("int | A when (1 < 2) x = 1", "a condition stands behind a case of the result of a function or a method alone, and `x` is none (O12)")]
    [InlineData("class C {\n    pub int | A when (1 < 2) X => 1\n}", "a condition stands behind a case of the result of a function or a method alone, and `X` is none (O12)")]
    [InlineData("int F<T>(int | A when (T.Kind == TypeKind.Int) x) => 1", "a condition stands behind a case of the result of a function or a method alone, not of any other type (O12)")]
    [InlineData("int F<T>(A when (T.Kind == TypeKind.Int) x) => 1", "a condition stands behind a case of the result of a function or a method alone, not of any other type (O12)")]
    [InlineData("data P<T>(int | A when (T.Kind == TypeKind.Int) X)", "a condition stands behind a case of the result of a function or a method alone, not of any other type (O12)")]
    public void A_condition_stands_behind_a_case_after_the_first_of_a_functions_result_alone(string declared, string text)
    {
        var error = Assert.Single(Read(declared + "\n"));
        Assert.Equal((ErrorIds.Syntax, text), (error.Id, error.Message));
    }

    [Theory]
    [InlineData("int | A when(int x) {\n    return x\n}\nprint(when(1) else { A => 0 })")]
    [InlineData("int | A when(int x) => x\nprint(when(1) else { A => 0 })")]
    [InlineData("int | A when(int x) requires x > 0 {\n    return x\n}\nprint(when(1) else { A => 0 })")]
    [InlineData("int when(int x) => x\nprint(when(1))")]
    [InlineData("when = 2\nprint(when)")]
    public void The_word_when_is_a_name_everywhere_else(string program)
    {
        Assert.Empty(Read("data A\n" + program + "\n")); // L18
    }

    [Theory]
    [InlineData("interface I {\n    int | A when (T.Kind == TypeKind.Int) F(int x)\n}", "a method of an interface")]
    [InlineData("class B {\n    pub virtual int | A when (1 < 2) F(int x) => 1\n}", "a `virtual` or an `override` method")]
    [InlineData("class C {\n    pub virtual int | A F(int x) => 1\n}\nclass B : C {\n    pub override int | A when (1 < 2) F(int x) => 1\n}", "a `virtual` or an `override` method")]
    [InlineData("class B<T> {\n    pub int | A when (T.Kind == TypeKind.Int) F(T x) => 1\n}", "a method of a generic class")]
    [InlineData("actor B {\n    pub int | A when (T.Kind == TypeKind.Int) F<T: Crosses>(T x) => 1\n}", "a message of an actor")]
    [InlineData("double Half() => 0.5\nint | A when (Half() < T.Fields.Count(f => true) * 1.0) F<T>(T x) => 1\nprint(F(P(1)))\ndata P(int X)", "a `double`, `0.5` in `Half` at line 2, which the condition of the case `A` in `F<P>` runs")]
    [InlineData("data P(int X)\nint | A when (T.Fields.Count(f => f.Is<int>()) * 0.5 > 0.4) F<T>(T x) => 1\nprint(F(P(1)))", "a condition of the case `A` beyond what the build evaluates while the program compiles")]
    public void What_the_build_does_not_read_of_a_condition_is_said_so(string declared, string text)
    {
        var read = Read("data A\n" + declared + "\nprint(1)\n");
        Assert.DoesNotContain(read, d => d.IsError);
        Assert.Contains(read, d => d.Message.Contains(text, StringComparison.Ordinal));
    }

    [Fact]
    public void A_copy_of_a_declaration_has_the_condition_and_a_walk_shows_it()
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", "data A\nint | A when (T.Kind == TypeKind.Int) F<T>(T x) => 1\n"), diagnostics);
        Assert.Empty(diagnostics.Items);
        var declared = tree.Statements.OfType<FunctionDeclaration>().Single();
        Assert.Equal(SyntaxPrinter.Type(declared.ReturnType), SyntaxPrinter.Type(SyntaxCopy.Copy(declared).ReturnType));
        Assert.Equal("int | A when ((== (. T Kind) (. TypeKind Int))) ", SyntaxPrinter.Type(declared.ReturnType));
        var seen = new List<Expression>();
        SyntaxCopy.Walk(declared, seen.Add);
        Assert.Contains(seen, e => e is MemberAccess { Member: "Kind" });
    }
}
