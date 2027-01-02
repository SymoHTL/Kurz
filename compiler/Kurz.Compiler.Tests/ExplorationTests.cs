using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>Y22: <c>kurz test --explore</c> and <c>--schedule</c> on built programs, by the command.</summary>
public sealed class ExplorationTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-explore-").FullName;
    private readonly string cache = Directory.CreateTempSubdirectory("kurz-explore-cache-").FullName;

    // the plain run gives "sender echo ": the sender goes on to its second message, and only an order that lets the echo go first at the first send gives the other
    private const string Actors = """
        actor Journal {
            mut string said = ""

            pub void Say(string word) {
                said = "{said}{word}"
            }

            pub string All() => said
        }

        actor Echo(Journal journal) {
            pub void Say(string word) {
                journal.Say(word)
            }
        }

        actor Sender(Echo echo, Journal journal) {
            pub void Go() {
                send echo.Say("echo ")
                send journal.Say("sender ")
            }
        }


        """;

    // each advance lets the actors queued before it run once, so that every message arrived after four, whatever the order
    private const string Overtaken = """
        test "overtaken" {
            journal = spawn Journal()
            echo = spawn Echo(journal)
            sender = spawn Sender(echo, journal)
            send sender.Go()
            advance 1s
            advance 1s
            advance 1s
            advance 1s
            check journal.All() == "sender echo "
        }

        """;

    public void Dispose()
    {
        Directory.Delete(root, recursive: true);
        Directory.Delete(cache, recursive: true);
    }

    private Dictionary<string, string?> Variables => new() { ["XDG_CACHE_HOME"] = cache, ["LOCALAPPDATA"] = cache, ["CI"] = null, ["KURZ_TRACE"] = "0", ["KURZ_THREADS"] = "1" };

    private (int Code, string Output, string Error) Kurz(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", .. arguments], root, TimeSpan.FromMinutes(5), Variables);
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories));
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    private void Written(string text) => File.WriteAllText(Path.Combine(root, "a.kz"), text.ReplaceLineEndings("\n"));

    [Fact]
    public void A_message_that_overtakes_its_sender_is_found_with_one_preemption_and_its_text_repeats_the_run()
    {
        Written(Actors + Overtaken);
        Assert.Equal(0, Kurz("--seed", "7", "a.kz").Code); // the order that the seed 7 draws
        var (none, passed, _) = Kurz("--seed", "7", "--explore", "0", "a.kz");
        Assert.Matches("^test \"overtaken\" \\.\\.\\. ok \\([0-9]+ schedules?\\)\n1 test: 1 passed, 0 failed, 0 not run\n$", passed);
        Assert.Equal(0, none);

        var (code, output, error) = Kurz("--seed", "7", "--explore", "--jobs", "1", "a.kz");
        Assert.Equal((1, ""), (code, error));
        var found = Regex.Match(output, "^test \"overtaken\" \\.\\.\\. FAILED \\(seed 7\\)\n    (check-failed .*)\n    help: `kurz test --seed 7 --schedule ([0-9a-f]{8}(?:-[0-9]+\\.[0-9]+)+) a\\.kz` repeats this run\n1 test: 0 passed, 1 failed, 0 not run\n$");
        Assert.True(found.Success, output);
        Assert.Contains("(echo sender  == sender echo )", found.Groups[1].Value, StringComparison.Ordinal);
        Assert.Equal(output, Kurz("--seed", "7", "--explore", "--jobs", "7", "a.kz").Output); // whatever runs at once

        var text = found.Groups[2].Value;
        Assert.Equal((1, $"test \"overtaken\" ... FAILED (seed 7)\n    {found.Groups[1].Value}\n1 test: 0 passed, 1 failed, 0 not run\n", ""), Kurz("--seed", "7", "--schedule", text, "a.kz"));
        var json = Kurz("--seed", "7", "--explore", "--format", "json", "a.kz").Output;
        Assert.Matches($"\"runs\":[0-9]+,\"schedule\":\"{Regex.Escape(text)}\"}}\n", json);

        // the plain order by its text, which passes, and one the program does not have
        Assert.Equal((0, "test \"overtaken\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz("--schedule", text[..8], "a.kz"));
        var (misfit, words, _) = Kurz("--schedule", text[..8] + "-1.90", "a.kz");
        Assert.Equal(1, misfit);
        Assert.Matches("^test \"overtaken\" \\.\\.\\. FAILED \\(seed [0-9]+\\)\n    this program does not have the order of `--schedule`: at choice 1 it takes 90, and this run had 0 to [0-9]+\n"
            + "    help: a change of the program can change its orders; run `--explore` again\n1 test: 0 passed, 1 failed, 0 not run\n$", words);
        Assert.Contains("it names choice 9000, and this run made ", Kurz("--schedule", text[..8] + "-9000.1", "a.kz").Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_call_of_the_senders_own_chain_does_not_start_while_the_sender_made_way()
    {
        // the pinger's method runs to its end before the call that its message's receiver makes back, in every order, as a method with no wait does
        Written("""
            actor Pinger {
                mut int inside = 0
                mut bool met = false

                pub void Go(Ponger ponger) {
                    inside = 1
                    send ponger.Back(this)
                    send ponger.Nothing()
                    inside = 0
                }

                pub void Seen() {
                    met = met || inside == 1
                }

                pub bool Met() => met
            }

            actor Ponger {
                pub void Back(Pinger pinger) {
                    pinger.Seen()
                }

                pub void Nothing() {
                }
            }

            test "no message starts in the middle" {
                ponger = spawn Ponger()
                pinger = spawn Pinger()
                send pinger.Go(ponger)
                advance 1s
                check !pinger.Met()
            }

            """);
        var (code, output, error) = Kurz("--explore", "3", "a.kz");
        Assert.True((code, error) == (0, ""), output + error);
        Assert.True(Orders(output)[0] > Orders(Kurz("--explore", "0", "a.kz").Output)[0], output); // the walk had orders in which the pinger made way
    }

    // the clock wakes the sleeper, then the other, then the test, in one turn, so that no `send` of the test stands between the first two and
    // the echo, which the sleeper wakes, stands behind the test's actor
    private const string Behind = """
        actor Sleeper(Echo echo, Journal journal) {
            pub void Go() {
                Environment.Sleep(1h)
                send echo.Say("echo ")
                send journal.Say("sleeper ")
            }
        }

        actor Other(Journal journal) {
            pub void Go() {
                Environment.Sleep(1h)
                journal.Say("other ")
            }
        }

        test "behind" {
            journal = spawn Journal()
            echo = spawn Echo(journal)
            sleeper = spawn Sleeper(echo, journal)
            other = spawn Other(journal)
            send sleeper.Go()
            send other.Go()
            advance 1s
            advance 1h
            send journal.Say("test ")
            check journal.All() != "ORDER"
        }

        """;

    [Theory]
    [InlineData("sleeper echo other test ")] // before one that stands in front of the test's actor
    [InlineData("sleeper other echo test ")]
    [InlineData("other sleeper test echo ")]
    public void An_actor_woken_behind_the_tests_own_goes_before_those_ready_before_it_before_the_test_and_after_it(string said)
    {
        // the last order has the echo after the test's message, so the test waits for the echo there
        Written(Actors + Behind.Replace("ORDER", said, StringComparison.Ordinal).Replace("Say(\"test \")", said.EndsWith("echo ", StringComparison.Ordinal) ? "Say(\"test \")\n    advance 1s\n    advance 1s" : "Say(\"test \")", StringComparison.Ordinal));
        var (code, output, _) = Kurz("--explore", "0", "a.kz");
        Assert.Equal(1, code);
        Assert.Contains($" ({said} != {said})\" at a.kz:", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_actors_ready_before_the_tests_own_end_their_messages_before_it_goes_on_from_an_advance_in_every_order()
    {
        Written(Actors + """
            actor Twice(Journal journal) {
                pub void Go() {
                    send journal.Say("a")
                    send journal.Say("b")
                }
            }

            actor Sleeper(Journal journal) {
                pub void Go() {
                    Environment.Sleep(1h)
                    send journal.Say("a")
                    send journal.Say("b")
                }
            }

            test "ready" {
                journal = spawn Journal()
                twice = spawn Twice(journal)
                other = spawn Journal()
                send other.Say("o")
                send twice.Go()
                advance 1s
                check journal.All() == "ab"
            }

            test "woken by the clock" {
                journal = spawn Journal()
                sleeper = spawn Sleeper(journal)
                send sleeper.Go()
                advance 1s
                advance 1h
                check journal.All() == "ab"
            }

            """);
        var (code, output, error) = Kurz("--explore", "1", "a.kz"); // the sender makes way once
        Assert.True((code, error) == (0, ""), output + error);
        var (none, some) = (Orders(Kurz("--explore", "0", "a.kz").Output), Orders(output));
        Assert.Equal((2, 2), (none.Count, some.Count));
        Assert.All(none.Zip(some), walk => Assert.True(walk.Second > walk.First, output)); // among them the orders in which the sender made way
    }

    /// <summary>The count of the orders of each test that passed under <c>--explore</c>.</summary>
    private static List<int> Orders(string output) =>
        [.. Regex.Matches(output, "ok \\(([0-9]+) schedules?\\)").Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))];

    private static TestEntry Entry(string name) => new($"\"{name}\"", 1, TestRunner.DefaultBound, name, [], null);

    /// <summary>The results of a walk over the tests <paramref name="names"/>, whose process is <paramref name="run"/>, which takes the choices asked for and gives those it made.</summary>
    private List<TestResult> Walked(int bound, int most, int jobs, string[] names, Func<string, (bool Passed, ChoicePoint[] Met)> run)
    {
        var shown = new List<TestResult>();
        new Exploration(() => new OrderWalk(bound, most), null, 7, most, "a.kz", root).Run([.. names.Select(Entry)], jobs, (_, variables) =>
        {
            var (passed, met) = run(variables[TestRunner.ScheduleVariable]!);
            var bytes = new byte[met.Length * 16];
            for (var i = 0; i < met.Length; i++)
            {
                BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(i * 16), (met[i].Ready * 2) + (met[i].Preempts ? 1 : 0));
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan((i * 16) + 8), met[i].Who);
            }

            File.WriteAllBytes(variables[TestRunner.ChoicesVariable]!, bytes);
            return new TestResult(passed, passed ? [] : ["check-failed"], "", "", 1);
        }, (_, result) => shown.Add(result));
        return shown;
    }

    [Fact]
    public void A_run_that_does_not_repeat_names_no_order_and_one_that_fails_does()
    {
        var strayed = Assert.Single(Walked(2, 100, 1, ["a"], order => (true, [new(2, false, order.Length == 0 ? 1UL : 2)])));
        Assert.Equal((false, null, 2), (strayed.Passed, strayed.Schedule, strayed.Runs));
        Assert.Equal(["the test does not repeat: after the same choices, other actors stood ready at choice 1", "help: a clock, a file, a socket or a sleep decides what its actors do; `advance` moves the clock with no wait"], strayed.Words);
        Assert.DoesNotContain("schedule", TestRunner.Event(Entry("a"), strayed, 7), StringComparison.Ordinal);

        var failed = Assert.Single(Walked(2, 100, 1, ["a"], order => (order.Length == 0, [new(2, false, 1)])));
        var text = ActorOrder.NameOf(Entry("a")) + "-1.1";
        Assert.Equal((false, text), (failed.Passed, failed.Schedule));
        Assert.Equal(["check-failed", $"help: `kurz test --seed 7 --schedule {text} a.kz` repeats this run"], failed.Words);
    }

    [Fact]
    public void No_more_threads_start_than_the_walks_have_orders()
    {
        // as many threads as the jobs asked for would not start
        Assert.Equal([1, 1], Walked(2, 2, int.MaxValue, ["a", "b"], _ => (true, [])).Select(r => r.Runs!.Value));
        Assert.Empty(Walked(2, int.MaxValue, 4, [], _ => (true, [])));
    }

    [Fact]
    public void An_interrupt_ends_a_walk_with_the_counts_of_what_ended()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // no signal reaches one process there
        }

        Written("test \"quick\" {\n    check true\n}\n\ntest \"slow\" {\n    File.WriteAll(\"started\", \"x\".Bytes) else {\n        IoError e => return\n    }\n    Environment.Sleep(50s)\n}\n");
        var start = new ProcessStartInfo(CommandTests.Host) { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { CommandTests.Dll, "test", "--explore", "--jobs", "1", "a.kz" })
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in Variables)
        {
            start.Environment[name] = value;
        }

        using var run = Process.Start(start)!;
        Assert.True(SpinWait.SpinUntil(() => File.Exists(Path.Combine(root, "started")), TimeSpan.FromMinutes(1)));
        using var sent = Process.Start("kill", ["-INT", run.Id.ToString(CultureInfo.InvariantCulture)]);
        Assert.Equal("test \"quick\" ... ok (1 schedule)\n2 tests: 1 passed, 0 failed, 1 not run\n", run.StandardOutput.ReadToEnd());
        run.WaitForExit();
        Assert.Equal((130, ""), (run.ExitCode, run.StandardError.ReadToEnd()));
        Assert.Empty(Directory.EnumerateDirectories(cache, Place.Prefix + "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_deadlock_of_one_order_is_found_and_the_plain_order_passes()
    {
        // the worker's crash waits for the test's decision, and the test on the worker, where the breaker goes before the test's call
        Written("""
            actor Worker {
                pub void Fail() {
                    throw "down"
                }

                pub int Get() => 1
            }

            actor Breaker {
                pub void Go(Worker worker) {
                    send worker.Fail()
                }
            }

            test "asks a worker" {
                worker = spawn Worker() on crash (c) {
                    restart
                }

                breaker = spawn Breaker()
                send breaker.Go(worker)
                check worker.Get() == 1
            }

            """);
        Assert.Equal(0, Kurz("--seed", "7", "a.kz").Code);
        var (code, output, _) = Kurz("--seed", "7", "--explore", "1", "a.kz");
        Assert.Equal(1, code);
        Assert.StartsWith("test \"asks a worker\" ... FAILED (seed 7)\n    deadlock \"", output, StringComparison.Ordinal);
        Assert.Matches("\n    help: `kurz test --seed 7 --schedule [0-9a-f]{8}(-[0-9]+\\.[0-9]+)+ a\\.kz` repeats this run\n", output);
    }

    [Fact]
    public void Each_row_and_each_sample_of_documentation_has_a_walk_of_its_own_and_rows_written_alike_share_their_text()
    {
        Written(Actors + """
            /// ```
            /// check Twice(2) == 4
            /// ```
            int Twice(int n) => n * 2

            test "said" (string never) rows ("x"), ("x"), ("ba") {
                journal = spawn Journal()
                a = spawn Echo(journal)
                b = spawn Echo(journal)
                send a.Say("a")
                send b.Say("b")
                advance 1s
                check journal.All() != never
            }

            """);
        var (code, output, error) = Kurz("--seed", "7", "--explore", "0", "a.kz");
        Assert.Equal((1, ""), (code, error));
        var found = Regex.Match(output, "^test \"said\" \\(\"x\"\\) \\.\\.\\. ok \\(([0-9]+) schedules\\)\ntest \"said\" \\(\"x\"\\) \\.\\.\\. ok \\(\\1 schedules\\)\ntest \"said\" \\(\"ba\"\\) \\.\\.\\. FAILED \\(seed 7\\)\n"
            + "    check-failed .*\n    help: `kurz test --seed 7 --schedule ([0-9a-f]{8}-[-0-9.]+) a\\.kz` repeats this run\n"
            + "test \"said\" \\.\\.\\. ok \\(100 inputs\\)\n    note: `--explore` runs the generated inputs in the plain order alone\ntest \"Twice \\(line [0-9]+\\)\" \\.\\.\\. ok \\(1 schedule\\)\n5 tests: 4 passed, 1 failed, 0 not run\n$");
        Assert.True(found.Success, output);
        Assert.Contains("\n5 tests: 0 passed, 1 failed, 4 not run\n", Kurz("--seed", "7", "--schedule", found.Groups[2].Value, "a.kz").Output, StringComparison.Ordinal);
        var alike = ActorOrder.NameOf(Entry("said") with { Row = "(\"x\")" });
        Assert.Equal((0, "test \"said\" (\"x\") ... ok\ntest \"said\" (\"x\") ... ok\n5 tests: 2 passed, 0 failed, 3 not run\n", ""), Kurz("--schedule", alike, "a.kz"));
    }

    [Fact]
    public void A_snapshot_of_another_order_names_no_command_that_stores_it()
    {
        Written(Actors + """
            test "said" {
                journal = spawn Journal()
                a = spawn Echo(journal)
                b = spawn Echo(journal)
                send a.Say("a")
                send b.Say("b")
                advance 1s
                check snapshot(journal.All(), "ab")
            }

            """);
        Assert.Equal(0, Kurz("--seed", "7", "a.kz").Code);
        const string Help = "\n    stored: \"ab\"\n    new:    \"ba\"\n    help: the text came in an order of `--explore` or `--schedule`, and `--accept` stores that of a run without them; `kurz test --seed 7 a.kz` compares that one\n";
        var output = Kurz("--seed", "7", "--explore", "0", "a.kz").Output;
        Assert.Contains(Help + "    help: `kurz test --seed 7 --schedule ", output, StringComparison.Ordinal);
        Assert.DoesNotContain("--accept a.kz", output, StringComparison.Ordinal);
        Assert.Contains(Help + "1 test: 0 passed, 1 failed, 0 not run\n", Kurz("--seed", "7", "--schedule", Regex.Match(output, "--schedule ([0-9a-f]{8}[-0-9.]+) ").Groups[1].Value, "a.kz").Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_process_refuses_an_order_and_a_file_of_choices_it_cannot_read_or_write()
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Actors + Overtaken), [], toolchain.Runtime, testBuild: true, tests: true, seed: 9);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "schedule-variable");
        (int, string, string) Run(string? order, string? choices)
        {
            var run = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
                new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = "0", [TestRunner.ScheduleVariable] = order, [TestRunner.ChoicesVariable] = choices });
            return (run.Code, run.Output, run.Error);
        }

        var path = Path.Combine(root, "choices");
        File.WriteAllText(path, "");
        Assert.Equal((0, "test \"overtaken\" ... ok\n", ""), Run("", path));
        Assert.NotEmpty(ChoicePoint.Read(File.ReadAllBytes(path)));
        foreach (var refused in new[] { "x", "1", "1.", "1.0", "0.1", "2.1-1.1", "1.1-", "1.1234567890123456789" })
        {
            Assert.Equal((1, "", $"error: schedule-variable ({refused})\n"), Run(refused, path));
        }

        Assert.Equal((1, "", $"error: test-choices ({(OperatingSystem.IsWindows() ? 3 : 2)})\n"), Run("", Path.Combine(root, "none", "choices"))); // the system's number of a folder that is not there
    }

    [Fact]
    public void A_walk_cut_at_its_limit_fails_and_a_test_of_no_actors_has_one_order()
    {
        Written(Actors + Overtaken.Replace("== \"sender echo \"", "!= \"\"", StringComparison.Ordinal) + "test \"alone\" {\n    check 1 + 1 == 2\n}\n");
        var (code, output, _) = Kurz("--explore", "--max-schedules", "2", "a.kz");
        Assert.Equal(1, code);
        Assert.Matches("^test \"overtaken\" \\.\\.\\. FAILED \\(seed [0-9]+\\)\n    exploration cut after 2 schedules, none of them failed\n"
            + "    help: `--max-schedules <N>` raises the limit, and `--explore <N>` with fewer preemptions has fewer schedules\ntest \"alone\" \\.\\.\\. ok \\(1 schedule\\)\n2 tests: 1 passed, 1 failed, 0 not run\n$", output);
        Assert.DoesNotContain("\"schedule\":", Kurz("--explore", "--max-schedules", "2", "--format", "json", "a.kz").Output, StringComparison.Ordinal); // no order failed
        Assert.Equal(0, Kurz("--explore", "0", "a.kz").Code);
    }

    [Fact]
    public void What_does_not_go_together_is_refused_before_the_build()
    {
        Written("not a program");
        foreach (var (arguments, text) in new (string[], string)[]
        {
            (["--explore", "--schedule", "7f3a9c21"], "explore (not with --schedule)\n  note: --schedule repeats one order, and --explore walks them all\n  help: give the one you mean\n"),
            (["--seeds", "2", "--explore"], "explore (not with --seeds)\n  note: --explore holds a test to each order of its actors under one seed\n  help: run the two one after the other\n"),
            (["--schedule", "7f3a9c21", "--seeds", "2"], "schedule (not with --seeds)\n  note: --schedule repeats one order under one seed\n  help: give the seed with --seed\n"),
            (["--mutate", "--explore", "1"], "explore (not with --mutate)\n  note: --explore holds the program as it is to many orders, and --mutate holds changed programs to one\n  help: run the two one after the other\n"),
            (["--mutate", "--schedule", "7f3a9c21"], "schedule (not with --mutate)\n  note: the text names an order of the program as it is\n  help: run the two one after the other\n"),
            (["--accept", "--explore"], "accept (not with --explore)\n  note: a snapshot stores one text, and a test can give another in each order\n  help: store the texts with --accept alone, and run --explore against them\n"),
            (["--schedule", "7f3a9c21", "--accept"], "accept (not with --schedule)\n  note: a snapshot stores one text, and a test can give another in each order\n  help: store the texts with --accept alone, and run --schedule against them\n"),
            (["--max-schedules", "3"], "max-schedules (only with --explore)\n  note: it limits the orders --explore runs\n"),
            (["--explore", "2147483648"], "explore (2147483648)\n  help: give the most preemptions of an order, 0 to 2147483647, or none for 2\n"),
            (["--explore", "--max-schedules", "0"], "max-schedules (0)\n  help: give the most orders of a test to run, 1 to 2147483647\n"),
            (["--schedule", "4.1"], "schedule (4.1)\n  note: the text is one that a failure of --explore printed, as 7f3a9c21-4.1-9.2\n"),
        })
        {
            Assert.Equal((1, "", "error: " + text), Kurz([.. arguments, "a.kz"]));
        }

        Directory.CreateDirectory(Path.Combine(root, "cases"));
        File.WriteAllText(Path.Combine(root, "cases", "a.kz"), "test \"a\" {\n    check true\n}\n");
        const string Cases = " takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n";
        Assert.Equal((1, "", "error: --explore" + Cases), Kurz("--explore", "cases"));
        Assert.Equal((1, "", "error: --schedule" + Cases), Kurz("--schedule", "7f3a9c21", "cases"));

        Written(Actors + Overtaken);
        Assert.Equal((1, "", "error: schedule (00000000-1.1)\n  note: no test this run picks has the name the text stands for\n  help: a text of `--schedule` names its test by the first eight digits, so a renamed test has another\n"), Kurz("--schedule", "00000000-1.1", "a.kz"));
    }
}
