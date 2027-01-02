using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Attributes before the fields of a <c>data</c> type (D25) and what generic code reads of them (T33), each program checked as a build
/// checks it, with the types of <c>std/</c> (W1), of which <c>Attribute</c> is one.
/// </summary>
public sealed class AttributeTests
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

    private static List<(string Id, int Line)> Errors(string program)
    {
        var read = Read(program);
        Assert.DoesNotContain(read, d => !d.IsError);
        return read.Select(d => (d.Id, d.Line)).ToList();
    }

    private static string ErrorText(string program)
    {
        var error = Assert.Single(Read(program));
        Assert.True(error.IsError, error.ToString());
        return error.Message;
    }

    private static List<string> NotSupported(string program)
    {
        var read = Read(program);
        Assert.DoesNotContain(read, d => d.IsError);
        return read.Select(d => $"{d.Line}: {d.Message}").ToList();
    }

    private static void Clean(string program) => Assert.Empty(Read(program));

    [Theory]
    [InlineData("[Kye] int Id", ErrorIds.UnknownName, "no attribute `[Kye]` is visible here: it names a type `data KyeAttribute : Attribute` (D25, V10)")]
    [InlineData("[KeyAttribute] int Id", ErrorIds.UnknownName, "no attribute `[KeyAttribute]` is visible here: the brackets take the type's name without its end, `[Key]` (D25, V10)")]
    [InlineData("[KyeAttribute] int Id", ErrorIds.UnknownName, "no attribute `[KyeAttribute]` is visible here: it names a type `data KyeAttributeAttribute : Attribute` (D25, V10)")]
    [InlineData("[Attribute] int Id", ErrorIds.UnknownName, "no attribute `[Attribute]` is visible here: it names a type `data AttributeAttribute : Attribute` (D25, V10)")]
    [InlineData("[Plain] int Id", ErrorIds.TypeMismatch, "`PlainAttribute` is no attribute: one is a `data` type that derives from `Attribute` (D25, D6)")]
    [InlineData("[Shape] int Id", ErrorIds.TypeMismatch, "`ShapeAttribute` is no attribute: one is a `data` type that derives from `Attribute` (D25, D6)")]
    [InlineData("[Key, Key] int Id", ErrorIds.Redeclared, "the field `Id` has the attribute `[Key]` already (D25, V9)")]
    [InlineData("[Key] [Key] int Id", ErrorIds.Redeclared, "the field `Id` has the attribute `[Key]` already (D25, V9)")]
    public void An_attribute_is_a_data_type_that_derives_from_Attribute_once_before_a_field(string field, string id, string text)
    {
        var program = Marked.Replace("[Key] int Id", field);
        Assert.Equal([(id, 6)], Errors(program));
        Assert.Equal(text, ErrorText(program));
        Clean(Marked);
    }

    private const string Marked = "data KeyAttribute : Attribute\ndata PlainAttribute(int X)\nclass ShapeAttribute { }\ndata ShownAttribute : KeyAttribute\n\ndata User([Key] int Id, string Name)\n\n";

    [Theory]
    [InlineData("[Size(3)]", null)]
    [InlineData("[Size(Most: 3)]", null)]
    [InlineData("[Size(2 + 1, \"a\")]", null)]
    [InlineData("[Size(3, As: null)]", null)]
    [InlineData("[Size(3, Of: Weight.Bold)]", null)]
    [InlineData("[Size(3, In: Box(2))]", null)]
    [InlineData("[Size(3)] [Key]", null)]
    [InlineData("[Key, Size(3)]", null)]
    [InlineData("[Size]", ErrorIds.ArgumentMismatch)]
    [InlineData("[Size()]", ErrorIds.ArgumentMismatch)]
    [InlineData("[Size(1, \"a\", Weight.Bold, Box(1), 2)]", ErrorIds.ArgumentMismatch)]
    [InlineData("[Size(Least: 3)]", ErrorIds.ArgumentMismatch)]
    [InlineData("[Size(\"a\")]", ErrorIds.TypeMismatch)]
    [InlineData("[Size(3000000000)]", ErrorIds.ConstantOverflow)]
    [InlineData("[Size(null)]", ErrorIds.TypeMismatch)]
    [InlineData("[Size(Three())]", ErrorIds.DefaultNotConstant)]
    [InlineData("[Size(3, In: Box(Three()))]", ErrorIds.DefaultNotConstant)]
    [InlineData("[Size(3)] [Size(4)]", ErrorIds.Redeclared)]
    [InlineData("[Key()]", ErrorIds.Syntax)]
    [InlineData("[Key(1)]", ErrorIds.ArgumentMismatch)]
    public void The_values_of_an_attribute_are_the_construction_of_its_type_of_constants(string attribute, string? id)
    {
        // D25, F12, D11
        var program = "enum Weight { Plain, Bold }\ndata Box(int Of)\ndata KeyAttribute : Attribute\nint Three() => 3\ndata SizeAttribute(int Most, string? As = \"none\", Weight Of = Weight.Plain, Box In = Box(1)) : Attribute\n\ndata User(" + attribute + " int Id)\n\nprint(User(Three()).Id)";
        Assert.Equal(id is null ? [] : [(id, 7)], Errors(program));
    }

    /// <summary>A function that reads the attributes of its type's fields, with <c>@</c> in place of what it does with one.</summary>
    private const string Columns = "enum Weight { Plain, Bold }\ndata ColumnAttribute(string Name, int? Width = null, Weight As = Weight.Plain) : Attribute\ndata WideAttribute : ColumnAttribute\n\ndata User([Column(\"id\", 4)] int Id, [Wide(\"name\")] string Name, int Age)\n\nvoid Show<T>() {\n    for f in T.Fields {\n        @\n    }\n}\n\nShow<User>()";

    [Theory]
    [InlineData("print(f.Attribute<ColumnAttribute>()?.Name ?? f.Name)", null, null)]
    [InlineData("ColumnAttribute? c = f.Attribute<WideAttribute>()\n        print(c == null)", null, null)]
    [InlineData("print(f.Attribute<ColumnAttribute>().Name)", ErrorIds.NullableUnchecked, null)]
    [InlineData("print(f.Attribute<ColumnAttribute>()?.Missing == null)", ErrorIds.UnknownName, null)]
    [InlineData("print(f.Attribute<User>() == null)", ErrorIds.TypeMismatch, "`User` is no attribute: one is a `data` type that derives from `Attribute` (D25, D6)")]
    [InlineData("print(f.Attribute<Nothing>() == null)", ErrorIds.UnknownName, "no type named `Nothing` is visible here (V10)")]
    [InlineData("print(f.Attribute() == null)", ErrorIds.Syntax, "`f.Attribute` takes the type of one attribute and no value, `f.Attribute<KeyAttribute>()` (T33, D25)")]
    [InlineData("print(f.Attribute<ColumnAttribute>(1) == null)", ErrorIds.Syntax, "`f.Attribute` takes the type of one attribute and no value, `f.Attribute<KeyAttribute>()` (T33, D25)")]
    [InlineData("match f.Attribute<ColumnAttribute>() {\n            ColumnAttribute c => print(c.Name)\n            null => print(f.Name)\n        }", null, null)]
    [InlineData("match f.Attribute<ColumnAttribute>() {\n            ColumnAttribute c => print(c.Name)\n        }", ErrorIds.MatchNotExhaustive, null)]
    public void The_attribute_of_a_field_is_a_value_of_its_type_or_null(string body, string? id, string? text)
    {
        var program = Columns.Replace("@", body);
        Assert.Equal(id is null ? [] : [(id, 9)], Errors(program));
        if (text is not null)
        {
            Assert.Equal(text, ErrorText(program));
        }
    }

    [Fact]
    public void Two_attributes_of_the_type_asked_for_give_no_one_value()
    {
        // T33, D25: as C#'s `GetCustomAttribute` throws for two
        var program = Columns.Replace("[Wide(\"name\")] string Name", "[Wide(\"name\")] [Column(\"n\")] string Name").Replace("@", "print(f.Attribute<ColumnAttribute>() == null)");
        Assert.Equal([(ErrorIds.TypeMismatch, 9)], Errors(program));
        Assert.Equal("the field `Name` has `[Wide]` and `[Column]`, each a `ColumnAttribute`, and `f.Attribute` gives one: name the type of one of them (T33, D25)", ErrorText(program));
        Clean(program.Replace("f.Attribute<ColumnAttribute>()", "f.Attribute<WideAttribute>()"));
    }

    [Theory]
    [InlineData("f.Attribute<ColumnAttribute>() == null", 1)]
    [InlineData("null != f.Attribute<ColumnAttribute>()", 2)]
    [InlineData("f.Attribute<ColumnAttribute>()?.Width == null", 2)]
    [InlineData("(f.Attribute<ColumnAttribute>()?.Width ?? 0) > 3", 1)]
    [InlineData("(f.Attribute<ColumnAttribute>()?.Name ?? f.Name) == \"id\"", 1)]
    [InlineData("(f.Attribute<ColumnAttribute>()?.As ?? Weight.Bold) == Weight.Plain", 2)]
    [InlineData("f.Attribute<WideAttribute>() != null && f.Has<ColumnAttribute>()", 1)]
    public void What_an_attribute_holds_is_known_while_the_program_compiles(string condition, int count)
    {
        // T33, T37: so that a package refuses a type with it, and a `match` on it reads its one arm
        var program = Columns.Replace("    for f in T.Fields {\n        @\n    }\n", "    const assert(T.Fields.Count(f => " + condition + ") == " + count + ", \"another count\")\n");
        Clean(program);
        Assert.Equal([(ErrorIds.ConstAssertFailed, 11)], Errors(program.Replace(") == " + count + ", \"", ") != " + count + ", \"")));
        var taken = Columns.Replace("void Show<T>() {", "int Half(int n) => n / 2\nvoid Show<T>(T row) {").Replace("Show<User>()", "Show(User(1, \"a\", 2))")
            .Replace("@", "match f.Attribute<ColumnAttribute>()?.Width != null {\n            true => print(Half(f.Get(row)))\n            false => print(f.Get(row))\n        }");
        Clean(taken);
        Assert.Equal([(ErrorIds.TypeMismatch, 11)], Errors(taken.Replace("?.Width != null", "?.Width == null")));
    }

    [Theory]
    [InlineData("[DataId(Number: 1)] int Id, [DataId(\"name\", 2)] string Name, [DataId(\"age\")] int Age, bool On", null, null)]
    [InlineData("[DataId(Number: 536870911)] int Id, string Name", null, null)]
    [InlineData("[DataId(\"1\")] int Id, [DataId(Number: 1)] string Name", null, null)]
    [InlineData("[DataId(Number: 1)] int Id,\n[DataId(\"name\", 1)] string Name", 9, "`Name` has the number 1 that `Id` of `User` has (D26)")]
    [InlineData("[DataId(\"a\", 1)] int Id,\n[DataId(\"a\", 2)] string Name", 9, "`Name` has the name \"a\" that `Id` of `User` has (D26)")]
    [InlineData("[DataId(Number: 7)] int Id", 8, "`Id` has the number 7 that `Key` of `User` has (D26)")]
    [InlineData("[DataId(\"key\")] int Id", 8, "`Id` has the name \"key\" that `Key` of `User` has (D26)")]
    [InlineData("[DataId] int Id", 8, "`[DataId]` before `Id` says nothing: it gives the field a name, a number or both, `[DataId(\"Id\", 1)]` (D26)")]
    [InlineData("[DataId()] int Id", 8, "`[DataId]` before `Id` says nothing: it gives the field a name, a number or both, `[DataId(\"Id\", 1)]` (D26)")]
    [InlineData("[DataId(Number: 0)] int Id", 8, "the number 0 of `Id` is none of a field's, which are 1 to 536870911 (D26)")]
    [InlineData("[DataId(Number: -1)] int Id", 8, "the number -1 of `Id` is none of a field's, which are 1 to 536870911 (D26)")]
    [InlineData("[DataId(Number: 536870911 + 1)] int Id", 8, "the number 536870912 of `Id` is none of a field's, which are 1 to 536870911 (D26)")]
    [InlineData("[DataId(Number: 1)] int Id,\n[Stored(Number: 1)] string Name", 9, "`Name` has the number 1 that `Id` of `User` has (D26)")]
    public void The_names_and_numbers_of_a_types_fields_are_each_ones_own(string fields, int? line, string? text)
    {
        // D26, D7: those of the base among them
        var program = "data StoredAttribute : DataIdAttribute\ndata Row([DataId(\"key\", 7)] int Key)\n\n\n\n\n\ndata User(" + fields + ") : Row\n\nprint(1)";
        Assert.Equal(line is null ? [] : [(ErrorIds.DataId, line.Value)], Errors(program));
        if (text is not null)
        {
            Assert.Equal(text, ErrorText(program));
        }
    }

    [Fact]
    public void An_attribute_before_a_class_s_field_or_a_parameter_is_refused()
    {
        foreach (var place in new[] { "class Box([Key] int id) { }", "void Show([Key] int id) => print(id)", "class Box { [Key] int id = 1 }" })
        {
            Assert.Equal([(ErrorIds.Syntax, 8)], Errors(Marked + place));
            Assert.Equal("expected a type, found `[`: an attribute stands only before a field in the parentheses of a `data` type (D25)", ErrorText(Marked + place));
        }

        Assert.Equal([(ErrorIds.Redeclared, 1)], Errors("data Attribute(int X)\n\nprint(1)"));
    }

    [Fact]
    public void A_question_to_a_field_is_a_constant_of_its_pass_which_a_match_narrows_by()
    {
        // D25, T33: the text of a `match`'s arm is checked in the passes that take it, that of an `if`'s branch in every one
        const string whole = Marked + "int Half(int n) => n / 2\n\n";
        const string match = whole + "void Show<T>(T row) {\n    for f in T.Fields {\n        match f.Has<KeyAttribute>() {\n            true => print(Half(f.Get(row)))\n            false => print(f.Get(row))\n        }\n    }\n}\n\nShow(User(1, \"Ann\"))";
        Clean(match);
        Clean(match.Replace("f.Has<KeyAttribute>()", "f.Is<int>()"));
        Clean(match.Replace("f.Has<KeyAttribute>()", "(f.Has<Attribute>())"));
        Clean(match.Replace("false =>", "else =>"));
        Clean(match.Replace("[Key] int Id", "[Shown] int Id"));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(match.Replace("f.Has<KeyAttribute>()", "f.Is<string>()")));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(match.Replace("[Key] int Id, string Name", "int Id, [Key] string Name")));
        Assert.Equal("the `match` has no arm for `false`: write one, or `else` (O8, C9)", ErrorText(match.Replace("            false => print(f.Get(row))\n", "")));
        Assert.Equal("the `match` has no arm for `true`: write one, or `else` (O8, C9)", ErrorText(match.Replace("            true => print(Half(f.Get(row)))\n", "")));
        Assert.Equal([(ErrorIds.TypeMismatch, 13)], Errors(whole + "void Show<T>(T row) {\n    for f in T.Fields {\n        if f.Has<KeyAttribute>() {\n            print(Half(f.Get(row)))\n        }\n    }\n}\n\nShow(User(1, \"Ann\"))"));
    }

    [Theory]
    [InlineData("f.Has<KeyAttribute>()", "true =>", "7 =>")]
    [InlineData("f.Has<KeyAttribute>()", "false =>", "\"a\" =>")]
    [InlineData("f.Is<int>()", "true =>", "7 =>")]
    public void A_match_on_a_question_to_a_field_with_a_wrong_arm_has_the_error_of_the_arm_alone(string question, string arm, string wrong)
    {
        // E1: the arm that names no case may be the one that the pass looks for
        var match = Marked + "void Show<T>(T row) {\n    for f in T.Fields {\n        match " + question + " {\n            true => print(1)\n            false => print(2)\n        }\n    }\n}\n\nShow(User(1, \"Ann\"))";
        Clean(match);
        Assert.Equal([(ErrorIds.TypeMismatch, arm == "true =>" ? 11 : 12)], Errors(match.Replace(arm, wrong)));
    }

    [Fact]
    public void A_match_on_the_kind_of_a_type_with_a_wrong_arm_has_the_error_of_the_arm_alone()
    {
        // E1: without that arm the copy for `string` has none and is `kind-not-read`
        var kinds = "int Of<T>(T x) => match T.Kind {\n    TypeKind.Int => 1\n    7 => 2\n}\n\nprint(Of(\"a\"))";
        Assert.Equal([(ErrorIds.TypeMismatch, 3)], Errors(kinds));
        Assert.Equal([(ErrorIds.KindNotRead, 5)], Errors(kinds.Replace("    7 => 2\n", "")));
    }

    [Theory]
    [InlineData("match T.Kind {\n    TypeKind.Data => 1\n    else => 2\n}", ErrorIds.DefaultNotConstant, true)]
    [InlineData("KindOf<T>()", ErrorIds.DefaultNotConstant, false)]
    [InlineData("T.Fields.Count(f => f.Is<int>())", null, true)]
    public void A_default_that_depends_on_a_type_is_refused_where_it_is_declared(string value, string? id, bool notSupported)
    {
        // F12: so no copy of the function has an error in a default that its declaration does not have
        var program = "int KindOf<T>() => 1\n\nint Of<T>(T value, int n = " + value + ") => n\n\nprint(1)";
        var read = Read(program);
        Assert.All(read, d => Assert.Equal(3, d.Line));
        Assert.Equal(notSupported, read.Any(d => d.IsNotSupported));
        Assert.Equal(id is null ? [] : [id], read.Where(d => d.IsError).Select(d => d.Id));
        Clean(program.Replace("int n = " + value, "int n = 4"));
    }

    [Theory]
    [InlineData("f.Has<KeyAttribute>(1)", ErrorIds.Syntax, "`f.Has` takes the type of one attribute and no value, `f.Has<KeyAttribute>()` (T33, D25)")]
    [InlineData("f.Has()", ErrorIds.Syntax, "`f.Has` takes the type of one attribute and no value, `f.Has<KeyAttribute>()` (T33, D25)")]
    [InlineData("f.Is<int, int>()", ErrorIds.Syntax, "`f.Is` takes one type and no value, `f.Is<int>()` (T33)")]
    [InlineData("f.Has<User>()", ErrorIds.TypeMismatch, "`User` is no attribute: one is a `data` type that derives from `Attribute` (D25, D6)")]
    [InlineData("f.Has<Nothing>()", ErrorIds.UnknownName, "no type named `Nothing` is visible here (V10)")]
    public void A_question_to_a_field_takes_one_type(string question, string id, string text)
    {
        var program = Marked + "void Show<T>() {\n    for f in T.Fields {\n        print(" + question + ")\n    }\n}\n\nShow<User>()";
        Assert.Equal([(id, 10)], Errors(program));
        Assert.Equal(text, ErrorText(program));
    }

    [Fact]
    public void The_count_of_T_Fields_is_a_constant_of_the_copy()
    {
        // T33, T37: what a package refuses a type with, at the call that names it
        const string one = Marked + "data Note(string Text)\ndata Pair([Key] int A, [Shown] int B)\n\nvoid Need<T>() {\n    const assert(T.Fields.Count(f => f.Has<KeyAttribute>()) == 1, \"{T} has {T.Fields.Count(f => f.Has<KeyAttribute>())} keys\")\n}\n\nNeed<User>()";
        Clean(one);
        Assert.Equal([(ErrorIds.ConstAssertFailed, 15)], Errors(one.Replace("Need<User>", "Need<Note>")));
        Assert.Equal("`Need<Note>`: Note has 0 keys (the `const assert` in `Need`, T37)", ErrorText(one.Replace("Need<User>", "Need<Note>")));
        Assert.Equal("`Need<Pair>`: Pair has 2 keys (the `const assert` in `Need`, T37)", ErrorText(one.Replace("Need<User>", "Need<Pair>")));
        Assert.Equal([(ErrorIds.KindNotRead, 15)], Errors(one.Replace("Need<User>", "Need<int>")));
        Clean(one.Replace("f => f.Has<KeyAttribute>()", "f => f.Name == \"Id\" && f.Is<int>()"));

        const string count = Marked + "int Of<T>(int n) => T.Fields.Count(f => f.Is<int>())\n\nprint(Of<User>(1))";
        Clean(count.Replace("int n", "").Replace("(1)", "()"));
        Assert.Equal([(ErrorIds.Syntax, 8)], Errors(count.Replace("(f => f.Is<int>())", "()")));
        Assert.Equal([(ErrorIds.TypeMismatch, 8)], Errors(count.Replace("f.Is<int>()", "1")));
        Assert.Equal(["8: a condition of `T.Fields.Count` that the build does not know while the program compiles (T33)"], NotSupported(count.Replace("f.Is<int>()", "n == 1")));
    }
}
