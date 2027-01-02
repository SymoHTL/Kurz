using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The condition of a message, <c>when</c> (U67 to U69): what it may do, program by program (<see cref="Rows"/>, which
/// <c>SelfHostTests</c> gives stage 1 too), where it stands, what it shows, how often the runtime asks it again, read from a runtime that
/// says so on standard error, and which calls held back it drops.
/// </summary>
public sealed class WhenTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>
    /// U69: one program for each kind of deed and of read: what it is, whether it does more than read, the declarations before the actor, the
    /// members of the actor, and the condition of its message.
    /// </summary>
    private static readonly (string What, bool Does, string Before, string Members, string Condition)[] Table =
    [
        ("a print", true, "", "bool Asks() { print(\"x\")\nreturn true }", "Asks()"),
        ("an eprint", true, "", "bool Asks() { eprint(\"x\")\nreturn true }", "Asks()"),
        ("a log line", true, "", "bool Asks() { Log.Information(\"x\")\nreturn true }", "Asks()"),
        ("a sleep", true, "", "bool Asks() { Environment.Sleep(1s)\nreturn true }", "Asks()"),
        ("a signal", true, "", "", "Environment.NextSignal() == Signal.HangUp"),
        ("a key", true, "", "bool Asks() {\n    Stdin.ReadKey() else { IoError => return false }\n    return true\n}", "Asks()"),
        ("whether the output is a terminal", true, "", "", "Stdout.IsTerminal"),
        ("a cleared screen", true, "", "bool Asks() {\n    Stdout.ClearScreen()\n    return true\n}", "Asks()"),
        ("an environment variable", true, "", "", "(Environment.Variable(\"A\") else { else => \"\" }) == \"\""),
        ("the wall clock", true, "", "", "timestamp.Now > timestamp.Now"),
        ("the processors the process may use", true, "", "", "Environment.ProcessorCount > 1"),
        ("the current directory", true, "", "", "(Environment.CurrentDirectory else { IoError => \"\" }) == \"\""),
        ("the program's path", true, "", "", "(Environment.ProcessPath() else { IoError => \"\" }) == \"\""),
        ("whether a file exists", true, "", "", "(File.Exists(\"x\") else { IoError => false })"),
        ("the bytes of a file", true, "", "", "(File.ReadAll(\"x\") else { IoError => [] }).Count == 0"),
        ("a watched folder", true, "", "bool Asks() {\n    Directory.Watch(\"x\") else { IoError => return false }\n    return true\n}", "Asks()"),
        ("the lines of a file", true, "", "", "(File.ReadAllLines(\"x\") else { IoError => []\nInvalidUtf8 => [] }).Count == 0"),
        ("random bytes", true, "", "", "SecureRandom.Bytes(4).Count == 4"),
        ("a socket", true, "", "bool Asks() {\n    TcpStream.Connect(\"127.0.0.1:1\") else { else => return false }\n    return true\n}", "Asks()"),
        ("a spawn", true, "actor Other() { pub bool Is() => true }", "bool Asks() { o = spawn Other()\nreturn o == o }", "Asks()"),
        ("an attempt", true, "", "bool Asks() => attempt { 1 == 1 } else { Crashed c => false }", "Asks()"),
        ("a parallel block", true, "void One() { }\nvoid Two() { }\nbool Both() { parallel { One()\nTwo() }\nreturn true }", "", "Both()"),
        ("a send", true, "", "bool Asks() { send Leave()\nreturn true }", "Asks()"),
        ("an item added to a field", true, "", "bool Asks() { items.Add(3)\nreturn true }", "Asks()"),
        ("an item of a field written", true, "", "bool Asks() { items[0] = 3\nreturn true }", "Asks()"),
        ("a field sorted", true, "", "bool Asks() { items.Sort()\nreturn true }", "Asks()"),
        ("a key of a field written", true, "", "bool Asks() { names[\"a\"] = 3\nreturn true }", "Asks()"),
        ("a key of a field removed", true, "", "bool Asks() { names.Remove(\"a\")\nreturn true }", "Asks()"),
        ("a field given as a mut argument", true, "void Fill(mut List<int> l) { l.Add(1) }", "bool Asks() { Fill(mut items)\nreturn true }", "Asks()"),
        ("a field of another object", true, "class Cell(mut int N) { }", "mut Cell cell = Cell(1)\nbool Asks() { cell.N = 3\nreturn true }", "Asks()"),
        ("a field of an object of its own", true, "class Cell(mut int N) { }", "bool Asks() { c = Cell(1)\nc.N = 3\nreturn c.N == 3 }", "Asks()"),
        ("a mut method on a field", true, "data P(int X) { pub mut int Y = 0\npub mut void Up() { Y = Y + 1 } }", "mut P held = P(1)\nbool Asks() { held.Up()\nreturn held.Y == 1 }", "Asks()"),
        ("a print in a query", true, "bool Big(int i) { print(\"{i}\")\nreturn i > 3 }", "", "(from i in items any Big(i))"),
        ("the clock in a function value", true, "", "bool Runs(() => int f) => f() == 3", "Runs(() => \"{timestamp.Now}\".Bytes.Count)"),
        ("a print in a Text()", true, "class T() { pub string Text() { print(\"t\")\nreturn \"t\" } }", "T t = T()\nbool Asks() => \"{t}\" == \"t\"", "Asks()"),
        ("a print behind an interface", true, "interface F { bool Is() }\nclass A() : F { pub bool Is() { print(\"a\")\nreturn true } }", "F face = A()", "face.Is()"),
        ("an actor behind an interface", true, "interface F { bool Is() }\nactor B() : F { pub bool Is() => true }\nclass A() : F { pub bool Is() => true }", "F face = A()", "face.Is()"),
        ("a print in a generic function", true, "bool Same<T>(T a, T b) { print(\"s\")\nreturn true }", "", "Same(1, 2)"),
        ("a child process", true, "", "bool Asks() { r = Command.New(\"true\").Output() else { else => return false }\nreturn r.Stdout.Count == 0 }", "Asks()"),
        ("the clock", true, "", "instant start = instant.Now", "start.Elapsed > 1s"),
        ("a cached read", true, "cache squares<int, int> for 5min", "bool Asks() => cached squares[3] { 9 } == 9", "Asks()"),
        ("a cache emptied", true, "cache squares<int, int> for 5min", "bool Asks() { squares.Clear()\nreturn true }", "Asks()"),
        ("standard input", true, "", "bool Asks() => (Stdin.ReadLine() else { else => \"\" }) != null", "Asks()"),
        ("a vouched call of an actor", true, "actor Other() { pub bool Is() => true }", "Other? other = null", "other != null && vouch other.Is()"),
        ("an atomic", true, "", "bool Asks() {\n    mut int n = 0\n    raw {\n        return AtomicInt.FromPtr(&n).Load(MemoryOrder.Relaxed) == 0\n    }\n}", "Asks()"),
        ("a C function", true, "extern \"C\" {\n    int getpid()\n}", "bool Asks() {\n    raw {\n        return getpid() == 0\n    }\n}", "Asks()"),
        ("a field of an item", true, "class Cell(mut int N) { }", "mut List<Cell> cells = []\nbool Asks() { c = cells[0]\nc.N = 3\nreturn true }", "Asks()"),
        ("the arguments of the program", false, "", "", "Environment.Args().Count == 0"),
        ("the parts of a path", false, "", "", "Path.Combine(Path.GetDirectoryName(\"a/b\"), Path.GetFileName(\"a/b\")) == Path.GetExtension(\"a\")"),
        ("a hash", false, "", "", "Sha256.Hash([1, 2]).Count == 32"),
        ("the functions of a number", false, "", "", "int.Max(items.Count, int.Pow(2, 3)) == 8 && double.Sin(double.Round(0.25, 1)) < double.Pi"),
        ("a list of its own", false, "", "bool Asks() { mut l = List<int>()\nl.Add(3)\nl[0] = 4\nreturn l[0] == 4 }", "Asks()"),
        ("a map of its own", false, "", "bool Asks() { mut l = Map<string, int>()\nl[\"a\"] = 4\nreturn l.ContainsKey(\"a\") }", "Asks()"),
        ("a copy given as a mut argument", false, "void Fill(mut List<int> l) { l.Add(1) }", "bool Asks() { mut mine = items\nFill(mut mine)\nreturn mine.Count > 0 }", "Asks()"),
        ("a constructor that sets its fields", false, "class Cell { mut int n = 0\nmut List<int> l = []\npub Cell(int a) { n = a\nthis.n = a + 1\nl.Add(a) }\npub int N() => n }", "", "Cell(3).N() == 4"),
        ("a mut method on a value of its own", false, "data P(int X) { pub mut int Y = 0\npub mut void Up() { Y = Y + 1 } }", "bool Asks() { mut p = P(1)\np.Up()\nreturn p.Y == 1 }", "Asks()"),
        ("a query", false, "", "", "from i in items any i > 3"),
        ("a function value", false, "", "bool Runs(() => int f) => f() == 3", "Runs(() => 3)"),
        ("a method behind an interface", false, "interface F { bool Is() }\nclass A() : F { pub bool Is() => true }", "F face = A()", "face.Is()"),
        ("a generic function", false, "T First<T>(List<T> a) => a[0]", "", "First([1, 2]) == 1"),
        ("a number read from text", false, "", "", "(int.Parse(\"3\") else { ParseError => 0 }) == 3"),
        ("the bits of a number", false, "", "double share = 2.0", "share.Bits == 0UL || double.FromBits(1UL) < share"),
        ("the upper half of a product", false, "", "", "ulong.MultiplyHigh(1, 2) == 0UL"),
        ("a number read from bytes", false, "", "", "int.FromLittleEndian([1, 0, 0, 0], 0) == 1 && long.FromBigEndian(\"12345678\".Bytes, 0) != 0"),
        ("a number written to bytes of its own", false, "", "bool Asks() { mut row = List<byte>()\nrow.AddLittleEndian(5)\nreturn row.Count == 4 }", "Asks()"),
        ("a number written to the actor's bytes", true, "", "mut List<byte> row = []\nbool Asks() { row.AddLittleEndian(5)\nreturn true }", "Asks()"),
        ("a regex", false, "", "", "Regex.New(\"a\").IsMatch(\"a\")"),
        ("a text builder", false, "", "bool Asks() { mut b = TextBuilder()\nb.Append(\"a\")\nreturn b.ToString() == \"a\" }", "Asks()"),
        ("a move of a list of its own", false, "void Take(move List<int> l) { }", "bool Asks(List<int> l) { mine = [1]\nTake(move mine)\nreturn true }", "Asks(copy items)"),
        ("a query of a parallel view", false, "", "", "(from i in items.Parallel() any i > 3)"),
        ("a key of a field read", false, "", "", "names.ContainsKey(\"a\") && names[\"a\"] == 3"),
    ];

    /// <summary>What each row of the table is, in its order.</summary>
    internal static readonly IReadOnlyList<string> Rows = Table.Select(t => t.What).ToList();

    public static TheoryData<string> Conditions()
    {
        var data = new TheoryData<string>();
        foreach (var row in Rows)
        {
            data.Add(row);
        }

        return data;
    }

    /// <summary>The program of the row <paramref name="what"/>, the line of its <c>when</c>, and whether the condition does more than read.</summary>
    public static (string Program, int Line, bool Does) ConditionOf(string what)
    {
        var (_, does, before, members, condition) = Table.Single(t => t.What == what);
        var head = $"{before}\nactor Room {{\n    mut List<int> items = [1]\n    mut Map<string, int> names = Map<string, int>()\n{members}\n\n";
        return ($"{head}    pub int Enter() when {condition} => 1\n\n    pub void Leave() {{ }}\n}}\n", head.Count(c => c == '\n') + 1, does);
    }

    private static readonly string[] Grants = ["raw", "native"];

    private List<(string Id, int Line)> Errors(string program) =>
        Builder.Compile(SourceText.FromString("program.kz", program), Grants, toolchain.Runtime, testBuild: true).Diagnostics.Sorted
            .Where(d => d.Kind != DiagnosticKind.Warning).Select(d => (d.Id, d.Line)).ToList();

    [Theory]
    [MemberData(nameof(Conditions))]
    public void A_condition_that_does_more_than_read_is_when_effect_at_its_when(string what)
    {
        var (program, line, does) = ConditionOf(what);
        Assert.Equal(does ? [(ErrorIds.WhenEffect, line)] : [], Errors(program));
    }

    [Fact]
    public void A_move_of_the_message_s_own_parameter_in_a_condition_is_when_effect()
    {
        // the call that waits would have given its argument away at the first question
        const string program = "bool Gone(move List<int> l) => l.Count > 0\n\nactor Room {\n    pub int Enter(move List<int> l) when Gone(move l) => 1\n}\n";
        Assert.Equal([(ErrorIds.WhenEffect, 4)], Errors(program));
    }

    [Theory]
    [InlineData("pub int Take() within 1s when free > 0 requires free < 9 => 1", null)]
    [InlineData("pub int Take() when free > 0 within 1s => 1", ErrorIds.Syntax)]
    [InlineData("pub int Take() requires free < 9 when free > 0 => 1", ErrorIds.Syntax)]
    [InlineData("pub int Take() when free > 0 when free < 9 => 1", ErrorIds.Syntax)]
    [InlineData("int Take() when free > 0 => 1", ErrorIds.Syntax)]
    [InlineData("pub Room(int n) when n > 0 { free = n }", ErrorIds.Syntax)]
    [InlineData("pub int Take() when free => 1", ErrorIds.TypeMismatch)]
    [InlineData("pub int Take() when free > 0 => 1\n    pub int Twice() => Take() + 1", ErrorIds.WhenDirectCall)]
    [InlineData("pub int Take() when free > 0 => 1\n    pub int Twice() => this.Take() + 1", ErrorIds.WhenDirectCall)]
    [InlineData("pub void Take() when free > 0 { }\n    pub void Twice() { send Take() }", null)]
    [InlineData("pub int Take() when free > 0 => 1\n    pub int Twice(Room other) => vouch other.Take() + 1", null)]
    [InlineData("pub int when() => 1\n    pub int Take(int n) when n > 0 => n", null)]
    [InlineData("pub int Take(int when) when when > 0 => when", null)]
    public void The_condition_stands_after_within_and_before_the_contracts_of_a_message(string members, string? id)
    {
        var program = $"actor Room {{\n    mut int free = 0\n    {members}\n}}\n";
        Assert.Equal(id is null ? [] : [id], Errors(program).Select(e => e.Id));
    }

    [Theory]
    [InlineData("int Take(int n) when n > 0 => 1")]
    [InlineData("class Room {\n    pub int Take() when true => 1\n}")]
    [InlineData("data Room(int N) {\n    pub int Take() when N > 0 => 1\n}")]
    [InlineData("interface Room {\n    int Take() when true\n}")]
    public void A_condition_on_what_is_no_message_is_syntax(string declaration) =>
        Assert.Equal([ErrorIds.Syntax], Errors(declaration + "\n").Select(e => e.Id));

    [Fact]
    public void What_the_condition_shows_holds_in_the_body_and_not_in_the_contracts()
    {
        const string body = "actor Room {\n    mut List<int>? items = null\n\n    pub int Take() when items != null{0} {\n        return items.Count\n    }\n}\n";
        Assert.Equal([], Errors(body.Replace("{0}", "", StringComparison.Ordinal)));
        // each clause of a contract is read by itself: an `ensures` is asked once the body has changed what the condition read
        Assert.Equal([(ErrorIds.NullableUnchecked, 4)], Errors(body.Replace("{0}", " requires items.Count > 0", StringComparison.Ordinal)));
        Assert.Equal([(ErrorIds.NullableUnchecked, 4)], Errors(body.Replace("{0}", " ensures items.Count > 0", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The runtime that writes a line on standard error for each condition that did not hold, and one for each call held back that it drops
    /// since its deadline passed (<c>AsideSwept</c>).
    /// </summary>
    private static CheckedRuntime Saying => ListTests.Edited(
        ("runtime/common/runtime.kz", "pub void NotYet() {\n    raw {\n", "pub void NotYet() {\n    WriteError(\"asked\\n\")\n    raw {\n"),
        ("runtime/common/runtime.kz", "            } else {\n                Dropped(at)\n            }\n\n            at = next\n        }\n\n        if last != null {\n            *Ptr<byte*>(last) = first",
            "            } else {\n                WriteError(\"swept\\n\")\n                Dropped(at)\n            }\n\n            at = next\n        }\n\n        if last != null {\n            *Ptr<byte*>(last) = first"));

    // the lines of a program built for Linux with `runtime` on `threads` threads, and how many lines of its error stream are `asked` and `swept`; null on Windows
    private (IReadOnlyList<string> Output, int Asked, int Swept)? Said(string program, string name, string threads, CheckedRuntime? runtime = null)
    {
        if (Builder.HostTarget == Target.Windows)
        {
            return null;
        }

        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), [], runtime ?? toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(60), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = threads });
        var said = Toolchain.Lines(error);
        Assert.Equal((0, ""), (code, string.Join('\n', said.Where(l => l is not ("asked" or "swept")))));
        return (Toolchain.Lines(output), said.Count(l => l == "asked"), said.Count(l => l == "swept"));
    }

    [Theory]
    [InlineData("send room.Any()", 10, 18)]
    [InlineData("send room.Some(1)", 60, 80)]
    public void One_answer_stands_for_all_calls_of_a_method_whose_condition_reads_no_parameter(string call, int least, int most)
    {
        // U68: ten calls held back, each asked as it comes, and six messages after which they are asked again: one question each where the
        // condition is the same for all of them, ten where each reads its own argument
        var program = $$"""
            actor Room {
                mut int free = 0

                pub void Any() when free > 0 {
                    free = free - 1
                }

                pub void Some(int places) when free >= places {
                    free = free - places
                }

                pub void Give(int places) {
                    free = free + places
                }

                pub int Free() => free
            }

            room = spawn Room()
            for i in 1..10 {
                {{call}}
            }

            for i in 1..6 {
                room.Free()
            }

            room.Give(10)
            print(room.Free())
            """;
        if (Said(program, $"when-asked-{least}", "1", Saying) is { } run)
        {
            Assert.Equal(["0"], run.Output);
            Assert.InRange(run.Asked, least, most);
        }
    }

    [Fact]
    public void A_call_whose_deadline_passed_while_it_was_held_back_leaves_the_actor_without_a_message_that_lets_it_in()
    {
        // U37, U68: a hundred messages under a deadline, then two hundred without one: the ring is swept as it grows, and only the second lot passes
        const string program = """
            actor Gate {
                mut bool open = false
                mut int passed = 0

                pub void Pass(string who) when open {
                    passed = passed + 1
                }

                pub void Open() {
                    open = true
                }

                pub int Passed() => passed
            }

            actor Caller(Gate gate) {
                pub void Tell(int n) {
                    send gate.Pass("nobody waits for {n}")
                }
            }

            gate = spawn Gate()
            caller = spawn Caller(gate)
            within 500ms {
                for i in 1..100 {
                    caller.Tell(i)
                }
            }

            Environment.Sleep(600ms)
            for i in 1..200 {
                send gate.Pass("stays {i}")
            }

            gate.Open()
            print(gate.Passed())
            """;
        if (Said(program, "when-swept", "1", Saying) is { } run)
        {
            Assert.Equal(["200"], run.Output);
            Assert.Equal(100, run.Swept);
        }
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("4")]
    public void Sixteen_callers_share_three_places_and_none_is_given_twice(string threads)
    {
        const string program = """
            actor Pool {
                mut List<int> free = []

                pub int Take() when free.Count > 0 {
                    last = free[free.Count - 1]
                    free.RemoveAt(free.Count - 1)
                    return last
                }

                pub void Give(int place) {
                    if free.Contains(place) {
                        print("{place} was given twice")
                    }

                    free.Add(place)
                }

                pub int Free() => free.Count
            }

            actor User(Pool pool) {
                mut int uses = 0

                pub int Run(int rounds) {
                    for i in 0..<rounds {
                        place = pool.Take()
                        uses = uses + 1
                        pool.Give(place)
                    }

                    return uses
                }
            }

            pool = spawn Pool()
            for i in 1..3 {
                pool.Give(i)
            }

            mut users = List<User>()
            for i in 1..16 {
                users.Add(spawn User(pool))
            }

            within 50s {
                print(from u in users.Parallel() sum u.Run(300))
            }

            print(pool.Free())
            """;
        if (Said(program, $"when-shared-{threads}", threads) is { } run)
        {
            Assert.Equal(["4800", "3"], run.Output);
        }
    }

    [Fact]
    public void The_first_32_methods_of_an_actor_whose_condition_reads_no_parameter_have_a_bit_each()
    {
        // U68: the table of a call's message names the method's bit, 0 for the 33rd and for one whose condition reads a parameter
        var methods = string.Concat(Enumerable.Range(1, 33).Select(i => $"    pub void M{i}() when on {{ }}\n"));
        var calls = string.Concat(Enumerable.Range(1, 33).Select(i => $"send many.M{i}()\n"));
        var program = $"actor Many {{\n    mut bool on = false\n    pub void Own(int n) when n > 0 {{ }}\n{methods}}}\n\nmany = spawn Many()\n{calls}send many.Own(1)\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var bits = Toolchain.Lines(compilation.Program.Ir).Where(l => l.Contains("constant [5 x ptr] [", StringComparison.Ordinal))
            .Select(l => long.Parse(l.Split("inttoptr (i64 ")[1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)).Order().ToList();
        Assert.Equal([0L, 0L, .. Enumerable.Range(0, 32).Select(k => 1L << k)], bits);
    }
}
