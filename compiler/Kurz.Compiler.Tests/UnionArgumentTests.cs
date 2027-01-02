using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// O1, issue 76: the success of a call whose function writes a type parameter first, <c>V | Stop</c>, or alone, <c>V</c>, is the whole type argument, a
/// union among them; each program checked as a build checks it, with the types of <c>std/</c> (W1).
/// </summary>
public sealed class UnionArgumentTests
{
    /// <summary>Functions that give their type argument; what a test adds starts at line 8.</summary>
    private const string Given = """
        data Stop(int At)
        data Other
        V | Stop Got<V>(V value, int n) => n == 0 ? Stop(1) : value
        V Same<V>(V value) => value
        V | Stop Run<V>(() => V | Stop f) => f()
        class Box<V>(V held) { pub V | Stop Take(int n) => n == 0 ? Stop(1) : held }
        int | string | Stop Written() => 4

        """;

    private static List<Diagnostic> Read(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", Given + program), diagnostics);
        if (!diagnostics.HasErrors)
        {
            Checker.Check(tree, diagnostics, [], CorpusTests.StdChecker.Value);
        }

        return diagnostics.Sorted.ToList();
    }

    private static string Said(string program) => string.Join("\n", Read(program).Select(d => $"{d.Line}: {d.Id}: {d.Message}"));

    [Theory]
    // a variable takes the success whole, an arm of an `else` the case beside it alone, and a call in a function lets that case alone leave
    [InlineData("int | string one = 4\nint | string x = Got(one, 1) else { Stop => \"none\" }\nprint(x == one)")]
    [InlineData("int | string one = 4\nx = Got(one, 1) else { Stop => 5 }\nmatch x {\n    int n => print(n)\n    string s => print(s)\n}")]
    [InlineData("int | string one = 4\nx = Same(one)\nmatch x {\n    int n => print(n)\n    string s => print(s)\n}")]
    [InlineData("V | Stop Again<V>(V value) {\n    x = Got(value, 1)\n    y = Same(x)\n    return Got(y, 2)\n}\nint | string one = 4\nprint((Again(one) else { Stop => 5 }) == one)")]
    [InlineData("int | string | Stop Listed(int | string one) {\n    x = Got(one, 1)\n    return x\n}\nprint(Listed(4) else {\n    string => 1\n    Stop => 2\n})")]
    // the whole union with every case, at a variable, a parameter and a `match`
    [InlineData("int | string one = 4\nint | string | Stop all = Got(one, 0)\nmatch all {\n    int n => print(n)\n    string s => print(s)\n    Stop => print(\"stop\")\n}")]
    [InlineData("int | string one = 4\nmatch Box<int | string>(one).Take(0) {\n    int n => print(n)\n    string s => print(s)\n    Stop => print(\"stop\")\n}")]
    // F11: a function's value whose type is written with the type parameter, given a lambda whose cases are written out
    [InlineData("int | string one = 4\nx = Run<int | string>(() => Got(one, 1)) else { Stop => 5 }\nprint(x == one)")]
    [InlineData("x = Run<int | string>(() => Written()) else { Stop => 5 }\nint | string y = x\nprint(x == y)")]
    // a method of a class and of a `data` type and a function's value, each with the type parameter alone as its result
    [InlineData("class Keep<V>(V held) {\n    pub V Held() => held\n}\nint | string one = 4\nx = Keep(one).Held()\nmatch x {\n    int n => print(n)\n    string s => print(s)\n}")]
    [InlineData("data Kept<V>(V Item) {\n    pub V Same() => Item\n}\nint | string one = 4\nx = Kept(one).Same()\nmatch x {\n    int n => print(n)\n    string s => print(s)\n}")]
    [InlineData("class Tool(int n) {\n    pub V Back<V>(V value) => value\n}\nint | string one = 4\nx = Tool(1).Back(one)\nmatch x {\n    int n => print(n)\n    string s => print(s)\n}")]
    [InlineData("V Call<V>(() => V f) => f()\nint | string one = 4\nx = Call<int | string>(() => one)\nmatch x {\n    int n => print(n)\n    string s => print(s)\n}")]
    // a named union and a `T?` are one case as everywhere, and `Stop` for `V` alone stays the one case `Stop` (T34)
    [InlineData("union Pet(int, string)\nPet pet = 4\nPet kept = Got(pet, 1) else { Stop => pet }\nprint(kept == pet)")]
    [InlineData("int? one = args.Count > 0 ? 4 : null\nint? kept = Got(one, 1) else { Stop => null }\nprint(kept == null)")]
    [InlineData("print(Got(Stop(3), 1).At)")]
    public void A_call_gives_the_whole_type_argument_as_its_success(string program) => Assert.Equal("", Said(program));

