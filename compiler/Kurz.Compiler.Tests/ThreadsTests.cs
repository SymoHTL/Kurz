using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The count of worker threads that the start of a program with a <c>spawn</c> reads from <c>KURZ_THREADS</c> (U35), which a corpus case
/// sets only to 1, by its <c>// threads: 1</c> line, or takes away, where the runner sets no count of its own (<c>RunTests</c>), so that no
/// case gives it a refused value: a value that is no whole number above 0 written in digits alone, or above the greatest
/// <c>int</c>, or not UTF-8, ends the start with <c>threads-variable</c> and the exit code 1. Each program is built for Linux and run by
/// <c>/bin/sh</c> with <c>KURZ_THREADS</c> set or taken away, so the tests that run a program are skipped on Windows, where <c>Ran</c>
/// gives null and they check nothing, while
/// the test of the marks of the worker threads' forms, which emits a program for Linux on x86-64 and optimises its IR with clang, running
/// no program, runs on every host, and so does the test of a refused value started with no shell, which builds its programs for the host. The waits of a message under the deadline of its chain run with <c>KURZ_THREADS</c> set to 1 and to 4.
/// </summary>
public sealed class ThreadsTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Spawns = "actor Pinger {\n    pub int Ping() => 1\n}\n\np = spawn Pinger()\nprint(p.Ping())\n";

    /// <summary>
    /// The program built for Linux and run by <c>/bin/sh</c> as <c>exec "$0"</c> after <paramref name="setup"/>, with <c>KURZ_THREADS</c>
    /// taken away and <c>KURZ_TRACE=0</c>, with the runtime <paramref name="runtime"/> or the toolchain's: its exit code, its lines and its
    /// error stream; null on Windows.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error)? Ran(string text, string name, string setup, CheckedRuntime? runtime = null)
    {
        if (Builder.HostTarget == Target.Windows)
        {
            return null;
        }

        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime ?? toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", $"{setup}exec \"$0\"", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = null });
        return (code, Toolchain.Lines(output), error);
    }

    [Fact]
    public void Readers_on_worker_threads_fill_each_key_of_a_cache_once_and_each_gets_the_value()
    {
        // J16, Q2, Q4: eight actors on four worker threads read the same 400 keys of two caches, whose fill calls an actor, so that fills
        // and reads of one key meet; every reader gets every value, and each key's body ran once
        const string program = """
            cache numbers<int, int> for 60days max 100000
            cache texts<string, string> for 60days max 100000

            actor Counter {
                mut int n = 0

                pub int Add(int k) {
                    n = n + 1
                    return k * 2
                }

                pub int Total() => n
            }

            actor Reader(Counter Fills) {
                mut long sum = 0

                pub void Run(int rounds) {
                    for k in 0..<rounds {
                        sum = sum + cached numbers[k] { Fills.Add(k) }
                        sum = sum + (cached texts["key {k}"] { "value {Fills.Add(k)}" }).Bytes.Count
                    }
                }

                pub long Sum() => sum
            }

            fills = spawn Counter()
            mut readers = List<Reader>()
            for i in 0..<8 {
                readers.Add(spawn Reader(fills))
            }

            for r in readers {
                send r.Run(400)
            }

            for r in readers {
                print(r.Sum())
            }

            print(fills.Total())
            """;
        if (Ran(program, "threads-cache", "export KURZ_THREADS=4; ") is { } run)
        {
            // the sum of 2k over the 400 keys, and of the bytes of "value 2k": 6 and the digits of 2k
            var sum = Enumerable.Range(0, 400).Sum(k => 2L * k + 6 + (2 * k).ToString(CultureInfo.InvariantCulture).Length);
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal([.. Enumerable.Repeat(sum.ToString(CultureInfo.InvariantCulture), 8), "800"], run.Output);
        }
    }

    [Fact]
    public void Removes_and_a_bound_on_worker_threads_leave_every_reader_of_a_cache_its_value()
    {
        // J16, Q7, Q8, Q23: readers on four worker threads over a cache of 16 entries, whose fills pass the bound at every turn, while an
        // actor removes its keys and clears it; a read gets its key's value whether it hit, waited for a fill that a remove dropped or
        // filled on its own, and no block is read after its entry went
        const string program = """
            cache texts<string, string> for 60days max 16

            actor Counter {
                mut int n = 0

                pub string Add(int k) {
                    n = n + 1
                    return "value {k}"
                }

                pub int Total() => n
            }

            actor Reader(Counter Fills) {
                mut int wrong = 0

                pub void Run(int rounds) {
                    for round in 0..<rounds {
                        k = round % 40
                        if (cached texts["key {k}"] { Fills.Add(k) }) != "value {k}" {
                            wrong = wrong + 1
                        }
                    }
                }

                pub int Wrong() => wrong
            }

            actor Remover {
                pub void Run(int rounds) {
                    for round in 0..<rounds {
                        texts.Remove("key {round % 40}")

                        if round % 97 == 0 {
                            texts.Clear()
                        }
                    }
                }
            }

            fills = spawn Counter()
            mut readers = List<Reader>()
            for i in 0..<8 {
                readers.Add(spawn Reader(fills))
            }

            remover = spawn Remover()
            for r in readers {
                send r.Run(2000)
            }

            send remover.Run(2000)
            for r in readers {
                print(r.Wrong())
            }

            print(fills.Total() >= 40)
            """;
        if (Ran(program, "threads-cache-removes", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal([.. Enumerable.Repeat("0", 8), "true"], run.Output);
        }
    }

    /// <summary>
    /// U35, U60, J16: on worker threads the walk of the wait line that a call makes at its park, with no lock (the runtime's
    /// <c>Looped</c>), reads the top activation of each actor it goes on from once, and tests it for null (<c>Along</c>). <c>Front</c>
    /// calls <c>Middle</c>, whose message waits on the fill of a key of <c>numbers</c> that <c>Back</c> runs, so that the walk from that
    /// call goes on from <c>Middle</c> to <c>Back</c> (<c>Onward</c>); the runtime is edited so that the walk waits 600 ms there
    /// (<see cref="AlongWaits"/>), in which the fill lands, <c>Middle</c>'s message and <c>Front</c>'s call end on <c>Middle</c>'s thread
    /// and <c>Middle</c> is idle, its top activation null, before <c>Along</c> reads it. An activation goes on only on the worker thread it
    /// parked on (<c>WakeHome</c>), so <c>Front</c> spins while the top-level code sends <c>Back</c>'s and <c>Middle</c>'s messages, which
    /// run and park on other threads, and sleeps before its call, which lets <c>Middle</c>'s walk under the lock of the process end
    /// (<c>LoopHeld</c>); the fill sleeps, since a fill that spins holds that lock off. An <c>Along</c> that read the word a second time
    /// and its word at 432 with no test for null (finding 35 of the round of pull request 758) ended this program with the exit code 139.
    /// <c>Middle</c>'s block gives 8 and <c>Back</c>'s fill 7, so that a 7 from <c>Front</c> shows that <c>Middle</c> waited on
    /// <c>Back</c>'s fill and did not fill the key itself.
    /// </summary>
    [Fact]
    public void The_walk_of_a_wait_line_on_worker_threads_meets_an_actor_whose_top_activation_ends_after_the_line_went_on_from_it()
    {
        const string program = """
            cache numbers<int, int> for 60days

            int Slow() {
                Environment.Sleep(300ms)
                return 7
            }

            actor Back {
                mut int got = 0

                pub void Load() {
                    got = cached numbers[1] { Slow() }
                }

                pub int Got() => got
            }

            actor Middle {
                mut int got = 0

                pub void Read() {
                    got = cached numbers[1] { 8 }
                }

                pub int Got() => got
            }

            actor Front {
                mut int got = 0

                pub void Ask(Middle m, instant start) {
                    while start.Elapsed < 100ms {
                    }

                    Environment.Sleep(50ms)
                    got = m.Got()
                }

                pub int Got() => got
            }

            back = spawn Back()
            middle = spawn Middle()
            front = spawn Front()
            send front.Ask(middle, instant.Now)
            Environment.Sleep(20ms)
            send back.Load()
            Environment.Sleep(20ms)
            send middle.Read()
            print(front.Got())
            print(back.Got())
            """;
        if (Ran(program, "threads-walk-ended", "export KURZ_THREADS=4; ", AlongWaits()) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["7", "7"], run.Output);
        }
    }

    /// <summary>
    /// The runtime edited so that, on worker threads, the walk of a wait line waits 600 ms in <c>Along</c> after <c>Onward</c> found the
    /// actor the line goes on to, in which the actor it goes on from can end its top activation on another thread.
    /// </summary>
    private static CheckedRuntime AlongWaits() => ListTests.Edited(("runtime/common/runtime.kz",
        "        mut byte* waiter = null\n",
        "        if Threaded() {\n            long due = PauseClock() + 600000000\n            while PauseClock() < due {\n            }\n        }\n\n"
        + "        mut byte* waiter = null\n"));

    [Theory]
    [InlineData("abc")]
    [InlineData("")] // empty, as tokio refuses an empty `TOKIO_WORKER_THREADS`
    [InlineData("0")] // no whole number above 0
    [InlineData("-1")]
    [InlineData("+4")] // digits alone, where Rust's parse of a `usize` takes the `+`
    [InlineData(" 4")]
    [InlineData("4 ")]
    [InlineData("4.0")]
    [InlineData("2147483648")] // the greatest `int` and 1
    [InlineData("99999999999999999999")] // beyond a `long` too
    public void A_KURZ_THREADS_that_is_no_whole_number_above_0_ends_the_start_with_threads_variable_naming_the_value(string value) =>
        Refused($"export KURZ_THREADS='{value}'; ", $"error: threads-variable ({value})\n");

    [Fact]
    public void A_refused_KURZ_THREADS_ends_the_start_of_a_program_started_with_no_shell_on_every_system()
    {
        // U35 (on Windows, section 6, the owner, 2026-12-12, issue 775, comment 7649853468, Q6b): the value is set in the environment the
        // program is started with and no shell starts it, so that the job `compiler-windows` runs it with a program built for Windows,
        // which the tests through `/bin/sh` skip; a program with no `spawn` reads no `KURZ_THREADS` and runs
        foreach (var (text, name, expected) in new[]
        {
            ("print(\"start\")\n" + Spawns, "threads-refused-direct", (1, "", "error: threads-variable (x)\n")),
            ("print(\"start\")\n", "threads-refused-direct-none", (0, "start\n", "")),
        })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var executable = toolchain.Build(compilation.Program, name);
            var run = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
                new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "x" });
            Assert.Equal(expected, run);
        }
    }

    [Fact]
    public void Two_actors_whose_first_messages_read_a_file_at_once_on_worker_threads_make_one_pool_and_every_read_returns()
    {
        // S10, U35, issue 780: the pool of threads for blocking calls is made by the first job of the process, here by two actors on worker
        // threads whose first messages read a file at once, and published by a compare-exchange, the thread that lost giving its pool back,
        // so that both reads go to the one pool that stands and return; 500 runs of a program built once, on Linux, whose runtime alone
        // hands a read of a file to the pool
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        const string text = "actor Reader {\n    pub int Read() {\n        bytes = File.ReadAll(\"pool-race.txt\") else {\n            IoError e => return -1\n        }\n\n"
            + "        return bytes.Count\n    }\n}\n\na = spawn Reader()\nb = spawn Reader()\nparallel {\n    x = a.Read()\n    y = b.Read()\n}\n\nprint(x + y)\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "pool-race");
        var directory = Path.GetDirectoryName(executable)!;
        File.WriteAllText(Path.Combine(directory, "pool-race.txt"), "abc");
        for (var run = 0; run < 500; run++)
        {
            var ran = Processes.Capture(executable, [], directory, TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "4" });
            Assert.True(ran == (0, "6\n", ""), $"run {run}: {ran}");
        }
    }

    [Fact]
    public void A_KURZ_THREADS_that_is_not_UTF_8_ends_the_start_with_threads_variable_not_unicode() =>
        Refused("export KURZ_THREADS=\"$(printf '4\\377')\"; ", "error: threads-variable (not unicode)\n");

    [Theory]
    [InlineData("export KURZ_THREADS=1; ")]
    [InlineData("export KURZ_THREADS=4; ")]
    [InlineData("export KURZ_THREADS=007; ")] // digits alone, zeros in front among them
    [InlineData("")] // not set: the cores are read (`Cores`), and as many worker threads start where they are more than 1 (`workersAsked`)
    public void A_KURZ_THREADS_that_is_a_whole_number_above_0_or_none_starts_the_program(string setup)
    {
        if (Ran(Spawns, Named("threads-ok", setup), setup) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["1"], run.Output);
        }
    }

    private const string Crossing = """
        actor Counter {
            mut int count = 0
            mut string last = ""

            pub void Add(int n, string tag) {
                count = count + n
                last = tag
            }

            pub int Get() => count

            pub string Last() => "last {last}"
        }

        actor Hub {
            pub void Fire(List<Counter> all, int rounds) {
                for i in 0..<rounds {
                    for c in all {
                        send c.Add(1, "r{i}")
                    }
                }
            }

            pub int Total(List<Counter> all) {
                mut total = 0
                for c in all {
                    total = total + c.Get()
                }

                return total
            }
        }

        a = spawn Counter()
        b = spawn Counter()
        k = spawn Counter()
        h = spawn Hub()
        g = spawn Hub()
        send h.Fire([a, b, k], 300)
        send g.Fire([k, b, a], 300)
        print(h.Total([a, b, k]) >= 900)
        print(g.Total([a, b, k]))
        print(a.Last())

        """;

    /// <summary>
    /// U35, T17: on four worker threads two actors send 1800 messages, each with a <c>string</c> built in a heap of its own, to three
    /// others, which copy it into their own heaps at their turn, and the top-level code's calls read the counts and a result that holds
    /// a block, which the caller copies out of the callee's heap of its own: each hub's <c>Total</c> stands behind its <c>Fire</c> in its
    /// inbox, and each of its calls of <c>Get</c> behind its own sends (U5, U15), so that the second total counts every message.
    /// </summary>
    [Fact]
    public void Actors_on_worker_threads_take_messages_whose_arguments_and_results_cross_between_their_heaps()
    {
        if (Ran(Crossing, "threads-crossing", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["true", "1800", "last r299"], run.Output);
        }
    }

    /// <summary>
    /// The program of <see cref="A_call_through_an_interface_on_worker_threads_frees_the_heap_of_its_message"/>: 300000 calls of one
    /// actor to another through an interface inside one message, then the line <c>VmHWM</c> of the system's <c>/proc/self/status</c>,
    /// the peak of the process's resident memory.
    /// </summary>
    private const string InterfaceCalls = """
        interface Store {
            long Get(string key)
        }

        actor Cache : Store {
            pub long Get(string key) => long(key.Bytes.Count)
        }

        actor Driver {
            pub long Run(int count) {
                Store c = spawn Cache()
                mut long total = 0
                mut int i = 0
                while i < count {
                    total = total + c.Get("item number {i}")
                    i = i + 1
                }

                return total
            }
        }

        string | IoError Peak() {
            bytes = File.ReadAll("/proc/self/status")
            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => ""
            }

            for line in text.Split('\n') {
                if line.StartsWith("VmHWM:") {
                    return line
                }
            }

            return "none"
        }

        void | IoError Show() {
            print(spawn Driver().Run(300000))
            print(Peak())
        }

        Show() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// U1, U35, T17: a call through an interface that an actor implements builds its message in a heap of its own on worker threads, which
    /// the field of the message names (<c>Emitter.OwnHeapStored</c>), so that the receiver copies the arguments out of it and frees it, as
    /// every other message's: 300000 such calls inside one message on four worker threads keep the peak of the process's resident memory
    /// under 64 MiB. Built with the slot that left that field unwritten, the program kept every such heap: its peak was 234.8 MB on four
    /// worker threads, against 9.6 MB with the field written and 8.7 MB for the same calls made directly (2026-11-27, `--release` builds).
    /// </summary>
    [Fact]
    public void A_call_through_an_interface_on_worker_threads_frees_the_heap_of_its_message()
    {
        if (Ran(InterfaceCalls, "threads-interface-heap", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal("5288890", run.Output[0]);
            var peak = Regex.Match(run.Output[1], "^VmHWM:\\s+([0-9]+) kB$");
            Assert.True(peak.Success, run.Output[1]);
            Assert.True(long.Parse(peak.Groups[1].Value, CultureInfo.InvariantCulture) < 65536, run.Output[1]);
        }
    }

    /// <summary>
    /// The program of <see cref="A_page_a_worker_frees_of_a_heap_the_main_thread_carved_goes_back_to_the_main_thread"/>: 300000 calls of
    /// the top-level code to one actor, each with a <c>string</c> argument, then the line <c>VmHWM</c> of the system's
    /// <c>/proc/self/status</c>, the peak of the process's resident memory.
    /// </summary>
    private const string TopLevelCalls = """
        actor Cache {
            pub long Get(string key) => long(key.Bytes.Count)
        }

        long Calls(Cache s, int count) {
            mut long total = 0
            mut int i = 0
            while i < count {
                total = total + s.Get("item number {i}")
                i = i + 1
            }

            return total
        }

        string | IoError Peak() {
            bytes = File.ReadAll("/proc/self/status")
            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => ""
            }

            for line in text.Split('\n') {
                if line.StartsWith("VmHWM:") {
                    return line
                }
            }

            return "none"
        }

        void | IoError Show() {
            print(Calls(spawn Cache(), 300000))
            print(Peak())
        }

        Show() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// Section 3 of the design record (issue 673, comment 7236862307, Q1): a page of a heap that one thread carved and another frees goes
    /// back to the thread that carved it, onto its list of frees from other threads, which it takes into its pools where an allocation
    /// finds its pool of a size empty (<c>Freed</c>, <c>Given</c>, <c>Returned</c> in <c>std/std.kz</c>): the top-level code's thread
    /// makes the heap of each call's message and the callee's worker frees it, so that 300000 such calls on four worker threads keep the
    /// peak of the process's resident memory under 64 MiB. With each page freed into the pools of the thread that freed it, the main
    /// thread carved a new page for each call: the program peaked at 229568 kB on four worker threads, against 2572 kB with the pages
    /// given back (2026-11-27, comments 7227720702 and 7228721418, `--release` builds).
    /// </summary>
    [Fact]
    public void A_page_a_worker_frees_of_a_heap_the_main_thread_carved_goes_back_to_the_main_thread()
    {
        if (Ran(TopLevelCalls, "threads-top-level-pages", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal("5288890", run.Output[0]);
            var peak = Regex.Match(run.Output[1], "^VmHWM:\\s+([0-9]+) kB$");
            Assert.True(peak.Success, run.Output[1]);
            Assert.True(long.Parse(peak.Groups[1].Value, CultureInfo.InvariantCulture) < 65536, run.Output[1]);
        }
    }

    /// <summary>
    /// U35, T16 2: the wait of a call of the top-level code reads no block of the call's message after its push, since the callee's
    /// worker can run the message and free its heap of its own while the main thread holds no epoch (`OwnLeft`, `Unpinned`), but where
    /// it finds nothing left to run, under the lock of the process (`Answer`): 2000 calls to fresh actors on four worker threads, built
    /// with the allocator that makes every block it frees inaccessible (<see cref="ListTests.Fenced"/>), so that such a read ends the run
    /// with the system's signal: while the wait read the message's chain before it, 64 of 100 runs of this program ended so beside a run
    /// of the suite, and none of 100 after the change. A run on a machine with no other load ends so less often, so that this test can
    /// pass on a build that reads the freed block.
    /// </summary>
    [Fact]
    public void The_wait_of_a_call_of_the_top_level_code_reads_no_block_of_its_message_that_a_worker_freed()
    {
        const string text = """
            actor Echo {
                pub int Get(int n) => n
            }

            mut sum = 0
            mut i = 0
            while i < 2000 {
                e = spawn Echo()
                sum = sum + e.Get(i)
                i = i + 1
            }

            print(sum)

            """;
        if (Ran(text, "threads-echo-fenced", "export KURZ_THREADS=4; ", ListTests.Fenced) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["1999000"], run.Output);
        }
    }

    /// <summary>
    /// U5, U35: the messages one sender sends to one actor run in the order it sent them on worker threads, a hub's sends and the
    /// top-level code's alike, each receiver counting a message that does not follow the one before it.
    /// </summary>
    [Fact]
    public void The_messages_of_one_sender_run_in_its_order_on_worker_threads()
    {
        const string text = """
            actor Checker {
                mut int expected = 0
                mut int wrong = 0

                pub void Take(int n) {
                    if n != expected {
                        wrong = wrong + 1
                    }

                    expected = n + 1
                }

                pub string Report() => "{expected} {wrong}"
            }

            actor Sender {
                pub void Run(Checker target, int count) {
                    for i in 0..<count {
                        send target.Take(i)
                    }
                }

                pub int Done() => 1
            }

            x = spawn Checker()
            y = spawn Checker()
            s = spawn Sender()
            send s.Run(x, 3000)
            for i in 0..<3000 {
                send y.Take(i)
            }

            print(s.Done())
            print(x.Report())
            print(y.Report())

            """;
        if (Ran(text, "threads-order", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["1", "3000 0", "3000 0"], run.Output);
        }
    }

    /// <summary>
    /// S28, U35: an actor that sleeps on a worker thread parks among that thread's timers, which wake it there, while the others run,
    /// and the top-level code sleeps on the main thread; the actor's sleep lasts at least its length. The sleep of 500 ms that `Nap`
    /// prints after is the margin by which `7` comes first, which a wake late by tens of milliseconds on a loaded machine keeps.
    /// </summary>
    [Fact]
    public void An_actor_that_sleeps_on_a_worker_thread_parks_while_the_others_run()
    {
        const string text = """
            actor Napper {
                pub void Nap() {
                    Environment.Sleep(500ms)
                    print("napped")
                }

                pub bool Measured() {
                    start = instant.Now
                    Environment.Sleep(20ms)
                    return start.Elapsed >= 20ms
                }
            }

            actor Quick {
                pub int Get() => 7
            }

            a = spawn Napper()
            q = spawn Quick()
            send a.Nap()
            print(q.Get())
            print(a.Measured())
            Environment.Sleep(10ms)
            print("slept")

            """;
        if (Ran(text, "threads-sleep", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["7", "napped", "true", "slept"], run.Output);
        }
    }

    /// <summary>
    /// U37, U38, S9, S10, S20, S28: the waits of a message end at the deadline of the chain its call started, where they would end after
    /// it: a sleep, a read of a socket whose own bound comes after it, a run of a child, which is killed, and an opening of a FIFO that no writer
    /// opens, a wait on the pool of threads with no bound of its own; each raises <c>call-timeout</c> at its line in the actor, the actor's
    /// crash, and the call raises it at its own line in the code that waits (section 6, the owner, 2026-12-11, issue 750, comment
    /// 7624109333, Q1 to Q3), on one worker thread and on four. Under a deadline past the end of every wait, the positive control, each wait
    /// ends as it would: the sleep wakes, the read's own bound gives <c>TimedOut</c>, and the child ends after it wrote its file, which
    /// the killed child never writes.
    /// </summary>
    [Theory]
    [InlineData("1")]
    [InlineData("4")]
    public void Each_wait_of_a_message_ends_at_its_chain_s_deadline_and_a_child_it_waits_for_is_killed(string threads)
    {
        const string text = """
            actor Waiter {
                pub void Nap() {
                    Environment.Sleep(300ms)
                    print("woke")
                }

                pub void Listen() {
                    Read() else {
                        IoError e => print("read: {e.Kind}")
                    }
                }

                pub void Run() {
                    Child() else {
                        IoError e => print("child: {e.Kind}")
                        ExitError e => print("child: {e}")
                    }
                }

                pub void Open() {
                    Fifo() else {
                        IoError e => print("open: {e.Kind}")
                    }
                }
            }

            void | IoError Read() {
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                server.SetReadTimeout(300ms)
                mut buffer = Bytes()
                n = server.Read(mut buffer, 1)
                print("read {n}")
                client.Close()
            }

            void | IoError | ExitError Child() {
                Command.New("sh").Arg("-c").Arg("sleep 0.3; echo late > waits-late").Status()
                print("ran")
            }

            void | IoError Fifo() {
                f = File.Open("waits-fifo")
                f.Close()
                print("opened")
            }

            int Called(int which) {
                w = spawn Waiter()
                v = attempt {
                    within BOUND {
                        if which == 0 {
                            w.Nap()
                        } else if which == 1 {
                            w.Listen()
                        } else if which == 2 {
                            w.Run()
                        } else {
                            w.Open()
                        }
                    }

                    return 0
                } else {
                    Crashed c => {
                        print("{c.Reason.Kind} {c.Place.Line}")
                        1
                    }
                }

                return v
            }

            void | IoError | ExitError Main() {
                if File.Exists("waits-late") {
                    File.Delete("waits-late")
                }

                if File.Exists("waits-fifo") {
                    File.Delete("waits-fifo")
                }

                Command.New("mkfifo").Arg("waits-fifo").Status()
                for which in 0..<COUNT {
                    print(Called(which))
                }

                Environment.Sleep(500ms)
                print("late {File.Exists("waits-late")}")
            }

            Main() else {
                IoError e => print(e)
                ExitError e => print(e)
            }

            """;
        var setup = $"export KURZ_THREADS={threads}; ";
        if (Ran(text.Replace("BOUND", "5s", StringComparison.Ordinal).Replace("COUNT", "3", StringComparison.Ordinal), "threads-waits-" + threads, setup) is { } control)
        {
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["woke", "0", "read: TimedOut", "0", "ran", "0", "late true"], control.Output);
        }

        if (Ran(text.Replace("BOUND", "50ms", StringComparison.Ordinal).Replace("COUNT", "4", StringComparison.Ordinal), "threads-waits-cut-" + threads, setup) is { } run)
        {
            Assert.True(run.Code == 0, $"exit code {run.Code}, error: {run.Error}");
            Assert.Equal(["CallTimeout 54", "1", "CallTimeout 56", "1", "CallTimeout 58", "1", "CallTimeout 60", "1", "late false"], run.Output);
            foreach (var line in new[] { 3, 33, 39, 44 })
            {
                Assert.Matches($"Waiter#[0-9]+ crashed: call-timeout at program[.]kz:{line}\n", run.Error);
            }
        }
    }

    /// <summary>
    /// U18, U22, U35: where the top-level code waits and every worker thread parked with no actor to run, no activation asleep, no
    /// registration of its poller and no restart's pause, the last worker to park wakes the main thread, whose wait raises <c>deadlock</c>,
    /// the timers of the calls that wait counting for nothing, as on one thread (section 6, Go's <c>checkdead</c>): the top-level code's call
    /// of <c>Peek</c> waits in <c>A</c>'s inbox behind <c>Fail</c>, and at <c>A</c>'s restart its constructor waits on <c>B.Ask</c>, whose
    /// call of <c>Peek</c> waits in that inbox for the constructor, a loop through a start that layer 3 does not see (U60), so that the error
    /// names that call, as <c>actors/restart-reentrant.kz</c> shows on one thread, well within the five seconds of the calls' default bound.
    /// </summary>
    [Fact]
    public void A_wait_of_the_top_level_code_that_nothing_on_the_worker_threads_can_answer_raises_deadlock()
    {
        const string text = """
            actor B {
                mut A? a = null

                pub void Set(A x) {
                    a = x
                }

                pub int Ask() {
                    x = a
                    if x != null {
                        return vouch x.Peek()
                    }

                    return 0
                }
            }

            actor A(B Other) {
                int first = Other.Ask()

                pub int Peek() => first

                pub void Fail() {
                    throw "a fails"
                }
            }

            b = spawn B()
            a = spawn A(b)
            b.Set(a)
            send a.Fail()
            print(a.Peek())

            """;
        if (Ran(text, "threads-deadlock", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.EndsWith("error: deadlock at program.kz:11\n", run.Error, StringComparison.Ordinal);
            Assert.Empty(run.Output);
        }
    }

    /// <summary>
    /// U20, U25, U35: a call of the top-level code that looked an actor up before the crash's <c>stop</c> ended it, and pushes its message
    /// after the end drained its inbox, raises <c>actor-gone</c> on worker threads, as <c>actors/crash-stop.kz</c> shows: the free of the
    /// ended actor's first page, which answers such a message <c>gone</c> (the runtime's <c>Unreached</c>), waits on the list of the
    /// worker that ended it for every thread to pass a turn, and a worker that parks puts that list on the scheduler's, which the main
    /// thread makes where its wait finds nothing left to run (<c>Flushed</c>, <c>RootReclaimed</c>; section 6, the owner, 2026-11-28,
    /// #678, comment 7244105840, "Flush frees at park"), so that the wait does not raise <c>deadlock</c>. The runtime is edited so that an
    /// actor's end waits for the call at line 18 to look it up, a word of the scheduler's block that the edit alone writes (at 120), and
    /// that call, after its look-up, waits with its epoch held while the actor has not ended, and 50 ms more, in which the worker drains the inbox,
    /// defers the free while the main thread's epoch holds it back and parks, and waits 50 ms more after its push, so that a worker the push
    /// woke runs its turn while that epoch still holds the free back and parks again: the order that 7 of 2000 runs of the case on four
    /// worker threads took on 2026-11-28, made in every run, where only the main thread's wait is left to make the free. Without the end's
    /// wait the look-up came after the end in 20 of 30 runs, which raise <c>actor-gone</c> at the look-up whatever the free does.
    /// </summary>
    [Fact]
    public void A_call_pushed_to_an_actor_after_its_crash_s_stop_drained_it_raises_actor_gone_on_worker_threads()
    {
        const string text = """
            actor Flaky {
                pub void Fail() {
                    throw "flaky"
                }

                pub int Ping() => 1
            }

            actor Other {
                pub int Ping() => 2
            }

            f = spawn Flaky() on crash stop
            o = spawn Other()
            print(f.Ping())
            send f.Fail()
            print(o.Ping())
            print(f.Ping())

            """;
        var late = ListTests.Edited(("runtime/common/runtime.kz",
            "    long fileCount = long(file.Bytes.Count)\n    Pinned()\n    byte* state = Lookup(index, number)\n",
            "    long fileCount = long(file.Bytes.Count)\n    Pinned()\n    byte* state = Lookup(index, number)\n"
            + "    if state != null && line == 18 && file == \"program.kz\" {\n        raw {\n"
            + "            AtomicInt.FromPtr(Ptr<int>(scheduler + 120)).Store(1, MemoryOrder.Release)\n"
            + "            while AtomicInt.FromPtr(Ptr<int>(state - 88)).Load(MemoryOrder.Acquire) != 3 {\n            }\n\n"
            + "            long due = PauseClock() + 50000000\n            while PauseClock() < due {\n            }\n        }\n    }\n\n"),
            ("runtime/common/runtime.kz",
            "        Pushed(state - 144, message)\n        int life = *Ptr<int>(state - 88)\n        if Threaded() || (life != 1 && life != 5) {\n            Wake(state)\n        }\n",
            "        Pushed(state - 144, message)\n        int life = *Ptr<int>(state - 88)\n        if Threaded() || (life != 1 && life != 5) {\n            Wake(state)\n        }\n\n"
            + "        if line == 18 && file == \"program.kz\" {\n            long after = PauseClock() + 50000000\n"
            + "            while PauseClock() < after {\n            }\n        }\n"),
            ("runtime/common/runtime.kz", "void EndActor(byte* state) {\n    Moved(state)\n",
            "void EndActor(byte* state) {\n    raw {\n        if Threaded() {\n"
            + "            while AtomicInt.FromPtr(Ptr<int>(scheduler + 120)).Load(MemoryOrder.Acquire) == 0 {\n            }\n        }\n    }\n\n"
            + "    Moved(state)\n"));
        if (Ran(text, "threads-stop-late", "export KURZ_THREADS=4; ", late) is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Equal(["1", "2"], run.Output);
            Assert.EndsWith("error: actor-gone at program.kz:18\n", run.Error, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// U13, U21, U22, U35: the crash of <c>Parent</c> on a worker thread ends its child, under a hold of the child that its crash's thread
    /// takes (the runtime's <c>HeldAlone</c>, <c>EndChildren</c>), before its restart, so that the top-level
    /// code, whose call of <c>Kid</c> waits in the inbox behind <c>Boom</c> for that restart, finds the child ended: its call of
    /// <c>Get</c> raises <c>actor-gone</c>, as the case <c>actors/crash-children-end.kz</c> shows on one thread, whose <c>send</c> to the
    /// child after <c>Boom</c> has no order on more than one.
    /// </summary>
    [Fact]
    public void The_children_of_an_actor_that_crashes_on_a_worker_thread_end_with_its_crash()
    {
        const string text = "actor Child {\n    pub int Get() => 1\n}\n\nactor Parent {\n    mut Child? kid = null\n\n    pub void Make() {\n"
            + "        kid = spawn Child()\n    }\n\n    pub Child? Kid() => kid\n\n    pub void Boom() {\n        throw \"parent fails\"\n    }\n}\n\n"
            + "p = spawn Parent()\np.Make()\nkid = p.Kid()\nsend p.Boom()\nprint(p.Kid() == null)\nif kid != null {\n    print(kid.Get())\n}\n";
        if (Ran(text, "threads-children", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Equal(["true"], run.Output);
            Assert.EndsWith("error: actor-gone at program.kz:25\n", run.Error, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Z1, U13, U35: an actor that a statement of a <c>parallel</c> block spawns is the statement's child and ends with it, so that the
    /// call of the code after the block raises <c>actor-gone</c> on worker threads, as <c>parallel/spawn-ends.kz</c> shows: the message of
    /// the statement ends the children of its child before it sets the reply that wakes that code (the runtime's <c>ChildrenEnded</c>,
    /// <c>Replied</c>). The runtime is edited so that the child's thread waits 50 ms between the message and the child's end
    /// (<see cref="EndWaits"/>): the order that 2 of 3000 runs of the case on four worker threads took on 2026-12-02, where the children
    /// ended at the child's end alone, made in every run.
    /// </summary>
    [Fact]
    public void An_actor_a_statement_of_a_parallel_block_spawns_has_ended_when_the_code_after_the_block_calls_it_on_worker_threads()
    {
        const string text = "actor Worker {\n    pub int Get() => 7\n}\n\nparallel {\n    w = spawn Worker()\n    b = 2\n}\nprint(w.Get() + b)\n";
        if (Ran(text, "threads-statement-ends", "export KURZ_THREADS=4; ", EndWaits()) is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Empty(run.Output);
            Assert.EndsWith("error: actor-gone at program.kz:9\n", run.Error, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// U46, U13, U35: an actor that the block of an <c>attempt</c> spawns is the child's child and ends with it, so that a call of the
    /// value the block gives raises <c>actor-gone</c> on worker threads: the message of the block ends the children of its child before it
    /// sets the reply that wakes the code that waits (the runtime's <c>ChildrenEnded</c>, <c>Replied</c>), under the runtime of
    /// <see cref="EndWaits"/>; 5 of 3000 runs of this program on four worker threads gave 7 on 2026-12-02, where the children ended at
    /// the child's end alone.
    /// </summary>
    [Fact]
    public void An_actor_the_block_of_an_attempt_spawns_has_ended_when_the_code_after_the_attempt_calls_it_on_worker_threads()
    {
        const string text = "actor Worker {\n    pub int Get() => 7\n}\n\nw = attempt { spawn Worker() } else {\n    Crashed c => spawn Worker()\n}\n"
            + "print(w.Get())\n";
        if (Ran(text, "threads-attempt-ends", "export KURZ_THREADS=4; ", EndWaits()) is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Empty(run.Output);
            Assert.EndsWith("error: actor-gone at program.kz:8\n", run.Error, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The program of the tests of an <c>attempt</c>'s value that holds a block on worker threads: an <c>attempt</c> of the top-level code
    /// whose block gives a list of strings, 200 times, and one of an actor's message whose block gives an instance of a class.
    /// </summary>
    private const string AttemptValues = """
        class Box(string Name, List<int> Items)

        actor Maker {
            pub string Run(int i) {
                b = attempt { Box("box {i}", [i, i + 1]) } else {
                    Crashed c => Box("none", [])
                }

                return "{b.Name} {b.Items}"
            }
        }

        m = spawn Maker()
        mut total = 0
        for i in 0..<200 {
            xs = attempt { ["a {i}", "b {i * 2}"] } else {
                Crashed c => ["c"]
            }

            total = total + xs[1].Bytes.Count
        }

        print(total)
        print(m.Run(3))

        """;

    /// <summary>
    /// U12, U35, issue 684: on worker threads the child of an <c>attempt</c> crosses the block's value that holds a block into a heap of
    /// its own (the runtime's <c>ResultHeap</c>), never into the heap of the code that waits, which a call of that code's chain can
    /// allocate in on its own thread meanwhile, and the code that waits copies the value out of it into its own heap as its wait returns
    /// and frees it (<c>ResultOwn</c>, <c>HeapFree</c>), as a call's result does (section 6, T17 1): the IR of the program built for Linux
    /// on x86-64, on every machine, since the forms are the same on one thread, where <c>ResultHeap</c> gives the heap of the code that
    /// waits and <c>ResultOwn</c> null.
    /// </summary>
    [Fact]
    public void The_child_of_an_attempt_crosses_a_value_that_holds_a_block_into_a_heap_the_code_that_waits_copies_it_out_of_and_frees()
    {
        var ir = Builder.Compile(SourceText.FromString("program.kz", AttemptValues), [], Builder.CheckRuntime(Target.Linux, Arch.X64), testBuild: true).Program!.Ir;
        var functions = ir.Split("\ndefine ").Skip(1).ToList();
        var runs = functions.Where(f => f.StartsWith("internal void @\"attempt.run.", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, runs.Count);
        foreach (var run in runs)
        {
            var heap = run.IndexOf("@\"rt.common.ResultHeap.", StringComparison.Ordinal);
            Assert.True(heap >= 0, $"{run[..run.IndexOf('(', StringComparison.Ordinal)]} crosses its value into no heap of its own");
            Assert.True(heap < run.IndexOf("@\"rt.common.Replied.", StringComparison.Ordinal), "the value crosses after the reply is set");
        }

        var waits = functions.Where(f => f.Contains("call ptr @\"rt.common.Attempted.", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, waits.Count);
        foreach (var wait in waits)
        {
            // each wait's copy is tied to its `attempt` by the reply both read, so that the copy of a message call's result after it, which
            // reads another reply, holds none of them
            var attempted = Regex.Matches(wait, "call ptr @\"rt\\.common\\.Attempted\\.[^\"]*\"\\(ptr (%[^,]+),");
            Assert.NotEmpty(attempted);
            foreach (Match a in attempted)
            {
                var own = Regex.Match(wait[a.Index..], $"call ptr @\"rt\\.common\\.ResultOwn\\.[^\"]*\"\\(ptr {Regex.Escape(a.Groups[1].Value)}\\)");
                Assert.True(own.Success, $"the code that waits reads no heap of the value's own after the wait on {a.Groups[1].Value}");
                Assert.True(wait.IndexOf(".HeapFree.", a.Index + own.Index, StringComparison.Ordinal) > a.Index + own.Index, "the code that waits frees no heap of the value's own");
            }
        }
    }

    /// <summary>
    /// U12, U35, issue 684: the program of <see cref="AttemptValues"/> on four worker threads, with the allocator that makes every block it
    /// frees inaccessible (<see cref="ListTests.Fenced"/>), reads each value its <c>attempt</c>s gave after the heap of its own was freed:
    /// what it reads is the copy in the heap of the code that waits.
    /// </summary>
    [Fact]
    public void The_value_of_an_attempt_that_holds_a_block_is_read_after_its_heap_of_its_own_is_freed_on_worker_threads()
    {
        if (Ran(AttemptValues, "threads-attempt-values", "export KURZ_THREADS=4; ", ListTests.Fenced) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["945", "box 3 [3, 4]"], run.Output);
        }
    }

    /// <summary>
    /// The runtime edited so that, on worker threads, the thread of an actor that ends after its message, the child of an <c>attempt</c>
    /// or of a statement of a <c>parallel</c> block among them, waits 50 ms between the end of that message and the actor's end (the
    /// runtime's <c>Run</c>), in which the code the message's reply woke runs on another thread.
    /// </summary>
    private static CheckedRuntime EndWaits() => ListTests.Edited(("runtime/common/runtime.kz",
        "            if below == null && Ending(state) {\n                EndActor(state)\n",
        "            if below == null && Ending(state) {\n                if Threaded() {\n                    long due = PauseClock() + 50000000\n"
        + "                    while PauseClock() < due {\n                    }\n                }\n\n                EndActor(state)\n"));

    /// <summary>
    /// U13, U20, U46, U35: the crash of the child of an <c>attempt</c> on a worker thread ends the actor its block spawned before the
    /// answer <c>callee crashed</c> wakes the code that waits (the runtime's <c>Fall</c>, which ends the children before its second loop
    /// answers the calls the activations run), so that <c>Keeper</c>, which the block handed that actor, finds it ended: its call of
    /// <c>Get</c> raises <c>actor-gone</c>, <c>Keeper</c> crashes, and the top-level code's call of <c>Use</c> raises
    /// <c>callee-crashed</c>. The runtime is edited so that the thread of a fall waits 50 ms after each such answer
    /// (<see cref="AnswerWaits"/>): the order in which 2 of 3000 runs of this program on four worker threads printed 7 on 2026-12-02,
    /// where the answer came before the end of the children, made in every run.
    /// </summary>
    [Fact]
    public void A_caller_a_crash_s_answer_wakes_on_worker_threads_finds_the_children_of_the_crashed_actor_ended()
    {
        const string text = "actor Worker {\n    pub int Get() => 7\n}\n\nactor Keeper {\n    mut Worker? kept = null\n\n"
            + "    pub void Keep(Worker w) {\n        kept = w\n    }\n\n    pub int Use() {\n        held = kept\n        if held != null {\n"
            + "            return held.Get()\n        }\n\n        return -1\n    }\n}\n\nkeeper = spawn Keeper()\nattempt {\n    w = spawn Worker()\n"
            + "    keeper.Keep(w)\n    throw \"fails\"\n} else {\n    Crashed c => print(\"crashed\")\n}\nprint(keeper.Use())\n";
        if (Ran(text, "threads-crash-children", "export KURZ_THREADS=4; ", AnswerWaits()) is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Equal(["crashed"], run.Output);
            Assert.Contains("crashed: actor-gone at program.kz:15\n", run.Error, StringComparison.Ordinal);
            Assert.EndsWith("error: callee-crashed at program.kz:30\n", run.Error, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The runtime edited so that, on worker threads, the thread of a fall waits 50 ms after each answer <c>callee crashed</c> it gives the
    /// call an activation of the falling actor runs (the runtime's <c>Fall</c>), in which the code that answer woke runs on another thread.
    /// </summary>
    private static CheckedRuntime AnswerWaits() => ListTests.Edited(("runtime/common/runtime.kz",
        "                Signal(reply, 2)\n",
        "                Signal(reply, 2)\n                if Threaded() {\n                    long due = PauseClock() + 50000000\n"
        + "                    while PauseClock() < due {\n                    }\n                }\n"));

    /// <summary>
    /// U19, U35: the crash of <c>Flaky</c> and its restart hold <c>Flaky</c> alone, while <c>Busy</c> runs a message of three seconds on
    /// another worker thread with no call and no wait in it (section 6, the owner, 2026-11-26, #519, comment 7194874125, "Per-actor holds
    /// (Recommended)"), so that the top-level code's call of <c>Ping</c>, which waits in the inbox for the restart, returns well within
    /// that message, where a world that waits for every other worker's turn would hold the crash to its end.
    /// </summary>
    [Fact]
    public void A_crash_on_a_worker_thread_holds_only_its_actor_while_another_worker_runs_a_long_message()
    {
        const string text = """
            void Hold(duration d) {
                instant start = instant.Now
                while start.Elapsed < d {
                }
            }

            actor Busy {
                pub void Spin() {
                    Hold(3s)
                }
            }

            actor Flaky {
                pub void Fail() {
                    throw "flaky"
                }

                pub int Ping() => 1
            }

            b = spawn Busy()
            f = spawn Flaky() on crash restart after 1ms
            send b.Spin()
            instant begun = instant.Now
            send f.Fail()
            print(f.Ping())
            print(begun.Elapsed < 2s)

            """;
        if (Ran(text, "threads-hold", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["1", "true"], run.Output);
            Assert.Equal(["Flaky#2 crashed: thrown \"flaky\" at program.kz:15"], Logged(run.Error));
        }
    }

    /// <summary>
    /// U25, U35: a crash that <c>Worker</c>'s policy escalates on a worker thread reaches <c>Boss</c> as a signal, which the holder of
    /// <c>Boss</c> takes before its messages (the runtime's <c>Forwarded</c> and <c>Signaled</c>; section 6, the owner, 2026-11-26, #519,
    /// comment 7194874125), so that <c>Boss</c> falls with <c>Worker</c>'s crash and writes the one log line in its own name with the
    /// child's words, as one thread writes it, and restarts with its count at 0, which the top-level code's calls of <c>Count</c> find
    /// once the restart ran.
    /// </summary>
    [Fact]
    public void A_crash_a_child_escalates_on_a_worker_thread_reaches_its_supervisor_as_a_signal()
    {
        const string text = """
            actor Worker {
                pub void Fail() {
                    throw "worker fails"
                }
            }

            actor Boss {
                mut int n = 0

                pub void Go() {
                    n = n + 1
                    w = spawn Worker() on crash escalate
                    send w.Fail()
                }

                pub int Count() => n
            }

            b = spawn Boss()
            b.Go()
            mut seen = b.Count()
            mut tries = 0
            while seen != 0 && tries < 1000000 {
                seen = b.Count()
                tries = tries + 1
            }

            print(seen)

            """;
        if (Ran(text, "threads-escalate", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["0"], run.Output);
            Assert.Equal(["Boss#1 crashed: thrown \"worker fails\" at program.kz:3"], Logged(run.Error));
        }
    }

    /// <summary>
    /// U26, U35: the crash of <c>Flaky</c> past its <c>max 1 in 1min</c> on a worker thread sends its supervisor <c>restart-limit</c> as a
    /// signal (section 6, the owner, 2026-11-26, #519, comment 7194874125), so that <c>Boss</c> crashes with <c>restart-limit</c> at the
    /// line of the <c>spawn</c> after the two log lines of <c>Flaky</c>'s crashes, as one thread writes them, and restarts with its count at 0.
    /// </summary>
    [Fact]
    public void A_restart_limit_on_a_worker_thread_reaches_the_supervisor_as_a_signal()
    {
        const string text = """
            actor Flaky {
                pub void Fail() {
                    throw "flaky"
                }
            }

            actor Boss {
                mut int n = 0

                pub void Go() {
                    n = n + 1
                    f = spawn Flaky() on crash restart after 1ms max 1 in 1min
                    send f.Fail()
                    send f.Fail()
                }

                pub int Count() => n
            }

            b = spawn Boss()
            b.Go()
            mut seen = b.Count()
            mut tries = 0
            while seen != 0 && tries < 1000000 {
                seen = b.Count()
                tries = tries + 1
            }

            print(seen)

            """;
        if (Ran(text, "threads-restart-limit", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["0"], run.Output);
            Assert.Equal(
                ["Flaky#2 crashed: thrown \"flaky\" at program.kz:3", "Flaky#2 crashed: thrown \"flaky\" at program.kz:3", "Boss#1 crashed: restart-limit at program.kz:12"],
                Logged(run.Error));
        }
    }

    /// <summary>
    /// U35, U60: in each of 200 rounds <c>Left</c> and <c>Right</c> call each other at once on two worker threads, each holding its thread
    /// to the same moment, 2 ms after the round's start, and the walk of each
    /// wait, which runs with no lock, may find the loop at the same moment; the loop is confirmed under the lock of the process before a
    /// wait raises (section 6, T72 2; the runtime's <c>LoopHeld</c>), so that at most one of the two raises <c>deadlock</c> in a round,
    /// its new instance answering the other's call, as <c>actors/deadlock.kz</c> shows on one thread; a round whose call of
    /// <c>Value</c> reaches the other's inbox before the top-level code's <c>send</c> of <c>Ask</c> closes no loop.
    /// </summary>
    [Fact]
    public void A_loop_two_actors_close_at_once_on_worker_threads_raises_one_deadlock()
    {
        const string text = """
            actor Left {
                mut int got = 0

                pub void Ask(Right other, instant start) {
                    while start.Elapsed < 2ms {
                    }

                    got = other.Value()
                }

                pub int Value() => 1
            }

            actor Right {
                mut int got = 0

                pub void Ask(Left other, instant start) {
                    while start.Elapsed < 2ms {
                    }

                    got = other.Value()
                }

                pub int Value() => 2
            }

            mut i = 0
            mut sum = 0
            while i < 200 {
                l = spawn Left() on crash restart after 1ms
                r = spawn Right() on crash restart after 1ms
                begun = instant.Now
                send l.Ask(r, begun)
                send r.Ask(l, begun)
                sum = sum + l.Value() + r.Value()
                i = i + 1
            }

            print(sum)

            """;
        if (Ran(text, "threads-loop-once", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["600"], run.Output);
            var rounds = Logged(run.Error).Select(line => Regex.Match(line, "^(?:Left|Right)#([0-9]+) crashed: deadlock ")).ToList();
            Assert.All(rounds, match => Assert.True(match.Success, match.Value));
            Assert.NotEmpty(rounds);
            Assert.All(rounds.GroupBy(match => (long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + 1) / 2), round => Assert.Single(round));
        }
    }

    /// <summary>
    /// The name of a build of the kind <paramref name="kind"/> after <paramref name="setup"/>, the same in every run of the tests: the
    /// first 16 hexadecimal digits of the SHA-256 of the setup's UTF-8 bytes, where <c>string.GetHashCode</c> differs in each process.
    /// </summary>
    private static string Named(string kind, string setup) =>
        $"{kind}-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(setup)))[..16]}";

    /// <summary>
    /// The lines of <paramref name="error"/>, where the log line of an actor's crash has its time, its level, the span of P8 and its
    /// category taken off, and every other line stays whole.
    /// </summary>
    private static List<string> Logged(string error) =>
        [.. error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => Regex.Replace(line, "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\\.[0-9]{3}Z Error [^{:\\s]+(?:\\{chain=[0-9a-f]{32}\\})?: Kurz\\.Actor: ", ""))];

    /// <summary>
    /// U35: with <c>KURZ_THREADS</c> set to 1 every actor runs on the main thread in the top-level code's waits, first in, first out, as a
    /// case marked <c>// threads: 1</c> runs (assumed in section 6), so that the two actors <c>Go</c> wakes say their lines in the order it
    /// woke them, where one worker thread would run the actor woken last first, from its waker's slot, as Go's <c>runnext</c> runs it
    /// (section 6, Q5).
    /// </summary>
    [Fact]
    public void KURZ_THREADS_set_to_1_runs_every_actor_on_the_main_thread_first_in_first_out()
    {
        const string text = """
            actor Speaker {
                pub void Say(string s) {
                    print(s)
                }

                pub int Ping() => 1
            }

            actor Waker {
                pub void Go(Speaker first, Speaker second) {
                    send first.Say("a")
                    send second.Say("b")
                }
            }

            a = spawn Speaker()
            b = spawn Speaker()
            w = spawn Waker()
            w.Go(a, b)
            print(a.Ping() + b.Ping())

            """;
        if (Ran(text, "threads-one", "export KURZ_THREADS=1; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["a", "b", "2"], run.Output);
        }
    }

    /// <summary>
    /// U35: the path of a message on one thread pays, at each form on it that only the worker threads go on in, the test of the worker
    /// threads, a load and a branch, and no call (the owner, 2026-11-26, #519, comment
    /// 7204486070, Q1): the emitter marks the forms only the worker threads reach <c>noinline</c> and <c>cold</c>
    /// (<c>Emitter.WorkerForms</c>), and the helpers of that path that the worker threads call too <c>alwaysinline</c>
    /// (<c>Emitter.InLine</c>). A program of sends and a call to an actor, built for Linux on x86-64 on every machine,
    /// its IR optimised as a release build optimises it, calls
    /// none of the helpers, which stayed calls without the mark, and still calls <c>RootSlept</c>, which its one caller took in
    /// without its mark (LLVM writes a name without its quotes where it needs none).
    /// </summary>
    [Fact]
    public void A_build_of_one_thread_takes_the_helpers_of_a_message_into_their_callers_and_keeps_the_forms_of_the_worker_threads_calls()
    {
        const string text = """
            actor Counter {
                mut long n = 0

                pub void Add(long x) {
                    n = n + x
                }

                pub long Get() => n
            }

            c = spawn Counter()
            mut long i = 0
            while i < 1000 {
                send c.Add(1)
                i = i + 1
            }

            print(c.Get())

            """;
        var program = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, Arch.X64), testBuild: false, cpu: () => Cpu.Baseline).Program!;
        var defines = program.Ir.Split('\n').Where(l => l.StartsWith("define internal ", StringComparison.Ordinal)).ToList();
        foreach (var form in new[] { "RootSlept", "QueueLocal", "QueueHeld", "Answered", "Deferred", "PinnedHeld", "LeftToHolder" })
        {
            var define = defines.Single(l => l.Contains($"@\"rt.common.{form}.", StringComparison.Ordinal));
            Assert.Contains(" noinline", define, StringComparison.Ordinal);
            Assert.Contains(" cold", define, StringComparison.Ordinal);
        }

        var directory = Path.Combine(toolchain.Directory, "threads-one-path");
        Directory.CreateDirectory(directory);
        var input = Path.Combine(directory, "program.ll");
        var output = Path.Combine(directory, "optimised.ll");
        File.WriteAllText(input, program.Ir);
        List<string> arguments = ["--target=x86_64-unknown-linux-gnu", "-O2", "-S", "-emit-llvm", input, "-o", output];
        if (program.CpuFlag is { } cpu)
        {
            arguments.Add(cpu);
        }

        var (code, _, error) = Processes.Capture(toolchain.Clang.Path, arguments, null, TimeSpan.FromMinutes(2));
        Assert.True(code == 0, error);
        var optimised = File.ReadAllLines(output);
        static int Calls(IEnumerable<string> lines, string name) =>
            lines.Count(l => l.Contains("call ", StringComparison.Ordinal)
                && (l.Contains($"@\"rt.common.{name}.", StringComparison.Ordinal) || l.Contains($"@rt.common.{name}.", StringComparison.Ordinal)));
        foreach (var helper in new[] { "Fire", "RootTaken", "Give", "Replied" })
        {
            Assert.True(Calls(optimised, helper) == 0, $"`{helper}` is a call");
        }

        Assert.True(Calls(optimised, "RootSlept") >= 1, "`RootSlept` is put into its caller");
    }

    /// <summary>
    /// U35: a start of the worker threads that the system refuses a descriptor for, here the <c>eventfd</c> of the second worker under a
    /// limit of six descriptors, ends the process with <c>thread-refused</c> naming the count asked and the exit code 1, after what the
    /// program printed before its first <c>spawn</c>: a refused worker ends the start with an error line, an id of its own and the exit
    /// code 1 (section 6, the owner, 2026-11-20, #519, comment 7051492844, T15 1 of comment 6972618225), the id is <c>thread-refused</c>
    /// (the owner, 2026-11-26, #519, comment 7204486070, "Keep thread-refused (Recommended)"), and a worker whose <c>eventfd</c> the
    /// system refuses ends the start so too (assumed in section 6, a part of the worker that its start needs).
    /// </summary>
    [Fact]
    public void A_start_of_the_worker_threads_the_system_refuses_ends_the_process_with_thread_refused()
    {
        if (Ran("print(\"start\")\n" + Spawns, "threads-refused-start", "export KURZ_THREADS=4; ulimit -n 6; ") is { } run)
        {
            Assert.Equal((1, "error: thread-refused (4)\n"), (run.Code, run.Error));
            Assert.Equal(["start"], run.Output);
        }
    }

    /// <summary>
    /// U35: a worker thread maps the page its clock is read into at its start, and a worker whose page the system refuses there, here
    /// the second of four, ends the process with <c>thread-refused</c> naming the count asked and the exit code 1, while the top-level
    /// code sleeps after its first <c>spawn</c> (the owner, 2026-11-28, issue 673, comment 7236862307, Q2). The other three workers
    /// start, so that the refusal is that one worker's alone and no two refusals write their lines at once.
    /// </summary>
    [Fact]
    public void A_worker_whose_page_of_the_clock_the_system_refuses_at_its_start_ends_the_process_with_thread_refused()
    {
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        var refused = ListTests.Edited(
            ("runtime/linux/linux.kz", "        return status != null\n", "        return false\n"),
            ("runtime/common/runtime.kz", "if WakeArmed() < 0 || !sys.StatusMapped() {", "if WakeArmed() < 0 || (*Ptr<long>(record + 96) == 1 && !sys.StatusMapped()) {"));
        const string text = "actor Pinger {\n    pub int Ping() => 1\n}\n\nprint(\"start\")\np = spawn Pinger()\nEnvironment.Sleep(5s)\nprint(p.Ping())\n";
        if (Ran(text, "threads-refused-clock", "export KURZ_THREADS=4; ", refused) is { } run)
        {
            Assert.Equal((1, "error: thread-refused (4)\n"), (run.Code, run.Error));
            Assert.Equal(["start"], run.Output);
        }
    }

    /// <summary>
    /// U35, O11: the main thread maps the page its clock is read into at its first read, and where the system refuses that page there,
    /// here at the deadline of the top-level code's call (U36), the process ends with <c>allocation-failed (4096 bytes)</c> and the exit
    /// code 1, on one thread and on worker threads, whose own pages their start mapped (the owner, 2026-11-28, issue 673, comment
    /// 7236862307, Q2). The clock of 0 such a read gave before printed the answer on one thread and raised <c>call-timeout</c> on
    /// worker threads, where a worker read that deadline as passed.
    /// </summary>
    [Theory]
    [InlineData("1")]
    [InlineData("4")]
    public void A_main_thread_whose_page_of_the_clock_the_system_refuses_ends_the_process_with_allocation_failed_at_its_first_read(string threads)
    {
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        var refused = ListTests.Edited(
            ("runtime/linux/linux.kz", "thread static mut byte* status = null\n", "thread static mut byte* status = null\nthread static mut bool started = false\n"),
            ("runtime/linux/linux.kz", "        return status != null\n", "        started = true\n        return status != null\n"),
            ("runtime/linux/linux.kz", "        clock_gettime(1, Ptr<void>(status))", "        if !started {\n            return false\n        }\n\n        clock_gettime(1, Ptr<void>(status))"));
        if (Ran("print(\"start\")\n" + Spawns, $"threads-clock-refused-{threads}", $"export KURZ_THREADS={threads}; ", refused) is { } run)
        {
            Assert.Equal((1, "error: allocation-failed (4096 bytes)\n"), (run.Code, run.Error));
            Assert.Equal(["start"], run.Output);
        }
    }

    /// <summary>
    /// U35, U60, U61, U62: on worker threads a crash whose block waits behind a call that parked on its actor, 2 ms before the crash,
    /// closes a loop that no park walked; the crash's walk from the supervisor finds it and marks the wait, whose own walk raises
    /// <c>deadlock</c> at its line at once with the loop's text, as on one thread
    /// (<see cref="ActorTests.A_crash_whose_block_waits_behind_a_wait_that_parked_on_it_raises_deadlock_at_that_wait"/>), where it
    /// raised <c>call-timeout</c> after the call's bound of 5 s (the owner, 2026-11-28, issue 673, comment 7236862307, Q3).
    /// </summary>
    [Fact]
    public void A_crash_on_a_worker_thread_whose_block_waits_behind_a_wait_that_parked_on_it_raises_deadlock_at_that_wait()
    {
        if (Ran(ActorTests.CrashAfterPark, "threads-block-wait-after-park", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Empty(run.Output);
            Assert.Equal([ActorTests.CrashAfterParkLogged, "error: callee-crashed at program.kz:26"], Logged(run.Error).Select(line => Regex.IsMatch(line, $"^{ActorTests.CrashAfterParkLogged}$") ? ActorTests.CrashAfterParkLogged : line));
        }
    }

    /// <summary>
    /// U35, U60, U61, U62, the other order of
    /// <see cref="A_crash_on_a_worker_thread_whose_block_waits_behind_a_wait_that_parked_on_it_raises_deadlock_at_that_wait"/>: on worker
    /// threads the child crashes while its supervisor's message spins for 20 ms, so that its block waits behind that message before the
    /// supervisor's call of it, and the call's own walk at its park finds the loop and raises <c>deadlock</c> at its line with the loop's
    /// text (T63 2), whichever of the park and the crash comes first (section 6, the owner, 2026-11-28, issue 673, comment 7236862307,
    /// Q3; the mechanism assumed there).
    /// </summary>
    [Fact]
    public void A_call_on_a_worker_thread_to_a_child_whose_block_already_waits_behind_its_message_raises_deadlock_at_that_call()
    {
        const string text = """
            actor Worker {
                pub void Fail() {
                    throw "worker fails"
                }

                pub int Ping() => 2
            }

            actor Boss {
                pub int Go() {
                    kid = spawn Worker() on crash (c) {
                        print("never")
                        restart
                    }

                    send kid.Fail()
                    start = instant.Now
                    while start.Elapsed < 20ms {
                    }

                    return kid.Ping()
                }
            }

            b = spawn Boss()
            print(b.Go())

            """;
        const string logged = @"Boss#1 crashed: deadlock ""Boss#1 waits at program\.kz:21 on Worker#2 in chain [0-9a-f]{32}\\nWorker#2 waits for the decision of Boss#1 on its crash in chain [0-9a-f]{32}"" at program\.kz:21";
        if (Ran(text, "threads-block-wait-before-park", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(1, run.Code);
            Assert.Empty(run.Output);
            Assert.Equal([logged, "error: callee-crashed at program.kz:26"], Logged(run.Error).Select(line => Regex.IsMatch(line, $"^{logged}$") ? logged : line));
        }
    }

    /// <summary>
    /// A program with a <c>spawn</c>, started after <paramref name="setup"/>, ends with the exit code 1 and <paramref name="error"/> alone,
    /// before its first statement, while a program with no <c>spawn</c> under <paramref name="setup"/>, which reads no
    /// <c>KURZ_THREADS</c>, runs.
    /// </summary>
    private void Refused(string setup, string error)
    {
        const string text = "print(\"start\")\n" + Spawns;
        if (Ran(text, Named("threads-refused", setup), setup) is { } run)
        {
            Assert.Equal((1, error), (run.Code, run.Error));
            Assert.Empty(run.Output);
        }

        if (Ran("print(\"start\")\n", "threads-refused-none", setup) is { } none)
        {
            Assert.Equal((0, ""), (none.Code, none.Error));
            Assert.Equal(["start"], none.Output);
        }
    }
}
