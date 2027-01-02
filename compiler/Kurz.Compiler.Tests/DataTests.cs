using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The emitter's decisions on data values, unions and outcomes that no corpus case pins: the number of a type as a union's tag and
/// the tag's width (design record, section 5), a block for a data type in a relation of inheritance, copied before a write
/// (section 4, D5, D6, M4), the order of a path assignment (M4), a static of a block type (R13), the arm of a derived type over a
/// value of its base (C4), a literal arm on a union (C9), an <c>else</c> used as a statement (O5), the text of a thrown value (O7),
/// and what the emitter says `not supported` to.
/// </summary>
public sealed class DataTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private Compilation Compile(string text, params string[] grants) => Builder.Compile(SourceText.FromString("program.kz", text), grants, toolchain.Runtime, testBuild: true);

    private (int Code, IReadOnlyList<string> Output, string Error) BuildAndRun(string text, string name, params string[] grants)
    {
        var compilation = Compile(text, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name));
    }

    private static void Ran((int Code, IReadOnlyList<string> Output, string Error) run, int code, string[] lines, string error)
    {
        Assert.Equal(lines, run.Output);
        Assert.Equal((code, error), (run.Code, run.Error));
    }

    [Fact]
    public void A_tag_is_as_wide_as_the_largest_number_among_its_cases_needs()
    {
        var layout = new Layout(new IrModule(), new HashSet<string>(), []);
        KurzType type = Types.Int;
        var types = new List<KurzType>();
        for (var i = 0; i < 300; i++)
        {
            types.Add(type);
            type = new Semantics.PointerType(type); // 300 types, numbered in the order met
        }

        Assert.Equal(Enumerable.Range(0, 300), types.Select(layout.Number));
        Assert.Equal(0, layout.Number(Types.Int)); // a number, once given, stays
        Assert.Equal(8, layout.TagBits(new Semantics.UnionType([types[0], types[255]])));
        Assert.Equal(16, layout.TagBits(new Semantics.UnionType([types[0], types[256]])));
        Assert.Equal(16, layout.TagBits(new Semantics.UnionType([types[256], types[0]])));
    }

    [Fact]
    public void Two_unions_that_are_one_type_have_one_layout_whatever_the_order_of_the_cases_after_the_first()
    {
        var layout = new Layout(new IrModule(), new HashSet<string>(), []);
        var a = new Semantics.UnionType([Types.Int, Types.String, Types.Byte]);
        var b = new Semantics.UnionType([Types.Int, Types.Byte, Types.String]);
        Assert.True(Types.Same(a, b));
        Assert.Equal(layout.Ir(a), layout.Ir(b));
        Assert.Equal("{ i8, [2 x i64] }", layout.Ir(a)); // the tag, then room for the string's 16 bytes at its alignment of 8
        Assert.Equal("{ i8, [1 x i16] }", layout.Ir(new Semantics.UnionType([Types.Byte, Types.Short])));
    }

    [Fact]
    public void A_nullable_function_value_is_its_pair_and_a_nullable_union_is_laid_out_as_its_union()
    {
        // N1 (section 4, whose cost names a niche in a function value): the `null` of a function value is the pair whose code address is 0
        // (section 4, assumed: that address as the niche, as Rust's), so a `((int) => int)?` takes the function value's 16 bytes; a
        // union's nullable form keeps each case's number in its tag, so where the tags have one width the two are laid out alike, the tag,
        // then room for the string's 16 bytes
        var layout = new Layout(new IrModule(), new HashSet<string>(), []);
        var function = Types.Nullable(new Semantics.FunctionType([Types.Int], Types.Int));
        Assert.Equal("zeroinitializer", layout.Niche(function));
        Assert.Equal("%kz.fn", layout.Ir(function));
        Assert.Equal((16, 8), layout.Measure(function));
        var union = new Semantics.UnionType([Types.Int, Types.String]);
        Assert.Null(layout.Niche(Types.Nullable(union)));
        Assert.Equal("{ i8, [2 x i64] }", layout.Ir(union));
        Assert.Equal("{ i8, [2 x i64] }", layout.Ir(Types.Nullable(union)));
    }

    [Fact]
    public void Values_of_every_size_go_through_a_union_and_come_back()
    {
        const string text = """
            data Box(byte | string | long V)

            string Show(byte | string | long v) => match v {
                byte b => "byte {b}"
                string s => "string {s}"
                long n => "long {n}"
            }

            print(Show(byte(7)))
            print(Show("seven"))
            print(Show(-7000000000))
            print(Show(Box("in a field").V))
            print(Show(Box(long(8)).V))
            """;
        Ran(BuildAndRun(text, "union-sizes"), 0, ["byte 7", "string seven", "long -7000000000", "string in a field", "long 8"], "");
    }

    [Fact]
    public void A_copy_by_with_of_a_derived_value_through_its_base_keeps_its_type_and_leaves_the_original()
    {
        const string text = """
            data User(int Id)
            data Admin(int Level) : User

            User u = Admin(1, 2)
            v = u with { Id = 3 }
            print(v)
            print(u)
            """;
        Ran(BuildAndRun(text, "with-derived"), 0, ["Admin { Id = 3, Level = 2 }", "Admin { Id = 1, Level = 2 }"], "");
    }

    [Fact]
    public void An_assignment_into_a_path_through_a_block_copies_the_block_so_that_another_variable_keeps_its_value()
    {
        const string text = """
            data Base(int X)
            data Derived(int Y) : Base
            data Holder(Base B)

            mut h = Holder(Derived(1, 2))
            before = h
            h.B.X = 5
            print(h.B)
            print(before.B)
            """;
        Ran(BuildAndRun(text, "path-block"), 0, ["Derived { X = 5, Y = 2 }", "Derived { X = 1, Y = 2 }"], "");
    }

    [Fact]
    public void An_assignment_into_a_path_follows_the_path_in_the_variable_as_its_value_left_it()
    {
        // M4: the block on the path is the one the `mut` argument stored
        const string text = """
            data Base(int X)
            data Derived(int Y) : Base
            data Holder(Base B)

            int Swap(mut Holder held) {
                held = Holder(Derived(7, 8))
                return 5
            }

            mut h = Holder(Derived(1, 2))
            h.B.X = Swap(mut h)
            print(h.B)
            """;
        Ran(BuildAndRun(text, "path-order-block"), 0, ["Derived { X = 5, Y = 8 }"], "");
    }

    [Fact]
    public void A_static_of_a_type_in_a_relation_of_inheritance_is_a_block_of_the_type_of_its_value()
    {
        const string text = """
            data Base
            data Leaf : Base

            static mut Base b = Leaf

            raw {
                print(b)
                print(b == Leaf)
            }
            """;
        Ran(BuildAndRun(text, "static-block", "raw"), 0, ["Leaf", "true"], "");
    }

    [Fact]
    public void The_one_value_of_a_type_without_fields_is_a_constant_whose_count_no_holder_changes()
    {
        // D8 as compiler/README.md assumes it: the one value is a constant of the module, which nothing writes, and its count carries
        // the highest bit, held for ever, as a literal's count of bytes carries its mark (section 4); a family with a type without
        // fields tests the bit at every change of a count, so that the value is held and let go of in every place a block is
        const string text = """
            data Shape
            data Dot : Shape
            data Circle(double R) : Shape

            data Holder(Shape S, int N)

            Shape Pick(int i) {
                if i % 2 == 0 {
                    return Dot
                }

                return Circle(1.5)
            }

            mut all = List<Shape>()
            for i in 0..<1000 {
                all.Add(Dot)
                all.Add(Pick(i))
            }

            d = Dot
            mut Shape e = d
            e = Pick(3)
            e = Dot
            h = Holder(Dot, 1)
            k = h with { N = 2 }
            print(all.Count)
            print(e)
            print(k)
            """;
        Ran(BuildAndRun(text, "unit-held"), 0, ["2000", "Dot", "Holder { S = Dot, N = 2 }"], "");
        var held = Compile(text).Program!.Ir;
        Assert.Contains("{ i64 -9223372036854775808, i32 ", held, StringComparison.Ordinal);
        Assert.Contains("icmp slt i64", Release(held), StringComparison.Ordinal);

        // a family without such a type tests nothing at a change of its counts
        Assert.DoesNotContain("icmp slt i64", Release(Compile("data Link(int V, Link? Next)\n\nprint(Link(1, Link(2, null)).V)\n").Program!.Ir), StringComparison.Ordinal);
    }

    /// <summary>The body of the one helper of the program that lets go of a count of a block.</summary>
    private static string Release(string ir)
    {
        var start = ir.IndexOf("define internal void @\"release.block.", StringComparison.Ordinal);
        Assert.True(start >= 0, "no helper lets go of a count of a block");
        Assert.Equal(-1, ir.IndexOf("define internal void @\"release.block.", start + 1, StringComparison.Ordinal));
        return ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)];
    }

    [Fact]
    public void A_data_type_that_holds_a_value_of_its_own_type_is_a_block_read_and_written_as_any_value()
    {
        const string text = """
            data Leaf
            data Node(int V, Node | Leaf Next)
            data A(int X, B | Leaf B)
            data B(int Y, A | Leaf A)

            string Show(Node | Leaf n) => match n {
                Node x => "{x.V} {Show(x.Next)}"
                Leaf => "."
            }

            chain = Node(1, Node(2, Node(3, Leaf)))
            print(Show(chain))
            mut changed = chain
            changed.V = 9
            print(Show(changed))
            print(Show(chain))
            match A(1, B(2, A(3, Leaf))).B {
                B b => print(b.Y)
                Leaf => print("leaf")
            }
            """;
        Ran(BuildAndRun(text, "self-holding"), 0, ["1 2 3 .", "9 2 3 .", "1 2 3 .", "2"], "");
    }

    [Fact]
    public void An_arm_of_a_derived_type_takes_a_value_of_its_base_that_holds_it()
    {
        const string text = """
            data User(string Name)
            data Admin(int Level) : User

            void Show(User u) {
                match u {
                    Admin a => print("admin {a.Level}")
                    User x => print("user {x.Name}")
                }
            }

            Show(Admin("Ann", 2))
            Show(User("Bea"))
            print(User("Bea") == Admin("Bea", 0))
            """;
        Ran(BuildAndRun(text, "derived-arm"), 0, ["admin 2", "user Bea", "false"], "");
    }

    [Fact]
    public void A_literal_arm_on_a_union_takes_the_case_the_literal_is_read_as()
    {
        // C9: the checker reads the literal as the union's case of its kind (T8 with D9), here `long` and `byte`
        const string text = """
            long | string v = 5
            match v {
                5 => print("five")
                else => print("other")
            }
            byte | string w = 7
            match w {
                6 => print("six")
                7 => print("seven")
                else => print("other")
            }
            """;
        Ran(BuildAndRun(text, "literal-union"), 0, ["five", "seven"], "");
    }

    [Fact]
    public void An_else_used_as_a_statement_recovers_with_a_value_it_drops()
    {
        // O5: an arm recovers with a value of the success, which a statement does not keep
        const string text = """
            data NotFound

            int | NotFound Find(int id) => NotFound

            Find(1) else {
                NotFound => 0
            }
            print("done")
            """;
        Ran(BuildAndRun(text, "else-statement"), 0, ["done"], "");
    }

    /// <summary>The functions whose arm <c>else</c> holds a bare <c>throw</c>, over a union of one case beside a <c>void</c> success, of three, of three after an arm that took one, of a success with a value, and of two classes, whose values have one IR type.</summary>
    private const string ElseThrows = """
        data NotFound
        data A(int N)
        data B(string S)
        data C(int Id) {
            pub string Text() => "C #{Id}"
        }

        void | NotFound Find(int id) {
            if id == 1 {
                return NotFound
            }
        }

        void | A | B | C Pick(string w) {
            if w == "a" {
                return A(1)
            }
            if w == "b" {
                return B("got {w}")
            }
            if w == "c" {
                return C(3)
            }
        }

        int | A | B Valued(string w) {
            if w == "b" {
                return B("got {w}")
            }
            return 0
        }

        void One(int id) {
            Find(id) else {
                else => throw
            }
        }

        void Three(string w) {
            Pick(w) else {
                else => throw
            }
        }

        void AfterA(string w) {
            Pick(w) else {
                A a => print("took {a}")
                else => throw
            }
        }

        int Kept(string w) {
            v = Valued(w) else {
                else => throw
            }
            return v
        }

        class Note(string Body) {
            pub string Text() => "note {Body}"
        }

        class Memo(int Id) {
            pub string Text() => "memo {Id}"
        }

        void | Note | Memo Write(string w) {
            if w == "n" {
                return Note("got {w}")
            }
            if w == "m" {
                return Memo(4)
            }
        }

        void Classes(string w) {
            Write(w) else {
                else => throw
            }
        }
        """;

    [Theory]
    [InlineData("else-throw-one", "One(2)\nprint(\"ok\")\nOne(1)", new[] { "ok" }, 35, "NotFound")]
    [InlineData("else-throw-a", "Three(\"none\")\nprint(\"ok\")\nThree(\"a\")", new[] { "ok" }, 41, "A { N = 1 }")]
    [InlineData("else-throw-b", "Three(\"b\")", new string[0], 41, "B { S = got b }")]
    [InlineData("else-throw-c", "Three(\"c\")", new string[0], 41, "C #3")]
    [InlineData("else-throw-after-a", "AfterA(\"a\")\nAfterA(\"b\")", new[] { "took A { N = 1 }" }, 48, "B { S = got b }")]
    [InlineData("else-throw-valued", "print(Kept(\"a\"))\nprint(Kept(\"b\"))", new[] { "0" }, 54, "B { S = got b }")]
    [InlineData("else-throw-note", "Classes(\"none\")\nprint(\"ok\")\nClasses(\"n\")", new[] { "ok" }, 78, "note got n")]
    [InlineData("else-throw-memo", "Classes(\"m\")", new string[0], 78, "memo 4")]
    public void A_bare_throw_in_the_arm_else_throws_the_text_of_the_case_that_reached_it(string name, string calls, string[] lines, int line, string thrown)
    {
        // O7 with A7: a union whose success is `void` has no text, so the arm `else` over it throws the case that reached it, as the arm
        // of that case's type does (issue K612): of one case beside the success, that case's value; of more, each case by its own text, a
        // `Text()` of its own among them, and after an arm that took another case; a union whose success has a value is thrown as it is,
        // the text of its case; two classes, each by its own `Text()`, whose values clang cannot tell apart, so that only the tag tells
        // which case it is; under the allocator that makes every freed block inaccessible, with a string the run made
        var compilation = Builder.Compile(SourceText.FromString("program.kz", $"{ElseThrows}\n\n{calls}\n"), [], ListTests.Fenced, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        var expected = $"error: thrown at program.kz:{line}:\n{thrown}\n";
        Assert.True(code == 1 && output.SequenceEqual(lines) && error == expected,
            $"exit {code}, output [{string.Join(", ", output)}], error [{error}] where exit 1, output [{string.Join(", ", lines)}], error [{expected}]");
    }

    [Fact]
    public void A_thrown_data_value_and_the_case_a_bare_throw_throws_write_their_texts_below_the_error_line()
    {
        Ran(BuildAndRun("data ConfigMissing(string Path)\n\nthrow ConfigMissing(\"app.json\")\n", "throw-data"), 1, [], "error: thrown at program.kz:3:\nConfigMissing { Path = app.json }\n");
        const string bare = """
            data NotFound(int Id)

            int | NotFound Find(int id) => NotFound(id)

            value = Find(4) else {
                NotFound => throw
            }
            print(value)
            """;
        Ran(BuildAndRun(bare, "throw-bare"), 1, [], "error: thrown at program.kz:6:\nNotFound { Id = 4 }\n");
    }

    [Fact]
    public void A_thrown_instance_of_a_class_without_a_text_writes_its_class_s_name_below_the_error_line()
    {
        // O7: an instance of a class that neither declares nor inherits a `Text()`, thrown by `throw` or by a bare `throw`, has its class's
        // name below the error line: the bare name of the instance's own class, a derived one thrown as its base, and that name
        // where the instance stands in a `data` value or a list that is thrown
        const string Note = "data Missing\n\nclass Note(string Body)\n\nint | Note | Missing Find(int id) {\n    if id == 1 {\n        return Note(\"a\")\n    }\n\n    return Missing\n}\n\nv = Find(1) else {\n";
        Ran(BuildAndRun(Note + "    Note n => throw n\n    Missing => 0\n}\nprint(v)\n", "throw-class"), 1, [], "error: thrown at program.kz:14:\nNote\n");
        Ran(BuildAndRun(Note + "    Note => throw\n    Missing => 0\n}\nprint(v)\n", "throw-class-bare"), 1, [], "error: thrown at program.kz:14:\nNote\n");
        Ran(BuildAndRun(Note + "    else => throw\n}\nprint(v)\n", "throw-class-union"), 1, [], "error: thrown at program.kz:14:\nNote\n");
        const string Animals = "class Animal(string Name)\n\nclass Dog(int Legs) : Animal\n\nvoid Fail(Animal a) {\n    throw a\n}\n\n";
        Ran(BuildAndRun(Animals + "Fail(Dog(\"rex\", 4))\n", "throw-class-derived"), 1, [], "error: thrown at program.kz:6:\nDog\n");
        Ran(BuildAndRun(Animals + "Fail(Animal(\"tom\"))\n", "throw-class-base"), 1, [], "error: thrown at program.kz:6:\nAnimal\n");

        // an instance thrown as a base that has no `Text()` shows what the `Text()` of its own class gives, found when the program runs, its
        // class's own or that of a base between the two, a `virtual` one's override among them, as C#'s virtual `ToString()`; an instance
        // whose class's chain declares none keeps its name, a sibling class's `Text()` aside; an instance a thrown `data` value holds as such
        // a base takes the text by the same rule (F1), and a `Text()` without `pub` is called as one with it (F2)
        const string Texted = "class Animal(string Name)\n\nclass Dog(int Legs) : Animal {\n    pub string Text() => \"dog {Name}\"\n}\n\nvoid Fail(Animal a) {\n    throw a\n}\n\n";
        Ran(BuildAndRun(Texted + "print(Dog(\"rex\", 4))\nFail(Dog(\"rex\", 4))\n", "throw-class-derived-text"), 1, ["dog rex"], "error: thrown at program.kz:8:\ndog rex\n");
        const string Kinds = Texted + "class Puppy(int Age) : Dog\n\nclass Cat(int Lives) : Animal\n\n";
        Ran(BuildAndRun(Kinds + "Fail(Puppy(\"pip\", 4, 1))\n", "throw-class-inherited-text"), 1, [], "error: thrown at program.kz:8:\ndog pip\n");
        Ran(BuildAndRun(Kinds + "Fail(Cat(\"tom\", 9))\n", "throw-class-sibling-text"), 1, [], "error: thrown at program.kz:8:\nCat\n");
        Ran(BuildAndRun(Kinds + "Fail(Animal(\"any\"))\n", "throw-class-base-of-text"), 1, [], "error: thrown at program.kz:8:\nAnimal\n");
        Ran(BuildAndRun(Texted.Replace("pub string", "pub virtual string") + "class Puppy(int Age) : Dog {\n    pub override string Text() => \"puppy {Name}\"\n}\n\nFail(Puppy(\"pip\", 4, 1))\n", "throw-class-override-text"), 1, [], "error: thrown at program.kz:8:\npuppy pip\n");
        Ran(BuildAndRun(Texted + "data Pen(Animal Item)\n\nthrow Pen(Dog(\"rex\", 4))\n", "throw-class-held-text"), 1, [], "error: thrown at program.kz:13:\nPen { Item = dog rex }\n");
        Ran(BuildAndRun(Texted.Replace("pub string", "string") + "Fail(Dog(\"rex\", 4))\n", "throw-class-private-text"), 1, [], "error: thrown at program.kz:8:\ndog rex\n");
        Ran(BuildAndRun("class Counter(mut int Count)\ndata Box(Counter Item)\n\nthrow Box(Counter(1))\n", "throw-class-held"), 1, [], "error: thrown at program.kz:4:\nBox { Item = Counter }\n");
        Ran(BuildAndRun("class Counter(mut int Count)\n\nthrow [Counter(1), Counter(2)]\n", "throw-class-list"), 1, [], "error: thrown at program.kz:3:\n[Counter, Counter]\n");
    }

    [Fact]
    public void A_thrown_value_of_an_interface_without_a_text_writes_the_text_of_its_instance_s_class()
    {
        // O7: a value thrown as an interface that declares no `Text()` takes the text of a thrown class instance: what the `Text()` of the
        // instance's own class gives, found when the program runs, its own or a base's, else that class's name; one that a thrown `data`
        // value holds takes it by the same rule, and a `Text()` without `pub` is called as one with it (assumed: F1 and F2, read for such a
        // value)
        const string Sized = "interface Sized {\n    int Size()\n}\n\nclass Dot : Sized {\n    pub int Size() => 1\n}\n\nclass Ring(int Width) : Sized {\n    pub int Size() => Width\n    pub string Text() => \"ring {Width}\"\n}\n\nvoid Fail(Sized s) {\n    throw s\n}\n\n";
        Ran(BuildAndRun(Sized + "Fail(Ring(2))\n", "throw-face-text"), 1, [], "error: thrown at program.kz:15:\nring 2\n");
        Ran(BuildAndRun(Sized + "Fail(Dot())\n", "throw-face-name"), 1, [], "error: thrown at program.kz:15:\nDot\n");
        Ran(BuildAndRun(Sized + "class Band(int More) : Ring\n\nclass Spot : Dot\n\nFail(Band(3, 4))\n", "throw-face-inherited-text"), 1, [], "error: thrown at program.kz:15:\nring 3\n");
        Ran(BuildAndRun(Sized + "class Band(int More) : Ring\n\nclass Spot : Dot\n\nFail(Spot())\n", "throw-face-derived-name"), 1, [], "error: thrown at program.kz:15:\nSpot\n");
        Ran(BuildAndRun(Sized + "data Pen(Sized Item)\n\nthrow Pen(Ring(2))\n", "throw-face-held"), 1, [], "error: thrown at program.kz:20:\nPen { Item = ring 2 }\n");
        Ran(BuildAndRun(Sized.Replace("pub string", "string") + "Fail(Ring(2))\n", "throw-face-private-text"), 1, [], "error: thrown at program.kz:15:\nring 2\n");
    }

    [Fact]
    public void A_data_type_the_emitter_does_not_lay_out_builds_where_no_code_needs_it()
    {
        // an instance is refused at its first use; the theory below has the same type where code needs it
        Ran(BuildAndRun("data Grow<T>(T V, List<Grow<List<T>>> More)\n\nprint(1)\n", "unreached-growing"), 0, ["1"], ""); // T34: no code names an instance of it
    }

    [Theory]
    [InlineData("data User(int Id)\n\nprint(SizeOf<User>())\n", 3, "the size of a `User` (R14)")]
    [InlineData("data Node<T>(int V, Node<List<T>>? Next)\n\nm = Map<Node<int>, int>()\nprint(m)\n", 3, "a generic data type whose fields name it with ever larger type arguments, `Node<int>` (T19, T34)")] // the checker's walk of a key ends inside it (M9)
    [InlineData("data Node<T>(int V, Node<List<T>>? Next)\n\nn = Node<int>(1, null)\nprint(n == n)\n", 3, "a generic data type whose fields name it with ever larger type arguments, `Node<int>` (T19, T34)")] // and its walk of `==` (D3)
    [InlineData("data Grow<T>(T V, Grow<List<T>>? A, Grow<Map<int, T>>? B)\n\nprint(Grow<int>(1, null, null) == Grow<int>(1, null, null))\n", 3, "a generic data type whose fields name it with ever larger type arguments, `Grow<int>` (T19, T34)")] // in two ways, where a walk that follows both to its bound reads 2^24 types
    [InlineData("data Grow<T>(T V, List<Grow<List<T>>> More)\ndata Bag(Grow<int> Weight)\n\nBag Empty() => Empty()\n\nallow unused-value Empty()\n", 6, "a generic data type whose fields name it with ever larger type arguments, `Grow<int>` (T19, T34)")] // the field of the type of a call whose value nothing takes, before the walks of what lets go of it, which had no end
    [InlineData("data Grow<T>(T V, List<Grow<List<T>>> More)\ndata Fault(int N)\n\nGrow<int> | Fault Empty(int n) => n > 1 ? Fault(1) : Empty(n + 1)\n\nEmpty(1) else { Fault => return }\n", 6, "a generic data type whose fields name it with ever larger type arguments, `Grow<int>` (T19, T34)")] // and of one whose other case an `else` takes
    [InlineData("data Grow<T>(T V, List<Grow<List<T>>> More)\n\ng = Grow<int>(1, List<Grow<List<int>>>())\nprint(g.V)\n", 3, "a generic data type whose fields name it with ever larger type arguments, `Grow<int>` (T19, T34)")] // the walk of its fields has no end (issue K1088)
    [InlineData("data Pair<T>(T A, T B)\ndata Grow<T>(T V, Map<int, Grow<Pair<T>>> More)\n\ng = Grow<int>(1, Map<int, Grow<Pair<int>>>())\nprint(g.V)\n", 4, "a generic data type whose fields name it with ever larger type arguments, `Grow<int>` (T19, T34)")] // through a map and another generic type
    [InlineData("class Node<T>(T v) {\n    pub int Deep() => Node<List<T>>([v]).Deep()\n}\n\nprint(Node(1).Deep())\n", 2, "the generic class `Node`, whose members name it with ever larger type arguments (T19, T34)")] // a body the checker reads once on its text, whose copies the emitter makes
    [InlineData("data Box<T>(T Item) {\n    pub string Text() => \"<{Box([Item])}>\"\n}\n\nprint(Box(1))\n", 2, "the generic data type `Box`, whose methods name it with ever larger type arguments (D16, T19, T34)")] // a value's text runs its `Text()` with no call the checker's walk of the cycles reads (A5)
    [InlineData("class Holder<T>(T item) {\n    pub int Down(int n) => n == 0 ? 0 : Cell([item]).Up(n - 1)\n}\n\ndata Cell<T>(T Value) {\n    pub int Up(int n) => n == 0 ? 1 : Holder(Value).Down(n - 1)\n}\n\nprint(Cell(1).Up(3))\n", 2, "the generic data type `Cell`, whose methods name it with ever larger type arguments (D16, T19, T34)")] // a cycle through a generic class, whose methods that walk does not read
    [InlineData("interface Named {\n    string Name()\n}\n\ninterface Sized {\n    int Size()\n}\n\nclass Box<T>(T value) : Named, Sized {\n    pub string Name() => \"box\"\n    pub int Size() => 1\n}\n\nNamed n = Box(5)\nmatch n {\n    Sized s => print(s.Size())\n    else => print(0)\n}\n", 15, "an arm of the interface `Sized` on a value of the interface `Named`, which the generic class `Box` implements (C4, T19)")]
    [InlineData("interface Named {\n    string Name()\n}\n\nclass Box<T>(T value) : Named {\n    pub string Name() => \"box\"\n}\n\nvoid Go(Named n) {\n    throw n\n}\n\nGo(Box(1))\n", 10, "the text of a thrown value of the interface `Named`, which the generic class `Box` implements (O7, T19)")]
    public void What_the_emitter_does_not_lay_out_is_not_supported_at_its_line(string text, int line, string message)
    {
        var compilation = Compile(text);
        Assert.Null(compilation.Program);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal((line, message), (diagnostic.Line, diagnostic.Message));
        Assert.False(diagnostic.IsError);
    }

    [Fact]
    public void A_method_of_an_instance_of_a_generic_class_changes_a_mut_field_and_throws_as_the_class_declares_it()
    {
        // T19, T34: the methods of an instance, `Tank<int>`, are the class's own: `Put` changes the `mut` field, which `Get` reads back,
        // and `Check` gives its value for an argument inside the size and throws for one past it, at the throw's line (O7)
        const string text = "data Big(int N)\n\nclass Tank<T>(mut T held, int size) {\n    pub void Put(T value) {\n        held = value\n    }\n\n    pub T Get() => held\n\n"
            + "    pub int Check(int at) {\n        if at >= size {\n            throw Big(at)\n        }\n\n        return at\n    }\n}\n\n"
            + "t = Tank<int>(1, 2)\nprint(t.Get())\nt.Put(5)\nprint(t.Get())\nprint(t.Check(1))\nprint(t.Check(7))\n";
        var run = BuildAndRun(text, "instance-methods");
        Assert.Equal(["1", "5", "1"], run.Output);
        Assert.NotEqual(0, run.Code);
        Assert.Contains(":12:", run.Error, StringComparison.Ordinal);
        Assert.Contains("Big { N = 7 }", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void An_arm_of_an_interface_no_generic_class_implements_runs_beside_a_generic_class_of_the_value_s_interface()
    {
        // C4, T19: the refusal of an arm of an interface is for a generic class that implements both the value's interface and the
        // arm's, whose instances the arm would have to test (the row of `Box<T> : Named, Sized` in the theory before this test is the
        // control); `Box<T>` implements `Named` alone here, so the arm reads the plain class `Rock` and a `Box<int>` falls to `else`
        const string text = "interface Named {\n    string Name()\n}\n\ninterface Sized {\n    int Size()\n}\n\nclass Box<T>(T value) : Named {\n    pub string Name() => \"box\"\n}\n\nclass Rock : Named, Sized {\n    pub string Name() => \"rock\"\n    pub int Size() => 7\n}\n\nint Measure(Named n) => match n {\n    Sized s => s.Size()\n    else => 0\n}\n\nprint(Measure(Rock()))\nprint(Measure(Box(5)))\n";
        Ran(BuildAndRun(text, "arm-beside-generic"), 0, ["7", "0"], "");
    }

    [Fact]
    public void A_type_of_a_program_named_like_one_of_the_library_that_no_file_sees_is_another_type_in_the_module()
    {
        // W1, issue K1040: the client of HTTP and a regular expression reach types of `std/` that are not on the list, beside the program's
        // types of those names, one of each kind; the program's are printed, compared, hashed, called and let go of as its own, under
        // their plain names
        const string text = """
            class RegexDfa(mut int At) {
                pub int Next() {
                    At = At + 1
                    return At
                }
            }

            class HttpConnection {
                pub string Text() => "mine"
            }

            data HttpLines(string Text, int N)

            data HttpCall<T>(T Value, List<T> Rest)

            enum HttpSilent { One, Two }

            interface HttpHead {
                int Get()
            }

            class Two(int N) : HttpHead {
                pub int Get() => N
            }

            union HttpResponseHead(int, string)

            int Length(HttpResponseHead h) => match h {
                int n => n
                string s => s.Bytes.Count
            }

            string Tried(string text) {
                at = Uri.Parse(text) else {
                    UriError e => return "no address"
                }

                return match HttpClient().Get(at) {
                    HttpResponseMessage r => "{r.Status}"
                    IoError e => "{e.Kind}"
                    HttpError e => "{e.Kind}"
                }
            }

            print(Tried("ftp://127.0.0.1:1/"))
            print(Regex.New("a+").IsMatch("caat"))
            print(RegexDfa(4).Next())
            print(HttpConnection())
            lines = [HttpLines("a", 1)]
            print(lines)
            print(lines.Contains(HttpLines("a", 1)))
            mut kinds = Map<HttpLines, HttpSilent>()
            kinds[HttpLines("a", 1)] = HttpSilent.Two
            print(kinds[HttpLines("a", 1)] == HttpSilent.Two)
            print(HttpCall("x", ["y"]))
            HttpHead head = Two(2)
            print(head.Get())
            print(Length("abc"))
            """;
        Ran(BuildAndRun(text, "library-names"), 0, ["Unsupported", "true", "5", "mine", "[HttpLines { Text = a, N = 1 }]", "true", "true", "HttpCall { Value = x, Rest = [y] }", "2", "3"], "");
    }

    [Fact]
    public void A_generic_function_has_a_copy_for_a_type_of_the_program_and_one_for_the_library_s_of_the_same_name()
    {
        // T19, T33, W1, issue K1040: `c.Place` is a `Place` of `std/`, a string and a number, beside the program's of one string, in a function
        // the emitter copies for each type and in one that reads its type, whose copies the checker makes
        const string text = """
            interface Shown {
                string Text()
            }

            data Place(string Mine)

            string Twice<T: Shown>(T value) {
                all = [value, value]
                return "{all.Count} {all[1]}"
            }

            string Named<T>(T value) {
                mut names = List<string>()
                for f in T.Fields {
                    names.Add(f.Name)
                }

                all = [value, value]
                return "{string.Join("+", names)} {all.Contains(value)} {value}"
            }

            int Half(int n) {
                if n < 0 {
                    throw "negative"
                }
                return n / 2
            }

            string Tried(int n) => attempt {
                "{Half(n)}"
            } else {
                Crashed c => "{Twice(c.Place)}, {Named(c.Place)}"
            }

            print(Twice(Place("here")))
            print(Named(Place("here")))
            print(Tried(-1).StartsWith("2 Place \{ "))
            print(Tried(-1).Contains("+Line true Place \{ "))
            print(Tried(-1).Contains("Mine"))
            """;
        var run = BuildAndRun(text, "library-copies");
        // each `attempt` that crashed has its line in the log (U46)
        Assert.Equal(3, run.Error.Split("Kurz.Actor: ").Length - 1);
        Ran((run.Code, run.Output, RunTests.LeftOut(run.Error, ["U46"])), 0, ["2 Place { Mine = here }", "Mine true Place { Mine = here }", "true", "true", "false"], "");
    }

    [Fact]
    public void A_trace_names_a_copy_as_the_source_writes_its_type_arguments()
    {
        // W1, T35, issues K1040 and 938: the symbol of the copy for the `Place` of `std/` says whose it is, and that of the copy for a quote,
        // a backslash and the character 0 holds none of them; the trace names the types and the constants as the source does
        const string text = """
            int Of<const char C, const char D, const char E, const char F>(int n) {
                return 10 / n
            }

            T Told<T>(T value, int n) {
                print(Of<'"', '\0', '\\', '\n'>(n))
                return value
            }

            zero = 0
            string told = attempt { "{10 / zero}" } else {
                Crashed c => "{Told(c.Place, zero)}"
            }
            print(told)
            """;
        var run = Toolchain.Run(toolchain.Build(Compile(text).Program!, "trace-copies"), null); // the trace on
        Ran(
            (run.Code, run.Output, RunTests.LeftOut(run.Error, ["U46"])),
            1,
            [],
            "error: divide-by-zero at program.kz:2\n"
            + (OperatingSystem.IsLinux() ? "  at Of<'\"', '\\0', '\\\\', '\\n'> in program.kz:2\n  at Told<Place> in program.kz:6\n  at main in program.kz:12\n" : string.Empty));
    }
}