    [Theory]
    [InlineData("int | string one = 4\nx = Got(one, 1) else {\n    string => 5\n    Stop => 6\n}\nprint(x == one)", "10: type-mismatch: `string` is no case the call can return beside its success (O5, T1)")]
    [InlineData("int | string one = 4\nx = Got(one, 1)\nprint(x == one)", "9: unlisted-case: top-level code has no caller to pass `Stop` to: handle every case at the call (O9)")]
    [InlineData("int | string one = 4\nx = Same(one) else { string => 5 }\nprint(x == one)", "9: type-mismatch: `string` is no case the call can return beside its success (O5, T1)")]
    // the whole result is the one union of all its cases, and a message names it so
    [InlineData("int | string one = 4\nint | string | Stop all = Got(one, 0)\nint n = all\nprint(n)", "10: type-mismatch: an `int | string | Stop` where an `int` is required (T1)")]
    // the cases a signature writes out have the first alone as the success
    [InlineData("x = Written() else { Stop => 5 }\nprint(x)", "8: unlisted-case: top-level code has no caller to pass `string` to: handle every case at the call (O9)")]
    // a union that holds the case written beside it: no value tells the two apart
    [InlineData("int | Stop one = 4\nx = Got(one, 1) else { Stop => 5 }\nprint(x)", "9: type-mismatch: `Stop` is a case of this call's success, an `int | Stop`, and one its signature writes beside it, so no value tells the two apart (O1, T19)")]
    [InlineData("int | Stop one = 4\nx = Got<int | Stop>(one, 1) else { Stop => 5 }\nprint(x)", "9: type-mismatch: `Stop` is a case of this call's success, an `int | Stop`, and one its signature writes beside it, so no value tells the two apart (O1, T19)")]
    [InlineData("Stop? one = args.Count > 0 ? Stop(1) : null\nx = Got(one, 1) else { Stop => null }\nprint(x == null)", "9: type-mismatch: `Stop` is a case of this call's success, a `Stop?`, and one its signature writes beside it, so no value tells the two apart (O1, T19)")]
    [InlineData("int | Stop one = 4\nx = Box<int | Stop>(one).Take(1) else { Stop => 5 }\nprint(x)", "9: type-mismatch: `Stop` is a case of this call's success, an `int | Stop`, and one its signature writes beside it, so no value tells the two apart (O1, T19)")]
    public void A_call_says_what_it_cannot_give(string program, string said) => Assert.Equal(said, Said(program));

    /// <summary>A copy of generic code whose type argument holds the case, which its text says nothing of: the build does not read the call there.</summary>
    [Fact]
    public void A_call_in_a_copy_whose_type_argument_holds_the_case_beside_it_is_not_supported()
    {
        const string Show = "void Show<V>(V value) {\n    x = Got(value, 1) else { Stop => return }\n    List<V> kept = [x]\n    print(kept.Count)\n}\n";
        var runtime = Builder.CheckRuntime(Target.Linux);
        var refused = Assert.Single(Compile("int | Stop one = 4\nShow(one)"));
        Assert.Equal((true, 9, "a call whose success, an `int | Stop`, holds `Stop`, a case its signature writes beside it (O1, T19)"), (refused.IsNotSupported, refused.Line, refused.Message));
        Assert.Empty(Compile("int | string one = 4\nShow(one)"));

        IEnumerable<Diagnostic> Compile(string rest) =>
            Builder.Compile(SourceText.FromString("test.kz", Given + Show + rest), [], runtime, testBuild: true).Diagnostics.Items;
    }
}
