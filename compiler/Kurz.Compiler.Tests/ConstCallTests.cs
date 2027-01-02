using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// T37: the functions a <c>const assert</c>, the condition of a case (O12) and a count over a type's fields (T33) call while the program compiles: that
/// what runs there gives what the program gives when it runs, and what each thing that cannot run there says.
/// </summary>
public sealed class ConstCallTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>
    /// Functions of no parameter, each a use of what the build evaluates, whose result reads alike as the hole of a <c>const assert</c> and as
    /// what the program prints.
    /// </summary>
    internal const string Functions = """
        enum Plan { Free = 1, Pro = 5 }
        enum Side { Left, Right }
        flags Marks { New, Sold, Kept }

        int Sum(List<int> of) {
            mut sum = 0
            for n in of {
                sum += n
            }

            return sum
        }

        long Power(long of, int to) => to == 0 ? 1 : of * Power(of, to - 1)
        int Digit(char c) => int.Parse("{c}") else { ParseError => -1 }
        T Later<T>(T first, T second, bool take = true) => take ? second : first
        List<T> Twin<T>(T value) => [value, value]
        void Twice(mut int n) {
            n = n * 2
        }

        void Fill(mut List<int> xs, int count) {
            while xs.Count < count {
                xs.Add(xs.Count * xs.Count)
            }
        }

        int? Place(List<string> of, string wanted) {
            for i in 0..<of.Count {
                if of[i] == wanted {
                    return i
                }
            }

            return null
        }

        class Ways {
            pub static int Of(int a, int b = 2) => a * 10 + b
        }

        int A0() => Sum([1, 2, 3]) + Sum([])
        long A1() => Power(3, 39)
        string A2() => "{Twin(Later(1, 2))} {Twin(Later("a", "b", false))}"
        int A3() {
            mut n = 3
            Twice(mut n)
            Twice(mut n)
            return n
        }

        List<int> A4() {
            mut xs = [7]
            Fill(mut xs, 5)
            xs[1] += 40
            xs[2] = xs[1] / 4
            xs.Insert(0, -1)
            last = xs.RemoveAt(xs.Count - 1)
            xs.Reverse()
            xs.AddRange([last, last])
            return xs
        }

        string A5() => "{Place(["a", "b"], "b")} {Place(["a", "b"], "c")} {Place([], "") ?? -1}"
        int A6() => Ways.Of(1) + Ways.Of(b: 5, a: 7)
        string A7() {
            mut text = ""
            for c in "aé€😀Z".Chars {
                text = "{c}{text}"
            }

            return text
        }

        List<byte> A8() {
            mut bytes = List<byte>()
            for b in "é€".Bytes {
                bytes.Add(b)
            }

            return bytes
        }

        string A9() => "{"aé€😀Z".Bytes.Count} {"aé€😀Z".Chars.Count} {"aé€😀Z".Chars[3]} {"aé€".Bytes[1]} {"aé€".Substring(1, 2)}"
        string B0() => "{"Straße İSTANBUL ΟΔΟΣ ΣΑΣ. ŉ".ToLower()}|{"straße ŉ ǆ ﬃ".ToUpper()}|{"ÀaZ".ToLowerAscii()}|{"àaZ".ToUpperAscii()}"
        string B1() => "[{" \u2003x \n".Trim()}] [{" \u2003x ".TrimAscii()}] [{"--a-".Trim('-')}] [{"  a ".TrimStart()}] [{"  a ".TrimEnd()}] [{"aab".TrimStart('a')}]"
        string B2() => "{"a,b,,c".Split(",")} {"abc".Split("")} {"".Split(",")} {"a--b".Split("--")} {"a b".Split(' ')}"
        string B3() => "{"banana".Replace("an", "AN")} {"banana".Replace("", "x")} {"banana".Replace("a", "")} {"a.b".Replace('.', '/')}"
        string B4() => "{"banana".IndexOf("nan")} {"éb".IndexOf("b")} {"abc".IndexOf("x")} {"abc".Contains('b')} {"abc".StartsWith("ab")} {"abc".EndsWith('c')} {"abc".Contains("")}"
        string B5() => "{string.Join(", ", ["a", "b", "c"])} {string.Join('-', [1, 2, 3])} [{string.Join("x", List<string>())}]"
        string B6() => "{[1, 2, 3].Contains(2)} {[1, 2, 3].IndexOf(3)} {["a"].IndexOf("b")} {[1, 2, 3, 2, 3].IndexOf([2, 3])} {[1, 2] == [1, 2]} {[1] == [2]} {[[1], [2]]}"
        string B7() {
            mut text = ""
            for i in 1..3 {
                outer: for j in 0..<10 {
                    if j == 1 {
                        continue
                    }

                    for k in 0..j {
                        if k == 2 {
                            break outer
                        }
                    }

                    text = "{text}{i}{j} "
                }
            }

            return text.TrimEnd()
        }

        int B8() {
            mut n = 27
            mut steps = 0
            found = loop {
                if n == 1 {
                    break steps
                }

                n = n % 2 == 0 ? n / 2 : 3 * n + 1
                steps += 1
            }

            return found
        }

        string Kind((int | string)? of) => match of {
            int n => "int {n + 1}"
            string s => "string {s.Bytes.Count}"
            null => "null"
        }

        string B9() => "{Kind(41)} {Kind("abc")} {Kind(null)}"
        string Name(Plan p) {
            match p {
                Plan.Free => return "free"
                Plan.Pro => return "pro"
            }
        }

        string C0() => "{Name(Plan.Pro)} {Plan.Pro} {Plan.Pro.Number} {Side.Left == Side.Right} {Marks.New | Marks.Kept} {~Marks.New} {Marked(Marks.New | Marks.Kept)}"
        string Marked(Marks set) => "{set.Has(Marks.New)} {set.Has(Marks.Sold)} {set.Has(Marks.New | Marks.Sold)} {set.Has(Marks.None)} {set.Number} {(set | Marks.Sold).Has(~Marks.None)}"
        string C1() {
            byte low = 250
            mut byte held = low
            held +%= 10
            short small = -32768
            uint u = 4000000000
            long wide = int.MaxValue
            return "{held} {low + 10} {-small} {u + 1} {wide + 1} {int(u / 2)} {ulong.MaxValue} {~low} {1 << 31} {-7 / 2} {-7 % 2} {-8 >> 1}"
        }

        string C2() => "{int.MaxValue +% 1} {byte(200) +% byte(100)} {long.MinValue -% 1} {uint(5) -% uint(6)}"
        string C3() {
            xs = [1, 2, 3, 4, 5]
            return "{xs[1..3]} {xs[1..<3]} {xs[3..]} {xs[..1]} {xs[5..]} {xs[2..<2]}"
        }

        int First(List<int> xs) {
            for x in xs {
                match x {
                    0 => continue
                    1 => return 100
                    else => return x
                }
            }

            return -1
        }

        string C4() => "{First([0, 0, 7])} {First([0, 1, 7])} {First([0])}"
        string C5() => "{'é'} {'a' < 'b'} {"a" < "b"} {"b" <= "a"} {true != false} {!true}"
        string C6() {
            int? none = null
            int? some = 4
            mut text = "{none} {some} {none == null} {some == 4} {none ?? 9}"
            if some != null {
                text = "{text} {some * 2}"
            }

            return text
        }

        string C7() {
            List<string>? names = ["x"]
            long? wide = 5
            return "{(names ?? []).Count} {wide} {(wide ?? 0) + int.MaxValue}"
        }

        """;

    /// <summary>The names of the functions above that take nothing, in the order of their declarations.</summary>
    internal static readonly List<string> Names = [.. Functions.Split('\n').Select(l => l.Split("() ")[0]).Where(l => l.EndsWith(')') is false && l.Contains(' ') && IsName(l[(l.LastIndexOf(' ') + 1)..])).Select(l => l[(l.LastIndexOf(' ') + 1)..])];

    private static bool IsName(string text) => text.Length == 2 && char.IsAsciiLetterUpper(text[0]) && char.IsAsciiDigit(text[1]);

    private static List<Diagnostic> Said(string program)
    {
        var diagnostics = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("test.kz", program), diagnostics);
        if (!diagnostics.HasErrors)
        {
            Checker.Check(tree, diagnostics, [], CorpusTests.StdChecker.Value);
        }

        return [.. diagnostics.Sorted];
    }

    private static string Lines(string program) => string.Join('|', Said(program).Select(d => $"{d.Line} {(d.IsError ? d.Id : string.Empty)}: {d.Message}"));

    [Fact]
    public void What_runs_while_the_program_compiles_gives_what_the_program_gives()
    {
        Assert.True(Names.Count >= 28, string.Join(' ', Names)); // the floor of the comparison
        var asked = Said(Functions + string.Concat(Names.Select(n => $"const assert({n}() != {n}(), \"{n} {{{n}()}}\")\n")));
        var compiled = asked.Select(d => d.Message).ToList();
        var text = Functions + string.Concat(Names.Select(n => $"print(\"{n} {{{n}()}} (T37)\")\n"));
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "const-calls"));
        Assert.Equal((0, string.Empty), (code, error));
        Assert.Equal(output, compiled);
    }

    internal const string Kept = """
        bool Small(int n) => n < 10
        int Loud(int n) {
            if n > 5 {
                print(n)
            }

            return n
        }

        int Count(int n) => n == 0 ? 0 : 1 + Count(n - 1)
        int Rounds(int n) {
            mut i = 0
            while i < n {
                i += 1
            }

            return i
        }

        class Held { pub static List<int> State = [1] }
        int OfState() => Held.State.Count
        int Item(List<int> xs, int at) => xs[at]
        int Part(int a, int b) => a / b
        data Point(int X)
        int Px(int n) => Point(n).X
        int Thrown(int | string of) {
            match of {
                int n => return n
                string s => throw s
            }
        }

        string Long(int n) {
            mut text = "0123456789abcdef"
            for i in 0..<n {
                text = "{text}{text}"
            }

            return text
        }

        """;

    /// <summary>A line behind the functions above, and what each compiler says of the program: the line, the id and the text, which for a construct that is not
    /// evaluated has no id.</summary>
    internal static readonly (string Program, string Expected)[] Rows =
    [
        ("const assert(Small(3), \"x\")", ""),
        ("const assert(Small(30), \"{30} is not small\")", "41 const-assert-failed: 30 is not small (T37)"),
        ("const assert(Loud(5) == 5, \"x\")", ""), // a `print` on a branch that is not taken
        ("const assert(Loud(6) == 6, \"x\")", "41 const-assert-failed: a condition of a `const assert` runs `print(n)` in `Loud` at line 4, which has no result while the program compiles (T37)"),
        ("const assert(Count(127) == 127, \"x\")", ""),
        ("const assert(Count(128) == 128, \"x\")", "41 const-assert-failed: a condition of a `const assert` takes more than 128 calls inside one another, the last of `Count`, in `Count` at line 10 while the program compiles (T37)"),
        ("const assert(Rounds(300000) == 300000, \"x\")", ""),
        ("const assert(Rounds(600000) == 600000, \"x\")", "41 const-assert-failed: a condition of a `const assert` takes more than 1000000 steps in `Rounds` at line 14 while the program compiles (T37)"),
        ("const assert(Long(40) == \"\", \"x\")", "41 const-assert-failed: a condition of a `const assert` takes more than 1000000 steps in `Long` at line 36 while the program compiles (T37)"),
        ("const assert(OfState() == 1, \"x\")", "41 : `Held.State` in `OfState` at line 21, which a condition of a `const assert` runs: the build does not evaluate it while the program compiles (T37)"),
        ("const assert(Item([1, 2], 2) == 1, \"x\")", "41 const-assert-failed: a condition of a `const assert` ends with `index-out-of-range` in `Item` at line 22 (T37)"),
        ("const assert(Part(1, 0) == 1, \"x\")", "41 const-assert-failed: a condition of a `const assert` ends with `divide-by-zero` in `Part` at line 23 (T37)"),
        ("const assert(Part(int.MinValue, 1) - 1 < 0, \"x\")", "41 const-assert-failed: a condition of a `const assert` ends with `overflow` (T37)"),
        ("const assert(Px(1) == 1, \"x\")", "41 : `Point(n).X` in `Px` at line 25, which a condition of a `const assert` runs: the build does not evaluate it while the program compiles (T37)"),
        ("held = 3\nconst assert(Small(held), \"x\")", "42 const-assert-failed: the value of `held` is not known while the program compiles, in a condition of a `const assert` (T37)"),
        ("const assert(true, \"{Loud(6)}\")", "41 const-assert-failed: a hole of the text of a `const assert` runs `print(n)` in `Loud` at line 4, which has no result while the program compiles (T37)"),
        ("T First<T>(List<T> xs) => xs[0]\nconst assert(First<int>([]) == 1, \"x\")", "42 const-assert-failed: a condition of a `const assert` ends with `index-out-of-range` in `First<int>` at line 41 (T37)"),
        ("void Deep<T>() {\n    const assert(Item([1], T.Fields.Count(f => true)) == 1, \"x\")\n}\nvoid Out<T>() => Deep<T>()\nOut<Point>()", // at the call outside every copy
            "45 const-assert-failed: `Out<Point>`: a condition of a `const assert` in `Deep<Point>` ends with `index-out-of-range` in `Item` at line 22 (T37)"),
        ("data Word([DataId(Name: \"w\")] int N, int M)\nbool Same(string? a, string b) => (a ?? \"-\") == b\nvoid Named<T>() {\n    const assert(T.Fields.Count(f => Same(f.Attribute<DataIdAttribute>()?.Name, \"w\")) == 1, \"x\")\n    const assert(T.Fields.Count(f => Same(f.Attribute<DataIdAttribute>()?.Name, \"-\")) == 2, \"y\")\n}\nNamed<Word>()", // what an attribute holds
            "47 const-assert-failed: `Named<Word>`: y (the `const assert` in `Named`, T37)"),
        ("flags Uses { Old, New, Kept }\ndata UseAttribute(Uses Of) : Attribute\ndata Word([Use(Uses.New | Uses.Old)] int N, int M)\nvoid Used<T>() {\n    const assert(T.Fields.Count(f => (f.Attribute<UseAttribute>()?.Of ?? Uses.Kept) == (Uses.Old | Uses.New)) == 1, \"x\")\n    const assert(false, \"{T.Fields.Count(f => f.Attribute<UseAttribute>()?.Of == Uses.New)}{T.Fields.Count(f => f.Attribute<UseAttribute>()?.Of != null)}\")\n}\nUsed<Word>()",
            "48 const-assert-failed: `Used<Word>`: 01 (the `const assert` in `Used`, T37)"),
        ("const assert(Environment.Args().Count == 1, \"x\")", "41 const-assert-failed: a condition of a `const assert` runs `Environment.Args()`, which has no result while the program compiles (T37)"),
        ("const assert(Thrown(1) == 1, \"x\")", ""), // a `throw` in an arm that is not taken
        ("const assert(Thrown(\"no\") == 1, \"x\")", "41 const-assert-failed: a condition of a `const assert` ends with a `throw` in `Thrown` at line 29 (T37)"),
        ("bool There() => File.Exists(\"a\") else { IoError => false }\nconst assert(There(), \"x\")",
            "42 : an `else` after a call in `There` at line 41, which a condition of a `const assert` runs: the build does not evaluate it while the program compiles (T37)"),
        ("void Wide<T>() {\n    const assert(T.Cases.Count(c => Small(c.Name.Bytes.Count)) == 1, \"x\")\n}\nWide<int | string>()",
            "44 const-assert-failed: `Wide<int | string>`: x (the `const assert` in `Wide`, T37)"),
        ("void Deeper<T>() {\n    const assert(Item([1], T.Cases.Count(c => true)) == 1, \"x\")\n}\nvoid Around<T>() => Deeper<T>()\nAround<int | string>()",
            "45 const-assert-failed: `Around<int | string>`: a condition of a `const assert` in `Deeper<int | string>` ends with `index-out-of-range` in `Item` at line 22 (T37)"),
        // N9: a question to a type runs nothing in the program, so that what a test showed of a field stays shown behind it
        ("class Holder {\n    pub mut string? Name = \"a\"\n}\nbool Use<T>(T row, Holder h) => h.Name != null && T.Fields.Count(f => Small(f.Name.Bytes.Count)) == 1 && h.Name.Bytes.Count > 0\nprint(Use(Point(1), Holder()))", ""),
    ];

    [Fact]
    public void What_cannot_run_while_the_program_compiles_is_named() =>
        Assert.Equal(Rows.Select(r => $"{r.Program}: {r.Expected}"), Rows.Select(r => $"{r.Program}: {Lines(Kept + r.Program)}"));

    [Fact]
    public void A_function_with_an_error_of_its_own_draws_no_second_one()
    {
        // E1; the call stands before the function, so that its body is read before its turn, and once
        Assert.Equal("4 unknown-name: no `nope` is visible here (V10)", Lines("void Need() {\n    const assert(Bad(1) == 1, \"x\")\n}\nint Bad(int n) => n + nope\nNeed()\n"));
        Assert.Equal("4 unknown-name: no `nope` is visible here (V10)", Lines("int Bad<T>(T n) {\n    const assert(Worse() == 1, \"x\")\n    return 1 }\nint Worse() => nope\nprint(Bad(1))\n"));
    }

    [Fact]
    public void A_function_whose_body_holds_the_const_assert_that_calls_it_is_named()
    {
        const string ring = "int Ring(int n) {\n    const assert(Ring(1) == 1, \"x\")\n    return n\n}\nprint(Ring(1))\n";
        Assert.Equal("2 const-assert-failed: a condition of a `const assert` runs `Ring`, whose body holds the code that asks, which has no result while the program compiles (T37)", Lines(ring));
    }

    [Fact]
    public void Generic_code_reads_the_names_of_a_types_fields_with_a_function()
    {
        const string Keys = """
            data User(int Id, string UserId, string Name)
            data Twice(int UserId, string User_Id)

            string Plain(string name) {
                mut text = ""
                for c in name.ToLowerAscii().Chars {
                    if c != '_' {
                        text = "{text}{c}"
                    }
                }

                return text
            }

            bool Named<T>() => T.Fields.Count(f => Plain(f.Name).EndsWith("name")) > 0

            void Keys<T>() {
                for f in T.Fields {
                    const assert(T.Fields.Count(g => Plain(g.Name) == Plain(f.Name)) == 1, "two fields of `{T}` have the key `{Plain(f.Name)}`")
                }
            }

            Keys<User>()

            """;
        Assert.Equal(string.Empty, Lines(Keys));
        Assert.Equal("24 const-assert-failed: `Keys<Twice>`: two fields of `Twice` have the key `userid` (the `const assert` in `Keys`, T37)", Lines(Keys + "Keys<Twice>()\n"));
        Assert.Equal(string.Empty, Lines(Keys + "const assert(Named<User>() && !Named<Twice>(), \"x\")\n")); // a function that reads its type runs as its copy
    }

    [Fact]
    public void A_count_inside_the_function_of_another_has_a_parameter_of_its_own()
    {
        // the body of `Strings` is read in the middle of `All`'s count, whose parameter it does not see (V9)
        const string Uses = """
            data Table<V>(V Row)
            data Shop(Table<int> A, Table<string> B)

            int All<X>() => Table.Uses.Count(t => Strings<X>() == 1)
            int Strings<X>() => Table.Uses.Count(t => t.V.Kind == TypeKind.String)

            const assert(All<int>() == 2, "{All<int>()}")
            print(Shop(Table(1), Table("a")))

            """;
        Assert.Equal(string.Empty, Lines(Uses));
        Assert.Equal("7 const-assert-failed: 2 (T37)", Lines(Uses.Replace("All<int>() == 2", "All<int>() == 1", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("h.Name != null && T.Fields.Count(f => f.HasDefault) == 0 && h.Name.Bytes.Count > 0", "")]
    [InlineData("h.Name != null && T.Fields.Count(f => Long(f.Name) > 3) == 0 && h.Name.Bytes.Count > 0", "")]
    [InlineData("h.Name != null && Table.Uses.Count(t => t.V.Kind == TypeKind.Int) == 0 && h.Name.Bytes.Count > 0", "")]
    [InlineData("h.Name != null && Long(\"a\") == 1 && h.Name.Bytes.Count > 0", "nullable-unchecked")]
    public void A_question_to_a_type_ends_nothing_that_a_test_showed(string condition, string expected)
    {
        // N9: nothing of it runs in the program, and a call that does can set the field
        var program = $"class Holder {{\n    pub mut string? Name = \"a\"\n}}\ndata Table<V>(V Row)\ndata One(int A)\nint Long(string s) => s.Bytes.Count\n"
            + $"bool Use<T>(T row, Holder h) => {condition}\nprint(Use(One(1), Holder()))\nprint(Table(1))\n";
        Assert.Equal(expected, string.Join('|', Said(program).Select(d => d.Id)));
    }

    [Fact]
    public void The_condition_of_a_case_calls_a_function()
    {
        const string Put = """
            data Taken
            data UniqueAttribute : Attribute
            data User(int Id, [Unique] string Mail)
            data Word(string Text)

            bool Unique<T>() => T.Fields.Count(f => f.Has<UniqueAttribute>()) > 0
            bool Few(int count) => count < 2

            void | Taken when (Unique<T>() && Few(T.Fields.Count(f => true) - 1)) Put<T>(T row) {
                print("put")
            }

            Put(Word("a"))

            """;
        Assert.Equal(string.Empty, Lines(Put));
        Assert.StartsWith("14 unlisted-case: ", Lines(Put + "Put(User(1, \"a\"))\n"), StringComparison.Ordinal);
        Assert.Equal(string.Empty, Lines(Put + "Put(User(1, \"a\")) else {\n    Taken => print(\"taken\")\n}\n"));
        Assert.Equal(
            "16 const-assert-failed: `Put<Word>`: the condition of the case `Taken` in `Put<Word>` runs `print(1)` in `Few` at line 8, which has no result while the program compiles (T37)",
            Lines(Put.Replace("bool Few(int count) => count < 2", "bool Few(int count) \u007b\n    print(1)\n    return count < 2\n}", StringComparison.Ordinal).Replace("Unique<T>() && ", string.Empty, StringComparison.Ordinal)));
    }

    /// <summary>The changing fields of the checker that say nothing of where the code being read stands: what is known of the file, which every body
    /// adds to or reads, and <c>standingIn</c>, under which no code runs.</summary>
    private static readonly string[] OfTheFile =
    [
        "attributesKnown", "bodiesReadable", "builtHere", "classesOfTheFolders", "declaringStatements", "lastTag", "leftOut", "makingStarted", "namesMade", "pendingPointees",
        "queriedFolders", "readInside", "readsStd", "release", "source", "standingIn", "swapped", "tableFolders", "taken", "templatesChecked", "testedClasses", "testedVariables", "unjudgedLimits",
        "unresolvedKeys",
    ];

    [Fact]
    public void A_body_read_before_its_turn_finds_no_field_of_the_checker_that_says_where_the_code_around_stands()
    {
        // a new field that changes is named in `Checker.Aside` or stands in the list above
        var text = File.ReadAllText(Path.Combine(CorpusTests.Root, "compiler", "Kurz.Compiler", "Semantics", "Checker.Evaluate.cs"));
        var from = text.IndexOf("private void Aside(", StringComparison.Ordinal);
        var aside = text[from..text.IndexOf("\n    }", from, StringComparison.Ordinal)];
        var changing = typeof(Checker).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(f => !f.Name.StartsWith('<') && (!f.IsInitOnly || (f.FieldType.IsGenericType && f.FieldType.GetGenericTypeDefinition() == typeof(Stack<>)))).Select(f => f.Name).ToList();
        Assert.True(changing.Count > 50, string.Join(' ', changing)); // the floor of the comparison
        Assert.Equal(OfTheFile, changing.Where(name => Regex.Count(aside, $@"\b{name}\b") < 2).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_body_read_before_its_turn_leaves_the_code_around_the_call_as_it_was()
    {
        // what the checker knows of the body around the `const assert`, a variable that is not `null` and a loop, holds behind a body read in the middle of it, and
        // each function's own errors stand once, in the order of their lines
        const string Around = """
            int Use(int? n, List<string> names) {
                mut sum = 0
                if n != null {
                    for name in names {
                        const assert(Late("ab") == 2, "x")
                        sum += n
                        if sum > 10 {
                            break
                        }
                    }
                }

                return sum
            }

            int Late(string s) {
                mut count = 0
                for c in s.Chars {
                    count += 1
                }

                return count
            }

            print(Use(3, ["a"]))

            """;
        Assert.Equal(string.Empty, Lines(Around));
        Assert.Equal(
            "18 unused-variable|23 type-mismatch",
            string.Join('|', Said(Around.Replace("    mut count = 0\n", "    mut count = 0\n    left = 1\n", StringComparison.Ordinal).Replace("return count\n", "return count == 1\n", StringComparison.Ordinal))
                .Select(d => $"{d.Line} {d.Id}")));
    }
}
