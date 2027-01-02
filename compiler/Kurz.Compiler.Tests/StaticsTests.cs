using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The <c>static</c> fields whose initial value is no constant and is computed at the field's first read (K18, K20):
/// what such a value may be, reach and wait for, program by program (<see cref="Rows"/>, which <c>SelfHostTests</c> gives
/// stage 1 too), and that nothing changes what the field holds.
/// </summary>
public sealed class StaticsTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Reads = ": the initial values of `static` fields read each other in a cycle (K20)";
    private const string Back = ": the initial value of a `static` field leads back to the field through the calls it makes (K20)";
    private const string Waits = ": the initial value of a `static` field only computes, and waits for nothing (K20)";

    /// <summary>
    /// Whole programs: what each is, its one error as <c>LINE: ID</c>, with the start of its text where the way that the text names is what
    /// the row holds, null where it has none, and its text.
    /// </summary>
    private static readonly (string What, string? Error, string Program)[] Whole =
    [
        ("a call that reads its own field", "2: static-cycle: `T.A` calls `T.Start`, which reads `T.A`" + Back,
            "class T {\n    pub static int A = 1 + 2 * Start()\n    static int Start() => A + 1\n}\n\nprint(T.A)"),
        ("two fields whose functions read each other", "5: static-cycle: `T.A` calls `F`, which reads `T.B`, which calls `G`, which reads `T.A`" + Back,
            "int F() => T.B\nint G() => T.A\n\nclass T {\n    pub static int A = F()\n    pub static int B = G()\n}\n\nprint(1)"),
        ("a cycle that a field above it reads, one step of it a call", "5: static-cycle: `T.A` reads `T.B`, which calls `F`, which reads `T.A`" + Back,
            "int F() => T.A\n\nclass T {\n    pub static int C = A\n    pub static int A = B + 1\n    pub static int B = F()\n}\n\nprint(T.C)"),
        ("a cycle of reads beside values that are computed", "3: static-cycle: `T.A` reads `T.B`, which reads `T.A`" + Reads,
            "class T {\n    pub static List<int> N = [1]\n    pub static int A = B + N.Count\n    pub static int B = A + N[0]\n}\n\nprint(1)"),
        ("a cycle through a constructor", "6: static-cycle: `T.A` runs the construction of `C`, which reads `T.A`" + Back,
            "class C {\n    pub int N = T.A\n}\n\nclass T {\n    pub static int A = C().N\n}\n\nprint(1)"),
        ("a cycle through the construction of an actor", "14: static-cycle: `T.A` calls `Start`, which runs the construction of `Notes`, which reads `T.A`" + Back,
            "actor Notes {\n    int size = T.A\n\n    pub void Show() => print(size)\n}\n\nint Start() {\n    notes = spawn Notes()\n    send notes.Show()\n    return 1\n}\n\nclass T {\n    pub static int A = Start()\n}\n\nprint(T.A)"),
        ("a cycle through the construction of a `per node` actor", "13: static-cycle: `T.A` calls `Start`, which runs the construction of `Notes`, which reads `T.A`" + Back,
            "actor Notes per node {\n    int size = T.A\n\n    pub void Show() => print(size)\n}\n\nint Start() {\n    send Notes.Show()\n    return 1\n}\n\nclass T {\n    pub static int A = Start()\n}\n\nprint(T.A)"),
        ("a wait in the construction of a `per node` actor", "18: static-wait: `T.A` calls `Start`, which runs the construction of `Notes`, which calls `Load`, which calls `Environment.Sleep` at line 2",
            "int Load() {\n    Environment.Sleep(1ms)\n    return 2\n}\n\nactor Notes per node {\n    int size = Load()\n\n    pub void Show() => print(size)\n}\n\nint Start() {\n    send Notes.Show()\n    return 1\n}\n\nclass T {\n    pub static int A = Start()\n}\n\nprint(T.A)"),
        ("a cycle through a property", "8: static-cycle: `T.A` calls `T.Next`, which calls `C.Twice`, which reads `T.A`" + Back,
            "class C(int N) {\n    pub int Twice => N * T.A\n}\n\nclass T {\n    static int Next() => C(1).Twice\n\n    pub static int A = Next()\n}\n\nprint(1)"),
        ("a cycle through the text of a value", "6: static-cycle: `T.A` calls `C.Text`, which reads `T.A`" + Back,
            "class C {\n    pub string Text() => \"{T.A.Bytes.Count}\"\n}\n\nclass T {\n    pub static string A = \"{C()}\"\n}\n\nprint(1)"),
        ("a cycle through a function value, which runs before anything is known of it", null,
            "int Twice((int) => int f) => f(2)\n\nclass T {\n    pub static int A = Twice(x => x + A)\n}\n\nprint(1)"),
        ("a cycle through an interface", null,
            "interface Shape {\n    int Area()\n}\n\nclass Square(int N) : Shape {\n    pub int Area() => N * T.A\n}\n\nint Of(Shape s) => s.Area()\n\nclass T {\n    pub static int A = Of(Square(2))\n}\n\nprint(1)"),
        ("a function that calls itself and reads another field", null,
            "class T {\n    pub static int A = Down(3)\n    pub static int B = Down(2)\n    static int Down(int n) => n == 0 ? Base : Down(n - 1)\n    static int Base = 2\n}\n\nprint(T.A + T.B)"),
        ("a value of another type", "4: type-mismatch",
            "string Name() => \"x\"\n\nclass T {\n    pub static int A = Name()\n}\n\nprint(1)"),
        ("a value of another type that a text above it reads", "3: type-mismatch",
            "class T {\n    pub static string S = \"{T.Bad}!\"\n    pub static int Bad = \"x\"\n}\n\nprint(T.S)"),
        ("a cycle of texts", "2: static-cycle: `T.A` reads `T.B`, which reads `T.A`" + Reads,
            "class T {\n    pub static string A = \"{T.B}!\"\n    pub static string B = \"{T.A}?\"\n}\n\nprint(T.A)"),
        ("two cycles that share a field", "2: static-cycle: `T.A` calls `Go`, which reads `T.B`, which calls `One`, which reads `T.A`" + Back,
            "class T {\n    pub static int A = Go()\n    pub static int B = One()\n    pub static int C = One()\n}\n\nint Go() => T.B + T.C\nint One() => T.A\n\nprint(T.A)"),
        ("a name that is nothing, in a value nothing reads", "2: unknown-name",
            "class T {\n    static int A = Missing()\n}\n\nprint(1)"),
        ("an instance", "4: static-state",
            "class C(int N)\n\nclass T {\n    static C A = C(1)\n}\n\nprint(1)"),
        ("a number of an instance that ends with it", null,
            "class C(int N) {\n    pub int Twice() => N * 2\n}\n\nclass T {\n    pub static int A = C(4).Twice()\n}\n\nprint(T.A)"),
        ("a list, a map, a data value and an enum's value", null,
            "enum Color { Red, Green }\ndata Point(int X, List<string> Names)\n\nclass T {\n    pub static List<string> Names = [\"a\", \"b\"]\n    pub static Map<string, int> Ages = Build()\n    pub static Point P = Point(1, Names)\n    pub static Color C = Pick(1)\n\n    static Color Pick(int n) => n > 0 ? Color.Green : Color.Red\n\n    static Map<string, int> Build() {\n        mut m = Map<string, int>()\n        m[\"a\"] = 1\n        return m\n    }\n}\n\nprint(T.Names.Count + T.Ages.Count + T.P.X)\nprint(T.C == Color.Green)"),
        ("a nullable field's constant in another field", null,
            "class T {\n    pub static int? A = 5\n    pub static int? B = A\n    pub static string? C = null\n    pub static string? D = T.C\n}\n\nif T.B != null {\n    print(T.B + 1)\n}\nprint(T.D ?? \"none\")"),
        ("a null in a generic class", null,
            "class Box<T>(T Item) {\n    pub static string? Named = null\n\n    pub string Name() => Named ?? \"none\"\n}\n\nprint(Box(1).Name())"),
        ("a value read through a check for null", null,
            "int? Find(int n) => n > 3 ? n : null\n\nclass T {\n    pub static int? A = Find(4)\n}\n\nif T.A != null {\n    print(T.A + 1)\n}"),
        ("a value read without a check for null", "7: nullable-unchecked",
            "int? Find(int n) => n > 3 ? n : null\n\nclass T {\n    pub static int? A = Find(4)\n}\n\nprint(T.A + 1)"),
        ("a print in a value that pure code reads", "10: not-pure: `Read` has to be pure, since it says so, and `T.A` calls `Shout`, which calls `print`",
            "int Shout() {\n    print(\"computed\")\n    return 1\n}\n\nclass T {\n    pub static int A = Shout()\n}\n\npure int Read() => T.A\n\nprint(Read())"),
        ("a value that only computes, in pure code", null,
            "class T {\n    pub static int A = Quiet()\n    static int Quiet() => 7\n}\n\npure int Read() => T.A\n\nprint(Read())"),
        ("a print in a value that the condition of a when reads", "11: when-effect: the condition of `Room.Enter` is asked again and again and only reads (U69): `Shout`, which it reaches, calls `print`",
            "int Shout() {\n    print(\"computed\")\n    return 1\n}\n\nclass T {\n    pub static int A = Shout()\n}\n\nactor Room(int Size) {\n    pub void Enter() when T.A > Size {\n        print(\"in\")\n    }\n}\n\nroom = spawn Room(1)\nroom.Enter()"),
        ("an item of a list that a field holds, written", "5: assign-immutable",
            "class T {\n    pub static List<int> A = [1, 2]\n}\n\nT.A[0] = 4"),
        ("a field of a value that a field holds, written in its class", "6: assign-immutable",
            "data P(int X)\n\nclass T {\n    static P A = P(1)\n    static void Set() {\n        A.X = 2\n    }\n}\n\nprint(1)"),
        ("an entry of a map in a value that a field holds, written", "7: assign-immutable",
            "data P(Map<string, int> M)\n\nclass T {\n    pub static P A = P(Map<string, int>())\n}\n\nT.A.M[\"a\"] = 1"),
        ("an item added to a list that a field holds", "5: mut-required",
            "class T {\n    pub static List<int> A = [1, 2]\n}\n\nT.A.Add(3)"),
        ("an item added to a list in a list that a field holds, in its class", "4: mut-required",
            "class T {\n    static List<List<int>> A = [[1], [2]]\n    static void Grow() {\n        A[0].Add(3)\n    }\n}\n\nprint(1)"),
        ("a method that changes its value, on a field", "9: mut-required",
            "data P(int X) {\n    pub mut void Up() { X = X + 1 }\n}\n\nclass T {\n    pub static P A = P(1)\n}\n\nT.A.Up()"),
        ("a list that a field holds, given as mut", "9: mut-required",
            "class T {\n    pub static List<int> A = [1, 2]\n}\n\nvoid Grow(mut List<int> xs) {\n    xs.Add(1)\n}\n\nGrow(mut T.A)"),
        ("a list that a field holds, given away", "9: move-reachable",
            "class T {\n    pub static List<int> A = [1, 2]\n}\n\nvoid Take(move List<int> xs) {\n    print(xs.Count)\n}\n\nTake(move T.A)"),
        ("a copy of a list that a field holds, changed", null,
            "class T {\n    pub static List<int> A = [1, 2]\n}\n\nmut own = T.A\nown.Add(4)\nprint(own.Count + T.A.Count)"),
    ];

    /// <summary>
    /// What a function that an initial value calls does: what it is, the words of the message for a wait, null for no wait, the
    /// declarations before the class, and the function's body.
    /// </summary>
    private static readonly (string What, string? Wait, string Before, string Body)[] Bodies =
    [
        ("a sleep", "calls `Environment.Sleep`", "", "Environment.Sleep(1ms)\nreturn 1"),
        ("the bytes of a file", "calls `File.ReadAll`", "", "return (File.ReadAll(\"x\") else { IoError => [] }).Count"),
        ("the size of a file", "calls `File.Size`", "", "File.Size(\"x\") else { IoError => return 0 }\nreturn 1"),
        ("a line of standard input", "calls `Stdin.ReadLine`", "", "line = Stdin.ReadLine() else { else => \"\" }\nreturn line == null ? 0 : 1"),
        ("what stands at a path", "calls `File.Kind`", "", "k = File.Kind(\"x\") else { IoError => return 0 }\nreturn k == FileKind.File ? 1 : 0"),
        ("a new file", "calls `File.CreateNew`", "", "f = File.CreateNew(\"x\") else { IoError => return 0 }\nf.Close() else { IoError => return 1 }\nreturn 2"),
        ("a new folder", "calls `Directory.CreateNew`", "", "Directory.CreateNew(\"x\") else { IoError => return 0 }\nreturn 1"),
        ("a link", "calls `Directory.CreateSymbolicLink`", "", "Directory.CreateSymbolicLink(\"x\", \"y\") else { IoError => return 0 }\nreturn 1"),
        ("the rights of a file", "calls `File.GetUnixFileMode`", "", "m = File.GetUnixFileMode(\"x\") else { IoError => return 0 }\nreturn m.Number"),
        ("a link to a file", "calls `File.CreateSymbolicLink`", "", "File.CreateSymbolicLink(\"x\", \"y\") else { IoError => return 0 }\nreturn 1"),
        ("what a link leads to", "calls `File.LinkTarget`", "", "t = File.LinkTarget(\"x\") else { IoError => return 0 }\nreturn t == null ? 0 : 1"),
        ("the rights of a file, set", "calls `File.SetUnixFileMode`", "", "File.SetUnixFileMode(\"x\", UnixFileMode.UserRead) else { IoError => return 0 }\nreturn 1"),
        ("a key", "calls `Stdin.ReadKey`", "", "k = Stdin.ReadKey() else { IoError => return 0 }\nreturn k.Kind == KeyKind.Enter ? 1 : 0"),
        ("a signal", "calls `Environment.NextSignal`", "", "return Environment.NextSignal().Number"),
        ("the watch of a folder", "calls `Directory.Watch`", "", "w = Directory.Watch(\"x\") else { IoError => return 0 }\nw.Close() else { IoError => return 1 }\nreturn 2"),
        ("a change in a folder", "calls `Next`, which calls `DirectoryWatcher.WaitForChange`: ", "int Next(DirectoryWatcher? w) {\n    if w != null {\n        w.WaitForChange() else { IoError => return 0 }\n    }\n\n    return 1\n}", "return Next(null)"),
        ("the time limit of a socket", null, "int Limited(TcpStream? s) {\n    if s != null {\n        s.SetReadTimeout(1s) else { IoError => return 0 }\n    }\n\n    return 1\n}", "return Limited(null)"),
        ("a connection", "calls `TcpStream.Connect`", "", "TcpStream.Connect(\"127.0.0.1:1\") else { else => return 0 }\nreturn 1"),
        ("a child process", "calls `Output`", "", "r = Command.New(\"true\").Output() else { else => return 0 }\nreturn r.Stdout.Count"),
        ("an attempt", "runs an `attempt`", "", "return attempt { 1 } else { Crashed c => 0 }"),
        ("a retry", "runs an `attempt`", "", "retry 2 { print(1) } else { print(2) }\nreturn 1"),
        ("a parallel block", "runs a `parallel` block", "int Two() => 2", "parallel {\nx = Two()\ny = Two()\n}\nreturn x + y"),
        ("a parallel view", "calls `Parallel`", "", "return (from i in [1, 2].Parallel() sum i)"),
        ("a cache", "uses a cache", "cache squares<int, int> for 5min", "return cached squares[3] { 9 }"),
        ("a call of an actor", "waits for the actor `Other` in `o.Get`", "actor Other {\n    pub int Get() => 1\n}", "o = spawn Other()\nreturn o.Get()"),
        ("a print", null, "", "print(\"x\")\nreturn 1"),
        ("a line of the log", null, "", "Log.Information(\"x\")\nreturn 1"),
        ("the clock", null, "", "start = instant.Now\nreturn start.Elapsed > 1h ? 1 : 0"),
        ("a variable of the environment", null, "", "return (Environment.Variable(\"A\") else { else => \"\" }).Bytes.Count"),
        ("random bytes", null, "", "return SecureRandom.Bytes(4).Count"),
        ("a send and a spawn", null, "actor Other {\n    pub void Go() { }\n}", "o = spawn Other()\nsend o.Go()\nreturn 1"),
        ("a throw", null, "data Bad(int N)", "if 1 > 2 {\nthrow Bad(1)\n}\nreturn 1"),
        ("a wait behind an interface", null, "interface F {\n    int Get()\n}\nclass C : F {\n    pub int Get() {\n        Environment.Sleep(1ms)\n        return 1\n    }\n}", "F f = C()\nreturn f.Get()"),
        ("a wait behind a virtual method", null, "class B {\n    pub virtual int Get() {\n        Environment.Sleep(1ms)\n        return 1\n    }\n}", "return B().Get()"),
        ("a wait in a function value", null, "int Runs(() => int f) => f()", "return Runs(() => {\nEnvironment.Sleep(1ms)\nreturn 1\n})"),
        ("a wait in a method of a class", "calls `Environment.Sleep`", "class C {\n    pub int Get() {\n        Environment.Sleep(1ms)\n        return 1\n    }\n}", "return C().Get()"),
    ];

    /// <summary>What each program is, in the order in which <c>SelfHostTests</c> gives them stage 1.</summary>
    internal static readonly IReadOnlyList<string> Rows = [.. Whole.Select(w => w.What), .. Bodies.Select(b => b.What)];

    public static TheoryData<string> Named() => [.. Rows];

    /// <summary>The program <paramref name="what"/> and the start of its first error, null where it has none.</summary>
    internal static (string Program, string? Error) Of(string what)
    {
        if (Whole.FirstOrDefault(w => w.What == what) is { Program: { } program } whole)
        {
            return (program, whole.Error);
        }

        var (_, wait, before, body) = Bodies.Single(b => b.What == what);
        var head = $"{before}\nclass T {{\n    pub static int A = Start()\n\n    static int Start() {{\n";
        var line = before.Count(c => c == '\n') + 3;
        return ($"{head}{body}\n    }}\n}}\n\nprint(T.A)\n", wait is null ? null : $"{line}: static-wait: `T.A` calls `T.Start`, which {(what == "a wait in a method of a class" ? "calls `C.Get`, which " : "")}{wait}");
    }

    /// <summary>The program and its one error as an id and a line, as <c>SelfHostTests</c> reads what stage 1 finds.</summary>
    internal static (string Program, List<(string Id, int Line)> Errors) ProgramOf(string what)
    {
        var (program, error) = Of(what);
        return (program, error?.Split(": ") is [var line, var id, ..] ? [(id, int.Parse(line, System.Globalization.CultureInfo.InvariantCulture))] : []);
    }

    private List<Diagnostic> Errors(string program) =>
        Builder.Compile(SourceText.FromString("program.kz", program), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted.Where(d => d.Kind != DiagnosticKind.Warning).ToList();

    [Theory]
    [MemberData(nameof(Named))]
    public void An_initial_value_that_a_first_read_computes_leads_to_no_cycle_and_no_wait(string what)
    {
        var (program, expected) = Of(what);
        var errors = Errors(program);
        if (expected is null)
        {
            Assert.Empty(errors);
            return;
        }

        var error = Assert.Single(errors);
        Assert.StartsWith(expected, $"{error.Line}: {error.Id}: {error.Message}", StringComparison.Ordinal);
        Assert.True(error.Id != ErrorIds.StaticWait || error.Message.EndsWith(Waits, StringComparison.Ordinal), error.Message);
    }

    /// <summary>
    /// K20: the child of a <c>fork</c> has none of its parent's threads, so that a field that another thread was computing is computed by
    /// no one there, and the child's first read computes it anew. The top-level code forks once the reader has begun, and each process
    /// says for itself that the computation may end, the parent once the child has ended.
    /// </summary>
    [Fact]
    public void The_child_of_a_fork_computes_a_field_anew_that_another_thread_was_computing()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // Windows has no `fork`
        }

        const string program = """
            extern "C" {
                int fork()
                int waitpid(int pid, int* status, int options)
                void _exit(int code)
            }

            static mut long begun = 0
            static mut long mayEnd = 0

            void Set(AtomicLong word) {
                raw {
                    word.Store(1, MemoryOrder.Release)
                }
            }

            bool IsSet(AtomicLong word) {
                raw {
                    return word.Load(MemoryOrder.Acquire) == 1
                }
            }

            int Compute() {
                print("computes")
                raw {
                    Set(AtomicLong.FromPtr(&begun))
                    while !IsSet(AtomicLong.FromPtr(&mayEnd)) {
                    }
                }

                return 7
            }

            class T {
                pub static int A = Compute()
            }

            actor Reader {
                mut int value = 0

                pub void Read() {
                    value = T.A
                }

                pub int Value() => value
            }

            r = spawn Reader()
            send r.Read()
            mut int child = 0
            raw {
                while !IsSet(AtomicLong.FromPtr(&begun)) {
                    Environment.Sleep(1ms)
                }

                child = fork()
                if child == 0 {
                    Set(AtomicLong.FromPtr(&mayEnd))
                    print("the child's {T.A}")
                    _exit(0)
                }

                waitpid(child, null, 0)
                Set(AtomicLong.FromPtr(&mayEnd))
            }

            print("the parent's {r.Value()}")
            """;
        var run = Toolchain.Run(toolchain.Build(Built(program, toolchain.Runtime), "static-fork"), "0", "4");
        Assert.Equal((0, "computes|computes|the child's 7|the parent's 7", ""), (run.Code, string.Join('|', run.Output), run.Error));
    }

    /// <summary>Y14: the blocks of a kept value count among those held, as the runtime's own do.</summary>
    [Fact]
    public void The_blocks_of_a_value_a_first_read_computes_count_as_held()
    {
        const string program = """
            List<int> Made() {
                mut made = List<int>()
                for i in 0..<100000 {
                    made.Add(i)
                }

                return made
            }

            class T {
                pub static List<int> A = Made()
            }

            before = Allocator.Held()
            count = T.A.Count
            held = Allocator.Held() - before
            again = T.A.Count
            more = Allocator.Held() - before
            print("{count} {held >= 400000 && held < 1000000}")
            print("{again} {more == held}")
            """;
        var run = Toolchain.Run(toolchain.Build(Built(program, ListTests.Bytes()), "static-held"));
        Assert.Equal((0, "100000 true|100000 true", ""), (run.Code, string.Join('|', run.Output), run.Error));
    }

    private static EmittedProgram Built(string program, CheckedRuntime runtime)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), ["raw", "native"], runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return compilation.Program;
    }

    [Fact]
    public void Each_built_in_call_that_waits_is_one_that_reaches_outside()
    {
        // a wait that `Reaching` lacked would be one that pure code may make
        Assert.True(ThrowSets.Waiting.Count >= 30, $"only {ThrowSets.Waiting.Count} kinds");
        Assert.Empty(ThrowSets.Waiting.Except(ThrowSets.Reaching));

        // and one that reaches outside waits, or stands here with what it does in place of waiting: it writes, sends, or reads and sets what the process or the value holds
        CallKind[] others =
        [
            CallKind.CacheRemove, CallKind.CacheClear, CallKind.Print, CallKind.ErrorPrint, CallKind.Log, CallKind.ActorSend, CallKind.StdoutClearScreen,
            CallKind.CommandNew, CallKind.CommandAdd, CallKind.CommandArgs, CallKind.CommandStream, CallKind.CommandInput, CallKind.CommandTimeout,
            CallKind.TcpSetReadTimeout, CallKind.TcpSetWriteTimeout, CallKind.TcpSetAcceptTimeout, CallKind.TcpSplit, CallKind.TcpSetNoDelay,
            CallKind.EnvironmentArgs, CallKind.EnvironmentVariable, CallKind.EnvironmentExit, CallKind.EnvironmentCurrentDirectory, CallKind.EnvironmentProcessPath,
            CallKind.SecureRandom, CallKind.RetryCount, CallKind.EveryInterval,
        ];
        Assert.Equal(ThrowSets.Reaching.Except(ThrowSets.Waiting).Order(), others.Order());
    }
}
