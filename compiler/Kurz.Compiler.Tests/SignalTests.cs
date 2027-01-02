using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on <c>Environment.NextSignal()</c> (S37; design record, section 12) that no corpus case pins, since a case ends with the
/// exit code 0 or a crash and starts with the system's own action for each signal: the four signals and their numbers; the second one of
/// <c>Interrupt</c>, <c>Quit</c> and <c>Terminate</c> that comes while no call waits ends the program as the system does, and a
/// <c>HangUp</c> does not; a signal the program was started to ignore stays ignored; every call that waits gets a signal; a child process gets
/// the system's action back; a <c>fork</c>'s child too; and a thread whose event the system refuses looks for the signal itself. A
/// program sends itself its signals by <c>kill</c>, so that no time decides what comes first; on Windows it makes the event of a console
/// of its own.
/// </summary>
public sealed class SignalTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>The functions of a program on Linux that sends itself signals, and the first call, which takes the signals over and which its bound ends.</summary>
    private const string Head = """
        extern "C" {
            int getpid()
            int kill(int pid, int number)
        }

        void Raise(int number) {
            raw {
                kill(getpid(), number)
            }
        }

        void Taken() {
            attempt {
                within 1ms {
                    print(Environment.NextSignal())
                }
            } else {
                Crashed c => print(c.Reason.Kind)
            }
        }


        """;

    /// <summary>
    /// The program built for this machine and started by <c>/bin/sh</c> as <c>exec "$0"</c> after the shell commands <paramref name="setup"/>,
    /// with <c>KURZ_THREADS</c> set to <paramref name="threads"/>: its exit code, 128 and the number of the signal that ended it, its lines
    /// and its error stream. Null on Windows, once the program is read there, which has neither the signals nor the shell.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error)? Ran(string text, string name, string setup = "", string threads = "4", CheckedRuntime? runtime = null)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Head + text), ["raw", "native"], runtime ?? toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget == Target.Windows)
        {
            return null;
        }

        var executable = toolchain.Build(compilation.Program, name);
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", $"{setup}exec \"$0\"", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
            new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = "Kurz.Actor=None", ["KURZ_THREADS"] = threads });
        return (code, Toolchain.Lines(output), error);
    }

    private static void Holds((int Code, IReadOnlyList<string> Output, string Error)? run, int code, params string[] lines)
    {
        if (run is { } r)
        {
            Assert.Equal(lines, r.Output);
            Assert.Equal((code, ""), (r.Code, r.Error));
        }
    }

    [Theory]
    [InlineData(1, "HangUp")]
    [InlineData(2, "Interrupt")]
    [InlineData(3, "Quit")]
    [InlineData(15, "Terminate")]
    public void Each_of_the_four_signals_is_given_by_its_name_and_number(int number, string name) =>
        Holds(Ran($$"""
            Taken()
            Raise({{number}})
            signal = Environment.NextSignal()
            print(signal)
            Environment.Exit(128 + signal.Number)
            """, $"signal-kind-{number}"), 128 + number, "CallTimeout", name);

    [Theory]
    [InlineData(2, 15, 143)]
    [InlineData(15, 2, 130)]
    [InlineData(3, 3, 131)]
    public void A_second_signal_while_no_call_waits_ends_the_program_as_the_system_does(int first, int second, int code) =>
        Holds(Ran($$"""
            Taken()
            Raise({{first}})
            print(Environment.NextSignal().Number)
            Raise({{second}})
            Environment.Sleep(20s)
            print("after")
            """, $"signal-second-{first}-{second}"), code, "CallTimeout", $"{first}");

    [Fact]
    public void A_second_signal_ends_a_program_whose_first_one_no_call_took_yet() =>
        Holds(Ran("""
            Taken()
            Raise(2)
            print("kept")
            Raise(2)
            Environment.Sleep(20s)
            print("after")
            """, "signal-second-kept"), 130, "CallTimeout", "kept");

    [Fact]
    public void A_hang_up_is_kept_once_for_the_next_call_and_ends_nothing() =>
        Holds(Ran("""
            Taken()
            Raise(2)
            print(Environment.NextSignal())
            Raise(1)
            Raise(1)
            Raise(1)
            print(Environment.NextSignal())
            Taken()
            """, "signal-hang-up"), 0, "CallTimeout", "Interrupt", "HangUp", "CallTimeout");

    /// <summary>S37, issue K1362: <c>nohup</c> starts a program so.</summary>
    [Fact]
    public void A_signal_the_program_was_started_to_ignore_stays_ignored() =>
        Holds(Ran("""
            Taken()
            Raise(1)
            Raise(2)
            print(Environment.NextSignal())
            Taken()
            """, "signal-ignored", "trap '' HUP; "), 0, "CallTimeout", "Interrupt", "CallTimeout");

    /// <summary>
    /// S37, issue K1362: the two actors count the signals they get. A signal for the one that waited first alone would leave the sum of
    /// the two counts at the number of the signals sent, however long the program runs; one signal that both got lifts it above.
    /// </summary>
    [Theory]
    [InlineData("1")]
    [InlineData("4")]
    public void Every_call_that_waits_gets_the_signal(string threads) =>
        Holds(Ran("""
            actor Counter {
                mut int n = 0

                pub void One() {
                    n = n + 1
                }

                pub int Got() => n
            }

            actor Watch(Counter C) {
                pub void Goes() {
                    while Environment.NextSignal() == Signal.HangUp {
                        send C.One()
                    }
                }
            }

            Taken()
            counter = spawn Counter()
            first = spawn Watch(counter)
            second = spawn Watch(counter)
            send first.Goes()
            send second.Goes()
            mut int sent = 0
            while sent < 500 && counter.Got() <= sent {
                Environment.Sleep(10ms)
                Raise(1)
                sent = sent + 1
                Environment.Sleep(10ms)
            }

            print(counter.Got() > sent)
            """, $"signal-each-{threads}", threads: threads), 0, "CallTimeout", "true");

    /// <summary>
    /// A signal that comes once the end of an actor was asked for is not that actor's, though it reaches the thread before the wake of the end
    /// does (U13, S37), as in a runtime whose end wakes nobody (<c>EndTold</c>): the message stops, and the signal stays for the call after it.
    /// </summary>
    [Theory]
    [InlineData("1")]
    [InlineData("4")]
    public void A_signal_behind_the_end_of_an_actor_that_waits_for_one_is_kept_for_the_next_call(string threads)
    {
        const string told = "void EndTold(byte* state) {\n    raw {\n        byte* top = *Ptr<byte*>(state - 8)\n        if top == null";
        Holds(Ran("""
            actor Watcher {
                pub void Wait() {
                    print("given {Environment.NextSignal()}")
                }
            }

            attempt {
                watcher = spawn Watcher()
                send watcher.Wait()
                Environment.Sleep(50ms)
            } else {
                Crashed c => print(c.Reason.Kind)
            }

            Raise(1)
            Environment.Sleep(100ms)
            print("kept {Environment.NextSignal()}")
            """, $"signal-behind-end-{threads}", threads: threads, runtime: ListTests.Edited(("runtime/common/runtime.kz", told, told + " || state != null"))), 0, "kept HangUp");
    }

    [Fact]
    public void A_child_process_gets_the_action_of_the_system_back() =>
        Holds(Ran("""
            Taken()
            match Command.New("sh").Args(["-c", "kill -TERM $$; echo alive"]).Output() {
                ProcessOutput o => print("alive")
                ExitError x => print(x.Output.Status.Signal ?? 0)
                IoError x => print(x.Kind)
            }

            Raise(15)
            print(Environment.NextSignal())
            """, "signal-child"), 0, "CallTimeout", "15", "Terminate");

    /// <summary>The child of a <c>fork</c> made through C is ended by a signal until it waits for one itself, and wakes no thread of its parent.</summary>
    [Fact]
    public void The_child_of_a_fork_starts_with_the_action_of_the_system() =>
        Holds(Ran("""
            extern "C" {
                int fork()
                int waitpid(int pid, int* status, int options)
            }

            int Child(bool waits) {
                mut int status = 0
                raw {
                    int pid = fork()
                    if pid == 0 {
                        if waits {
                            Taken()
                        }

                        Raise(15)
                        if waits {
                            Environment.Exit(Environment.NextSignal().Number)
                        }

                        Environment.Exit(9)
                    }

                    waitpid(pid, &status, 0)
                }

                return status
            }

            Taken()
            print(Child(false))
            print(Child(true) / 256)
            Raise(2)
            print(Environment.NextSignal())
            """, "signal-fork"), 0, "CallTimeout", "15", "CallTimeout", "15", "Interrupt");

    /// <summary>The runtime made to get no event for its threads: the wait looks at the counts each 10 milliseconds (`SignalArmed`).</summary>
    [Fact]
    public void A_wait_without_an_event_sees_the_signal_all_the_same() =>
        Holds(Ran("""
            actor Sender {
                pub void After(int number) {
                    Environment.Sleep(50ms)
                    Raise(number)
                }
            }

            Taken()
            sender = spawn Sender()
            send sender.After(2)
            print(Environment.NextSignal())
            """, "signal-no-event", runtime: ListTests.Edited(("runtime/common/runtime.kz", "            long made = sys.EventNew()\n            if made < 0 {\n                return false\n            }\n\n            long place", "            long made = -1L\n            if made < 0 {\n                return false\n            }\n\n            long place"))), 0, "CallTimeout", "Interrupt");

    /// <summary>
    /// What <paramref name="text"/> prints on Windows and the code it ends with, behind the start of a console of the program's own, so that no other
    /// program gets its events, and one the program asked to be told of again, since a program started in a group of its own is told of no
    /// Ctrl+C, and behind the first call, which takes the signals over. Null on another system.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output)? OnConsole(string text, string name, CheckedRuntime? runtime = null)
    {
        if (Builder.HostTarget != Target.Windows)
        {
            return null;
        }

        const string Console = """
            extern "C" in "kernel32" {
                int FreeConsole()
                int AllocConsole()
                byte* GetStdHandle(uint which)
                int SetStdHandle(uint which, byte* handle)
                int SetConsoleCtrlHandler(byte* handler, int add)
                int GenerateConsoleCtrlEvent(uint event, uint group)
            }

            raw {
                byte* output = GetStdHandle(4294967285)
                byte* error = GetStdHandle(4294967284)
                FreeConsole()
                AllocConsole()
                SetStdHandle(4294967285, output)
                SetStdHandle(4294967284, error)
                SetConsoleCtrlHandler(null, 0)
            }

            attempt {
                within 1ms {
                    print(Environment.NextSignal())
                }
            } else {
                Crashed c => print(c.Reason.Kind)
            }


            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Console + text), ["raw", "native"], runtime ?? toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, _) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        return (code, output);
    }

    /// <summary>
    /// S37 on Windows: Ctrl+C and Ctrl+Break, which a program can make. The other three events, a console that is closed, the end of the session and
    /// that of the machine, it cannot: a runtime whose handler is told the number of one of them for Ctrl+C's shows what each is.
    /// </summary>
    [Theory]
    [InlineData(0, 0, "Interrupt 2")]
    [InlineData(1, 1, "Quit 3")]
    [InlineData(0, 2, "HangUp 1")]
    [InlineData(0, 5, "Terminate 15")]
    [InlineData(0, 6, "Terminate 15")]
    public void An_event_of_the_console_is_a_signal_on_Windows(int made, int told, string printed)
    {
        var run = OnConsole($$"""
            raw {
                GenerateConsoleCtrlEvent({{made}}, 0)
            }

            signal = Environment.NextSignal()
            print("{signal} {signal.Number}")
            """, $"signal-event-{told}", made == told ? null : ListTests.EditedFor(Target.Windows, [("runtime/windows/windows.kz",
                "extern \"C\" int OnConsole(uint event) {\n    raw {\n", $"extern \"C\" int OnConsole(uint made) {{\n    uint event = made + {told}\n    raw {{\n")]));
        if (run is { } r)
        {
            Assert.Equal(["CallTimeout", printed], r.Output);
            Assert.Equal(0, r.Code);
        }
    }

    /// <summary>A second Ctrl+C that no call waits for ends the program as Windows does, with the code <c>STATUS_CONTROL_C_EXIT</c>.</summary>
    [Fact]
    public void A_second_event_of_the_console_ends_the_program_as_Windows_does()
    {
        var run = OnConsole("""
            raw {
                GenerateConsoleCtrlEvent(0, 0)
            }

            print(Environment.NextSignal())
            raw {
                GenerateConsoleCtrlEvent(0, 0)
            }

            Environment.Sleep(20s)
            print("after")
            """, "signal-event-twice");
        if (run is { } r)
        {
            Assert.Equal(["CallTimeout", "Interrupt"], r.Output);
            Assert.Equal(unchecked((int)0xC000013A), r.Code);
        }
    }
}
