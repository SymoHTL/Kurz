using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// T33 with issue K1190: the type of the one field with an attribute, <c>V.FieldType&lt;KeyAttribute&gt;</c>, a <c>static</c> method of a generic
/// <c>data</c> type, and the types that a program writes with one, <c>Table.Uses.Count(t => ...)</c>, each program checked as a build checks it.
/// </summary>
public sealed class FieldTypeTests
{
    /// <summary>The types of the tests; what a test adds starts at line 22.</summary>
    private const string Types = """
        data Ref<V>(V.FieldType<KeyAttribute> Key) {
            pub static Ref<V> To(V.FieldType<KeyAttribute> id) => Ref<V>(id)
            pub static Ref<V> To(V row) {
                for f in V.Fields {
                    match f.Has<KeyAttribute>() {
                        true => return Ref<V>(f.Get(row))
                        false => { }
                    }
                }
                throw "no key"
            }
            pub static string Named() => "ref"
        }
        data KeyAttribute : Attribute
        data FirstKeyAttribute : KeyAttribute
        data User([Key] int Id, string Name)
        data Place([FirstKey] string Code)
        data Note(string Text)
        data Both([Key] int One, [Key] int Other)
        ann = User(1, "ann")
        print(ann)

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

    [Theory]
    [InlineData("int key = Ref.To(ann).Key\nprint(key)")]
    [InlineData("int key = Ref.To<User>(2).Key\nprint(key)")]
    [InlineData("string key = Ref.To<Place>(\"Graz\").Key\nprint(key)")] // an attribute that derives from the one asked for
    [InlineData("Ref<User> ref = Ref<User>(3)\nprint(ref.Key + 1)")]
    [InlineData("data Order(Ref<User> Buyer, Ref<Place>? At)\norder = Order(Ref.To(ann), null)\nprint(order.At?.Key ?? \"\")\nprint(order.Buyer.Key + 1)")]
    [InlineData("List<Ref<User>> all = [Ref.To(ann)]\nprint(all[0].Key + 1)")]
    [InlineData("V.FieldType<KeyAttribute> KeyOf<V>(Ref<V> ref) => ref.Key\nprint(KeyOf(Ref.To(ann)) + 1)")]
    [InlineData("bool Same<V>(V.FieldType<KeyAttribute> a, Ref<V> b) => a == b.Key\nprint(Same(1, Ref.To(ann)))")]
    [InlineData("data Pair<V>(Ref<V> One, V.FieldType<KeyAttribute> Two)\nprint(Pair<User>(Ref.To(ann), 2).Two + 1)")]
    [InlineData("data Far<V>(V.FieldType<KeyAttribute> Key)\ndata Row([Key] Far<User> Id)\nint n = Far<Row>(Far<User>(4)).Key.Key\nprint(n)")]
    // the type of a field of a type that is itself one, in a text, in a function that hands it on and in a method
    [InlineData("data Trip([Key] Place To)\ndata Stay<V>(Ref<V.FieldType<KeyAttribute>> At)\nprint(Stay<Trip>(Ref.To<Place>(\"Graz\")))")]
    [InlineData("data Trip([Key] Place To)\nV.FieldType<KeyAttribute> KeyOf<V>(Ref<V> ref) => ref.Key\nW.FieldType<KeyAttribute> Same<W>(W row, W.FieldType<KeyAttribute> key) => key\nstring Deep<W>(Ref<W.FieldType<KeyAttribute>> ref, W row) {\n    f = () => KeyOf(ref)\n    return \"{f()} {[ref].Count}\"\n}\nprint(Deep(Ref.To<Place>(\"Graz\"), Trip(Place(\"Wien\"))))\nprint(Same(Trip(Place(\"Wien\")), Place(\"Graz\")).Code)")]
    [InlineData("data Trip([Key] Place To)\ndata Stay<V>(Ref<V.FieldType<KeyAttribute>> At) {\n    pub bool Is(Ref<V.FieldType<KeyAttribute>> other) => At.Key == other.Key\n}\nprint(Stay<Trip>(Ref.To<Place>(\"Graz\")).Is(Ref.To<Place>(\"Wien\")))")]
    [InlineData("data Far<V>(V.FieldType<KeyAttribute> Key) {\n    static Far<V> To(V.FieldType<KeyAttribute> id) => Far<V>(id)\n    pub static Far<V> To(V row) => To(row.Id)\n}\nprint(Far.To<User>(ann).Key)")] // T19: named alone, `To` takes the type parameters of the type
    // a type that holds itself with two larger ones, more than anybody can ask
    [InlineData("data Grown<V>(V.FieldType<KeyAttribute> Key, List<Grown<Held<V>>> One, List<Grown<Kept<V>>> Two)\ndata Held<V>([Key] V Id)\ndata Kept<V>([Key] V Id)\nint Never(Grown<User>? g) => 1\nprint(Never(null))")]
    public void The_type_of_the_field_with_the_attribute_is_that_of_the_type_argument(string program) => Assert.Empty(Read(Types + program + "\n"));

    [Theory]
    [InlineData("print(Ref.To<User>(\"ann\"))", ErrorIds.ArgumentMismatch, 22, "")]
    [InlineData("print(Ref<User>.Of(1))", ErrorIds.UnknownName, 22, "`Ref<User>` has no member `Of` (V10)")]
    [InlineData("data Far<V>(V.FieldType<KeyAttribute> Key) {\n    pub static Far<V> To(V.FieldType<KeyAttribute> id) => Far<V>(id)\n}\nprint(Far.To<User>(\"ann\"))", ErrorIds.TypeMismatch, 25, "a `string` where an `int` is required (T1)")]
    [InlineData("data Far<V>(V.FieldType<KeyAttribute> Key) {\n    static Far<V> To(V.FieldType<KeyAttribute> id) => Far<V>(id)\n    pub static Far<V> To(V row) => To<V>(row.Id)\n}\nprint(Far.To<User>(ann).Key)", ErrorIds.ArgumentMismatch, 24, "")] // and a call gives it none
    [InlineData("string key = Ref.To(ann).Key\nprint(key)", ErrorIds.TypeMismatch, 22, "")]
    [InlineData("bool Same<V>(V a, V.FieldType<KeyAttribute> b) => true\nprint(Same(ann, \"1\"))", ErrorIds.TypeMismatch, 23, "")] // the argument gives `V` nothing, and is held to its key's type
    [InlineData("data Order(Ref<Note> At)", ErrorIds.TypeMismatch, 22, "`Note` has no field with `[Key]`, whose type `Ref<Note>` takes (T33, D25)")]
    [InlineData("data Order(Ref<Both> At)", ErrorIds.TypeMismatch, 22, "`Both` has 2 fields with `[Key]`, and `Ref<Both>` takes the type of the one that has it (T33, D25)")]
    [InlineData("data Order(List<Ref<int>?> At)", ErrorIds.KindNotRead, 22, "`int` has no fields, and `Ref<int>` takes the type of the field of a `data` type with `[Key]` (T33, D25)")]
    [InlineData("print(Ref<Note>(1))", ErrorIds.TypeMismatch, 22, "`Note` has no field with `[Key]`, whose type `Ref<Note>` takes (T33, D25)")]
    [InlineData("print(Ref.To(Note(\"a\")))", ErrorIds.TypeMismatch, 22, "`Ref<Note>.To`: `Note` has no field with `[Key]`, whose type `Ref<Note>` takes (T33, D25)")]
    [InlineData("print(Ref.To(5))", ErrorIds.KindNotRead, 22, "`Ref<int>.To`: `int` has no fields, and `Ref<int>` takes the type of the field of a `data` type with `[Key]` (T33, D25)")]
    [InlineData("Ref<V>? None<V>(V row) => null\nprint(None(5) == null)", ErrorIds.KindNotRead, 23, "`None<int>`: `int` has no fields, and `Ref<int>` takes the type of the field of a `data` type with `[Key]` (T33, D25)")]
    [InlineData("bool None<V>(V row) {\n    Ref<V>? none = null\n    return none == null\n}\nprint(None(5))", ErrorIds.KindNotRead, 26, "`None<int>`: `int` has no fields, and `Ref<int>` takes the type of the field of a `data` type with `[Key]` (T33, D25)")]
    [InlineData("bool None<V>(V row) {\n    Ref<V>? none = null\n    return none == null\n}\nbool Over<W>(W row) => None(row)\nprint(Over(5))", ErrorIds.KindNotRead, 27, "`Over<int>`: `int` has no fields, and `Ref<int>` takes the type of the field of a `data` type with `[Key]` (T33, D25)")] // a copy inside of a copy
    [InlineData("data Pair<V>(Ref<V> One)\ndata Order(Pair<Note> Two)", ErrorIds.TypeMismatch, 23, "`Note` has no field with `[Key]`, whose type `Ref<Note>` takes (T33, D25)")]
    [InlineData("data Far<V>(V.FieldType<User> Key)", ErrorIds.TypeMismatch, 22, "`User` is no attribute: one is a `data` type that derives from `Attribute` (D25, D6)")]
    [InlineData("data Far<V>(V.FieldType Key)", ErrorIds.Syntax, 22, "`V.FieldType` takes the type of one attribute, `V.FieldType<KeyAttribute>` (T33, D25)")]
    [InlineData("print(Ref.To<User, int>(1))", ErrorIds.ArgumentMismatch, 22, "")]
    [InlineData("print(Ref.Named())", ErrorIds.CannotInfer, 22, "")] // nothing gives `V`
    [InlineData("print(User.FieldType<KeyAttribute>.Name)", ErrorIds.Syntax, 22, "expected an expression, found `.`")]
    [InlineData("data Three([Key] Two Id)\ndata Two([Key] Note Id)\ndata Chain<V>(V.FieldType<KeyAttribute> Key, List<Chain<V.FieldType<KeyAttribute>>> Rest)\ndata Held(Chain<Three> C)", ErrorIds.TypeMismatch, 25, "`Note` has no field with `[Key]`, whose type `Chain<Note>` takes (T33, D25)")] // the third of them
    [InlineData("data Turned<A, B, C>(A.FieldType<KeyAttribute> Key, List<Turned<B, C, A>> Rest)\ndata Held(Turned<User, Place, Note> T)", ErrorIds.TypeMismatch, 23, "`Note` has no field with `[Key]`, whose type `Turned<Note, User, Place>` takes (T33, D25)")]
    [InlineData("data Outer<V>(Ref<V.FieldType<KeyAttribute>> R)\ndata Held(Outer<Note> O)", ErrorIds.TypeMismatch, 23, "`Note` has no field with `[Key]`, whose type `Outer<Note>` takes (T33, D25)")]
    public void A_type_without_one_such_field_is_an_error_where_the_type_is_written_or_made(string program, string id, int line, string text)
    {
        var error = Assert.Single(Read(Types + program + "\n"));
        Assert.Equal((id, line), (error.Id, error.Line));
        if (text.Length > 0)
        {
            Assert.Equal(text, error.Message);
        }
    }

    [Theory]
    [InlineData("data Own([Key] Ref<Own> Id)", 22, "the type of `Ref<Own>.Key` needs itself: it is the type of the field of `Own` with `[Key]`, which holds `Ref<Own>` (T33, D25)")]
    [InlineData("data One([Key] Ref<Two> Id)\ndata Two([Key] int Id, string Name)\ndata Three([Key] Ref<One> Id)", 0, null)]
    [InlineData("data Held(Ref<Own>? Up)\ndata Own([Key] Held Id)", 22, "the type of `Ref<Own>.Key` needs itself: it is the type of the field of `Own` with `[Key]`, which holds `Ref<Own>` (T33, D25)")]
    public void A_key_that_holds_a_reference_to_its_own_row_is_an_error(string program, int line, string? text) =>
        Assert.Equal(text is null ? [] : [(ErrorIds.TypeMismatch, line, text)], Read(Types + program + "\n").Select(d => (d.Id, d.Line, d.Message)));

    [Theory]
    [InlineData("data One([Key] Ref<Two> Id)\ndata Two([Key] Ref<One> Id)\ndata Held(Ref<One> A, Ref<Two> B)\nprint(Held)")] // two keys that are references to each other
    [InlineData("data Node<T>([Key] Ref<Node<List<T>>> Id)\ndata Held(Ref<Node<int>> At)")] // a larger type each time
    public void A_circle_of_keys_is_said_once(string program)
    {
        var error = Read(Types + program + "\n").First(d => d.Id == ErrorIds.TypeMismatch);
        Assert.InRange(error.Line, 22, 23);
        Assert.Contains("needs itself", error.Message, StringComparison.Ordinal);
        Assert.Single(Read(Types + program.Replace("\nprint(Held)", "") + "\n"));
    }

    [Theory]
    [InlineData("class Box {\n    pub int N = 1\n}\ndata Crate([Key] int Id, Box Of)\nactor Reader {\n    pub int KeyOf(Ref<Crate> at) => at.Key\n}\nr = spawn Reader()\nprint(r.KeyOf(Ref.To<Crate>(1)))")] // a reference holds the key, and nothing else of the row
    [InlineData("print(Ref.To(ann))\nprint(\"{Ref.To<Place>(\"Graz\")}\")")]
    [InlineData("class Box {\n    pub int N = 1\n}\ndata Crate([Key] int Id, Box Of)\nprint(Ref.To<Crate>(1))\nmut at = Map<Ref<Crate>, string>()\nat[Ref.To<Crate>(1)] = \"Graz\"\nprint(at.Count)")]
    [InlineData("data Loud([Key] int Id, () => int Of)\nprint(Ref.To<Loud>(1))\nprint(Ref.To<Loud>(1) == Ref.To<Loud>(2))")]
    [InlineData("mut at = Map<Ref<User>, string>()\nat[Ref.To(ann)] = \"Graz\"\nprint(at.Count)")]
    public void A_value_holds_what_the_field_holds_and_nothing_else_of_the_type_argument(string program) => Assert.Empty(Read(Types + program + "\n"));

    [Theory]
    [InlineData("class Box<V> {\n    Ref<V>? held = null\n}", "23: `Ref<V>` in the generic class `Box`, whose text is checked once for all its types (T33, T19)")]
    [InlineData("actor Box<V: Crosses> {\n    Ref<V>? held = null\n    pub bool None() => held == null\n}", "23: `Ref<V>` in the generic actor `Box`, whose text is checked once for all its types (T33, T19)")]
    [InlineData("print(Ref<User>.To(1))", "22: `Ref<User>.To(...)`, a `static` method called with the type arguments of its type before the name: they stand behind it, `Ref.To<User>(...)` (D16, T19)")]
    [InlineData("data Order([Key] int Id, Ref<User> Buyer)\nbool Never() => false\nint Falls<T>(T row) => Ref.Uses.Count(r => Never())\nprint(Falls(1))", "24: a condition of `Ref.Uses.Count` that the build does not know while the program compiles (T33)")]
    [InlineData("data Far<V>(int N) {\n    pub static K Of<K>(K key) => key\n}", "23: a `static` method with type parameters of its own, of a generic data type (D16, K7, T19)")]
    [InlineData("User.FieldType<KeyAttribute> key = 1\nprint(key)", "22: a dotted name as a type, `User.FieldType`, but `f.Type` of a loop over `T.Fields` or `T.Cases`, and `T.Item`, `T.Key`, `T.Value`, `T.Inner` and `T.FieldType<A>` of a type parameter (T33)")]
    [InlineData("print(Ref.Uses.Count(t => true))", "22: `Ref.Uses` outside of a function with type parameters (T33)")]
    [InlineData("int Falls<T>(T row) => Crashed.Uses.Count(c => true)\nprint(Falls(1))", "22: the uses of `Crashed`, a type of another package (T33)")]
    public void What_the_build_does_not_read_is_said_so(string program, string text)
    {
        var one = Assert.Single(Read(Types + program + "\n"));
        Assert.False(one.IsError);
        Assert.Equal(text, $"{one.Line}: {one.Message}");
    }

    /// <summary>Four tables, two of whose rows hold a reference to a <c>User</c>; <paramref name="condition"/> stands for the types <c>V</c> and <c>t</c>.</summary>
    private static List<Diagnostic> Counted(string condition, string holds, string more = "") => Read($$"""
        {{Types}}data Table<K, V>(string At)
        data Order([Key] long Number, Ref<User> Buyer)
        data Seat([Key] int Id, Ref<User>? Of)
        data Shop(Table<int, User> Users, Table<long, Order> Orders, Table<int, Seat> Seats, Table<string, Place> Places)
        {{more}}
        void Held<V>(V row) {
            const assert({{condition}}, "it does not hold")
        }
        Held({{holds}})

