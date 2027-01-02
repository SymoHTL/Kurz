using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y9: <c>mock X with Y</c>: where it stands and what it takes, what a test's swap reaches, the errors it gives, and the runs of
/// <c>kurz test</c> with each of its options over a program that holds one.
/// </summary>
public sealed class MockTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-mocks-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Written(string name, string text)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n"));
    }

    private (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, .. arguments], root, TimeSpan.FromMinutes(5), new Dictionary<string, string?> { ["CI"] = null, ["KURZ_TRACE"] = "0" });
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    private static (Checker Checker, List<string> Errors) Read(string program, params string[] grants)
    {
        var bag = new DiagnosticBag();
        var tree = Parser.Parse(SourceText.FromString("app.kz", program.ReplaceLineEndings("\n")), bag);
        Assert.False(bag.HasErrors, string.Join("; ", bag.Sorted));
        var checker = Checker.Check(tree, bag, grants, CorpusTests.StdChecker.Value);
        return (checker, [.. bag.Sorted.Where(d => d.Kind != DiagnosticKind.Warning).Select(d => $"{d.Line} {(d.Kind == DiagnosticKind.NotSupported ? "not supported" : d.Id)}: {d.Message}")]);
    }

    internal const string Types = """
        interface Sized { int Size() }
        class A(int n) { pub int F() => n }
        class B(int n) { pub int F() => n + 1 }
        class C(int n) { pub int F() => n + 2 }
        class Base() { pub virtual int F() => 1 }
        class Derived() : Base { pub override int F() => 2 }
        actor Act { pub int F() => 1 }
        int Use() => A(1).F()

        """;

    [Theory]
    [InlineData("test \"t\" {\n    x = Use()\n    mock A with B\n    check x == 2\n}", "12 syntax: `mock X with Y` stands in a `test` block alone, before its other statements: move this line there (Y9)")]
    [InlineData("test \"t\" {\n    if true {\n        mock A with B\n    }\n}", "12 syntax: `mock X with Y` stands in a `test` block alone")]
    [InlineData("test \"t\" {\n    f = () => {\n        mock A with B\n    }\n    f()\n}", "12 syntax: `mock X with Y` stands in a `test` block alone")]
    [InlineData("keyword swapped <int n> {\n    mock A with B\n    print(n)\n}", "11 syntax: `mock X with Y` stands in a `test` block alone")]
    [InlineData("void Go() {\n    mock A with B\n}", "11 syntax: `mock X with Y` stands in a `test` block alone")]
    [InlineData("mock A with B", "10 syntax: `mock X with Y` stands in a `test` block alone")]
    [InlineData("test \"t\" {\n    mock A with B\n    mock A with C\n    check Use() == 2\n}", "12 syntax: a second `mock` of `A` in one test, whose first stands at line 11: one type stands in for it (Y9)")]
    [InlineData("test \"t\" {\n    mock A with B\n    mock B with C\n    check Use() == 2\n}", "12 syntax: `B`, which this `mock` swaps, stands in for a type by the `mock` at line 11: name the last type in both (Y9)")]
    [InlineData("test \"t\" {\n    mock B with C\n    mock A with B\n    check Use() == 2\n}", "12 syntax: `B`, which stands in for a type here, is swapped by the `mock` at line 11: name the last type in both (Y9)")]
    [InlineData("test \"t\" {\n    mock A with A\n}", "11 syntax: `mock A with A` swaps `A` with itself (Y9)")]
    [InlineData("test \"t\" {\n    mock A with Act\n}", "11 type-mismatch: `mock` takes a class for a class and an actor for an actor, and `A` is a class and `Act` an actor (Y9)")]
    [InlineData("test \"t\" {\n    mock Sized with A\n}", "11 type-mismatch: `mock` takes a class for a class and an actor for an actor, and `Sized` is an interface and `A` a class (Y9)")]
    [InlineData("test \"t\" {\n    mock Nope with A\n}", "11 unknown-name: no type named `Nope` is visible here (V10)")]
    [InlineData("test \"t\" {\n    mock Base with A\n}", "11 not supported: a `mock` of `Base`, which a class derives from (Y9)")]
    [InlineData("test \"t\" {\n    mock Derived with A\n}", "11 not supported: a `mock` of `Derived`, a class with a base class (Y9)")]
    [InlineData("test \"t\" {\n    mock HttpClient with A\n}", "11 not supported: a `mock` of `HttpClient`, a type of `std/` (Y9)")]
    public void A_mock_stands_before_the_other_statements_of_a_test_and_swaps_one_type_for_another(string test, string error)
    {
        var (checker, errors) = Read(Types + "\n" + test + "\n", "keywords");
        Assert.StartsWith(error, Assert.Single(errors), StringComparison.Ordinal);
        Assert.Empty(checker.Swaps);
    }

    [Fact]
    public void The_same_member_is_asked_of_the_type_that_stands_in_and_each_one_that_differs_is_named_once_with_its_first_use()
    {
        const string program = """
            data Late(string Why)
            data Lost(string Why)
            class X(int n) {
                pub mut int v = 1
                pub int A(mut List<int> l) => 1
                pub int B(int k) => 1
                pub static int S(int k) => 1
                pub int P => 3
                pub X Next() => X(n + 1)
                pub int Gone(int a, string b) => 1
                pub int | Late Fewer() {
                    return 1
                }
                pub int | Late More() {
                    return 1
                }
                pub int NotUsed() => 1
            }
            class Y(int n) {
                pub mut long v = 1
                pub int A(List<int> l) => 1
                int B(int k) => 1
                pub int S(int k) => 1
                pub int P() => 3
                pub X Next() => X(n + 1)
                pub int Fewer() => 1
                pub int | Late | Lost More() {
                    return 1
                }
            }
            int Use() {
                x = X(1)
                mut l = [1]
                x.A(mut l)
                a = x.Fewer() else { Late e => 0 }
                b = x.More() else { Late e => 0 }
                return x.B(1) + X.S(1) + x.P + x.Next().v + x.Gone(1, "b") + x.B(2) + a + b
            }
            int NotReached(X x) => x.NotUsed()
            test "all" {
                mock X with Y
                check Use() == 1
            }
            """;
        Assert.Equal(
        [
            "`Y` declares `pub int A(List<int>)`, and `x.A(...)` at app.kz:34 calls `pub int A(mut List<int>)` (Y9)",
            "`Y` declares `pub int | Late | Lost More()`, and `x.More()` at app.kz:36 calls `pub int | Late More()` (Y9)",
            "`Y` declares `int B(int)`, and `x.B(...)` at app.kz:37 calls `pub int B(int)` (Y9)",
            "`Y` declares `pub int S(int)`, and `X.S(...)` at app.kz:37 calls `pub static int S(int)` (Y9)",
            "`Y` declares `pub int P()`, and `x.P` at app.kz:37 reads `pub int P` (Y9)",
            "`Y` declares `pub X Next()`, and `x.Next()` at app.kz:37 calls `pub Y Next()` (Y9)",
            "`Y` declares `long v`, and `x.Next().v` at app.kz:37 reads `int v` (Y9)",
            "`Y` has no `Gone(int, string)`, which `x.Gone(...)` at app.kz:37 calls (Y9)",
        ], Read(program).Errors.Select(e => e[(e.IndexOf(": ", StringComparison.Ordinal) + 2)..]).Order(Comparer<string>.Create((a, b) => Line(a) - Line(b))));
        Assert.All(Read(program).Errors, e => Assert.StartsWith("41 mock-mismatch: ", e, StringComparison.Ordinal));

        static int Line(string error) => int.Parse(Regex.Match(error, "app\\.kz:([0-9]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("class Fake() { pub int Get() => 2 }", "18 mock-mismatch: with `Fake` for `Db`, app.kz:4 does not build: argument-mismatch: ")] // the construction
    [InlineData("class Fake(string path) { pub int Get() => 2 }", "18 mock-mismatch: with `Fake` for `Db`, app.kz:5 does not build: type-mismatch: a `Fake` where a `Source` is required")] // the interface it is used through
    public void What_the_swap_breaks_beside_the_members_is_named_where_the_test_reaches_it_and_nowhere_else(string fake, string error)
    {
        // `NotReached` breaks in the same way in both
        var program = $$"""
            interface Source { int Get() }
            int Read(Source s) => s.Get()
            int Go() {
                d = Db("a")
                return Read(d)
            }

            class Db(string path) : Source { pub int Get() => 1 }
            {{fake}}
            int NotReached() {
                d = Db("a")
                return Read(d) + d.path.Bytes.Count
            }
            test "real" {
                check Go() == 1
            }
            test "swapped" {
                mock Db with Fake
                check Go() == 2
            }
            """;
        var errors = Read(program).Errors;
        Assert.StartsWith(error, errors[0], StringComparison.Ordinal);
        Assert.DoesNotContain(errors, e => e.Contains("app.kz:11", StringComparison.Ordinal) || e.Contains("app.kz:12", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("print(d)")]
    [InlineData("print(\"is {d}\")")]
    [InlineData("print(Row(d))")] // the text of a field
    [InlineData("print([d])")]
    public void A_type_with_no_text_stands_in_for_none_whose_text_the_code_makes(string use)
    {
        string Program(string test, string text = "") => $$"""
            interface Named { int Id() }
            class Db() : Named {
                pub int Id() => 1
                pub string Text() => "db"
            }
            class Fake() : Named {
                pub int Id() => 2
                {{text}}
            }
            data Row(Db db)
            test "t" {
                mock Db with Fake
                d = Db()
                {{test}}
            }
            """;
        Assert.StartsWith("12 mock-mismatch: with `Fake` for `Db`, app.kz:14 does not build: no-text: ", Assert.Single(Read(Program(use)).Errors), StringComparison.Ordinal);
        Assert.Empty(Read(Program(use, "pub string Text() => \"fake\"")).Errors);
        Assert.Empty(Read(Program("check d.Id() == 2")).Errors); // a text no code makes is asked of nobody
    }

    [Theory]
    [InlineData("mock Box with IntBox", "check Box(1).Get() == 2", "8 cannot-infer: ")] // the instance is not written
    [InlineData("mock Box<int> with IntBox", "check Kept(1) == 2", "8 not supported: a `mock` of `Box<int>` where the test reaches ")] // `Box<T>` in the code of `Kept<T>`
    [InlineData("mock Box<int> with IntBox", "check Box(1).Get() == 2\n    check Box(\"a\").Get() == \"a\"", null)] // another instance stays
    [InlineData("mock Box<int> with IntBox", "check Box(\"a\").Get() == \"a\"", "8 mock-unreached: ")]
    public void One_instance_of_a_generic_class_is_swapped_where_it_is_written(string mock, string use, string? error)
    {
        var program = $$"""
            class Box<T>(T v) {
                pub T Get() => v
            }
            class IntBox(int v) { pub int Get() => v + 1 }
            T Kept<T>(T v) => Box(v).Get()

            test "t" {
                {{mock}}
                {{use}}
            }
            """;
        var errors = Read(program).Errors;
        if (error is null)
        {
            Assert.Empty(errors);
            return;
        }

        Assert.StartsWith(error, Assert.Single(errors), StringComparison.Ordinal);
    }

    [Fact]
    public void What_the_swap_breaks_in_a_static_method_of_a_data_type_is_named_where_the_test_reaches_it()
    {
        // D16: the call names a function whose declaration stands in no source; taken for code no test reaches, the method would lose its body in silence
        const string program = """
            interface Source { int Get() }
            class Db() : Source { pub int Get() => 1 }
            class Fake() { pub int Get() => 2 }
            data Slot(int At) {
                pub static int Read() {
                    Source s = Db()
                    return s.Get()
                }
            }
            test "t" {
                mock Db with Fake
                check Slot.Read() == 2
            }
            """;
        Assert.StartsWith("11 mock-mismatch: with `Fake` for `Db`, app.kz:6 does not build: type-mismatch: ", Assert.Single(Read(program).Errors), StringComparison.Ordinal);
    }

    /// <summary>
    /// Two tests of one set: an error in the block of one of them is said at its <c>mock</c> alone, one in code both reach at both, and one of the
    /// same words in the block of each at each.
    /// </summary>
    [Theory]
    [InlineData("check now.Hour() == 3", "check 1 == 1", new[] { 9 })]
    [InlineData("check 1 == 1", "check now.Hour() == 3", new[] { 15 })]
    [InlineData("check now.Hour() == 3", "check now.Hour() == 3", new[] { 9, 15 })]
    [InlineData("check Given() == 3", "check Given() == 3", new[] { 9, 15 })]
    public void An_error_of_the_swap_in_the_block_of_a_test_is_said_at_the_mocks_of_that_test(string first, string second, int[] lines)
    {
        static string Now(string check) => check.Contains("now", StringComparison.Ordinal) ? "INow now = Clock()" : "print(1)";
        var program = $$"""
            interface INow { int Hour() }
            class Clock : INow { pub int Hour() => 1 }
            class Late { pub int Hour() => 3 }
            int Given() {
                INow now = Clock()
                return now.Hour()
            }
            test "one" {
                mock Clock with Late
                check Clock().Hour() == 3
                {{Now(first)}}
                {{first}}
            }
            test "two" {
                mock Clock with Late
                check Clock().Hour() == 3
                {{Now(second)}}
                {{second}}
            }
            """;
        var errors = Read(program).Errors;
        Assert.Equal(lines.Select(l => $"{l} mock-mismatch"), errors.Select(e => e.Split(':')[0]));
        Assert.All(errors, e => Assert.Contains(" does not build: type-mismatch: ", e, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("check 1 == 1")] // nothing at all
    [InlineData("check Named(null) == 0")] // the name in a type alone
    [InlineData("check Fake().Now() == 2")] // only what stands in for it, which holds one
    [InlineData("m = spawn Mail()\n    check m.Send() == 1")] // a message the actor takes and the test does not send
    public void A_type_the_test_does_not_use_is_mock_unreached(string use)
    {
        var program = $$"""
            class Clock() { pub int Now() => 1 }
            class Fake() {
                Clock real = Clock()
                pub int Now() => real.Now() + 1
            }
            int Named(Clock? c) => 0
            actor Mail {
                pub int Send() => 1
                pub int Other() => Clock().Now()
            }
            test "t" {
                mock Clock with Fake
                {{use}}
            }
            """;
        Assert.Equal(["12 mock-unreached: nothing that the test \"t\" runs reaches `Clock`, so that this `mock` swaps nothing (Y9)"], Read(program).Errors);
    }

    /// <summary>Programs whose tests all pass, each with a swap in another place of the language.</summary>
    [Theory]
    [InlineData("""
        interface Sized { int Size() }
        class Db(string path) : Sized {
            pub mut int writes = 0
            pub int Size() => 10
            pub int Rows => 3
            pub static int Max = 1
            pub void Put(string s) { writes = writes + 1 }
            pub Db Self() => this
            pub string Text() => "db"
        }
        class FakeDb(string path) : Sized {
            pub mut int writes = 0
            pub int Size() => 20
            pub int Rows => 30
            pub static int Max = 1000
            pub void Put(string s) { writes = writes + 10 }
            pub FakeDb Self() => this
            pub string Text() => "fake"
        }
        data Row(Db db, int n)
        data Fail(string why)
        union Either(Db, Fail)
        int Total(List<Sized> all) => from s in all sum s.Size()
        int Fill(Db db) {
            db.Put("a")
            f = (Db d) => d.Put("b")
            f(db)
            Db? maybe = db
            maybe?.Put("c")
            row = Row(db.Self(), 2)
            row.db.writes = row.db.writes + 1
            return db.writes + db.Rows + Db.Max
        }
        Db | Fail Find(int n) {
            if n == 0 {
                return Fail("none")
            }
            return Db("x")
        }
        int Matched(Either e) => match e {
            Db d => d.Rows
            Fail f => 0
        }
        T Same<T>(T x) => x
        int Limited<T: Db>(T x) => x.Size()
        class Node(Db d) {
            weak Db? back = d
            pub int Back() {
                b = back
                return b == null ? 0 : b.Rows
            }
        }
        test "real" {
            d = Db("p")
            check Fill(d) == 8
            check Total([d]) == 10
            check "{d}" == "db"
        }
        test "swapped" {
            mock Db with FakeDb
            d = Db("p")
            check Fill(d) == 1061
            check Total([d]) == 20
            check "{d}" == "fake"
            found = Find(1) else {
                Fail f => { return }
            }
            check found.Rows == 30
            check Matched(d) == 30
            check Same(d).Rows == 30
            check Same<Db>(d).Rows == 30
            check Limited(d) == 20
            check Node(d).Back() == 30
        }
        test "rows" (int n) rows (30), (31) {
            mock Db with FakeDb
            check n < 30 || Db("p").Rows == 30
        }
        """, "5 tests: 5 passed, 0 failed, 0 not run")] // the generated inputs of the rows' test run with its `mock` too (Y17)
    [InlineData("""
        interface Sender { int Send(string s) }
        class Clock() { pub int Now() => 1 }
        class FakeClock() { pub int Now() => 2 }
        actor Mail : Sender {
            pub int Send(string s) => Clock().Now()
        }
        actor FakeMail : Sender {
            pub int Send(string s) => 7
        }
        actor Runner {
            Mail mail = spawn Mail()
            mut int seen = 0
            pub void Tick() { seen = seen + Clock().Now() }
            pub void Go() { send Tick() }
            pub int Seen() => seen
            pub int Mailed() => mail.Send("x")
        }
        actor Cache per node {
            mut int hits = 0
            pub int Hit() {
                hits = hits + 1
                return hits
            }
        }
        actor FakeCache per node {
            pub int Hit() => 50
        }
        int Via(Sender s) => s.Send("x")
        int Apply(int n, (int) => int f) => f(n)
        int Kept() {
            r = attempt { Clock().Now() } else {
                Crashed c => -1
            }
            return r
        }
        class Bad() {
            pub int Now() {
                throw "no clock"
            }
        }
        test "real" {
            check Via(spawn Mail()) == 1
            check Cache.Hit() == 1
            check Kept() == 1
        }
        test "through an interface" {
            mock Clock with FakeClock
            check Via(spawn Mail()) == 2
        }
        test "sent" {
            mock Clock with FakeClock
            r = spawn Runner()
            r.Go()
            r.Seen()
            check r.Seen() == 2
        }
        test "in a lambda" {
            mock Clock with FakeClock
            check Apply(1, n => n + Clock().Now()) == 3
        }
        test "an actor" {
            mock Mail with FakeMail
            check spawn Runner().Mailed() == 7
        }
        test "per node" {
            mock Cache with FakeCache
            check Cache.Hit() == 50
        }
        test "crashes" {
            mock Clock with Bad
            check Kept() == -1
        }
        """, "7 tests: 7 passed, 0 failed, 0 not run")]
    [InlineData("""
        class Box<T>(T value) {
            pub T Get() => value
            pub int Kind() => 1
        }
        class IntBox(int v) {
            pub int Get() => v + 1
            pub int Kind() => 2
        }
        class Fake<T>(T value) {
            pub T Get() => value
            pub int Kind() => 3
        }
        string Use() {
            b = Box(3)
            s = Box("x")
            return "{b.Get()}{b.Kind()}{s.Get()}{s.Kind()}"
        }
        class Card(int n) { pub int Pan() => n }
        class FakeCard(int n) { pub int Pan() => n * 2 }
        class Net() { pub int Go(Card c) => c.Pan() + 1 }
        class FakeNet() { pub int Go(Card c) => c.Pan() + 100 }
        class Clock(int start) { pub int Now() => start }
        class Counting(int start) {
            Clock real = Clock(5)
            pub int Now() => real.Now() + start
        }
        data Late(string why)
        class Store() {
            pub int | Late Read() {
                return Late("real")
            }
        }
        class Memory() { pub int Read() => 5 }
        int Read() => Store().Read() else { Late l => -1 }
        test "one instance of a generic class" {
            mock Box<int> with IntBox
            check Use() == "42x1"
        }
        test "by another generic class" {
            mock Box<int> with Fake<int>
            check Use() == "33x1"
        }
        test "two" {
            mock Card with FakeCard
            mock Net with FakeNet
            check Net().Go(Card(3)) == 106
        }
        test "two the other way" {
            mock Net with FakeNet
            mock Card with FakeCard
            check Net().Go(Card(3)) == 106
        }
        test "a fake that wraps" {
            mock Clock with Counting
            check Clock(100).Now() == 105
        }
        test "fewer cases" {
            mock Store with Memory
            check Read() == 5
        }
        test "rows alone" (Card card) rows (Card(3)), (Card(4)) {
            mock Card with FakeCard
            check card.Pan() >= 6
        }
        test "none" {
            check Read() == -1
            check Clock(1).Now() == 1
        }
        """, "10 tests: 9 passed, 0 failed, 1 not run")] // a class has no generator, so that the rows run alone, each with the `mock` (Y17)
    [InlineData("""
        class Clock() { pub int Now() => 23 }
        class Fake() { pub int Now() => 8 }
        int | IoError HourOfABadLine(string file) {
            File.WriteAll(file, [byte(255), byte(10)])
            f = File.Open(file)
            for line in f.Lines() {
                print(line)
            } else {
                IoError => { return -1 }
                InvalidUtf8 => { return Clock().Now() }
            }
            return 0
        }
        int Asked(int n) requires n < Clock().Now() => n
        int Given(int n) ensures result < Clock().Now() => n
        cache hours<int, int> for 5min
        int Kept() => cached hours[1] { Clock().Now() }
        test "real" {
            hour = HourOfABadLine("real.txt") else { IoError => -2 }
            check hour == 23
            check Asked(10) == 10
            check Given(10) == 10
            check Kept() == 23
        }
        test "the arm of a loop" {
            mock Clock with Fake
            hour = HourOfABadLine("fake.txt") else { IoError => -2 }
            check hour == 8
        }
        test "a cache" {
            mock Clock with Fake
            check Kept() == 8
        }
        test "contracts" {
            mock Clock with Fake
            check Asked(7) == 7
            check Given(7) == 7
            asked = attempt { Asked(10) } else { Crashed c => -1 }
            given = attempt { Given(10) } else { Crashed c => -1 }
            check asked == -1
            check given == -1
        }
        """, "4 tests: 4 passed, 0 failed, 0 not run")]
    public void The_code_a_test_reaches_runs_with_the_type_that_stands_in(string program, string counts)
    {
        Written("a.kz", program);
        var (code, output, error) = Kurz("test", "--jobs", "3", "a.kz");
        Assert.True(code == 0 && output.EndsWith($"\n{counts}\n", StringComparison.Ordinal), output + error);
    }

    [Fact]
    public void A_swap_reaches_the_type_arguments_of_a_generic_class_and_a_field_and_a_method_no_test_reaches_refuse_none()
    {
        const string program = """
            class Box<T>(T value) { pub T Get() => value }
            interface Teller { string Tell() }
            class Clock() {
                Clock? backup = Make()
                pub int Hour() => 1
                pub int Zone() => 2
                pub Box<Clock> All() => Box<Clock>(Clock())
            }
            class Morning() {
                pub int Hour() => 8
                pub Box<Morning> All() => Box<Morning>(Morning())
            }
            class Kept<T>(T value) {
                T? first = First(value)
                pub int Hour() => Clock().Hour() + 0 * Clock().Zone()
            }
            class Wall() : Teller {
                pub int Now() => Clock().Hour()
                pub string Tell() {
                    a = Clock().Zone()
                    b = Clock().Zone()
                    return "{a} {b}"
                }
            }
            T? First<T>(T value) => value
            Clock? Make() => null
            test "real" {
                check Clock().All().Get().Hour() == 1
                check Kept(1).Hour() == 1
            }
            test "swapped" {
                mock Clock with Morning
                check Clock().All().Get().Hour() == 8
                check Wall().Now() == 8
            }

            """;
        Written("a.kz", program);
        Assert.Equal((0, "test \"real\" ... ok\ntest \"swapped\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n", ""), Kurz("test", "--seed", "1", "a.kz"));
        // the real type in the result of the one that stands in is another type
        var refused = program.Replace("pub Box<Morning> All() => Box<Morning>(Morning())", "pub Box<Clock> All() => Box<Clock>(Clock())", StringComparison.Ordinal);
        Assert.Contains("mock-mismatch: `Morning` declares `pub Box<Clock> All()`, and ", Assert.Single(Read(refused).Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void An_error_names_the_mock_whose_type_it_says_and_not_one_whose_name_stands_in_that()
    {
        const string named = "interface Table { int Rows() }\nclass Clock() { pub int Hour() => 1 }\nclass Store() : Table { pub int Rows() => 1 }\nclass Fake() { pub int Hour() => 8 }\nclass FakeStore() { pub int Rows() => 2 }\n"
            + "int Of(Table t) => t.Rows()\nint Use() => Clock().Hour() + Of(Store())\ntest \"t\" {\n    mock Clock with Fake\n    mock Store with FakeStore\n    check Use() == 8\n}\n";
        Assert.StartsWith("10 mock-mismatch: with `FakeStore` for `Store`, ", Assert.Single(Read(named).Errors), StringComparison.Ordinal);

        // the error of a constructor names no type: the mock is the one whose type is made there
        const string made = "class Clock() { pub int Hour() => 1 }\nclass Store() { pub int Rows() => 1 }\nclass Fake() { pub int Hour() => 8 }\nclass FakeStore(int n) { pub int Rows() => n }\n"
            + "int Use() => Clock().Hour() + Rows()\nint Rows() => Store().Rows()\ntest \"t\" {\n    mock Clock with Fake\n    mock Store with FakeStore\n    check Use() == 8\n}\n";
        Assert.StartsWith("9 mock-mismatch: with `FakeStore` for `Store`, ", Assert.Single(Read(made).Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void A_property_and_a_field_of_another_type_are_named_with_both_types()
    {
        const string program = "class Clock() {\n    pub int Hour => 1\n}\nclass Fake() {\n    pub string Hour = \"8\"\n}\ntest \"t\" {\n    mock Clock with Fake\n    check Clock().Hour == 1\n}\n";
        var error = Assert.Single(Read(program).Errors);
        Assert.Contains("`Fake` declares `string Hour`, and ", error, StringComparison.Ordinal);
        Assert.Contains("`int Hour`", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_type_parameter_of_the_name_that_stands_in_is_refused_where_it_is_declared()
    {
        // V9: it would hide the type that stands in, in the copy of the code that the test reaches
        const string program = "class Clock() { pub int Hour() => 1 }\nclass Fake() { pub int Hour() => 8 }\nint Of<Fake>(Fake f) => Clock().Hour()\ntest \"t\" {\n    mock Clock with Fake\n    check Of(1) == 8\n}\n";
        Assert.StartsWith("3 redeclared: the type parameter `Fake` has the name of a type ", Assert.Single(Read(program).Errors), StringComparison.Ordinal);

        // and one of the name of a type argument of it, at any depth
        const string argument = "class Clock() { pub int Hour() => 1 }\ndata Morning(int H)\nclass Fixed<T>() { pub int Hour() => 8 }\nint Of<Morning>(Morning m) => Clock().Hour()\ntest \"t\" {\n    mock Clock with Fixed<List<Morning>>\n    check Of(1) == 8\n}\n";
        Assert.StartsWith("4 redeclared: the type parameter `Morning` has the name of a type ", Assert.Single(Read(argument).Errors), StringComparison.Ordinal);
        Assert.Empty(Read(argument.Replace("<Morning>(Morning m)", "<M>(M m)", StringComparison.Ordinal)).Errors);
    }

    /// <summary>A program in which <c>Db</c> has what <c>Fake</c> has not, in every place code can stand in that the test does not reach.</summary>
    internal const string Unreached = """
        interface Named { string Name() }
        class Db(string path) {
            pub int Size() => path.Bytes.Count
            pub int Rows() => 3
        }
        class Fake(string p) { pub int Rows() => 30 }
        class Real(string s) : Named {
            pub string Name() => Db(s).path
            pub Real() : this(Db("z").path) {
                print(Db("y").path)
            }
            pub int Other() {
                return Db("a").Size()
            }
        }
        class Held(int n) {
            mut int size = Db("abc").Size()
            pub int Get() => size + n
        }
        data Pair(int a) {
            int b = Db("abc").Size()
            pub int Sum() => Db("abc").Size()
        }
        data Begun(int n)
        per run Begun start = Begun(Db("x").Size())
        int Never(Db db) => db.path.Bytes.Count + db.Size()
        actor Boss {
            pub int Ask() => Db("q").Size()
        }
        int Rows() => Made().Rows()
        Db Made() => Db("m")
        x = Db("top").Size()
        print(x + Never(Db("k")))
        test "real" {
            check Rows() == 3
            check start.n == 1
            check Real("s").Name() == "s"
        }
        test "swapped" {
            mock Db with Fake
            check Rows() == 30
        }

        """;

    [Fact]
    public void Code_the_test_does_not_reach_refuses_no_swap_and_the_program_runs_as_without_the_mock()
    {
        Written("a.kz", Unreached);
        Assert.Equal((0, "test \"real\" ... ok\ntest \"swapped\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n", ""), Kurz("test", "--seed", "1", "a.kz"));
        Assert.Equal((0, "5\n", ""), Kurz("run", "a.kz"));
    }

    [Fact]
    public void A_name_a_use_of_a_keyword_declares_is_reached_by_its_read_and_a_use_in_the_test_is_swapped()
    {
        const string program = """
            class Clock() {
                pub int Now() => 1
                pub int More() => 1
            }
            class Fake() { pub int Now() => 2 }
            keyword ticks <name out> {
                out = Clock().Now()
            }
            keyword mores <name out> {
                out = Clock().More()
            }
            keyword twice <int n> {
                print(Clock().Now() * n)
            }
            keyword thrice <int n> {
                print(Clock().More() * n)
            }
            keyword asked <Clock c> {
                c.Now()
            }
            ticks first
            mores second
            int Never() {
                thrice 3
                return 1
            }
            test "real" {
                check first + second + Never() == 3
            }
            test "read" {
                mock Clock with Fake
                check first == 2
            }
            test "used" {
                mock Clock with Fake
                twice 3
                check (asked Clock()) == 2
            }
            """;
        var (checker, errors) = Read(program, "keywords");
        Assert.True(errors.Count == 0, string.Join("; ", errors));
        Assert.Equal(["read", "used"], Assert.Single(checker.Swaps).Tests.Select(t => t.Name!).Order(StringComparer.Ordinal));
        Assert.Contains("`Fake` has no `More()`", Assert.Single(Read(program.Replace("check first == 2", "check second == 2", StringComparison.Ordinal), "keywords").Errors), StringComparison.Ordinal);
        Assert.Contains("mock-unreached", Assert.Single(Read(program.Replace("check first == 2", "check 2 == 2", StringComparison.Ordinal), "keywords").Errors), StringComparison.Ordinal);
    }

    internal const string Options = """
        class Clock() { pub int Now() => 1 }
        class Fake() { pub int Now() => 2 }
        class Off() { pub int Now() => 5 }
        int Tick() => Clock().Now()
        data Base(int n)
        per run Base base = Base(Tick())

        test "one" {
            check snapshot(Tick(), "1")
        }

        test "two" {
            mock Clock with Fake
            check snapshot(Tick(), "2")
            check base.n == 1
            print("said")
        }

        test "three" skip "off" {
            mock Clock with Off
            check snapshot(Tick(), "7")
        }

        test "four" tags slow {
            mock Clock with Fake
            check snapshot(Tick())
        }

        """;

    [Theory]
    [InlineData("--jobs", "1")]
    [InlineData("--jobs", "4")]
    [InlineData("--release")]
    [InlineData("--allocator", "counted")]
    [InlineData("--allocator", "fenced")]
    public void Each_test_keeps_its_place_its_snapshots_and_the_values_of_the_run(params string[] options)
    {
        Written("a.kz", Options);
        var (code, output, _) = Kurz(["test", "--seed", "3", .. options, "a.kz"]);
        Assert.Equal(1, code);
        Assert.StartsWith("test \"one\" ... ok\ntest \"two\" ... ok\n    said\ntest \"three\" ... skipped (off)\ntest \"four\" ... FAILED (seed 3)\n    check-failed \"snapshot(Tick()): no stored text\" at a.kz:26\n    new:    \"2\"\n", output, StringComparison.Ordinal);
        Assert.EndsWith("\n4 tests: 2 passed, 1 failed, 1 not run\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Accept_writes_beside_the_test_that_swaps_and_the_run_after_it_passes_under_every_option()
    {
        Written("a.kz", Options);
        Assert.Equal(0, Kurz("test", "--accept", "--allow-skips", "a.kz").Code);
        var accepted = File.ReadAllText(Path.Combine(root, "a.kz"));
        Assert.Equal(Options.ReplaceLineEndings("\n").Replace("check snapshot(Tick())\n", "check snapshot(Tick(), \"2\")\n", StringComparison.Ordinal), accepted);

        Assert.Equal((0, "test \"four\" ... ok (3 seeds)\n4 tests: 1 passed, 0 failed, 3 not run\n", ""), Kurz("test", "--seeds", "3", "--only", "slow", "a.kz"));
        Assert.Equal((0, "test \"two\" ... ok (1 schedule)\n    said\n4 tests: 1 passed, 0 failed, 3 not run\n", ""), Kurz("test", "--explore", "1", "--filter", "two", "a.kz"));
        var json = Kurz("test", "--seed", "9", "--format", "json", "--filter", "two", "a.kz").Output;
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"two\",\"result\":\"passed\",\"ms\":[0-9]+,\"seed\":\"9\",\"output\":\"said\\\\n\"\\}\n\\{\"type\":\"summary\",", json);

        var (code, output, error) = Kurz("test", "--mutate", "--allow-skips", "--jobs", "2", "a.kz");
        Assert.True(code == 1, output + error); // the change in the type of the skipped test survives
        Assert.Contains("mutant a.kz:2:33 caught by test \"two\": `2` changed to `0`\n", output, StringComparison.Ordinal);
        Assert.Contains("mutant a.kz:3:32 survived: `5` changed to `0`\n", output, StringComparison.Ordinal);

        Written("cases/b.kz", accepted);
        Assert.Equal((0, "test b.kz: \"two\" ... ok\n    said\n4 tests: 1 passed, 0 failed, 3 not run\n"), Kurz("test", "--filter", "b.kz: two", "cases") is var (ended, said, _) ? (ended, said) : default);
    }

    [Fact]
    public void A_test_that_swaps_catches_no_change_in_the_swapped_type_and_a_change_that_undoes_its_swap_is_refused()
    {
        Written("a.kz", """
            class Clock() { pub int Now() => 1 }
            class Fake() { pub int Now() => 2 }
            int Tick() {
                mut int n = 5
                n = Clock().Now()
                return n
            }
            test "swapped" {
                mock Clock with Fake
                check Tick() == 2
            }
            """);
        var (code, output, error) = Kurz("test", "--mutate", "--jobs", "2", "a.kz");
        Assert.True(code == 1, output + error);
        Assert.Contains("mutant a.kz:1:34 survived: `1` changed to `0`\n", output, StringComparison.Ordinal);
        Assert.Contains("mutant a.kz:2:33 caught by test \"swapped\": `2` changed to `0`\n", output, StringComparison.Ordinal);
        Assert.Contains("mutant a.kz:5:5 refused: `n = Clock().Now()` taken out", output, StringComparison.Ordinal); // nothing the test runs reaches `Clock` then
    }

    [Fact]
    public void An_order_that_fails_in_a_test_that_swaps_is_found_and_repeated_by_its_text()
    {
        Written("a.kz", """
            class Word() { pub string Of() => "real" }
            class Fake() { pub string Of() => "fake" }
            actor Journal {
                mut string said = ""
                pub void Say(string word) { said = "{said}{word}" }
                pub string All() => said
            }
            actor Speaker(string word, Journal journal) {
                pub void Speak() { journal.Say(word) }
            }
            test "in order" {
                mock Word with Fake
                journal = spawn Journal()
                a = spawn Speaker("a", journal)
                b = spawn Speaker(Word().Of(), journal)
                send a.Speak()
                send b.Speak()
                advance 1s
                check journal.All() == "afake"
            }
            """);
        var (code, output, error) = Kurz("test", "--seed", "7", "--explore", "2", "a.kz");
        Assert.True(code == 1 && output.Contains("(fakea == afake)", StringComparison.Ordinal), output + error);
        var schedule = Regex.Match(output, "--schedule ([0-9a-f.-]+) a\\.kz").Groups[1].Value;
        var (again, said, _) = Kurz("test", "--seed", "7", "--schedule", schedule, "a.kz");
        Assert.True(again == 1 && said.Contains("(fakea == afake)", StringComparison.Ordinal), said);
    }

    [Fact]
    public void A_set_of_swaps_gets_one_program_and_only_where_a_test_of_it_runs()
    {
        var made = Builder.Compile(SourceText.FromString("a.kz", Options.ReplaceLineEndings("\n")), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.NotNull(made.Program);
        Assert.Equal([0, 1, 2, 1], made.Program.Tests.Select(t => t.Program));
        Assert.Equal([true, false], made.Program.Swaps.Select(p => p is not null)); // the second set's one test writes `skip`
        foreach (var (name, built) in new[] { ("one", false), ("two", true), ("three", false) })
        {
            var folder = Path.Combine(root, name);
            var executable = Path.Combine(folder, OperatingSystem.IsWindows() ? "program.exe" : "program");
            Builder.Build(made.Program, toolchain.Clang, folder, executable, 2, t => t.Name == name);
            Assert.Equal((true, built, false), (File.Exists(executable), File.Exists(Builder.ExecutableOf(executable, 1)), File.Exists(Builder.ExecutableOf(executable, 2))));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_program_with_the_real_types_is_the_one_a_build_without_the_mocks_gives(bool tests)
    {
        var text = Unreached.ReplaceLineEndings("\n");
        var without = text.Replace("    mock Db with Fake\n", "\n", StringComparison.Ordinal);
        Assert.NotEqual(text, without);
        var (with, plain) = (Emitted(text), Emitted(without));
        Assert.True(Code(plain.Ir) == Code(with.Ir), "the two texts differ");
        Assert.Equal((tests ? 1 : 0, 0), (with.Swaps.Count, plain.Swaps.Count));

        // the line of a `mock` has a number of its own among the module's line numbers, which moves the numbers after it
        static string Code(string ir) => string.Join('\n', Regex.Replace(ir, ",? !dbg ![0-9]+", "").Split('\n').Where(l => !l.StartsWith('!')));

        Emit.EmittedProgram Emitted(string source) => Builder.Compile(SourceText.FromString("a.kz", source), [], toolchain.Runtime, testBuild: true, tests: tests).Program!;
    }

    [Fact]
    public void Every_command_refuses_a_swap_that_does_not_build_in_a_skipped_test_too()
    {
        Written("a.kz", "class A() { pub int F() => 1 }\nclass B() { }\nprint(1)\ntest \"t\" skip \"off\" {\n    mock A with B\n    check A().F() == 1\n}\n");
        foreach (var command in new[] { "build", "run", "test" })
        {
            Assert.Equal((1, "", "a.kz:5: mock-mismatch: `B` has no `F()`, which `A().F()` at a.kz:6 calls (Y9)\n"), Kurz(command, "a.kz"));
        }
    }

    [Fact]
    public void A_sample_of_documentation_holds_no_mock()
    {
        Written("a.kz", "class A() { pub int F() => 1 }\nclass B() { pub int F() => 2 }\n/// ```\n/// mock A with B\n/// check Go() == 2\n/// ```\nint Go() => A().F()\n");
        var (code, output, _) = Kurz("test", "a.kz");
        Assert.Equal(1, code);
        Assert.Contains("a.kz:4: syntax: `mock X with Y` stands in a `test` block, and in no sample of documentation (Y9, Y19)", output, StringComparison.Ordinal);
    }
}
