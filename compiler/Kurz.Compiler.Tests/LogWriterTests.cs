using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The writer of the log lines (P9; design record, section 12), which no corpus case can hold, its header holding standard output alone: a log line of an
/// actor waits in a buffer of its thread and holds no actor where nobody reads standard error; the lines of an actor stand in their order, each once; a full buffer
/// drops lines and the count stands at the gap; every way a program ends writes the lines that wait first, its normal end, <c>Environment.Exit</c>, a signal and a
/// console's event for 1.5 seconds at most, and an error line of the runtime without a bound, but for a stack overflow on Windows, which loses them; a line of
/// <c>print</c> or <c>eprint</c> stands after those logged before it; the child of a <c>fork</c> writes none of its parent's; lines of every length stand whole; and a
/// program with no actor and a test drop none. A program runs on one and on four worker threads where its test does not name the one count it needs; one whose streams a
/// shell command sets up, or whose standard error is read late, runs on Linux alone and is compiled and linked for Windows there, but for those that read the memory of
/// a process from <c>/proc</c>, which are built on Linux alone.
/// </summary>
public sealed partial class LogWriterTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private const string Teller = """
        actor Teller {
            pub int Tell(int lines) {
                for i in 0..<lines {
                    Log.Information("paid order {i}")
                }

                return lines
            }
        }

        """;

    [GeneratedRegex(@"^[-0-9T:.]{23}Z Information Teller\{chain=(?<chain>[0-9a-f]{32})\}: Teller: paid order (?<number>[0-9]+) i=\k<number>$")]
    private static partial Regex Paid();

    [GeneratedRegex(@"^[-0-9T:.]{23}Z Warning Kurz\.Log: dropped (?<count>[0-9]+) lines?$")]
    internal static partial Regex Dropped();

    /// <summary>
    /// The runtime whose end waits 25 seconds for standard error to be read where the one a program links waits 1.5, so that a test that reads late,
    /// on a machine with much to do, loses no line; <see cref="A_standard_error_that_nobody_reads_holds_the_end_for_a_bounded_time"/> holds the 1.5.
    /// </summary>
    private static readonly (string, string, string) LongBound = ("runtime/common/runtime.kz", "long LogsBound() => 1500000000\n", "long LogsBound() => 25000000000\n");

    private static readonly Lazy<CheckedRuntime> Patient = new(() => ListTests.Edited(LongBound));

    /// <summary><see cref="Patient"/> with a writer that rests for 300 milliseconds after a write, so that the lines logged meanwhile wait.</summary>
    internal static readonly Lazy<CheckedRuntime> Resting = new(() => ListTests.Edited(
        LongBound,
        ("runtime/common/runtime.kz", "sys.LockWaitFor(word, 2, 1000000)\n", "sys.LockWaitFor(word, 2, 300000000)\n")));

    private string Built(string text, string name, CheckedRuntime? runtime = null)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], runtime ?? Patient.Value, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return toolchain.Build(compilation.Program, name);
    }

    /// <summary>The program run with <paramref name="threads"/> worker threads: its exit code, its lines and those of its error stream; with <paramref name="one"/>, both streams on one pipe, the lines of its output; null on Windows for an end that is the system's there.</summary>
    private (int Code, IReadOnlyList<string> Output, IReadOnlyList<string> Error)? Ran(string text, string name, int threads, string argument = "", bool one = false, CheckedRuntime? runtime = null)
    {
        var executable = Built(text, name, runtime);
        var windows = Builder.HostTarget == Target.Windows;
        if (windows && argument is "deep" or "fault")
        {
            return null;
        }

        var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = threads.ToString(CultureInfo.InvariantCulture) };
        var (code, output, error) = one && windows
            ? Processes.Capture("cmd.exe", ["/d", "/c", executable, argument, "2>&1"], Path.GetDirectoryName(executable), Limit, environment)
            : one ? Processes.Capture("/bin/sh", ["-c", "\"$0\" \"$1\" 2>&1", executable, argument], Path.GetDirectoryName(executable), Limit, environment)
            : Processes.Capture(executable, [argument], Path.GetDirectoryName(executable), Limit, environment);
        return (code, Toolchain.Lines(output), Toolchain.Lines(error));
    }

    /// <summary>
    /// The program started with an error stream that nobody reads before its output held each line of <paramref name="said"/>, in any order: its
    /// exit code, the lines of its output and those of its error stream; null on Windows, once the build is held. A line that does not come
    /// within <see cref="Limit"/> fails the test.
    /// </summary>
    private Task<(int Code, IReadOnlyList<string> Output, IReadOnlyList<string> Error)?> Late(string text, string name, int threads, params string[] said) =>
        LateWith(null, text, name, threads, said);

    /// <summary><see cref="Late"/> of the program built with <paramref name="runtime"/>, or with <see cref="Patient"/> where that is null.</summary>
    private async Task<(int Code, IReadOnlyList<string> Output, IReadOnlyList<string> Error)?> LateWith(CheckedRuntime? runtime, string text, string name, int threads, params string[] said)
    {
        var executable = Built(text, name, runtime);
        if (Builder.HostTarget == Target.Windows)
        {
            return null;
        }

        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["KURZ_TRACE"] = "0";
        info.Environment.Remove("KURZ_LOG");
        info.Environment["KURZ_THREADS"] = threads.ToString(CultureInfo.InvariantCulture);
        using var process = Process.Start(info)!;
        try
        {
            var output = new List<string>();
            var missing = said.ToHashSet(StringComparer.Ordinal);
            while (missing.Count > 0)
            {
                var line = await process.StandardOutput.ReadLineAsync().WaitAsync(Limit);
                Assert.True(line is not null, $"the program ended without {string.Join(", ", missing)}: {string.Join('\n', output)}");
                output.Add(line);
                missing.Remove(line);
            }

            var error = await process.StandardError.ReadToEndAsync().WaitAsync(Limit);
            output.AddRange(Toolchain.Lines(await process.StandardOutput.ReadToEndAsync().WaitAsync(Limit)));
            Assert.True(process.WaitForExit(Limit), "the program did not end");
            return (process.ExitCode, output, Toolchain.Lines(error));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    /// <summary>Holds <paramref name="lines"/> to the orders 0 to <paramref name="count"/> less one of one actor, each once and in their order.</summary>
    private static void HoldsAll(int count, IEnumerable<string> lines) =>
        Assert.Equal(Enumerable.Range(0, count).Select(i => i.ToString(CultureInfo.InvariantCulture)), lines.Select(l => Paid().Match(l) is { Success: true } line ? line.Groups["number"].Value : l));

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task An_unread_standard_error_holds_no_actor_that_logs(int threads)
    {
        // P9: the lines, some 240000 bytes, are more than the pipe takes, and a write in the thread that logs held it there until a
        // reader came: on one thread no other code ran, and the call of `Tell` came back to nobody
        const string text = Teller + """
            actor Other {
                pub int Get() => 7
            }

            t = spawn Teller()
            o = spawn Other()
            print("told {t.Tell(2400)}")
            print("answer {o.Get()}")

            """;
        if (await Late(text, "log-unread", threads, "told 2400", "answer 7") is var (code, output, error))
        {
            Assert.Equal(0, code);
            Assert.Equal(["told 2400", "answer 7"], output);
            HoldsAll(2400, error);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task A_line_of_eprint_behind_unread_log_lines_waits_and_its_deadline_ends_it(int threads)
    {
        // P9, U37: a line of `eprint` stands after the log lines before it, so it waits for a full standard error as they do, while the
        // other actors run; the deadline ends its wait with none of it written, and the line after it comes once the stream is read
        const string text = Teller + """
            actor Speaker {
                pub int Say(string text) {
                    eprint(text)
                    return 1
                }
            }

            actor Other {
                pub int Get() => 7
            }

            t = spawn Teller()
            s = spawn Speaker()
            o = spawn Other()
            t.Tell(2400)
            said = attempt { return s.Say("cut") within 300ms } else {
                Crashed => -1
            }
            print("said {said}, answer {o.Get()}")
            eprint("last")

            """;
        if (await Late(text, "log-eprint-late", threads, "said -1, answer 7") is var (code, _, error))
        {
            Assert.Equal((0, "last"), (code, error[^1]));
            HoldsAll(2400, error.Take(2400));
            Assert.All(error.Skip(2400).SkipLast(1), l => Assert.Contains("crashed: call-timeout at program.kz:", l, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void The_lines_of_each_actor_stand_in_their_order_and_each_once(int threads)
    {
        // section 12: an actor goes on in another thread after a pause, so that its lines stand in the buffers of several, and the writer
        // merges them by their times, which two readings of the buffers for each round keep in the order they were logged
        const string text = """
            actor Teller {
                pub void Tell(int lines) {
                    for i in 0..<lines {
                        Log.Information("paid order {i}")
                        if i % 10 == 9 {
                            Environment.Sleep(1ms)
                        }
                    }
                }
            }

            mut all = List<Teller>()
            for i in 0..<10 {
                all.Add(spawn Teller())
            }

            for t in all {
                send t.Tell(200)
            }

            for t in all {
                t.Tell(0) within 30s
            }

            """;
        if (Ran(text, "log-order", threads) is var (code, _, error))
        {
            Assert.Equal((0, 2000), (code, error.Count));
            var actors = error.Select(l => Paid().Match(l)).GroupBy(m => m.Groups["chain"].Value).ToList();
            Assert.Equal(10, actors.Count);
            Assert.All(actors, a => Assert.Equal(Enumerable.Range(0, 200), a.Select(m => m.Success ? int.Parse(m.Groups["number"].Value, CultureInfo.InvariantCulture) : -1)));
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(4, true)]
    public async Task A_full_buffer_drops_lines_and_their_count_stands_at_the_gap(int threads, bool rests)
    {
        // section 12: 2500 lines for each thread; of 9000 lines that nobody reads the pipe and the buffer take some 3000, the
        // rest is dropped with a line that tells how many stand between the line before it and the line after it, or at the end none. With
        // `rests` the writer sleeps for a second after each write, so that the end of the program writes the lines itself: a round that met
        // the buffer with lines in it left the count of those dropped after them to the next one, which the end did not wait for
        const string text = Teller + """
            t = spawn Teller()
            print("told {t.Tell(9000)}")

            """;
        var runtime = rests
            ? ListTests.Edited(LongBound, ("runtime/common/runtime.kz", "                LogsYield(logs)\n", "                sys.LockWaitFor(Ptr<int>(logs + 12), 0, 1000000000)\n"))
            : null;
        if (await LateWith(runtime, text, "log-full", threads, "told 9000") is var (code, _, error))
        {
            Assert.Equal(0, code);
            var (next, written, dropped) = (0, 0, 0);
            foreach (var line in error)
            {
                if (Dropped().Match(line) is { Success: true } told)
                {
                    var count = int.Parse(told.Groups["count"].Value, CultureInfo.InvariantCulture);
                    next += count;
                    dropped += count;
                }
                else
                {
                    Assert.True(Paid().Match(line) is { Success: true } paid && paid.Groups["number"].Value == next.ToString(CultureInfo.InvariantCulture), $"{next} expected: {line}");
                    next++;
                    written++;
                }
            }

            Assert.Equal(9000, next);
            Assert.InRange(written, 2500, 5000);
            Assert.InRange(dropped, 4000, 6500);
        }
    }

    [Fact]
    public async Task A_buffer_gives_the_memory_of_many_lines_back_once_they_are_written()
    {
        // section 12: 2000 lines of some 430 bytes that nobody reads take most of the buffer's 1 MiB, and once they are written the writer gives the
        // pieces after the third back before it sleeps (`LogsEmptied`); lines that come after find the pieces as before. The writer sleeps a
        // millisecond after its last write and where the system lets it run, so that the program reads its memory again for 10 s at most.
        // One thread runs the actor: each thread that wrote keeps some 250 KiB, and the actor moves between four of them
        const string text = ActorTests.Settled + """
            long | IoError Resident() {
                bytes = File.ReadAll("/proc/self/statm")
                parts = string.FromUtf8Lossy(bytes).Split(" ")
                pages = long.Parse(parts[1]) else {
                    ParseError => -1
                }

                return pages * 4
            }

            actor Teller {
                pub int Tell(string text, int lines) {
                    for i in 0..<lines {
                        Log.Information("paid order {i} {text}")
                    }

                    return lines
                }
            }

            long | IoError GivenBack(long before) {
                eprint("read")
                begun = instant.Now
                mut left = Resident()
                while left - before >= 384 && begun.Elapsed < 10s {
                    Environment.Sleep(1ms)
                    left = Resident()
                }

                return left
            }

            void | IoError Main() {
                mut fill = "abcdefghij"
                for i in 0..<4 {
                    fill = "{fill}{fill}"
                }

                t = spawn Teller()
                t.Tell(fill, 10)
                before = Settled()
                t.Tell(fill, 2000)
                full = Resident()
                print("told")
                after = GivenBack(before)
                t.Tell(fill, 2000)
                print("again")
                again = GivenBack(before)
                print("grown {full - before}")
                print("left {after - before}")
                print("left {again - before}")
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        if (OperatingSystem.IsLinux() && await Late(text, "log-memory", 1, "told") is var (code, output, error))
        {
            Assert.Equal((0, 4010), (code, error.Count(l => l.Contains(" Teller: paid order ", StringComparison.Ordinal))));
            var grown = output.Skip(output.Count - 3).Select(l => long.Parse(l.Split(' ')[1], CultureInfo.InvariantCulture)).ToList();
            Assert.True(grown[0] > 600, $"the lines that wait take {grown[0]} KiB");
            Assert.All(grown.Skip(1), g => Assert.True(g < 384, $"the buffer keeps {g} KiB of them"));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_sleeping_writer_leaves_no_memory_of_lines_that_another_thread_wrote(int threads)
    {
        // section 12: `eprint` writes the lines that wait before its own, and frees their pieces, while the writer is about to sleep. The writer waits
        // 100 ms before it notes that it sleeps, and 2000 lines and an `eprint` come within them; no line after them wakes it. It gave the memory
        // back before that wait once, and kept 788 KiB to the next line
        const string text = """
            long | IoError Resident() {
                bytes = File.ReadAll("/proc/self/statm")
                parts = string.FromUtf8Lossy(bytes).Split(" ")
                pages = long.Parse(parts[1]) else {
                    ParseError => -1
                }

                return pages * 4
            }

            actor Teller {
                pub int Tell(string text, int lines) {
                    for i in 0..<lines {
                        Log.Information("paid order {i} {text}")
                    }

                    return lines
                }
            }

            void | IoError Main() {
                mut fill = "abcdefghij"
                for i in 0..<4 {
                    fill = "{fill}{fill}"
                }

                t = spawn Teller()
                for i in 0..<3 {
                    t.Tell(fill, 1)
                    Environment.Sleep(300ms)
                }

                before = Resident()
                t.Tell(fill, 1)
                Environment.Sleep(30ms)
                t.Tell(fill, 2000)
                full = Resident()
                eprint("written")
                begun = instant.Now
                mut after = Resident()
                while after - before >= 384 && begun.Elapsed < 5s {
                    Environment.Sleep(20ms)
                    after = Resident()
                }

                print("{full - before}")
                print("{after - before}")
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        var slow = ListTests.Edited(LongBound, ("runtime/common/runtime.kz", "        state.Store(3, MemoryOrder.SeqCst)\n",
            "        sys.LockWaitFor(Ptr<int>(logs + 8), 1, 100000000)\n        state.Store(3, MemoryOrder.SeqCst)\n"));
        if (OperatingSystem.IsLinux() && Ran(text, "log-memory-beside", threads, runtime: slow) is var (code, output, _))
        {
            Assert.Equal((0, 2), (code, output.Count));
            var grown = output.Select(l => long.Parse(l, CultureInfo.InvariantCulture)).ToList();
            Assert.True(grown[0] > 600, $"the lines that wait take {grown[0]} KiB");
            Assert.True(grown[1] < 384, $"the buffer keeps {grown[1]} KiB of them");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Lines_of_every_length_stand_whole_and_in_their_order(int threads)
    {
        // P9: a line stands in one piece of the buffer, of 64 KiB, and one of more than 16 KiB outside it. The lines, 3 MB, go through each
        // piece in use again and again; the line of `eprint` behind every ten waits for them, so that none is dropped
        const string text = """
            actor Teller {
                pub void Tell(string whole, int lines) {
                    for i in 0..<lines {
                        part = whole.Substring(0, 1 + i * 997 % 12000)
                        Log.Information("paid order {i} {part}")
                        if i % 10 == 9 {
                            eprint("mark {i}")
                        }
                    }
                }
            }

            mut fill = "abcdefghij"
            for i in 0..<11 {
                fill = "{fill}{fill}"
            }

            t = spawn Teller()
            t.Tell(fill, 300) within 30s

            """;
        if (Ran(text, "log-lengths", threads) is not var (code, _, error))
        {
            return;
        }

        var fill = string.Concat(Enumerable.Repeat("abcdefghij", 2048));
        Assert.Equal((0, 330), (code, error.Count));
        for (var i = 0; i < 300; i++)
        {
            var part = fill[..(1 + (i * 997 % 12000))];
            var line = error[i + (i / 10)];
            Assert.True(line.EndsWith($": paid order {i} {part} i={i} part=\"{part}\"", StringComparison.Ordinal), $"line {i} of {line.Length}: {line[..Math.Min(line.Length, 120)]}");
            if (i % 10 == 9)
            {
                Assert.Equal($"mark {i}", error[i + (i / 10) + 1]);
            }
        }
    }

    [Fact]
    public async Task A_program_with_no_actor_writes_each_line_itself_and_drops_none()
    {
        // the default for a program with no actor: nothing could run beside its write, so that it waits for the reader and loses no line
        const string text = """
            print("begins")
            for i in 0..<9000 {
                Log.Information("paid order {i}")
            }

            """;
        if (await Late(text, "log-alone", 4, "begins") is var (code, _, error))
        {
            Assert.Equal(0, code);
            Assert.Equal(Enumerable.Range(0, 9000).Select(i => string.Create(CultureInfo.InvariantCulture, $"Information program: paid order {i} i={i}")), error.Select(l => l[(l.IndexOf(' ', StringComparison.Ordinal) + 1)..]));
        }
    }

    /// <summary>A program that ends in the way its argument names while the lines of an actor wait for the writer.</summary>
    private const string Ends = """
        actor Teller {
            pub int Tell(int lines) {
                for i in 0..<lines {
                    Log.Information("paid order {i}")
                }

                return lines
            }

            pub int Fall(int n) => 10 / n

            pub int Fault() {
                raw {
                    return *Ptr<int>(16)
                }
            }
        }

        int Down(int n) => n < 0 ? 0 : 1 + Down(n + 1)

        how = args[0]
        t = spawn Teller()
        t.Tell(1000)
        if how == "exit" {
            Environment.Exit(3)
        }

        if how == "raise" {
            print([1, 2][args.Count + 4])
        }

        if how == "fall" {
            print(t.Fall(0))
        }

        if how == "deep" {
            print(Down(0))
        }

        if how == "fault" {
            print(t.Fault())
        }

        if how == "eprint" {
            eprint("after them")
        }

        if how == "print" {
            print("after them")
        }

        """;

    [Theory]
    [InlineData("end", 0, false, "")]
    [InlineData("exit", 3, false, "")]
    [InlineData("raise", 1, false, "error: index-out-of-range at program.kz:29")]
    [InlineData("fall", 1, false, "error: callee-crashed at program.kz:33")]
    [InlineData("eprint", 0, false, "after them")]
    [InlineData("print", 0, true, "after them")]
    [InlineData("deep", 1, true, "error: stack-overflow at program.kz:19")]
    [InlineData("fault", 139, true, "")]
    public void Every_end_of_a_program_writes_the_lines_that_wait_first(string how, int code, bool one, string after)
    {
        // section 12: the buffers are written at the end of the process and before an error line; `Exit`, an error line, the overflow
        // of a stack (U19) and a fault that is the system's to end each come this way, and a line of `eprint`, or of `print` where both
        // streams are one, stands after the lines logged before it, for which `2>&1` on Windows gives two handles of one pipe (issue 94). On
        // Windows the system ends a program whose stack overflowed and one with a fault.
        foreach (var threads in new[] { 1, 4 })
        {
            if (Ran(Ends, "log-ends", threads, how, one) is not var (exit, output, error))
            {
                continue;
            }

            var lines = one ? output : error;
            Assert.Equal((how, threads, code), (how, threads, exit));
            Assert.True(lines.Count >= 1000, $"{how} on {threads}: {lines.Count} lines");
            HoldsAll(1000, lines.Take(1000));
            var rest = lines.Skip(1000).Where(l => !l.Contains(" Error Teller{", StringComparison.Ordinal) && !l.StartsWith("  ", StringComparison.Ordinal));
            if (how != "fault") // the shell writes a line of its own on the signal
            {
                Assert.Equal(after, string.Join('\n', rest));
            }
        }
    }

    /// <summary>
    /// A program that logs, sends itself the signal its first argument names and goes on for 10 seconds; its second argument says what stands
    /// around that: a second signal behind the first, a handler of C code set before the first line or after the last, the signal ignored, or the
    /// signals taken by <c>Environment.NextSignal</c>, whose call got one before that no call waits for. The writer has written the first line and
    /// rests (<see cref="Resting"/>) while the others are logged.
    /// </summary>
    private const string Signalled = """
        extern "C" {
            int kill(int id, int number)
            int getpid()
            void* signal(int number, (extern "C" (int) => void)? handler)
            int sigignore(int number)
        }

        extern "C" void Mine(int number) {
            print("mine {number}")
        }

        actor Teller {
            pub int Tell(int lines, int number, string how) {
                if how == "taken" {
                    attempt {
                        within 1ms {
                            print(Environment.NextSignal())
                        }
                    } else {
                        Crashed c => print("taken")
                    }
                }

                Log.Information("the first")
                Environment.Sleep(20ms)
                for i in 0..<lines {
                    Log.Information("paid order {i}")
                }

                if how == "taken" {
                    raw {
                        kill(getpid(), 2)
                    }

                    print(Environment.NextSignal())
                }
                raw {
                    if how == "after" {
                        signal(number, Mine)
                    }

                    kill(getpid(), number)
                    if how == "twice" {
                        kill(getpid(), number)
                    }
                }

                Environment.Sleep(how == "once" || how == "twice" || how == "taken" ? 10s : 1ms)
                return lines
            }
        }

        asked = int.Parse(args[0]) else { ParseError => 0 }
        around = args[1]
        raw {
            if around == "before" {
                signal(asked, Mine)
            }

            if around == "ignored" {
                sigignore(asked)
            }
        }

        t = spawn Teller()
        print("told {t.Tell(200, asked, around)}")

        """;

    /// <summary>A program that runs the one its first argument names with the two after it, and prints the signal that ended it, its exit code and its two streams.</summary>
    private const string Around = """
        words = args[0].Split(' ')
        done = Command.New(words[0]).Args([words[1], words[2]]).Output() else {
            IoError e => return 9
            ExitError e => e.Output
        }
        print("signal {done.Status.Signal ?? 0}")
        print(string.FromUtf8(done.Stdout) else { InvalidUtf8 => "no text" })
        print(string.FromUtf8(done.Stderr) else { InvalidUtf8 => "no text" })

        """;

    [Theory]
    [InlineData(1, "once", 1)]
    [InlineData(2, "once", 4)]
    [InlineData(15, "once", 1)]
    [InlineData(15, "once", 4)]
    [InlineData(15, "twice", 4)]
    [InlineData(15, "before", 4)]
    [InlineData(15, "after", 4)]
    [InlineData(1, "ignored", 4)]
    [InlineData(2, "taken", 4)]
    [InlineData(3, "taken", 4)]
    [InlineData(15, "taken", 1)]
    public void A_signal_that_ends_the_process_writes_the_lines_that_wait_first(int number, string how, int threads)
    {
        // section 12, issue K1247: the lines wait in a buffer when the signal comes, all of them are written, and the
        // process ends by the signal and not by an exit code, which the program around it reads; a handler of C code, set before the runtime's or after
        // it, and a signal that is ignored stay, and the program goes on to its end; in a program that takes its signals (S37) the one that a call
        // waits for ends nothing, and the one behind it, which no call waits for, writes the lines first as well
        if (Builder.HostTarget == Target.Windows)
        {
            return; // Windows has no signals
        }

        var inner = Built(Signalled, "log-signalled", Resting.Value);
        var (code, output, _) = Ran(Around, "log-around", threads, $"{inner} {number} {how}")!.Value;
        Assert.Equal(0, code);
        var ends = how is "once" or "twice" or "taken";
        string[] said = how switch
        {
            "before" or "after" => [$"mine {number}", "told 200"],
            "ignored" => ["told 200"],
            "taken" => ["taken", "Interrupt"],
            _ => [],
        };
        Assert.Equal($"signal {(ends ? number : 0)}", output[0]);
        Assert.Equal(said, output.Skip(1).Where(l => l.Length > 0 && !l.Contains(" Information ", StringComparison.Ordinal) && !l.Contains(" Error attempt{", StringComparison.Ordinal)));
        HoldsAll(200, output.Where(l => l.Contains("paid order", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("once")]
    [InlineData("taken")]
    public void Ctrl_C_on_windows_writes_the_lines_that_wait_first(string how)
    {
        // section 12, issue K1247: the event of a console waits for the lines in the thread the system starts for it, and then ends the process, so that
        // `told` is not printed. The program has a console of its own, so that the event reaches no other process, and the streams it was started with;
        // in a program that takes its signals (S37) the event that a call waits for ends nothing, and the one behind it writes the lines first as well
        const string text = """
            extern "C" in "kernel32" {
                int GenerateConsoleCtrlEvent(uint event, uint group)
                int SetConsoleCtrlHandler(void* handler, int add)
                int FreeConsole()
                int AllocConsole()
                void* GetStdHandle(uint which)
                int SetStdHandle(uint which, void* handle)
            }

            actor Teller {
                pub int Tell(int lines, string how) within 60s { // longer than the event waits for the lines to be read (LongBound)
                    if how == "taken" {
                        attempt {
                            within 1ms {
                                print(Environment.NextSignal())
                            }
                        } else {
                            Crashed c => print("taken")
                        }
                    }

                    Log.Information("the first")
                    Environment.Sleep(20ms)
                    for i in 0..<lines {
                        Log.Information("paid order {i}")
                    }

                    if how == "taken" {
                        raw {
                            GenerateConsoleCtrlEvent(0U, 0U)
                        }

                        print(Environment.NextSignal())
                    }
                    raw {
                        GenerateConsoleCtrlEvent(0U, 0U)
                    }

                    Environment.Sleep(40s)
                    return lines
                }
            }

            raw {
                out = GetStdHandle(4294967285U)
                error = GetStdHandle(4294967284U)
                FreeConsole()
                made = AllocConsole()
                SetStdHandle(4294967285U, out)
                SetStdHandle(4294967284U, error)
                SetConsoleCtrlHandler(null, 0)
                print("console {made}")
            }

            t = spawn Teller()
            print("told {t.Tell(200, args[0])}")

            """;
        if (Builder.HostTarget != Target.Windows)
        {
            return; // no console's event ends a process elsewhere
        }

        foreach (var threads in new[] { 1, 4 })
        {
            var (_, output, error) = Ran(text, $"log-console-{how}", threads, how, runtime: Resting.Value)!.Value;
            Assert.Equal((threads, how == "taken" ? "console 1\ntaken\nInterrupt" : "console 1"), (threads, string.Join('\n', output)));
            HoldsAll(200, error.Skip(how == "taken" ? 2 : 1)); // the first line, and before it that the first call's bound ended its block
        }
    }

    [Theory]
    [InlineData("end", 0)]
    [InlineData("exit", 3)]
    [InlineData("signal", 143)]
    public void A_standard_error_that_nobody_reads_holds_the_end_for_a_bounded_time(string how, int code)
    {
        // section 12, issue K1247: the lines are more than the pipe takes and nobody reads it, so that an end that
        // waited for a reader would not come; it comes after the 1.5 seconds and not before, since a reader may only be late
        const string signals = """
            extern "C" {
                int kill(int id, int number)
                int getpid()
            }

            """;
        const string text = Teller + """
            how = args[0]
            t = spawn Teller()
            t.Tell(2400)
            if how == "exit" {
                Environment.Exit(3)
            }

            """;
        const string signalled = """
            if how == "signal" {
                raw {
                    kill(getpid(), 15)
                }

                Environment.Sleep(20s)
            }

            """;
        var linux = Builder.HostTarget != Target.Windows;
        if (how == "signal" && !linux)
        {
            return; // Windows has no signals
        }

        var executable = Built(linux ? signals + text + signalled : text, "log-bound", toolchain.Runtime);
        foreach (var threads in new[] { 1, 4 })
        {
            var info = new ProcessStartInfo(executable, how) { UseShellExecute = false, RedirectStandardError = true };
            info.Environment["KURZ_TRACE"] = "0";
            info.Environment.Remove("KURZ_LOG");
            info.Environment["KURZ_THREADS"] = threads.ToString(CultureInfo.InvariantCulture);
            var clock = Stopwatch.StartNew();
            using var process = Process.Start(info)!;
            var ended = process.WaitForExit(Limit);
            var took = clock.Elapsed;
            if (!ended)
            {
                process.Kill();
            }

            Assert.True(ended, $"{how} on {threads}: no end within {Limit}");
            Assert.Equal((how, threads, code), (how, threads, process.ExitCode));
            Assert.True(took > TimeSpan.FromSeconds(1.4), $"{how} on {threads}: ended after {took}, before the reader's time was over");
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void The_child_of_a_fork_writes_none_of_the_lines_that_wait_in_its_parent(int threads)
    {
        // the child has the buffers as they stood and no writer: a line that both wrote would stand twice, and a lock held at the `fork` by a
        // thread the child does not have would never be let go of
        const string text = Teller + """
            extern "C" {
                int fork()
                int waitpid(int id, int* status, int options)
            }

            t = spawn Teller()
            t.Tell(2000)
            raw {
                child = fork()
                if child == 0 {
                    Log.Information("in the child")
                    eprint("the child")
                    Environment.Exit(4)
                }

                mut status = 0
                waitpid(child, &status, 0)
                print("ended with {status / 256}")
            }

            t.Tell(100)

            """;
        if (Builder.HostTarget == Target.Windows)
        {
            return; // Windows has no `fork`
        }

        var (code, output, error) = Ran(text, "log-fork", threads)!.Value;
        Assert.Equal((0, "ended with 4"), (code, string.Join('\n', output)));
        var lines = error.Where(l => l.Contains("paid order", StringComparison.Ordinal)).ToList();
        HoldsAll(2000, lines.Take(2000));
        HoldsAll(100, lines.Skip(2000));
        var child = error.Where(l => !l.Contains("paid order", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, child.Count);
        Assert.EndsWith(" Information program: in the child", child[0], StringComparison.Ordinal);
        Assert.Equal("the child", child[1]);
    }
}
