using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The parts of a type in generic code, <c>T.Item</c>, <c>T.Key</c>, <c>T.Value</c> and <c>T.Inner</c>, and the cases of a union, <c>T.Cases</c> (T33), with the
/// attributes before a case of a named one (D22, D25, D26), each program checked with the types of <c>std/</c> (W1).
/// </summary>
public sealed class TypePartTests
{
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

    /// <summary>The one error of a program as <c>line id: text</c>, its id empty for what the build does not support, and the empty string for a clean one.</summary>
    private static string Said(string program) => Read(program) is { Count: > 0 } read ? Assert.Single(read) is var d ? $"{d.Line} {(d.IsError ? d.Id : string.Empty)}: {d.Message}" : "" : "";

    /// <summary>A function <c>Say</c> with the body, which begins at line 2, called at line 5 with the type.</summary>
    private static string OfPart(string body, string type) => $"string Say<T>() {{\n    {body}\n    return \"\"\n}}\nprint(Say<{type}>())\n";

    /// <summary>A loop over the cases of a union, whose body stands at line 6.</summary>
    private static string OverCases(string body) =>
        $"data Cat(int Lives)\ndata Dog(string Name)\nunion Pet(Cat, Dog)\nvoid Show<T>(T value) {{\n    for c in T.Cases {{\n        {body}\n    }}\n}}\nPet pet = Cat(9)\nShow<Pet>(pet)\n";

    [Theory]
    [InlineData("print(List<T.Item>().Count)", "List<int>")]
    [InlineData("print(Map<T.Key, List<T.Value>>().Count)", "Map<string, int>")]
    [InlineData("T.Inner? x = null\n    print(x == null)", "int?")]
    [InlineData("T.Inner? x = null\n    print(x == null)", "(int | string)?")]
    [InlineData("print(List<T.Inner>().Count)", "List<int>?")]
    public void A_part_of_a_type_stands_where_a_type_does(string body, string type) => Assert.Equal("", Said(OfPart(body, type)));

    [Theory]
    [InlineData("Item", "int", "Int", "is the type of an item of a `List<V>` alone (T33)")]
    [InlineData("Item", "Map<int, int>", "Map", "is the type of an item of a `List<V>` alone (T33)")]
    [InlineData("Key", "List<int>", "List", "is the type of a key of a `Map<K, V>` alone (T33)")]
    [InlineData("Value", "int?", "Nullable", "is the type of a value of a `Map<K, V>` alone (T33)")]
    [InlineData("Inner", "int", "Int", "is a nullable type without its `null` alone (T33)")]
    [InlineData("Item", "TextBuilder", "List", "is the type of an item of a `List<V>` alone (T33)")]
    public void A_part_that_the_type_of_a_copy_does_not_have_is_said_at_the_call(string part, string type, string kind, string what) =>
        Assert.Equal($"5 kind-not-read: `Say<{type}>`: `{type}` is of the kind `TypeKind.{kind}`, and `T.{part}` in `Say` {what}", Said(OfPart($"print(List<T.{part}>().Count)", type)));

    /// <summary>T33: an actor and a vector have no kind that the rule names, as an interface has none, so that a copy for one reads nothing of its type (issue K1445).</summary>
    [Theory]
    [InlineData("return \"{T.Kind}\"", "T.Kind", "Door", "the actor type `Door`")]
    [InlineData("match T.Kind { else => return \"x\" }", "T.Kind", "Door", "the actor type `Door`")]
    [InlineData("for f in T.Fields { print(f.Name) }", "T.Fields", "Door", "the actor type `Door`")]
    [InlineData("print(List<T.Item>().Count)", "T.Item", "Door", "the actor type `Door`")]
    [InlineData("return \"{T.Kind}\"", "T.Kind", "Vector128<int>", "`Vector128<int>`")]
    public void A_copy_for_an_actor_or_a_vector_reads_nothing_of_its_type(string body, string read, string type, string named)
    {
        const string Door = "actor Door {\n    pub int Width() => 1\n}\n";
        Assert.Equal($"5 : `{read}` where `T` is {named}, whose kind T33 does not name (T33)", Said(Door + OfPart(body, type)));
    }

