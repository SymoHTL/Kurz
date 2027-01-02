using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y25: the log lines of the crashes that an <c>attempt</c> held, which a test that failed shows under its result and one that passed does
/// not, by the command <c>kurz test</c>. <c>TestRunnerTests</c> holds what the process of one test writes itself.
/// </summary>
public sealed class HeldCrashTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-held-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private const string Holds = "int Fail(string why) {\n    throw why\n}\n\nint Held(string why) => attempt { return Fail(why) } else { Crashed c => 1 }\n\n";

    /// <summary>The code and the output of <c>kurz test</c> on <paramref name="text"/>, the start of each line of a held crash up to its error written as <c>HELD</c>.</summary>
    private (int Code, string Output, string Error) Kurz(string text, params string[] options)
    {
        File.WriteAllText(Path.Combine(root, "held.kz"), Holds + text.ReplaceLineEndings("\n"));
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "5", .. options, "held.kz"], root, TimeSpan.FromMinutes(5),
            new Dictionary<string, string?> { ["CI"] = null, ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null });
        return (code, Marked(output), error.ReplaceLineEndings("\n"));
    }

    private static string Marked(string written) =>
        Regex.Replace(written.ReplaceLineEndings("\n"), @"[0-9-]{10}T[0-9:]{8}\.[0-9]{3}Z Error attempt\{chain=[0-9a-f]{32}\}: Kurz\.Actor: attempt#[0-9]+ crashed: ", "HELD ");

    [Fact]
    public void A_failed_test_shows_the_crashes_its_attempts_held_after_its_words_and_one_that_passed_shows_none()
    {
        // a test that ends its process itself fails too, and one past its bound is ended by the runner, which shows none of its lines, `held it`
        // the sign that its crash came before
        var (code, output, error) = Kurz("""
            test "passes" {
                check Held("quiet") == 1
            }

            test "fails" {
                print("before")
                n = Held("first") + Held("second")
                eprint("said after them")
                check n == 3
            }

            test "again" {
                attempt {
                    throw "held"
                } else {
                    Crashed c => throw "again"
                }
            }

            test "exits" {
                Held("before the exit")
                Environment.Exit(3)
            }

            test "late" within 5s {
                Held("before the bound")
                print("held it")
                mut i = 0
                while i >= 0 {
                    i = (i + 1) % 1000
                }
            }
            """);
        Assert.Equal((1, ""), (code, error));
        Assert.Equal("""
            test "passes" ... ok
            test "fails" ... FAILED (seed 5)
                check-failed "n == 3 (2 == 3)" at held.kz:15
                before
                said after them
                HELD thrown "first" at held.kz:2
                HELD thrown "second" at held.kz:2
            test "again" ... FAILED (seed 5)
                thrown "again" at held.kz:22
                HELD thrown "held" at held.kz:20
            test "exits" ... FAILED (seed 5)
                callee-crashed "the test's process ended with exit code 3" at held.kz:26
                HELD thrown "before the exit" at held.kz:2
            test "late" ... FAILED (seed 5)
                call-timeout "timed out after 5s" at held.kz:31
                held it
            5 tests: 1 passed, 4 failed, 0 not run

            """.ReplaceLineEndings("\n"), output);
    }

    [Fact]
    public void A_deadlock_and_the_event_of_a_failed_test_show_them_too()
    {
        // the crash that the runtime raises in a test whose worker waits for its decision, and each try of a `retry`, as `--format json` writes them
        var (_, output, _) = Kurz("""
            actor Worker {
                pub int Get() => 1
                pub void Fail() {
                    throw "x"
                }
            }

            test "asks" {
                Held("before the deadlock")
                worker = spawn Worker() on crash (c) {
                    restart
                }

                send worker.Fail()
                check worker.Get() == 1
            }

            test "retries" {
                retry 2 {
                    throw "each try"
                } else {
                    check 1 == 2
                }
            }
            """, "--format", "json");
        var events = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, events.Length);
        Assert.Matches("^\\{\"type\":\"test\",\"name\":\"asks\",\"result\":\"failed\",.*\"output\":\"deadlock .*HELD thrown \\\\\"before the deadlock\\\\\" at held\\.kz:2\\\\n", events[0]);
        Assert.Matches("\"output\":\"check-failed .*\\\\nHELD thrown \\\\\"each try\\\\\" at held\\.kz:[0-9]+\\\\nHELD thrown \\\\\"each try\\\\\" at held\\.kz:[0-9]+\\\\n\"\\}$", events[1]);
    }

    [Fact]
    public void Of_the_held_crashes_of_a_failed_test_the_last_64_KiB_are_kept_and_a_line_too_long_for_them_is_left_out()
    {
        var (_, output, _) = Kurz("test \"many\" {\n    mut n = 0\n    for i in 1..3000 {\n        n = n + Held(\"crash {i}\")\n    }\n\n    check n == 0\n}\n");
        var lines = output.Split('\n');
        var left = int.Parse(Regex.Match(lines[2], "^    note: ([0-9]+) crashes that an attempt held are left out$").Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        Assert.Equal(Enumerable.Range(left + 1, 3000 - left).Select(i => $"    HELD thrown \"crash {i}\" at held.kz:2"), lines[3..^2]);
        Assert.InRange(3000 - left, 200, 600); // a line of this test has 110 to 160 bytes, and half of the room or more holds lines

        (_, output, _) = Kurz("test \"long\" {\n    mut why = \"\"\n    for i in 1..7000 {\n        why = \"{why}0123456789\"\n    }\n\n    Held(why)\n    check Held(\"short\") == 2\n}\n");
        Assert.EndsWith("\n    note: 1 crash that an attempt held is left out\n    HELD thrown \"short\" at held.kz:2\n1 test: 0 passed, 1 failed, 0 not run\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_kept_lines_are_counted_by_no_allocator_and_stand_before_the_error_that_ends_the_process_at_the_limit()
    {
        // Y14: the first crash warms what the runtime makes once; the second holds as many bytes after it as before
        var (_, output, _) = Kurz("""
            test "the count stays" {
                Held("warm")
                before = Allocator.Held()
                Held("counted")
                check Allocator.Held() == before
            }

            test "ends at the limit" {
                Held("before the limit")
                mut xs = List<long>()
                for i in 1..10000000 {
                    xs.Add(i)
                }

                check xs.Count == 0
            }
            """, "--allocator", "counted", "--limit", "4000000");
        Assert.Matches("^test \"the count stays\" \\.\\.\\. ok\ntest \"ends at the limit\" \\.\\.\\. FAILED \\(seed 5\\)\n    callee-crashed \"the test's process ended with exit code 1\" at held\\.kz:14\n"
            + "    HELD thrown \"before the limit\" at held\\.kz:2\n    error: allocation-failed \\([0-9]+ bytes\\)\n2 tests: 1 passed, 1 failed, 0 not run\n$", output);
    }

    [Fact]
    public void A_failing_input_shows_the_crashes_of_its_own_run_and_of_no_other_input()
    {
        // Y17: by the command, which runs the smallest that failed alone, and by hand, where the inputs before it ran in the same process
        const string small = "test \"small\" (int n) {\n    print(\"ran {n}\")\n    Held(\"input {n}\")\n    check n < 1000\n}\n";
        var (_, output, _) = Kurz(small);
        Assert.Matches("^test \"small\" \\.\\.\\. FAILED \\(seed 5\\)\n    check-failed \"n < 1000 \\(1000 < 1000\\)\" at held\\.kz:10\n    input: \\(1000\\), the smallest found, at input [0-9]+ of 100\n(    help: .*\n)+    ran 1000\n"
            + "    HELD thrown \"input 1000\" at held\\.kz:2\n1 test: 0 passed, 1 failed, 0 not run\n$", output);

        var compilation = Builder.Compile(SourceText.FromString("held.kz", Holds + small), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Processes.Capture(toolchain.Build(compilation.Program, "held-inputs"), [], root, TimeSpan.FromSeconds(60),
            new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null, ["KURZ_THREADS"] = null, [TestRunner.Variable] = "0.0", [TestRunner.InputsVariable] = null });
        Assert.True(run.Output.Split("ran ").Length > 3, run.Output); // the control: inputs before the one that fails ran, and an `attempt` of each held a crash
        Assert.Equal($"HELD thrown \"input {Regex.Match(run.Output, "\\(([0-9]+) < 1000\\)").Groups[1].Value}\" at held.kz:2\n", Marked(run.Error));
    }
}
