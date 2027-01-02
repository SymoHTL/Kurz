using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The caches, <c>cache</c> and <c>cached</c>, two forms of the language (J16; record section 9): a declaration at a file's top
/// level, a use whose value is the entry of its key, the body run to fill it where the cache holds none, a cache's <c>Remove</c> and
/// <c>Clear</c>, the ends of an entry, the waits of two misses of one key and the deadlocks and deadlines of those waits, the refusals of
/// the build and of the program's start, the build report's lines and the lint <c>cache-copies</c>. Each program is built as a test build,
/// the tests' own under <c>tests</c>, and runs on one worker thread; a build of the tests takes its ready actors first in, first out
/// (Y11), as one thread takes them on Linux and as a build for Windows, which reads no <c>KURZ_THREADS</c> and draws their order from the
/// seed in every other build of the tests, takes them from the build alone.
/// </summary>
public sealed class CacheTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private Compilation Compile(string program, bool tests = false, string[]? grants = null) =>
        Builder.Compile(SourceText.FromString("program.kz", program), grants ?? [], toolchain.Runtime, testBuild: true, tests: tests, ordered: tests);

    private (int Code, IReadOnlyList<string> Output, string Error) Run(string program, string name, bool tests = false, string[]? grants = null)
    {
        var compilation = Compile(program, tests, grants);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name), "0", "1");
    }

    private static void Ran((int Code, IReadOnlyList<string> Output, string Error) run, int code, string[] lines, string error)
    {
        Assert.True(lines.SequenceEqual(run.Output), $"printed [{string.Join(", ", run.Output)}] where [{string.Join(", ", lines)}] was expected; exit code {run.Code}, error: {run.Error}");
        Assert.Equal((code, error), (run.Code, run.Error.TrimEnd('\n')));
    }

    /// <summary>The errors and the <c>not supported</c> lines of a program, each its id and its line, in the order of their lines.</summary>
    private List<(string Id, int Line)> Errors(string program, string[]? grants = null) =>
        Compile(program, grants: grants).Diagnostics.Sorted.Where(d => d.IsError || d.IsNotSupported).Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line)).ToList();

    /// <summary>The warnings of a program, each its id and its line.</summary>
    private List<(string Id, int Line)> Warnings(string program) =>
        Compile(program).Diagnostics.Sorted.Where(d => d.Kind == DiagnosticKind.Warning).Select(d => (d.Id, d.Line)).ToList();

    /// <summary>
    /// The actors of the tests of the waits: a <c>Reader</c> prints the value of a key of <c>users</c>, whose fill prints its own value,
    /// sleeps and throws where it is told to, and a <c>Pinger</c> answers at once, so that a call of it gives every message sent before it
    /// its turn.
    /// </summary>
    private const string Actors = """
        cache users<int, int> for 60days max 4

        int Slow(int v, duration d, bool fail) {
            print("fill {v}")
            Environment.Sleep(d)
            if fail {
                throw "down"
            }

            return v
        }

        actor Reader {
            pub void Read(int k, int v, duration d, bool fail) {
                print(cached users[k] { Slow(v, d, fail) })
            }
        }

        actor Pinger {
            pub int Ping() => 1
        }


        """;

    [Fact]
    public void A_miss_runs_the_body_and_a_hit_gives_a_copy_of_the_value_it_stored()
    {
        // the first read of a key runs the body and the table holds a copy of its value, which each read after it gets with no
        // run of the body; another key misses, and so does the key in another cache; a list a hit gives is the reader's own, so that a
        // change of it changes neither the entry nor the copy a hit after it gives
        const string program = """
            cache squares<int, int> for 60s
            cache others<int, int> for 60s
            cache lists<string, List<string>> for 60s

            int Fill(int value) {
                print("fill {value}")
                return value
            }

            List<string> Names() {
                mut names = List<string>()
                names.Add("x")
                return names
            }

            print(cached squares[7] { Fill(70) })
            print(cached squares[7] { Fill(71) })
            print(cached squares[8] { Fill(80) })
            print(cached others[7] { Fill(72) })
            mut first = cached lists["l"] { Names() }
            first.Add("y")
            mut second = cached lists["l"] { Names() }
            second.Add("z")
            third = cached lists["l"] { Names() }
            print("{first.Count} {second.Count} {third.Count} {third[0]}")
            """;
        Ran(Run(program, "cache-fill"), 0, ["fill 70", "70", "70", "fill 80", "80", "fill 72", "72", "2 2 1 x"], "");
    }

    [Fact]
    public void Remove_says_whether_it_dropped_a_value_and_clear_drops_every_entry()
    {
        // assumed: `Remove` gives true where it dropped an entry that held a value and false for a key with none, and
        // `Clear` drops every entry, so that each key fills again
        const string program = """
            cache squares<int, int> for 60s

            int Fill(int value) {
                print("fill {value}")
                return value
            }

            print(cached squares[1] { Fill(10) })
            print(cached squares[2] { Fill(20) })
            print(squares.Remove(1))
            print(squares.Remove(1))
            print(squares.Remove(3))
            print(cached squares[1] { Fill(11) })
            squares.Clear()
            print(cached squares[1] { Fill(12) })
            print(cached squares[2] { Fill(21) })
            """;
        Ran(Run(program, "cache-remove-clear"), 0, ["fill 10", "10", "fill 20", "20", "true", "false", "false", "fill 11", "11", "fill 12", "12", "fill 21", "21"], "");
    }

    [Fact]
    public void Two_misses_of_one_key_run_the_body_once_and_the_other_waits_for_its_value()
    {
        // a read that misses a key whose fill runs waits for that fill and gets its value, with no run of its own body; the clock is
        // the runtime's (Y10), so the fill's sleep of an hour ends at the `advance`. The read after the fill is a hit
        const string program = Actors + """
            test "two misses run the body once" {
                a = spawn Reader()
                b = spawn Reader()
                p = spawn Pinger()
                send a.Read(5, 1, 1h, false)
                send b.Read(5, 2, 1h, false)
                check p.Ping() == 1
                print("both wait")
                advance 1h
                check p.Ping() == 1
                print(cached users[5] { Slow(3, 0s, false) })
            }
            """;
        Ran(Run(program, "cache-waiters", tests: true), 0, ["fill 1", "both wait", "1", "1", "1", "test \"two misses run the body once\" ... ok", "1 test: 1 passed, 0 failed"], "");
    }

    [Fact]
    public void The_top_level_code_waits_for_the_fill_of_a_cache_that_an_actor_runs()
    {
        // the top-level code, which is no actor, joins the fill an actor runs and runs the actors while it waits
        const string program = Actors + """
            a = spawn Reader()
            p = spawn Pinger()
            send a.Read(5, 1, 20ms, false)
            p.Ping()
            print(cached users[5] { Slow(2, 0s, false) })
            p.Ping()
            """;
        var run = Run(program, "cache-root-waits");
        Assert.Equal((0, ""), (run.Code, run.Error));
        Assert.Equal(["1", "1", "fill 1"], run.Output.Order(StringComparer.Ordinal));
        Assert.Equal("fill 1", run.Output[0]);
    }

    [Fact]
    public void A_body_that_reads_its_own_key_is_deadlock_and_one_that_reads_another_key_fills_it()
    {
        // a fill that reads the key it fills would wait for itself, `deadlock` at the read; a read of another key in the body, the
        // positive control, is a fill of its own
        const string ok = """
            cache users<int, int> for 60s
            print(cached users[5] { (cached users[6] { 7 }) + 1 })
            """;
        Ran(Run(ok, "cache-nested"), 0, ["8"], "");
        const string program = """
            cache users<int, int> for 60s
            print("before")
            print(cached users[5] { (cached users[5] { 7 }) + 1 })
            """;
        Ran(Run(program, "cache-own-key"), 1, ["before"], "error: deadlock at program.kz:3");
    }

    [Fact]
    public void A_fill_that_waits_on_an_actor_which_waits_on_the_same_entry_is_deadlock_found_by_the_walk_of_the_chain()
    {
        // F4: `A` fills the key and waits on `B`, whose read of the key waits on the fill `A` runs; the walk at that wait finds the loop,
        // `B` crashes with `deadlock` and the loop's waits in its log line, and the crash reaches `A` and the top-level code as
        // `callee-crashed`. B's read of another key is the positive control
        const string program = """
            cache users<int, int> for 60s

            actor B {
                pub int Read(int k) => cached users[k] { 5 }
            }

            actor A(B Other) {
                pub int Get(int k) => cached users[k] { Other.Read(KEY) }
            }

            b = spawn B()
            a = spawn A(b)
            print(a.Get(1))
            """;
        Ran(Run(program.Replace("KEY", "k + 1", StringComparison.Ordinal), "cache-chain-other"), 0, ["5"], "");
        var run = Run(program.Replace("KEY", "k", StringComparison.Ordinal), "cache-chain");
        Assert.Equal(1, run.Code);
        Assert.Empty(run.Output);
        Assert.Contains("B#1 crashed: deadlock \"B#1 waits at program.kz:4 on A#2 in chain ", run.Error, StringComparison.Ordinal);
        Assert.Contains("\\nA#2 waits at program.kz:8 on B#1 in chain ", run.Error, StringComparison.Ordinal);
        Assert.EndsWith("error: callee-crashed at program.kz:13", run.Error.TrimEnd('\n'), StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_under_within_that_waits_for_another_reader_s_fill_ends_at_the_deadline_and_the_fill_stores_its_value()
    {
        // assumed: the reader waits for the loader's fill under `within 50ms`, which ends with `call-timeout` at its read, the
        // crash of the reader; the fill runs on, and the top-level code's read after it is a hit. Without `within`, the positive control,
        // the reader waits for the value
        const string program = """
            cache users<int, string> for 5min

            string Slow(int id) {
                Environment.Sleep(300ms)
                return "user {id}"
            }

            actor Loader {
                pub void Load(int id) {
                    print(cached users[id] { Slow(id) })
                }
            }

            actor Reader {
                pub void Read(int id) {
                    within BOUND {
                        print(cached users[id] { "never" })
                    }
                }
            }

            loader = spawn Loader()
            reader = spawn Reader()
            send loader.Load(1)
            send reader.Read(1)
            Environment.Sleep(600ms)
            print(cached users[1] { "refilled" })
            """;
        Ran(Run(program.Replace("BOUND", "5s", StringComparison.Ordinal), "cache-within-waits"), 0, ["user 1", "user 1", "user 1"], "");
        var run = Run(program.Replace("BOUND", "50ms", StringComparison.Ordinal), "cache-within");
        Assert.Equal(0, run.Code);
        Assert.Equal(["user 1", "user 1"], run.Output);
        Assert.Contains("Reader#2 crashed: call-timeout at program.kz:17", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_in_a_message_whose_chain_s_deadline_passes_while_it_waits_for_another_reader_s_fill_ends_there_and_the_fill_stores_its_value()
    {
        // assumed: `Asker` calls `Reader` under `within BOUND`, and `Reader`'s read, with no `within`
        // of its own, waits for `Loader`'s fill under the deadline of its chain (U37); under 50 ms the deadline ends the wait with
        // `call-timeout` at the read, the crash of the reader, and the call raises it in `Asker`, while the fill runs on and stores its
        // value, which the top-level code's read after it hits. Under 5 s, the positive control, the reader waits for the value
        const string program = """
            cache users<int, string> for 5min

            string Slow(int id) {
                Environment.Sleep(300ms)
                return "user {id}"
            }

            actor Loader {
                pub void Load(int id) {
                    print(cached users[id] { Slow(id) })
                }
            }

            actor Reader {
                pub void Read(int id) {
                    print(cached users[id] { "never" })
                }
            }

            actor Asker {
                pub void Ask() {
                    reader = spawn Reader()
                    within BOUND {
                        reader.Read(1)
                    }
                }
            }

            loader = spawn Loader()
            asker = spawn Asker()
            send loader.Load(1)
            send asker.Ask()
            Environment.Sleep(600ms)
            print(cached users[1] { "refilled" })
            """;
        Ran(Run(program.Replace("BOUND", "5s", StringComparison.Ordinal), "cache-chain-deadline-waits"), 0, ["user 1", "user 1", "user 1"], "");
        var run = Run(program.Replace("BOUND", "50ms", StringComparison.Ordinal), "cache-chain-deadline");
        Assert.Equal(0, run.Code);
        Assert.Equal(["user 1", "user 1"], run.Output);
        Assert.Contains("Reader#3 crashed: call-timeout at program.kz:16", run.Error, StringComparison.Ordinal);
        Assert.Contains("Asker#2 crashed: call-timeout at program.kz:24", run.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_remove_while_a_fill_runs_drops_that_fill_and_a_read_after_it_fills_on_its_own()
    {
        // the fill of `a` runs when the key is removed; `b`, which joined it before, gets its value, 1, the fill stores nothing,
        // and `x`, which reads after the remove, runs a fill of its own, whose value, 3, `y` waits for after the first fill landed and the
        // table holds from there on; a remove of a key whose fill runs gives false (assumed)
        const string program = Actors + """
            test "a remove drops the fill that runs" {
                a = spawn Reader()
                b = spawn Reader()
                x = spawn Reader()
                y = spawn Reader()
                p = spawn Pinger()
                print(users.Remove(5))
                send a.Read(5, 1, 1h, false)
                send b.Read(5, 2, 1h, false)
                check p.Ping() == 1
                print(users.Remove(5))
                send x.Read(5, 3, 2h, false)
                check p.Ping() == 1
                advance 1h
                check p.Ping() == 1
                print("first landed")
                send y.Read(5, 9, 0s, false)
                check p.Ping() == 1
                advance 1h
                check p.Ping() == 1
                print(cached users[5] { Slow(4, 0s, false) })
                print(users.Remove(5))
                print(cached users[5] { Slow(6, 0s, false) })
            }
            """;
        Ran(Run(program, "cache-remove", tests: true), 0, ["false", "fill 1", "false", "fill 3", "1", "1", "first landed", "3", "3", "3", "true", "fill 6", "6",
            "test \"a remove drops the fill that runs\" ... ok", "1 test: 1 passed, 0 failed"], "");
    }

    [Fact]
    public void A_clear_drops_the_entries_and_the_fills_that_run()
    {
        // assumed: `Clear` drops every entry, and a fill that runs as `Remove` drops one: its waiter gets its value, it stores
        // nothing, and a read after the clear fills on its own
        const string program = Actors + """
            test "a clear drops entries and fills" {
                a = spawn Reader()
                b = spawn Reader()
                x = spawn Reader()
                p = spawn Pinger()
                print(cached users[6] { Slow(60, 0s, false) })
                send a.Read(5, 1, 1h, false)
                send b.Read(5, 2, 1h, false)
                check p.Ping() == 1
                users.Clear()
                print(cached users[6] { Slow(61, 0s, false) })
                send x.Read(5, 3, 2h, false)
                check p.Ping() == 1
                advance 1h
                check p.Ping() == 1
                print("first landed")
                advance 1h
                check p.Ping() == 1
                print(cached users[5] { Slow(4, 0s, false) })
            }
            """;
        Ran(Run(program, "cache-clear", tests: true), 0, ["fill 60", "60", "fill 1", "fill 61", "61", "fill 3", "1", "1", "first landed", "3", "3",
            "test \"a clear drops entries and fills\" ... ok", "1 test: 1 passed, 0 failed"], "");
    }

    [Fact]
    public void A_body_that_throws_stores_nothing_and_one_waiter_runs_the_body_in_turn()
    {
        // the fill of `a` throws, which is the crash of `a` alone; `b`, the first that waits, runs its own body, whose value `x`, which
        // waits too, and the table get; a fill that throws with no waiter leaves no entry
        const string program = Actors + """
            test "a fill that throws" {
                a = spawn Reader()
                b = spawn Reader()
                x = spawn Reader()
                p = spawn Pinger()
                send a.Read(5, 1, 1h, true)
                send b.Read(5, 2, 1h, false)
                send x.Read(5, 3, 1h, false)
                check p.Ping() == 1
                advance 1h
                check p.Ping() == 1
                print("first threw")
                advance 1h
                check p.Ping() == 1
                print(cached users[5] { Slow(4, 0s, false) })
                send b.Read(6, 7, 1h, true)
                check p.Ping() == 1
                advance 1h
                check p.Ping() == 1
                print(cached users[6] { Slow(8, 0s, false) })
            }
            """;
        var run = Run(program, "cache-fill-throws", tests: true);
        Assert.True(run.Output.SequenceEqual(["fill 1", "fill 2", "first threw", "2", "2", "2", "fill 7", "fill 8", "8", "test \"a fill that throws\" ... ok", "1 test: 1 passed, 0 failed"]),
            $"printed [{string.Join(", ", run.Output)}]; exit code {run.Code}, error: {run.Error}");
        Assert.Equal(0, run.Code);
    }

    [Fact]
    public void A_case_the_body_propagates_leaves_the_use_and_the_cache_stores_nothing()
    {
        // assumed: a case the body's call propagates leaves the use as the body's own would, and the fill is failed, so that the
        // read of the key after it fills it, where a fill left running would make that read wait on itself; then the key is a hit
        const string program = """
            data NotFound

            cache users<int, string> for 5min

            string | NotFound Load(int id, bool found) {
                print("load {id}")
                if !found {
                    return NotFound
                }

                return "user {id}"
            }

            string | NotFound Name(int id, bool found) {
                return cached users[id] { Load(id, found) }
            }

            for found in [false, true, false] {
                match Name(1, found) {
                    string n => print(n)
                    NotFound => print("not found")
                }
            }
            """;
        Ran(Run(program, "cache-propagates"), 0, ["load 1", "not found", "load 1", "user 1", "user 1"], "");
    }

    [Fact]
    public void An_entry_ends_by_its_time_to_live_its_idle_time_and_the_bound_and_every_test_starts_empty()
    {
        // Y10: the time to live counts from the fill and the idle time from the last hit, by the runtime's clock, which `advance`
        // moves; past the bound the entry used least recently goes at the fill that passes it (K4); a remove of an entry
        // that held a value gives true, of none and of one that ended false; the test after the one that left the key 1 filled fills it
        // again, since every test starts with every cache empty, and each cache is open before the first test (assumed)
        const string program = """
            cache lived<int, int> for 60s max 2
            cache idled<int, int> for 60s idle 10s max 4

            int Fill(int v) {
                print("fill {v}")
                return v
            }

            test "time to live" {
                print(cached lived[1] { Fill(1) })
                advance 59s
                print(cached lived[1] { Fill(2) })
                advance 1s
                print(cached lived[1] { Fill(3) })
            }

            test "starts empty" {
                print(cached lived[1] { Fill(4) })
            }

            test "idle time" {
                print(cached idled[2] { Fill(5) })
                advance 9s
                print(cached idled[2] { Fill(6) })
                advance 9s
                print(cached idled[2] { Fill(7) })
                advance 10s
                print(cached idled[2] { Fill(8) })
                for n in 0..<6 {
                    advance 9s
                    print(cached idled[2] { Fill(9) })
                }

                advance 6s
                print(cached idled[2] { Fill(10) })
            }

            test "the bound" {
                print(cached lived[11] { Fill(11) })
                print(cached lived[12] { Fill(12) })
                print(cached lived[11] { Fill(13) })
                print(cached lived[14] { Fill(14) })
                print(cached lived[11] { Fill(15) })
                print(cached lived[14] { Fill(16) })
                print(cached lived[12] { Fill(17) })
                print(lived.Remove(11))
                print(lived.Remove(14))
                print(lived.Remove(14))
                advance 60s
                print(lived.Remove(12))
            }
            """;
        var run = Run(program, "cache-ends", tests: true);
        Assert.True((run.Code, run.Error) == (0, ""), $"exit code {run.Code}, error: {run.Error}, printed [{string.Join(", ", run.Output)}]");
        string[] lived = ["fill 1", "1", "1", "fill 3", "3", "test \"time to live\" ... ok"];
        string[] empty = ["fill 4", "4", "test \"starts empty\" ... ok"];
        string[] idle = ["fill 5", "5", "5", "5", "fill 8", "8", "8", "8", "8", "8", "8", "8", "fill 10", "10", "test \"idle time\" ... ok"];
        string[] bound = ["fill 11", "11", "fill 12", "12", "11", "fill 14", "14", "11", "14", "fill 17", "17", "false", "true", "false", "false", "test \"the bound\" ... ok"];
        Assert.True(run.Output.SequenceEqual([.. lived, .. empty, .. idle, .. bound, "4 tests: 4 passed, 0 failed"]), $"printed [{string.Join(", ", run.Output)}]");
    }

    [Fact]
    public void The_eviction_runs_at_the_fill_that_passes_the_bound_so_the_count_never_stays_past_it()
    {
        // K4: after five fills of a cache of three, a remove of each key finds exactly three entries that hold a value, the three used
        // last; a bound of five, the positive control, keeps all five
        const string program = """
            cache small<int, int> for 60s max BOUND

            for k in 0..<5 {
                print(cached small[k] { k * 10 })
            }

            mut kept = 0
            for k in 0..<5 {
                if small.Remove(k) {
                    kept = kept + 1
                    print("kept {k}")
                }
            }

            print(kept)
            """;
        Ran(Run(program.Replace("BOUND", "3", StringComparison.Ordinal), "cache-evicted"), 0, ["0", "10", "20", "30", "40", "kept 2", "kept 3", "kept 4", "3"], "");
        Ran(Run(program.Replace("BOUND", "5", StringComparison.Ordinal), "cache-kept"), 0, ["0", "10", "20", "30", "40", "kept 0", "kept 1", "kept 2", "kept 3", "kept 4", "5"], "");
    }

    [Fact]
    public void A_literal_bound_or_duration_of_zero_or_less_is_refused_by_the_build()
    {
        // K1 (assumed: ids of their own): a value the build knows, a literal or one folded from literals, of zero or less, at the
        // line where it starts; a positive one builds
        const string program = "cache users<int, int> for LIFE idle IDLE max BOUND\nprint(cached users[1] { 2 })\n";
        string Of(string life, string idle, string bound) =>
            program.Replace("LIFE", life, StringComparison.Ordinal).Replace("IDLE", idle, StringComparison.Ordinal).Replace("BOUND", bound, StringComparison.Ordinal);
        Assert.Empty(Errors(Of("5min", "1min", "10")));
        Assert.Equal([("cache-bound", 1)], Errors(Of("5min", "1min", "0")));
        Assert.Equal([("cache-bound", 1)], Errors(Of("5min", "1min", "3 - 4")));
        Assert.Equal([("cache-duration", 1)], Errors(Of("0s", "1min", "10")));
        Assert.Equal([("cache-duration", 1)], Errors(Of("5min", "1s - 2s", "10")));
        Assert.Equal([("type-mismatch", 1)], Errors(Of("5", "1min", "10"))); // C15 (assumed): a bare number is no duration
        Assert.Equal([("type-mismatch", 1)], Errors(Of("5min", "1min", "2s"))); // the bound is an `int`
    }

    [Fact]
    public void A_name_declared_from_a_constant_of_zero_or_less_is_refused_by_the_build_as_a_literal_is()
    {
        // K1: no declaration of Kurz declares a value with `const`, and the constant the build knows beside a literal and a fold is a name
        // a use at the top level declares from a constant (J17), read as K1's `const` (assumed: the build's reading), for `max`, `for`
        // and `idle` alike; names over zero, the positive control, build, the report naming the bound, and the cache opens
        string[] grants = ["keywords"];
        const string program = "keyword table <name n> from <int start> {\n    int n = start\n}\n\nkeyword span <name n> of <duration d> {\n    duration n = d\n}\n\n"
            + "table bound from BOUND\nspan ttl of LIFE\nspan quiet of IDLE\ncache users<int, int> for ttl idle quiet max bound\nprint(cached users[1] { 2 })\n";
        string Of(string bound, string life, string idle) =>
            program.Replace("BOUND", bound, StringComparison.Ordinal).Replace("LIFE", life, StringComparison.Ordinal).Replace("IDLE", idle, StringComparison.Ordinal);
        Assert.Empty(Errors(Of("3", "1min", "10s"), grants));
        Assert.Equal(["cache users (line 12): key int, value int, bound 3 entries; a hit copies the value"], Compile(Of("3", "1min", "10s"), grants: grants).Report);
        Ran(Run(Of("3", "1min", "10s"), "cache-constant-names", grants: grants), 0, ["2"], "");
        Assert.Equal([("cache-bound", 12)], Errors(Of("0", "1min", "10s"), grants));
        Assert.Equal([("cache-duration", 12)], Errors(Of("3", "0s", "10s"), grants));
        Assert.Equal([("cache-duration", 12)], Errors(Of("3", "1min", "0s"), grants));
    }

    [Fact]
    public void A_keyword_declared_as_cache_or_cached_is_refused_at_its_word()
    {
        // J16: a file's keyword never meets the forms, so a keyword declared with either word is `keyword-redefined` at its word, the id J9
        // gives the word of another form, its text naming the form, which the test holds by its piece; a keyword of another
        // word, the positive control, builds
        string[] grants = ["keywords"];
        const string program = "print(1)\n\nkeyword WORD <block body> {\n    body\n}\n";
        Assert.Empty(Errors(program.Replace("WORD", "caches", StringComparison.Ordinal), grants));
        foreach (var (word, form) in new[] { ("cache", "a cache's declaration"), ("cached", "a cache's use") })
        {
            var refused = Assert.Single(Compile(program.Replace("WORD", word, StringComparison.Ordinal), grants: grants).Diagnostics.Items, d => d.IsError || d.IsNotSupported);
            Assert.Equal(("keyword-redefined", 3), (refused.Id, refused.Line));
            Assert.Contains($"`{word}` is the word of a form of the language, {form}", refused.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_computed_bound_or_duration_of_zero_or_less_is_refused_at_the_program_s_start_before_any_top_level_code()
    {
        // K1: a value the program computes is read at its start, after the names of J17 and before the first statement, and of zero or
        // less is `invalid-input` at the declaration's line (assumed: the id a computed bound of `within` takes, U40, U41); a positive
        // one, the control, opens the cache and the statements run; each declaration's `for`, `idle` and `max` are read in that order,
        // each checked as it is read, so that a refused `idle` ends the program before `max` is read (J16; assumed)
        const string program = """
            int Bound(int n) {
                print("bound read")
                return n
            }

            duration Idle(duration d) => d

            print("first statement")
            cache users<int, int> for 60s idle Idle(IDLE) max Bound(BOUND)
            print(cached users[1] { 2 })
            """;
        string Of(string idle, string bound) => program.Replace("IDLE", idle, StringComparison.Ordinal).Replace("BOUND", bound, StringComparison.Ordinal);
        Ran(Run(Of("1s", "3"), "cache-computed"), 0, ["bound read", "first statement", "2"], "");
        Ran(Run(Of("1s", "0"), "cache-computed-bound"), 1, ["bound read"], "error: invalid-input at program.kz:9:\nthe bound of the cache `users` is 0; a bound is positive");
        Ran(Run(Of("0s - 1s", "3"), "cache-computed-idle"), 1, [], "error: invalid-input at program.kz:9:\nthe idle time of the cache `users` is -1s; a duration of a cache is positive");
    }

    [Fact]
    public void A_bound_that_reads_a_name_a_use_makes_by_code_opens_the_cache_in_a_run_and_in_a_test_build()
    {
        // J16, J17: the run makes the names a use makes by code before the caches' openings (K1), and so does a test build, before the
        // openings and the first test (assumed),
        // so that a `max` that reads such a name opens the cache in both; the control, a literal `max`, first, opens it in both with no
        // name read
        string[] grants = ["keywords"];
        const string program = "int Twice(int k) => k * 2\n\nkeyword table <name n> from <int start> {\n    int n = Twice(start)\n}\n\n"
            + "table bound from 2\ncache users<int, int> for 60s max BOUND\nprint(cached users[1] { bound })\n\ntest \"reads\" {\n    print(cached users[1] { 3 })\n}\n";
        foreach (var (bound, name) in new[] { ("4", "cache-literal-bound"), ("bound", "cache-made-bound") })
        {
            var text = program.Replace("BOUND", bound, StringComparison.Ordinal);
            Ran(Run(text, name, grants: grants), 0, ["4"], "");
            Ran(Run(text, $"{name}-tests", tests: true, grants: grants), 0, ["3", "test \"reads\" ... ok", "1 test: 1 passed, 0 failed"], "");
        }
    }

    [Fact]
    public void The_words_cache_and_cached_are_forms_only_where_the_declaration_and_the_use_stand()
    {
        // K2: a top-level variable, a field and a function named `cache` or `cached` build beside a cache and a use of it
        const string program = """
            cache squares<int, int> for 60s

            int cached(int n) => n * 2

            class Box(int cache)

            cache = cached(2)
            box = Box(cache)
            mut total = cached squares[3] { box.cache + 1 }
            total = total + cached(1)
            print("{cache} {total}")
            """;
        Ran(Run(program, "cache-words"), 0, ["4 7"], "");
    }

    [Fact]
    public void The_build_report_writes_a_line_for_each_cache_and_cache_copies_warns_where_a_hit_copies_a_list_or_a_map()
    {
        // K3 (assumed: the flag, standard output and the line's form): `kurz build --report` writes a line for each declaration after a
        // build that succeeded, and nothing without the flag; the lint warns at a use whose value is or holds a list or a map, a value of
        // `int` being the positive control, and `allow` silences it, an `allow` that silences nothing being `allow-unneeded` (E6)
        const string program = """
            data Page(string Name, Map<string, int> Counts)

            int Bound() => 7

            cache users<int, string> for 5min idle 1min max 5000
            cache pages<string, Page> for 1h
            cache names<int, List<string>> for 1h max Bound()

            print(cached users[1] { "a" })
            print(cached pages["p"] { Page("p", Map<string, int>()) }.Name)
            print(cached names[1] { ["a"] }.Count)
            """;
        Assert.Equal([("cache-copies", 10), ("cache-copies", 11)], Warnings(program));

        // a value of the base can be one of a derived type, which holds a list (D6)
        Assert.Equal([("cache-copies", 6)], Warnings("data Shape(string Name)\ndata Dot(List<int> Xs) : Shape\n\ncache shapes<int, Shape> for 1h\n\nprint(cached shapes[1] { Dot(\"a\", [3]) }.Name)\n"));

        // and so can an instance of the base class be one of a derived class (K6)
        const string Animals = "class Animal(int N)\nclass Dog(int N, {0}) : Animal(N)\n\ncache animals<int, Animal> for 1h\n\nprint(cached animals[1] { Animal(1) }.N)\n";
        Assert.Equal([("cache-copies", 6)], Warnings(Animals.Replace("{0}", "List<int> Xs", StringComparison.Ordinal)));
        Assert.Empty(Warnings(Animals.Replace("{0}", "int Age", StringComparison.Ordinal)));

        // a data type read again with other type arguments: the second field's `Pair<List<int>, int>` holds a list
        Assert.Equal([("cache-copies", 7)], Warnings("data Pair<A, B>(A First, B Second)\n\ndata Two(Pair<int, int> Left, Pair<List<int>, int> Right)\n\ncache twos<int, Two> for 1h\n\nprint(cached twos[1] { Two(Pair<int, int>(1, 2), Pair<List<int>, int>([3], 4)) }.Left.First)\n"));
        Assert.Empty(Warnings(program.Replace("print(cached pages", "allow cache-copies print(cached pages", StringComparison.Ordinal).Replace("print(cached names", "allow cache-copies print(cached names", StringComparison.Ordinal)));
        Assert.Equal([("allow-unneeded", 9), ("cache-copies", 10), ("cache-copies", 11)], Warnings(program.Replace("print(cached users", "allow cache-copies print(cached users", StringComparison.Ordinal)));
        Assert.Equal(
            ["cache users (line 5): key int, value string, bound 5000 entries; a hit copies the value",
             "cache pages (line 6): key string, value Page, bound 10000 entries; a hit copies the value",
             "cache names (line 7): key int, value List<string>, bound computed at start; a hit copies the value"],
            Compile(program).Report);
        var root = Directory.CreateTempSubdirectory("kurz-cache-report-").FullName;
        try
        {
            var source = Path.Combine(root, "report.kz");
            File.WriteAllText(source, program.Replace("print(cached pages", "allow cache-copies print(cached pages", StringComparison.Ordinal).Replace("print(cached names", "allow cache-copies print(cached names", StringComparison.Ordinal));
            var output = Path.Combine(root, "report");
            Assert.Equal((0, "", ""), CommandTests.Kurz("build", source, "-o", output));
            Assert.Equal(
                (0,
                 "cache users (line 5): key int, value string, bound 5000 entries; a hit copies the value\n"
                 + "cache pages (line 6): key string, value Page, bound 10000 entries; a hit copies the value\n"
                 + "cache names (line 7): key int, value List<string>, bound computed at start; a hit copies the value\n",
                 ""),
                CommandTests.Kurz("build", "--report", source, "-o", output));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_use_refuses_a_jump_out_of_its_body_a_name_that_is_no_cache_and_a_key_of_another_type()
    {
        // C7 (assumed): `unknown-name` where the name names nothing and `cached-not-a-cache` where it names something else; under an id of the form's own (assumed): a
        // `return`, a `break` or a `continue` that leaves the body, while one inside a loop of the body, the
        // positive control, stays in it; C15 (assumed): a key of another type; a body that ends in no value is `syntax`
        const string program = """
            cache users<int, int> for 60s
            other = Map<int, int>()

            int Get(int id) {
                for n in 0..<3 {
                    x = cached users[id] {
                        JUMP
                        id
                    }

                    print(x)
                }

                return 0
            }

            print(Get(1))
            print(other.Count)
            """;
        Assert.Empty(Errors(program.Replace("JUMP", "for k in 0..<2 {\n    if k > 0 {\n        break\n    }\n}", StringComparison.Ordinal)));
        Assert.Equal([("cached-jump", 7)], Errors(program.Replace("JUMP", "return 1", StringComparison.Ordinal)));
        Assert.Equal([("cached-jump", 7)], Errors(program.Replace("JUMP", "break", StringComparison.Ordinal)));
        Assert.Equal([("cached-jump", 7)], Errors(program.Replace("JUMP", "continue", StringComparison.Ordinal)));
        Assert.Equal([("cached-not-a-cache", 18)], Errors(program.Replace("JUMP", "", StringComparison.Ordinal).Replace("print(other.Count)", "print(cached other[1] { 2 })", StringComparison.Ordinal)));
        Assert.Equal([("cached-not-a-cache", 18)], Errors(program.Replace("JUMP", "", StringComparison.Ordinal).Replace("print(other.Count)", "print(other.Count + cached Get[1] { 2 })", StringComparison.Ordinal)));
        Assert.Equal([("unknown-name", 18)], Errors(program.Replace("JUMP", "", StringComparison.Ordinal).Replace("print(other.Count)", "print(other.Count + cached nothing[1] { 2 })", StringComparison.Ordinal)));
        Assert.Equal([("type-mismatch", 18)], Errors(program.Replace("JUMP", "", StringComparison.Ordinal).Replace("print(other.Count)", "print(other.Count + cached users[\"1\"] { 2 })", StringComparison.Ordinal)));
        Assert.Equal([("type-mismatch", 8)], Errors(program.Replace("JUMP", "", StringComparison.Ordinal).Replace("            id\n", "            \"id\"\n", StringComparison.Ordinal)));
        Assert.Equal([("syntax", 8)], Errors(program.Replace("JUMP", "", StringComparison.Ordinal).Replace("            id\n", "            print(id)\n", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_check_in_the_body_of_cached_says_nothing_after_the_use_and_one_before_it_holds_in_the_body_and_after_it()
    {
        // N3 with J16 (issue K964): a hit runs no body, so after the use holds what held before the body and still holds after it
        const string found = "cache c<int, int> for 5min\n\nint? Found(int n) => n > 5 ? null : n\n\nint Go(int n) {\n    mut got = Found(n)\n";
        const string end = "    return v + got\n}\n\nprint(Go(1))\n";
        const string check = "if got == null {\n        return 0\n    }\n    ";
        Assert.Equal([(ErrorIds.NullableUnchecked, 14)], Errors(found + "    v = cached c[1] {\n        if got == null {\n            throw \"none\"\n        }\n\n        got\n    }\n" + end));
        Assert.Equal([(ErrorIds.NullableUnchecked, 11)], Errors(found + "    v = cached c[1] {\n        got = 4\n        got\n    }\n" + end));
        Assert.Empty(Errors(found + "    " + check + "v = cached c[1] { got + 1 }\n" + end));
        Assert.Equal([(ErrorIds.NullableUnchecked, 14)], Errors(found + "    " + check + "v = cached c[1] {\n        got = null\n        4\n    }\n" + end));
    }

    [Fact]
    public void The_types_of_a_cache_are_read_before_a_template_and_before_the_value_of_a_static_field()
    {
        // J2 with J16 (issue K1116): a template is read at its declaration, whether a use expands it or not, and a use of a cache in it is
        // held to the cache's types there; the positive control builds
        const string users = "cache users<int, int> for 5min\n\n";
        string[] keywords = ["keywords"];
        static string Template(string use) => users + "keyword show <int id> {\n    print(" + use + ")\n}\n\nprint(1)\n";
        Assert.Empty(Errors(Template("cached users[id] { id }"), keywords));
        Assert.Equal([("type-mismatch", 4)], Errors(Template("cached users[id] { \"a\" }"), keywords));
        Assert.Equal([("type-mismatch", 4)], Errors(Template("cached users[\"a\"] { id }"), keywords));
        Assert.Empty(Errors(Template("users.Remove(id)"), keywords));
        Assert.Equal([("type-mismatch", 4)], Errors(Template("users.Remove(\"a{id}\")"), keywords));
        // E1: a type the declaration does not find is its error alone
        Assert.Equal([("unknown-name", 1)], Errors(Template("cached users[id] { id }").Replace("int, int", "int, Nope", StringComparison.Ordinal), keywords));

        // K20: the initial value of a `static` field waits for nothing, and a use of a cache can: `static-wait` at the field, and a key of
        // another type is one more error there, since the use has the type of the cache's value all the same
        static string Field(string use) => users + "class Box(int N) {\n    pub static int Held = " + use + "\n}\n\nprint(Box.Held)\n";
        Assert.Equal([("static-wait", 4)], Errors(Field("cached users[1] { 7 }")));
        Assert.Equal([("type-mismatch", 4), ("static-wait", 4)], Errors(Field("cached users[\"x\"] { 7 }")));
    }

    [Fact]
    public void A_declaration_refuses_a_value_type_no_copy_takes_a_key_no_map_takes_a_name_taken_and_a_place_off_the_top_level()
    {
        // C6 (assumed): the value by `cache-value-type`, naming the type and the reason, the key as a map's key; C10 (assumed): a name a
        // function, a variable, an actor, the program's `args` or another cache takes, and a variable or a parameter named as a cache,
        // `redeclared`, and `Remove` with a key of another type `type-mismatch`, as a use's (C15); C4 (assumed): no
        // `for`; a declaration inside a block, and a cache's name where a value stands, `syntax`; the positive control builds
        const string program = """
            interface Shape {
                double Area()
            }

            cache users<int, VALUE> for 60s

            int Twice(int n) => n * 2

            print(Twice(2))
            """;
        Assert.Empty(Errors(program.Replace("VALUE", "List<string>", StringComparison.Ordinal)));
        var refused = Compile(program.Replace("VALUE", "() => int", StringComparison.Ordinal)).Diagnostics.Sorted.Single(d => d.IsError);
        Assert.Equal(("cache-value-type", 5), (refused.Id, refused.Line));
        Assert.Contains("`() => int`", refused.Message, StringComparison.Ordinal);
        Assert.Contains("which holds a function value", refused.Message, StringComparison.Ordinal);
        Assert.Equal([("cache-value-type", 5)], Errors(program.Replace("VALUE", "Shape", StringComparison.Ordinal)));
        Assert.Equal([("type-mismatch", 5)], Errors(program.Replace("int, VALUE", "Map<int, int>, int", StringComparison.Ordinal)));
        Assert.Equal([("redeclared", 5)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("users", "Twice", StringComparison.Ordinal)));
        Assert.Equal([("redeclared", 5)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal) + "\nusers = 1\nprint(users)\n"));
        Assert.Equal([("redeclared", 8)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("int Twice(int n) => n * 2", "int Twice(int n) {\n    users = n\n    return users\n}", StringComparison.Ordinal)));
        Assert.Equal([("redeclared", 6)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("for 60s\n", "for 60s\ncache users<int, int> for 1s\n", StringComparison.Ordinal)));
        Assert.Equal([("redeclared", 7)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("int Twice(int n) => n * 2", "int Twice(int users) => users * 2", StringComparison.Ordinal)));
        Assert.Equal([("redeclared", 5)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal) + "\n\nactor users {\n    pub int Get() => 1\n}\n"));
        Assert.Equal([("redeclared", 5)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("users", "args", StringComparison.Ordinal)));
        Assert.Equal([("syntax", 5)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace(" for 60s", " max 10", StringComparison.Ordinal)));
        Assert.Equal([("syntax", 6)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("cache users<int, int> for 60s\n", "if true {\n    cache users<int, int> for 60s\n}\n", StringComparison.Ordinal)));
        Assert.Equal([("syntax", 9)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("print(Twice(2))", "all = users", StringComparison.Ordinal)));
        Assert.Equal([("unknown-name", 9)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("print(Twice(2))", "users.Count()", StringComparison.Ordinal)));
        Assert.Equal([("argument-mismatch", 9)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("print(Twice(2))", "users.Clear(1)", StringComparison.Ordinal)));
        Assert.Equal([("type-mismatch", 9)], Errors(program.Replace("VALUE", "int", StringComparison.Ordinal).Replace("print(Twice(2))", "users.Remove(\"1\")", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_weak_reference_as_a_key_is_an_error_that_names_the_cache()
    {
        // R3, J16: a key of a cache that is a `weak` reference is `weak-key` as a map's is, since it compares by its target, which can go; the
        // text names the cache and cites J16 where a map's cites M9
        var refused = Compile("class Owner(string Name)\n\ncache seen<weak Owner?, int> for 5min\nprint(1)\n").Diagnostics.Sorted.Single();
        Assert.Equal((DiagnosticKind.Error, ErrorIds.WeakKey, 3), (refused.Kind, refused.Id, refused.Line));
        Assert.Contains("a `weak` reference, which reads as `null` once its instance is gone, so the cache `seen` would not find its entry again", refused.Message);
        Assert.EndsWith("(J16, R3)", refused.Message);
    }
}