    [Fact]
    public void A_part_of_a_type_is_no_value_and_takes_no_type_arguments_and_no_secret()
    {
        Assert.Equal("2 syntax: `T.Item` is a type, and no value stands here: it stands where a type does, `Read<T.Item>(text)` (T33)", Said(OfPart("print(T.Item)", "List<int>")));
        Assert.Equal("2 syntax: `T.Item` takes no type arguments (T33, T17)", Said(OfPart("print(List<T.Item<int>>().Count)", "List<int>")));
        Assert.StartsWith("5 secret-logged: ", Said(OfPart("print(List<T.Item>().Count)", "List<Secret<int>>")), StringComparison.Ordinal);
        Assert.StartsWith("5 secret-logged: ", Said(OfPart("print(List<T.Key>().Count)", "Map<string, Secret<int>>")), StringComparison.Ordinal);
        Assert.StartsWith("5 secret-logged: ", Said(OfPart("print(List<T.Value>().Count)", "Map<string, Secret<int>>")), StringComparison.Ordinal);
        Assert.StartsWith("5 secret-logged: ", Said(OfPart("print(List<T.Inner>().Count)", "List<Secret<int>>?")), StringComparison.Ordinal);
        Assert.StartsWith("5 secret-logged: ", Said(OfPart("for c in T.Cases { print(c.Name) }", "int | Secret<int>")), StringComparison.Ordinal);
        Assert.StartsWith("5 kind-not-read: ", Said(OfPart("for c in T.Cases { print(c.Name) }", "List<Secret<int>>")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("T.Item? First<T>(T items) => null\nprint(3)", "1 : `T.Item` outside the body of a function: in a signature, a field or a limit (T33)")]
    [InlineData("int Count<T>(\n    List<T.Item> items) => 1\nprint(3)", "2 : `T.Item` outside the body of a function: in a signature, a field or a limit (T33)")]
    [InlineData("data Box<T>(\n    T.Item Held)\nprint(3)", "2 : `T.Item` outside the body of a function: in a signature, a field or a limit (T33)")]
    [InlineData("class Box<T>(List<T> Items) {\n    pub T.Item? First() => null\n}\nprint(3)", "2 : `T.Item` in the generic class `Box`, whose text is checked once for all its types (T33, T19)")]
    [InlineData("actor Box<T>(List<T> Items) {\n    pub T.Item? First() => null\n}\nprint(3)", "2 : `T.Item` in the generic actor `Box`, whose text is checked once for all its types (T33, T19)")]
    public void A_part_of_a_type_stands_in_the_body_of_a_function_alone(string program, string expected) => Assert.Equal(expected, Said(program));

    [Theory]
    [InlineData("match value {\n            c.Type held => print(\"{c.Name} {held}\")\n            else => { }\n        }", "")]
    [InlineData("print(\"{c.Is<Cat>()}\")", "")]
    [InlineData("print(c)", "6 syntax: ")]
    [InlineData("print(c.Get(value))", "6 syntax: ")]
    [InlineData("print(c.HasDefault)", "6 syntax: ")]
    [InlineData("print(c.InConstructor)", "6 syntax: ")]
    [InlineData("print(c.Default)", "6 syntax: ")]
    [InlineData("c.Name = \"x\"", "6 assign-immutable: ")]
    [InlineData("match value {\n            c.Type => print(1)\n            else => { }\n        }", "7 syntax: ")]
    public void A_loop_over_the_cases_of_a_union_gives_each_as_a_type(string body, string expected)
    {
        var said = Said(OverCases(body));
        Assert.Equal(expected, said[..Math.Min(expected.Length, said.Length)]);
        Assert.Equal(expected.Length == 0, said.Length == 0);
    }

    [Theory]
    [InlineData("for c in T.Cases { print(c.Name) }", "int", "5 kind-not-read: `Say<int>`: `int` is of the kind `TypeKind.Int`, and `T.Cases` in `Say` walks the cases of a union alone (T33)")]
    [InlineData("for c in T.Cases { print(c.Name) }", "int?", "5 kind-not-read: `Say<int?>`: `int?` is of the kind `TypeKind.Nullable`, and `T.Cases` in `Say` walks the cases of a union alone (T33)")]
    [InlineData("for a, b in T.Cases { print(a) }", "int | string", "2 type-mismatch: two names walk the entries of a map, not the cases of `T` (C6, T33)")]
    [InlineData("print(T.Cases.Count(c => c.Name == \"int\"))", "int | string", "")]
    [InlineData("print(T.Cases.Count())", "int | string", "2 syntax: `T.Cases.Count` takes one lambda of one parameter with no type, whose body is a condition, `T.Cases.Count(c => ...)` (T33)")]
    [InlineData("const assert(T.Cases.Count(c => true) == 2, \"two\")", "int | string", "")]
    public void The_cases_are_those_of_a_union_alone(string body, string type, string expected) => Assert.Equal(expected, Said(OfPart(body, type)));

    [Theory]
    [InlineData("union U([Note(\"x\")] A, B)", "")]
    [InlineData("union U([Note(\"x\")] A,\n    [Note(\"x\")] [Note(\"y\")] B)", "5 redeclared: the case `B` has the attribute `[Note]` already (D25, V9)")]
    [InlineData("union U([Note] A, B)", "4 argument-mismatch: ")]
    [InlineData("union U([Nothing] A, B)", "4 unknown-name: no attribute `[Nothing]` is visible here: it names a type `data NothingAttribute : Attribute` (D25, V10)")]
    [InlineData("union U([DataId(Number: 1)] A,\n    [DataId(Number: 1)] B)", "5 data-id: `B` has the number 1 that `A` of `U` has (D26)")]
    [InlineData("union U([DataId(\"x\", 1)] A,\n    [DataId(\"x\", 2)] B)", "5 data-id: ")]
    [InlineData("union U([DataId(\"B\", 1)] A, [DataId(\"A\", 2)] B)", "")]
    [InlineData("union U([DataId] A, B)", "4 data-id: `[DataId]` before `A` says nothing: it gives the case a name, a number or both, `[DataId(\"A\", 1)]` (D26)")]
    [InlineData("union U([DataId(Number: 0)] A, B)", "4 data-id: the number 0 of `A` is none of a case's, which are 1 to 536870911 (D26)")]
    public void A_case_of_a_named_union_takes_attributes(string union, string expected)
    {
        var said = Said($"data NoteAttribute(string Text) : Attribute\ndata A\ndata B\n{union}\nU one = A\nprint(one)\n");
        Assert.Equal(expected, expected.EndsWith(": ", StringComparison.Ordinal) ? said[..Math.Min(expected.Length, said.Length)] : said);
    }

    [Fact]
    public void A_part_of_a_type_is_no_growth_of_it()
    {
        const string Deep = "int Deep<T>(T x, int n) {{\n    if n == 0 {{\n        return 0\n    }}\n\n    return {0}\n}}\nprint(Deep([1], 3))\n";
        Assert.Equal("", Said(string.Format(System.Globalization.CultureInfo.InvariantCulture, Deep, "Deep<List<T.Item>>(List<T.Item>(), n - 1)")));
        Assert.StartsWith("6 growing-type-argument: ", Said(string.Format(System.Globalization.CultureInfo.InvariantCulture, Deep, "Deep<List<T>>(List<T>(), n - 1)")), StringComparison.Ordinal);
    }
}