        """);

    [Theory]
    [InlineData("Table.Uses.Count(t => true) == 4", "ann", true)]
    [InlineData("Table.Uses.Count(t => t.K.Kind == TypeKind.Int) == 2", "ann", true)]
    [InlineData("Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<Ref<V>>() || f.Is<Ref<V>?>()) > 0) == 2", "ann", true)]
    [InlineData("Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<Ref<V>>()) > 0) == 1", "ann", true)]
    [InlineData("Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<Ref<V>>() || f.Is<Ref<V>?>()) > 0) > 0", "Place(\"Graz\")", false)]
    [InlineData("Table.Uses.Count(t => t.V.Fields.Count(f => f.Is<t.K>()) > 0) == 4", "ann", true)]
    public void The_uses_of_a_generic_type_are_counted_with_their_type_arguments(string condition, string holds, bool isTrue) =>
        Assert.Equal(isTrue ? [] : [ErrorIds.ConstAssertFailed], Counted(condition, holds).Select(d => d.Id));

    [Theory]
    [InlineData("data Other(Table<int, User> Users)", 4)] // the same type a second time
    [InlineData("data Other(Table<long, User> Users)", 5)]
    [InlineData("data Shelf<V>(Table<long, V> Rows)", 4)] // no type argument is known here
    [InlineData("data Shelf<V>(Table<long, V> Rows)\ndata Shelves(Shelf<User> One, Shelf<Place> Two)", 6)]
    [InlineData("class Other {\n    Table<long, User>? users = null\n    pub bool None => users == null\n}", 4)] // no field of a `data` type
    [InlineData("data Node<T>(T Value, Node<List<T>>? Next)\ndata Deep(Node<Table<long, User>> First)", 5)] // a type that holds itself with a larger one each time
    public void A_use_is_a_type_that_a_field_of_a_data_type_of_the_program_writes(string more, int count) =>
        Assert.Empty(Counted($"Table.Uses.Count(t => true) == {count}", "ann", more));

    [Theory]
    [InlineData("V.Fields.Count(f => f.Has<KeyAttribute>()) > 0", "ann", null)]
    [InlineData("V.Fields.Count(f => f.Has<KeyAttribute>()) > 0", "Note(\"a\")", null)]
    [InlineData("V.Fields.Count(f => f.Has<KeyAttribute>()) > 1", "ann", ErrorIds.TypeMismatch)]
    [InlineData("V.Fields.Count(f => f.Has<KeyAttribute>()) > 1 || V.Fields.Count(f => f.Is<string>()) == 1", "ann", null)]
    [InlineData("V.Kind == TypeKind.Data", "ann", ErrorIds.TypeMismatch)] // a condition over a kind alone reads both arms: only `match V.Kind` itself narrows
    public void A_match_on_a_condition_over_the_fields_of_a_type_reads_its_one_arm(string condition, string row, string? id) =>
        Assert.Equal(
            id is null ? [] : [id], // `Noted` takes a `Note` alone, so an arm read for a `User` is an error
            Read(Types + $"void Noted(Note n) => print(n)\nvoid Tell<V>(V row) {{\n    match {condition} {{\n        true => print(row)\n        false => Noted(row)\n    }}\n}}\nTell({row})\n").Select(d => d.Id));

    [Theory]
    [InlineData("Table.Uses.Count(t => t == t) == 4", "`t` is a type written with `Table`, and stands only before the name of a type parameter of it, `t.K`, `t.V` (T33)")]
    [InlineData("Table.Uses.Count(t => t.W.Kind == TypeKind.Int) == 4", "`t` is a type written with `Table`, and stands only before the name of a type parameter of it, `t.K`, `t.V` (T33)")]
    [InlineData("Table.Uses.Count() == 4", "`Table.Uses` stands in `Table.Uses.Count(t => ...)` alone, with one lambda of one parameter with no type, whose body is a condition (T33)")]
    public void Any_other_form_of_a_count_of_the_uses_is_an_error(string condition, string text)
    {
        var error = Assert.Single(Counted(condition, "ann"));
        Assert.Equal((ErrorIds.Syntax, text), (error.Id, error.Message));
    }

    [Theory]
    [InlineData("Shelf.Uses.Count(t => 5)", ErrorIds.TypeMismatch)]
    [InlineData("Table.Uses.Count(t => 5)", ErrorIds.TypeMismatch)]
    [InlineData("Shelf.Uses.Count(t => none > 5)", ErrorIds.UnknownName)]
    [InlineData("Table.Uses.Count(t => none > 5)", ErrorIds.UnknownName)]
    [InlineData("Shelf.Uses.Count(t => t.V.Kind == TypeKind.Int || t.V.Fields.Count(f => f.Is<V>()) > 0)", null)] // no field of the program has the type
    [InlineData("Shelf.Uses.Count(t => true)", null)]
    [InlineData("Table.Uses.Count(row => true)", ErrorIds.Redeclared)]
    [InlineData("Table.Uses.Count(t => Table.Uses.Count(t => t.K.Kind == TypeKind.Int) > 0)", ErrorIds.Redeclared)]
    [InlineData("Table.Uses.Count(t => Ref.Uses.Count(r => r.V.Kind == TypeKind.Data) > 0 && t.K.Kind == TypeKind.Int)", null)]
    public void A_condition_of_a_count_of_the_uses_is_read_where_no_field_has_the_type_too_and_a_mistake_in_it_is_said_once(string count, string? id) =>
        Assert.Equal(id is null ? [] : [(id, 28)], Counted($"{count} >= 0", "ann", "data Shelf<V>(V Of)").Select(d => (d.Id, d.Line)));

    [Fact]
    public void A_static_method_of_a_generic_data_type_and_one_of_a_value_with_the_same_parameters_are_two_of_one_name() =>
        Assert.Equal(
            [(ErrorIds.DuplicateFunction, 24)],
            Read(Types + "data Far<V>(V Of) {\n    pub static int Count(V row) => 1\n    pub int Count(V row) => 2\n}\n").Select(d => (d.Id, d.Line)));
}
