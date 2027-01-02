using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on an output that takes nothing (A1, U33; design record, section 6, issues K1240 and K1246), which no corpus case pins, since a case's
/// output is read at once: a <c>print</c> to a full pipe or to a terminal nobody reads holds no thread, so that the other actors and the
/// blocks of <c>on crash</c> run while it waits; a deadline ends its wait with nothing of the line written on Linux, where a line taken in part is
/// written to its end, while on Windows the line that waited is written all the same; the lines of several actors stand whole; a reader that goes away
/// makes it <c>print-failed</c>; it goes where C code
/// moved its descriptor; and an output set to not block is waited for. A program runs on one and on four worker threads where its test does not name the
/// one count it needs. On Windows, whose
/// pipes and console are written by the pool of threads for blocking calls where they may wait, the programs with a pipe run too; a
/// console nobody reads is no test's, and C code moves no descriptor there (<see cref="Late"/>).
/// </summary>
public sealed class StdoutTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The program built for this machine and started with <paramref name="threads"/> worker threads and an output nobody reads, a pipe
    /// or, with <paramref name="terminal"/>, a pseudo-terminal: once its error stream held each line of <paramref name="said"/>, in any order,
    /// its output is read to its end, or, with <paramref name="gone"/>, closed unread. Its exit code, the lines of its output and its whole
    /// error stream; null on Windows with <paramref name="terminal"/>, once the build is held. A line that does not come within
    /// <see cref="Limit"/> fails the test.
    /// </summary>
    private async Task<(int Code, IReadOnlyList<string> Output, string Error)?> Late(
        string text, string name, int threads, string[] said, CheckedRuntime? runtime = null, bool terminal = false, bool gone = false, string argument = "")
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], runtime ?? toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        if (terminal && Builder.HostTarget == Target.Windows)
        {
            return null;
        }

        var master = -1;
        var shell = Builder.HostTarget != Target.Windows;
        var info = new ProcessStartInfo(shell ? "/bin/sh" : executable) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["KURZ_TRACE"] = "0";
        info.Environment["KURZ_THREADS"] = threads.ToString(CultureInfo.InvariantCulture);
        if (terminal)
        {
            master = Terminal.Open(Terminal.ReadWrite | Terminal.NoControl | Terminal.CloseOnExec);
            Assert.True(master >= 0 && Terminal.Grant(master) == 0 && Terminal.Unlock(master) == 0, "no pseudo-terminal");
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("exec \"$0\" \"$2\" > \"$1\"");
            info.ArgumentList.Add(executable);
            info.ArgumentList.Add(Marshal.PtrToStringUTF8(Terminal.Name(master))!);
        }
        else if (shell)
        {
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("exec \"$0\" \"$1\"");
            info.ArgumentList.Add(executable);
        }

        info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        try
        {
            process.StandardInput.Close();
            var error = new StringBuilder();
            var missing = said.ToHashSet(StringComparer.Ordinal);
            while (missing.Count > 0)
            {
                var line = await process.StandardError.ReadLineAsync().WaitAsync(Limit);
                Assert.True(line is not null, $"the program ended without {string.Join(", ", missing)}: {error}");
                error.Append(line).Append('\n');
                missing.Remove(line);
            }

            var output = "";
            if (gone)
            {
                process.StandardOutput.Close();
            }
            else
            {
                output = await (terminal ? Task.Run(() => Terminal.ReadToEnd(master)) : process.StandardOutput.ReadToEndAsync()).WaitAsync(Limit);
            }

            error.Append(await process.StandardError.ReadToEndAsync().WaitAsync(Limit));
            Assert.True(process.WaitForExit(Limit), "the program did not end");
            return (process.ExitCode, Toolchain.Lines(output), error.ToString());
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }

            if (master >= 0)
            {
                _ = Terminal.Close(master);
            }
        }
    }

    /// <summary>A program that writes 20000 lines in the way <paramref name="fill"/> says, whose child falls and whose actor asks another one meanwhile.</summary>
    private static string Full(string fill) => $$"""
        actor Child {
            pub void Fall() {
                throw "fall"
            }
        }

        actor Other {
            pub int Get() => 7
        }

        actor Asker(Other O) {
            pub void Ask() {
                Environment.Sleep(300ms)
                eprint("answer {O.Get()}")
            }
        }

        actor Writer {
            pub int Write(int lines) {
                for i in 0..<lines {
                    print("line {i} of a text that fills the output")
                }

                return lines
            }
        }

        o = spawn Other()
        a = spawn Asker(o)
        c = spawn Child() on crash (e) {
            eprint("block")
            restart
        }
        send a.Ask()
        send c.Fall()
        {{fill}}
        eprint("written")

        """;

    private const string FillHere = """
        for i in 0..<20000 {
            print("line {i} of a text that fills the output")
        }
        """;

    private const string FillInActor = """
        w = spawn Writer()
        w.Write(20000) within 30s
        """;

    private static readonly string[] Filled = [.. Enumerable.Range(0, 20000).Select(i => $"line {i.ToString(CultureInfo.InvariantCulture)} of a text that fills the output")];

    /// <summary>The runtime whose number of <c>pwritev2</c> names no call, as on a kernel without it, so that a pipe is asked by <c>poll</c>.</summary>
    private static CheckedRuntime Asked() => ListTests.Edited(
        ("runtime/linux/x86-64/x86-64.kz", "pub long WriteNowCall() => 328\n", "pub long WriteNowCall() => 100000\n"),
        ("runtime/linux/arm64/arm64.kz", "pub long WriteNowCall() => 287\n", "pub long WriteNowCall() => 100000\n"));

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(1, true, false)]
    [InlineData(1, true, true)]
    [InlineData(4, false, false)]
    [InlineData(4, true, false)]
    [InlineData(4, true, true)]
    public async Task An_unread_output_holds_only_the_print_that_waits_for_it(int threads, bool actor, bool asked)
    {
        // section 6: the thread held by the full pipe ran neither the block nor the actors, on one thread, and on several the block had to
        // wait for the top-level code's `print`; the lines come whole and in their order once the output is read
        var ran = await Late(Full(actor ? FillInActor : FillHere), "stdout-full", threads, ["block", "answer 7"], asked && Builder.HostTarget != Target.Windows ? Asked() : null);
        if (ran is var (code, output, error))
        {
            Assert.Equal((0, true), (code, error.EndsWith("written\n", StringComparison.Ordinal)));
            Assert.Equal(Filled, output);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public async Task An_unread_terminal_holds_only_the_print_that_waits_for_it(int threads, bool actor)
    {
        // a terminal with room for one byte is ready for `poll`, so a write after it would hold the thread (`TerminalOwn`)
        var ran = await Late(Full(actor ? FillInActor : FillHere), "stdout-terminal", threads, ["block", "answer 7"], terminal: true);
        if (ran is var (code, output, error))
        {
            Assert.Equal((0, true), (code, error.EndsWith("written\n", StringComparison.Ordinal)));
            Assert.Equal(Filled, output);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task Long_lines_of_several_actors_stand_whole_in_an_output_read_late(int threads)
    {
        // a pipe takes a part of a line over 4096 bytes; its rest goes to one thread of the pool, and the other lines wait for it
        const string text = """
            actor Writer(string Letter) {
                pub int Write(int lines) {
                    mut text = ""
                    for i in 0..<20000 {
                        text = "{text}{Letter}"
                    }

                    for i in 0..<lines {
                        print(text)
                    }

                    return lines
                }
            }

            actor Teller {
                pub void Tell() {
                    Environment.Sleep(300ms)
                    eprint("told")
                }
            }

            t = spawn Teller()
            send t.Tell()
            a = spawn Writer("a")
            b = spawn Writer("b")
            c = spawn Writer("c")
            parallel {
                x = a.Write(20) within 30s
                y = b.Write(20) within 30s
                z = c.Write(20) within 30s
            }
            eprint("{x + y + z} lines")

            """;
        if (await Late(text, "stdout-long", threads, ["told"]) is var (code, output, error))
        {
            Assert.Equal((0, "told\n60 lines\n"), (code, error));
            Assert.Equal(["20 a", "20 b", "20 c"], output.GroupBy(l => l).Select(g => $"{g.Count()} {(g.Key == new string(g.Key[0], 20000) ? g.Key[..1] : "cut")}").Order(StringComparer.Ordinal));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task A_deadline_ends_a_print_that_waits_and_leaves_no_line_cut(int threads)
    {
        // U37, U38: the first call is cut in a wait of a line the pipe took nothing of, the second in one of a line taken in part, whose
        // rest is written all the same, before the line of the top-level code
        const string text = """
            actor Writer {
                pub int Write(string line, int times) {
                    for i in 0..<times {
                        print("{line}{i}")
                    }

                    return times
                }
            }

            int Cut(Writer writer, string line) => attempt { writer.Write(line, 20000) within 300ms } else {
                Crashed x => {
                    eprint("{x.Reason.Kind}")
                    -1
                }
            }

            mut big = ""
            for i in 0..<200000 {
                big = "{big}b"
            }
            w = spawn Writer()
            eprint(Cut(w, args[0] == "long" ? big : "a line of some text, to fill the output "))
            eprint("cut")
            print("last")

            """;
        if (await Late(text, "stdout-cut", threads, ["cut"], argument: "short") is var (code, output, error))
        {
            Assert.Equal((0, "CallTimeout\n-1\ncut\n"), (code, ActorTests.Logged(error).Others));
            Assert.InRange(output.Count, 2, 19999);
            Assert.Equal([.. Enumerable.Range(0, output.Count - 1).Select(i => $"a line of some text, to fill the output {i.ToString(CultureInfo.InvariantCulture)}"), "last"], output);
        }

        if (await Late(text, "stdout-cut-long", threads, ["cut"], argument: "long") is var (ended, lines, said))
        {
            Assert.Equal((0, "CallTimeout\n-1\ncut\n"), (ended, ActorTests.Logged(said).Others));
            Assert.Equal([new string('b', 200000) + "0", "last"], lines);
        }
    }

    [Fact]
    public async Task A_line_that_waited_until_its_deadline_is_cut_there_in_a_build_for_windows()
    {
        // issue K1246: the time a line has past the deadline runs from its start. From the deadline on, as it ran first, the line that had waited
        // ended once its reader came, and the cut call wrote on beside its caller. The runtime's bound is 500 ms here, so that the reader comes
        // within it: the output holds the pipe's 4096 bytes, the line that waited and the caller's own
        if (!OperatingSystem.IsWindows())
        {
            return; // `LineRest` of Linux has no such time
        }

        const string text = """
            actor Writer {
                pub void Write() {
                    for i in 0..<20000 {
                        print("a line of some text, to fill the output {i}")
                    }
                }
            }

            w = spawn Writer()
            attempt { w.Write() within 1000ms } else {
                Crashed x => eprint("{x.Reason.Kind}")
            }
            eprint("cut")
            print("last")

            """;
        var slow = ListTests.Edited(("runtime/windows/windows.kz", "long LineLooks() => 10000000\n", "long LineLooks() => 500000000\n"));
        var (code, output, error) = (await Late(text, "stdout-cut-there", 4, ["cut"], runtime: slow))!.Value;
        Assert.Equal((0, "CallTimeout\ncut\n"), (code, ActorTests.Logged(error).Others));
        Assert.Equal("last", output[^1]);
        Assert.InRange(output.SkipLast(1).Sum(line => line.Length + 1), 1, 4096 + output[^2].Length + 1);
    }

    [Fact]
    public async Task A_line_that_is_refused_after_the_deadline_of_its_code_is_print_failed_in_a_build_for_windows()
    {
        // the round of pull request K1465: the time a line has past the deadline ends with what its write gave. By the word of the stream alone, which a
        // refused write lets go of as well, the line counted as written and `Write` went on. The runtime's bound is 20 s here, so that the reader goes away
        // within it; the thread of the top-level code runs no actor, so that it says `now` while the line holds its own
        if (!OperatingSystem.IsWindows())
        {
            return; // `LineRest` of Linux has no such time
        }

        const string text = """
            actor Writer {
                pub void Write(string big) {
                    print(big)
                    eprint("went on")
                }

                pub int Got() => 7
            }

            actor Asker {
                pub void Ask(Writer w, string big) {
                    attempt { w.Write(big) within 300ms } else {
                        Crashed x => eprint("cut")
                    }
                }
            }

            mut big = "b"
            for i in 0..<18 {
                big = "{big}{big}"
            }

            w = spawn Writer()
            a = spawn Asker()
            send a.Ask(w, big)
            Environment.Sleep(1s)
            eprint("now")
            got = attempt { w.Got() } else {
                Crashed x => -1
            }
            eprint("{got}")

            """;
        var slow = ListTests.Edited(("runtime/windows/windows.kz", "long LineLooks() => 10000000\n", "long LineLooks() => 20000000000\n"));
        var (code, _, error) = (await Late(text, "stdout-refused-late", 4, ["now"], runtime: slow, gone: true))!.Value;
        var (crashes, rest) = ActorTests.Logged(error);
        Assert.Contains("Writer#1 crashed: print-failed at program.kz:3", crashes);
        Assert.Equal((0, "7\ncut\nnow\n"), (code, string.Concat(rest.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).Select(line => line + "\n"))));
    }

    [Fact]
    public async Task A_line_beside_one_that_nobody_reads_holds_no_thread_where_both_outputs_are_one_pipe()
    {
        // A1, U33 (the round of pull request K1465): with `2>&1` both outputs are one pipe. Windows says nothing of its room while a write on it waits, so
        // that the question of the `print` held the one thread of the program, and no deadline ended. The program writes its file while nobody reads.
        // The line cut at its deadline is written all the same on Windows, where the pool has it, and not on Linux
        const string text = """
            actor Errors {
                pub void Fill(string big) {
                    eprint(big)
                }

                pub int Filled() => 7
            }

            actor Lines {
                pub void Say() {
                    print("said")
                }
            }

            mut big = "b"
            for i in 0..<18 {
                big = "{big}{big}"
            }

            errors = spawn Errors()
            lines = spawn Lines()
            send errors.Fill(big)
            Environment.Sleep(300ms)
            attempt { lines.Say() within 300ms } else {
                Crashed x => {
                }
            }
            File.WriteAll(args[0], "on".Bytes) else {
                IoError e => {
                }
            }
            print(errors.Filled())

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "stdout-one-pipe");
        var file = Path.Combine(toolchain.Directory, "stdout-one-pipe.txt");
        File.Delete(file);
        var info = new ProcessStartInfo { UseShellExecute = false, RedirectStandardOutput = true };
        info.Environment["KURZ_THREADS"] = "1";
        info.Environment["KURZ_LOG"] = "None";
        if (Builder.HostTarget == Target.Windows)
        {
            info.FileName = "cmd.exe";
            info.Arguments = $"/d /s /c \"\"{executable}\" \"{file}\" 2>&1\"";
        }
        else
        {
            info.FileName = "/bin/sh";
            info.ArgumentList.Add("-c");
            info.ArgumentList.Add("exec \"$0\" \"$1\" 2>&1");
            info.ArgumentList.Add(executable);
            info.ArgumentList.Add(file);
        }

        using var process = Process.Start(info)!;
        try
        {
            var since = Stopwatch.StartNew();
            while (!File.Exists(file) && since.Elapsed < Limit)
            {
                await Task.Delay(20);
            }

            Assert.True(File.Exists(file), "the program did not go on beside the line that nobody reads");
            var output = Toolchain.Lines(await process.StandardOutput.ReadToEndAsync().WaitAsync(Limit));
            Assert.True(process.WaitForExit(Limit), "the program did not end");
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(Builder.HostTarget == Target.Windows ? [new string('b', 262144), "said", "7"] : [new string('b', 262144), "7"], output);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_print_after_the_deadline_of_its_code_is_written_where_its_output_is_read(int threads)
    {
        // U37: a line that its output takes at once is no wait, so that a deadline that passed cuts none of them. On Windows the read that waits at an
        // empty pipe takes its size off the room the system says the pipe has (`PipeTakes`), as this test's does; the lines stay far below that size.
        // The call itself may end at its deadline, where another thread runs the actor, or have its answer first, so the log line of that crash is
        // left out
        const string text = """
            actor Teller {
                mut int told = 0

                pub int Tell() {
                    start = instant.Now
                    while start.Elapsed < 30ms {
                    }

                    for i in 0..<200 {
                        print("a{i}")
                        told = told + 1
                    }

                    return told
                }

                pub int Told() => told
            }

            int Cut(Teller teller) => attempt { teller.Tell() within 10ms } else {
                Crashed x => -1
            }

            t = spawn Teller()
            eprint("{Cut(t) >= -1}")
            eprint("{t.Told()}")

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, "stdout-after-deadline"), "0", threads.ToString(CultureInfo.InvariantCulture));
        Assert.Equal((0, "true\n200\n"), (run.Code, ActorTests.Logged(run.Error).Others));
        Assert.Equal(Enumerable.Range(0, 200).Select(i => $"a{i.ToString(CultureInfo.InvariantCulture)}"), run.Output);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task A_print_that_waits_for_a_reader_that_goes_away_is_print_failed(int threads)
    {
        // A1, §6: the wait ends at the closed pipe, and the write made after it is refused, at the line of the `print` in `Write`
        if (await Late(Full(FillInActor), "stdout-gone", threads, ["block", "answer 7"], gone: true) is var (code, _, error))
        {
            var (crashes, rest) = ActorTests.Logged(error);
            Assert.Equal(["Child#3 crashed: thrown \"fall\" at program.kz:3", "Writer#4 crashed: print-failed at program.kz:21"], crashes);
            Assert.Equal((1, "block\nanswer 7\nerror: callee-crashed at program.kz:37\n"), (code, rest));
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public async Task A_print_goes_where_C_code_moved_its_descriptor(int threads, bool terminal)
    {
        // the terminal's description of the process's own is dropped where descriptor 1 names another file, and no line sets `O_NONBLOCK`
        // (2048) on the description the program was given; no library of Windows has `fcntl`
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }
        const string text = """
            extern "C" {
                int open(byte* path, int mode, ...)
                int dup2(int from, int to)
                int fcntl(int fd, int command, ...)
            }

            actor Writer {
                pub int Write(string line) {
                    print(line)
                    return 1
                }
            }

            w = spawn Writer()
            w.Write("one")
            mut int mode = 0
            raw {
                path = "{args[0]}\0"
                mode = fcntl(1, 3)
                int file = open(path.Pointer, 577, 420)
                dup2(file, 1)
            }

            w.Write("two")
            print("three")
            eprint("not blocking: {mode & 2048}")

            """;
        var file = Path.Combine(toolchain.Directory, $"stdout-moved-{threads.ToString(CultureInfo.InvariantCulture)}-{terminal}.txt");
        if (await Late(text, "stdout-moved", threads, ["not blocking: 0"], terminal: terminal, argument: file) is var (code, output, error))
        {
            Assert.Equal((0, "not blocking: 0\n"), (code, error));
            Assert.Equal(["one"], output);
            Assert.Equal("two\nthree\n", await File.ReadAllTextAsync(file));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task A_print_waits_for_an_output_set_to_not_block(int threads)
    {
        // the top-level code with nothing else to run waits in the write itself, which such an output refuses with `EAGAIN` (`WriteWaiting`);
        // no library of Windows has `fcntl`
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        const string text = """
            extern "C" {
                int fcntl(int fd, int command, ...)
            }

            raw {
                fcntl(1, 4, 2048)
            }

            eprint("begins")
            for i in 0..<20000 {
                print("line {i} of a text that fills the output")
            }

            """;
        if (await Late(text, "stdout-not-blocking", threads, ["begins"]) is var (code, output, error))
        {
            Assert.Equal((0, "begins\n"), (code, error));
            Assert.Equal(Filled, output);
        }
    }

    /// <summary>The calls of Linux's C library that make a pseudo-terminal and read its master's side.</summary>
    private static class Terminal
    {
        internal const int ReadWrite = 2, NoControl = 256, CloseOnExec = 524288;

        /// <summary>What the program wrote, each <c>\r\n</c> the terminal made of a <c>\n</c> read as <c>\n</c>: read until no process holds the terminal's other side.</summary>
        internal static string ReadToEnd(int master)
        {
            var bytes = new MemoryStream();
            var into = new byte[65536];
            for (var count = Read(master, into, into.Length); count > 0; count = Read(master, into, into.Length))
            {
                bytes.Write(into, 0, (int)count);
            }

            return Encoding.UTF8.GetString(bytes.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal);
        }

        [DllImport("libc", EntryPoint = "posix_openpt")]
        internal static extern int Open(int flags);

        [DllImport("libc", EntryPoint = "grantpt")]
        internal static extern int Grant(int master);

        [DllImport("libc", EntryPoint = "unlockpt")]
        internal static extern int Unlock(int master);

        [DllImport("libc", EntryPoint = "ptsname")]
        internal static extern IntPtr Name(int master);

        [DllImport("libc", EntryPoint = "read")]
        private static extern nint Read(int file, byte[] into, nint count);

        [DllImport("libc", EntryPoint = "close")]
        internal static extern int Close(int file);
    }
}
