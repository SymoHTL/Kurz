using System.Diagnostics;
using System.Runtime.Versioning;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on files and sockets that no corpus case pins (chapter 13; design record, section 12): a file closes when the last value that
/// holds it lets go of it, which a process allowed few descriptors shows over many opens, and so do the calls that open a file or a
/// directory for themselves (S5, S6, S8); a copy of a file holds the one file (S5); a call in flight on a file keeps its descriptor
/// through a close through another holder, the last call out releasing it, a socket's close shuts it down, so that a call in flight on it
/// that the shutdown ends gets the closed handle's error, and a closed handle reaches no file the system gave its number to since,
/// through a call, a second close or its last count (S5, S9); a read into a list another value holds copies the
/// list first, and a count and a <c>max</c> past the largest <c>int</c> raise <c>allocation-failed</c> before the read (S3); a whole
/// file a list holds is read whole, and one byte more raises <c>allocation-failed</c>, and a whole file is read into room for the size
/// the system names for it without its list grown, and whole where that size is short, long or a failure, the room it asks for at
/// once is what a refusal names, and the list has room for the file's size (S6); a read of a file opened to write and a write
/// of one opened to read are the system's error 9, a file and a directory take 0666 and 0777 less the <c>umask</c>, and a descriptor is
/// opened close-on-exec (S2, S8); a directory that exists is created again without an error, and one under a file is not (S8); the text
/// of an error without a path (S1); a socket is opened close-on-exec, a listener reuses its address, an address is read at its last
/// colon, a literal of IPv6 binds where the machine has its loopback, and a connection <c>Accept</c> gave names its listener's address
/// (S9), and a lookup that fails with <c>EAI_AGAIN</c> or <c>EAI_FAIL</c>, or with <c>EAI_SYSTEM</c> while <c>errno</c> holds 0, is the kind
/// <c>Other</c>, and one that fails with <c>EAI_SYSTEM</c> while <c>errno</c> holds 13 the error of that number, each through a runtime
/// whose lookup gives that result; each system call of a stream's read and write waits at most 5 seconds by default and a listener's
/// <c>accept</c> waits without a bound, a setter sets the time as Rust's <c>set_timeout</c> sets it, read back by <c>getsockopt</c>, the
/// first form of <c>Connect</c> waits the default bound, a connection to a name ends within one bound over its addresses, and <c>EAGAIN</c>
/// is <c>TimedOut</c> on a stream's read and write and a listener's <c>Accept</c> alone (S9); a read a deadline cut leaves the socket
/// to a read after it, which gets every byte (S9, U38); a lookup of a name that outlasts a deadline ends at it, and a write after
/// one a deadline cut lands after it (S9, S10, U38);
/// a line is whole across the reads of the buffer, a <c>\r</c> in front of a <c>\n</c> in the next read is not part of it, a close gives
/// up the bytes the buffer holds, and a loop over the lines holds its file (S16); the child of a <c>fork</c> reads a descriptor that took
/// the number of the pool's <c>eventfd</c> as its data comes, and a fall over a job whose end the scheduler took gives the job back and
/// closes the descriptor its opening gave (S10); and a build for Windows lays out
/// every call on a file and on a socket, a socket's wait made by a poll of the driver of Winsock (S11), and hands an opening, a read
/// and a write of a file and a lookup to the pool of threads for blocking calls, whose wait a deadline ends, a write after a cut one
/// landing after it, run on Windows against a runtime of Windows that sleeps (S10, S11). Each program runs under
/// the runtime of this machine and under the fenced allocator of <see cref="ListTests.Fenced"/>, where no other runtime is named; on
/// Windows each is held to its build instead.
/// </summary>
public sealed class FileTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime, IReadOnlyCollection<string>? grants = null) => Builder.Compile(SourceText.FromString("program.kz", text), grants ?? [], runtime, testBuild: true);

    /// <summary>
    /// The program built for this machine and run with each runtime of <paramref name="runtimes"/>, or with this machine's and the fenced
    /// one, after the shell command <paramref name="setup"/> where that is given, prints <paramref name="lines"/> and exits with
    /// <paramref name="code"/> and <paramref name="error"/> on its error stream: the executables. On Windows the program is held to what
    /// the build says (<see cref="HeldOnWindows"/>), and there are none. A program built with <paramref name="grants"/> is given them.
    /// </summary>
    private List<string> Ran(string text, string name, string[] lines, string? setup = null, int code = 0, string error = "", CheckedRuntime[]? runtimes = null, IReadOnlyCollection<string>? grants = null)
    {
        var executables = new List<string>();
        if (Builder.HostTarget == Target.Windows)
        {
            HeldOnWindows(Compile(text, toolchain.Runtime, grants));
            return executables;
        }

        var each = runtimes is null ? [(toolchain.Runtime, ""), (ListTests.Fenced, "-fenced")] : runtimes.Select((r, i) => (r, i == 0 ? "" : $"-{i}")).ToArray();
        foreach (var (runtime, suffix) in each)
        {
            var compilation = Compile(text, runtime, grants);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var executable = toolchain.Build(compilation.Program, name + suffix);
            var run = setup is null ? Toolchain.Run(executable) : RunAfter(executable, setup);
            Assert.Equal(lines, run.Output);
            Assert.Equal((code, error), (run.Code, run.Error));
            executables.Add(executable);
        }

        return executables;
    }

    /// <summary>A run of the executable as <see cref="Toolchain.Run(string)"/> runs it, after the shell command <paramref name="setup"/>, a limit or a <c>umask</c>.</summary>
    private static (int Code, IReadOnlyList<string> Output, string Error) RunAfter(string executable, string setup)
    {
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", $"{setup} && exec \"$0\"", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        return (code, Toolchain.Lines(output), error);
    }

    /// <summary>
    /// What a build for Windows says to a program of this class, whose runs hold decisions of the runtime of Linux, its descriptors, its
    /// <c>umask</c>, its numbers and its pool, and are not made on Windows: the program laid out, which a call on a file, a directory or a
    /// socket leaves it (S11), the corpus's cases of such calls running there (<see cref="RunTests"/>).
    /// </summary>
    private static void HeldOnWindows(Compilation compilation) =>
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));

    [Fact]
    public void A_forked_childs_read_of_a_descriptor_that_took_the_number_of_the_pools_eventfd_ends_as_its_byte_comes()
    {
        // S10: the child of a `fork` drops the pool, and the connection it accepts takes the number of the pool's `eventfd`; its read of
        // that connection, which starts before the parent's byte, since the parent writes it 0.2 seconds after the child's `w`, ends as
        // the byte comes, and not at the read's bound of 5 seconds, where the scheduler gave the event of that number to the pool's
        // drain. The case `park-file-fork` shows what the run prints, and the clock holds the run alone, built first, which the bound
        // would make 5.2 seconds at least, against a window of 4. The case calls `fork` of Linux's C library, which a build for Windows
        // does not link (R16), and stands among the cases it leaves out
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        var text = File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", "system", "park-file-fork.kz"));
        var compilation = Compile(text, toolchain.Runtime, ["raw", "native"]);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "park-file-fork-time");
        var clock = Stopwatch.StartNew();
        var run = Toolchain.Run(executable);
        clock.Stop();
        Assert.Equal(["file 1 f", "parent got w", "child read r", "parent done"], run.Output);
        Assert.Equal((0, ""), (run.Code, run.Error));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4), $"the run took {clock.Elapsed}");
    }

    [Fact]
    public void A_read_a_deadline_cut_leaves_the_socket_to_a_read_after_it_which_gets_every_byte()
    {
        // S9, U38: the child of a `fork` reads the socket the parent holds too, with no bound of its own, under `within 30ms`; the deadline
        // cuts the read, which raises `call-timeout` at its line and ends the child with the exit code 1, and the parent's read after it, of
        // the two bytes the parent's client writes once the child ended, gets both, so that the cut read left the socket as it found it. A
        // read the deadline did not cut would wait without end, and the run with it. The program calls `fork` of Linux's C library, which a
        // build for Windows does not link (R16)
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        const string text = """
            extern "C" {
                int fork()
                int waitpid(int pid, int* status, int options)
            }

            int Fork() {
                mut int child = 0
                raw {
                    child = fork()
                }

                return child
            }

            int Waited(int child) {
                mut int status = 0
                raw {
                    waitpid(child, &status, 0)
                }

                return status
            }

            void | IoError Main() {
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                server.SetReadTimeout(null)
                child = Fork()
                if child == 0 {
                    within 30ms {
                        mut buffer = Bytes()
                        n = server.Read(mut buffer, 2)
                        print("child read {n}")
                    }
                }

                print("child status {Waited(child) / 256}")
                client.Write("xy".Bytes)
                mut rest = Bytes()
                m = server.Read(mut rest, 2)
                print("after {m} {rest[0]} {rest[1]}")
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        Ran(text, "read-within-after", ["child status 1", "after 2 120 121"], error: "error: call-timeout at program.kz:33\n", grants: ["raw", "native"]);
    }

    /// <summary> S10: <c>Outer</c> opens a FIFO, a call on the pool of threads for blocking calls that ends once a writer opens it, and its
    /// child <c>Peer</c> opens another one, whose writer comes 0.1 seconds before. <c>Busy</c> holds the one thread for 0.6 seconds, past
    /// both ends, so that the scheduler takes both at one look, in the order they came: <c>Peer</c> runs first and throws, and its crash
    /// escalates (U25) before <c>Outer</c> goes on: the fall gives that job back and closes the descriptor the opening gave, as it closes one
    /// whose job ends after the fall (issue K661), so that the count of the process's open descriptors, which the system
    /// lists in <c>/proc/self/fd</c>, is the same once the crash is over as before it. A fall that left the job would leave one more.
    /// <c>Reader</c>'s opening of a file makes the pool before the first count.
    /// </summary>
    private const string Drained = """
        string Text(Bytes bytes) {
            text = string.FromUtf8(bytes) else {
                InvalidUtf8 => "?"
            }

            return text
        }

        actor Peer {
            pub void Go() {
                f = File.Open("park-file-drained-first") else {
                    IoError e => return
                }

                f.Close() else {
                    IoError e => return
                }

                throw "boom"
            }
        }

        actor Busy {
            pub void Hold(duration time) {
                start = instant.Now
                while start.Elapsed < time {
                }
            }
        }

        actor Napper {
            pub int Outer(Busy busy) {
                peer = spawn Peer() on crash escalate
                send peer.Go()
                send busy.Hold(600ms)
                f = File.Open("park-file-drained") else {
                    IoError e => return -1
                }

                f.Close() else {
                    IoError e => return -2
                }

                return 1
            }
        }

        actor Caller(Napper N, Busy B) {
            pub void Go() {
                print(N.Outer(B))
            }

            pub string Done() => "done"
        }

        actor Reader {
            pub string Read() {
                bytes = File.ReadAll("park-file-drained.txt") else {
                    IoError e => return "read {e.Kind}"
                }

                return Text(bytes)
            }
        }

        void | IoError | ExitError Main() {
            k = File.Create("park-file-drained.txt")
            k.Write("k".Bytes)
            k.Close()
            Command.New("mkfifo").Arg("park-file-drained-first").Arg("park-file-drained").Status()
            reader = spawn Reader()
            print(reader.Read())
            before = Directory.List("/proc/self/fd").Count
            writer = Command.New("sh").Arg("-c").Arg("sleep 0.1; : > park-file-drained-first; sleep 0.1; : 1<> park-file-drained").Spawn()
            c = spawn Caller(spawn Napper(), spawn Busy()) on crash (e) {
                match e.Reason {
                    RuntimeError r => print(r.Kind)
                }

                restart
            }

            send c.Go()
            print(c.Done())
            writer.Wait()
            print(Directory.List("/proc/self/fd").Count - before)
            File.Delete("park-file-drained-first")
            File.Delete("park-file-drained")
            File.Delete("park-file-drained.txt")
        }

        Main() else {
            IoError e => print(e)
            ExitError e => print(e)
        }
        """;

    [Fact]
    public void A_fall_over_a_job_whose_end_the_scheduler_took_gives_the_job_back_at_the_fall()
    {
        // S10: the program `Drained`, on one thread, prints its text, the crash's kind, `done` and no descriptor more after
        // the crash than before it, under this machine's runtime and the fenced one, the log line of the crash left out (E3). No fact
        // the program reads tells its fall over a job whose end the scheduler took from one over a job still running, whose descriptor
        // the drain closes as the fall closes the taken one's. On a runtime whose fall over a job whose end it did not take ends the
        // program with 71, the program prints the same only where its fall met a job whose end was taken; the same program whose writer
        // opens the FIFO a second in, after the fall, ends with 71, so that the edit stands in the branch of a job still running. Each writer
        // opens that FIFO to read and write, which waits for nobody: where the process has ended by then, an opening to write alone would
        // hold the output of the run without end. The runs rest on a margin of time that no rule fixes, so that the program is no case of
        // the corpus: both openings end within the 0.6 seconds that `Busy` holds the thread, the writer's of the second one 0.2 seconds in,
        // and a loaded machine that misses it ends the run on the edited runtime with 71. The program starts `mkfifo` and `sh` and counts
        // the entries of `/proc/self/fd`, all of Linux, so that it runs on Linux alone
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, ""), (ListTests.Fenced, "-fenced") })
        {
            var compilation = Compile(Drained, runtime);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ran = Toolchain.Run(toolchain.Build(compilation.Program, "park-file-drained" + suffix), null, "1");
            Assert.Equal(["k", "CalleeCrashed", "done", "0"], ran.Output);
            Assert.Equal((0, ""), (ran.Code, RunTests.LeftOut(ran.Error, ["S10", "U20"])));
        }

        var text = Drained;
        var running = ListTests.Edited(("runtime/common/runtime.kz", "            int fd = sys.JobFile(job)\n            if *Ptr<long>(waited) == 0 {\n",
            "            int fd = sys.JobFile(job)\n            if *Ptr<long>(waited) == 0 {\n                sys.Exit(71)\n"));
        var taken = Compile(text, running);
        Assert.True(taken.Program is not null, string.Join("; ", taken.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(taken.Program, "park-file-drained-taken"), "0", "1");
        Assert.Equal(["k", "CalleeCrashed", "done", "0"], run.Output);
        Assert.Equal(0, run.Code);

        var late = Compile(text.Replace("sleep 0.1; : 1<> park-file-drained\"", "sleep 1; : 1<> park-file-drained\"", StringComparison.Ordinal), running);
        Assert.True(late.Program is not null, string.Join("; ", late.Diagnostics.Sorted));
        Assert.Equal(71, Toolchain.Run(toolchain.Build(late.Program, "park-file-drained-running"), "0", "1").Code);
    }

    /// <summary>The runtime whose opening of the descriptor of a child's process, in `RunCommand` and in `WaitSpawned`, fails with
    /// the error number <paramref name="number"/> and makes no call.</summary>
    private static CheckedRuntime DescriptorRefused(int number) => ListTests.Edited(
        ("runtime/linux/linux.kz", "            process = int(syscall(434, long(pid), long(0)))\n", $"            *__errno_location() = {number}\n            process = -1\n"),
        ("runtime/linux/linux.kz", "            process = int(syscall(434, long(state[0]), long(0)))\n", $"            *__errno_location() = {number}\n            process = -1\n"));

    [Fact]
    public void A_wait_with_no_bound_whose_descriptor_the_system_refuses_is_a_job_on_the_pool_and_another_failure_ends_it()
    {
        // S10, section 12: on a runtime whose descriptor of a child's process fails with `ENOSYS` (38), as a kernel before Linux 5.3
        // refuses it, the cases `park-command-status` and `park-spawn-wait` print as their headers say, on one thread, the wait for the
        // child a job on the pool of threads for blocking calls while that thread runs `Ticker` and the top-level code writes the FIFO; a
        // wait in `waitpid` on that thread would wait without end and meet the limit of a run. On one whose descriptor fails with `EMFILE`
        // (24), a wait with no bound ends with that failure, `Status()`'s and `Wait()`'s, as one with a bound does (S20). A build for
        // Windows makes no `Command`'s calls (S11), and the cases stand among those it leaves out
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        var refused = DescriptorRefused(38);
        foreach (var name in new[] { "park-command-status", "park-spawn-wait" })
        {
            var text = File.ReadAllText(Path.Combine(CorpusTests.Root, "corpus", "system", name + ".kz"));
            var compilation = Compile(text, refused);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var run = Toolchain.Run(toolchain.Build(compilation.Program, name + "-refused"), "0", "1");
            Assert.Equal(["tick", "ended"], run.Output);
            Assert.Equal((0, ""), (run.Code, run.Error));
        }

        const string failing = """
            void | IoError | ExitError Ran() {
                Command.New("true").Status()
            }

            void | IoError | ExitError Waited() {
                child = Command.New("true").Spawn()
                child.Wait()
            }

            Ran() else {
                IoError e => print("ran {e.Kind} {e.Code}")
                ExitError e => print("ran {e}")
            }

            Waited() else {
                IoError e => print("waited {e.Kind} {e.Code}")
                ExitError e => print("waited {e}")
            }

            print("done")
            """;
        var failed = Compile(failing, DescriptorRefused(24));
        Assert.True(failed.Program is not null, string.Join("; ", failed.Diagnostics.Sorted));
        var ended = Toolchain.Run(toolchain.Build(failed.Program, "descriptor-failed"));
        Assert.Equal(["ran Other 24", "waited Other 24", "done"], ended.Output);
        Assert.Equal((0, ""), (ended.Code, ended.Error));
    }

    [Fact]
    public void An_actors_read_of_standard_input_runs_on_the_pool_while_the_one_thread_runs_another_actor()
    {
        // S10, S22: a read of standard input inside a message runs on the pool of threads for blocking calls
        // while its actor parks, so that `Ticker` answers at once while the pipe's writer waits a second before its byte, and `print`
        // writes on the thread that runs every actor. A runtime that made the read on that thread would answer the call of `Tick` only
        // after the byte came, past the bound of 500 milliseconds the program reads on its clock. No case can give a program an input
        // that comes late, so a test of the suite runs it behind the shell's pipe. A build for Windows is held to build and not run, as
        // `StdinTests.Ran` holds a test whose input only the shell of Linux makes (S11, S22)
        const string text = """
            string Text(Bytes bytes) {
                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => "?"
                }

                return text
            }

            actor Ticker {
                pub string Tick() => "tick"
            }

            actor Reader {
                mut string got = ""

                pub void Read() {
                    mut buffer = Bytes()
                    match Stdin.Read(mut buffer, 1) {
                        int n => got = "read {Text(buffer)}"
                        IoError e => got = "read {e.Kind}"
                    }
                }

                pub string Got() => got
            }

            start = instant.Now
            r = spawn Reader()
            t = spawn Ticker()
            send r.Read()
            print("{t.Tick()} {instant.Now - start < 500ms}")
            print(r.Got())
            """;
        if (Builder.HostTarget == Target.Windows)
        {
            var built = Compile(text, toolchain.Runtime);
            Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
            return;
        }

        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, ""), (ListTests.Fenced, "-fenced") })
        {
            var compilation = Compile(text, runtime);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var executable = toolchain.Build(compilation.Program, "park-stdin" + suffix);
            var (code, output, error) = Processes.Capture("/bin/sh", ["-c", "(sleep 1; printf x) | \"$0\"", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
            Assert.Equal(["tick true", "read x"], Toolchain.Lines(output));
            Assert.Equal((0, ""), (code, error));
        }
    }

    [Fact]
    public void A_write_after_a_write_a_deadline_cut_lands_after_it()
    {
        // S10, U38 (issue 39): a write on the pool of threads for blocking calls that a deadline cut writes on, and a write on the
        // same descriptor after it waits for its end, so that the two land in the order they were made. No program makes a call on a
        // file after a cut call on it (the block of an `attempt` takes no file, U47, and a cut anywhere else ends its statement's
        // code), so a runtime whose `print` writes through `WriteFile` makes the writes on standard output, a pipe whose reader waits
        // for the file `ready`, which the program creates right before the block, and a second after it: the top-level code fills the
        // pipe to 10 bytes short of its capacity, which it reads by `fcntl`'s `F_GETPIPE_SZ` (1032) and prints last, 64 KiB as a rule
        // and 8 KiB where the pipe buffers of the account pass `/proc/sys/fs/pipe-user-pages-soft`, where a fill to 64 KiB waited for
        // the reader and the block's write was not cut (issue K807), the line of 4095 bytes printed in the block of an `attempt` under
        // `within 50ms` waits on the pool for a slot of its own and is cut, and the top-level code's line of 9 bytes after it, which
        // the pipe's last page holds at once, waits for the cut write's end. A write that did not wait would land first. The reader's
        // second runs from the file, not from the program's start, which the load of the whole suite delayed past a second once, so
        // that the pipe was drained before the block and its write was not cut (issue K785)
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        const string text = """
            extern "C" {
                int fcntl(int fd, int command, ...)
            }

            // the capacity of standard output, a pipe, by `F_GETPIPE_SZ` (1032)
            int Room() {
                mut size = 0
                raw {
                    size = fcntl(1, 1032)
                }

                return size
            }

            string Line(int count, int b) {
                mut bytes = Bytes()
                while bytes.Count < count {
                    bytes.Add(byte(b))
                }

                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => "?"
                }

                return text
            }

            void | IoError Ready() {
                ready = File.Create("ready")
                ready.Close()
            }

            room = Room()
            print(Line(room - 11, 120))
            Ready() else {
                IoError e => print(e)
            }

            v = attempt {
                within 50ms {
                    print(Line(4095, 65))
                }

                return 0
            } else {
                Crashed c => -1
            }

            print("BBBBB {v}")
            print("room {room}")
            """;
        var through = ListTests.Edited(
            ("runtime/common/runtime.kz", "written = StreamSoon(fd, buffer + done, total - done)", "written = sys.WriteFile(fd, buffer + done, total - done)"),
            ("runtime/common/runtime.kz", "written = sys.WriteWaiting(fd, buffer + done, total - done)", "written = sys.WriteFile(fd, buffer + done, total - done)"));
        var compilation = Compile(text, through, ["raw", "native"]);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "write-after-cut");
        var (code, output, _) = Processes.Capture("/bin/sh", ["-c", "\"$0\" | { n=0; while [ ! -e ready ] && [ $n -lt 500 ]; do sleep 0.01; n=$((n+1)); done; sleep 1; cat; }", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        Assert.Equal(0, code);
        var lines = Toolchain.Lines(output);
        var room = lines.Count == 4 && lines[3].StartsWith("room ", StringComparison.Ordinal) ? int.Parse(lines[3]["room ".Length..], System.Globalization.CultureInfo.InvariantCulture) : 0;
        Assert.True(room >= 8192, $"no capacity of standard output in {lines.Count} lines");
        Assert.Equal([new string('x', room - 11), new string('A', 4095), "BBBBB -1", $"room {room}"], lines);
    }

    [Fact]
    public void A_lookup_of_a_name_that_outlasts_the_deadline_ends_at_it()
    {
        // S9, S10, U38 (issue K750): the lookup of a name runs on the pool of threads for blocking calls (`Lookup`), so that the
        // deadline of a `within` block ends its wait. A runtime whose lookup sleeps 20 seconds first: `Connect` to a name under `within
        // 100ms` raises `call-timeout` at its line once the deadline passed, the lookup running on in the pool's thread. A lookup made
        // on the calling thread would hold the run to its 20 seconds, twice what the test allows (issue K902). On Windows the lookup is
        // a job on the pool too (S11), which sleeps by `SleepEx`
        const string text = """
            void | IoError Main() {
                print("looking")
                within 100ms {
                    TcpStream.Connect("localhost:1")
                    print("not reached")
                }
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        const string lookup = "int looked = getaddrinfo(text, null, Ptr<void>(held + 64), Ptr<void>(held + 112))";
        const string looked = "int looked = getaddrinfo(text, null, page + 2304, page + 2352)";
        (string, string, string)[] sleeps = [("runtime/windows/windows.kz", looked, "SleepEx(20000, 0)\n        " + looked)];
        var windows = Compile(text, ListTests.EditedFor(Target.Windows, sleeps)); // the edit of Windows's runtime, built on every system
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var slow = Builder.HostTarget == Target.Windows
            ? ListTests.Edited(sleeps)
            : ListTests.Edited(("runtime/linux/linux.kz", lookup, "poll(null, ulong(0), 20000)\n        " + lookup));
        var compilation = Compile(text, slow);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "lookup-within");
        var clock = Stopwatch.StartNew();
        var run = Toolchain.Run(executable);
        clock.Stop();
        Assert.Equal(["looking"], run.Output);
        Assert.Equal((1, "error: call-timeout at program.kz:4\n"), (run.Code, run.Error));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"the run took {clock.Elapsed}");
    }

    [Fact]
    public void The_list_of_a_lookup_is_given_back_before_a_connection_to_its_addresses_waits()
    {
        // S9 (issue K856): the list `getaddrinfo` gave is memory of the C library, which no heap of the code that connects holds, so a fall of
        // that code while a connection waits left it allocated. The runtime copies the addresses into that heap and gives the list back
        // before it tries the first one, on both systems: read in the IR of each, where the address of a literal is the first of the two
        // places that call `Attempt`
        const string connect = "s = TcpStream.Connect(\"localhost:1\") else {\n    IoError => return\n}\n\ns.Close() else {\n    IoError => return\n}\n";
        foreach (var target in new[] { Target.Linux, Target.Windows })
        {
            var compilation = Compile(connect, Builder.CheckRuntime(target));
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
            var each = SysBody(ir, "EachAddress");
            const string tried = "@\"rt.sys.Attempt."; // the name of a function of one file ends in its line
            var copied = each.IndexOf("@\"rt.sys.AddressesCopied.", StringComparison.Ordinal);
            Assert.Equal(3, each.Split(tried).Length);
            Assert.InRange(copied, each.IndexOf(tried, StringComparison.Ordinal), each.LastIndexOf(tried, StringComparison.Ordinal));
            Assert.DoesNotContain("@freeaddrinfo(", each, StringComparison.Ordinal);
            Assert.Contains("@freeaddrinfo(", SysBody(ir, "AddressesCopied"), StringComparison.Ordinal);
        }

        // and in a run on Linux, whose runtime writes a line where it gives the list back: `Napper` connects by name to a listener whose
        // queue of connections that wait is full and falls while it waits, by the crash of its child (U25), as in `system/connect-crash.kz`
        const string text = """
            actor Child {
                pub void Boom() {
                    Environment.Sleep(300ms)
                    print("connect waits")
                    throw "boom"
                }
            }

            actor Napper {
                pub int Outer(int port) {
                    child = spawn Child() on crash escalate
                    send child.Boom()
                    stream = TcpStream.Connect("localhost:{port}") else {
                        IoError e => return -1
                    }

                    stream.Close() else {
                        IoError e => return -2
                    }

                    return 1
                }
            }

            actor Caller(Napper N) {
                pub void Go(int port) {
                    print(N.Outer(port))
                }

                pub string Done() => "done"
            }

            void | IoError Main() {
                listener = TcpListener.Bind("127.0.0.1:0")
                mut held = List<TcpStream>()
                mut full = false
                while !full && held.Count < 1000 {
                    match TcpStream.Connect("127.0.0.1:{listener.Port}", 100ms) {
                        TcpStream s => held.Add(s)
                        IoError e => full = true
                    }
                }

                napper = spawn Napper()
                c = spawn Caller(napper) on crash (e) {
                    match e.Reason {
                        RuntimeError r => print(r.Kind)
                    }

                    restart
                }

                send c.Go(listener.Port)
                print(c.Done())
            }

            Main() else {
                IoError e => print(e)
            }

            """;
        if (Builder.HostTarget == Target.Windows)
        {
            return;
        }

        const string back = "        freeaddrinfo(Ptr<void>(list))\n";
        var telling = ListTests.Edited(("runtime/linux/linux.kz", back, back + "        string line = \"list given back\\n\"\n        Write(1, line.Pointer, 16)\n"));
        var program = Compile(text, telling);
        Assert.True(program.Program is not null, string.Join("; ", program.Diagnostics.Sorted));
        string[] printed = ["list given back", "connect waits", "CalleeCrashed", "done"];
        var run = Toolchain.Run(toolchain.Build(program.Program, "lookup-list-fall"));
        Assert.True(printed.SequenceEqual(run.Output), $"exit {run.Code}: {string.Join(" | ", run.Output)}; {run.Error}");
        Assert.Equal(0, run.Code);
    }

    [Fact]
    public void A_call_on_a_file_that_outlasts_the_deadline_ends_at_it_in_a_build_for_windows()
    {
        // S10, S11, U38: in a build for Windows an opening, a read and a write of a file under a `within` block are jobs of the pool of
        // threads for blocking calls, as on Linux, so that the deadline ends their wait. A runtime whose pool's thread sleeps 20 seconds
        // before each call it makes (`JobMade`): each call under `within 100ms` raises `call-timeout` at its line once the deadline
        // passed, the call running on in the pool's thread, while the calls before the block, which the top-level code makes on its own
        // thread with nothing else to run, sleep none. A call made on the calling thread would hold the run to its 20 seconds, twice
        // what the test allows, since a run on a hosted runner took 2.48 s where it allowed 2 (issue K902). Built on every system against
        // that runtime, and run on Windows alone, whose runtime it is
        (string, string, string)[] sleeps = [("runtime/windows/windows.kz", "    mut long result = -87\n    raw {\n        long kind = *Ptr<long>(job + 8)\n",
            "    mut long result = -87\n    raw {\n        SleepEx(20000, 0)\n        long kind = *Ptr<long>(job + 8)\n")];
        var slow = ListTests.EditedFor(Target.Windows, sleeps);
        (string Text, int Line)[] programs =
        [
            ("void | IoError Main() {\n    File.WriteAll(\"cut.txt\", \"x\".Bytes)\n    print(\"calling\")\n    within 100ms {\n        File.Open(\"cut.txt\")\n        print(\"not reached\")\n    }\n}\n", 5),
            ("void | IoError Main() {\n    File.WriteAll(\"cut.txt\", \"x\".Bytes)\n    f = File.Open(\"cut.txt\")\n    print(\"calling\")\n    within 100ms {\n        mut into = Bytes()\n        f.Read(mut into, 1)\n        print(\"not reached\")\n    }\n}\n", 7),
            ("void | IoError Main() {\n    f = File.Create(\"cut.txt\")\n    print(\"calling\")\n    within 100ms {\n        f.Write(\"x\".Bytes)\n        print(\"not reached\")\n    }\n}\n", 5),
        ];
        foreach (var (main, line) in programs)
        {
            var text = main + "\nMain() else {\n    IoError e => print(e)\n}\n";
            var compilation = Compile(text, slow);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            if (Builder.HostTarget != Target.Windows)
            {
                continue;
            }

            var executable = toolchain.Build(compilation.Program, $"file-within-{line}-{text.Length}");
            var clock = Stopwatch.StartNew();
            var run = Toolchain.Run(executable);
            clock.Stop();
            Assert.Equal(["calling"], run.Output);
            Assert.Equal((1, $"error: call-timeout at program.kz:{line}\n"), (run.Code, run.Error));
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"the run took {clock.Elapsed}");
        }
    }

    [Fact]
    public void A_write_a_deadline_cut_lands_in_its_own_file_and_not_in_one_made_after_its_code_ended()
    {
        // S10, U38 (issue K772): a write on the pool of threads for blocking calls that a deadline cut runs on after the code that made
        // it ended, and a descriptor that code held is let go of while the write runs or waits in the pool, the handle staying open to
        // the write's end (`CutDropped`, `JobEnded`), so that the write lands in its own file and in no file made after it, whose handle
        // could take the number. A runtime whose pool's thread sleeps a second before each call it makes (`JobRun` on Linux, `JobMade`
        // on Windows): the file made in the block of an `attempt` is written under `within 100ms`, the cut ends the block's child, and
        // the top-level code makes another file and holds it open past the write's end, both files read after it. The crash a cut raises
        // closes the files of the code it ends before the answer (`std.HandlesShut`; S5, issue K799), a file a cut call still uses among
        // them, whose descriptor closes at that call's end, which the answer does not wait for, so that the write's file is let go of
        // while the write runs, and the case holds the close that waits. Built on every system against each runtime, and run on the
        // host's, on one thread, where the write of a file goes to the pool: a worker thread makes it itself, and no deadline cuts it
        // (section 12, issue K1047)
        const string text = """
            string Text(string path) {
                bytes = File.ReadAll(path) else {
                    IoError e => return "{e.Kind}"
                }

                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => "?"
                }

                return text
            }

            void | IoError Late() {
                f = File.Create("own.txt")
                within 100ms {
                    f.Write("late".Bytes)
                }
            }

            void | IoError Other() {
                g = File.Create("other.txt")
                g.Write("other".Bytes)
                Environment.Sleep(2s)
                g.Close()
            }

            v = attempt {
                Late() else {
                    IoError e => print(e)
                }

                return 0
            } else {
                Crashed c => -1
            }

            Other() else {
                IoError e => print(e)
            }

            print("cut {v}")
            print("own {Text("own.txt")}")
            print("other {Text("other.txt")}")
            """;
        (Target, (string, string, string)[])[] slow =
        [
            (Target.Linux, [("runtime/linux/linux.kz", "void JobRun(byte* job) {\n    mut long result = -22\n    raw {\n",
                "void JobRun(byte* job) {\n    mut long result = -22\n    raw {\n        poll(null, 0, 1000)\n")]),
            (Target.Windows, [("runtime/windows/windows.kz", "    mut long result = -87\n    raw {\n        long kind = *Ptr<long>(job + 8)\n",
                "    mut long result = -87\n    raw {\n        SleepEx(1000, 0)\n        long kind = *Ptr<long>(job + 8)\n")]),
        ];
        foreach (var (target, edits) in slow)
        {
            var compilation = Compile(text, ListTests.EditedFor(target, edits));
            Assert.True(compilation.Program is not null, $"{target}: " + string.Join("; ", compilation.Diagnostics.Sorted));
            if (Builder.HostTarget != target)
            {
                continue;
            }

            var run = Toolchain.Run(toolchain.Build(compilation.Program, "file-cut-own"), "0", "1");
            Assert.Equal(["cut -1", "own late", "other other"], run.Output);
            Assert.Equal(0, run.Code);
        }
    }

    [Fact]
    public void A_write_after_a_write_a_deadline_cut_lands_after_it_in_a_build_for_windows()
    {
        // S10, S11, U38: in a build for Windows a write on the pool of threads for blocking calls that a deadline cut writes on, and a
        // write on the same handle after it waits for its end (`Behind`), so that the two land in the order they were made, as on Linux.
        // A runtime whose `print` writes through `WriteHandle` and whose write of bytes that start with an `A` sleeps a second first: the
        // line printed in the block of an `attempt` under `within 50ms` waits on the pool and is cut, and the top-level code's line after
        // it, which its own thread would write at once, waits on the pool for the cut write's end (`CutBefore`). A write that did not
        // wait would land first, or alone where the process ended before the cut write. The cut ends the block's child, whose crash the
        // `attempt` holds and writes as the one `Error` line of a crash on standard error, `print-failed` at the line of the cut `print`,
        // whose write gave `DeadlineCut()`, in P7's layout with the span of P8 (U50, U24; `Logged` in `runtime/common/`), as a build for
        // Linux writes it, and nothing else stands there. Built on every system against that runtime, and run on Windows alone, whose
        // runtime it is
        const string text = """
            string Line(int count, int b) {
                mut bytes = Bytes()
                while bytes.Count < count {
                    bytes.Add(byte(b))
                }

                text = string.FromUtf8(bytes) else {
                    InvalidUtf8 => "?"
                }

                return text
            }

            v = attempt {
                within 50ms {
                    print(Line(4095, 65))
                }

                return 0
            } else {
                Crashed c => -1
            }

            print("BBBBB {v}")
            """;
        const string write = "                int made = WriteFile(HandleOf(fd), bytes + done, uint(chunk), &written, null)\n";
        (string, string, string)[] edits =
        [
            ("runtime/common/runtime.kz", "written = StreamSoon(fd, buffer + done, total - done)", "written = sys.WriteHandle(fd, buffer + done, total - done)"),
            ("runtime/common/runtime.kz", "written = sys.WriteWaiting(fd, buffer + done, total - done)", "written = sys.WriteHandle(fd, buffer + done, total - done)"),
            ("runtime/windows/windows.kz", write, "            if bytes[done] == 65 {\n                SleepEx(1000, 0)\n            }\n\n" + write),
        ];
        var compilation = Compile(text, ListTests.EditedFor(Target.Windows, edits));
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget != Target.Windows)
        {
            return;
        }

        var run = Toolchain.Run(toolchain.Build(compilation.Program, "write-after-cut-windows"));
        Assert.Equal([new string('A', 4095), "BBBBB -1"], run.Output);
        var (crashes, rest) = ActorTests.Logged(run.Error);
        Assert.Equal(["attempt#1 crashed: print-failed at program.kz:16"], crashes);
        Assert.Equal((0, ""), (run.Code, rest));
    }

    [Fact]
    public void The_file_of_a_WriteAll_whose_code_crashed_is_closed_at_the_end_of_its_write_in_a_build_for_windows()
    {
        // S10, U25 (issues K808 and K858): the crash of a child of `Napper` escalates while `Outer`'s `File.WriteAll` waits on the pool of
        // threads for blocking calls, and the fall closes the handle that call opened, which no `File` holds, at the end of the write the
        // pool still makes, as `system/write-all-crash.kz` holds on Linux through a FIFO. `File.WriteAll` empties what it opens
        // (`OpenedTo`), which a named pipe refused under Wine 9 (6; not tried on Windows), so a runtime whose write of bytes that start
        // with an `A` sleeps a second first stands for the FIFO. While it sleeps the process has that handle more than before, and after it none, counted again while there
        // are more, 100 ms apart, at most 100 times; `First`'s read of a file before the count makes the pool's threads. Built on every
        // system against that runtime, and run on Windows alone, whose runtime it is. With the closes of `std.HandlesShut` and
        // `std.HandlesClosed` taken out, it counts one handle more after the write (seen under Wine)
        const string text = """
            extern "C" {
                int GetHandleInformation(byte* handle, uint* information)
            }

            actor Child {
                pub void Boom() {
                    Environment.Sleep(300ms)
                    throw "boom"
                }
            }

            actor Napper {
                pub void Outer() {
                    child = spawn Child() on crash escalate
                    send child.Boom()
                    File.WriteAll("written.txt", "A".Bytes) else {
                        IoError e => print(e)
                    }

                    print("not reached")
                }

                pub int First() {
                    bytes = File.ReadAll("first.txt") else {
                        IoError => return -1
                    }

                    return bytes.Count
                }
            }

            // the handles the process holds open: each is a multiple of 4, given from the lowest free one on
            int Count() {
                mut count = 0
                raw {
                    mut uint information = 0
                    for i in 1..4096 {
                        if GetHandleInformation(Ptr<byte>(long(i) * 4), &information) != 0 {
                            count = count + 1
                        }
                    }
                }

                return count
            }

            int Settled(int earlier) {
                mut more = Count() - earlier
                mut tries = 0
                while more > 0 && tries < 100 {
                    Environment.Sleep(100ms)
                    more = Count() - earlier
                    tries = tries + 1
                }

                return more
            }

            File.WriteAll("first.txt", "k".Bytes) else {
                IoError e => print(e)
            }
            napper = spawn Napper() on crash restart
            print(napper.First())
            before = Count()
            send napper.Outer()
            print(napper.First())
            print("write running, more handles: {Count() - before > 0}")
            print("write ended, more handles: {Settled(before) > 0}")
            """;
        const string write = "        mut long wrote = 0\n        raw {\n"; // before the two ways a file is written, at the place the runtime keeps and at the system's
        var slow = ListTests.EditedFor(Target.Windows, [("runtime/windows/windows.kz", write, write + "            if bytes[done] == 65 {\n                SleepEx(1000, 0)\n            }\n\n")]);
        var compilation = Compile(text, slow, ["raw", "native"]);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget != Target.Windows)
        {
            return;
        }

        var executable = toolchain.Build(compilation.Program, "write-all-crash-windows");
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_THREADS"] = "1" });
        Assert.Equal(["1", "1", "write running, more handles: true", "write ended, more handles: false"], Toolchain.Lines(output));
        var (crashes, rest) = ActorTests.Logged(error);
        Assert.Equal(["Napper#1 crashed: thrown \"boom\" at program.kz:8"], crashes);
        Assert.Equal((0, ""), (code, rest));
    }

    private const string Rounds = """
        void | IoError Rounds() {
            File.WriteAll("probe.txt", "x".Bytes)
            Directory.Create("probe")
            mut last = File.Open("probe.txt")
            mut round = 0
            while round < 200 {
                round = round + 1
                f = File.Open("probe.txt")
                last = f
                File.WriteAll("probe.txt", File.ReadAll("probe.txt"))
                Directory.List("probe")
            }

            last.Close()
            print(round)
            File.Delete("probe.txt")
            Directory.Delete("probe")
        }

        Rounds() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_file_closes_when_the_last_value_that_holds_it_lets_go_of_it()
    {
        // 200 opens of a file, each copied into a variable that lets go of the one before, and of the files and the directory the
        // whole-file calls and the list open for themselves, under 32 descriptors
        Ran(Rounds, "file-rounds", ["200"], setup: "ulimit -n 32");

        // the positive control: the same files, all of them held, use up the descriptors, `EMFILE` (24), a number Rust gives no kind
        var held = Rounds.Replace("    mut round = 0\n", "    mut all = List<File>()\n    mut round = 0\n", StringComparison.Ordinal)
            .Replace("        last = f\n", "        all.Add(f)\n", StringComparison.Ordinal);
        Ran(held, "file-rounds-held", ["other (os error 24): probe.txt"], setup: "ulimit -n 32");
    }

    internal const string Ends = """
        class A(File H, A? Inner)
        class P(A First, A Second)
        data Node(File H, Node? Next)
        class Nodes(Node First, Node Second)
        class Holder(List<A> Items)
        data Pair(File H, A X)
        class Pairs(Pair One, Pair Two)
        class Limit(A X, File H)
        data Box(() => bool F, Box? Next)
        class Lists(List<Pair> One, List<Pair> Two)
        class Tables(Map<string, Pair> One, Map<string, Pair> Two)
        data Fns(() => bool F, () => bool G, Fns? Next)
        data Branch(File H, List<Branch> Kids)
        data Grove(Map<int, Grove> Kids, File H)
        data Hooks(List<() => bool> Fs)

        () => bool Make(A x, A y) => () => x.Inner == null && y.Inner == null

        () => bool Keep(Pair p) => () => p.X.Inner == null

        () => bool Hook(Pair p, () => bool g) => () => p.X.Inner == null && g()

        Map<string, Pair> Table(Pair p) {
            mut m = Map<string, Pair>()
            m["p"] = p
            return m
        }

        Lists | IoError Both() {
            l = [Pair(File.Create("1.txt"), A(File.Create("2.txt"), null))]
            return Lists(l, l)
        }

        void EndP(P p) {}
        void EndNodes(Nodes n) {}
        void EndHolder(Holder h) {}
        void EndList(List<A> l) {}
        void EndPairs(Pairs p) {}
        void EndLimit(Limit l) {}
        void EndBox(Box b) {}
        void EndLists(Lists l) {}
        void EndTables(Tables t) {}
        void EndFns(Fns f) {}
        void EndBranch(Branch b) {}
        void EndGrove(Grove g) {}
        void EndHooks(Hooks h) {}

        Map<int, Grove> | IoError Plot() {
            mut m = Map<int, Grove>()
            m[1] = Grove(Map<int, Grove>(), File.Create("1.txt"))
            return m
        }

        void | IoError Fields() {
            EndP(P(A(File.Create("1.txt"), A(File.Create("2.txt"), null)), A(File.Create("3.txt"), A(File.Create("4.txt"), null))))
        }

        void | IoError Blocks() {
            EndNodes(Nodes(Node(File.Create("1.txt"), Node(File.Create("2.txt"), null)), Node(File.Create("3.txt"), Node(File.Create("4.txt"), null))))
        }

        void | IoError Items() {
            EndHolder(Holder([A(File.Create("1.txt"), A(File.Create("2.txt"), null)), A(File.Create("3.txt"), null)]))
        }

        void | IoError Loose() {
            EndList([A(File.Create("1.txt"), A(File.Create("2.txt"), null)), A(File.Create("3.txt"), null)])
        }

        void | IoError Plain() {
            EndPairs(Pairs(Pair(File.Create("1.txt"), A(File.Create("2.txt"), null)), Pair(File.Create("3.txt"), A(File.Create("4.txt"), null))))
        }

        void | IoError Last() {
            EndLimit(Limit(A(File.Create("1.txt"), null), File.Create("2.txt")))
        }

        void | IoError Captures() {
            b = Box(Make(A(File.Create("1.txt"), A(File.Create("2.txt"), null)), A(File.Create("3.txt"), null)), null)
            EndBox(b)
        }

        void | IoError Containers() {
            EndLists(Lists([Pair(File.Create("1.txt"), A(File.Create("2.txt"), null)), Pair(File.Create("3.txt"), A(File.Create("4.txt"), null))], [Pair(File.Create("5.txt"), A(File.Create("6.txt"), null))]))
        }

        void | IoError Maps() {
            t = Tables(Table(Pair(File.Create("1.txt"), A(File.Create("2.txt"), null))), Table(Pair(File.Create("3.txt"), A(File.Create("4.txt"), null))))
            EndTables(t)
        }

        void | IoError Closures() {
            f = Fns(Keep(Pair(File.Create("1.txt"), A(File.Create("2.txt"), null))), Keep(Pair(File.Create("3.txt"), A(File.Create("4.txt"), null))), null)
            EndFns(f)
        }

        void | IoError Twice() {
            EndLists(Both())
        }

        void | IoError Branches() {
            EndBranch(Branch(File.Create("1.txt"), [Branch(File.Create("2.txt"), [Branch(File.Create("3.txt"), [])]), Branch(File.Create("4.txt"), [Branch(File.Create("5.txt"), [])])]))
        }

        void | IoError Groves() {
            EndGrove(Grove(Plot(), File.Create("2.txt")))
        }

        void | IoError Hooked() {
            h = Hooks([Hook(Pair(File.Create("1.txt"), A(File.Create("2.txt"), null)), () => true), Hook(Pair(File.Create("3.txt"), A(File.Create("4.txt"), null)), () => true)])
            EndHooks(h)
        }

        void | IoError All() {
            Fields()
            Blocks()
            Items()
            Loose()
            Plain()
            Last()
            Captures()
            Containers()
            Maps()
            Closures()
            Twice()
            Branches()
            Groves()
            Hooked()
        }

        All() else {
            IoError e => print(e)
        }

        """;

    /// <summary>The descriptors <see cref="Ends"/> closes on the runtime of <see cref="Closing"/>, a line for each, in R1's order.</summary>
    internal static readonly string[] EndsPrint = ["3", "4", "5", "6", "3", "4", "5", "6", "3", "4", "5", "3", "4", "5", "3", "5", "4", "6", "4", "3", "3", "4", "5", "3", "5", "7", "4", "6", "8", "3", "5", "4", "6", "3", "5", "4", "6", "3", "4", "3", "4", "6", "5", "7", "4", "3", "5", "3", "4", "6"];

    /// <summary>The edit of Linux's runtime that writes the descriptor of each file it closes, at the start of the <c>raw</c> block of `CloseFile`.</summary>
    internal static readonly (string Path, string Old, string New) Closing = ("runtime/linux/linux.kz", "    Mark(fd, 0)\n    if CutDropped(fd) {\n        return 0\n    }\n\n    mut long result = 0\n    raw {\n", "    Mark(fd, 0)\n    if CutDropped(fd) {\n        return 0\n    }\n\n    mut long result = 0\n    raw {\n        mut byte mark = byte(fd + 48)\n        Write(1, &mark, 1)\n        mark = byte(10)\n        Write(1, &mark, 1)\n");

    private const string Entries = """
        class A(File H, A? Inner)
        class Table(Map<string, A> M)

        Map<string, A> Fill(A a, A b, A c, A d) {
            mut m = Map<string, A>()
            m["3"] = a
            m["4"] = b
            m["5"] = c
            m["6"] = d
            return m
        }

        void | IoError Run() {
            t = Table(Fill(A(File.Create("1.txt"), null), A(File.Create("2.txt"), null), A(File.Create("3.txt"), null), A(File.Create("4.txt"), null)))
            for k, v in t.M {
                if v.Inner == null {
                    print(k)
                }
            }
        }

        Run() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void Values_of_one_type_end_in_the_order_of_the_fields_that_held_them_each_one_s_nested_values_before_the_next_field_s()
    {
        // R1 and section 4: values of one type that one release frees end in the fields' order, depth-first, and
        // what a field holds that ends at once ends in the fields' order before them. A handle shows the order where it closes: this
        // runtime writes the descriptor of each file it closes, and each function's files are created in the order of the fields, so
        // their descriptors, from 3 up, count that order. An instance's fields, a block's, a list's items in a field and in an
        // argument, and a closure's captures in a block each end 3, 4, 5, 6 or 3, 4, 5, where the last value put on the work list ended
        // first before; two plain values' handles close before the instances they hold, each in the fields' order; and with fields `(a:
        // A, h: File)`, `h` closes before the handle `a` holds, which the section names as the difference from Rust's order. Two lists
        // in two fields, whose items each hold a handle and an instance, close the first list's handles, then the second's, and end the
        // first's instances, then the second's, as two maps and two closures in two fields do (R1, section 3), where the second's
        // handles closed first before; and one list in two fields of one instance ends once. The same runs on the fenced allocator,
        // which ends the process on a read of a freed block: a release that freed that list the first time its walk back to front met
        // it would read it again at the other field. A list of a chain, whose items hold a list of their own type, waits on a work list
        // as a block does (issue K824): its items' handles close when the list ends, in their order, and then the items' nested lists
        // end in the items' order, depth-first, `3, 4, 6, 5, 7`, where the release that called itself for each item closed them
        // depth-first, `3, 4, 5, 6, 7`; and a map of a chain in a field before a handle ends after that handle, `4, 3`, as a block in
        // that field does, where its entries' handles closed first, `3, 4`. A list of two closures whose captures can hold a function
        // value waits on the work list of closures (issue K829): their handles close when the drain reaches them, the last closure's
        // first, `5, 3`, then the instances they held end, `4, 6`, where the split release closed the first one's handle first, `3, 5,
        // 4, 6`. The text the edit searches for is the start of `CloseFile` as `runtime/linux/linux.kz` writes it, its lines `Mark(fd,
        // 0)` and `CutDropped(fd)` among it, and the write of the descriptor goes at the start of its `raw` block
        var closes = ListTests.Edited(Closing);
        Ran(Ends, "ends-in-order", EndsPrint, runtimes: [closes, ListTests.FencedWith([Closing])]);

        // a map's entries end in the map's order, the order a `for` over it gives, which no test may expect (M10): the keys a `for`
        // prints, each the descriptor of its value's file, are the descriptors closed after them, in the same order, where the
        // reverse of it closed them before
        if (Builder.HostTarget == Target.Windows)
        {
            HeldOnWindows(Compile(Entries, toolchain.Runtime));
            return;
        }

        var compilation = Compile(Entries, closes);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, "ends-in-map-order"));
        Assert.Equal((0, ""), (run.Code, run.Error));
        Assert.Equal(["3", "4", "5", "6"], run.Output.Take(4).Order());
        Assert.Equal(run.Output.Take(4), run.Output.Skip(4));
    }

    private const string Shared = """
        void | IoError Shared() {
            f = File.Create("shared.txt")
            g = f
            f.Close()
            File.Delete("shared.txt")
            g.Write("x".Bytes) else {
                IoError e => print(e.Code)
            }

            print("end")
        }

        Shared() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_copy_of_a_file_holds_the_one_file_so_a_close_through_one_closes_it_for_both()
    {
        Ran(Shared, "file-shared", ["9", "end"]); // `EBADF`, the error of a descriptor that is not open

        // the positive control: without the close the copy writes
        Ran(Shared.Replace("    f.Close()\n", "", StringComparison.Ordinal), "file-shared-open", ["end"]);
    }

    // ---- a close while a call is in flight (S5) -------------------------------------------------------------

    /// <summary>
    /// The program built for this machine and run with its runtime and with the fenced one, as <see cref="Ran"/> runs it, from IR in which
    /// the call on a handle that follows a call of <c>ArmClose</c> (<see cref="Armed"/>), once it is in flight (<c>enter.handle</c>), first
    /// meets a <c>Close</c> of that handle through another holder (<c>close.handle</c>), of a file where <c>ArmClose</c> was given 1 and of a
    /// socket where it was given 2, before it reads the descriptor: a close that races the call, held in one thread where it falls between
    /// the two. No program can make that race, since no handle reaches a second thread, a pointer to it being <c>counted-pointee</c> (R10).
    /// A <c>Close</c> there that gives anything but 0, the result of a close whose release a call in flight leaves to the last call out,
    /// ends the process with a trap. <paramref name="edit"/>, where it is given, changes that IR further before it is built.
    /// </summary>
    private void RanWithCloseInFlight(string text, string name, string[] lines, IReadOnlyCollection<string> grants, Func<string, string>? edit = null)
    {
        if (Builder.HostTarget == Target.Windows)
        {
            HeldOnWindows(Compile(text, toolchain.Runtime, grants));
            return;
        }

        const string Enter = "call i1 @\"enter.handle\"(";
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, ""), (ListTests.Fenced, "-fenced") })
        {
            var compilation = Compile(text, runtime, grants);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var ir = compilation.Program.Ir;
            Assert.Contains(Enter, ir, StringComparison.Ordinal);
            Assert.Contains("define internal i64 @\"close.handle\"(", ir, StringComparison.Ordinal); // a program with a `Close`
            Assert.DoesNotContain("@llvm.trap(", ir, StringComparison.Ordinal);
            var armed = System.Text.RegularExpressions.Regex.Matches(ir, "^(@\"s\\.[^\"]*\\.armed\") = internal global i32 0$", System.Text.RegularExpressions.RegexOptions.Multiline);
            Assert.Single(armed);
            var racing = $$"""

                define internal i1 @"test.enter.close"(ptr %handle) {
                  %entered = call i1 @"enter.handle"(ptr %handle)
                  %armed = load i32, ptr {{armed[0].Groups[1].Value}}
                  %go = icmp ne i32 %armed, 0
                  %both = and i1 %entered, %go
                  br i1 %both, label %inflight, label %done
                inflight:
                  store i32 0, ptr {{armed[0].Groups[1].Value}}
                  %socket = icmp eq i32 %armed, 2
                  %closed = call i64 @"close.handle"(ptr %handle, i1 %socket)
                  %deferred = icmp eq i64 %closed, 0
                  br i1 %deferred, label %done, label %refused
                refused:
                  call void @llvm.trap()
                  unreachable
                done:
                  ret i1 %entered
                }

                declare void @llvm.trap()

                """;
            ir = ir.Replace(Enter, "call i1 @\"test.enter.close\"(", StringComparison.Ordinal) + racing;
            if (edit is not null)
            {
                ir = edit(ir);
            }

            var run = Toolchain.Run(toolchain.Build(compilation.Program with { Ir = ir }, name + suffix));
            Assert.Equal(lines, run.Output);
            Assert.Equal((0, ""), (run.Code, run.Error));
        }
    }

    /// <summary>The state and the function by which a program of <see cref="RanWithCloseInFlight"/> arms the close of its next call; the program as it is built reads no <c>armed</c>.</summary>
    private const string Armed = """
        static mut int armed = 0

        // the next call on a handle meets a `Close` of it while it is in flight: of a file (1) or of a socket (2)
        void ArmClose(int kind) {
            raw {
                armed = kind
            }
        }

        """;

    /// <summary>A program's check of whether a descriptor is open, by <c>fcntl</c>'s <c>F_GETFD</c>, under the grants <c>raw</c> and <c>native</c>.</summary>
    private const string DescriptorOpen = """
        extern "C" {
            int fcntl(int fd, int command, ...)
        }

        // whether the descriptor is open, by `F_GETFD` (1)
        bool Open(int fd) {
            mut open = false
            raw {
                open = fcntl(fd, 1) >= 0
            }

            return open
        }

        """;

    private const string InFlightFiles = Armed + DescriptorOpen + """
        void | IoError | InvalidUtf8 Race() {
            File.WriteAll("in-flight.txt", "ab\ncd\n".Bytes)
            f = File.Open("in-flight.txt")
            g = f
            mut bytes = Bytes()
            ArmClose(1)
            n = f.Read(mut bytes, 2)
            print(n)
            print(Open(3))
            print(g.Read(mut bytes, 1) else {
                IoError e => -e.Code
            })

            lines = File.Open("in-flight.txt")
            ArmClose(1)
            for line in lines.Lines() {
                print(line)
            } else {
                IoError e => print(e)
            }

            written = File.Create("in-flight-written.txt")
            ArmClose(1)
            written.Write("xyz".Bytes)
            print(File.ReadAll("in-flight-written.txt").Count)
            written.Write("x".Bytes) else {
                IoError e => print(e.Code)
            }

            File.Delete("in-flight.txt")
            File.Delete("in-flight-written.txt")
            lines.Close() else {
                IoError e => print(e.Code)
            }
        }

        Race() else {
            IoError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_read_a_pull_and_a_write_in_flight_keep_their_descriptor_through_a_close_whose_release_the_last_call_out_makes()
    {
        // S5: the read takes its 2 bytes from the descriptor it entered with, which its end releases, so that the number 3 is no longer
        // open, and the copy's read after it is `EBADF`; the pull gives its line and the next pull is `EBADF`; the write writes its bytes,
        // and the write and the close after a call closed their handle are `EBADF`
        RanWithCloseInFlight(InFlightFiles, "in-flight-files", ["2", "false", "-9", "ab", "other (os error 9): in-flight.txt", "3", "9", "9"], ["raw", "native"]);

        // the positive control: built as it is, no call closes its handle, the descriptor stays open, and the copy reads the line break
        Ran(InFlightFiles, "in-flight-files-open", ["2", "true", "1", "ab", "cd", "3"], grants: ["raw", "native"]);
    }

    private const string InFlightLock = Armed + DescriptorOpen + """
        void | IoError Race() {
            held = File.OpenOrCreate("in-flight-lock.txt")
            held.Lock()
            waits = File.OpenOrCreate("in-flight-lock.txt")
            print(Open(4))
            ArmClose(1)
            waits.Lock() else {
                IoError e => print(e)
            }

            print(Open(4))
            held.Close()
            tried = File.OpenOrCreate("in-flight-lock.txt")
            ArmClose(1)
            tried.TryLock()
            after = File.OpenOrCreate("in-flight-lock.txt")
            after.TryLock()
            print("free")
            ArmClose(1)
            after.FlushToDisk()
            after.FlushToDisk() else {
                IoError e => print(e)
            }

            File.Delete("in-flight-lock.txt")
            waits.Close() else {
                IoError e => print(e.Code)
            }
        }

        Race() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void Forty_actors_that_wait_for_one_lock_hold_no_thread_each()
    {
        // S32: the wait of `f.Lock()` as it is built, attempts with a pause between them, which section 14 of the record leaves open, so no
        // case of the corpus shows it. The entries of `/proc/self/task` are the threads of the process: with 40 waits on foot their
        // count stands within 8 of the count before them, and each gets the lock in its turn once the holder closed the file. Each
        // tells `Tally` before it asks for the lock and once it has it
        const string waits = """
            actor Tally {
                mut int asked = 0
                mut int locked = 0

                pub void Asks() {
                    asked = asked + 1
                }

                pub void Locks() {
                    locked = locked + 1
                }

                pub int Asked() => asked

                pub int Locked() => locked
            }

            actor Waiter {
                mut bool had = false

                pub void Ready() {
                }

                pub void Take(string path, Tally tally) {
                    f = File.OpenOrCreate(path) else {
                        IoError e => {
                            print(e)
                            return
                        }
                    }

                    tally.Asks()
                    f.Lock() else {
                        IoError e => {
                            print(e)
                            return
                        }
                    }

                    tally.Locks()
                    had = true
                }

                pub bool Had() => had
            }

            void | IoError Run() {
                path = "lock-waits-no-thread.txt"
                held = File.OpenOrCreate(path)
                held.Lock()
                tally = spawn Tally()
                mut all = List<Waiter>()
                for i in 0..<40 {
                    waiter = spawn Waiter()
                    waiter.Ready()
                    all.Add(waiter)
                }

                before = Directory.List("/proc/self/task").Count
                for waiter in all {
                    send waiter.Take(path, tally)
                    Environment.Sleep(5ms)
                }

                while tally.Asked() < 40 {
                    Environment.Sleep(5ms)
                }

                Environment.Sleep(20ms)
                print("{tally.Asked()} asked for the lock, {tally.Locked()} have it")
                after = Directory.List("/proc/self/task").Count
                print("few threads more: {after - before < 8}")
                held.Close()
                mut had = 0
                for waiter in all {
                    if waiter.Had() {
                        had = had + 1
                    }
                }

                print("{had} had it")
                File.Delete(path)
            }

            Run() else {
                IoError e => print(e)
            }

            """;
        Ran(waits, "lock-waits-no-thread", ["40 asked for the lock, 0 have it", "few threads more: true", "40 had it"], runtimes: [toolchain.Runtime]);
    }

    [Fact]
    public void A_wait_for_a_lock_ends_at_a_close_and_a_lock_taken_in_flight_goes_with_the_last_call_out()
    {
        // S32, S5: a `Lock` that waits while another opening holds the file meets a `Close` of its handle: the wait ends after its pause
        // with the closed handle's error, 9, and the last call out releases the descriptor; a `TryLock` in flight takes the lock, which
        // goes with the descriptor its end releases, so that another opening takes it; and a `FlushToDisk` in flight flushes, and the one
        // after it is `EBADF`
        RanWithCloseInFlight(InFlightLock, "in-flight-lock", ["true", "other (os error 9): in-flight-lock.txt", "false", "free", "other (os error 9): in-flight-lock.txt", "9"], ["raw", "native"]);
    }

    [Fact]
    public void A_length_set_in_flight_is_set_through_a_close_and_the_call_after_it_is_refused()
    {
        // S33, S5: a `SetLength` that a `Close` meets in flight sets the length on the descriptor it entered with, and the one after it is
        // `EBADF`
        const string Text = Armed + """
            void | IoError Race() {
                f = File.OpenOrCreate("in-flight-length.txt")
                f.Write("abcdef".Bytes)
                ArmClose(1)
                f.SetLength(2)
                print(File.Size("in-flight-length.txt"))
                f.SetLength(1) else {
                    IoError e => print(e)
                }

                print(File.Size("in-flight-length.txt"))
                File.Delete("in-flight-length.txt")
                f.Close() else {
                    IoError e => print(e.Code)
                }
            }

            Race() else {
                IoError e => print(e)
            }

            """;
        RanWithCloseInFlight(Text, "in-flight-length", ["2", "other (os error 9): in-flight-length.txt", "2", "9"], ["raw"]);

        // the positive control: built as it is, no call closes its handle, and the second length is set too
        Ran(Text, "in-flight-length-open", ["2", "1"], grants: ["raw"]);
    }

    private const string InFlightFill = Armed + """
        static mut int seen = 0

        // the count of the bytes the read's handle holds in its buffer as the read leaves it, which the IR of the fact writes into `seen`
        int Seen() {
            mut shown = 0
            raw {
                shown = seen
            }

            return shown
        }

        void | IoError Fill() {
            File.WriteAll("in-flight-fill.txt", "abcdef".Bytes)
            open = File.Open("in-flight-fill.txt")
            mut bytes = Bytes()
            print(open.Read(mut bytes, 2))
            print(Seen())

            f = File.Open("in-flight-fill.txt")
            File.Delete("in-flight-fill.txt")
            g = f
            ArmClose(1)
            print(f.Read(mut bytes, 2))
            print(Seen())
            print(g.Read(mut bytes, 1) else {
                IoError e => -e.Code
            })

            open.Close()
        }

        Fill() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// The IR of <paramref name="ir"/>, a program of <see cref="InFlightFill"/>, in which every call in flight writes into <c>seen</c>, as
    /// it leaves its handle, the count of the bytes read into the handle's buffer, the field 12 bytes into the reader's state, which
    /// starts 32 bytes into the handle's block (the emitter's <c>ReaderAt</c> and <c>ReaderCount</c>).
    /// </summary>
    private static string WithTheCountAtLeave(string ir)
    {
        var seen = SeenOf(ir);
        const string Leave = "call void @\"leave.handle\"(ptr ";
        Assert.Contains(Leave, ir, StringComparison.Ordinal);
        return ir.Replace(Leave, "call void @\"test.leave\"(ptr ", StringComparison.Ordinal) + $$"""

            define internal void @"test.leave"(ptr %handle) {
              %field = getelementptr i8, ptr %handle, i64 44
              %count = load i32, ptr %field
              store i32 %count, ptr {{seen}}
              call void @"leave.handle"(ptr %handle)
              ret void
            }

            """;
    }

    [Fact]
    public void A_fill_in_flight_that_a_close_meets_keeps_none_of_the_bytes_it_read_in_the_buffer()
    {
        // S3, S5: a read of 2 bytes fills the buffer with the file's 6 and gives 2; on a handle no `Close` marked the buffer keeps the 6
        // for the reads after it, and where a `Close` marks the handle while the fill is in flight, the fill gives its 2 and keeps none,
        // the count it leaves 0; the copy's read after it is `EBADF`
        RanWithCloseInFlight(InFlightFill, "in-flight-fill", ["2", "6", "2", "0", "-9"], ["raw"], WithTheCountAtLeave);
    }

    /// <summary>The global of a program's <c>static mut int seen</c>, which an edit of its IR writes.</summary>
    private static string SeenOf(string ir)
    {
        var seen = System.Text.RegularExpressions.Regex.Match(ir, "^(@\"s\\.[^\"]*\\.seen\") = internal global i32 0$", System.Text.RegularExpressions.RegexOptions.Multiline);
        Assert.True(seen.Success, "the program's `seen`");
        return seen.Groups[1].Value;
    }

    private const string LockAtRead = Armed + """
        static mut int seen = 0

        // the lock word of the handle a read of the system reads for, as that read starts, which the IR of the fact writes into `seen`;
        // -1 where no read of the system was made since `Unseen`
        int Seen() {
            mut shown = 0
            raw {
                shown = seen
            }

            return shown
        }

        void Unseen() {
            raw {
                seen = -1
            }
        }

        void | IoError Reads() {
            File.WriteAll("lock-at-read.txt", "abcdef".Bytes)
            f = File.Open("lock-at-read.txt")
            File.Delete("lock-at-read.txt")
            mut bytes = Bytes()
            Unseen()
            print(f.Read(mut bytes, 1))
            print(Seen())
            Unseen()
            print(f.Read(mut bytes, 10000))
            print(Seen())
            print(f.Read(mut bytes, 10000))
            print(Seen())
            f.Close()
        }

        Reads() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// The IR of <paramref name="ir"/>, a program of <see cref="LockAtRead"/>, in which every read of the system writes into <c>seen</c>,
    /// as it starts, the lock word of the handle the last call in flight entered, the field 16 bytes into the reader's state, which
    /// starts 32 bytes into the handle's block (the emitter's <c>ReaderAt</c> and <c>ReaderLock</c>): 1 while a read holds the lock, 0
    /// where none does.
    /// </summary>
    private static string WithTheLockAtEveryRead(string ir)
    {
        var seen = SeenOf(ir);
        const string Enter = "call i1 @\"test.enter.close\"(ptr ";
        Assert.Contains(Enter, ir, StringComparison.Ordinal);
        var reads = new System.Text.RegularExpressions.Regex("call i64 (@\"[^\"]*\\.ReadFile\\.[^\"]*\")\\(i32 ");
        Assert.Matches(reads, ir);
        ir = reads.Replace(ir.Replace(Enter, "call i1 @\"test.enter.note\"(ptr ", StringComparison.Ordinal), "call i64 @\"test.read\"(ptr $1, i32 ");
        return ir + $$"""

            @"test.handle" = internal global ptr null

            define internal i1 @"test.enter.note"(ptr %handle) {
              store ptr %handle, ptr @"test.handle"
              %entered = call i1 @"test.enter.close"(ptr %handle)
              ret i1 %entered
            }

            define internal i64 @"test.read"(ptr %read, i32 %fd, ptr %bytes, i64 %count) {
              %handle = load ptr, ptr @"test.handle"
              %none = icmp eq ptr %handle, null
              br i1 %none, label %go, label %note
            note:
              %field = getelementptr i8, ptr %handle, i64 48
              %lock = load atomic i32, ptr %field monotonic, align 4
              store i32 %lock, ptr {{seen}}
              br label %go
            go:
              %r = call i64 %read(i32 %fd, ptr %bytes, i64 %count)
              ret i64 %r
            }

            """;
    }

    [Fact]
    public void A_fill_holds_the_lock_while_its_read_waits_and_a_straight_read_lets_it_go()
    {
        // S3: a read of 1 byte fills the buffer with the file's 6, its read of the system made with the lock held; a read of 8 KiB or
        // more then takes the 5 the buffer holds with no read of the system, and the next one, with the buffer empty, reads straight
        // into the list with the lock let go, and gives 0 at the end of the file
        RanWithCloseInFlight(LockAtRead, "lock-at-read", ["1", "1", "5", "-1", "0", "0"], ["raw"], WithTheLockAtEveryRead);
    }

    private const string LockAtSeek = Armed + """
        static mut int seen = 0

        // the lock word of the handle the system's seek moves, as that call starts, which the IR of the fact writes into `seen`; -1 where
        // no seek of the system was made since `Unseen`
        int Seen() {
            mut shown = 0
            raw {
                shown = seen
            }

            return shown
        }

        void Unseen() {
            raw {
                seen = -1
            }
        }

        void | IoError Seeks() {
            File.WriteAll("lock-at-seek.txt", "abcdef".Bytes)
            f = File.Open("lock-at-seek.txt")
            File.Delete("lock-at-seek.txt")
            mut bytes = Bytes()
            print(f.Read(mut bytes, 1))
            Unseen()
            f.Seek(2)
            print(Seen())
            print(f.Read(mut bytes, 10))
            f.Close()
        }

        Seeks() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// The IR of <paramref name="ir"/>, a program of <see cref="LockAtSeek"/>, in which every call of the runtime's <c>Seek</c> writes into
    /// <c>seen</c>, as it starts, the lock word of the handle the last call in flight entered, as <see cref="WithTheLockAtEveryRead"/> writes it.
    /// </summary>
    private static string WithTheLockAtTheSeek(string ir)
    {
        var seen = SeenOf(ir);
        const string Enter = "call i1 @\"test.enter.close\"(ptr ";
        Assert.Contains(Enter, ir, StringComparison.Ordinal);
        var seeks = new System.Text.RegularExpressions.Regex("call i64 (@\"[^\"]*\\.Seek\\.[^\"]*\")\\(i32 ");
        Assert.Matches(seeks, ir);
        ir = seeks.Replace(ir.Replace(Enter, "call i1 @\"test.enter.note\"(ptr ", StringComparison.Ordinal), "call i64 @\"test.seek\"(ptr $1, i32 ");
        return ir + $$"""

            @"test.handle" = internal global ptr null

            define internal i1 @"test.enter.note"(ptr %handle) {
              store ptr %handle, ptr @"test.handle"
              %entered = call i1 @"test.enter.close"(ptr %handle)
              ret i1 %entered
            }

            define internal i64 @"test.seek"(ptr %seek, i32 %fd, i64 %offset) {
              %handle = load ptr, ptr @"test.handle"
              %none = icmp eq ptr %handle, null
              br i1 %none, label %go, label %note
            note:
              %field = getelementptr i8, ptr %handle, i64 48
              %lock = load atomic i32, ptr %field monotonic, align 4
              store i32 %lock, ptr {{seen}}
              br label %go
            go:
              %r = call i64 %seek(i32 %fd, i64 %offset)
              ret i64 %r
            }

            """;
    }

    [Fact]
    public void A_seek_holds_the_lock_of_the_buffer_while_its_call_of_the_system_runs()
    {
        // S27: a read of 1 byte fills the buffer with the file's 6; the seek to 2 holds the buffer's lock while the system moves the
        // position, so that no fill through another holder puts the bytes of the old position after it, and the read after it takes the
        // 4 bytes from 2 on, the buffer dropped
        RanWithCloseInFlight(LockAtSeek, "lock-at-seek", ["1", "1", "4"], ["raw"], WithTheLockAtTheSeek);
    }

    private const string ReadsCounted = Armed + """
        static mut int seen = 0

        // the reads of the system so far, which the IR of the fact counts in `seen`
        int Reads() {
            mut counted = 0
            raw {
                counted = seen
            }

            return counted
        }

        void | IoError Count() {
            mut small = Bytes()
            for i in 0..<3000 {
                small.Add(byte(i % 251))
            }

            listener = TcpListener.Bind("127.0.0.1:0")
            client = TcpStream.Connect("127.0.0.1:{listener.Port}")
            server = listener.Accept()
            client.Write(small)
            mut got = Bytes()
            before = Reads()
            for i in 0..<3000 {
                server.Read(mut got, 1)
            }

            made = Reads() - before
            print("{got == small} {made >= 1 && made < 100}")
            mut sent = Bytes()
            for i in 0..<20000 {
                sent.Add(byte(i % 251))
            }

            File.WriteAll("reads-counted.txt", sent)
            f = File.Open("reads-counted.txt")
            File.Delete("reads-counted.txt")
            mut read = Bytes()
            start = Reads()
            for i in 0..<3000 {
                f.Read(mut read, 1)
            }

            print(Reads() - start)
            held = f.Read(mut read, 0)
            print("{held} {Reads() - start}")
            rest = f.Read(mut read, 10000)
            print("{rest} {Reads() - start}")
            empty = f.Read(mut read, 0)
            print("{empty} {Reads() - start}")
            f.Close()
        }

        Count() else {
            IoError e => print(e)
        }

        """;

    /// <summary>The IR of <paramref name="ir"/>, a program of <see cref="ReadsCounted"/>, in which every read of the system adds 1 to <c>seen</c> as it starts.</summary>
    private static string WithTheReadsCounted(string ir)
    {
        var seen = SeenOf(ir);
        var reads = new System.Text.RegularExpressions.Regex("call i64 (@\"[^\"]*\\.ReadFile\\.[^\"]*\")\\(i32 ");
        Assert.Matches(reads, ir);
        return reads.Replace(ir, "call i64 @\"test.counted\"(ptr $1, i32 ") + $$"""

            define internal i64 @"test.counted"(ptr %read, i32 %fd, ptr %bytes, i64 %count) {
              %n = load i32, ptr {{seen}}
              %more = add i32 %n, 1
              store i32 %more, ptr {{seen}}
              %r = call i64 %read(i32 %fd, ptr %bytes, i64 %count)
              ret i64 %r
            }

            """;
    }

    [Fact]
    public void A_read_of_the_system_fills_the_buffer_for_the_reads_after_it_and_a_max_of_0_reads_only_where_the_buffer_holds_none()
    {
        // S3: 3000 reads of one byte from a stream take its bytes in order with fewer than 100 reads of the system, where one for each
        // byte would make 3000, and from a file of 20000 bytes with one, the fill of 8192; a `max` of 0 then takes none of the 5192 bytes
        // the buffer holds with no read of the system, a read of 8 KiB or more takes them with none, and a `max` of 0 with the buffer
        // empty goes straight, one read of the system that reads nothing
        RanWithCloseInFlight(ReadsCounted, "reads-counted", ["true true", "1", "0 1", "5192 1", "0 2"], ["raw"], WithTheReadsCounted);
    }

    private const string LockAtFill = Armed + """
        static mut int seen = 0

        // the lock word of the handle a read of the system reads for, as that read starts, which the IR of the fact writes into `seen`;
        // -1 where no read of the system was made since `Unseen`
        int Seen() {
            mut shown = 0
            raw {
                shown = seen
            }

            return shown
        }

        void Unseen() {
            raw {
                seen = -1
            }
        }

        void | IoError Fills() {
            File.WriteAll("lock-at-fill.txt", "abcdef".Bytes)
            f = File.Open("lock-at-fill.txt")
            File.Delete("lock-at-fill.txt")
            mut bytes = Bytes()
            Unseen()
            print(f.Fill(mut bytes))
            print(Seen())
            Unseen()
            print(f.Fill(mut bytes))
            print(Seen())
            f.Consume(6)
            Unseen()
            print(f.Fill(mut bytes))
            print(Seen())
            f.Close()
        }

        Fills() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_fill_of_a_buffer_that_holds_bytes_reads_nothing_and_one_of_an_empty_buffer_reads_with_the_lock_held()
    {
        // S24: a fill of the empty buffer reads the file's 6 bytes into it with the lock held and appends them; a second fill appends the
        // 6 the buffer still holds with no read of the system; once they are consumed, a fill at the end of the file reads again, with
        // the lock held, and gives 0
        RanWithCloseInFlight(LockAtFill, "lock-at-fill", ["6", "1", "6", "-1", "0", "1"], ["raw"], WithTheLockAtEveryRead);
    }

    private const string InFlightLook = Armed + """
        static mut int seen = 0

        // the count of the bytes the fill's handle holds in its buffer as the fill leaves it, which the IR of the fact writes into `seen`
        int Seen() {
            mut shown = 0
            raw {
                shown = seen
            }

            return shown
        }

        void | IoError Look() {
            File.WriteAll("in-flight-look.txt", "abcdef".Bytes)
            open = File.Open("in-flight-look.txt")
            mut bytes = Bytes()
            print(open.Fill(mut bytes))
            print(Seen())

            f = File.Open("in-flight-look.txt")
            File.Delete("in-flight-look.txt")
            g = f
            ArmClose(1)
            print(f.Fill(mut bytes))
            print(Seen())
            print(g.Fill(mut bytes) else {
                IoError e => -e.Code
            })

            open.Close()
        }

        Look() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_fill_in_flight_that_a_close_meets_gives_all_it_read_and_keeps_none_in_the_buffer()
    {
        // S24, S5: a fill of the empty buffer reads the file's 6 bytes and appends them; on a handle no `Close` marked the buffer keeps
        // the 6, and where a `Close` marks the handle while the fill is in flight, the fill still appends its 6 and keeps none, the count
        // it leaves 0; the copy's fill after it is `EBADF`
        RanWithCloseInFlight(InFlightLook, "in-flight-look", ["6", "6", "6", "0", "-9"], ["raw"], WithTheCountAtLeave);
    }

    private const string InFlightSockets = Armed + DescriptorOpen + """
        void | IoError Take(TcpListener l) {
            s = l.Accept()
            print("accepted")
            s.Close()
        }

        void | IoError Rebind(int port) {
            again = TcpListener.Bind("127.0.0.1:{port}")
            print(again.Port == port)
        }

        void | IoError Race() {
            listener = TcpListener.Bind("127.0.0.1:0")
            port = listener.Port
            first = TcpStream.Connect("127.0.0.1:{port}")
            second = TcpStream.Connect("127.0.0.1:{port}")
            ArmClose(2)
            Take(listener) else {
                IoError e => print(e)
            }

            // the listener's, the program's descriptor after its poller's, 3, which the first socket makes
            print(Open(4))
            Take(listener) else {
                IoError e => print(e.Code)
            }

            Rebind(port) else {
                IoError e => print(e.Code)
            }

            pair = TcpListener.Bind("127.0.0.1:0")
            client = TcpStream.Connect("127.0.0.1:{pair.Port}")
            server = pair.Accept()
            client.Write("abcd".Bytes)
            mut bytes = Bytes()
            ArmClose(2)
            print(server.Read(mut bytes, 3))
            print(server.Read(mut bytes, 1) else {
                IoError e => -e.Code
            })

            ArmClose(2)
            client.Write("e".Bytes) else {
                IoError e => print(e.Code)
            }

            idle = TcpStream.Connect("127.0.0.1:{pair.Port}")
            idle.SetReadTimeout(100ms)
            ArmClose(2)
            print(idle.Read(mut bytes, 1) else {
                IoError e => -e.Code
            })

            looked = TcpStream.Connect("127.0.0.1:{pair.Port}")
            looked.SetReadTimeout(100ms)
            ArmClose(2)
            print(looked.Fill(mut bytes) else {
                IoError e => -e.Code
            })

            timed = TcpListener.Bind("127.0.0.1:0")
            a = TcpStream.Connect("127.0.0.1:{timed.Port}")
            ArmClose(2)
            a.SetReadTimeout(1s)
            a.SetWriteTimeout(1s) else {
                IoError e => print(e.Code)
            }

            ArmClose(2)
            timed.SetAcceptTimeout(1s)
            timed.SetAcceptTimeout(1s) else {
                IoError e => print(e.Code)
            }

            first.Close()
            second.Close()
        }

        Race() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_close_of_a_socket_shuts_it_down_so_a_call_in_flight_on_it_ends_with_the_closed_handle_s_error()
    {
        // S5, S9, S24: the shutdown ends the `Accept` in flight with the closed handle's error, and once it is out the descriptor is
        // released, which `F_GETFD` shows; the port binds again, which the shutdown frees; a read in flight takes the bytes the socket
        // holds, and one that finds none, as a write and as a `Fill` that finds none, ends with that error; a setter in flight sets its
        // time; each next call is `EBADF`
        RanWithCloseInFlight(InFlightSockets, "in-flight-sockets", ["other (os error 9): 127.0.0.1:0", "false", "9", "true", "3", "-9", "9", "-9", "-9", "9", "9"], ["raw", "native"]);

        // the positive control: built as it is, the second accept takes the second connection, the listener holds its descriptor and its
        // port, the second read takes the fourth byte, and the idle read and the idle `Fill` run out of their time
        Ran(InFlightSockets, "in-flight-sockets-open", ["accepted", "true", "accepted", "98", "3", "1", "-11", "-11"], grants: ["raw", "native"]);
    }

    private const string QueuedConnections = Armed + """
        void | IoError Take(TcpListener l) {
            s = l.Accept()
            print("accepted")
            s.Close()
        }

        void | IoError Queued() {
            mut bytes = Bytes()
            idle = TcpListener.Bind("127.0.0.1:0")
            waiting = TcpStream.Connect("127.0.0.1:{idle.Port}")
            waiting.SetReadTimeout(100ms)
            idle.Close()
            print(waiting.Read(mut bytes, 1) else {
                IoError e => -e.Code
            })

            busy = TcpListener.Bind("127.0.0.1:0")
            queued = TcpStream.Connect("127.0.0.1:{busy.Port}")
            queued.SetReadTimeout(100ms)
            ArmClose(2)
            Take(busy) else {
                IoError e => print(e.Code)
            }

            print(queued.Read(mut bytes, 1) else {
                IoError e => -e.Code
            })
        }

        Queued() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_connection_waiting_in_a_listener_s_queue_is_reset_at_the_listener_s_close_with_a_call_in_flight_or_none()
    {
        // S9: the close of a listener with no call in flight releases its descriptor, and the client waiting in its queue reads a reset;
        // the close that meets an `Accept` in flight shuts the listener down, the accept finds it closed, and the client waiting reads a
        // reset too, the system's behaviour
        RanWithCloseInFlight(QueuedConnections, "queued-connections", ["-104", "9", "-104"], ["raw"]);

        // the positive control: built as it is and without the first close, the first client's read runs out of its time, and the accept
        // takes the second client, whose read finds the end of the stream its server closed
        Ran(QueuedConnections.Replace("    idle.Close()\n", "", StringComparison.Ordinal), "queued-connections-open", ["-11", "accepted", "0"], grants: ["raw"]);
    }

    private const string InFlightShutdown = Armed + """
        static mut int seen = 0

        // a read in flight on a socket meets a `Close` through another holder; what that `Close`'s shutdown reached, which the IR of the
        // fact writes into `seen`, printed after it
        void | IoError Window() {
            pair = TcpListener.Bind("127.0.0.1:0")
            client = TcpStream.Connect("127.0.0.1:{pair.Port}")
            server = pair.Accept()
            client.Write("abcd".Bytes)
            mut bytes = Bytes()
            ArmClose(2)
            print(server.Read(mut bytes, 3) else {
                IoError e => -e.Code
            })

            mut shown = 0
            raw {
                shown = seen
            }

            print(shown)
            client.Close()
            pair.Close()
        }

        Window() else {
            IoError e => print(e)
        }

        """;

    /// <summary>
    /// The IR of <paramref name="ir"/>, a program of <see cref="InFlightShutdown"/>, in which the shutdown that a socket's <c>Close</c>
    /// with calls in flight makes first meets, in the window after the <c>Close</c> marked the handle, what another thread may do there:
    /// the call in flight leaves (<c>leave.handle</c>), and that thread opens a socket that listens, which the system gives the lowest free
    /// number. After the shutdown, <c>seen</c> holds 10 where that socket took the number the shutdown was given, plus 1 where it still
    /// listens (<c>SO_ACCEPTCONN</c>, which a shutdown of a listener clears).
    /// </summary>
    private static string WithAThreadInTheWindow(string ir)
    {
        var multiline = System.Text.RegularExpressions.RegexOptions.Multiline;
        var seen = System.Text.RegularExpressions.Regex.Match(ir, "^(@\"s\\.[^\"]*\\.seen\") = internal global i32 0$", multiline);
        Assert.True(seen.Success, "the program's `seen`");
        var start = ir.IndexOf("define internal i64 @\"close.handle\"(", StringComparison.Ordinal);
        Assert.True(start >= 0, "a program with a `Close`");
        var end = ir.IndexOf("\n}\n", start, StringComparison.Ordinal);
        var body = ir[start..end];
        var shutdown = System.Text.RegularExpressions.Regex.Matches(body, "^\\s*(%\\S+ = )?call i64 @\"[^\"]*ShutdownSocket[^\"]*\"\\(i32 (%\\S+)\\)$", multiline);
        Assert.Single(shutdown);
        var call = shutdown[0];
        body = body.Replace(call.Value, $"  call void @\"test.before.shutdown\"(ptr %a0)\n{call.Value}\n  call void @\"test.after.shutdown\"(i32 {call.Groups[2].Value})", StringComparison.Ordinal);
        var declarations = new System.Text.StringBuilder();
        foreach (var (name, line) in new[]
        {
            ("@socket(", "declare i32 @socket(i32, i32, i32)"), ("@bind(", "declare i32 @bind(i32, ptr, i32)"),
            ("@listen(", "declare i32 @listen(i32, i32)"), ("@getsockopt(", "declare i32 @getsockopt(i32, i32, i32, ptr, ptr)"),
        })
        {
            if (!ir.Contains("declare i32 " + name, StringComparison.Ordinal))
            {
                declarations.AppendLine(line);
            }
        }

        return ir[..start] + body + ir[end..] + $$"""

            @"test.window.fd" = internal global i32 -1

            define internal void @"test.before.shutdown"(ptr %handle) {
              call void @"leave.handle"(ptr %handle)
              %s = call i32 @socket(i32 2, i32 1, i32 0)
              %address = alloca [16 x i8]
              store i64 0, ptr %address
              %high = getelementptr i8, ptr %address, i64 8
              store i64 0, ptr %high
              store i16 2, ptr %address
              %ip = getelementptr i8, ptr %address, i64 4
              store i32 16777343, ptr %ip
              %bound = call i32 @bind(i32 %s, ptr %address, i32 16)
              %listening = call i32 @listen(i32 %s, i32 1)
              store i32 %s, ptr @"test.window.fd"
              ret void
            }

            define internal void @"test.after.shutdown"(i32 %shut) {
              %s = load i32, ptr @"test.window.fd"
              %value = alloca i32
              %length = alloca i32
              store i32 0, ptr %value
              store i32 4, ptr %length
              %read = call i32 @getsockopt(i32 %s, i32 1, i32 30, ptr %value, ptr %length)
              %listens = load i32, ptr %value
              %same = icmp eq i32 %s, %shut
              %number = select i1 %same, i32 10, i32 0
              %code = add i32 %number, %listens
              store i32 %code, ptr {{seen.Groups[1].Value}}
              ret void
            }

            """ + declarations;
    }

    [Fact]
    public void A_close_holds_a_count_of_its_own_across_its_shutdown_so_no_call_out_releases_the_number_before_the_shutdown_reaches_it()
    {
        // S5, S9: the call in flight leaves while the `Close` shuts the socket down, and another socket is opened in that window: it takes
        // another number and still listens, since the `Close`'s own count keeps the descriptor until the shutdown is made; the read in flight
        // then finds the descriptor released, the closed handle's error
        RanWithCloseInFlight(InFlightShutdown, "in-flight-shutdown", ["-9", "1"], ["raw"], WithAThreadInTheWindow);
    }

    [Fact]
    public void A_shutdown_of_the_writes_through_a_holder_of_a_closed_stream_gets_the_closed_handle_s_error_and_not_the_next_stream_s_number()
    {
        // S5, S9: the `Close` releases the descriptor, and the next stream takes its number; a `ShutdownWrite` through the other holder
        // then gets the closed handle's error and leaves the next stream's writes alone
        Ran("""
            void | IoError Released() {
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                held = server
                server.Close()
                next = TcpStream.Connect("127.0.0.1:{listener.Port}")
                peer = listener.Accept()
                held.ShutdownWrite() else {
                    IoError e => print("{e.Kind} {e.Code}")
                }

                next.Write("x".Bytes) else {
                    IoError e => print("{e.Kind} {e.Code}")
                }

                print("wrote")
                client.Close()
                peer.Close()
            }

            Released() else {
                IoError e => print(e)
            }

            """, "shutdown-released", ["Other 9", "wrote"]);
    }

    private const string Reused = """
        File | IoError Reopened() {
            f = File.Open("reused.txt")
            f.Close()
            // the number the close released, which `f` lets go of at the return
            return File.Open("other.txt")
        }

        void | IoError Reuse() {
            File.WriteAll("reused.txt", "abc".Bytes)
            File.WriteAll("other.txt", "xyz".Bytes)
            f = File.Open("reused.txt")
            f.Close()
            g = File.Open("other.txt")
            mut bytes = Bytes()
            print(f.Read(mut bytes, 3) else {
                IoError e => -e.Code
            })
            f.Close() else {
                IoError e => print(e.Code)
            }

            print(g.Read(mut bytes, 3))
            h = Reopened()
            print(h.Read(mut bytes, 3))
            File.Delete("reused.txt")
            File.Delete("other.txt")
        }

        Reuse() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_closed_handle_whose_number_the_system_gave_another_file_reaches_that_file_through_no_call_and_no_count()
    {
        // S5: a read through the closed handle is `EBADF` and not the other file's 3 bytes, a second close leaves the other file open,
        // and so does the last count of a closed handle
        Ran(Reused, "file-reused", ["-9", "9", "3", "3"]);
    }

    [Fact]
    public void A_read_into_a_list_another_value_holds_copies_the_list_first()
    {
        const string copied = """
            void | IoError Copied() {
                File.WriteAll("copied.txt", "abc".Bytes)
                f = File.Open("copied.txt")
                File.Delete("copied.txt")
                mut xs = "zz".Bytes
                ys = xs
                f.Read(mut xs, 3)
                print(xs.Count)
                print(ys.Count)
                print(string.FromUtf8(xs) else {
                    InvalidUtf8 => "not UTF-8"
                })
            }

            Copied() else {
                IoError e => print(e)
            }

            """;
        Ran(copied, "file-read-shared", ["5", "2", "zzabc"]);
    }

    [Fact]
    public void A_count_and_a_max_past_the_largest_int_raise_allocation_failed_before_the_read()
    {
        const string past = """
            void | IoError Past() {
                File.WriteAll("past.txt", "abc".Bytes)
                f = File.Open("past.txt")
                File.Delete("past.txt")
                mut xs = "a".Bytes
                print("before")
                f.Read(mut xs, 2147483647)
                print("after")
            }

            Past() else {
                IoError e => print(e)
            }

            """;
        Ran(past, "file-read-past", ["before"], code: 1, error: "error: allocation-failed (2147483648 bytes)\n");

        // the positive control: one byte less is room the list can hold, which the read asks of the system, and three bytes are read
        Ran(past.Replace("mut xs = \"a\".Bytes", "mut xs = Bytes()", StringComparison.Ordinal).Replace("f.Read(mut xs, 2147483647)", "print(f.Read(mut xs, 3))", StringComparison.Ordinal), "file-read-fits", ["before", "3", "after"]);
    }

    [Fact]
    public void A_whole_file_a_list_holds_is_read_whole_and_one_byte_more_raises_allocation_failed()
    {
        // the largest `int` of items lowered to 20 in the library's text, so that a file of 20 bytes is a file the list holds to the byte
        const string whole = """
            void | IoError Whole() {
                f = File.Create("limit.txt")
                f.Write("0123456789".Bytes)
                f.Write("0123456789".Bytes)
                f.Close()
                bytes = File.ReadAll("limit.txt")
                print(bytes.Count)
                File.Delete("limit.txt")
            }

            Whole() else {
                IoError e => print(e)
            }

            """;
        var limited = ListTests.Edited(("std/std.kz", "2147483647", "20"));
        Ran(whole, "file-limit", ["20"], runtimes: [limited]);

        // the positive control: a byte more than the list holds
        Ran(whole.Replace("    f.Close()\n", "    f.Write(\"x\".Bytes)\n    f.Close()\n", StringComparison.Ordinal), "file-limit-past", [], code: 1, error: "error: allocation-failed (21 bytes)\n", runtimes: [limited]);

        // five bytes more: the room made for the size the system names is no more than the list holds, so the read takes the 20 bytes
        // and the byte after them, and the error names the 21 bytes
        Ran(whole.Replace("    f.Close()\n", "    f.Write(\"vwxyz\".Bytes)\n    f.Close()\n", StringComparison.Ordinal), "file-limit-five-past", [], code: 1, error: "error: allocation-failed (21 bytes)\n", runtimes: [limited]);

        // a file the system names no size for, `/proc/self/stat`, of a few hundred bytes: its pieces stop at the 20 bytes the list holds,
        // and the byte after them raises the same error
        const string unsized = """
            void | IoError Unsized() {
                bytes = File.ReadAll("/proc/self/stat")
                print(bytes.Count)
            }

            Unsized() else {
                IoError e => print(e)
            }

            """;
        Ran(unsized, "file-limit-unsized", [], code: 1, error: "error: allocation-failed (21 bytes)\n", runtimes: [limited]);
    }

    [Fact]
    public void A_whole_file_whose_room_the_system_refuses_raises_allocation_failed_with_the_bytes_of_that_one_request()
    {
        // M9: the system of this runtime refuses every mapping of more than 2 mebibytes, the mapping a piece of the allocator takes; a
        // file of 3145728 bytes, which the shell writes before the run, asks the allocator for its size and the 16 bytes of the list's
        // counts at once, 3145744 bytes, which it refuses
        const string whole = """
            void | IoError Whole() {
                bytes = File.ReadAll("refused.bin")
                print(bytes.Count)
            }

            Whole() else {
                IoError e => print(e)
            }

            """;
        var small = ListTests.Edited(("runtime/linux/linux.kz", "pub byte* Memory(long bytes) {\n", "pub byte* Memory(long bytes) {\n    if bytes > 2097152 {\n        return null\n    }\n\n"));
        Ran(whole, "file-refused", [], setup: "head -c 3145728 /dev/zero > refused.bin", code: 1, error: "error: allocation-failed (3145744 bytes)\n", runtimes: [small]);

        // a file of more bytes than a list holds, with the largest `int` lowered to 2200000 in the library's text: the room the read asks
        // for is the 2200000 bytes the list holds and the 16 bytes of its counts, 2200016 bytes, which the same system refuses
        var smallLimited = ListTests.Edited(("std/std.kz", "2147483647", "2200000"), ("runtime/linux/linux.kz", "pub byte* Memory(long bytes) {\n", "pub byte* Memory(long bytes) {\n    if bytes > 2097152 {\n        return null\n    }\n\n"));
        Ran(whole, "file-refused-past", [], setup: "head -c 3145728 /dev/zero > refused.bin", code: 1, error: "error: allocation-failed (2200016 bytes)\n", runtimes: [smallLimited]);

        // the positive control: a file of 1048000 bytes, whose room the system gives
        Ran(whole, "file-granted", ["1048000"], setup: "head -c 1048000 /dev/zero > refused.bin", runtimes: [small]);
    }

    [Fact]
    public void The_list_a_whole_file_is_read_into_has_room_for_its_size_and_8_bytes_at_least()
    {
        // the room made for the size: an `Add` to the list of a file of 100003 bytes grows it, as one to Rust's `Vec` after
        // `try_reserve_exact` does, and five to the list of a file of 3 bytes do not, since a list of bytes takes 8 bytes of room at least,
        // as `Grown` gives it, where Rust's `try_reserve_exact` gives the 3 alone; under the library that ends the process with the exit
        // code 70 where an `Add` would grow a block a list has; the files are written by the shell, since a list made by `Add`s grows
        const string room = """
            void | IoError Room() {
                mut small = File.ReadAll("small.bin")
                print(small.Count)
                for i in 0..<5 {
                    small.Add(byte(i))
                }

                print(small.Count)
                mut large = File.ReadAll("large.bin")
                print(large.Count)
                large.Add(byte(1))
                print(large.Count)
            }

            Room() else {
                IoError e => print(e)
            }

            """;
        const string files = "head -c 3 /dev/zero > small.bin && head -c 100003 /dev/zero > large.bin";
        var noAddGrows = ListTests.Edited(("std/std.kz", "    long grown = Grown(room, item)\n    long bytes = 16 + grown * item\n    byte* p = Reallocate(", "    sys.Exit(70)\n    long grown = Grown(room, item)\n    long bytes = 16 + grown * item\n    byte* p = Reallocate("));
        Ran(room, "file-room-ended", ["3", "8", "100003"], setup: files, code: 70, runtimes: [noAddGrows]);

        // the positive control: the same program under the runtime
        Ran(room, "file-room", ["3", "8", "100003", "100004"], setup: files, runtimes: [toolchain.Runtime]);
    }

    /// <summary>The library whose read into a list of bytes ends the process with the exit code 70 where it would grow a block the list has (S3, S6).</summary>
    private static CheckedRuntime NoReadGrows => ListTests.Edited(("std/std.kz", "    long size = 16 + grown\n", "    if block != null {\n        sys.Exit(70)\n    }\n\n    long size = 16 + grown\n"));

    private const string Sizes = """
        void | IoError Sizes() {
            for n in [1, 7, 8, 9, 11, 8191, 8192, 8193, 100003, 1048579] {
                mut b = Bytes()
                for i in 0..<n {
                    b.Add(byte(i % 251))
                }

                File.WriteAll("sized.bin", b)
                back = File.ReadAll("sized.bin")
                print("{back.Count} {back == b}")
            }

            File.Delete("sized.bin")
            stat = File.ReadAll("/proc/self/stat")
            print(stat.Count > 0)
        }

        Sizes() else {
            IoError e => print(e)
        }

        """;

    private static readonly string[] SizesRead = ["1 true", "7 true", "8 true", "9 true", "11 true", "8191 true", "8192 true", "8193 true", "100003 true", "1048579 true", "true"];

    [Fact]
    public void A_whole_file_is_read_into_room_for_the_size_the_system_names_for_it_and_its_list_never_grows()
    {
        // S6, as Rust's `fs::read`: the room for the file's size is made before the first read, and a list full at that size reads one
        // byte, which tells the end of the file, so that no list grows, under the library that ends the process where one would; a file
        // the system names no size for, `/proc/self/stat`, takes 8192 bytes of room first, which its few hundred bytes do not fill
        Ran(Sizes, "file-sizes", SizesRead, runtimes: [toolchain.Runtime, ListTests.Fenced, NoReadGrows]);

        // the positive control: a read that grows the list it reads into ends there under that library
        const string grows = """
            void | IoError Grows() {
                File.WriteAll("grows.bin", "abcdefghij".Bytes)
                f = File.Open("grows.bin")
                File.Delete("grows.bin")
                mut buffer = Bytes()
                print(f.Read(mut buffer, 8))
                print(f.Read(mut buffer, 2))
                f.Close()
            }

            Grows() else {
                IoError e => print(e)
            }

            """;
        Ran(grows, "file-read-grows", ["8", "2"], runtimes: [toolchain.Runtime]);
        Ran(grows, "file-read-grows-ended", ["8"], code: 70, runtimes: [NoReadGrows]);
    }

    [Fact]
    public void A_whole_file_is_read_whole_where_the_size_the_system_names_is_short_long_or_a_failure()
    {
        // the sizes the system names 3 bytes short and 3 bytes long: a list full at the short size reads one byte, which the file has, adds
        // it and grows on, as Rust's `read_to_end` appends its probe and grows its `Vec`; a list made for the long size reads what the file
        // has; and a size the system fails to give, the error 9, is no size, as Rust's `fs::read` takes `metadata().ok()`: the files of the
        // sizes above, which every one of them reads byte for byte
        static CheckedRuntime Named(string by) => ListTests.Edited(("runtime/linux/linux.kz", "                result = *Ptr<long>(status + 48)\n", $"                result = *Ptr<long>(status + 48) {by}\n"));
        var failing = ListTests.Edited(("runtime/linux/linux.kz", "            result = Checked(long(fstat(fd, Ptr<void>(status))))\n", "            result = -9\n"));
        Ran(Sizes, "file-sizes-named", SizesRead, runtimes: [Named("- 3"), Named("+ 3"), failing]);
    }

    [Fact]
    public void A_read_of_a_file_created_to_write_and_a_write_of_one_opened_to_read_are_the_system_s_error_9()
    {
        // each with its positive control: a write of the file created and a read of the file opened
        const string wrong = """
            void | IoError Wrong() {
                w = File.Create("wrong.txt")
                mut buffer = Bytes()
                match w.Read(mut buffer, 1) {
                    int n => print(n)
                    IoError e => print(e.Code)
                }

                w.Write("ab".Bytes)
                r = File.Open("wrong.txt")
                File.Delete("wrong.txt")
                r.Write("x".Bytes) else {
                    IoError e => print(e.Code)
                }

                print(r.Read(mut buffer, 2))
            }

            Wrong() else {
                IoError e => print(e)
            }

            """;
        Ran(wrong, "file-wrong-direction", ["9", "9", "2"]);
    }

    [Fact]
    public void A_file_and_a_directory_take_0666_and_0777_less_the_umask()
    {
        const string made = "File.WriteAll(\"mode.txt\", \"x\".Bytes) else {\n    IoError e => print(e)\n}\n\nDirectory.Create(\"mode-dir\") else {\n    IoError e => print(e)\n}\n";
        var masked = Ran(made, "file-mode-027", [], setup: "umask 027", runtimes: [toolchain.Runtime]);
        var unmasked = Ran(made, "file-mode-0", [], setup: "umask 0", runtimes: [toolchain.Runtime]);
        if (OperatingSystem.IsWindows())
        {
            return; // each build was held to the refusal
        }

        Assert.Equal((Mode("640"), Mode("750")), Modes(Assert.Single(masked)));

        // the positive control: a mask of 0 takes nothing away
        Assert.Equal((Mode("666"), Mode("777")), Modes(Assert.Single(unmasked)));

        static UnixFileMode Mode(string octal) => (UnixFileMode)Convert.ToInt32(octal, 8);

        [UnsupportedOSPlatform("windows")]
        static (UnixFileMode File, UnixFileMode Directory) Modes(string executable)
        {
            var file = Path.Combine(Path.GetDirectoryName(executable)!, "mode.txt");
            var directory = Path.Combine(Path.GetDirectoryName(executable)!, "mode-dir");
            var modes = (File.GetUnixFileMode(file), File.GetUnixFileMode(directory));
            File.Delete(file);
            Directory.Delete(directory);
            return modes;
        }
    }

    [Fact]
    public void A_file_is_opened_close_on_exec()
    {
        // the flags of the first descriptor the program opens, which the system shows in octal, `O_CLOEXEC` 02000000 among them
        const string flags = """
            void | IoError Flags() {
                f = File.Create("cloexec.txt")
                File.Delete("cloexec.txt")
                info = File.ReadAll("/proc/self/fdinfo/3")
                print(string.FromUtf8(info) else {
                    InvalidUtf8 => "not UTF-8"
                })
                f.Close()
            }

            Flags() else {
                IoError e => print(e)
            }

            """;
        Assert.True(CloseOnExec(toolchain.Runtime, "file-cloexec") ?? true);

        // the positive control: the runtime's options without `O_CLOEXEC`
        var without = ListTests.Edited(("runtime/linux/linux.kz", "mut int options = 524288\n", "mut int options = 0\n"), ("runtime/linux/linux.kz", "options = 524288 + 577", "options = 577"));
        Assert.False(CloseOnExec(without, "file-cloexec-without") ?? false);

        bool? CloseOnExec(CheckedRuntime runtime, string name)
        {
            if (Builder.HostTarget == Target.Windows)
            {
                HeldOnWindows(Compile(flags, toolchain.Runtime));
                return null;
            }

            var compilation = Compile(flags, runtime);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var run = Toolchain.Run(toolchain.Build(compilation.Program, name));
            Assert.Equal((0, ""), (run.Code, run.Error));
            var line = Assert.Single(run.Output, l => l.StartsWith("flags:", StringComparison.Ordinal));
            return (Convert.ToInt64(line["flags:".Length..].Trim(), 8) & 0x80000) != 0;
        }
    }

    [Fact]
    public void A_directory_that_exists_is_created_again_and_one_under_a_file_is_not()
    {
        const string again = """
            void | IoError Again() {
                Directory.Create("again/inner")
                Directory.Create("again/inner")
                Directory.Create("again//inner/")
                print(File.Exists("again/inner"))
                File.WriteAll("blocked", "x".Bytes)
                Directory.Create("blocked/inner") else {
                    IoError e => print(e.Kind)
                }

                File.Delete("blocked")
                Directory.Delete("again/inner")
                Directory.Delete("again")
            }

            Again() else {
                IoError e => print(e)
            }

            """;
        Ran(again, "file-directory-again", ["true", "NotADirectory"]);
    }

    [Fact]
    public void The_text_of_an_error_without_a_path_is_the_words_of_its_kind()
    {
        Ran("match File.Open(\"\") {\n    File => print(\"opened\")\n    IoError e => print(e)\n}\n", "file-empty-path", ["not found"]);
    }

    // ---- sockets (S9) ---------------------------------------------------------------------------------

    [Fact]
    public void A_socket_is_opened_close_on_exec()
    {
        // the flags of the listener, the connected stream and the accepted one, the three descriptors the program opens after its
        // poller's, 3, which the first socket makes
        const string flags = """
            void | IoError Flags() {
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                mut n = 4
                while n <= 6 {
                    info = File.ReadAll("/proc/self/fdinfo/{n}")
                    print(string.FromUtf8(info) else {
                        InvalidUtf8 => "not UTF-8"
                    })
                    n = n + 1
                }

                client.Close()
                server.Close()
            }

            Flags() else {
                IoError e => print(e)
            }

            """;
        if (CloseOnExec(toolchain.Runtime, "socket-cloexec") is { } with) // null on Windows, where the build refuses the program
        {
            Assert.Equal([true, true, true], with);
        }

        // the positive control: the runtime's socket and accept without `SOCK_CLOEXEC`
        var without = ListTests.Edited(("runtime/linux/linux.kz", "int fd = socket(family, 526337, 0)", "int fd = socket(family, 2049, 0)"), ("runtime/linux/linux.kz", "accept4(fd, null, null, 526336)", "accept4(fd, null, null, 2048)"));
        if (CloseOnExec(without, "socket-cloexec-without") is { } withoutFlag)
        {
            Assert.Equal([false, false, false], withoutFlag);
        }

        List<bool>? CloseOnExec(CheckedRuntime runtime, string name)
        {
            if (Builder.HostTarget == Target.Windows)
            {
                HeldOnWindows(Compile(flags, toolchain.Runtime));
                return null;
            }

            var compilation = Compile(flags, runtime);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var run = Toolchain.Run(toolchain.Build(compilation.Program, name));
            Assert.Equal((0, ""), (run.Code, run.Error));
            return run.Output.Where(l => l.StartsWith("flags:", StringComparison.Ordinal)).Select(l => (Convert.ToInt64(l["flags:".Length..].Trim(), 8) & 0x80000) != 0).ToList();
        }
    }

    private const string Rebind = """
        void | IoError Rebind() {
            listener = TcpListener.Bind("127.0.0.1:0")
            port = listener.Port
            client = TcpStream.Connect("127.0.0.1:{port}")
            server = listener.Accept()
            server.Close()
            client.Close()
            listener.Close()
            again = TcpListener.Bind("127.0.0.1:{port}")
            print(again.Port == port)
        }

        Rebind() else {
            IoError e => print(e.Kind)
        }

        """;

    [Fact]
    public void A_listener_binds_a_port_whose_closed_connection_waits_since_it_reuses_its_address()
    {
        // the side that closes first keeps the connection's port waiting (`TIME_WAIT`), which `SO_REUSEADDR` binds again (S9)
        Ran(Rebind, "socket-rebind", ["true"]);

        // the positive control: the option set to 0
        var without = ListTests.Edited(("runtime/linux/linux.kz", "*Ptr<int>(held + 36) = 1", "*Ptr<int>(held + 36) = 0"));
        Ran(Rebind, "socket-rebind-without", ["AddressInUse"], runtimes: [without]);
    }

    [Fact]
    public void An_address_is_a_host_and_a_port_after_its_last_colon_and_a_lookup_that_finds_no_host_is_not_found()
    {
        // a port as Rust reads a `u16`, `+` and zeros in front taken; a host that is no literal looked up, `127.1` by the C library's
        // reading of a number, the empty one failing with `EAI_NONAME`, which names no error of the system; a NUL byte `InvalidInput`, as in a path (S9)
        const string text = """
            void Try(string address) {
                match TcpListener.Bind(address) {
                    TcpListener => print("bound")
                    IoError e => print("{e.Kind} {e.Code}")
                }
            }

            Try("127.0.0.1:+0")
            Try("127.0.0.1:00000")
            Try("127.1:0")
            Try("127.0.0.1:")
            Try("127.0.0.1:-1")
            Try("127.0.0.1:0x10")
            Try("[::1]:x")
            Try(":0")
            Try("127.0.0.1:0\0")

            """;
        Ran(text, "socket-addresses", ["bound", "bound", "bound", "InvalidInput 0", "InvalidInput 0", "InvalidInput 0", "InvalidInput 0", "NotFound 0", "InvalidInput 0"]);
    }

    [Fact]
    public void A_lookup_that_fails_otherwise_than_finding_no_host_is_the_kind_Other_or_the_error_of_the_number_in_errno()
    {
        // a lookup that fails with `EAI_AGAIN` (-3), a failure the resolver calls temporary, or `EAI_FAIL` (-4), one of the name server,
        // which no name server gives on demand, through a runtime whose lookup gives that result: `Other`, with the number 0 (S9)
        const string lookup = "int looked = getaddrinfo(text, null, Ptr<void>(held + 64), Ptr<void>(held + 112))";
        const string failed = "match TcpListener.Bind(\"name.invalid:0\") {\n    TcpListener => print(\"bound\")\n    IoError e => print(\"{e.Kind} {e.Code}\")\n}\n";
        foreach (var (result, name) in new[] { ("-3", "again"), ("-4", "fail") })
        {
            var failing = ListTests.Edited(("runtime/linux/linux.kz", lookup, $"int looked = {result}"));
            Ran(failed, $"socket-lookup-{name}", ["Other 0"], runtimes: [failing]);
        }

        // a lookup that fails with `EAI_SYSTEM` (-11) while `errno` holds 0: the error of the number 0, `Other`, as S9 gives such a
        // lookup the number in `errno` and S1 gives `Other` to a number of no kind, where the 0 was read as a descriptor, the bind's
        // check of it closing standard input and the connection made on it
        var system = ListTests.Edited(("runtime/linux/linux.kz", lookup, "*__errno_location() = 0\n        int looked = -11"));
        const string both = failed + "match TcpStream.Connect(\"name.invalid:80\") {\n    TcpStream => print(\"connected\")\n    IoError e => print(\"{e.Kind} {e.Code}\")\n}\n";
        Ran(both, "socket-lookup-system", ["Other 0", "Other 0"], runtimes: [system]);

        // with `errno` holding 13, `EACCES`: the error of that number, `PermissionDenied`, as S1 gives it after Rust's `decode_error_kind`
        var denied = ListTests.Edited(("runtime/linux/linux.kz", lookup, "*__errno_location() = 13\n        int looked = -11"));
        Ran(both, "socket-lookup-errno", ["PermissionDenied 13", "PermissionDenied 13"], runtimes: [denied]);
    }

    /// <summary>
    /// What a bind on IPv6's loopback gives on this machine: the line of a program that bound it, the system's error where the machine has
    /// IPv6 and not that address, `EADDRNOTAVAIL` (99), or where the kernel has no IPv6 at all and no <c>/proc/net/if_inet6</c>, the
    /// error of the socket, `EAFNOSUPPORT` (97), to which Rust gives no kind.
    /// </summary>
    private static string Loopback6(string bound)
    {
        var inet6 = File.Exists("/proc/net/if_inet6");
        return inet6 && File.ReadAllText("/proc/net/if_inet6").Contains("00000000000000000000000000000001", StringComparison.Ordinal) ? bound
            : inet6 ? "AddressNotAvailable 99" : "Other 97";
    }

    [Fact]
    public void A_literal_of_ipv6_binds_where_the_machine_has_its_loopback()
    {
        // `[::1]` is read by `inet_pton` into an address of IPv6 (S9); a machine without that address, or without IPv6, gives the system's error
        const string text = "match TcpListener.Bind(\"[::1]:0\") {\n    TcpListener l => print(l.Port > 0)\n    IoError e => print(\"{e.Kind} {e.Code}\")\n}\n";
        Ran(text, "socket-ipv6", [Loopback6("true")]);
    }

    [Fact]
    public void A_listener_on_the_wildcard_of_ipv6_takes_a_connection_of_ipv4_where_the_dual_stack_is_on()
    {
        // `[::]` binds every interface of IPv6, and Linux's dual stack, on where `net.ipv6.bindv6only` is 0, its default, gives such a socket the
        // connections of IPv4 too, as Rust's listener gets them, since neither sets `IPV6_V6ONLY` (S9); with the stack off the connection is
        // refused, and without IPv6 the socket is not made
        const string text = """
            match TcpListener.Bind("[::]:0") {
                TcpListener l => {
                    match TcpStream.Connect("127.0.0.1:{l.Port}") {
                        TcpStream => print("connected")
                        IoError e => print("{e.Kind} {e.Code}")
                    }
                }
                IoError e => print("{e.Kind} {e.Code}")
            }

            """;
        var expected = !File.Exists("/proc/net/if_inet6") ? "Other 97"
            : File.ReadAllText("/proc/sys/net/ipv6/bindv6only").Trim() == "0" ? "connected" : "ConnectionRefused 111";
        Ran(text, "socket-dual-stack", [expected]);
    }

    [Fact]
    public void A_build_for_windows_binds_a_listener_with_no_IPV6_V6ONLY_so_that_one_on_the_wildcard_of_ipv6_takes_ipv6_alone()
    {
        // S9 (section 12): the runtime of Windows binds a listener
        // with no `setsockopt` of `IPV6_V6ONLY` (the option 27 at the level `IPPROTO_IPV6`, 41), so that a listener on `[::]` takes IPv6
        // alone there, Windows's default, as Rust 1.82's `TcpListener::bind` leaves the option; read in the IR of a build for Windows,
        // whose function that binds (`Attempt`) calls `bind` and `listen`, the control
        var socket = Compile("match TcpListener.Bind(\"[::]:0\") {\n    TcpListener => print(\"bound\")\n    IoError e => print(e)\n}\n", Builder.CheckRuntime(Target.Windows));
        Assert.True(socket.Program is not null, string.Join("; ", socket.Diagnostics.Sorted));
        var ir = socket.Program.Ir.ReplaceLineEndings("\n");
        var attempt = SysBody(ir, "Attempt");
        Assert.Contains("call i32 @bind(", attempt, StringComparison.Ordinal);
        Assert.Contains("call i32 @listen(", attempt, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"@setsockopt\([^\n)]*\bi32 27\b", ir);
    }

    [Fact]
    public void A_build_for_windows_counts_a_write_on_a_standard_handle_not_given_as_written_and_reads_a_listing_s_failure_before_its_free()
    {
        // A1 *(assumed)*: the runtime of Windows counts a write of `print` or `eprint` whose standard
        // handle the caller did not give, which `WriteFile` refuses with `ERROR_INVALID_HANDLE` (6), as written whole (`WrittenOut`, by `WriteOut`),
        // as Linux counts one that fails with `EBADF`; and `ListDirectory` reads the failure of `FindFirstFileW` (`Failed`) before it gives back the
        // path's memory (`WideFree`), as every other call on a path reads it before its free (the reading's entry 12 (b)). Read in the IR of a build
        // for Windows; its run is NOT RUN here
        var windows = Compile(EveryFileCall, Builder.CheckRuntime(Target.Windows));
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var ir = windows.Program.Ir.ReplaceLineEndings("\n");
        Assert.Matches(@"call i64 @""?rt\.sys\.WrittenOut\b", SysBody(ir, "WriteOut"));
        var writtenOut = SysBody(ir, "WrittenOut");
        Assert.Matches(@"call i64 @""?rt\.sys\.Failed\b", writtenOut);
        Assert.Matches(@"icmp eq i64 %[\w.]+, -6\b", writtenOut);
        var listing = SysBody(ir, "ListDirectory");
        var failed = System.Text.RegularExpressions.Regex.Match(listing, @"call i64 @""?rt\.sys\.Failed\b");
        var freed = System.Text.RegularExpressions.Regex.Match(listing, @"call \w+ @""?rt\.sys\.WideFree\b");
        Assert.True(failed.Success && freed.Success && failed.Index < freed.Index, $"Failed at {failed.Index}, WideFree at {freed.Index}");
    }

    [Fact]
    public void A_literal_of_ipv6_takes_a_scope_id_and_one_whose_port_has_a_sign_is_looked_up_as_rust_looks_it_up()
    {
        // Rust's parse of a socket address reads `[host%scope]:port`, a `u32` after the `%` and digits alone in the port; where it fails,
        // Rust looks the host up as it is written, and `[::1]` is no name, so each lookup fails before a socket is made (S9)
        const string text = """
            void Try(string address) {
                match TcpListener.Bind(address) {
                    TcpListener => print("bound")
                    IoError e => print("{e.Kind} {e.Code}")
                }
            }

            Try("[::1]:+0")
            Try("[::1%x]:0")
            Try("[::1%]:0")
            Try("[::1%4294967296]:0")
            Try("[::1%1]:0")
            Try("[::1%4294967295]:00000")

            """;
        Ran(text, "socket-ipv6-scope", ["NotFound 0", "NotFound 0", "NotFound 0", "NotFound 0", Loopback6("bound"), Loopback6("bound")]);
    }

    [Fact]
    public void A_write_to_a_connection_whose_peer_closed_it_is_a_broken_pipe_and_raises_no_signal()
    {
        // the runtime ignores `SIGPIPE` at its start (section 2), so a write fails with `EPIPE` (32), `BrokenPipe`, as in Rust, and does not end the
        // process by the signal: the first write after the peer's close is taken by the system, the peer answers it with a reset, and a later one fails
        const string text = """
            void | IoError Broken() {
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                server.Close()
                mut writes = 0
                mut failed = false
                while !failed && writes < 1000 {
                    client.Write("x".Bytes) else {
                        IoError e => {
                            print("{e.Kind} {e.Code}")
                            failed = true
                        }
                    }

                    writes = writes + 1
                }

                print(writes > 1)
            }

            Broken() else {
                IoError e => print(e)
            }

            """;
        Ran(text, "socket-broken-pipe", ["BrokenPipe 32", "true"]);
    }

    [Fact]
    public void A_write_past_the_process_s_limit_for_the_size_of_a_file_is_an_error_and_raises_no_signal()
    {
        // S4, A1 (issue 45): the runtime ignores `SIGXFSZ` at its start, whose default ends the program with a core dump, so that a write of
        // which the limit leaves no byte fails with `EFBIG` (27), `FileTooLarge`: a `Write` gives it, and a `print` to such a file raises
        // `print-failed`. The control is the write under no limit
        const string text = """
            void | IoError Run() {
                f = File.Create("big.bin")
                mut b = Bytes()
                for i in 0..<100000 {
                    b.Add(1)
                }

                f.Write(b)
                print("written")
            }

            Run() else {
                IoError e => print("{e.Kind} {e.Code}, {e}")
            }

            """;
        Ran(text, "file-size-free", ["written"]);
        Ran(text, "file-size-limit", ["FileTooLarge 27, file too large: big.bin"], setup: "ulimit -f 8");
        const string prints = """
            line = "a line of forty characters, and no more"
            for i in 0..<5000 {
                print(line)
            }

            """;
        Ran(prints, "print-size-limit", [], setup: "ulimit -f 8 && exec > printed.txt", code: 1, error: "error: print-failed at program.kz:3\n");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void An_actor_writes_a_file_in_a_program_whose_top_level_code_has_a_block_of_on_crash(int threads)
    {
        // U33, S4 (issue K1225): the first `spawn` with a block gives the main thread the begin of the writes it makes itself, and with one
        // thread the actors run on it: a write of an actor there read the record of a worker, which the main thread has none of, and the
        // program ended with the system's signal. A corpus case runs with one count of threads, this program with both
        const string text = """
            actor Writer {
                pub int | IoError Write() {
                    f = File.Create("beside-block.txt")
                    f.Write("written".Bytes)
                    f.Close()
                    return File.ReadAll("beside-block.txt").Count
                }
            }

            w = spawn Writer() on crash (e) {
                stop
            }

            match w.Write() {
                int count => print(count)
                IoError e => print(e)
            }

            """;
        Ran(text, $"file-beside-block-{threads}", ["7"], setup: $"export KURZ_THREADS={threads}");
    }

    [Fact]
    public void A_connection_that_accept_gave_names_its_listener_s_address_in_its_errors()
    {
        const string text = """
            void | IoError Named() {
                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                server = listener.Accept()
                server.Close()
                mut buffer = Bytes()
                match server.Read(mut buffer, 1) {
                    int => print("read")
                    IoError e => print(e)
                }

                client.Close()
            }

            Named() else {
                IoError e => print(e)
            }

            """;
        Ran(text, "socket-accepted-path", ["other (os error 9): 127.0.0.1:0"]);
    }

    // ---- the time bounds of sockets (S9) -------------------------------------------------------------------

    /// <summary>
    /// A program that reads the time of the reads (<c>SO_RCVTIMEO</c>, 20) and of the writes (<c>SO_SNDTIMEO</c>, 21) of a descriptor back
    /// by <c>getsockopt</c>, as its seconds and microseconds: the descriptors 4, 5 and 6 are the listener, the stream <c>Connect</c> made
    /// and the one <c>Accept</c> gave, the three the program opens after its poller's, 3, which the first socket makes.
    /// </summary>
    private const string Bounds = """
        extern "C" {
            int getsockopt(int fd, int level, int name, void* value, int* length)
            void* malloc(long size)
            void free(void* p)
        }

        string Bound(int fd, int option) {
            mut long seconds = -1
            mut long micros = -1
            raw {
                void* time = malloc(16)
                mut int length = 16
                if getsockopt(fd, 1, option, time, &length) == 0 {
                    seconds = *Ptr<long>(time)
                    micros = *Ptr<long>(Ptr<byte>(time) + 8)
                }

                free(time)
            }

            return "{seconds} {micros}"
        }

        void | IoError Bounds() {
            listener = TcpListener.Bind("127.0.0.1:0")
            client = TcpStream.Connect("127.0.0.1:{listener.Port}")
            server = listener.Accept()
            mut fd = 4
            while fd <= 6 {
                print("{Bound(fd, 20)} {Bound(fd, 21)}")
                fd = fd + 1
            }

            listener.SetAcceptTimeout(2500000001ns)
            print("{Bound(4, 20)} {Bound(4, 21)}")
            second = TcpStream.Connect("127.0.0.1:{listener.Port}")
            accepted = listener.Accept()
            print("{Bound(8, 20)} {Bound(8, 21)}")
            listener.SetAcceptTimeout(null)
            print(Bound(4, 20))
            second.Close()
            accepted.Close()
            client.SetReadTimeout(1500000001ns)
            client.SetWriteTimeout(1ns)
            print(Bound(5, 20))
            print(Bound(5, 21) != "0 0")
            client.SetWriteTimeout(2s)
            print(Bound(5, 21))
            client.SetReadTimeout(null)
            print(Bound(5, 20))
            client.Close()
            server.Close()
        }

        Bounds() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void A_stream_waits_5_seconds_by_default_a_listener_without_a_bound_and_a_setter_sets_the_time_as_rust_does()
    {
        // S9: the stream `Connect` made and the one `Accept` gave read and write with a bound of 5 seconds, and the listener has none, so
        // that `Accept` waits; a listener's own time bounds its `accept`, `SO_RCVTIMEO`, and a stream it then gives still gets the
        // default, which Linux would otherwise copy from the listener; a time cut down to whole microseconds, as Rust's `set_timeout` cuts it, which Linux keeps in its own ticks,
        // rounding a part of one up, so that 1.5 s and 1 ns read back as 1.5 s and a 1 ns that rounded up would not; a positive time that
        // comes to no microsecond raised to 1, a bound and not none; and `null` no bound
        string[] lines(string seconds) => ["0 0 0 0", $"{seconds} 0 {seconds} 0", $"{seconds} 0 {seconds} 0", "2 500000 0 0", $"{seconds} 0 {seconds} 0", "0 0", "1 500000", "true", "2 0", "0 0"];
        Ran(Bounds, "socket-bounds", lines("5"), grants: ["raw", "native"]);

        // the positive control: the default the runtime sets, 7 seconds, read back as 7
        var seven = ListTests.Edited(("runtime/linux/linux.kz", "long DefaultBound() => 5000000000", "long DefaultBound() => 7000000000"));
        Ran(Bounds, "socket-bounds-seven", lines("7"), runtimes: [seven], grants: ["raw", "native"]);
    }

    /// <summary>
    /// A listener whose queue of 128 connections that wait is full, and connections to it until one is not made: what it was, and
    /// whether all of it took less than 2 seconds. The queue fills on Linux's defaults: the 128 a listener asks for, within
    /// <c>somaxconn</c>, and <c>tcp_abort_on_overflow</c> at 0; a kernel that took every connection ends the loop at 1000 with no line
    /// of an error.
    /// </summary>
    private const string Full = """
        void | IoError Full() {
            listener = TcpListener.Bind("127.0.0.1:0")
            mut held = List<TcpStream>()
            mut timedOut = false
            start = timestamp.Now
            while !timedOut && held.Count < 1000 {
                match TcpStream.Connect("127.0.0.1:{listener.Port}") {
                    TcpStream s => held.Add(s)
                    IoError e => {
                        print("{e.Kind} {e.Code}")
                        timedOut = true
                    }
                }
            }

            print(held.Count > 1)
            print(timestamp.Now - start < 2s)
        }

        Full() else {
            IoError e => print(e)
        }

        """;

    [Fact]
    public void The_first_form_of_connect_is_bounded_by_the_default_and_runs_out_with_timed_out_and_the_number_0()
    {
        // S9: Linux drops the connection that finds its listener's queue full, with `tcp_abort_on_overflow` at 0, its default (at 1 it
        // refuses the connection), so that it waits; the first form of `Connect` waits the
        // default bound, here 100 ms, and gives `TimedOut` with the number 0, as Rust's `connect_timeout` gives no error of the system
        var short_ = ListTests.Edited(("runtime/linux/linux.kz", "long DefaultBound() => 5000000000", "long DefaultBound() => 100000000"));
        Ran(Full, "socket-connect-default", ["TimedOut 0", "true", "true"], runtimes: [short_]);
    }

    [Fact]
    public void A_connect_to_a_name_ends_within_one_bound_over_its_addresses()
    {
        // S9 (section 12: one bound shared by every address a name gives; its cost is that a first address that never answers spends
        // the whole bound, and the later addresses are not tried): a lookup that asks for every type of socket gives `127.1` three
        // times (a stream, a datagram and a raw socket), each a connection to the full queue; the call ends with the one bound, 500
        // ms, not three times it. What this shows is the call's end, not how the bound is shared: where the first address runs out of
        // time, the stop after it alone, or the shared bound alone, ends the call as the two together do, so a bound for each address
        // with the stop is not told apart here; it differs only where an earlier address fails in another way after it spent part of
        // the time, and no case makes one fail so
        const string text = """
            void | IoError Shared() {
                listener = TcpListener.Bind("127.0.0.1:0")
                mut held = List<TcpStream>()
                mut full = false
                while !full && held.Count < 1000 {
                    match TcpStream.Connect("127.0.0.1:{listener.Port}", 100ms) {
                        TcpStream s => held.Add(s)
                        IoError => full = true
                    }
                }

                start = timestamp.Now
                match TcpStream.Connect("127.1:{listener.Port}", 500ms) {
                    TcpStream => print("connected")
                    IoError e => print("{e.Kind} {e.Code}")
                }

                print(timestamp.Now - start < 1s)
            }

            Shared() else {
                IoError e => print(e)
            }

            """;
        var every = ListTests.Edited(("runtime/linux/linux.kz", "*Ptr<int>(held + 72) = 1", "*Ptr<int>(held + 72) = 0"));
        Ran(text, "socket-connect-shared", ["TimedOut 0", "true"], runtimes: [every]);
    }

    [Fact]
    public void Eagain_is_timed_out_on_a_stream_s_read_and_write_and_a_listener_s_accept_alone()
    {
        // S9: a call on a blocking socket whose time ran out returns `EAGAIN` (11), which a stream's read and write give as `TimedOut`
        // with the system's number (section 12), and a listener's `Accept` too (assumed); every other `EAGAIN`, a file's read and
        // write here, keeps Rust's `WouldBlock` (assumed): through a runtime whose every read, write and `accept` gives it
        const string text = """
            void | IoError Again() {
                created = File.Create("again.txt")
                created.Write("x".Bytes) else {
                    IoError e => print("{e.Kind} {e.Code}")
                }

                f = File.Open("again.txt")
                File.Delete("again.txt")
                mut buffer = Bytes()
                match f.Read(mut buffer, 1) {
                    int => print("read")
                    IoError e => print("{e.Kind} {e.Code}")
                }

                listener = TcpListener.Bind("127.0.0.1:0")
                client = TcpStream.Connect("127.0.0.1:{listener.Port}")
                match client.Read(mut buffer, 1) {
                    int => print("read")
                    IoError e => print("{e.Kind} {e.Code}")
                }

                client.Write("x".Bytes) else {
                    IoError e => print("{e.Kind} {e.Code}")
                }

                match listener.Accept() {
                    TcpStream => print("accepted")
                    IoError e => print("{e.Kind} {e.Code}")
                }
            }

            Again() else {
                IoError e => print(e)
            }

            """;
        var again = ListTests.Edited(
            ("runtime/linux/linux.kz", "pub long ReadFile(int fd, byte* bytes, long count) {\n", "pub long ReadFile(int fd, byte* bytes, long count) {\n    if count >= 0 {\n        return -11\n    }\n\n"),
            ("runtime/linux/linux.kz", "pub long WriteFile(int fd, byte* bytes, long count) {\n", "pub long WriteFile(int fd, byte* bytes, long count) {\n    if count >= 0 {\n        return -11\n    }\n\n"),
            ("runtime/linux/linux.kz", "pub long Accept(int fd) {\n", "pub long Accept(int fd) {\n    if fd >= 0 {\n        return -11\n    }\n\n"));
        Ran(text, "socket-eagain", ["WouldBlock 11", "WouldBlock 11", "TimedOut 11", "TimedOut 11", "TimedOut 11"], runtimes: [again]);
    }

    private const string Buffered = """
        void | IoError | InvalidUtf8 Show() {
            mut content = Bytes()
            mut i = 0
            while i < 8191 {
                content.Add(byte(97))
                i = i + 1
            }

            // the `\r` is the last byte of the first 8 KiB the buffer reads, and the `\n` after it the first of the next
            content.AddRange("\r\n".Bytes)
            i = 0
            while i < 20000 {
                content.Add(byte(98))
                i = i + 1
            }

            content.AddRange("\nc\nend\r".Bytes)
            File.WriteAll("lines-buffer.txt", content)
            f = File.Open("lines-buffer.txt")
            File.Delete("lines-buffer.txt")
            for line in f.Lines() {
                print("{line.Bytes.Count} {line.Contains('\r')}")
            }
        }

        Show() else {
            IoError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_line_is_whole_across_the_buffer_s_reads_and_a_carriage_return_in_front_of_a_line_break_in_the_next_read_is_not_part_of_it()
    {
        // S16: a `\r\n` split by the end of the buffer's 8 KiB, a line longer than two reads of it, and a last line whose `\r` no `\n`
        // follows, which keeps it
        Ran(Buffered, "lines-buffer", ["8191 false", "20000 false", "1 false", "4 true"]);

        // the positive control: the same bytes with the `\r\n` one byte earlier, inside the first read
        Ran(Buffered.Replace("i < 8191", "i < 8190", StringComparison.Ordinal), "lines-buffer-inside", ["8190 false", "20000 false", "1 false", "4 true"]);
    }

    [Fact]
    public void The_arms_after_the_block_of_a_loop_over_lines_read_what_the_code_around_them_reads()
    {
        // S16: a variable that a statement of a `parallel` block reads in such an arm alone (Z5), and the type of a generic function (T33)
        const string text = """
            string | IoError Kind<T>(T v) {
                f = File.Open("lines-arms.txt")
                for line in f.Lines() {
                    print(line)
                } else {
                    IoError => { return "io" }
                    InvalidUtf8 => {
                        match T.Kind {
                            TypeKind.Int => { return "a number" }
                            else => { return "no number" }
                        }
                    }
                }

                return "none"
            }

            void | IoError Go(string word) {
                File.WriteAll("lines-arms.txt", [byte(255)])
                print("{Kind(7)}, {Kind("seven")}")
                parallel {
                    if word.Bytes.Count == 0 {
                        print("empty")
                    }

                    if true {
                        f = File.Open("lines-arms.txt")
                        for line in f.Lines() {
                            print(line)
                        } else {
                            IoError => print("io")
                            InvalidUtf8 => print(word)
                        }
                    }
                }

                File.Delete("lines-arms.txt")
            }

            Go("not text") else {
                IoError e => print(e)
            }

            """;
        Ran(text, "lines-arms", ["a number, no number", "not text"]); // one statement prints alone, since two that run beside each other print in either order
    }

    private const string Closed = """
        void | IoError | InvalidUtf8 Show() {
            File.WriteAll("lines-closed.txt", "one\ntwo\n".Bytes)
            f = File.Open("lines-closed.txt")
            File.Delete("lines-closed.txt")
            for line in f.Lines() {
                print(line)
                break
            }

            f.Close()
            for line in f.Lines() {
                print(line)
            } else {
                IoError e => print(e.Code)
            }

            mut buffer = Bytes()
            print(f.Read(mut buffer, 4) else {
                IoError e => -e.Code
            })
        }

        Show() else {
            IoError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_close_gives_up_the_bytes_the_buffer_holds_so_a_pull_and_a_read_after_it_are_the_system_s_error_9()
    {
        // S5, S16: `EBADF`, though the buffer still held the second line
        Ran(Closed, "lines-closed", ["one", "9", "-9"]);

        // the positive control: without the close the second loop takes the line the buffer held, and the read finds the end
        Ran(Closed.Replace("    f.Close()\n", "", StringComparison.Ordinal), "lines-closed-open", ["one", "two", "0"]);
    }

    private const string ClosedInBlock = DescriptorOpen + """
        void | IoError | InvalidUtf8 Show() {
            File.WriteAll("lines-closed-block.txt", "one\ntwo\n".Bytes)
            f = File.Open("lines-closed-block.txt")
            File.Delete("lines-closed-block.txt")
            for line in f.Lines() {
                print(line)
                f.Close()
                // the file's descriptor, the program's first
                print(Open(3))
            } else {
                IoError e => print(e.Code)
            }
        }

        Show() else {
            IoError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_close_in_the_block_of_a_loop_over_the_lines_releases_the_descriptor_at_once_and_the_next_pull_is_the_system_s_error_9()
    {
        // S5: the loop is in flight while it pulls a line and not while its block runs, so the close in the block finds no call in
        // flight and releases the descriptor at once, and the next pull is `EBADF`, though the buffer still held the second line
        Ran(ClosedInBlock, "lines-closed-block", ["one", "false", "9"], grants: ["raw", "native"]);

        // the positive control: without the close the descriptor stays open, and the loop takes the line the buffer held
        Ran(ClosedInBlock.Replace("        f.Close()\n", "", StringComparison.Ordinal), "lines-closed-block-open", ["one", "true", "two", "true"], grants: ["raw", "native"]);
    }

    // S16, O5: three loops over the lines of the working directory, whose read fails, each opened by a path made while the program runs,
    // of which the `IoError` of the failed pull holds a count (`Fail`) that the arm taking it lets go of at its end, as the arm of a
    // call's `else` does
    private const string FailedPulls = """
        int Lines() {
            mut t = 0
            path = "x".Replace("x", ".")
            f = File.Open(path) else {
                IoError => return 100
            }

            for line in f.Lines() {
                t = t + line.Bytes.Count
            } else {
                IoError e => {
                    t = e.Path.Bytes.Count
                }

                InvalidUtf8 => {
                    t = 2
                }
            }

            return t
        }

        int Run() => Lines() + Lines() + Lines()

        """;

    [Fact]
    public void The_case_an_arm_of_the_else_after_a_loop_over_the_lines_takes_is_let_go_of_once_at_the_arm_s_end()
    {
        // the rounds on this machine's allocator and on the fenced one, where no read of the case follows its release; on Windows, the
        // refusal of a call on a file
        Ran(FailedPulls + "print(Run())\nprint(Run())\n", "lines-failed", ["3", "3"]);
        if (Builder.HostTarget == Target.Windows)
        {
            // the count reads `HttpServer.Live`, which the standard library has under the counting allocator alone, while the refusal
            // of `Ran` compiles the program with this machine's
            return;
        }

        // the blocks live across a second round, after one that warmed it up, under the allocator that counts them (`ActorTests.Blocks`)
        const string counted = "sum = Run()\nbefore = HttpServer.Live()\nagain = Run()\nprint(\"{sum + again} {HttpServer.Live() - before}\")\n";
        Ran(FailedPulls + counted, "lines-failed-freed", ["6 0"], runtimes: [ActorTests.Blocks.Value]);
    }

    private const string Held = """
        void | IoError | InvalidUtf8 Show() {
            File.WriteAll("lines-held.txt", "one\ntwo\nthree\n".Bytes)
            File.WriteAll("lines-other.txt", "other\n".Bytes)
            mut f = File.Open("lines-held.txt")
            for line in f.Lines() {
                // the loop holds the file it started with, which this assignment lets go of
                f = File.Open("lines-other.txt")
                print(line)
            }

            for line in f.Lines() {
                print(line)
            }

            File.Delete("lines-held.txt")
            File.Delete("lines-other.txt")
        }

        Show() else {
            IoError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_loop_over_the_lines_holds_its_file_so_an_assignment_in_its_block_lets_go_of_no_block_it_reads()
    {
        // S16, S5: under the fenced allocator a read of the handle's block or of its buffer after either was freed ends the process
        Ran(Held, "lines-held", ["one", "two", "three", "other"]);

        // the positive control: without the assignment the second loop finds the first file at its end
        Ran(Held.Replace("        f = File.Open(\"lines-other.txt\")\n", "", StringComparison.Ordinal), "lines-held-kept", ["one", "two", "three"]);
    }

    /// <summary>A program that makes every call on a file and a directory, and a loop over a file's lines (S2 to S8, S15, S16, S24, S27, S29, S38, S39).</summary>
    private const string EveryFileCall = """
        void | IoError | InvalidUtf8 All() {
            File.WriteAll("all.txt", "one\n".Bytes)
            mut f = File.Open("all.txt")
            mut into = Bytes()
            f.Read(mut into, 2)
            f.Fill(mut into)
            f.Consume(1)
            f.Seek(0)
            for line in f.Lines() {
                print(line)
            }

            f.Close()
            g = File.Create("other.txt")
            g.Write(into)
            g.Close()
            print(File.ReadAll("all.txt"))
            print(File.ReadAllLines("all.txt"))
            print(File.Size("all.txt"))
            print(File.Exists("all.txt"))
            print(File.Modified("all.txt"))
            File.Rename("other.txt", "moved.txt")
            File.Delete("moved.txt")
            Directory.Create("tree/inner")
            print(Directory.List("tree"))
            File.CreateSymbolicLink("tree/file", "all.txt")
            Directory.CreateSymbolicLink("tree/folder", "inner")
            print(File.LinkTarget("tree/file"))
            print(File.Kind("tree/folder"))
            Directory.Delete("tree/folder")
            Directory.Delete("tree/inner")
            Directory.CreateNew("tree/new")
            File.SetUnixFileMode("tree", File.GetUnixFileMode("tree"))
        }

        All() else {
            IoError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_build_for_windows_ends_the_creation_of_a_directory_at_the_root_of_a_prefix_with_other_as_rust_ends_it()
    {
        // S8 with section 12 (`Directory.Create` "as Rust's `fs::create_dir_all`"; issue K825): in a build for Windows the walk of the
        // creation of a directory ends at the root of the path, a prefix `Prefix` reads, a drive's, a share's, a verbatim one or a
        // device's, and the separator after it, which Rust 1.82's `Path::parent` gives no parent, read once for a call (`RootBytes`),
        // so that a `NotFound` of the root's creation, on a drive or a share that is not there, ends the walk with -4099, `Other` with
        // the number 0, where Rust's `create_dir_all` gives `Uncategorized`; nothing here runs on Windows, and
        // `ChildTests.On_windows_the_creation_of_a_directory_ends_its_walk_at_the_root_of_a_prefix_as_rust_s_path_parent_ends_it` runs
        // the walk on this machine
        var windows = Compile(EveryFileCall, Builder.CheckRuntime(Target.Windows));
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var ir = windows.Program.Ir.ReplaceLineEndings("\n");
        Assert.Matches(@"call i64 @""?rt\.sys\.Created\b", SysBody(ir, "CreateDirectories"));
        var made = SysBody(ir, "Created");
        Assert.Matches(@"call i64 @""?rt\.sys\.RootBytes\b", made);
        Assert.Contains("i64 -4099", made, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_for_windows_lays_out_each_call_on_a_file_through_the_calls_of_windows_and_each_call_on_a_socket_through_winsock()
    {
        // S11: every call on a file or a directory and a loop over a file's lines are laid out for Windows, and reach the calls of
        // kernel32 through the runtime of Windows, its read and its write by names of their own (`Emitter.WindowsNames`, R16); the
        // build for Linux reaches none of them
        var windows = Compile(EveryFileCall, Builder.CheckRuntime(Target.Windows));
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var linux = Compile(EveryFileCall, Builder.CheckRuntime(Target.Linux));
        Assert.True(linux.Program is not null, string.Join("; ", linux.Diagnostics.Sorted));
        string[] calls = ["@CreateFileW(", "@ReadFile(", "@WriteFile(", "@SetFilePointerEx(", "@CloseHandle(", "@GetFileSizeEx(", "@GetFileInformationByHandle(",
            "@DeleteFileW(", "@MoveFileExW(", "@CreateDirectoryW(", "@RemoveDirectoryW(", "@FindFirstFileW(", "@FindNextFileW(", "@GetFullPathNameW(", "@MultiByteToWideChar(", "@WideCharToMultiByte(",
            "@SetFileInformationByHandle(", "@FindClose(", "@CreateSymbolicLinkW(", "@DeviceIoControl(", "@GetFileInformationByHandleEx("];
        foreach (var call in calls)
        {
            Assert.Contains(call, windows.Program.Ir, StringComparison.Ordinal);
            Assert.DoesNotContain(call, linux.Program.Ir, StringComparison.Ordinal);
        }

        // a call on a socket, a listener's bind, a stream's read and a listener's close among them, is laid out there too, and reaches
        // the calls of Winsock and the poll of the driver of Winsock through the runtime of Windows, which the build for Linux reaches
        // none of
        string[] sockets = [
            "print(1)\nmatch TcpListener.Bind(\"127.0.0.1:0\") {\n    TcpListener => print(\"bound\")\n    IoError e => print(e)\n}\n",
            "void | IoError Take() {\n    s = TcpStream.Connect(\"127.0.0.1:1\")\n    mut into = Bytes()\n    s.Read(mut into, 1)\n}\n\nTake() else {\n    IoError e => print(e)\n}\n",
            "void | IoError Shut() {\n    l = TcpListener.Bind(\"127.0.0.1:0\")\n    l.Close()\n}\n\nShut() else {\n    IoError e => print(e)\n}\n",
        ];
        string[][] reached = [["@WSAStartup(", "@WSASocketW(", "@ioctlsocket("], ["@WSARecv("], []];
        foreach (var (text, own) in sockets.Zip(reached))
        {
            var socket = Compile(text, Builder.CheckRuntime(Target.Windows));
            Assert.True(socket.Program is not null, string.Join("; ", socket.Diagnostics.Sorted));
            var plain = Compile(text, Builder.CheckRuntime(Target.Linux));
            Assert.True(plain.Program is not null, string.Join("; ", plain.Diagnostics.Sorted));
            foreach (var call in own.Concat(["@closesocket(", "@NtDeviceIoControlFile("]))
            {
                Assert.Contains(call, socket.Program.Ir, StringComparison.Ordinal);
                Assert.DoesNotContain(call, plain.Program.Ir, StringComparison.Ordinal);
            }

            Assert.Contains("ws2_32", socket.Program.Libraries);
            Assert.Contains("ntdll", socket.Program.Libraries);
        }
    }

    [Fact]
    public void A_build_for_windows_that_makes_no_socket_reaches_no_call_of_winsock_and_links_no_ws2_32()
    {
        // S11 (issue K775): a program for Windows that makes no socket, one that prints and one that makes every call on a file, reaches
        // no call of Winsock and links no `ws2_32`, as Rust's standard library on Windows imports nothing of Winsock into a program that
        // uses no socket: a call on a handle and the poller reach the calls on a socket through the function the runtime's first socket
        // stores (`SocketCall` in `runtime/windows/`), and the pool's thread and the drop of a job reach the lookup of a name and the
        // list it gave through the function the lookup stores in its job (`LookupCall`), which a program that makes a socket reaches,
        // a listener's bind reaching a read, a write, a close, a shutdown and a `select` of a socket, `getaddrinfo` and `freeaddrinfo`
        // with it
        foreach (var text in new[] { "print(1)\n", EveryFileCall })
        {
            var plain = Compile(text, Builder.CheckRuntime(Target.Windows));
            Assert.True(plain.Program is not null, string.Join("; ", plain.Diagnostics.Sorted));
            Assert.Contains("kernel32", plain.Program.Libraries);
            Assert.DoesNotContain("ws2_32", plain.Program.Libraries);
            foreach (var call in new[] { "@WSA", "@closesocket(", "@shutdown(", "@select(", "@getaddrinfo(", "@freeaddrinfo(" })
            {
                Assert.DoesNotContain(call, plain.Program.Ir, StringComparison.Ordinal);
            }
        }

        var socket = Compile("match TcpListener.Bind(\"127.0.0.1:0\") {\n    TcpListener => print(\"bound\")\n    IoError e => print(e)\n}\n", Builder.CheckRuntime(Target.Windows));
        Assert.True(socket.Program is not null, string.Join("; ", socket.Diagnostics.Sorted));
        Assert.Contains("ws2_32", socket.Program.Libraries);
        foreach (var call in new[] { "@WSARecv(", "@WSASend(", "@closesocket(", "@shutdown(", "@select(", "@getaddrinfo(", "@freeaddrinfo(" })
        {
            Assert.Contains(call, socket.Program.Ir, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_call_on_a_closed_handle_gives_the_code_of_a_handle_that_is_not_open_on_each_system()
    {
        // S5 with S1: the result a call on a handle a `Close` marked gives is Linux's `EBADF`, 9,
        // in a build for Linux and Windows's `ERROR_INVALID_HANDLE`, 6, in a build for Windows, which the closed handle's helper
        // returns and its `IoError` reads; and the last value that lets go of a file closes it on each system
        const string text = "void | IoError Twice() {\n    f = File.Create(\"twice.txt\")\n    f.Close()\n    f.Close()\n}\n\nTwice() else {\n    IoError e => print(e)\n}\n";
        foreach (var (target, code, other) in new[] { (Target.Linux, "-9", "-6"), (Target.Windows, "-6", "-9") })
        {
            var ir = Compile(text, Builder.CheckRuntime(target)).Program!.Ir.ReplaceLineEndings("\n");
            var helper = Body(ir, "@\"close.handle\"(ptr %a0, i1 %a1)");
            Assert.Contains($"ret i64 {code}\n", helper, StringComparison.Ordinal);
            Assert.DoesNotContain($"ret i64 {other}\n", helper, StringComparison.Ordinal);
            var release = Body(ir, "@\"release.File\"(ptr %a0)");
            Assert.Contains("CloseFile", release, StringComparison.Ordinal);
            Assert.DoesNotContain("unreachable", release, StringComparison.Ordinal);
        }
    }

    /// <summary>The body of the function of the IR whose head ends with <paramref name="head"/>, to its closing brace.</summary>
    private static string Body(string ir, string head)
    {
        var start = ir.IndexOf(head, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {head} in the IR");
        return ir[start..ir.IndexOf("\n}", start, StringComparison.Ordinal)] + "\n";
    }

    [Fact]
    public void A_build_for_windows_lays_out_the_cases_of_files_and_of_sockets()
    {
        // S11: read on every system from the runtime of Windows, the cases of the corpus that a build for Windows says `not supported` to
        // and a build for Linux builds are none, at standard input, at a program run or at a call on a socket; the cases whose program
        // reaches a call on a file there are at least the 30 of files and directories that run there and the 9 that print a number of
        // Linux and run on Linux alone (their `system:` line), and those whose program opens a socket there at least the 72 cases of
        // sockets
        var windows = Builder.CheckRuntime(Target.Windows);
        var linux = Builder.CheckRuntime(Target.Linux);
        var refused = new List<string>(); // each case with what the build for Windows said
        var files = 0;
        var sockets = 0;
        foreach (var relativePath in CorpusTests.CaseFiles())
        {
            var header = CorpusTests.ReadCase(relativePath).Header;
            if (header.Expectation == Kurz.Compiler.Corpus.Expectation.Error)
            {
                continue;
            }

            var path = Path.Combine(CorpusTests.Root, "corpus", relativePath);
            var source = SourceText.FromBytes(relativePath, File.ReadAllBytes(path), out _)!.From(path);
            var compilation = Builder.Compile(source, header.Grants, windows, testBuild: header.Build != Kurz.Compiler.Corpus.BuildKind.Release, tests: header.Tests, ordered: header.OneThread);
            if (compilation.Program is null)
            {
                if (Builder.Compile(source, header.Grants, linux, testBuild: header.Build != Kurz.Compiler.Corpus.BuildKind.Release, tests: header.Tests, ordered: header.OneThread).Program is not null)
                {
                    refused.Add($"{relativePath}: {string.Join("; ", compilation.Diagnostics.Items.Select(d => d.Message))}");
                }
            }
            else if (compilation.Program?.Ir is { } ir)
            {
                files += ir.Contains("@CreateFileW(", StringComparison.Ordinal) ? 1 : 0;
                sockets += ir.Contains("@WSASocketW(", StringComparison.Ordinal) ? 1 : 0;
            }
        }

        Assert.Empty(refused);
        Assert.True(files >= 39, $"only {files} cases reach a call on a file in a build for Windows");
        Assert.True(sockets >= 72, $"only {sockets} cases open a socket in a build for Windows");
    }

    [Fact]
    public void The_runtime_of_windows_gives_a_code_of_windows_the_kind_rust_gives_it()
    {
        // S1: `ErrorKind` of the runtime of Windows is the table of Rust 1.82's `decode_error_kind`
        // for Windows (`library/std/src/sys/pal/windows/mod.rs`), each code of `winerror.h` and `winsock2.h` by its name, each kind's
        // abbreviation written out, `InvalidData` for -4096, which no code of Windows is, the kinds Linux's runtime gives -4097 and -4100,
        // and every other number `Other`, a lookup's `WSAHOST_NOT_FOUND` (11001) and its kin among them (S1)
        Dictionary<int, string> rust = new()
        {
            [5] = "PermissionDenied", // ERROR_ACCESS_DENIED
            [183] = "AlreadyExists", [80] = "AlreadyExists", // ERROR_ALREADY_EXISTS, ERROR_FILE_EXISTS
            [109] = "BrokenPipe", [232] = "BrokenPipe", // ERROR_BROKEN_PIPE, ERROR_NO_DATA
            [2] = "NotFound", [3] = "NotFound", [15] = "NotFound", [53] = "NotFound", [67] = "NotFound", // FILE_ and PATH_NOT_FOUND, INVALID_DRIVE, BAD_NETPATH, BAD_NET_NAME
            [123] = "InvalidFilename", [161] = "InvalidFilename", [206] = "InvalidFilename", // INVALID_NAME, BAD_PATHNAME, FILENAME_EXCED_RANGE
            [87] = "InvalidInput", // ERROR_INVALID_PARAMETER
            [8] = "OutOfMemory", [14] = "OutOfMemory", // NOT_ENOUGH_MEMORY, OUTOFMEMORY
            // SEM_TIMEOUT, WAIT_TIMEOUT, DRIVER_CANCEL_TIMEOUT, OPERATION_ABORTED, SERVICE_REQUEST_TIMEOUT, COUNTER_TIMEOUT, TIMEOUT,
            // RESOURCE_CALL_TIMED_OUT, CTX_MODEM_RESPONSE_TIMEOUT, CTX_CLIENT_QUERY_TIMEOUT, FRS_ERR_SYSVOL_POPULATE_TIMEOUT,
            // DS_TIMELIMIT_EXCEEDED, DNS_ERROR_RECORD_TIMED_OUT, IPSEC_IKE_TIMED_OUT, RUNLEVEL_SWITCH_TIMEOUT, RUNLEVEL_SWITCH_AGENT_TIMEOUT
            [121] = "TimedOut", [258] = "TimedOut", [594] = "TimedOut", [995] = "TimedOut", [1053] = "TimedOut", [1121] = "TimedOut", [1460] = "TimedOut",
            [5910] = "TimedOut", [7012] = "TimedOut", [7040] = "TimedOut", [8014] = "TimedOut", [8226] = "TimedOut", [9705] = "TimedOut", [13805] = "TimedOut",
            [15402] = "TimedOut", [15403] = "TimedOut",
            [120] = "Unsupported", // ERROR_CALL_NOT_IMPLEMENTED
            [1232] = "HostUnreachable", [1231] = "NetworkUnreachable",
            [267] = "NotADirectory", [336] = "IsADirectory", [145] = "DirectoryNotEmpty", // DIRECTORY, DIRECTORY_NOT_SUPPORTED, DIR_NOT_EMPTY
            [19] = "ReadOnlyFilesystem", [112] = "StorageFull", [39] = "StorageFull", // WRITE_PROTECT, DISK_FULL, HANDLE_DISK_FULL
            [132] = "NotSeekable", [1295] = "FilesystemQuotaExceeded", [223] = "FileTooLarge", [170] = "ResourceBusy", // SEEK_ON_DEVICE, DISK_QUOTA_EXCEEDED, FILE_TOO_LARGE, BUSY
            [1131] = "Deadlock", [17] = "CrossesDevices", [1142] = "TooManyLinks", // POSSIBLE_DEADLOCK, NOT_SAME_DEVICE, TOO_MANY_LINKS
            [10013] = "PermissionDenied", [10048] = "AddressInUse", [10049] = "AddressNotAvailable", [10053] = "ConnectionAborted", // WSAEACCES, WSAEADDRINUSE, WSAEADDRNOTAVAIL, WSAECONNABORTED
            [10061] = "ConnectionRefused", [10054] = "ConnectionReset", [10022] = "InvalidInput", [10057] = "NotConnected", // WSAECONNREFUSED, WSAECONNRESET, WSAEINVAL, WSAENOTCONN
            [10035] = "WouldBlock", [10060] = "TimedOut", [10065] = "HostUnreachable", [10050] = "NetworkDown", [10051] = "NetworkUnreachable", // WSAEWOULDBLOCK, WSAETIMEDOUT, WSAEHOSTUNREACH, WSAENETDOWN, WSAENETUNREACH
            [4096] = "InvalidData",
            [4097] = "InvalidInput", [4100] = "TimedOut", // the runtime's own of an address and a connection's bound, as Linux's (S9)
            [4104] = "WouldBlock", // the runtime's own of a lock another opening of the file holds (S32), whose code 33 Rust's table gives no kind
            [4106] = "Unsupported", // the runtime's own of the permissions of a file, which Windows has nothing for (S39)
            [4107] = "Unsupported", // the runtime's own of a wait for a key where standard input is no console (S41)
        };
        var text = File.ReadAllText(Path.Combine(CorpusTests.Root, "runtime", "windows", "windows.kz")).ReplaceLineEndings("\n");
        var start = text.IndexOf("pub IoKind ErrorKind(long failure) => match -failure {\n", StringComparison.Ordinal);
        Assert.True(start >= 0, "no `ErrorKind` in the runtime of Windows");
        var arms = text[start..text.IndexOf("\n}\n", start, StringComparison.Ordinal)].Split('\n').Skip(1).ToList();
        Assert.Equal("    else => IoKind.Other", arms[^1]);
        var table = arms[..^1].Select(a => System.Text.RegularExpressions.Regex.Match(a, "^    ([0-9]+) => IoKind\\.([A-Za-z]+)$")).ToList();
        Assert.All(table, m => Assert.True(m.Success, m.Value));
        Assert.Equal(rust.OrderBy(p => p.Key), table.Select(m => KeyValuePair.Create(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups[2].Value)).OrderBy(p => p.Key));
    }

    [Fact]
    public void A_build_for_windows_waits_on_a_socket_by_a_poll_of_the_driver_of_winsock_and_keeps_its_bound_in_the_options_of_winsock()
    {
        // S9, S10, S11 with section 6: in a build for Windows a read of a stream that would block waits through a
        // poll of the driver of Winsock, `IOCTL_AFD_POLL` (0x12024, 73764) made by `NtDeviceIoControlFile`; the bound of a socket that passed
        // gives `WSAETIMEDOUT`, 10060; a setter keeps its time in Winsock's `SO_RCVTIMEO` (0x1006, 4102) for the option Linux names 20 and in
        // `SO_SNDTIMEO` (0x1005, 4101) for any other; and the build for Linux reaches no call of the driver
        const string text = "void | IoError Bound() {\n    s = TcpStream.Connect(\"127.0.0.1:1\")\n    s.SetReadTimeout(1s)\n    mut into = Bytes()\n    s.Read(mut into, 1)\n}\n\nBound() else {\n    IoError e => print(e)\n}\n";
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var ir = built.Program.Ir.ReplaceLineEndings("\n");
        string Sys(string function) => SysBody(ir, function);

        Assert.Matches(@"call i32 @NtDeviceIoControlFile\([^\n]*, i32 73764, ", Sys("PollSubmit"));
        Assert.Contains("-10060", Sys("WaitReady"), StringComparison.Ordinal);
        var option = Sys("TimeOption");
        var read = option.IndexOf("4102", StringComparison.Ordinal);
        Assert.True(read >= 0 && read < option.IndexOf("4101", StringComparison.Ordinal), option);
        Assert.Matches(@"icmp eq i32 %[\w.]+, 20\b", option);
        var linux = Compile(text, Builder.CheckRuntime(Target.Linux)); // the positive control
        Assert.True(linux.Program is not null, string.Join("; ", linux.Diagnostics.Sorted));
        Assert.DoesNotContain("@NtDeviceIoControlFile(", linux.Program.Ir, StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_for_windows_polls_a_socket_in_the_driver_once_at_a_time_and_hands_it_on_at_the_poll_s_packet()
    {
        // Section 6, polls of `AFD` as Tokio's (assumed): at most one poll of a
        // socket stands in the driver in the whole process, as `mio`'s one state of a socket submits no poll while one it cancelled has
        // not come back, so that an actor that left a thread with a poll cancelled there does not poll the socket beside it on its new
        // thread, the case wepoll's issue K35 reports can lose a wake: a poll is made only once the socket's slot is taken, under the
        // lock of the table of the sockets (`PollTaken` before `NtDeviceIoControlFile`), and a poll's packet gives the slot up and
        // wakes the poll state that waits on it by a packet on its thread's port (`PollGiven`); and a worker that runs actors looks at
        // its port while a poll of its own stands in the driver (`PollsOut` before `Polled` in `WorkerTurn`), so that the packet of a
        // poll cancelled after its actor left the thread hands the socket on
        const string text = "void | IoError Bound() {\n    s = TcpStream.Connect(\"127.0.0.1:1\")\n    s.SetReadTimeout(1s)\n    mut into = Bytes()\n    s.Read(mut into, 1)\n}\n\nBound() else {\n    IoError e => print(e)\n}\n";
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var ir = built.Program.Ir.ReplaceLineEndings("\n");
        string Sys(string function) => SysBody(ir, function);

        var submit = Sys("PollSubmit");
        var taken = System.Text.RegularExpressions.Regex.Match(submit, @"call [^\n]*@""?rt\.sys\.PollTaken\b");
        var poll = submit.IndexOf("@NtDeviceIoControlFile(", StringComparison.Ordinal);
        Assert.True(taken.Success && poll > taken.Index, submit);
        Assert.Matches(@"call [^\n]*@""?rt\.sys\.PollGiven\b", Sys("Completed"));
        var given = Sys("PollGiven");
        var locked = given.IndexOf("@AcquireSRWLockExclusive(", StringComparison.Ordinal);
        var woken = given.IndexOf("@PostQueuedCompletionStatus(", StringComparison.Ordinal);
        Assert.True(locked >= 0 && woken > locked && given.IndexOf("@ReleaseSRWLockExclusive(", StringComparison.Ordinal) > woken, given);
        const string actors = "actor Counter {\n    mut long count = 0\n\n    pub void Add(long n) {\n        count = count + n\n    }\n\n    pub long Get() => count\n}\n\n"
            + "c = spawn Counter()\nsend c.Add(2)\nprint(c.Get())\n";
        var workers = Compile(actors, Builder.CheckRuntime(Target.Windows));
        Assert.True(workers.Program is not null, string.Join("; ", workers.Diagnostics.Sorted));
        var turn = System.Text.RegularExpressions.Regex.Match(workers.Program.Ir.ReplaceLineEndings("\n"), @"^define [^\n]*@""?rt\.common\.WorkerTurn\b[^\n]*\n(.*?)\n\}",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(turn.Success, "no `WorkerTurn` of the runtime in the IR");
        var outs = System.Text.RegularExpressions.Regex.Match(turn.Groups[1].Value, @"call [^\n]*@""?rt\.sys\.PollsOut\b");
        var looked = System.Text.RegularExpressions.Regex.Match(turn.Groups[1].Value, @"call [^\n]*@""?rt\.common\.Polled\b");
        Assert.True(outs.Success && looked.Success && outs.Index < looked.Index, turn.Groups[1].Value);
    }

    [Fact]
    public void A_build_for_windows_takes_a_socket_s_mark_off_with_its_slot_looked_up_under_the_lock_of_the_table()
    {
        // Issue K828: `UnmarkSocket` looks the socket's slot up once it holds the lock of the table of the sockets, as `MarkSocket`
        // reads the table under it, so that a growth of the table on another thread between the lookup and the lock does not leave the
        // closed socket's number in the new table while the 0 goes into the old one; read in the IR, which no run of two threads holds
        const string text = "void | IoError Main() {\n    s = TcpStream.Connect(\"127.0.0.1:1\")\n    s.Close()\n}\n\nMain() else {\n    IoError e => print(e)\n}\n";
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var unmark = SysBody(built.Program.Ir.ReplaceLineEndings("\n"), "UnmarkSocket");
        var locked = unmark.IndexOf("@AcquireSRWLockExclusive(", StringComparison.Ordinal);
        var slot = System.Text.RegularExpressions.Regex.Match(unmark, @"call [^\n]*@""?rt\.sys\.SocketSlot\b");
        var released = unmark.IndexOf("@ReleaseSRWLockExclusive(", StringComparison.Ordinal);
        Assert.True(locked >= 0 && slot.Success && slot.Index > locked && released > slot.Index, unmark);
    }

    [Fact]
    public void A_build_for_windows_reads_no_byte_for_a_max_of_0_and_writes_a_socket_a_piece_a_call_within_what_remains()
    {
        // S3, S9, W10 on Windows (run 49053299994 of `compiler-windows`): a read of a socket for a `max` of 0 gives 0 before any call of
        // `WSARecv`, which waited for a byte there (`system/read-buffer-zero.kz`); a write hands `WSASend` at most 65536 bytes a call,
        // since Winsock took a write of 32 MiB whole and its bound held nothing (`http/serve-timeouts.kz`); and a write held to a bound
        // sets what remains of it before each such call, as the build for Linux sets it before each `write`, so that its pieces wait no
        // longer than the bound; the build for Linux reaches none of it
        const string text = """
            void | IoError | HttpError Run() {
                l = TcpListener.Bind("127.0.0.1:0")
                s = TcpStream.Connect("127.0.0.1:{l.Port}")
                mut into = Bytes()
                s.Read(mut into, 0)
                a = l.Accept()
                HttpServer.ServeConnection(a, (HttpRequest r) => HttpResponse.Text(200, ""))
            }

            Run() else {
                IoError e => print(e)
                HttpError e => print(e.Detail)
            }
            """;
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var ir = built.Program.Ir.ReplaceLineEndings("\n");
        static int At(string body, string pattern) => System.Text.RegularExpressions.Regex.Match(body, pattern) is { Success: true } m ? m.Index : -1;

        var read = SysBody(ir, "SocketRead");
        var zero = At(read, @"icmp eq i64 %[\w.]+, 0\b");
        Assert.True(zero >= 0 && zero < read.IndexOf("@WSARecv(", StringComparison.Ordinal), read);
        var sent = SysBody(ir, "SocketSent");
        Assert.Matches(@"icmp sgt i64 %[\w.]+, 65536\b", sent);
        Assert.Contains("@WSASend(", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("2147483647", sent, StringComparison.Ordinal);
        foreach (var caller in new[] { "SocketWrite", "WrittenWithin" })
        {
            var body = SysBody(ir, caller);
            Assert.True(At(body, @"rt\.sys\.SocketSent\b") >= 0, body);
            Assert.DoesNotContain("@WSASend(", body, StringComparison.Ordinal);
        }

        var within = SysBody(ir, "WrittenWithin");
        Assert.True(At(within, @"rt\.sys\.SocketWrite\b") < 0, within);
        var set = At(within, @"rt\.sys\.SetTimeout\b");
        Assert.True(set >= 0 && set < At(within, @"rt\.sys\.SocketSent\b"), within);
        var linux = Compile(text, Builder.CheckRuntime(Target.Linux)); // the positive control
        Assert.True(linux.Program is not null, string.Join("; ", linux.Diagnostics.Sorted));
        Assert.DoesNotContain("SocketSent", linux.Program.Ir, StringComparison.Ordinal);
    }

    /// <summary>The body of the function <paramref name="function"/> of the runtime's <c>sys</c> in <paramref name="ir"/>.</summary>
    private static string SysBody(string ir, string function)
    {
        var body = System.Text.RegularExpressions.Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{function}\b[^\n]*\n(.*?)\n\}}",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(body.Success, $"no `{function}` of the runtime in the IR");
        return body.Groups[1].Value;
    }

    [Fact]
    public void A_build_for_windows_gives_a_failed_lookup_the_code_of_winsock_after_the_call()
    {
        // S1, S9 with S1: in a build for Windows a lookup that `getaddrinfo` fails gives the code `WSAGetLastError`
        // reads after the call, as Rust 1.82's `cvt_gai` reads it there, and not the number 0 of Linux's -4098 or -4099; the control: the
        // build for Linux keeps its -4098
        const string text = "match TcpStream.Connect(\"db.local:5432\") {\n    TcpStream => print(\"connected\")\n    IoError e => print(e.Code)\n}\n";
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var lookup = SysBody(built.Program.Ir.ReplaceLineEndings("\n"), "Looked");
        Assert.Matches(@"call i32 @getaddrinfo\([^\n]*\n(?:[^\n]*\n)*?[^\n]*call i32 @WSAGetLastError\(\)", lookup);
        Assert.DoesNotContain("-4098", lookup, StringComparison.Ordinal);
        var linux = Compile(text, Builder.CheckRuntime(Target.Linux));
        Assert.True(linux.Program is not null, string.Join("; ", linux.Diagnostics.Sorted));
        Assert.Contains("-4098", linux.Program.Ir, StringComparison.Ordinal);
    }

    [Fact]
    public void A_call_whose_time_ran_out_or_was_refused_names_its_address_in_its_text()
    {
        // S1 with S9: the text of each new failure, the words of its kind and the address of its stream, which a stream that `Accept` gave
        // takes from its listener and one that `Connect` made from its argument, written here as ADDRESS
        const string text = """
            void | IoError Texts() {
                listener = TcpListener.Bind("127.0.0.1:0")
                address = "127.0.0.1:{listener.Port}"
                listener.SetAcceptTimeout(50ms)
                match listener.Accept() {
                    TcpStream => print("accepted")
                    IoError e => print(e)
                }

                listener.SetAcceptTimeout(null)
                client = TcpStream.Connect(address)
                server = listener.Accept()
                server.SetReadTimeout(50ms)
                mut buffer = Bytes()
                match server.Read(mut buffer, 1) {
                    int => print("read")
                    IoError e => print(e)
                }

                server.SetWriteTimeout(0s) else {
                    IoError e => print(e)
                }

                mut held = List<TcpStream>()
                mut waiting = true
                while waiting {
                    match TcpStream.Connect(address, 100ms) {
                        TcpStream s => held.Add(s)
                        IoError e => {
                            print("{e}".Replace(address, "ADDRESS"))
                            waiting = false
                        }
                    }
                }

                match TcpStream.Connect(address, 0s) {
                    TcpStream => print("connected")
                    IoError e => print("{e}".Replace(address, "ADDRESS"))
                }

                server.Close()
                server.SetWriteTimeout(1s) else {
                    IoError e => print(e)
                }

                client.Close()
            }

            Texts() else {
                IoError e => print(e)
            }

            """;
        Ran(text, "socket-time-texts", ["timed out: 127.0.0.1:0", "timed out: 127.0.0.1:0", "invalid input: 127.0.0.1:0", "timed out: ADDRESS", "invalid input: ADDRESS", "other (os error 9): 127.0.0.1:0"]);
    }
}
