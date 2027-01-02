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

    /// <summary>
    /// An actor whose first statement of a <c>parallel</c> block waits while the second ends: the child of the second is freed before the
    /// actor waits on it.
    /// </summary>
    private const string EndedBeside = """
        int Slow() {
            Environment.Sleep(50ms)
            return 1
        }

        int Quick() => 2

        actor Both {
            pub int Sum() {
                parallel {
                    a = Slow()
                    b = Quick()
                }

                return a + b
            }
        }

        both = spawn Both()
        print(both.Sum())
        """;

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void A_wait_on_a_statement_that_ended_reads_nothing_of_its_child(int threads)
    {
        // Z1, U60 (issue K1234): the wait finds the answer and walks no wait line from the child's record, whose page the fenced build
        // overwrites as it is freed, at the child's end on one thread and on four once every thread passed a turn
        if (Ran(EndedBeside, $"threads-ended-beside-{threads}", $"export KURZ_THREADS={threads}; ", ListTests.Fenced) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["3"], run.Output);
        }
    }

    [Fact]
    public void The_fenced_build_overwrites_the_pages_of_a_freed_heap()
    {
        // section 13 of the design record: a wait that walks from an ended child's record ends with the system's signal there, where the
        // pages of a freed heap left as they were gave it the bytes of the ended child, and the program printed 3 (issue K1234)
        var walks = ListTests.FencedWith(("runtime/common/runtime.kz",
            "            if ReplyState(reply) == 0 && !OfAttempt(*Ptr<byte*>(reply + 72)) {\n                hops = Looped(header, reply)\n            }\n",
            "            if !OfAttempt(*Ptr<byte*>(reply + 72)) {\n                hops = Looped(header, reply)\n            }\n"));
        if (Ran(EndedBeside, "threads-ended-beside-walks", "export KURZ_THREADS=1; ", walks) is { } run)
        {
            Assert.Equal(139, run.Code);
            Assert.Empty(run.Output);
        }
    }

    [Fact]
    public void Readers_on_worker_threads_fill_each_key_of_a_cache_once_and_each_gets_the_value()
    {
        // J16: eight actors on four worker threads read the same 400 keys of two caches, whose fill calls an actor, so that fills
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
        // J16: readers on four worker threads over a cache of 16 entries, whose fills pass the bound at every turn, while an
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
    /// run and park on other threads, and sleeps before its call. An <c>Along</c> that read the word a second time
    /// and its word at 432 with no test for null (finding 35 of the round of pull request K758) ended this program with the exit code 139.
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

    /// <summary>
    /// U35, U60 (issue K1257): on worker threads a wait can end while a walk with no lock reads it, and its block is then memory its actor uses
    /// for something else, or gives back: the frames of its next message, a sleep's block in its heap, which the fenced build unmaps, or the
    /// pages of its stack past the 64 KiB that a trim keeps (<c>Give</c>). The walk reads the count of the activation's waits before and
    /// after (<c>WaitRead</c>), and a stack so deep goes back only while no walk is under way (<c>Walked</c>). The runtime is edited so that the walk waits
    /// 100 microseconds before each of its reads. Three actors call <c>Middle</c> at moments spread over the time it takes for a message, while it waits on a
    /// call made deep in its stack, runs, sleeps or waits on a fill. With the count not read again, and with each deep stack given back at once,
    /// each of ten runs of this program, built for release with no fence, ended with the exit code 139, by hand on 2026-12-30.
    /// </summary>
    [Fact]
    public void A_walk_of_a_wait_line_on_worker_threads_reads_nothing_of_a_wait_that_ended_meanwhile()
    {
        const string program = """
            cache numbers<int, int> for 60days max 100000

            int Held(int n) {
                begun = instant.Now
                while begun.Elapsed < 200us {
                }

                return n + 1
            }

            actor Last {
                pub int Get(int n) => Held(n)

                pub void Fill(int key) {
                    filled = cached numbers[key] { Held(key) }
                    Held(filled)
                }
            }

            actor Middle(Last To) {
                long Deep(int depth, long a, long b, long c) {
                    if depth == 0 {
                        return long(To.Get(int(a)))
                    }

                    got = Deep(depth - 1, a, b + 1, c + 3)
                    return got * 3 % 1000003 + b % 7 + c % 5
                }

                pub long Via(int n) => Deep(3000, long(n), 2, 3) % 2 * 0 + n

                pub long Runs(int n) => long(Held(n))

                pub long Sleeps(int n) {
                    Environment.Sleep(200us)
                    return n
                }

                pub long Shares(int n) => long(cached numbers[n] { Held(n) })
            }

            actor Walker(Middle To, Last Other) {
                pub long Walk(int rounds, int salt) {
                    mut sum = 0L
                    for i in 1..rounds {
                        begun = instant.Now
                        pause = double((i * 137 + salt * 211) % 500)
                        while begun.Elapsed.TotalMilliseconds * 1000.0 < pause {
                        }

                        key = i * 3 + salt
                        sum = sum + To.Via(i) + To.Sleeps(i) + To.Runs(i)
                        send Other.Fill(key)
                        sum = sum + To.Shares(key)
                    }

                    return sum
                }
            }

            last = spawn Last()
            middle = spawn Middle(last)
            walkers = [spawn Walker(middle, last), spawn Walker(middle, last), spawn Walker(middle, last)]
            parallel {
                one = walkers[0].Walk(100, 0)
                two = walkers[1].Walk(100, 1)
                three = walkers[2].Walk(100, 2)
            }
            print("{one} {two} {three}")
            """;
        var runtime = ListTests.FencedWith(
            ("runtime/common/runtime.kz", "byte* WaitRead(byte* top, mut byte* reached) {\n",
                "void Lingered() {\n    if Threaded() {\n        long due = PauseClock() + 100000\n        while PauseClock() < due {\n        }\n    }\n}\n\n"
                + "byte* WaitRead(byte* top, mut byte* reached) {\n"),
            ("runtime/common/runtime.kz", "        byte* reply = *Ptr<byte*>(top + 360)\n        Fence(", "        Lingered()\n        byte* reply = *Ptr<byte*>(top + 360)\n        Lingered()\n        Fence("),
            ("runtime/common/runtime.kz", "        byte* answerer = ", "        Lingered()\n        byte* answerer = "),
            ("runtime/common/runtime.kz", "        bool open = ", "        Lingered()\n        bool open = "));
        if (Ran(program, "threads-walk-reused", "export KURZ_THREADS=4; ", runtime) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["30500 30600 30700"], run.Output);
        }
    }

    /// <summary>
    /// U34, U35, U60 (issue K1257; the round of pull request K1465): the top-level code decides on the crash of an actor it spawned and gives the stack that
    /// the crash held back, on the main thread, which has no pool of stacks beside worker threads, so that the stack goes to the system (<c>Give</c>).
    /// A walk of another thread can have read that actor's top activation before the crash and read its header after it. The runtime is edited so that
    /// the walk waits 600 ms before its first read of the header: <c>Front</c> calls <c>Child</c> while it computes, <c>Child</c> crashes in that time, and
    /// the block stops it. With the stack given back at once this program ended with the exit code 139 in each run, by hand on 2027-01-02.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void A_walk_of_a_wait_line_reads_the_stack_of_a_crash_that_the_top_level_code_gives_back_meanwhile(int threads)
    {
        const string program = """
            actor Child {
                pub void Work(int zero) {
                    begun = instant.Now
                    while begun.Elapsed < 200ms {
                    }

                    print(1 / zero)
                }

                pub int Got() => 7
            }

            actor Front {
                pub int Ask(Child c) => attempt { c.Got() } else { Crashed crash => 1 }
            }

            child = spawn Child() on crash (c) {
                print("crashed: {c.Reason.Kind}")
                stop
            }
            front = spawn Front()
            send child.Work(args.Count)
            Environment.Sleep(50ms)
            print(front.Ask(child))
            """;
        var runtime = ListTests.Edited(("runtime/common/runtime.kz", "byte* WaitRead(byte* top, mut byte* reached) {\n    raw {\n",
            "byte* WaitRead(byte* top, mut byte* reached) {\n    raw {\n        if Threaded() {\n            long due = PauseClock() + 600000000\n"
            + "            while PauseClock() < due {\n            }\n        }\n\n"));
        if (Ran(program, "threads-walk-crashed", $"export KURZ_THREADS={threads.ToString(CultureInfo.InvariantCulture)}; ", runtime) is { } run)
        {
            Assert.Equal((0, ""), (run.Code, ActorTests.Logged(run.Error).Others));
            Assert.Equal(["crashed: DivideByZero", "1"], run.Output);
        }
    }

    /// <summary>
    /// J16 (issue K767): in each of 200 rounds <c>Left</c> fills a key of one cache and <c>Right</c> the same key of another, each holds its
    /// thread to the same moment, 2 ms after the round's start, and reads the key the other fills. The walks of both waits run with no lock and may
    /// find the loop at the same moment, or one of them does, since each wait is stored before its walk reads the other's; at most one raises
    /// <c>deadlock</c>, its fill fails, and the other's wait goes on with the fill. A loop that neither found would keep both actors to the end of
    /// the time a call has, and the program would end with <c>call-timeout</c>.
    /// </summary>
    [Fact]
    public void A_loop_two_readers_of_caches_close_at_once_on_worker_threads_raises_one_deadlock()
    {
        const string program = """
            cache lefts<int, int> for 60days max 100000
            cache rights<int, int> for 60days max 100000

            int Late(instant start) {
                while start.Elapsed < 2ms {
                }

                return 0
            }

            actor Left {
                mut int got = 0

                pub void Ask(int key, instant start) {
                    got = cached lefts[key] { Late(start) + (cached rights[key] { 1 }) }
                }

                pub int Value() => 1
            }

            actor Right {
                mut int got = 0

                pub void Ask(int key, instant start) {
                    got = cached rights[key] { Late(start) + (cached lefts[key] { 2 }) }
                }

                pub int Value() => 2
            }

            mut i = 0
            mut sum = 0
            while i < 200 {
                l = spawn Left() on crash restart after 1ms
                r = spawn Right() on crash restart after 1ms
                begun = instant.Now
                send l.Ask(i, begun)
                send r.Ask(i, begun)
                sum = sum + l.Value() + r.Value()
                i = i + 1
            }

            print(sum)
            """;
        if (Ran(program, "threads-cache-loop-once", "export KURZ_THREADS=4; ", ListTests.Fenced) is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["600"], run.Output);
            var rounds = Logged(run.Error).Select(line => Regex.Match(line, "^(?:Left|Right)#([0-9]+) crashed: deadlock ")).ToList();
            Assert.All(Logged(run.Error).Zip(rounds), round => Assert.True(round.Second.Success, round.First));
            Assert.NotEmpty(rounds);
            Assert.All(rounds.GroupBy(match => (long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + 1) / 2), round => Assert.Single(round));
        }
    }

    /// <summary>
    /// J16 (issue K767): an actor that joins the fill of another holds up no third one, though an actor computes for 2 s on a thread of its own
    /// meanwhile. The wait that joined took the lock of the process for its walk, which waits for the running turn of every other thread to end,
    /// and no actor began a turn before that: the longest of the sleeps of 10 ms took as long as the computation. The bound stands far from both.
    /// </summary>
    [Fact]
    public void A_reader_that_joins_a_fill_on_worker_threads_holds_up_no_other_actor()
    {
        const string program = """
            cache slow<int, int> for 1h max 1000

            int Filled(int key) => cached slow[key] {
                Environment.Sleep(100ms)
                key * 2
            }

            actor Reader {
                pub int Get(int key) => Filled(key)
            }

            actor Busy {
                pub bool Compute() {
                    begun = instant.Now
                    while begun.Elapsed < 2s {
                    }

                    return true
                }
            }

            actor Ticker {
                pub double Longest(int times) {
                    mut most = 0.0
                    for i in 1..times {
                        begun = instant.Now
                        Environment.Sleep(10ms)
                        took = begun.Elapsed.TotalMilliseconds
                        if took > most {
                            most = took
                        }
                    }

                    return most
                }
            }

            busy = spawn Busy()
            first = spawn Reader()
            second = spawn Reader()
            ticker = spawn Ticker()
            parallel {
                computed = busy.Compute()
                longest = ticker.Longest(60)
                a = first.Get(1)
                b = second.Get(1)
            }
            print("{a} {b} {computed}")
            print(longest < 700.0 ? "in time" : "a sleep of 10 ms took {longest} ms")
            """;
        if (Ran(program, "threads-cache-joined-beside", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["2 2 true", "in time"], run.Output);
        }
    }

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
        // U35 (on Windows, section 6): the value is set in the environment the program is started with and no shell starts it, so that
        // the job `compiler-windows` runs it with a program built for Windows, which the tests through `/bin/sh` skip; a program with no
        // `spawn` reads no `KURZ_THREADS` and runs
        foreach (var (text, name, expected) in new[]
        {
            ("print(\"start\")\n" + Spawns, "threads-refused-direct", (1, "", "error: threads-variable (x)\n")),
            ("print(\"start\")\n", "threads-refused-direct-none", (0, "start\n", "")),
            ("actor A per node {\n    pub int Go() => 1\n}\n\nprint(A.Go())\n", "threads-refused-direct-node", (1, "", "error: threads-variable (x)\n")),
            ("print(attempt { 1 } else { Crashed => 0 })\n", "threads-refused-direct-attempt", (0, "1\n", "")), // the code around the block waits for it, so no thread runs beside it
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
        // S10, U35, issue K780: the pool of threads for blocking calls is made by the first job of the process, here by two actors on worker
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

    [Fact]
    public void A_program_reads_the_processors_it_may_use_and_not_the_count_of_its_worker_threads()
    {
        // S34: the count of a process that may use one processor is 1, on Linux, where `taskset` gives it one, and on Windows, where `start /affinity 1` does, whatever
        // `KURZ_THREADS` says; of a process with every processor of this one it is the count of .NET, or one fewer where a CPU quota ends between two whole numbers,
        // which .NET rounds up and the runtime of Linux down (U35)
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "print(Environment.ProcessorCount)\n"), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "processors");
        (string Command, string[] Words) one = OperatingSystem.IsWindows()
            ? ("cmd.exe", ["/c", "start", "", "/b", "/wait", "/affinity", "1", executable])
            : ("taskset", ["-c", LowestCore(), executable]);
        foreach (var threads in new[] { null, "5" })
        {
            var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = threads };
            Assert.Equal((0, "1\n", ""), Processes.Capture(one.Command, one.Words, Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment));
            var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment);
            Assert.Equal((0, ""), (code, error));
            Assert.InRange(int.Parse(output, CultureInfo.InvariantCulture), Math.Max(1, Environment.ProcessorCount - 1), Environment.ProcessorCount);
        }
    }

    [Fact]
    public void A_program_whose_affinity_changes_while_it_runs_reads_the_new_count()
    {
        // S34: each read counts anew; `taskset -p` gives the running program one processor between its two reads
        const string program = """
            before = Environment.ProcessorCount
            core = Environment.Variable("CORE") else {
                EnvError => "none"
            }
            match Command.New("sh").Args(["-c", "taskset -cp {core} $PPID"]).Output() {
                ProcessOutput => print("set")
                IoError e => print(e)
                ExitError e => print(e)
            }
            print(before >= 1)
            print(Environment.ProcessorCount)
            """;
        if (Ran(program, "processors-anew", OperatingSystem.IsWindows() ? "" : $"export CORE={LowestCore()}; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["set", "true", "1"], run.Output);
        }
    }

    [Theory]
    [InlineData(Target.Linux)]
    [InlineData(Target.Windows)]
    public void Each_read_of_the_count_of_processors_is_a_call_of_the_count_the_worker_threads_take(Target target)
    {
        // S34, U35: `rt.sys.Cores`, once for each read, in a program that starts no actor
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "print(Environment.ProcessorCount == Environment.ProcessorCount)\n"), [], Builder.CheckRuntime(target), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var main = Regex.Match(compilation.Program.Ir, @"define [^\n]*@""?kz\.main""?\(.*?\r?\n}", RegexOptions.Singleline).Value;
        Assert.Equal(2, Regex.Count(main, @"call i32 @""rt\.sys\.Cores[^""]*""\(\)"));
    }

    /// <summary>The lowest core this process may use on Linux, which a container need not give as 0.</summary>
    private static string LowestCore()
    {
        const string listed = "Cpus_allowed_list:";
        return File.ReadLines("/proc/self/status").Single(l => l.StartsWith(listed, StringComparison.Ordinal))[listed.Length..].Trim().Split('-', ',')[0];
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

    /// <summary> Section 3 of the design record: a page of a heap that one thread carved and another frees goes back to the thread that
    /// carved it, onto its list of frees from other threads, which it takes into its pools where an allocation finds its pool of a size
    /// empty (<c>Freed</c>, <c>Given</c>, <c>Returned</c> in <c>std/std.kz</c>): the top-level code's thread makes the heap of each
    /// call's message and the callee's worker frees it, so that 300000 such calls on four worker threads keep the peak of the process's
    /// resident memory under 64 MiB. With each page freed into the pools of the thread that freed it, the main thread carved a new page
    /// for each call: the program peaked at 229568 kB on four worker threads, against 2572 kB with the pages given back (2026-11-27,
    /// `--release` builds).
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

    /// <summary> U37, U38, S9, S10, S20, S28: the waits of a message end at the deadline of the chain its call started, where they would end
    /// after it: a sleep, a read of a socket whose own bound comes after it, a run of a child, which is killed, and an opening of a FIFO that no
    /// writer opens, a wait on the pool of threads with no bound of its own; each raises <c>call-timeout</c> at its line in the actor, the
    /// actor's crash, and the call raises it at its own line in the code that waits (section 6), on one worker thread and on four. Under a
    /// deadline past the end of every wait, the positive control, each wait ends as it would: the sleep wakes, the read's own bound gives
    /// <c>TimedOut</c>, and the child ends after it wrote its file, which the killed child never writes.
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

    /// <summary> U20, U25, U35: a call of the top-level code that looked an actor up before the crash's <c>stop</c> ended it, and pushes its
    /// message after the end drained its inbox, raises <c>actor-gone</c> on worker threads, as <c>actors/crash-stop.kz</c> shows: the free of the
    /// ended actor's first page, which answers such a message <c>gone</c> (the runtime's <c>Unreached</c>), waits on the list of the worker that
    /// ended it for every thread to pass a turn, and a worker that parks puts that list on the scheduler's, which the main thread makes where its
    /// wait finds nothing left to run (<c>Flushed</c>, <c>RootReclaimed</c>; section 6), so that the wait does not raise <c>deadlock</c>. The
    /// runtime is edited so that an actor's end waits for the call at line 18 to look it up, a word of the scheduler's block that the edit alone
    /// writes (at 120), and that call, after its look-up, waits with its epoch held while the actor has not ended, and 50 ms more, in which the
    /// worker drains the inbox, defers the free while the main thread's epoch holds it back and parks, and waits 50 ms more after its push, so that
    /// a worker the push woke runs its turn while that epoch still holds the free back and parks again: the order that 7 of 2000 runs of the case
    /// on four worker threads took on 2026-11-28, made in every run, where only the main thread's wait is left to make the free. Without the end's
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
    /// U29, U35: a block <c>on crash</c> of the top-level code runs in the main thread, which gives the stack its child raised on back once
    /// the block decided (the runtime's <c>BlockLeft</c>, <c>Give</c>), and past the 64 of its pool that stack waits on the thread's list of
    /// the frees for every thread to pass a turn. The wait of the top-level code makes those frees at its turns after such a block
    /// (<c>RootReclaimed</c> in <c>RootSlept</c>), and the last worker to park wakes it for what a running one held back: before issue
    /// K1164 each such crash kept its stack, two mappings, to the end of the process. The second 1000 crashes come with no wait between
    /// them, and the top-level code reads the mappings 60 times before it waits, so that every worker has parked when their blocks run:
    /// a main thread that only hands its frees over keeps 1000 stacks then, since no worker takes a turn. A stack is counted by its guard
    /// page (<see cref="ActorTests.Guarded"/>); each of the five threads keeps 64 in its pool. A count is read until it is at most 500,
    /// 300 times with 10 ms between them, so that a loaded machine has 3 s for the blocks that still wait.
    /// </summary>
    [Fact]
    public void The_stacks_of_the_crashes_a_block_of_the_top_level_code_handled_go_back_to_the_system_on_worker_threads()
    {
        const string text = ActorTests.Guarded + """


            actor Worker {
                pub void Fail() {
                    throw "worker fails"
                }
            }

            long Settled(long start) {
                mut long left = Guards() - Threads() - start
                mut int reads = 1
                while left > 500 && reads < 300 {
                    Environment.Sleep(10ms)
                    left = Guards() - Threads() - start
                    reads = reads + 1
                }

                return left
            }

            before = Guards() - Threads()
            for i in 1..1000 {
                w = spawn Worker() on crash (c) {
                    stop
                }
                send w.Fail()
                if i % 50 == 0 {
                    Environment.Sleep(1ms)
                }
            }

            print(Settled(before))
            for i in 1..1000 {
                w = spawn Worker() on crash (c) {
                    stop
                }
                send w.Fail()
            }

            mut long most = 0
            for i in 1..60 {
                most = Guards() - Threads() - before
            }

            print(Settled(before))
            print(most)

            """;
        if (Ran(text, "threads-block-stacks", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(3, run.Output.Count);
            var kept = run.Output.Select(line => long.Parse(line, CultureInfo.InvariantCulture)).ToList();
            Assert.True(kept[0] <= 500 && kept[1] <= 500, $"{kept[0]} stacks after 1000 crashes, {kept[1]} after 2000, {kept[2]} before the last wait");
        }
    }

    /// <summary>
    /// U35, U46: the child of an <c>attempt</c> of the top-level code ends in the main thread, which puts its first page, 768 bytes, on
    /// its list of the frees for every thread to pass a turn (the runtime's <c>RecordFreed</c>). The wait of the top-level code makes
    /// those frees too (<c>RootReclaimed</c> in <c>RootSlept</c>): before issue K1023 100000 such crashes left 78 MB on two threads or
    /// more, where one thread kept none. The program reads the pages of its memory after 1000 crashes and after 100000 more. A free waits
    /// while a worker that runs has not passed a turn, so that a loaded machine keeps some for a time: the bound is half of what the
    /// defect left.
    /// </summary>
    [Fact]
    public void The_memory_of_the_crashes_an_attempt_of_the_top_level_code_caught_is_freed_on_worker_threads()
    {
        const string text = ActorTests.Guarded + """


            long Resident() {
                bytes = File.ReadAll("/proc/self/statm") else {
                    IoError => List<byte>()
                }

                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => ""
                }

                return long.Parse(text.Split(' ')[1]) else {
                    ParseError => -1
                }
            }

            actor Other {
                pub int One() => 1
            }

            int Fails(int n) {
                if n >= 0 {
                    throw "even"
                }

                return n
            }

            int Caught(int rounds) {
                mut int n = 0
                for i in 1..rounds {
                    n = n + (attempt { Fails(i) } else {
                        Crashed c => 1
                    })
                }

                return n
            }

            other = spawn Other()
            print(other.One())
            print(Threads())
            print(Caught(1000))
            before = Resident()
            print(Caught(100000))
            print(Resident() - before)

            """;
        if (Ran(text, "threads-attempt-memory", "export KURZ_THREADS=4 KURZ_LOG=Kurz.Actor=None; ") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["1", "5", "1000", "100000"], run.Output.Take(4));
            var pages = long.Parse(run.Output[4], CultureInfo.InvariantCulture);
            Assert.True(pages * Environment.SystemPageSize <= 40_000_000, $"100000 crashes left {pages} pages");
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
    /// U13, U35 (issue K1110): the free of an ended actor that a worker thread defers takes the actor's whole heap (the runtime's <c>FreeMade</c>),
    /// from the same distance before its state as every other place. Under the count of bytes, which reads the count the heap keeps
    /// at its end, since a free 16 bytes into the heap's record, as the wait line's words left it, prints what it should in a plain and in a
    /// fenced program and ends this one with the signal 11 on two threads and on four.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void The_free_of_an_ended_actor_that_a_worker_thread_defers_takes_its_heap_from_the_start(int threads)
    {
        const string text = "actor Cache {\n    mut List<string> held = [\"first\"]\n\n    pub int Broken(int n) => 10 / n\n\n    pub int Held() => held.Count\n}\n\n"
            + "int Round(int n) {\n    c = spawn Cache()\n    x = attempt { spawn Cache().Broken(n % 2) } else {\n        Crashed => 3\n    }\n\n    return x + c.Held()\n}\n\n"
            + "mut total = 0\nfor n in 0..<40 {\n    total = total + Round(n)\n}\n\nprint(total)\n";
        if (Ran(text, $"threads-ended-heap-{threads}", $"export KURZ_THREADS={threads}; ", ListTests.Bytes()) is { } run)
        {
            Assert.True(run.Code == 0, $"exit {run.Code}: {run.Error}");
            Assert.Equal(["300"], run.Output);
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
    /// U12, U35, issue K684: on worker threads the child of an <c>attempt</c> crosses the block's value that holds a block into a heap of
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
    /// U12, U35, issue K684: the program of <see cref="AttemptValues"/> on four worker threads, with the allocator that makes every block it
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
        "                Unanswered(reply, kind)\n",
        "                Unanswered(reply, kind)\n                if Threaded() {\n                    long due = PauseClock() + 50000000\n"
        + "                    while PauseClock() < due {\n                    }\n                }\n"));

    /// <summary> U19, U35: the crash of <c>Flaky</c> and its restart hold <c>Flaky</c> alone, while <c>Busy</c> runs a message of three
    /// seconds on another worker thread with no call and no wait in it (section 6), so that the top-level code's call of <c>Ping</c>,
    /// which waits in the inbox for the restart, returns well within that message, where a world that waits for every other worker's turn
    /// would hold the crash to its end.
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

    /// <summary> U25, U35: a crash that <c>Worker</c>'s policy escalates on a worker thread reaches <c>Boss</c> as a signal, which the
    /// holder of <c>Boss</c> takes before its messages (the runtime's <c>Forwarded</c> and <c>Signaled</c>; section 6), so that
    /// <c>Boss</c> falls with <c>Worker</c>'s crash and writes the one log line in its own name with the child's words, as one thread
    /// writes it, and restarts with its count at 0, which the top-level code's calls of <c>Count</c> find once the restart ran.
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

    /// <summary> U26, U35: the crash of <c>Flaky</c> past its <c>max 1 in 1min</c> on a worker thread sends its supervisor <c>restart-limit</c>
    /// as a signal (section 6), so that <c>Boss</c> crashes with <c>restart-limit</c> at the line of the <c>spawn</c> after the two log lines
    /// of <c>Flaky</c>'s crashes, as one thread writes them, and restarts with its count at 0.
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
    /// wait raises (section 6; the runtime's <c>LoopHeld</c>), so that at most one of the two raises <c>deadlock</c> in a round,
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
            Assert.All(Logged(run.Error).Zip(rounds), round => Assert.True(round.Second.Success, round.First));
            Assert.NotEmpty(rounds);
            Assert.All(rounds.GroupBy(match => (long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) + 1) / 2), round => Assert.Single(round));
        }
    }

    /// <summary>
    /// U17, U35: a call of the chain of an actor that waits is answered on worker threads too where it comes at the moment the wait's reply
    /// is set, between the two moves of the actor's queues in the take that goes on with the wait (the runtime's <c>RunTake</c>): the
    /// second move puts it on the side list of the activation that then ends, and the end of an actor's last activation drops its side
    /// list. In each of six rounds two callers wait through the actor and two call it meanwhile, all in one chain, 10,000 times each; one
    /// such round lost a call in 32 of 40 runs before issue K1142 was fixed, which ended the program with <c>deadlock</c>.
    /// </summary>
    [Fact]
    public void A_call_let_in_as_the_wait_of_its_chain_ends_is_answered_on_worker_threads()
    {
        const string text = """
            actor Other {
                pub void Ping() {
                }
            }

            actor Shared(Other To) {
                pub void Waits() {
                    To.Ping()
                }

                pub void Quick() {
                }
            }

            actor Caller(Shared Of, bool Slow) {
                mut int answered = 0

                pub void Go(int count) {
                    for i in 0..<count {
                        if Slow {
                            Of.Waits()
                        } else {
                            Of.Quick()
                        }

                        answered = answered + 1
                    }
                }

                pub int Answered() => answered
            }

            actor Starter(List<Caller> All) {
                pub void Go(int count) {
                    for c in All {
                        send c.Go(count)
                    }
                }
            }

            for round in 0..<6 {
                shared = spawn Shared(spawn Other())
                mut all = List<Caller>()
                for i in 0..<4 {
                    all.Add(spawn Caller(shared, i % 2 == 0))
                }

                starter = spawn Starter(all)
                send starter.Go(10000)
                mut answered = 0
                while answered < 40000 {
                    Environment.Sleep(1ms)
                    answered = 0
                    for c in all {
                        answered = answered + c.Answered()
                    }
                }

                print(answered)
            }

            """;
        if (Ran(text, "threads-let-in-late", "export KURZ_THREADS=4; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["40000", "40000", "40000", "40000", "40000", "40000"], run.Output);
        }
    }

    /// <summary>
    /// U33: a wait of the top-level code on the call that crashed the child ends with <c>callee-crashed</c> before the child's block runs,
    /// the block dropped, on worker threads too, where the crash's thread sets the reply and posts the block while the main thread waits
    /// (issue K1179). On a runtime whose wait sleeps 20 ms between its look at the reply and its look at the blocks, both stand by the
    /// second look, where a wait that took the block without a second look at the reply ran it.
    /// </summary>
    [Fact]
    public void The_block_of_a_child_is_dropped_where_its_crash_ends_the_call_the_top_level_code_waits_for()
    {
        const string text = """
            actor Worker {
                pub int Fail() {
                    throw "worker fails"
                }
            }

            w = spawn Worker() on crash (c) {
                print("never")
                restart
            }
            print(w.Fail())

            """;
        const string looks = "            RootEnded()\n            if left || deferredFirst != null {\n                left = RootReclaimed()\n";
        var late = ListTests.Edited(("runtime/common/runtime.kz", looks, looks.Replace("RootEnded()\n", "RootEnded()\n            sys.Sleep(20000000)\n", StringComparison.Ordinal)));
        if (Ran(text, "threads-block-dropped", "export KURZ_THREADS=4; ", late) is { } run)
        {
            Assert.Equal((1, "", "error: callee-crashed at program.kz:11\n"), (run.Code, string.Join('\n', run.Output), string.Concat(run.Error.Split('\n').Where(l => l.StartsWith("error:", StringComparison.Ordinal)).Select(l => l + "\n"))));
        }
    }

    /// <summary>
    /// U60, U61 (issue K1214): a call in the block of an <c>attempt</c> that closes a loop through the actor around the block raises
    /// <c>deadlock</c> in the block, whose arm takes it, on worker threads too, where the block's child can make its call before the actor
    /// comes to its wait for the child, and where both follow the line at once. The first runtime lets the actor sleep 20 ms before that
    /// wait; the second lets it sleep 10 ms and the child 30 ms between its call's wait and its walk, so that the actor would find the loop.
    /// </summary>
    [Fact]
    public void A_loop_that_a_call_in_an_attempt_closes_raises_in_the_block_whichever_of_the_block_and_its_actor_waits_first()
    {
        const string text = """
            actor Pool {
                mut int asked = 0

                pub string Ask(Worker other) {
                    Environment.Sleep(20ms)
                    return attempt { other.Say() } else {
                        Crashed c => "{c.Reason.Kind}"
                    }
                }

                pub void Free() {
                    asked = asked + 1
                }
            }

            actor Worker(Pool pool) {
                pub void Work() {
                    Environment.Sleep(5ms)
                    pool.Free()
                }

                pub string Say() => "here"
            }

            pool = spawn Pool()
            worker = spawn Worker(pool)
            send worker.Work()
            print(pool.Ask(worker))

            """;
        const string waits = "    int kind = Answer(reply, message, file, line)\n    if kind == 1 {\n        return null\n";
        const string walks = "            mut long hops = 0\n            if ReplyState(reply) == 0 && !OfAttempt(*Ptr<byte*>(reply + 72)) {\n";
        (string, string, string)[] late = [("runtime/common/runtime.kz", waits, "    sys.Sleep(20000000)\n" + waits)];
        (string, string, string)[] beside =
        [
            ("runtime/common/runtime.kz", waits, "    sys.Sleep(10000000)\n" + waits),
            ("runtime/common/runtime.kz", walks, "            if OfAttempt(*Ptr<byte*>(header + 320)) {\n                sys.Sleep(30000000)\n            }\n\n" + walks),
        ];
        foreach (var (name, edits) in new[] { ("late", late), ("beside", beside) })
        {
            if (Ran(text, "threads-loop-in-attempt-" + name, "export KURZ_THREADS=4; ", ListTests.Edited(edits)) is { } run)
            {
                Assert.Equal((0, "Deadlock"), (run.Code, string.Join('\n', run.Output)));
            }
        }
    }

    /// <summary>
    /// U13 (issue K1177): the end of an actor cuts the wait for a connection that the block of its <c>attempt</c> or a statement of its
    /// <c>parallel</c> block makes, whose child has the mark of an end from its start, as it cuts the actor's own; a sleep goes on, and the
    /// message behind it. On one thread and on four. A connection that comes once the end was asked for lets no wait go on, though its event
    /// reaches the thread before the end's wake does, as in a runtime whose end wakes nobody (<c>EndTold</c>).
    /// </summary>
    [Fact]
    public void The_end_of_an_actor_cuts_a_wait_for_a_connection_in_its_blocks_too_and_no_sleep()
    {
        const string text = """
            // whether the port refuses a connection: a reset, which one that the listener had not taken gets, is asked again
            bool Closed(int port) {
                start = instant.Now
                while start.Elapsed < 10s {
                    match TcpStream.Connect("127.0.0.1:{port}", 5s) {
                        TcpStream s => {
                            s.Close() else {
                                IoError e => return false
                            }
                        }

                        IoError e => {
                            if e.Kind == IoKind.ConnectionRefused {
                                return true
                            }
                        }
                    }

                    Environment.Sleep(5ms)
                }

                return false
            }

            void Sits() {
                listener = TcpListener.Bind("127.0.0.1:0") else {
                    IoError e => return
                }

                match listener.Accept() {
                    TcpStream s => print("accepted")
                    IoError e => print("error {e.Kind}")
                }
            }

            actor Server {
                mut TcpListener? held = null

                pub int Open() {
                    listener = TcpListener.Bind("127.0.0.1:0") else {
                        IoError e => return -1
                    }

                    held = listener
                    return listener.Port
                }

                pub void Block() {
                    attempt { Sits() } else {
                        Crashed c => print("the code around: {c.Reason.Kind}")
                    }

                    print("after the block")
                }

                pub void Statements() {
                    parallel {
                        Environment.Sleep(5ms)
                        Sits()
                    }

                    print("after the statements")
                }

                pub void Sleeps() {
                    Environment.Sleep(150ms)
                    print("slept")
                }
            }

            open = attempt {
                server = spawn Server()
                bound = server.Open()
                send server.WAY()
                Environment.Sleep(50ms)
                return bound
            } else {
                Crashed c => -1
            }

            print("closed {Closed(open)}")

            """;
        foreach (var (way, lines) in new[] { ("Block", "closed true"), ("Statements", "closed true"), ("Sleeps", "slept\nclosed true") })
        {
            foreach (var threads in new[] { 1, 4 })
            {
                if (Ran(text.Replace("WAY", way), $"threads-end-cuts-{way}-{threads}", $"export KURZ_THREADS={threads}; ") is { } run)
                {
                    Assert.Equal((0, lines, ""), (run.Code, string.Join('\n', run.Output), run.Error));
                }
            }
        }

        const string told = "void EndTold(byte* state) {\n    raw {\n        byte* top = *Ptr<byte*>(state - 8)\n        if top == null";
        var unwoken = ListTests.Edited(("runtime/common/runtime.kz", told, told + " || state != null"));
        var own = File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", "actors", "end-cuts-wait.kz"));
        foreach (var threads in new[] { 1, 4 })
        {
            if (Ran(own, $"threads-end-unwoken-{threads}", $"export KURZ_THREADS={threads}; ", unwoken) is { } run)
            {
                Assert.Equal((0, "closed true", ""), (run.Code, string.Join('\n', run.Output), run.Error));
            }
        }
    }

    /// <summary> U13: each call that waits for a connection is cut by the end of its actor, <c>Read</c>, <c>Fill</c>, <c>Write</c> and
    /// <c>Connect</c> beside the <c>Accept</c> of the test before this one, and a <c>Read</c> or a <c>Fill</c> that begins after that end
    /// stops at its start, though the connection has bytes for it. The end of the stream tells the other side, and no line after the call
    /// runs. A call of another actor and a wait for a child process go on to their end, and the read behind them stops.
    /// </summary>
    [Fact]
    public void The_end_of_an_actor_cuts_each_call_that_waits_for_a_connection_and_lets_a_call_and_a_child_end()
    {
        const string text = """
            actor Slow {
                pub int Naps() {
                    Environment.Sleep(150ms)
                    return 1
                }
            }

            actor Server(Slow Other, string Address) {
                pub void Reads(move TcpStream s) {
                    print("read {Taken(s)}")
                }

                pub void Fills(move TcpStream s) {
                    print("filled {Filled(s)}")
                }

                // more than the system holds for a peer that reads none of it
                pub void Writes(move TcpStream s) {
                    mut bytes = Bytes()
                    for i in 0..<20000000 {
                        bytes.Add(65)
                    }

                    s.Write(bytes) else {
                        IoError e => print(e)
                    }

                    print("written")
                }

                // a connection for which the listener's queue has no room
                pub void Connects(move TcpStream s) {
                    match TcpStream.Connect(Address) {
                        TcpStream other => print("connected {Taken(other)}")
                        IoError e => print("error {e.Kind}")
                    }

                    print("read {Taken(s)}")
                }

                pub void SleepsAndReads(move TcpStream s) {
                    Environment.Sleep(150ms)
                    print("slept")
                    print("read {Taken(s)}")
                }

                pub void SleepsAndFills(move TcpStream s) {
                    Environment.Sleep(150ms)
                    print("slept")
                    print("filled {Filled(s)}")
                }

                pub void Calls(move TcpStream s) {
                    print("the call gave {Other.Naps()}")
                    print("read {Taken(s)}")
                }

                pub void Runs(move TcpStream s) {
                    match Command.New("sleep").Args(["0.15"]).Output() {
                        ProcessOutput o => print("the program ended")
                        else => print("no program")
                    }

                    print("read {Taken(s)}")
                }
            }

            int Taken(TcpStream s) {
                mut bytes = Bytes()
                return s.Read(mut bytes, 100) else {
                    IoError e => -1
                }
            }

            int Filled(TcpStream s) {
                mut bytes = Bytes()
                return s.Fill(mut bytes) else {
                    IoError e => -1
                }
            }

            // the bytes that were on their way are read first, and the end is the end of the stream or a reset
            string Ended(TcpStream s) {
                start = instant.Now
                while start.Elapsed < 10s {
                    mut bytes = Bytes()
                    n = s.Read(mut bytes, 100000) else {
                        IoError e => e.Kind == IoKind.TimedOut ? -1 : 0
                    }

                    if n <= 0 {
                        return n == 0 ? "ended" : "open"
                    }
                }

                return "open"
            }

            void | IoError Main() {
                listener = TcpListener.Bind("127.0.0.1:0")
                address = "127.0.0.1:{listener.Port}"
                near = TcpStream.Connect(address)
                far = listener.Accept()
                near.SetReadTimeout(10s)
                mut waiting = List<TcpStream>()
                mut room = FULL
                while room {
                    match TcpStream.Connect(address, 100ms) {
                        TcpStream s => waiting.Add(s)
                        IoError e => {
                            room = false
                        }
                    }
                }

                if READY {
                    near.Write("abc".Bytes)
                }

                slow = spawn Slow()
                attempt {
                    server = spawn Server(slow, address)
                    send server.WAY(move far)
                    Environment.Sleep(50ms)
                } else {
                    Crashed c => print(c.Reason.Kind)
                }

                print(Ended(near))
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        foreach (var (way, full, ready, lines) in new[]
        {
            ("Reads", false, false, "ended"), ("Fills", false, false, "ended"), ("Writes", false, false, "ended"), ("Connects", true, true, "ended"),
            ("SleepsAndReads", false, true, "slept\nended"), ("SleepsAndFills", false, true, "slept\nended"), ("Calls", false, true, "the call gave 1\nended"),
            ("Runs", false, true, "the program ended\nended"),
        })
        {
            foreach (var threads in new[] { 1, 4 })
            {
                var program = text.Replace("WAY", way).Replace("FULL", full ? "true" : "false").Replace("READY", ready ? "true" : "false");
                if (Ran(program, $"threads-end-cuts-each-{way}-{threads}", $"export KURZ_THREADS={threads}; ") is { } run)
                {
                    Assert.Equal((0, lines, ""), (run.Code, string.Join('\n', run.Output), run.Error));
                }
            }
        }
    }

    /// <summary>
    /// U13 (issue K1177): an actor whose reads never wait, since its peer never stops sending, holds its thread for good, so that the end its
    /// supervisor's crash asks for on another thread waits for a hold that never comes; the message reads the mark of that end at its next
    /// read (<c>Asked</c>) and stops there. Before the mark 5 of 12 runs on four threads ended with the peer's <c>call-timeout</c>.
    /// </summary>
    [Fact]
    public void The_end_of_an_actor_stops_a_message_whose_reads_never_wait_on_another_thread()
    {
        const string nineRuns = "export KURZ_THREADS=4; for i in 1 2 3 4 5 6 7 8 9; do \"$0\" > /dev/null 2>&1 || exit 3; done; ";
        if (Ran(File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", "actors", "end-cuts-flood.kz")), "threads-end-cuts-flood", nineRuns) is { } run)
        {
            Assert.Equal((0, "the peer is gone"), (run.Code, string.Join('\n', run.Output)));
        }
    }

    private const string PairInTheSlot = """
        actor Ping {
            mut long sum = 0

            pub void Turn(Ping other) {
                for i in 0..<2000 {
                    sum = (sum + i) % 1000
                }

                send other.Turn(this)
            }
        }

        actor Quiet {
            mut bool said = false

            pub void Hello() {
                said = true
            }

            pub bool Said() => said
        }

        actor Starter {
            pub void Start(Quiet quiet, Ping one, Ping two) {
                send quiet.Hello()
                send one.Turn(two)
            }
        }

        mut all = List<Quiet>()
        for i in 0..<8 {
            quiet = spawn Quiet()
            all.Add(quiet)
            starter = spawn Starter()
            send starter.Start(quiet, spawn Ping(), spawn Ping())
        }

        Environment.Sleep(50ms)
        for quiet in all {
            print(quiet.Said())
        }

        """;

    private const string AlwaysReady = """
        actor Busy {
            mut long sum = 0

            pub void Run() {
                while true {
                    for i in 0..<200000 {
                        sum = (sum + i) % 1000
                    }

                    Environment.Sleep(100us)
                }
            }
        }

        actor Quiet {
            pub bool Said() => true
        }

        for i in 0..<12 {
            busy = spawn Busy()
            send busy.Run()
        }

        Environment.Sleep(100ms)
        quiet = spawn Quiet()
        print(quiet.Said())

        """;

    /// <summary>
    /// U35: an actor with a message gets its turn on worker threads whatever the others do (section 6; issue K1176). In
    /// <see cref="PairInTheSlot"/> two actors send to each other without end, so that each of their turns fills the slot of the actor woken
    /// last, and a third one, woken before them, waits in the queue behind that slot; in <see cref="AlwaysReady"/> twelve actors compute and
    /// sleep a tenth of a millisecond, so that one whose sleep is over is always among those that go on, which are read first, and the call
    /// of the top-level code stands in the queue of all threads. A scheduler that reads the slot and those that go on first at every turn
    /// ends both with <c>call-timeout</c> at the top-level code's call, on two threads and on four.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void An_actor_with_a_message_gets_its_turn_beside_actors_that_are_always_ready(int threads)
    {
        foreach (var (text, name, lines) in new[] { (PairInTheSlot, "pair", 8), (AlwaysReady, "ready", 1) })
        {
            if (Ran(text, $"threads-turn-{name}-{threads}", $"export KURZ_THREADS={threads}; ") is { } run)
            {
                Assert.Equal((0, string.Join('\n', Enumerable.Repeat("true", lines)), ""), (run.Code, string.Join('\n', run.Output), run.Error));
            }
        }
    }

    private const string WriterAndQuick = """
        actor Writer(string Path) {
            mut File? file = null

            pub void Open() {
                file = File.Create(Path) else {
                    IoError e => {
                        print(e)
                        return
                    }
                }
            }

            pub void Write() {
                if file == null {
                    return
                }

                file.Write("x".Bytes) else {
                    IoError e => print(e)
                }
            }

            pub int Done() => 1
        }

        actor Quick {
            mut int calls = 0

            pub int Next() {
                calls = calls + 1
                return calls
            }
        }


        """;

    private const string Lasting = WriterAndQuick + """
        count = 2
        mut writers = List<Writer>()
        for i in 0..<count {
            writers.Add(spawn Writer("lasting-{i}.tmp"))
        }

        quick = spawn Quick()
        quick.Next()
        for w in writers {
            w.Open()
        }

        for w in writers {
            send w.Write()
        }

        Environment.Sleep(100ms)
        began = instant.Now
        mut worst = 0ms
        mut answers = 0
        while began.Elapsed < 500ms {
            asked = instant.Now
            answers = quick.Next()
            if asked.Elapsed > worst {
                worst = asked.Elapsed
            }

            Environment.Sleep(1ms)
        }

        print("answered {answers > 10} {worst < 400ms}")
        mut done = 0
        for w in writers {
            done = done + w.Done()
        }

        print("written {done == count}")

        """;

    /// <summary> Section 12: a write of a file runs on the worker thread of its actor, and where it lasts another thread takes over the other
    /// actors. On a runtime whose first write of each file takes a second, as many actors as there are worker threads write a file they opened
    /// before, so that every worker waits in a write, and the calls of the top-level code to an actor that writes nothing are answered
    /// meanwhile. With no worker that stands in (<c>StandIn</c>) the first of those calls waits for the end of a write, as the second runtime
    /// shows, which starts none.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Other_actors_run_while_every_worker_thread_waits_in_the_write_of_a_file(int threads)
    {
        var text = Lasting.Replace("count = 2\n", $"count = {threads}\n", StringComparison.Ordinal);
        (string, string, string) sleeps = ("runtime/linux/linux.kz", "long Written(int fd, byte* bytes, long count) {\n",
            "long Written(int fd, byte* bytes, long count) {\n    if Slot(fd) == 2 {\n        Sleep(1000000000)\n    }\n\n");
        (string, string, string) none = ("runtime/common/runtime.kz", "                    StandIn()\n", "                    WritersHold()\n");
        foreach (var (name, answered, edits) in new[] { ("stands-in", "true true", new[] { sleeps }), ("none-stands-in", "false false", [sleeps, none]) })
        {
            if (Ran(text, $"threads-{name}-{threads}", $"export KURZ_THREADS={threads}; ", ListTests.Edited(edits)) is { } run)
            {
                Assert.Equal((0, $"answered {answered}\nwritten true", ""), (run.Code, string.Join('\n', run.Output), run.Error));
            }
        }
    }

    private const string InRounds = WriterAndQuick + """
        void Round(int each, int round, Quick asked) {
            mut writers = List<Writer>()
            for i in 0..<each {
                writers.Add(spawn Writer("rounds-{round}-{i}.tmp"))
            }

            for w in writers {
                w.Open()
            }

            for w in writers {
                send w.Write()
            }

            Environment.Sleep(20ms)
            began = instant.Now
            asked.Next()
            print("answered {began.Elapsed < 500ms}")

            // every write has ended then, and no thread was woken since
            Environment.Sleep(1200ms)
            mut done = 0
            for w in writers {
                done = done + w.Done()
            }

            print("written {done == each}")
        }

        count = 2
        quick = spawn Quick()
        quick.Next()
        Round(count, 1, quick)
        Round(count, 2, quick)

        """;

    /// <summary> Section 12, issue K1047: the thread that took over the other actors while writes lasted is parked once they end, and it takes
    /// them over again when writes last once more. A call that comes 20 ms into the writes, before the monitor calls them long, which a
    /// runtime with a bound of 50 ms shows, wakes nobody, since the one that rests takes nothing then, and stands in the queue of all
    /// threads; <c>StandIn</c> looks there too, so that the call is answered. A runtime whose <c>StandIn</c> looks at the queues of the
    /// writers alone answers it in the first round, which starts that thread, and in the second one only at the end of a write.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Other_actors_run_again_while_every_worker_thread_waits_in_the_write_of_a_file_a_second_time(int threads)
    {
        var text = InRounds.Replace("count = 2\n", $"count = {threads}\n", StringComparison.Ordinal);
        (string, string, string)[] sleeps =
        [
            ("runtime/linux/linux.kz", "long Written(int fd, byte* bytes, long count) {\n", "long Written(int fd, byte* bytes, long count) {\n    if Slot(fd) == 2 {\n        Sleep(1000000000)\n    }\n\n"),
            ("runtime/linux/linux.kz", "pub long LongWrite() => 1000000\n", "pub long LongWrite() => 50000000\n"),
        ];
        (string, string, string) writersAlone = ("runtime/common/runtime.kz", "if WritersHold() || AtomicLong.FromPtr(Ptr<long>(scheduler + 40)).Load(MemoryOrder.SeqCst) != 0 {\n", "if WritersHold() {\n");
        foreach (var (name, second, edits) in new[] { ("again", "true", sleeps), ("writers-alone", "false", [.. sleeps, writersAlone]) })
        {
            if (Ran(text, $"threads-rounds-{name}-{threads}", $"export KURZ_THREADS={threads}; ", ListTests.Edited(edits)) is { } run)
            {
                Assert.Equal((0, $"answered true\nwritten true\nanswered {second}\nwritten true", ""), (run.Code, string.Join('\n', run.Output), run.Error));
            }
        }
    }

    private const string Outlasts = """
        actor Writer {
            pub int Write() {
                return attempt {
                    f = File.Create("outlasts.tmp") else {
                        IoError e => return 1
                    }

                    within 100ms {
                        f.Write("x".Bytes) else {
                            IoError e => return 2
                        }

                        print("written")
                        Environment.Sleep(5s)
                    }

                    return 3
                } else {
                    Crashed c => {
                        print("{c.Reason.Kind} at {c.Place.Line}")
                        4
                    }
                }
            }
        }

        print(spawn Writer().Write())

        """;

    /// <summary>
    /// S10, U38: no deadline cuts a write that the actor's own thread makes, on a runtime whose write takes 300 ms under a <c>within</c> of 100: the
    /// code goes on after it, and its next wait raises <c>call-timeout</c> at that wait's line. On one thread the pool makes the write, whose
    /// wait the deadline ends at the write's own line.
    /// </summary>
    [Theory]
    [InlineData(1, "CallTimeout at 9\n4")]
    [InlineData(2, "written\nCallTimeout at 14\n4")]
    public void A_write_that_outlasts_its_deadline_ends_and_the_wait_after_it_raises_call_timeout_at_its_line(int threads, string output)
    {
        // on one thread nobody asked what the descriptor is, so that its slot is 0
        var slow = ListTests.Edited(("runtime/linux/linux.kz", "long Written(int fd, byte* bytes, long count) {\n",
            "long Written(int fd, byte* bytes, long count) {\n    if fd > 2 && !Socketed(fd) {\n        Sleep(300000000)\n    }\n\n"));
        if (Ran(Outlasts, $"threads-outlasts-{threads}", $"export KURZ_THREADS={threads}; ", slow) is { } run)
        {
            Assert.Equal((0, output), (run.Code, string.Join('\n', run.Output)));
            Assert.Contains("crashed: call-timeout at ", run.Error, StringComparison.Ordinal);
        }
    }

    private const string Handed = """
        void | IoError Written() {
            f = File.Create("handed.tmp")
            for i in 0..<4 {
                f.Write("ab{i}".Bytes)
            }

            f.Close()
        }

        string | IoError Read() {
            f = File.Open("handed.tmp")
            mut into = Bytes()
            for i in 0..<5 {
                f.Read(mut into, 3)
            }

            f.Close()
            text = string.FromUtf8(into) else {
                InvalidUtf8 => "?"
            }

            return text
        }

        actor Files {
            pub void Run() {
                Written() else {
                    IoError e => print(e)
                }

                text = Read() else {
                    IoError e => "{e}"
                }

                print(text)
            }
        }

        files = spawn Files()
        files.Run()

        """;

    /// <summary> Section 12, issue K1047: which calls of an actor on a regular file go to the pool of threads for blocking calls, by a runtime
    /// that writes a line for each read, 1, and write, 2, that does. Of four writes and a read of what they wrote, whose handle reads ahead, so
    /// that its first call takes the twelve bytes and its second finds the end: no write on two worker threads and each on one, where no thread
    /// could take over the other actors; the write after one that lasted alone, whose own time puts the file back to its actor's thread; no
    /// read where the system has the bytes in memory, both where it refuses to say, and the first alone where it has a part of them, whose
    /// second call finds the end. The flags of <c>preadv2</c> are edited, since which file systems answer <c>RWF_NOWAIT</c> is the machine's;
    /// with 0 every read answers, with a flag no kernel knows none does. The text read is the same in each, where a part read and not moved
    /// back over loses its bytes. So it is where the asking call gives 0 in the middle of the file, at its start or after a part, as Linux 5.9
    /// and 5.10 can (readv(2), "BUGS"; issue K1237): the pool makes that read, and the one after it, whose position has reached the file's size,
    /// is the end and goes nowhere.
    /// </summary>
    [Fact]
    public void An_actor_s_calls_on_a_file_go_to_the_pool_only_where_they_can_wait_for_the_disk()
    {
        const string read = "*Ptr<long>(held + 1448), long(fd), held + 1456, long(1), long(-1), long(0), "; // a `print` asks with the same words for another call
        const string flags = read + "long(8))";
        (string, string, string) shown = ("runtime/common/runtime.kz", "        long submitted = sys.Submit(job)\n",
            "        if *Ptr<long>(job + 8) == 1 {\n            WriteError(\"read \")\n        } else if *Ptr<long>(job + 8) == 2 {\n            WriteError(\"write \")\n        }\n\n        long submitted = sys.Submit(job)\n");
        (string, string, string) always = ("runtime/linux/linux.kz", flags, read + "long(0))");
        (string, string, string) never = ("runtime/linux/linux.kz", flags, read + "long(1073741824))");
        (string, string, string)[] part =
        [
            ("runtime/linux/linux.kz", "            *Ptr<long>(held + 1464) = count - done\n", "            *Ptr<long>(held + 1464) = done == 0 ? 2L : count - done\n"),
            ("runtime/linux/linux.kz", flags, read + "done == 0 ? 0L : 1073741824L)"),
        ];
        const string asked = "            long got = syscall(*Ptr<long>(held + 1448), long(fd), held + 1456, long(1), long(-1), long(0), long(8))\n";
        (string, string, string) zero = ("runtime/linux/linux.kz", asked, "            long got = 0\n");
        (string, string, string)[] zeroAfter =
        [
            part[0],
            ("runtime/linux/linux.kz", asked, "            mut long got = 0\n            if done == 0 {\n                got = syscall(*Ptr<long>(held + 1448), long(fd), held + 1456, long(1), long(-1), long(0), long(0))\n            }\n\n"),
        ];
        (string, string, string)[] lasts =
        [
            ("runtime/linux/linux.kz", "long Written(int fd, byte* bytes, long count) {\n",
                "static mut bool slept = false\n\nlong Written(int fd, byte* bytes, long count) {\n    raw {\n        if Slot(fd) == 2 && !slept {\n            slept = true\n            Sleep(500000000)\n        }\n    }\n\n"),
            ("runtime/linux/linux.kz", "pub long LongWrite() => 1000000\n", "pub long LongWrite() => 100000000\n"),
        ];
        foreach (var (name, threads, handed, edits) in new[]
        {
            ("always", 1, "write write write write ", new[] { shown, always }), ("always", 2, "", [shown, always]), ("never", 2, "read read ", [shown, never]),
            ("part", 2, "read ", [shown, .. part]), ("lasts", 2, "write ", [shown, always, .. lasts]),
            ("zero", 2, "read ", [shown, zero]), ("zero-after", 2, "read ", [shown, .. zeroAfter]),
        })
        {
            if (Ran(Handed, $"threads-handed-{name}-{threads}", $"export KURZ_THREADS={threads}; ", ListTests.Edited(edits)) is { } run)
            {
                Assert.Equal((name, 0, "ab0ab1ab2ab3", handed), (name, run.Code, string.Join('\n', run.Output), run.Error));
            }
        }
    }

    /// <summary> Section 12: which calls of an actor on a file go to the pool of threads for blocking calls on Windows, by the program and the lines of <see
    /// cref="An_actor_s_calls_on_a_file_go_to_the_pool_only_where_they_can_wait_for_the_disk"/>: on two worker threads no write, no read that ended (`ended`,
    /// where the asking call waits for its end, since how fast a disk is is the machine's), the read that is still under way (`pending`, where no read counts
    /// as ended), whose second call finds the end of the file at once, and the read after one that lasted (`lasts`), whose own time puts the file back to its
    /// actor's thread; on one thread each. A write that takes 1 ms on a busy machine counts as none that lasted, by the edit of <c>LongWrite</c>. The text
    /// read is the same in each, so that a position the runtime does not move loses or doubles bytes. Built on every system against the runtime of Windows,
    /// and run on Windows alone.
    /// </summary>
    [Theory]
    [InlineData("ended", 1, "write write write write read read ")]
    [InlineData("ended", 2, "")]
    [InlineData("pending", 2, "read ")]
    [InlineData("lasts", 2, "read ")]
    public void An_actor_s_read_of_a_file_on_windows_goes_to_the_pool_only_where_it_is_still_under_way(string kind, int threads, string handed)
    {
        const string windows = "runtime/windows/windows.kz";
        List<(string, string, string)> edits =
        [
            ("runtime/common/runtime.kz", "        long submitted = sys.Submit(job)\n",
                "        if *Ptr<long>(job + 8) == 1 {\n            WriteError(\"read \")\n        } else if *Ptr<long>(job + 8) == 2 {\n            WriteError(\"write \")\n        }\n\n        long submitted = sys.Submit(job)\n"),
            (windows, "pub long LongWrite() => 1000000\n", "pub long LongWrite() => 100000000\n"),
            (windows, "            done = GetOverlappedResult(HandleOf(fd), Ptr<void>(call), &moved, 0)", "            done = GetOverlappedResult(HandleOf(fd), Ptr<void>(call), &moved, 1)"),
        ];
        if (kind == "pending")
        {
            edits.Add((windows, "        if done != 0 {\n            PlaceMoved(fd, long(moved))\n            *Ptr<long>(job + 16) = long(moved)\n        } else {\n", "        if done == 0 {\n"));
        }
        else if (kind == "lasts")
        {
            edits.Add((windows, "byte* ReadAsked(int fd, long count) {\n", "static mut bool slept = false\n\nbyte* ReadAsked(int fd, long count) {\n"));
            edits.Add((windows, "        long* call = Ptr<long>(job + CallAt(count))\n", "        if !slept {\n            slept = true\n            Sleep(500000000)\n        }\n\n        long* call = Ptr<long>(job + CallAt(count))\n"));
        }

        var compilation = Builder.Compile(SourceText.FromString("program.kz", Handed), [], ListTests.EditedFor(Target.Windows, [.. edits]), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget != Target.Windows)
        {
            return;
        }

        var executable = toolchain.Build(compilation.Program, $"threads-handed-windows-{kind}-{threads}");
        var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = threads.ToString(CultureInfo.InvariantCulture) };
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment);
        Assert.Equal((0, "ab0ab1ab2ab3", handed), (code, string.Join('\n', Toolchain.Lines(output)), error));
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
        [.. error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => Regex.Replace(line, "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\\.[0-9]{3}Z Error [^{:\\s]+(?:\\{chain=[0-9a-f]{32}(?: branch=[0-9a-f]{16})?\\})?: Kurz\\.Actor: ", ""))];

    /// <summary>
    /// U35: with <c>KURZ_THREADS</c> set to 1 every actor runs on the main thread in the top-level code's waits, first in, first out, as a
    /// case marked <c>// threads: 1</c> runs (assumed in section 6), so that the two actors <c>Go</c> wakes say their lines in the order it
    /// woke them, where one worker thread would run the actor woken last first, from its waker's slot, as Go's <c>runnext</c> runs it
    /// (section 6).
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

    /// <summary> U35: the path of a message on one thread pays, at each form on it that only the worker threads go on in, the test of
    /// the worker threads, a load and a branch, and no call: the emitter marks the forms only the worker threads reach <c>noinline</c>
    /// and <c>cold</c> (<c>Emitter.WorkerForms</c>), and the helpers of that path that the worker threads call too <c>alwaysinline</c>
    /// (<c>Emitter.InLine</c>). A program of sends and a call to an actor, built for Linux on x86-64 on every machine, its IR
    /// optimised as a release build optimises it, calls none of the helpers, which stayed calls without the mark, and still calls
    /// <c>RootSlept</c>, which its one caller took in without its mark (LLVM writes a name without its quotes where it needs none).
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

    /// <summary> U35: a start of the worker threads that the system refuses a descriptor for, here the <c>eventfd</c> of the second
    /// worker under a limit of six descriptors, ends the process with <c>thread-refused</c> naming the count asked and the exit code 1,
    /// after what the program printed before its first <c>spawn</c>: a refused worker ends the start with an error line, an id of its
    /// own and the exit code 1 (section 6), the id is <c>thread-refused</c>, and a worker whose <c>eventfd</c> the system refuses ends
    /// the start so too (assumed in section 6, a part of the worker that its start needs).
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

    /// <summary> U35: a worker thread maps the page its clock is read into at its start, and a worker whose page the system refuses
    /// there, here the second of four, ends the process with <c>thread-refused</c> naming the count asked and the exit code 1, while
    /// the top-level code sleeps after its first <c>spawn</c>. The other three workers start, so that the refusal is that one worker's
    /// alone and no two refusals write their lines at once.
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
            ("runtime/common/runtime.kz", "return WakeArmed() >= 0 && sys.StatusMapped()\n", "return WakeArmed() >= 0 && (*Ptr<long>(record + 96) != 1 || sys.StatusMapped())\n"));
        const string text = "actor Pinger {\n    pub int Ping() => 1\n}\n\nprint(\"start\")\np = spawn Pinger()\nEnvironment.Sleep(5s)\nprint(p.Ping())\n";
        if (Ran(text, "threads-refused-clock", "export KURZ_THREADS=4; ", refused) is { } run)
        {
            Assert.Equal((1, "error: thread-refused (4)\n"), (run.Code, run.Error));
            Assert.Equal(["start"], run.Output);
        }
    }

    /// <summary> U35, O11: the main thread maps the page its clock is read into at its first read, and where the system refuses that
    /// page there, here at the deadline of the top-level code's call (U36), the process ends with <c>allocation-failed (4096 bytes)</c>
    /// and the exit code 1, on one thread and on worker threads, whose own pages their start mapped. The clock of 0 such a read gave
    /// before printed the answer on one thread and raised <c>call-timeout</c> on worker threads, where a worker read that deadline as
    /// passed.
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

    /// <summary> U35, U60, U61, U62: on worker threads a crash whose block waits behind a call that parked on its actor, 2 ms before
    /// the crash, closes a loop that no park walked; the crash's walk from the supervisor finds it and marks the wait, whose own walk
    /// raises <c>deadlock</c> at its line at once with the loop's text, as on one thread (<see
    /// cref="ActorTests.A_crash_whose_block_waits_behind_a_wait_that_parked_on_it_raises_deadlock_at_that_wait"/>), where it raised
    /// <c>call-timeout</c> after the call's bound of 5 s.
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

    /// <summary> U35, U60, U61, U62, the other order of <see
    /// cref="A_crash_on_a_worker_thread_whose_block_waits_behind_a_wait_that_parked_on_it_raises_deadlock_at_that_wait"/>: on worker
    /// threads the child crashes while its supervisor's message spins for 20 ms, so that its block waits behind that message before the
    /// supervisor's call of it, and the call's own walk at its park finds the loop and raises <c>deadlock</c> at its line with the loop's
    /// text, whichever of the park and the crash comes first (section 6; the mechanism assumed there).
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
        const string logged = @"Boss#1 crashed: deadlock ""Boss#1 waits at program\.kz:21 on Worker#2 in chain [0-9a-f]{32}\\nWorker#2 waits for the decision of Boss#1 on its crash in chain [0-9a-f]{32} branch [0-9a-f]{16}"" at program\.kz:21";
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
