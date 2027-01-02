using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> A connection, a listener or a file that goes into another actor, which <c>move</c> alone takes there (U12, S5), and the two
/// halves of a connection that <c>Split()</c> gives (S9), program by program (<see cref="Rows"/>, which <c>SelfHostTests</c> gives stage 1
/// too): what is an error, and at which line.
/// </summary>
public sealed class MovedHandleTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>What stands before the statements of a row: the actors that take a handle, and the function whose body the row is.</summary>
    private const string Head = """
        actor Shop {
            pub void Stream(TcpStream s) {
                Shut(s)
            }

            pub void Door(TcpListener l) {
                print(l.Port)
            }

            pub void Log(File f) {
                f.Close() else {
                    IoError e => print(e)
                }
            }

            pub void Reads(TcpReader r) {
                r.Close() else {
                    IoError e => print(e)
                }
            }

            pub void Writes(TcpWriter w) {
                w.Close() else {
                    IoError e => print(e)
                }
            }

            pub void Both(TcpHalves h) {
                Reads(h.Reader)
                Writes(h.Writer)
            }

            pub void All(List<TcpStream> all) {
                print(all.Count)
            }

            pub void Named(Guest g) {
                print(g.Name)
            }

            pub void Asked(HttpRequest r) {
                print(r.Method)
            }

            pub int Run((int) => int f) => f(1)

            pub TcpStream? Give() => null

            pub void Kept(Room r) {
                Shut(r.Stream)
            }
        }

        actor Talk(TcpStream s) {
            pub void Done() {
                Shut(s)
            }
        }

        data Guest(string Name, TcpStream Stream)

        class Room(TcpStream Stream)

        void Shut(TcpStream s) {
            s.Close() else {
                IoError e => print(e)
            }
        }

        void Keep(move TcpStream s) {
            Shut(s)
        }

        data Hashed(TcpStream Stream, Sha256 Hash)

        void Kept(move Hashed h) {
            Shut(h.Stream)
        }

        void | IoError Row(TcpStream lent, move TcpStream given, TcpListener door, bool some) {
            shop = spawn Shop()
            print(shop)

        """;

    /// <summary>
    /// The rows, each a line <c>== what it is</c> and the statements of the function <see cref="Head"/> opens; an error stands as its id in a
    /// comment at the end of its line.
    /// </summary>
    private const string Table = """
        == each handle goes with `move`
            shop.Stream(move given)
            made = TcpListener.Bind("127.0.0.1:0")
            shop.Door(move made)
            shop.Log(move File.Open("a"))
        == a stream with no word
            s = door.Accept()
            shop.Stream(s) // send-needs-word
        == a stream with `copy`
            s = door.Accept()
            shop.Stream(copy s) // send-needs-word
        == a file with no word
            f = File.Open("a")
            shop.Log(f) // send-needs-word
        == a list of streams with `copy`
            s = door.Accept()
            all = [s]
            shop.All(copy all) // send-needs-word
        == a stream that a call gives stands with no word
            shop.Give() // send-needs-word
        == a function that holds a stream
            shop.Run(n => { // send-needs-word
                Shut(lent)
                return n
            })
        == a use after the move
            s = door.Accept()
            shop.Stream(move s)
            Shut(s) // used-after-move
        == a use of another name for the stream
            s = door.Accept()
            other = s
            shop.Stream(move s)
            Shut(other) // used-after-move
        == the name is given another stream
            mut s = door.Accept()
            shop.Stream(move s)
            s = door.Accept()
            Shut(s)
        == a listener goes on after a connection of it moved
            own = TcpListener.Bind("127.0.0.1:0")
            s = own.Accept()
            shop.Stream(move s)
            print(own.Port)
        == a connection goes on after its listener moved
            own = TcpListener.Bind("127.0.0.1:0")
            s = own.Accept()
            shop.Door(move own)
            Shut(s)
        == a connection taken in a loop moves in each round
            while some {
                s = door.Accept() else {
                    IoError e => return
                }

                shop.Stream(move s)
            }
        == a connection from before the loop moves once
            s = door.Accept()
            while some {
                shop.Stream(move s) // used-after-move
            }
        == a match gives one connection or the other
            s = match door.Accept() {
                TcpStream t => t
                IoError e => given
            }
            shop.Stream(move s)
            Shut(given) // used-after-move
        == a parameter that is not written `move`
            shop.Stream(move lent) // move-reachable
        == a list with a parameter in it
            all = [lent]
            shop.All(move all) // move-reachable
        == a list ends the names of its items
            s = door.Accept()
            all = [s]
            shop.All(move all)
            Shut(s) // used-after-move
        == a `data` value ends the name of its field
            s = door.Accept()
            shop.Named(move Guest("a", s))
            Shut(s) // used-after-move
        == an instance that holds a stream goes with `move`
            s = door.Accept()
            shop.Kept(move Room(s))
        == an instance that holds a stream ends the name of its field
            s = door.Accept()
            room = Room(s)
            shop.Kept(move room)
            Shut(s) // used-after-move
        == an instance that holds a stream with `copy`
            s = door.Accept()
            room = Room(s)
            shop.Kept(copy room) // send-needs-word
        == a function takes it with `move`
            s = door.Accept()
            Keep(move s)
            Shut(s) // used-after-move
        == a function takes it with no word
            s = door.Accept()
            Keep(s) // move-at-call
        == the two halves move one after the other
            halves = given.Split()
            shop.Reads(move halves.Reader)
            shop.Writes(move halves.Writer)
        == the half that stays is still there
            halves = given.Split()
            shop.Reads(move halves.Reader)
            halves.Writer.Close()
        == the half that moved is not
            halves = given.Split()
            shop.Reads(move halves.Reader)
            halves.Reader.Close() // used-after-move
        == a half moves once
            halves = given.Split()
            shop.Writes(move halves.Writer)
            shop.Writes(move halves.Writer) // used-after-move
        == a half that moved on one path
            halves = given.Split()
            if some {
                shop.Writes(move halves.Writer)
            }

            halves.Reader.Close()
            halves.Writer.Close() // used-after-move
        == both at once
            halves = given.Split()
            shop.Both(move halves)
            halves.Reader.Close() // used-after-move
        == both after one of them moved
            halves = given.Split()
            shop.Reads(move halves.Reader)
            shop.Both(move halves) // used-after-move
        == another name for a half
            halves = given.Split()
            reader = halves.Reader
            shop.Reads(move halves.Reader)
            halves.Writer.Close()
            reader.Close() // used-after-move
        == the stream after its halves moved
            halves = given.Split()
            shop.Both(move halves)
            Shut(given)
        == the halves of a parameter
            halves = lent.Split()
            shop.Both(move halves)
        == a half has the calls of its side
            halves = given.Split()
            mut into = Bytes()
            halves.Reader.SetReadTimeout(1s)
            halves.Reader.Fill(mut into)
            halves.Reader.Consume(0)
            n = halves.Reader.Read(mut into, 1)
            print(n)
            halves.Writer.SetWriteTimeout(1s)
            halves.Writer.Write(into)
            halves.Writer.ShutdownWrite()
        == the half that reads writes nothing
            halves = given.Split()
            halves.Reader.Write("a".Bytes) // unknown-name
        == the half that reads ends no writes
            halves = given.Split()
            halves.Reader.ShutdownWrite() // unknown-name
        == the half that writes reads nothing
            halves = given.Split()
            mut into = Bytes()
            halves.Writer.Fill(mut into) // unknown-name
        == a half has no halves
            halves = given.Split()
            halves.Reader.Split() // unknown-name
        == a listener has no halves
            door.Split() // unknown-name
        == a `spawn` that no restart follows
            talk = spawn Talk(move given) on crash stop
            talk.Done()
        == a `spawn` whose policy can restart
            talk = spawn Talk(move given) // restart-needs-copy
            talk.Done()
        == a `spawn` with no word
            s = door.Accept()
            talk = spawn Talk(s) on crash stop // send-needs-word
            talk.Done()
        == a block takes it with `move`
            attempt {
                Keep(move given)
            } else {
                Crashed c => print("crashed")
            }
        == a block names it with no word
            attempt {
                Shut(given) // capture-needs-word
            } else {
                Crashed c => print("crashed")
            }
        == a block takes a handle and a hasher in one value
            both = Hashed(given, Sha256.New())
            attempt {
                Kept(move both) // not supported
            } else {
                Crashed c => print("crashed")
            }
        == the code after a block that took it
            attempt {
                Keep(move given)
            } else {
                Crashed c => print("crashed")
            }
            Shut(given) // used-after-move
        == a statement of a `parallel` block takes it with `move`
            parallel {
                Keep(move given)
                print("beside")
            }
        == a statement takes a handle and a hasher in one value
            both = Hashed(given, Sha256.New())
            parallel {
                Kept(move both) // not supported
                print("beside")
            }
        == a statement names it with no word
            parallel {
                Shut(given) // capture-needs-word
                print("beside")
            }
        == a block takes the variable of a loop
            all = [door.Accept()]
            for s in all {
                attempt {
                    Keep(move s) // not supported
                } else {
                    Crashed c => print("crashed")
                }
            }
        == the body of a `retry` takes it
            retry 3 {
                Keep(move given) // not supported
            } else {
                print("three runs")
            }
        == a request of the library stays
            r = HttpRequest.Read(given) else {
                HttpError e => return
            }
            shop.Asked(r) // not supported
        """;

    private static readonly IReadOnlyList<(string What, string Statements)> Programs =
        [.. $"\n{Table}".Split("\n== ", StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split('\n', 2)).Select(p => (p[0], p[1]))];

    /// <summary>What each row of the table is, in its order.</summary>
    internal static readonly IReadOnlyList<string> Rows = [.. Programs.Select(p => p.What)];

    public static TheoryData<string> Whats()
    {
        var data = new TheoryData<string>();
        foreach (var row in Rows)
        {
            data.Add(row);
        }

        return data;
    }

    /// <summary>The program of the row <paramref name="what"/>, and the errors its comments name, each with its line.</summary>
    internal static (string Program, List<(string Id, int Line)> Errors) ProgramOf(string what)
    {
        var program = $"{Head}{Programs.Single(p => p.What == what).Statements}\n}}\n";
        var errors = program.Split('\n').Select((line, at) => (Parts: line.Split(" // "), Line: at + 1)).Where(l => l.Parts.Length > 1).Select(l => (l.Parts[^1], l.Line)).ToList();
        return (program, errors);
    }

    /// <summary>
    /// An error of a handle names what to write instead, where <c>copy</c>, the word of an instance, gives none (U12, S5, S9): the word or the
    /// type alone is held, since the wording of a text is free (E2).
    /// </summary>
    [Theory]
    [InlineData("a stream that a call gives stands with no word", "`move`")]
    [InlineData("a parameter that is not written `move`", "a parameter written `move`")]
    [InlineData("the half that reads writes nothing", "`TcpWriter`")]
    [InlineData("the half that writes reads nothing", "`TcpReader`")]
    public void An_error_of_a_handle_says_what_to_write(string what, string says) =>
        Assert.Contains(says, Assert.Single(Builder.Compile(SourceText.FromString("program.kz", ProgramOf(what).Program), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted, d => d.Kind != DiagnosticKind.Warning).Message, StringComparison.Ordinal);

    /// <summary>V9, S9: what <c>Split()</c> gives is a type of <c>std/</c> that every file sees, so a file declares none of its name.</summary>
    [Fact]
    public void A_file_declares_no_type_of_the_name_of_the_two_halves() => Assert.Equal([("redeclared", 1)], Errors("data TcpHalves\nprint(1)\n"));

    private List<(string Id, int Line)> Errors(string program) =>
        Builder.Compile(SourceText.FromString("program.kz", program), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted
            .Where(d => d.Kind != DiagnosticKind.Warning).Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line)).ToList();

    [Theory]
    [MemberData(nameof(Whats))]
    public void A_program_that_moves_a_handle_has_the_errors_its_comments_name(string what)
    {
        var (program, errors) = ProgramOf(what);
        Assert.Equal(errors, Errors(program));
    }

    /// <summary>
    /// S9 (issue K1177): on Windows the second descriptor of a split stream is made from a <c>WSAPROTOCOL_INFOW</c> of 628 bytes, which the
    /// system writes into the page of the thread. The words that the page keeps beside it, the two functions of a write of its own at 3072 and
    /// 3080, and the byte behind it are written before that call and read after it. The struct stood at 2624, taken for one of 372 bytes, and
    /// the system wrote over both words. The program is built for Windows on every system and run there.
    /// </summary>
    [Fact]
    public void The_split_of_a_stream_on_windows_writes_over_nothing_its_thread_keeps()
    {
        const string text = """
            void | IoError Main() {
                listener = TcpListener.Bind("127.0.0.1:0")
                near = TcpStream.Connect("127.0.0.1:{listener.Port}")
                far = listener.Accept()
                halves = near.Split()
                halves.Writer.Write("abc".Bytes)
                halves.Writer.Close()
                mut bytes = Bytes()
                print("read {far.Read(mut bytes, 10)}")
                far.Close()
                halves.Reader.Close()
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        const string path = "runtime/windows/windows.kz";
        const string asked = "        if WSADuplicateSocketW(";
        const string made = "        long made = WSASocketW(-1, -1, -1, Ptr<void>(page + 3200), ";
        const string keeps = """
                    long began = *Ptr<long>(page + 3072)
                    long finish = *Ptr<long>(page + 3080)
                    *Ptr<long>(page + 3072) = 7
                    *Ptr<long>(page + 3080) = 7
                    page[3828] = 7

            """;
        const string reads = """
                    bool whole = *Ptr<long>(page + 3072) == 7 && *Ptr<long>(page + 3080) == 7 && page[3828] == 7
                    *Ptr<long>(page + 3072) = began
                    *Ptr<long>(page + 3080) = finish
                    if !whole {
                        return -1450
                    }


            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], ListTests.EditedFor(Target.Windows, [(path, asked, keeps + asked), (path, made, reads + made)]), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget == Target.Windows)
        {
            var run = Toolchain.Run(toolchain.Build(compilation.Program, "split-page"));
            Assert.Equal((0, "read 3", ""), (run.Code, string.Join('\n', run.Output), run.Error));
        }
    }

    [Fact]
    public void The_table_holds_programs_with_each_error_and_programs_without_one()
    {
        var found = Rows.Select(ProgramOf).Select(p => p.Errors).ToList();
        foreach (var id in new[] { ErrorIds.SendNeedsWord, ErrorIds.UsedAfterMove, ErrorIds.MoveReachable, ErrorIds.MoveAtCall, ErrorIds.RestartNeedsCopy, ErrorIds.CaptureNeedsWord, ErrorIds.UnknownName })
        {
            Assert.Contains(found, errors => errors.Any(e => e.Id == id));
        }

        Assert.True(found.Count(errors => errors.Count == 0) >= 13, "fewer than 13 programs of the table build");
    }
}
