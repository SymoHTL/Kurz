using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The decisions on standard input (S22; design record, section 12) that no corpus case pins, since a case runs with nothing
/// on its standard input (chapter 0): the lines given to a program are read as a file's are, <c>\n</c> and <c>\r\n</c> ending a line
/// and taken off it, and the next read goes on where a loop that stopped left the one buffer of the process, through
/// <c>Stdin.ReadLine()</c>, <c>Stdin.Read(mut into, max)</c> and <c>Stdin.ReadAll()</c>, <c>ReadLine</c> giving <c>null</c> at the
/// end; a line that is not UTF-8 is <c>InvalidUtf8</c> and is taken, so that the next read gives the line after it; a read the system
/// fails with error 9 is the end of the input, as Rust's <c>handle_ebadf</c> reads it, and another failed read an <c>IoError</c>
/// naming <c>&lt;stdin&gt;</c>, after which the bytes a <c>ReadAll</c> took are the next read's; a closed descriptor 0, 1 or 2 is
/// <c>/dev/null</c> from the start, so that no file the program opens takes its number, and a <c>print</c> or an <c>eprint</c> the
/// system fails with error 9 counts as written; and a build for Windows lays out each of the four through the runtime of Windows,
/// which ends the input at a handle that is not open, a missing one's among them, fails a read without read access with
/// <c>PermissionDenied</c> and reads a console as UTF-8. Each program runs under the runtime of this machine, through <c>/bin/sh</c>,
/// which gives it its input, and on Windows, which has no <c>/bin/sh</c>, by itself, with its input as text where the test gives one
/// (<see cref="Ran"/>).
/// </summary>
public sealed class StdinTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime) => Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);

    /// <summary>
    /// The program built for this machine and started by <c>/bin/sh</c> as <c>exec "$0"</c> after <paramref name="input"/>, a shell
    /// command whose output is piped into it, or with the redirections <paramref name="redirect"/> given; its exit code, its lines and
    /// its error stream. On Windows, which has no <c>/bin/sh</c>, the program is started by itself with <paramref name="given"/>, the
    /// input's bytes as text, on its standard input, an empty pipe where the test gives no input (S11, S22); null there, once the build
    /// is held, where the test gives its input as a command alone or a redirection, which only the shell of Linux makes. Built against
    /// <paramref name="runtime"/> where the test gives one, else this machine's runtime.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error)? Ran(string text, string name, string input, string redirect = "", string? given = null, CheckedRuntime? runtime = null)
    {
        var compilation = Compile(text, runtime ?? toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget == Target.Windows && given is null && (input.Length > 0 || redirect.Length > 0))
        {
            return null;
        }

        var executable = toolchain.Build(compilation.Program, name);
        if (Builder.HostTarget == Target.Windows)
        {
            var (exit, printed, written) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" }, given);
            return (exit, Toolchain.Lines(printed), written);
        }

        var command = input.Length == 0 ? $"exec \"$0\" {redirect}" : $"{input} | {{ exec \"$0\" {redirect}; }}";
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", command, executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        return (code, Toolchain.Lines(output), error);
    }

    private const string Across = """
        void | IoError | InvalidUtf8 Run() {
            for line in Stdin.Lines() {
                print("line {line}")
                if line == "b" {
                    break
                }
            }

            match Stdin.ReadLine() {
                string l => print("next {l}")
                null => print("end")
                IoError e => print(e)
                InvalidUtf8 e => print(e)
            }

            mut into = Bytes()
            print(Stdin.Read(mut into, 2))
            print(string.FromUtf8(into))
            rest = Stdin.ReadAll()
            print(rest.Count)
            print(string.FromUtf8(rest))
            match Stdin.ReadLine() {
                string l => print("next {l}")
                null => print("end")
                IoError e => print(e)
                InvalidUtf8 e => print(e)
            }

            print(Stdin.ReadAll().Count)
        }

        Run() else {
            IoError e => print(e)
            InvalidUtf8 e => print(e)
        }
        """;

    [Fact]
    public void The_reads_after_a_loop_over_the_lines_go_on_where_it_stopped()
    {
        // S22: `\r\n` and `\n` end a line; the loop that broke left `c` in the one buffer, which `ReadLine` gives, `Read` takes two bytes
        // of what follows, `ReadAll` the rest with the last line that has no line break, and after it `ReadLine` gives `null` and
        // `ReadAll` no byte; on Windows the same bytes come through a pipe of their own
        if (Ran(Across, "stdin-across", "printf 'a\\r\\nb\\nc\\nxyz\\nlast'", given: "a\r\nb\nc\nxyz\nlast") is { } run)
        {
            Assert.True((0, "") == (run.Code, run.Error), $"exit {run.Code}: {run.Error}");
            Assert.Equal(["line a", "line b", "next c", "2", "xy", "6", "z", "last", "end", "0"], run.Output);
        }
    }

    [Fact]
    public void A_read_of_stdin_appends_to_its_list_as_a_files_read_does()
    {
        // S22 with S3: `Read` appends to the bytes `into` holds; a `max` of 0 takes nothing, before a fill and with bytes in the buffer,
        // and keeps them for the next read; a `max` below 0 raises `index-out-of-range` at its line
        const string text = """
            void | IoError | InvalidUtf8 Run() {
                mut into = "ab".Bytes
                print(Stdin.Read(mut into, 0))
                print(Stdin.Read(mut into, 3))
                print(string.FromUtf8(into))
                print(Stdin.Read(mut into, 0))
                print(Stdin.ReadAll().Count)
                int max = -1
                Stdin.Read(mut into, max)
            }

            Run() else {
                IoError e => print(e)
                InvalidUtf8 e => print(e)
            }
            """;
        if (Ran(text, "stdin-read", "printf 'xyz\\nw'", given: "xyz\nw") is { } run)
        {
            Assert.Equal(["0", "3", "abxyz", "0", "2"], run.Output);
            Assert.Equal(1, run.Code);
            Assert.StartsWith("error: index-out-of-range at program.kz:9", run.Error, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_line_that_is_not_utf8_is_taken_and_the_next_read_gives_the_line_after_it()
    {
        // S22 with T15: a loop ends at such a line with `InvalidUtf8`, whose `At` is the position in the line, and so does a
        // `ReadLine`; each takes the line, so that the read after it goes on with the next one. On Windows the build alone: the text
        // `Processes.Capture` gives a program carries no byte that is not UTF-8
        const string text = """
            void | IoError Run() {
                for line in Stdin.Lines() {
                    print(line)
                } else {
                    InvalidUtf8 u => print("bad line at {u.At}")
                }

                mut more = true
                while more {
                    match Stdin.ReadLine() {
                        string l => print("then {l}")
                        null => {
                            print("end")
                            more = false
                        }
                        IoError e => {
                            print(e)
                            more = false
                        }
                        InvalidUtf8 e => print("bad at {e.At}")
                    }
                }
            }

            Run() else {
                IoError e => print(e)
            }
            """;
        if (Ran(text, "stdin-invalid", "printf 'ok\\nab\\377\\nnext\\n\\376\\nafter\\n'") is { } run)
        {
            Assert.True((0, "") == (run.Code, run.Error), $"exit {run.Code}: {run.Error}");
            Assert.Equal(["ok", "bad line at 2", "then next", "bad at 0", "then after", "end"], run.Output);
        }
    }

    [Fact]
    public void A_closed_standard_input_is_the_end_of_the_input_and_another_failed_read_names_stdin()
    {
        // S22: a read of descriptor 0 open for writing alone gives the system's error 9, which is the end of the input, as Rust's
        // `handle_ebadf` reads it: the program prints what it prints with an empty input. A descriptor 0 the caller closed is
        // `/dev/null` from the start, which reads as empty too. The control is a read that fails otherwise, of a directory, 21, whose
        // `IoError` names the path `<stdin>` at each of the three. On Windows the redirections of Linux's shell hold the build alone
        // and the empty input runs; the forms of Windows are
        // `On_windows_a_missing_or_closed_standard_input_is_the_end_and_one_without_read_access_is_permission_denied`
        const string text = """
            match Stdin.ReadLine() {
                string l => print(l)
                null => print("end")
                IoError e => print(e)
                InvalidUtf8 e => print(e)
            }

            void | IoError Rest() {
                print(Stdin.ReadAll().Count)
                mut into = Bytes()
                print(Stdin.Read(mut into, 4))
            }

            Rest() else {
                IoError e => print(e)
            }

            void | IoError | InvalidUtf8 Lines() {
                for line in Stdin.Lines() {
                    print(line)
                }

                print("no line")
            }

            Lines() else {
                IoError e => print(e)
                InvalidUtf8 e => print(e)
            }
            """;
        if (Ran(text, "stdin-closed", "", "<&-") is { } closed)
        {
            Assert.True((0, "") == (closed.Code, closed.Error), $"exit {closed.Code}: {closed.Error}");
            Assert.Equal(["end", "0", "0", "no line"], closed.Output);
        }

        if (Ran(text, "stdin-write-only", "", "0>/dev/null") is { } writeOnly)
        {
            Assert.True((0, "") == (writeOnly.Code, writeOnly.Error), $"exit {writeOnly.Code}: {writeOnly.Error}");
            Assert.Equal(["end", "0", "0", "no line"], writeOnly.Output);
        }

        if (Ran(text, "stdin-directory", "", "< /") is { } directory)
        {
            Assert.True((0, "") == (directory.Code, directory.Error), $"exit {directory.Code}: {directory.Error}");
            Assert.Equal(["is a directory: <stdin>", "is a directory: <stdin>", "is a directory: <stdin>"], directory.Output);
        }

        if (Ran(text, "stdin-closed-control", "") is { } empty)
        {
            Assert.True((0, "") == (empty.Code, empty.Error), $"exit {empty.Code}: {empty.Error}");
            Assert.Equal(["end", "0", "0", "no line"], empty.Output);
        }
    }

    [Theory]
    [InlineData("<&-", "standard-0", 0)]
    [InlineData(">&-", "standard-1", 1)]
    [InlineData("2>&-", "standard-2", 2)]
    public void A_closed_standard_descriptor_is_dev_null_from_the_start_so_no_file_takes_its_number(string redirect, string name, int fd)
    {
        // S22, A1, A17: a descriptor 0, 1 or 2 the caller closed is opened again on `/dev/null` before the first statement (section
        // 12), so the file the program opens next takes another number: a read of `Stdin` is the end, and the line of a `print` or an
        // `eprint` goes to `/dev/null`, not into the file, which stays empty. Without the step the file took the closed number, and the
        // read gave the file's line or the line went into the file. The control is each program with its descriptors open. On Windows,
        // whose runtime opens no `NUL` in the place of a missing standard input, the build alone and the control
        var text = fd switch
        {
            0 => $$"""
                void | IoError | InvalidUtf8 Run() {
                    File.WriteAll("{{name}}.txt", "a line of the file".Bytes)
                    f = File.Open("{{name}}.txt")
                    match Stdin.ReadLine() {
                        string l => print("read {l}")
                        null => print("end")
                        IoError e => print(e)
                        InvalidUtf8 e => print(e)
                    }

                    f.Close()
                    File.Delete("{{name}}.txt")
                }

                Run() else {
                    IoError e => print(e)
                    InvalidUtf8 e => print(e)
                }
                """,
            _ => $$"""
                void | IoError Run() {
                    f = File.Create("{{name}}.txt")
                    {{(fd == 1 ? "print" : "eprint")}}("a line")
                    f.Close()
                    {{(fd == 1 ? "eprint" : "print")}}(File.ReadAll("{{name}}.txt").Count)
                    File.Delete("{{name}}.txt")
                }

                Run() else {
                    IoError e => {{(fd == 1 ? "eprint" : "print")}}(e)
                }
                """,
        };
        if (Builder.HostTarget == Target.Windows && fd != 0)
        {
            // A1, A17 on Windows: nothing opens a standard handle again, and a file the program opens takes a handle of its own, never
            // standard output's or error's, so the line goes where its stream goes and the file stays empty; a standard handle the caller
            // closes is a redirection of the shell of Linux, and the run with it is Linux's alone
            var built = Compile(text, toolchain.Runtime);
            Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(built.Program, name + "-control"));
            Assert.Equal(0, code);
            Assert.Equal(fd == 1 ? ["a line"] : ["0"], output);
            Assert.Equal(fd == 1 ? "0\n" : "a line\n", error);
            return;
        }

        if (Ran(text, name, "", redirect) is { } closed)
        {
            switch (fd)
            {
                case 0:
                    Assert.True((0, "") == (closed.Code, closed.Error), $"exit {closed.Code}: {closed.Error}");
                    Assert.Equal(["end"], closed.Output);
                    break;
                case 1:
                    Assert.True((0, "0\n") == (closed.Code, closed.Error), $"exit {closed.Code}: {closed.Error}");
                    Assert.Empty(closed.Output);
                    break;
                default:
                    Assert.True((0, "") == (closed.Code, closed.Error), $"exit {closed.Code}: {closed.Error}");
                    Assert.Equal(["0"], closed.Output);
                    break;
            }
        }

        if (Ran(text, name + "-control", "") is { } open)
        {
            Assert.Equal(0, open.Code);
            Assert.Equal(fd switch { 0 => ["end"], 1 => ["a line"], _ => ["0"] }, open.Output);
            Assert.Equal(fd switch { 0 => "", 1 => "0\n", _ => "a line\n" }, open.Error);
        }
    }

    [Theory]
    [InlineData("1</dev/null", "print", "eprint")]
    [InlineData("2</dev/null", "eprint", "print")]
    public void A_print_or_eprint_the_system_fails_with_error_9_counts_as_written(string redirect, string refused, string after)
    {
        // A1, A17: a write to a descriptor open for reading alone gives the system's error 9, which counts as written whole, as Rust's
        // `handle_ebadf` reads it for its `Stdout` and `Stderr` (section 12): the program goes on and ends with 0, where
        // `print-failed` ended it with 1. A closed pipe still raises `print-failed` (EmitterTests)
        var text = $"{refused}(\"into nothing\")\n{after}(\"after\")\n";
        if (Builder.HostTarget == Target.Windows)
        {
            // Linux alone, assumed in section 12: on Windows this checks only that the program builds
            Assert.NotNull(Compile(text, toolchain.Runtime).Program);
            return;
        }

        if (Ran(text, refused + "-ebadf", "", redirect) is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(after == "print" ? ["after"] : [], run.Output);
            Assert.Equal(after == "eprint" ? "after\n" : "", run.Error);
        }
    }

    [Fact]
    public void A_ReadAll_that_fails_part_way_keeps_the_bytes_it_took_for_the_next_read()
    {
        // S22: standard input a stream whose other end sends a line and more, then resets it: `ReadLine` takes the line and leaves the rest
        // in the reader's buffer, `ReadAll` takes that rest, and its read fails on the reset; the bytes it took go back to the buffer, so
        // that the next `ReadLine` gives them as the last line, and the one after it the end. The control ends the stream with no reset,
        // where `ReadAll` gives the rest and each `ReadLine` after it the end
        const string text = """
            void Line() {
                match Stdin.ReadLine() {
                    string l => print(l)
                    null => print("end")
                    IoError e => print(e)
                    InvalidUtf8 e => print(e)
                }
            }

            Line()
            match Stdin.ReadAll() {
                Bytes b => print(b.Count)
                IoError e => print(e)
            }

            Line()
            Line()
            """;
        if (Builder.HostTarget == Target.Windows)
        {
            // the stream `python3` puts on descriptor 0 by `execv`, of Linux: the build alone
            Assert.NotNull(Compile(text, toolchain.Runtime).Program);
            return;
        }

        var reset = OverStream(text, "stdin-kept", reset: true);
        Assert.True((0, "") == (reset.Code, reset.Error), $"exit {reset.Code}: {reset.Error}");
        Assert.Equal(["first", "connection reset: <stdin>", "rest of it", "end"], reset.Output);

        var ended = OverStream(text, "stdin-ended", reset: false);
        Assert.True((0, "") == (ended.Code, ended.Error), $"exit {ended.Code}: {ended.Error}");
        Assert.Equal(["first", "10", "end", "end"], ended.Output);
    }

    /// <summary>
    /// The program built for this machine and started with a stream as its standard input: <c>python3</c>, the one of the image the
    /// <c>gates</c> job runs in, which no file pins (HAZARD #15), connects to a listener of the test, puts the connection on descriptor 0
    /// and runs the program in its place. The listener sends <c>first\nrest of it</c>, waits
    /// half a second, so that the program's <c>ReadAll</c> waits on its read, and then resets the connection (<paramref name="reset"/>,
    /// a close that lingers 0 seconds) or closes it. Built against <paramref name="runtime"/> where the test gives one, else this
    /// machine's runtime.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error) OverStream(string text, string name, bool reset, CheckedRuntime? runtime = null)
    {
        var compilation = Compile(text, runtime ?? toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var other = Task.Run(() =>
        {
            using var stream = listener.AcceptSocket();
            stream.Send("first\nrest of it"u8);
            Thread.Sleep(500);
            if (reset)
            {
                stream.LingerState = new LingerOption(true, 0);
            }

            stream.Close();
        });
        const string wrapper = "import os, socket, sys; s = socket.create_connection(('127.0.0.1', int(sys.argv[2]))); os.dup2(s.fileno(), 0); os.execv(sys.argv[1], [sys.argv[1]])";
        var (code, output, error) = Processes.Capture("python3", ["-c", wrapper, executable, port.ToString(System.Globalization.CultureInfo.InvariantCulture)], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        Assert.True(other.Wait(TimeSpan.FromSeconds(30)), "the listener did not end");
        return (code, Toolchain.Lines(output), error);
    }

    /// <summary>The lines of a program that reads standard input in the code of an <c>attempt</c> that crashes at the given line, then after it.</summary>
    private const string Crashing = """
        string Text(Bytes bytes) {
            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => "?"
            }

            return text
        }

        string Read(int count) {
            mut bytes = Bytes()
            n = Stdin.Read(mut bytes, count) else {
                IoError e => return "{e.Kind}"
            }

            return "{n} {Text(bytes)}"
        }

        void Line(string at) {
            match Stdin.ReadLine() {
                string l => print("{at} {l}")
                null => print("{at} end")
                IoError e => print(e)
                InvalidUtf8 e => print(e)
            }
        }

        void Rest() {
            match Stdin.ReadAll() {
                Bytes b => print(b.Count)
                IoError e => print(e)
            }
        }

        v = attempt {
            FIRST
            l = [1, 2]
            print(l[5])
            return 0
        } else {
            Crashed c => -1
        }

        print(v)
        AFTER
        """;

    /// <summary>The line of the crash of the code of <see cref="Crashing"/>'s <c>attempt</c>.</summary>
    private const int CrashingLine = 37;

    /// <summary>The program <see cref="Crashing"/> with <paramref name="first"/>, one line, in the code of its <c>attempt</c> and <paramref name="after"/> after it.</summary>
    private static string Crashed(string first, string after) =>
        Crashing.Replace("FIRST", first, StringComparison.Ordinal).Replace("AFTER", after, StringComparison.Ordinal);

    [Theory]
    [InlineData("read")]
    [InlineData("line")]
    public void The_buffer_of_stdin_first_made_in_code_that_crashed_outlives_the_crash(string kind)
    {
        // S22, S3, S16 (issue K771): the buffer of standard input's reader, made at its first fill or pull, here in the code of an
        // `attempt` that crashes after it, stands in the heap of that reader, which lives as long as the process, as `Stdin` does
        // (the runtime's `StdinAllocate`), so that the reads after the block take the bytes that fill or pull read: a `Read` of 2 that
        // fills the buffer with all ten bytes (`read`), and a `ReadLine` that pulls three lines into it (`line`). Each runs under the
        // runtime and under the fenced allocator, where a read of a freed block ends the run with the system's signal
        // (`ListTests.Fenced`); on `main` before the change, at 812f374, the buffer stood in the heap of the block's code, which its
        // crash freed: the run printed bytes another allocation wrote there, `after 2 26`, and the fenced run ended with the signal at
        // the first read after the block
        var (text, input, given, printed) = kind == "read"
            ? (Crashed("print(\"inside {Read(2)}\")", "print(\"after {Read(2)}\")\nprint(\"then {Read(5)}\")"), "printf 'abcdefghij'", "abcdefghij",
                new[] { "inside 2 ab", "-1", "after 2 cd", "then 5 efghi" })
            : (Crashed("Line(\"inside\")", "Line(\"after\")\nLine(\"then\")"), "printf 'ab\\ncd\\nef'", "ab\ncd\nef", new[] { "inside ab", "-1", "after cd", "then ef" });
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, "plain"), (ListTests.Fenced, "fenced") })
        {
            if (Ran(text, $"stdin-crash-{kind}-{suffix}", input, given: given, runtime: runtime) is { } run)
            {
                Assert.True(printed.SequenceEqual(run.Output), $"{suffix}, exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
                var (crashes, rest) = ActorTests.Logged(run.Error);
                Assert.Equal([$"attempt#1 crashed: index-out-of-range at program.kz:{CrashingLine}"], crashes);
                Assert.Equal((0, ""), (run.Code, rest));
            }
        }
    }

    [Fact]
    public void The_bytes_a_ReadAll_kept_in_code_that_crashed_outlive_the_crash()
    {
        // S22, S19 (issue K771): the buffer `KeepRest` makes for the bytes a `ReadAll` took before its read failed, here the first buffer
        // of standard input's reader, made in the code of an `attempt` that crashes after it, stands in the heap of that reader, so that
        // the reads after the block take those bytes, under the runtime and under the fenced allocator; on `main` before the change, at
        // 812f374, it stood in the heap of the block's code, which its crash freed. Standard input is a stream that resets after
        // `first\nrest of it` (`OverStream`), of Linux
        var text = Crashed("Rest()", "Line(\"after\")\nLine(\"then\")");
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.NotNull(Compile(text, toolchain.Runtime).Program);
            return;
        }

        string[] printed = ["connection reset: <stdin>", "-1", "after first", "then rest of it"];
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, "plain"), (ListTests.Fenced, "fenced") })
        {
            var run = OverStream(text, $"stdin-kept-crash-{suffix}", reset: true, runtime: runtime);
            Assert.True(printed.SequenceEqual(run.Output), $"{suffix}, exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            var (crashes, rest) = ActorTests.Logged(run.Error);
            Assert.Equal([$"attempt#1 crashed: index-out-of-range at program.kz:{CrashingLine}"], crashes);
            Assert.Equal((0, ""), (run.Code, rest));
        }
    }

    /// <summary>Functions that read standard input in each way (S22) and give what they read, or the failure's kind, as a text.</summary>
    private const string Reads = """
        string Line() {
            match Stdin.ReadLine() {
                string line => return line
                null => return "end"
                IoError e => return "{e.Kind}"
                InvalidUtf8 e => return "invalid"
            }
        }

        string Loop() {
            for line in Stdin.Lines() {
                return "round {line}"
            } else {
                else => return "failed"
            }

            return "end"
        }

        string Read(int count) {
            mut bytes = Bytes()
            n = Stdin.Read(mut bytes, count) else {
                IoError e => return "{e.Kind}"
            }

            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => return "?"
            }

            return "{n} {text}"
        }

        string All() {
            bytes = Stdin.ReadAll() else {
                IoError e => return "{e.Kind}"
            }

            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => return "?"
            }

            return "{bytes.Count} {text.Replace("\n", "/")}"
        }

        string Count() {
            bytes = Stdin.ReadAll() else {
                IoError e => return "{e.Kind}"
            }

            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => return "?"
            }

            return "{bytes.Count} {text.IndexOf("y") ?? -1}"
        }

        string Long() => Line() == "one" ? Count() : "no line"


        """;

    /// <summary>
    /// A program whose actor <c>Napper</c> reads standard input by <c>KIND</c> and falls half a second after it, by a call its chain lets
    /// in while the read waits on the pool of threads for blocking calls (U17, U20); the top-level code then reads twice by <c>THEN</c>.
    /// </summary>
    private const string Falling = Reads + """
        actor Child {
            pub void Boom() {
                Environment.Sleep(500ms)
                throw "boom"
            }
        }

        actor Napper {
            pub string Outer() {
                child = spawn Child() on crash escalate
                send child.Boom()
                return KIND
            }
        }

        actor Caller(Napper N) {
            pub void Go() {
                print("not fallen {N.Outer()}")
            }

            pub string Done() => "done"
        }

        napper = spawn Napper()
        c = spawn Caller(napper) on crash (e) {
            match e.Reason {
                RuntimeError r => print(r.Kind)
            }

            restart
        }

        send c.Go()
        print(c.Done())
        print("after {THEN}")
        print("then {THEN}")
        """;

    [Theory]
    [InlineData("Line()", "Line()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after first", "then second")]
    [InlineData("Loop()", "Line()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after first", "then second")]
    [InlineData("Read(3)", "Read(3)", "sleep 1.5; printf abcde", "after 3 abc", "then 2 de")]
    [InlineData("Read(8192)", "Read(8192)", "sleep 1.5; printf abcde", "after 5 abcde", "then 0 ")]
    [InlineData("All()", "All()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after 13 first/second/", "then 0 ")]
    [InlineData("All()", "Line()", "printf 'one\\ntw'; sleep 1.5; printf 'o\\nthree'", "after one", "then two")]
    [InlineData("Long()", "Count()", "echo one; head -c 20000 /dev/zero | tr '\\0' x; sleep 1.5; printf yyyy", "after 20004 20000", "then 0 -1")]
    public void A_fall_during_a_read_of_stdin_gives_the_lock_back_and_leaves_the_bytes_to_the_reads_after_it(string kind, string then, string input, string first, string second)
    {
        // S22, S3, S16 (issue K857): an actor falls while its read of standard input waits on the pool with the reader's lock held. The
        // fall gives the lock back, and the bytes that read took before its wait (`fir`), and those its call on the pool still takes
        // after the fall, go to the reads after it in the order of the stream: a part of a line that `ReadLine` and `Lines()` held, the
        // bytes `ReadAll` gathered, more of them than the buffer a `ReadLine` made before it has room for in the last row, a fill of the
        // buffer by `Read(3)` and a read that passes the buffer by. On `main` before the change,
        // at 3cc44a6, the first read of the top-level code waited for that lock with no end, and after a `Read(8192)`, which holds no lock
        // while it waits, it gave 0 bytes. One worker thread, where the read after the fall runs on
        // the thread the fall ran on, and four; under the runtime and under the fenced allocator
        var text = Falling.Replace("KIND", kind, StringComparison.Ordinal).Replace("THEN", then, StringComparison.Ordinal);
        string[] printed = ["CalleeCrashed", "done", first, second];
        var name = $"stdin-fall-{kind.Replace("(", "-", StringComparison.Ordinal).TrimEnd(')')}-{then.Length}";
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, "plain"), (ListTests.Fenced, "fenced") })
        {
            foreach (var threads in new[] { 1, 4 })
            {
                if (Ran(text, $"{name}-{suffix}-{threads}", $"export KURZ_THREADS={threads}; ({input})", runtime: runtime) is { } run)
                {
                    Assert.True(printed.SequenceEqual(run.Output), $"{suffix}, {threads} threads, exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
                    Assert.Equal(0, run.Code);
                }
            }
        }
    }

    [Theory]
    [InlineData("Line()", "Line()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after first", "then second")]
    [InlineData("Read(3)", "Read(3)", "sleep 1.5; printf abcde", "after 3 abc", "then 2 de")]
    [InlineData("Read(8192)", "Read(8192)", "sleep 1.5; printf abcde", "after 5 abcde", "then 0 ")]
    [InlineData("All()", "All()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after 13 first/second/", "then 0 ")]
    public void A_read_of_stdin_that_ended_while_the_child_that_falls_held_its_thread_leaves_its_bytes_to_the_reads_after_the_fall(string kind, string then, string input, string first, string second)
    {
        // S22, U25 (issue K857): the child reads the clock for 2 s before it throws, on the one worker thread, so that the read's bytes come, 1 s
        // into those, and the read has ended on the pool before the fall while its code has not gone on. The fall keeps those bytes as it
        // keeps those of a read that still waits
        var text = Falling.Replace("KIND", kind, StringComparison.Ordinal).Replace("THEN", then, StringComparison.Ordinal).Replace("throw \"boom\"", "start = timestamp.Now\n        while timestamp.Now - start < 2s {\n        }\n\n        throw \"boom\"", StringComparison.Ordinal);
        string[] printed = ["CalleeCrashed", "done", first, second];
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, "plain"), (ListTests.Fenced, "fenced") })
        {
            if (Ran(text, $"stdin-ended-{kind.Replace("(", "-", StringComparison.Ordinal).TrimEnd(')')}-{suffix}", $"export KURZ_THREADS=1; ({input})", runtime: runtime) is { } run)
            {
                Assert.True(printed.SequenceEqual(run.Output), $"{suffix}, exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
                Assert.Equal(0, run.Code);
            }
        }
    }

    [Fact]
    public void A_fall_in_the_child_of_a_fork_leaves_the_read_of_stdin_that_its_parent_makes()
    {
        // S22 (issue K857): the child of a `fork` has none of the threads of its parent's pool, so a read of standard input that waited at the
        // `fork` ends on none of them. The actor that waits in it falls in the child, before the scheduler took the
        // read as lost: the child's fall gives the lock back and keeps `fir`, which the child's next read gets, and that read waits for no end
        // of the parent's. The child printed nothing and ended by the signal 11 while the fall put the read among the cut calls of a pool the
        // child does not have. The program calls `fork` of Linux's C library, which a build for Windows does not link (R16)
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        var text = """
            extern "C" {
                int fork()
                int waitpid(int pid, int* status, int options)
            }

            int Fork() {
                raw {
                    return fork()
                }
            }

            int Waited(int child) {
                mut int status = 0
                raw {
                    waitpid(child, &status, 0)
                }

                return status
            }


            """ + Falling.Replace("KIND", "Line()", StringComparison.Ordinal)
            .Replace("throw \"boom\"", "child = Fork()\n        if child == 0 {\n            throw \"boom\"\n        }\n\n        print(\"child {Waited(child)}\")", StringComparison.Ordinal)
            .Replace("print(\"after {THEN}\")\nprint(\"then {THEN}\")", "print(Read(3))", StringComparison.Ordinal);
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "stdin-fork");
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", "(printf fir; sleep 2; printf 'st\\nsecond\\n') | { exec \"$0\"; }", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "1" });
        Assert.True(code == 0, $"exit {code}: {output}; {error}");
        Assert.Equal(["CalleeCrashed", "done", "3 fir", "child 0", "not fallen first", "done", "3 sec"], Toolchain.Lines(output));
    }

    [Theory]
    [InlineData("Line()", "Line()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after first", "then second")]
    [InlineData("Loop()", "Line()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after first", "then second")]
    [InlineData("Read(3)", "Read(3)", "sleep 1.5; printf abcde", "after 3 abc", "then 2 de")]
    [InlineData("Read(8192)", "Read(8192)", "sleep 1.5; printf abcde", "after 5 abcde", "then 0 ")]
    [InlineData("All()", "All()", "printf fir; sleep 1.5; printf 'st\\nsecond\\n'", "after 13 first/second/", "then 0 ")]
    public void The_bytes_a_read_of_stdin_took_before_a_deadline_cut_it_go_to_the_reads_after_it(string kind, string then, string input, string first, string second)
    {
        // S22, S10, U38 (issue K857): a read under `within 500ms` waits and is cut, whose crash is the fall of the block's code; the reads
        // after the block get every byte in the order of the stream. A `ReadLine` takes `fir` before it waits for the rest of the line: on
        // `main` before the change, at 3cc44a6, the read after the block gave `st`
        var text = Reads + """
            v = attempt {
                within 500ms {
                    print("not cut {KIND}")
                }

                return 0
            } else {
                Crashed c => {
                    print(c.Reason.Kind)
                    -1
                }
            }

            print(v)
            print("after {THEN}")
            print("then {THEN}")
            """.Replace("KIND", kind, StringComparison.Ordinal).Replace("THEN", then, StringComparison.Ordinal);
        string[] printed = ["CallTimeout", "-1", first, second];
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, "plain"), (ListTests.Fenced, "fenced") })
        {
            if (Ran(text, $"stdin-cut-{kind.Replace("(", "-", StringComparison.Ordinal).TrimEnd(')')}-{suffix}", $"({input})", runtime: runtime) is { } run)
            {
                Assert.True(printed.SequenceEqual(run.Output), $"{suffix}, exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
                Assert.Equal(0, run.Code);
            }
        }
    }

    [Fact]
    public void A_read_after_a_read_a_deadline_cut_gets_the_bytes_the_cut_read_took()
    {
        // S10, U38 (issue 39): a read of 8 KiB, which the buffer passes by, made in the block of an `attempt` under `within 50ms`,
        // runs on the pool of threads for blocking calls and is cut while the pipe's writer waits a second before its five bytes; the read
        // after it, in the top-level code, waits for the cut read's end and gets the five bytes it took, and the read after that one gets
        // the end of the input. A read that did not wait for the cut one would read the pipe itself, whose bytes the cut read took, and
        // give 0. On Windows, whose runtime makes no pool of threads for blocking calls (S10), the build alone
        const string text = """
            string Read(int count) {
                mut bytes = Bytes()
                n = Stdin.Read(mut bytes, count) else {
                    IoError e => return "{e.Kind}"
                }

                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => return "?"
                }

                return "{n} {text}"
            }

            v = attempt {
                within 50ms {
                    print("not cut {Read(8192)}")
                }

                return 0
            } else {
                Crashed c => {
                    print(c.Reason.Kind)
                    -1
                }
            }

            print(v)
            print("after {Read(8192)}")
            print("then {Read(8192)}")
            """;
        if (Ran(text, "stdin-cut-read", "(sleep 1; printf abcde; sleep 0.5)") is not { } run)
        {
            return;
        }

        Assert.Equal(["CallTimeout", "-1", "after 5 abcde", "then 0 "], run.Output);
        Assert.Equal(0, run.Code);
        Assert.Contains("crashed: call-timeout at program.kz:3", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void The_reads_after_two_reads_a_deadline_cut_get_the_bytes_in_the_order_of_the_stream()
    {
        // S10, U38 (issue 39): a read of 64 KiB cut under `within 50ms` (A), then a read of one byte cut the same way, whose fill asks
        // 8 KiB and waits behind A (B); the writer sends 40000 bytes in one write after a second, `x` first, `a` to byte 20000 and `b`
        // after it. B takes the first 8192 of A's bytes, and A keeps the rest; B stands before A among the cut calls, so that the
        // reads after the pause take B's bytes first, then A's rest, then the end of the input. With B listed after A, as it was cut,
        // the first read got bytes 8192 to 40000 and the second the `x`. The program's standard input is a Unix socket of packets
        // (`SOCK_SEQPACKET`), whose one write A's read takes whole, and not a pipe: a new pipe holds 8 KiB where the pipe buffers of
        // the account pass `/proc/sys/fs/pipe-user-pages-soft`, and an unprivileged process cannot grow it then (`F_SETPIPE_SZ`
        // refused with `EPERM`), so that A's read took no more than B's fill and the order went untested (issue K807); `python3` is the
        // one of the image the `gates` job runs in (HAZARD #15)
        const string text = """
            string Read(int count) {
                mut bytes = Bytes()
                n = Stdin.Read(mut bytes, count) else {
                    IoError e => return "{e.Kind}"
                }

                if n == 0 {
                    return "0"
                }

                return "{n} {bytes[0]} {bytes[n - 1]}"
            }

            v = attempt {
                within 50ms {
                    print("not cut {Read(65536)}")
                }

                return 0
            } else {
                Crashed c => {
                    print(c.Reason.Kind)
                    -1
                }
            }

            print(v)
            w = attempt {
                within 50ms {
                    print("not cut {Read(1)}")
                }

                return 0
            } else {
                Crashed c => {
                    print(c.Reason.Kind)
                    -1
                }
            }

            print(w)
            Environment.Sleep(2s)
            print("after {Read(65536)}")
            print("then {Read(65536)}")
            print("end {Read(65536)}")
            """;
        const string writer = "import os, socket, subprocess, sys, time; a, b = [s.detach() for s in socket.socketpair(socket.AF_UNIX, socket.SOCK_SEQPACKET)]; p = subprocess.Popen([sys.argv[1]], stdin=b); os.close(b); time.sleep(1); os.write(a, bytes([120]) + bytes([97]) * 19999 + bytes([98]) * 20000); time.sleep(0.5); os.close(a); sys.exit(p.wait())";
        var compilation = Compile(text, toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        var executable = toolchain.Build(compilation.Program, "stdin-cut-order");
        var (code, output, _) = Processes.Capture("python3", ["-c", writer, executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        Assert.Equal(["CallTimeout", "-1", "CallTimeout", "-1", "after 8192 120 97", "then 31808 97 98", "end 0"], Toolchain.Lines(output));
        Assert.Equal(0, code);
    }

    [Theory]
    [InlineData(1, "plain")]
    [InlineData(4, "plain")]
    [InlineData(1, "fenced")]
    [InlineData(4, "fenced")]
    public void The_reads_after_two_reads_cut_in_the_other_order_get_the_bytes_in_the_order_they_asked_for_them(int threads, string kind)
    {
        // S22, S10 (issue K1024): two reads that pass the reader's buffer by hold no lock while they wait, so that two actors wait in one at
        // once, `a`'s asking the system first. The deadline of `b`'s cuts it first, 400 ms before `a`'s; then the pipe gives `one` to the
        // read that asked first and `two` to the other. The reads after them get `one`, then `two`: with the cut calls in the order of their
        // cuts, the first read got `two`
        const string text = """
            string Read() {
                mut bytes = Bytes()
                n = Stdin.Read(mut bytes, 8192) else {
                    IoError e => return "{e.Kind}"
                }

                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => return "?"
                }

                return "{n} {text}"
            }

            actor Napper {
                pub void Go(duration bound) {
                    within bound {
                        print("not cut {Read()}")
                    }
                }

                pub string Done() => "done"
            }

            a = spawn Napper() on crash restart
            b = spawn Napper() on crash restart
            send a.Go(800ms)
            Environment.Sleep(200ms)
            send b.Go(200ms)
            print(a.Done())
            print(b.Done())
            print("1 {Read()}")
            print("2 {Read()}")
            """;
        if (Ran(text, $"stdin-cut-asked-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 2; printf one; sleep 0.5; printf two)", runtime: kind == "plain" ? toolchain.Runtime : ListTests.Fenced) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            Assert.Equal(["done", "done", "1 3 one", "2 3 two"], run.Output);
        }
    }

    /// <summary>
    /// S22, S10 (issue K1024): reads that take bytes of a cut read and are cut themselves stand among the cut calls in the order of the
    /// stream, whichever wait is cut first. A program that forces that order of cuts was not found, so that an edit of the runtime makes it
    /// inside one read of <c>Stdin</c>: of a cut read of 24 bytes one read takes 8 and a second the 8 behind them, the first is cut, a third
    /// takes 4 of its bytes, and then the second is cut. The three reads after them get what is left of the first, the second, and what is left
    /// of the cut one. With the number of a read raised by one for each read that took of it, the first and the second had the same
    /// number, and the second's bytes came before the first's.
    /// </summary>
    [Fact]
    public void Reads_that_took_bytes_of_a_cut_read_and_were_cut_stand_in_the_order_of_the_stream()
    {
        const string listed = "void CutListed(byte* job) {\n";
        const string tried = """
            byte* JobTried(long count) {
                raw {
                    byte* job = Memory(4096)
                    *Ptr<long>(job + 8) = 1
                    *Ptr<long>(job + 32) = 4096
                    *Ptr<long>(job + 40) = 77
                    *Ptr<long>(job + 48) = count
                    long took = Behind(job)
                    *Ptr<long>(job + 16) = took < 0 ? count : took
                    *Ptr<int>(job + 72) = 1
                    mut long i = 0
                    while took < 0 && i < count {
                        job[96 + i] = byte(97 + i)
                        i = i + 1
                    }

                    return job
                }
            }

            long OrderTried(byte* bytes) {
                raw {
                    PoolMade()
                    CutListed(JobTried(24))
                    byte* one = JobTried(8)
                    byte* two = JobTried(8)
                    CutListed(one)
                    JobTried(4)
                    CutListed(two)
                    mut long at = 0
                    mut int round = 0
                    while round < 3 {
                        byte* job = JobTried(24)
                        mut long i = 0
                        while i < *Ptr<long>(job + 16) {
                            bytes[at] = job[96 + i]
                            at = at + 1
                            i = i + 1
                        }

                        bytes[at] = byte(124)
                        at = at + 1
                        round = round + 1
                    }

                    return at
                }
            }


            """;
        const string text = """
            mut got = Bytes()
            n = Stdin.Read(mut got, 9000) else {
                IoError e => throw "{e}"
            }
            print("{n} {string.FromUtf8Lossy(got)}")
            """;
        var windows = Builder.HostTarget == Target.Windows;
        var file = windows ? "runtime/windows/windows.kz" : "runtime/linux/linux.kz";
        var read = $"pub long {(windows ? "ReadHandle" : "ReadFile")}(int fd, byte* bytes, long count) {{\n";
        var runtime = ListTests.Edited((file, read, read + "    if fd == 0 && count == 9000 {\n        return OrderTried(bytes)\n    }\n\n"), (file, listed, tried + listed));
        var run = Ran(text, "stdin-cut-places", "printf x", given: "x", runtime: runtime)!.Value;
        Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
        Assert.Equal(["23 efgh|ijklmnop|qrstuvwx|"], run.Output);
    }

    // two actors and the top-level code that read standard input at once, of which one at a time waits for bytes with the reader's lock held
    private const string Turns = """
        string Line() {
            match Stdin.ReadLine() {
                string line => return line
                null => return "end"
                IoError e => return "error"
                InvalidUtf8 e => return "invalid"
            }
        }

        actor Reader(string Name) {
            pub void Go() {
                print("{Name}: {Line()}")
            }

            pub int Done() => 1
        }

        """;

    [Theory]
    [InlineData(1, "plain")]
    [InlineData(4, "plain")]
    [InlineData(1, "fenced")]
    [InlineData(4, "fenced")]
    public void Two_actors_read_lines_of_stdin_at_once_on_any_number_of_threads(int threads, string kind)
    {
        // S22 (issue K1017): `b`'s read finds the reader's lock held by `a`'s, which waits for a line. It parks, so that the thread of both
        // goes on with `a` where there is one alone: before the change its wait put that thread to sleep, and the program had no end.
        // Then eight actors take every line of 20000, each lock given back waking the reads that wait for it
        var runtime = kind == "plain" ? toolchain.Runtime : ListTests.Fenced;
        var text = Turns + """
            a = spawn Reader("a")
            b = spawn Reader("b")
            send a.Go()
            Environment.Sleep(100ms)
            send b.Go()
            print(a.Done())
            print(b.Done())
            """;
        if (Ran(text, $"stdin-turns-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 1; printf 'first\\nsecond\\n')", runtime: runtime) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            Assert.Equal(["1", "1", "a: first", "b: second"], run.Output.Order(StringComparer.Ordinal));
        }

        const string many = """
            actor Counter {
                mut int lines = 0
                mut long sum = 0

                pub void Go() {
                    for line in Stdin.Lines() {
                        lines = lines + 1
                        sum = sum + long(line.Bytes.Count)
                    } else {
                        else => print("failed")
                    }
                }

                pub int Lines() => lines
                pub long Sum() => sum
            }

            mut counters = List<Counter>()
            for i in 0..<8 {
                counters.Add(spawn Counter())
            }

            for c in counters {
                send c.Go()
            }

            mut lines = 0
            mut sum = 0L
            for c in counters {
                lines = lines + c.Lines()
                sum = sum + c.Sum()
            }

            print("{lines} {sum}")
            """;
        if (Ran(many, $"stdin-turns-many-{kind}-{threads}", $"export KURZ_THREADS={threads}; seq 1 20000", runtime: runtime) is { } all)
        {
            Assert.True(all.Code == 0, $"exit {all.Code}: {string.Join(" | ", all.Output)}; {all.Error}");
            Assert.Equal(["20000 88894"], all.Output);
        }
    }

    [Theory]
    [InlineData(1, "plain")]
    [InlineData(4, "plain")]
    [InlineData(1, "fenced")]
    [InlineData(4, "fenced")]
    public void A_wait_for_a_turn_at_stdin_ends_at_its_deadline_or_with_the_fall_of_its_code_and_leaves_the_turn_to_the_others(int threads, string kind)
    {
        // S22, U38, U26 (issue K1017): `a` waits for a line with the reader's lock held. An actor's read and one of the top-level code's
        // `attempt`, each under `within`, wait for the lock and are cut, `call-timeout` as a read that waits for bytes; `Owner`'s read
        // waits for it too, and the crash its child hands up ends that wait with its actor. The lines go to the reads that are left
        var text = Turns + """
            actor Hasty {
                pub void Go() {
                    within 300ms {
                        print("not cut {Line()}")
                    }
                }

                pub int Done() => 2
            }

            actor Child {
                pub void Fall() {
                    Environment.Sleep(200ms)
                    throw "boom"
                }
            }

            actor Owner {
                pub void Go() {
                    child = spawn Child() on crash escalate
                    send child.Fall()
                    print("not fallen {Line()}")
                }

                pub int Done() => 3
            }
            a = spawn Reader("a")
            h = spawn Hasty() on crash (e) {
                match e.Reason {
                    RuntimeError r => print("hasty {r.Kind}")
                }

                restart
            }
            owner = spawn Owner() on crash (e) {
                print("owner fell")
                restart
            }
            send a.Go()
            Environment.Sleep(100ms)
            send h.Go()
            print(h.Done())
            v = attempt {
                within 200ms {
                    print("not cut {Line()}")
                }

                return "none"
            } else {
                Crashed e => "{e.Reason.Kind}"
            }
            print("top {v}")
            send owner.Go()
            print(owner.Done())
            print(a.Done())
            print("then: {Line()}")
            """;
        if (Ran(text, $"stdin-turn-ends-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 3; printf 'first\\nsecond\\n')", runtime: kind == "plain" ? toolchain.Runtime : ListTests.Fenced) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            Assert.Equal(["hasty CallTimeout", "2", "top CallTimeout", "owner fell", "3", "a: first", "1", "then: second"], run.Output);
        }
    }

    [Theory]
    [InlineData(1, "plain")]
    [InlineData(4, "plain")]
    [InlineData(1, "fenced")]
    [InlineData(4, "fenced")]
    public void A_block_that_reads_stdin_in_a_wait_of_the_top_level_code_waits_for_its_turn_and_is_a_deadlock_in_a_read_with_the_turn(int threads, string kind)
    {
        // S22, U33 (issue K1017): the block of `on crash` runs in a wait of the top-level code. In the first program that wait is one for the
        // turn, which `a`'s read has: the block waits for its turn too, and each of the three reads gets a line. In the second it is the read
        // that has the turn, which goes on only once the block ended: the block's read is `deadlock` at its line, before any byte comes.
        // `a` prints its line once its read has given the turn on, so on several threads the block and the top-level code can print before it
        const string head = Turns + """
            actor Child {
                pub void Fall() {
                    throw "fall"
                }

                pub int Up() => 2
            }

            c = spawn Child() on crash (e) {
                print("block: {Line()}")
                restart
            }

            """;
        const string read = """
            send c.Fall()
            print("top: {Line()}")

            """;
        var runtime = kind == "plain" ? toolchain.Runtime : ListTests.Fenced;
        const string turn = "a = spawn Reader(\"a\")\nsend a.Go()\nEnvironment.Sleep(100ms)\n" + read + "print(a.Done())\nprint(c.Up())\n";
        if (Ran(head + turn, $"stdin-block-turn-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 2; printf 'first\\nsecond\\nthird\\n')", runtime: runtime) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            Assert.Equal(["block: second", "top: third", "1", "2"], run.Output.Where(line => line != "a: first"));
            Assert.InRange(Array.IndexOf([.. run.Output], "a: first"), 0, threads == 1 ? 0 : 2);
        }

        if (Ran(head + read, $"stdin-block-read-{kind}-{threads}", $"export KURZ_THREADS={threads}; sleep 3", runtime: runtime) is { } own)
        {
            Assert.True(own.Code == 1, $"exit {own.Code}: {string.Join(" | ", own.Output)}; {own.Error}");
            Assert.Empty(own.Output);
            Assert.Contains("error: deadlock at program.kz:2\n", own.Error, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(1, "plain")]
    [InlineData(4, "plain")]
    [InlineData(1, "fenced")]
    [InlineData(4, "fenced")]
    public void A_child_that_a_block_waits_on_reads_stdin_as_the_block_does(int threads, string kind)
    {
        // S22, U33 (issue K1017): the block waits for its `attempt`, and for each statement of a `parallel` block in one, with no deadline. In
        // the first program it runs in the read that has the turn: the reads of both children are `deadlock`, before any byte comes, and the
        // top-level code's own read gets the line. The second is the control: the statement was there before the read that has the turn, which
        // is a block's in the wait for that statement, so that the statement waits for its turn and gets the second line
        const string head = Turns + """
            actor Child {
                pub void Fall() {
                    throw "fall"
                }
            }


            """;
        const string inside = head + """
            c = spawn Child() on crash (e) {
                attempt {
                    print("not read: {Line()}")
                } else {
                    Crashed x => print("attempt {x.Reason.Kind}")
                }
                attempt {
                    parallel {
                        print("not read: {Line()}")
                        print("beside")
                    }
                } else {
                    Crashed x => print("parallel {x.Reason.Kind}")
                }
                restart
            }
            send c.Fall()
            print("top: {Line()}")
            """;
        const string before = head + """
            string Late() {
                Environment.Sleep(700ms)
                return Line()
            }

            c = spawn Child() on crash (e) {
                print("block: {Line()}")
                restart
            }
            send c.Fall()
            parallel {
                late = Late()
                Environment.Sleep(100ms)
            }
            print("statement: {late}")
            """;
        var runtime = kind == "plain" ? toolchain.Runtime : ListTests.Fenced;
        if (Ran(inside, $"stdin-child-inside-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 2; printf 'first\\nsecond\\n')", runtime: runtime) is { } own)
        {
            Assert.True(own.Code == 0, $"exit {own.Code}: {string.Join(" | ", own.Output)}; {own.Error}");
            Assert.Equal(["attempt Deadlock", "beside", "parallel Deadlock", "top: first"], own.Output);
        }

        if (Ran(before, $"stdin-child-before-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 2; printf 'first\\nsecond\\n')", runtime: runtime) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            Assert.Equal(["block: first", "statement: second"], run.Output);
        }
    }

    [Theory]
    [InlineData(1, "plain")]
    [InlineData(4, "plain")]
    [InlineData(1, "fenced")]
    [InlineData(4, "fenced")]
    public void The_block_of_a_child_runs_while_the_top_level_code_waits_for_a_line_on_any_number_of_threads(int threads, string kind)
    {
        // U33 (issue K1225): the line comes two seconds after the start, and the child crashed by then. Its block runs in the top-level code's read, so
        // that the restarted child answers `Asker` before the line comes. A read made on the main thread, as the read of a program whose
        // top-level code has no such block is made on worker threads, would hold the block up to the line, and `Asker`'s call with it
        const string text = """
            actor Child {
                pub void Fall() {
                    throw "fall"
                }

                pub int Up() => 1
            }

            actor Asker(Child Of) {
                pub void Go() {
                    Environment.Sleep(300ms)
                    print("up: {Of.Up()}")
                }
            }

            c = spawn Child() on crash (e) {
                print("block")
                restart
            }
            a = spawn Asker(c)
            send c.Fall()
            send a.Go()
            match Stdin.ReadLine() {
                string line => print("top: {line}")
                else => print("top: none")
            }

            """;
        var runtime = kind == "plain" ? toolchain.Runtime : ListTests.Fenced;
        if (Ran(text, $"stdin-block-runs-{kind}-{threads}", $"export KURZ_THREADS={threads}; (sleep 2; echo a)", runtime: runtime) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
            Assert.Equal(["block", "up: 1", "top: a"], run.Output);
        }
    }

    [Fact]
    public void A_captured_program_runs_with_nothing_on_its_standard_input()
    {
        // chapter 0 with S22: `Processes.Capture`, which runs every case, gives the program an empty pipe whose writing end is closed, not the caller's
        // own standard input, so that a read of it ends at once wherever the suite runs; Linux names the descriptor's file in `/proc`
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var own = new FileInfo("/proc/self/fd/0").LinkTarget;
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", "readlink /proc/self/fd/0; cat; echo end"], null, TimeSpan.FromSeconds(30));
        Assert.True((0, "") == (code, error), $"exit {code}: {error}");
        var lines = Toolchain.Lines(output);
        Assert.Equal(2, lines.Count);
        Assert.StartsWith("pipe:", lines[0], StringComparison.Ordinal);
        Assert.NotEqual(own, lines[0]);
        Assert.Equal("end", lines[1]);
    }

    [Fact]
    public void A_read_of_a_pipe_made_non_blocking_that_would_block_gives_would_block_at_once()
    {
        // S9, S10 (issue K658): a read that fails with `EAGAIN` waits in the poller on a socket alone, which `getsockopt` tells from
        // a file or a pipe (`Ready`); the program makes its standard input, a pipe whose writer lives for 2 seconds and writes
        // nothing, non-blocking by `fcntl` (`F_SETFL`, 4, with `O_NONBLOCK`, 2048, over `F_GETFL`, 3), and the read gives
        // `WouldBlock` with the system's 11 at once, as every `EAGAIN` but a socket's bound keeps it, where a wait in the poller
        // would end at the writer's end with 0 bytes, after 2 seconds
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        const string text = """
            extern "C" {
                int fcntl(int fd, int command, ...)
            }

            void | IoError Some() {
                raw {
                    fcntl(0, 4, fcntl(0, 3) | 2048)
                }

                start = instant.Now
                mut into = Bytes()
                match Stdin.Read(mut into, 1) {
                    int n => print(n)
                    IoError e => print("{e.Kind} {e.Code}")
                }

                print(instant.Now - start < 1s)
            }

            Some() else {
                IoError e => print(e)
            }
            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "stdin-pipe-nonblocking");
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", "sleep 2 | { exec \"$0\"; }", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(["WouldBlock 11", "true"], Toolchain.Lines(output));
    }

    [Theory]
    [InlineData("void | IoError | InvalidUtf8 Echo() {\n    for line in Stdin.Lines() {\n        print(line)\n    }\n}\n\nEcho() else {\n    IoError e => print(e)\n    InvalidUtf8 e => print(e)\n}\n")]
    [InlineData("print(1)\nmatch Stdin.ReadLine() {\n    string l => print(l)\n    null => print(0)\n    IoError e => print(e)\n    InvalidUtf8 e => print(e)\n}\n")]
    [InlineData("void | IoError Rest() {\n    print(Stdin.ReadAll().Count)\n}\n\nRest() else {\n    IoError e => print(e)\n}\n")]
    [InlineData("void | IoError Some() {\n    mut into = Bytes()\n    print(Stdin.Read(mut into, 4))\n}\n\nSome() else {\n    IoError e => print(e)\n}\n")]
    [InlineData("void | IoError Some() {\n    mut into = Bytes()\n    print(Stdin.Read(mut into, 8192))\n}\n\nSome() else {\n    IoError e => print(e)\n}\n")]
    public void A_build_for_windows_reads_standard_input_and_ends_it_at_a_handle_that_is_not_open_alone(string text)
    {
        // S22 with S11: each call on `Stdin`, a read that fills the buffer and one that goes straight among them, and each loop over its
        // lines builds for Windows, on the handle of standard input the module holds, as for Linux; the result a read gives is the end of
        // the input, 0, where it is the code of a handle that is not open, Windows's 6, a missing standard input's among them, as Rust's
        // `handle_ebadf` reads it there (at its default), and Linux's 9, and at no other code: a standard input without read access,
        // Windows's 5, stays `PermissionDenied`
        foreach (var (target, end) in new[] { (Target.Windows, "-6"), (Target.Linux, "-9") })
        {
            var built = Compile(text, Builder.CheckRuntime(target));
            Assert.True(built.Program is not null, $"{target}: {string.Join("; ", built.Diagnostics.Sorted)}");
            var ir = built.Program.Ir.ReplaceLineEndings("\n");
            Assert.Contains("@kz.stdin = internal global", ir, StringComparison.Ordinal);
            var ends = Regex.Matches(ir, @"(%[\w.]+) = icmp eq i64 %[\w.]+, (-?[0-9]+)(?:, !dbg ![0-9]+)?\n\s*%[\w.]+ = select i1 \1, i64 0, i64 %[\w.]+").Select(m => m.Groups[2].Value).ToList();
            Assert.NotEmpty(ends);
            Assert.All(ends, e => Assert.Equal(end, e));
        }
    }

    [Fact]
    public void The_runtime_of_windows_reads_a_console_that_is_standard_input_as_utf8_up_to_ctrl_z()
    {
        // S22: the runtime of Windows reads descriptor 0 by `ConsoleRead` where `GetConsoleMode` tells a console, and by `ReadFile` otherwise; `ConsoleRead` reads by `ReadConsoleW`, which the control
        // after the units wakes at Ctrl-Z (1 << 26), makes a read the console ended at Ctrl-C with no unit (`ERROR_OPERATION_ABORTED`, 995) again, the read of the one unit more after a high surrogate
        // among them, drops a Ctrl-Z (26) that ends the units, and puts them in UTF-8 by `WideCharToMultiByte` (`CP_UTF8`, 65001) with `WC_ERR_INVALID_CHARS` (128), so that a surrogate that is not one of
        // a pair fails, as Rust 1.82's `Stdin::read` reads a console there. No job gives a program a console: the build is what a run on Linux holds. The build for Linux reaches none of it
        const string text = "void | IoError Some() {\n    mut into = Bytes()\n    print(Stdin.Read(mut into, 4))\n}\n\nSome() else {\n    IoError e => print(e)\n}\n";
        var windows = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var ir = windows.Program.Ir.ReplaceLineEndings("\n");
        var read = Function(ir, "ReadHandle");
        Assert.Matches(@"@""?rt\.sys\.Console\b", read);
        Assert.Matches(@"@""?rt\.sys\.ConsoleRead\b", read);
        Assert.Contains("@ReadFile(", read, StringComparison.Ordinal);
        Assert.Contains("@GetConsoleMode(", Function(ir, "Console"), StringComparison.Ordinal);
        var console = Function(ir, "ConsoleRead");
        Assert.Contains("@ReadConsoleW(", console, StringComparison.Ordinal);
        Assert.Matches(@"store i32 67108864, ptr %", console);
        Assert.Equal(2, Regex.Count(console, @"icmp ne i32 %[\w.]+, 995\b"));
        Assert.Matches(@"icmp eq i32 %[\w.]+, 26\b", console);
        Assert.Matches(@"@WideCharToMultiByte\(i32 65001, i32 128, ", console);
        var linux = Compile(text, Builder.CheckRuntime(Target.Linux));
        Assert.True(linux.Program is not null, string.Join("; ", linux.Diagnostics.Sorted));
        Assert.DoesNotContain("@ReadConsoleW(", linux.Program.Ir, StringComparison.Ordinal);
        Assert.DoesNotContain("@GetConsoleMode(", linux.Program.Ir, StringComparison.Ordinal);
    }

    /// <summary>The body of the function of the runtime's <c>sys</c> named <paramref name="name"/> in the IR <paramref name="ir"/>.</summary>
    private static string Function(string ir, string name)
    {
        var body = Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{name}\b[^\n]*\n(.*?)\n\}}", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(body.Success, $"no `{name}` in the module");
        return body.Groups[1].Value + "\n";
    }

    [Theory]
    [InlineData("missing", "SetStdHandle(uint(4294967286), null)", "end|0|0|no line")]
    [InlineData("closed", "CloseHandle(GetStdHandle(uint(4294967286)))", "end|0|0|no line")]
    [InlineData("write-only", "SetStdHandle(uint(4294967286), GetStdHandle(uint(4294967285)))", "PermissionDenied 5 <stdin>|PermissionDenied 5 <stdin>|PermissionDenied 5 <stdin>")]
    public void On_windows_a_missing_or_closed_standard_input_is_the_end_and_one_without_read_access_is_permission_denied(string name, string statement, string expected)
    {
        // S22: a program whose standard input is missing, its handle null, in whose place the runtime of Windows opens no
        // `NUL`, and one whose handle is not open, `ERROR_INVALID_HANDLE` (6), read the end of the input, as Rust's `handle_ebadf` reads
        // 6 there (at its default); one whose handle has no read access, the writing end of the pipe of its standard output, fails each read
        // with `PermissionDenied` and Windows's 5, as Rust gives it, where Linux reads its 9 as the end. The program sets its
        // own standard input by kernel32's calls, which a run on Windows alone makes: on Linux each program is held to its build for Windows
        var text = $$"""
            extern "C" in "kernel32" {
                void* GetStdHandle(uint which)
                int SetStdHandle(uint which, void* handle)
                int CloseHandle(void* handle)
            }

            raw {
                {{statement}}
            }

            match Stdin.ReadLine() {
                string l => print(l)
                null => print("end")
                IoError e => print("{e.Kind} {e.Code} {e.Path}")
                InvalidUtf8 e => print(e)
            }

            void | IoError Rest() {
                print(Stdin.ReadAll().Count)
                mut into = Bytes()
                print(Stdin.Read(mut into, 4))
            }

            Rest() else {
                IoError e => print("{e.Kind} {e.Code} {e.Path}")
            }

            void | IoError | InvalidUtf8 Lines() {
                for line in Stdin.Lines() {
                    print(line)
                }

                print("no line")
            }

            Lines() else {
                IoError e => print("{e.Kind} {e.Code} {e.Path}")
                InvalidUtf8 e => print(e)
            }

            """;
        var windows = Builder.HostTarget == Target.Windows ? toolchain.Runtime : Builder.CheckRuntime(Target.Windows);
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], windows, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget != Target.Windows)
        {
            return;
        }

        var executable = toolchain.Build(compilation.Program, "stdin-windows-" + name);
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        Assert.True((0, "") == (code, error), $"exit {code}: {error}");
        Assert.Equal(expected.Split('|'), Toolchain.Lines(output));
    }

    [Theory]
    [InlineData("x = Stdin.Lines()\nprint(1)\n", "syntax", 1)]
    [InlineData("x = Stdin.Peek()\nprint(1)\n", "unknown-name", 1)]
    [InlineData("x = Stdin\nprint(1)\n", "unknown-name", 1)]
    [InlineData("void Stdin() {\n}\n\nprint(1)\n", "redeclared", 1)]
    [InlineData("void | IoError Some() {\n    mut into = Bytes()\n    print(Stdin.Read(into, 4))\n}\n\nSome() else {\n    IoError e => print(e)\n}\n", "mut-at-call", 3)] // M7, as of `f.Read`; the same program with `mut` is the Windows theory's row, built clean here
    public void A_use_of_stdin_outside_its_members_is_refused_where_it_stands(string text, string id, int line)
    {
        // S22, S16, V9, V10: `Lines()` stands as a loop's collection alone, `Stdin` has its four members and is no value, and a file's
        // own declaration of the name is `redeclared`; M7: the bytes `Read` appends to are a `mut` argument, written so at the call
        var refused = Compile(text, toolchain.Runtime);
        Assert.Null(refused.Program);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((id, line), (diagnostic.Id, diagnostic.Line)); // section 8: the id and the line of an error, never its message
    }
}
