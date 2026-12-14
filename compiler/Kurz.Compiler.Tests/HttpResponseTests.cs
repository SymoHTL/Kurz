using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions of the server's writer of responses (W8; design record, section 12) that no corpus case pins: a status outside
/// 200 to 599 stops the program, a `1xx` among them, and so does a `205` given a body by <c>Text</c> or <c>Bytes</c>, and a streamed
/// response of a status without a body (W11), which a case cannot hold since the error line names the line of std/ that throws; the
/// member of a stream that std/'s writer of a streamed response calls and no program sees; a file whose
/// size changes between the head and the body, which a program cannot time, read through a function an edited std/ adds; a
/// build for Windows, which lays out a program whose write reaches the socket through std/; and the line of the program that a
/// guarded side of that write carries, which an edited std/ adds.
/// </summary>
public sealed class HttpResponseTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime) => Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);

    /// <summary>
    /// std/ with <c>HttpResponse.SendFileOf</c>, which sends the file at a path as the body of a head that gave it
    /// <c>length</c> bytes, as a file whose size was read before it changed.
    /// </summary>
    private static readonly Lazy<CheckedRuntime> WithSendFile = new(() => ListTests.Edited(("std/std.kz", "    pub void | IoError Write(TcpStream stream) {\n", """
            pub static void | IoError SendFileOf(TcpStream stream, string path, long length) => HttpSendFile(stream, HttpNoBytes(), path, length, false)

            pub void | IoError Write(TcpStream stream) {

        """)));

    [Theory]
    [InlineData("Text(600, \"x\")", 600)]
    [InlineData("Bytes(99, \"x\".Bytes)", 99)]
    [InlineData("Empty(100)", 100)]
    [InlineData("Text(199, \"x\")", 199)]
    [InlineData("Empty(-1)", -1)]
    [InlineData("File(1000, \"x.txt\")", 1000)]
    [InlineData("Stream(600, (HttpWriter w) => w.Write(\"x\"))", 600)]
    public void A_status_outside_200_to_599_stops_the_program_with_its_text(string make, int status)
    {
        // the edges 200 and 599 make a response, the positive control; the status past them is thrown from std/, and nothing after it
        // runs
        var text = $"""
            print(HttpResponse.Empty(200).Status)
            print(HttpResponse.Empty(599).Status)
            HttpResponse.{make}
            print("after")
            """;
        var compilation = Compile(text, toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "http-response-status"));
        Assert.Equal(1, code);
        Assert.Equal(["200", "599"], output);
        var lines = error.Split('\n');
        Assert.StartsWith("error: thrown at std/std.kz:", lines[0], StringComparison.Ordinal);
        Assert.Equal([$"status {status} is outside 200 to 599", ""], lines[1..]);
    }

    [Theory]
    [InlineData("Text(205, \"x\")")]
    [InlineData("Bytes(205, \"x\".Bytes)")]
    public void A_205_given_a_body_by_Text_or_Bytes_stops_the_program_with_its_text(string make)
    {
        // an empty 205 from each of the four functions, a file's among them, whose length is taken when it is written, makes a
        // response, the positive control; a body given with it is thrown from std/ (design record, section 12: the owner,
        // 2026-11-02, Q14, and the reading said back with it, assumed), and nothing after it runs
        var text = $"""
            print(HttpResponse.Text(205, "").Status)
            print(HttpResponse.Bytes(205, Bytes()).Status)
            print(HttpResponse.Empty(205).Status)
            print(HttpResponse.File(205, "none.txt").Status)
            HttpResponse.{make}
            print("after")
            """;
        var compilation = Compile(text, toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "http-response-205"));
        Assert.Equal(1, code);
        Assert.Equal(["205", "205", "205", "205"], output);
        var lines = error.Split('\n');
        Assert.StartsWith("error: thrown at std/std.kz:", lines[0], StringComparison.Ordinal);
        Assert.Equal(["status 205 takes no body", ""], lines[1..]);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(199)]
    [InlineData(204)]
    [InlineData(205)]
    [InlineData(304)]
    public void A_streamed_response_of_a_status_without_a_body_stops_the_program_with_its_text(int status)
    {
        // W11 (section 12, the owner, 2026-11-04, #110, comment 6643368937, Q2 of comment 6623201585): a status that has no body, 100
        // to 199, 204, 205 or 304, is thrown from std/ at `Stream`, and nothing after it runs; 200, 206 and 599 beside them, the positive control, make one
        var text = $"""
            print(HttpResponse.Stream(200, (HttpWriter w) => w.Write("x")).Status)
            print(HttpResponse.Stream(206, (HttpWriter w) => w.Write("x")).Status)
            print(HttpResponse.Stream(599, (HttpWriter w) => w.Write("x")).Status)
            HttpResponse.Stream({status}, (HttpWriter w) => w.Write("x"))
            print("after")
            """;
        var compilation = Compile(text, toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "http-response-stream-status"));
        Assert.Equal(1, code);
        Assert.Equal(["200", "206", "599"], output);
        var lines = error.Split('\n');
        Assert.StartsWith("error: thrown at std/std.kz:", lines[0], StringComparison.Ordinal);
        Assert.Equal([$"status {status} has no body to stream", ""], lines[1..]);
    }

    [Fact]
    public void The_no_delay_std_sets_on_a_streamed_response_is_no_member_a_program_sees()
    {
        // W11 (assumed, section 12): std/'s writer sets `TCP_NODELAY` through a member of the stream that std/'s checker alone resolves;
        // in a program it is `unknown-name`, as any member a stream lacks, beside `ShutdownWrite`, the positive control, which builds
        const string text = """
            void | IoError Use() {
                listener = TcpListener.Bind("127.0.0.1:0")
                s = TcpStream.Connect("127.0.0.1:{listener.Port}")
                s.ShutdownWrite()
                s.SetNoDelay(true)
            }

            Use() else {
                IoError e => print(e)
            }
            """;
        var compilation = Compile(text, toolchain.Runtime);
        var errors = compilation.Diagnostics.Sorted.Select(d => (d.Id, d.Line)).ToList();
        Assert.Equal([("unknown-name", 5)], errors);
    }

    [Fact]
    public void A_file_whose_size_changed_since_its_head_is_invalid_data_and_no_byte_past_that_size_is_sent()
    {
        // the file holds 9 bytes: as long as its head said, all of it, the positive control; shorter than its head said, the 9 bytes
        // and then the error, as the peer can tell from the length; longer, the error before a piece past the length is sent
        const string text = """
            void | IoError Send(long length) {
                File.WriteAll("changed.txt", "file body".Bytes)
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                HttpResponse.SendFileOf(server, "changed.txt", length) else {
                    IoError e => print(e)
                }

                server.ShutdownWrite()
                mut got = Bytes()
                while client.Read(mut got, 65536) > 0 {
                }

                print(got.Count)
                File.Delete("changed.txt")
            }

            void | IoError All() {
                Send(9)
                Send(20)
                Send(3)
            }

            All() else {
                IoError e => print(e)
            }
            """;
        var compilation = Compile(text, WithSendFile.Value);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "http-response-changed-file"));
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(["9", "invalid data: changed.txt", "9", "invalid data: changed.txt", "0"], output);
    }

    [Fact]
    public void A_build_for_windows_lays_out_a_program_whose_write_reaches_a_socket_through_std()
    {
        // S11 with W8 (the owner, 2026-12-12, issue 775, comment 7659105967): `Write` and `WriteHead` are std/'s, and their writes to the
        // socket lie calls deep in std/, which a build for Windows lays out through the calls of Winsock
        const string text = """
            print(1)
            void | IoError Send(TcpStream s) {
                r = HttpResponse.Text(200, "hi")
                r.Write(s)
                r.WriteHead(s)
            }

            TcpStream? none = null
            if none != null {
                Send(none) else {
                    IoError e => print(e)
                }
            }
            """;
        var windows = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        Assert.Contains("@WSASend(", windows.Program.Ir, StringComparison.Ordinal);
        Assert.NotNull(Compile(text, Builder.CheckRuntime(Target.Linux)).Program);
    }

    [Theory]
    [InlineData("first", 1)]
    [InlineData("lambda", 2)]
    [InlineData("capture", 3)]
    [InlineData("default", 9)]
    [InlineData("constructor", 9)]
    public void A_guarded_side_in_the_write_a_lambda_reaches_carries_the_line_of_the_statement_that_made_the_lambda(string made, int line)
    {
        // T40, R18, as the emitter's comment cites them, the response's write W8's: a lambda, one that reads a variable among them, the defaults of a class's body and a constructor are emitted
        // after the function they are made in or first needed by, and the code of std/ they reach carries the program's statement that
        // made or needed them, never the one of the function emitted before them, which the functions of the runtime queued after the
        // program's last statement made line 0; the second reaches std/ from its lambda alone, at a line no other part of the program
        // stands on. The standard library the build is given starts the writer's write and the response's with a side of a conditional
        // that a test of a set guards (`GuardedWrite`), a function of its own named and placed in the line tables at that line, as
        // `f.main.guarded.3.1` is for line 3 of the program's own code (compiler/README.md)
        var stream = "HttpResponse.Stream(200, (HttpWriter w) => w.Write(\"x\"))";
        var text = made switch
        {
            "first" => $$"""
                print({{stream}}.Status)
                HttpResponse.Stream(304, (HttpWriter w) => w.Write("x"))
                print("after")
                """,
            "lambda" => """
                print(1)
                (TcpStream) => void | IoError reply = (TcpStream s) => HttpResponse.Text(200, "hi").Write(s)
                TcpStream? none = null
                if none != null {
                    reply(none) else {
                        IoError e => print(e)
                    }
                }
                """,
            "capture" => $$"""
                print(1)
                x = "x"
                r = HttpResponse.Stream(200, (HttpWriter w) => w.Write(x))
                print(r.Status)
                """,
            "default" => $$"""
                print(1)
                class Holder {
                    HttpResponse r = {{stream}}

                    pub int Status => r.Status
                }

                print(2)
                h = Holder()
                print(h.Status)
                """,
            _ => $$"""
                print(1)
                class Base(HttpResponse R)

                class Holder : Base {
                    pub Holder() : base({{stream}}) { }
                }

                print(2)
                h = Holder()
                print(h.R.Status)
                """,
        };
        Assert.All(GuardedWriteLines(text, []), lines => Assert.Equal((line, line), lines));
    }

    /// <summary>
    /// The runtime and the standard library of Linux, the writer's <c>Write</c> of bytes and the response's <c>Write</c> to a stream starting
    /// with a side of a conditional that a test of SSE4.1 guards, which a build for x86-64's baseline emits as a function of its own (T40,
    /// R18), for the line the code of std/ that a queued function reaches carries.
    /// </summary>
    private static readonly Lazy<CheckedRuntime> GuardedWrite = new(() => ListTests.EditedFor(Target.Linux, [
        ("std/std.kz", "    pub void | IoError Write(Bytes bytes) {\n        s = stream\n", "    pub void | IoError Write(Bytes bytes) {\n" + GuardedSide + "        s = stream\n"),
        ("std/std.kz", "    pub void | IoError Write(TcpStream stream) {\n        mut none = HttpNoBytes()\n", "    pub void | IoError Write(TcpStream stream) {\n" + GuardedSide + "        mut none = HttpNoBytes()\n"),
    ]));

    private const string GuardedSide = "        probe = X86.Sse41.IsSupported ? X86.Sse41.Extract(Vector128.Create(1, 2, 3, 4), 0) : 0\n        print(probe)\n";

    /// <summary>
    /// The program built with <see cref="GuardedWrite"/>: for the guarded side of each write it reaches, the line the name of the side's
    /// function carries and the line of its subprogram in the line tables; at least one.
    /// </summary>
    internal static List<(int Name, int Subprogram)> GuardedWriteLines(string text, string[] grants)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), grants, GuardedWrite.Value, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        List<(int, int)> sides = [.. Regex.Matches(compilation.Program.Ir, @"!DISubprogram\(name: ""(?:HttpWriter|HttpResponse)\.Write\.guarded"", linkageName: ""std\.(?:HttpWriter|HttpResponse)\.Write\.guarded\.([0-9]+)\.[0-9]+"", scope: [^,]*, file: ![0-9]+, line: ([0-9]+)")
            .Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))];
        Assert.NotEmpty(sides);
        return sides;
    }
}
