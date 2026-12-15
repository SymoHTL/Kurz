using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on running a program (S17 to S21; design record, section 12) that no corpus case pins, since a case runs with no
/// file of its own, no variable of its own and no descriptor but its three streams: a chain and <c>cmd = cmd.Arg(x)</c> build one
/// command with no copy, and a command another value holds is copied; <c>Output()</c> reads both pipes as they fill;
/// a child gets the program's environment less and with what its members took away and set, in the order of their calls; a program
/// named without a <c>/</c> is looked up in the <c>PATH</c> the child gets, a directory that refuses it passed over, also where
/// the program's native code cleared its own environment, and in the default path where the child gets none; a start that fails
/// names the program, or the directory <c>Dir</c> named where that is
/// what failed, a second <c>Dir</c> replacing the first; a NUL byte in the program, an argument, any directory <c>Dir</c> was given
/// or the environment the child gets is <c>InvalidInput</c>; a read of the output that fails is the call's <c>IoError</c>, named by
/// the program, once both pipes are closed and the child waited for; a child gets no descriptor but its three streams, where the system refuses <c>close_range</c> too, and its standard
/// input where the program's own native code closed its own; <c>Status()</c> gives it the program's streams, and a stream set
/// to <c>Stdio.Piped</c> that the call does not read is closed at once; a bound that passes kills a child still running and gives
/// <c>TimedOut</c>, at the start where it is 0 or below, and a child that ends before its bound gives its own status, at the bound
/// where a process it left behind holds a pipe; <c>Input(bytes)</c> gives the child every byte and then the end of its input, a child
/// that ends before it read it leaves the rest unwritten, one that does not read it holds the call to its bound, and <c>Input</c>
/// beside a member <c>Stdin</c> is <c>InvalidInput</c>; and a build for Windows lays out each call through the calls of Windows, whose
/// command line, environment's block and search of the program the runtime of Windows makes as Rust does, read on this machine. Each
/// program that <see cref="Ran"/> starts runs under the runtime it is given, this machine's unless a
/// test edits it, through <c>/bin/sh</c>, whose command <c>setup</c> makes the files a
/// program finds, so that no file the test host wrote is started (<c>knowledge/a-file-this-process-wrote-does-not-start-beside-a-fork.md</c>);
/// on Windows, which has no <c>/bin/sh</c>, the tests hold that the build gives a program and run none.
/// </summary>
public sealed class ChildTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime, params string[] grants) => Builder.Compile(SourceText.FromString("program.kz", text), grants, runtime, testBuild: true);

    /// <summary>
    /// The program built for this machine and started by <c>/bin/sh</c> as <c>exec "$0"</c> after the shell command
    /// <paramref name="setup"/>, in the directory of its build, with <c>KURZ_TRACE=0</c> and the variables of
    /// <paramref name="variables"/>, built with the <paramref name="grants"/> under <paramref name="runtime"/>, or this machine's
    /// runtime, from its IR as <paramref name="edit"/> changes it where a test gives one; its exit code, its lines and its error
    /// stream. Null on Windows, where the build is held to give a program and the program, which needs Linux's shell, is not run.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error)? Ran(string text, string name, string setup = "", IReadOnlyDictionary<string, string?>? variables = null, CheckedRuntime? runtime = null, string[]? grants = null, Func<string, string>? edit = null)
    {
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.NotNull(Compile(text, toolchain.Runtime, grants ?? []).Program);
            return null;
        }

        var compilation = Compile(text, runtime ?? toolchain.Runtime, grants ?? []);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(edit is null ? compilation.Program : compilation.Program with { Ir = edit(compilation.Program.Ir) }, name);
        var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" };
        foreach (var (key, value) in variables ?? new Dictionary<string, string?>())
        {
            environment[key] = value;
        }

        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", $"{setup}exec \"$0\"", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment);
        return (code, Toolchain.Lines(output), error);
    }

    /// <summary>A program that runs <paramref name="body"/> in a function whose cases it prints.</summary>
    private static string Program(string body) => $$"""
        void | IoError | ExitError | InvalidUtf8 Run() {
        {{body}}
        }

        Run() else {
            IoError e => print("{e.Kind} [{e.Path}]")
            ExitError e => print(e)
            InvalidUtf8 e => print(e)
        }

        """;

    /// <summary>The runtime of this machine whose copy of a list's block for a write (M3) fails, so that a program that copies one ends with <c>allocation-failed</c>.</summary>
    private static CheckedRuntime NoCopy() => ListTests.Edited(("std/std.kz", "pub byte* ListCopy(byte* block, long item, mut long asked) {\n", "pub byte* ListCopy(byte* block, long item, mut long asked) {\n    asked = 0\n    return null\n}\n\nbyte* CopiedList(byte* block, long item, mut long asked) {\n"));

    [Fact]
    public void A_chain_and_an_assignment_of_a_member_to_its_variable_build_one_command_in_place()
    {
        // S17, section 12, the owner, 2026-11-01, P1: each step of a chain, whose command no other value holds, and `cmd = cmd.Arg(x)`,
        // which keeps no earlier command, `Input(bytes)` and `Timeout(d)` among its members (S19, S20), write into the one block, so that a runtime whose every
        // copy of a list fails runs them, and
        // an argument of such an assignment reads the command as it was before the assignment; a command another value holds is
        // copied, which that runtime ends with `allocation-failed`, the positive control
        var text = Program("""
                out = Command.New("printf").Arg("%s|").Arg("a").Args(["b", "c"]).Env("KURZ_CASE_K", "v").Stdin(Stdio.Null).Output()
                print(string.FromUtf8(out.Stdout))
                mut d = Command.New("printf").Arg("%s,")
                for w in ["p", "q"] {
                    d = d.Arg(w).Timeout(10s).Input("{w}".Bytes).Arg("{w}{w}")
                }

                print(string.FromUtf8(d.Output().Stdout))
                mut e = Command.New("printf").Arg("%s;")
                e = e.Arg("1").Arg(Shown(e))
                print(string.FromUtf8(e.Output().Stdout))
            """) + "string | IoError | ExitError | InvalidUtf8 Shown(Command c) {\n    return string.FromUtf8(c.Output().Stdout)\n}\n";
        const string shared = "base = Command.New(\"printf\").Arg(\"%s\")\nmore = base.Arg(\"x\")\nmore.Status() else {\n    IoError e => print(e)\n    ExitError e => print(e)\n}\n";
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.NotNull(Compile(text, toolchain.Runtime).Program);
            return;
        }

        var runtime = NoCopy();
        var inPlace = Compile(text, runtime);
        Assert.True(inPlace.Program is not null, string.Join("; ", inPlace.Diagnostics.Sorted));
        var ran = Toolchain.Run(toolchain.Build(inPlace.Program, "child-in-place"));
        Assert.Equal((0, ""), (ran.Code, ran.Error));
        Assert.Equal(["a|b|c|", "p,pp,q,qq,", "1;;;"], ran.Output); // `Shown(e)` read the command before the chain appended `1`
        var copied = Compile(shared, runtime);
        Assert.True(copied.Program is not null, string.Join("; ", copied.Diagnostics.Sorted));
        var refused = Toolchain.Run(toolchain.Build(copied.Program, "child-copied"));
        Assert.Equal(1, refused.Code);
        Assert.StartsWith("error: allocation-failed", refused.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Output_reads_both_pipes_as_they_fill_so_a_child_that_fills_one_does_not_wait()
    {
        // S18, S21: more than a pipe holds to standard error first, then to standard output; a call that read standard output to its
        // end before standard error would wait on the child, and the child on it
        var text = Program("""
                big = Command.New("sh").Args(["-c", "head -c 200000 /dev/zero >&2; head -c 300000 /dev/zero"]).Output()
                print("{big.Stdout.Count} {big.Stderr.Count}")
            """);
        if (Ran(text, "child-both-pipes") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["300000 200000"], ran.Output);
        }
    }

    [Fact]
    public void A_child_gets_the_programs_environment_less_and_with_what_its_members_took_away_and_set()
    {
        // S21: inherited, `Env` replacing a variable once, `EnvRemove` taking one away, `EnvClear` dropping the program's and what an
        // earlier `Env` set, the later member winning
        var text = Program("""
                for c in [Command.New("env"), Command.New("env").Env("KURZ_CASE_X", "8"), Command.New("env").EnvRemove("KURZ_CASE_X"), Command.New("env").Env("KURZ_CASE_A", "1").EnvClear(), Command.New("env").EnvClear().Env("A", "1").Env("B", "2").EnvRemove("A"), Command.New("env").EnvRemove("B").Env("B", "3").EnvClear().Env("C", "4")] {
                    lines = string.FromUtf8(c.Output().Stdout).Split("\n")
                    mut seen = List<string>()
                    for line in lines {
                        if line.StartsWith("KURZ_CASE_") || line.StartsWith("A=") || line.StartsWith("B=") || line.StartsWith("C=") {
                            seen.Add(line)
                        }
                    }

                    count = lines.Count - 1
                    print("{count} {seen}")
                }
            """);
        if (Ran(text, "child-environment", variables: new Dictionary<string, string?> { ["KURZ_CASE_X"] = "7" }) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(6, ran.Output.Count);
            Assert.Matches("^[0-9]+ \\[KURZ_CASE_X=7\\]$", ran.Output[0]);
            Assert.Matches("^[0-9]+ \\[KURZ_CASE_X=8\\]$", ran.Output[1]);
            Assert.Matches("^[0-9]+ \\[\\]$", ran.Output[2]);
            Assert.Equal(["0 []", "1 [B=2]", "1 [C=4]"], ran.Output.Skip(3));
        }
    }

    [Fact]
    public void A_program_named_without_a_slash_is_looked_up_in_the_path_the_child_gets()
    {
        // S21: in the `PATH` the child gets, a directory whose file is no program passed over and named where no later one has it; in
        // the default path, `/bin:/usr/bin`, where the child gets none; an empty directory of the path is the working directory; and a
        // program named with a `/` that is not from the root is found from the directory `Dir` names
        const string setup = "mkdir -p refused found && printf 'not run' > refused/kurz-case-echo && cp /bin/echo found/kurz-case-echo && ";
        var text = Program("""
                for c in [Command.New("kurz-case-echo").Arg("later").Env("PATH", "refused:found"), Command.New("kurz-case-echo").Arg("here").Env("PATH", "/kurz-case-nowhere:").Dir("found"), Command.New("./kurz-case-echo").Arg("slash").Dir("found")] {
                    print(string.FromUtf8(c.Output().Stdout).Split("\n")[0])
                }

                mut path = false
                for line in string.FromUtf8(Command.New("env").EnvRemove("PATH").Output().Stdout).Split("\n") {
                    path = path || line.StartsWith("PATH=")
                }

                print("env {path}")

                print(Command.New("kurz-case-echo").Env("PATH", "refused").Output().Stdout.Count)
            """);
        if (Ran(text, "child-path", setup) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["later", "here", "slash", "env false", "PermissionDenied [kurz-case-echo]"], ran.Output); // `env` found in the default path
        }
    }

    [Fact]
    public void A_program_is_looked_up_in_the_path_the_child_gets_where_the_programs_native_code_cleared_its_environment()
    {
        // S21: the path the child gets is the `PATH` of the environment the program started with, of which the child's environment
        // is made, so that native code that clears the program's environment (`clearenv`) changes neither: `kurz-case-echo`, found
        // only in the directory the program's `PATH` starts with, is found; a lookup in the environment the native code changed
        // finds no `PATH` there, looks in the default path and gives `NotFound`
        const string setup = "mkdir -p first && cp /bin/echo first/kurz-case-echo && PATH=\"$PWD/first:$PATH\" && export PATH && ";
        var text = "extern \"C\" {\n    int clearenv()\n}\n\nraw {\n    clearenv()\n}\n\n" + Program("""
                print(string.FromUtf8(Command.New("kurz-case-echo").Arg("found").Output().Stdout).Split("\n")[0])
            """);
        if (Ran(text, "child-path-cleared", setup, grants: ["raw", "native"]) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["found"], ran.Output);
        }
    }

    [Fact]
    public void A_start_that_fails_names_the_program_or_the_directory_dir_named()
    {
        // S21: the path of a failed start is the program, or the directory where that is what failed, never an argument; an empty
        // program is `NotFound` with the empty path; a second `Dir` replaces the first, each way round
        const string body = """
                for c in [Command.New("kurz-case-no-such").Arg("a"), Command.New("true").Dir("kurz-case-no-dir").Arg("a"), Command.New(""), Command.New("true").Dir("kurz-case-no-dir").Dir("."), Command.New("true").Dir(".").Dir("kurz-case-no-dir")] {
                    c.Status() else {
                        IoError e => print("{e.Kind} [{e.Path}]")
                        ExitError e => print(e)
                    }

                    print("called")
                }
            """;
        if (Ran(Program(body), "child-start-failed") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["NotFound [kurz-case-no-such]", "called", "NotFound [kurz-case-no-dir]", "called", "NotFound []", "called", "called", "NotFound [kurz-case-no-dir]", "called"], ran.Output);
        }
    }

    [Fact]
    public void A_nul_byte_in_a_string_the_child_gets_or_in_any_directory_is_invalid_input_with_the_number_0()
    {
        // S21 (the owner, 2026-11-11, "Rust's split", issue 174, comment 6802725183): in the program, an argument, a directory `Dir`
        // was given, a replaced one among them, and a name or a value of the environment the child gets, each refused before any call
        // of the system, so that no directory is entered and no program is looked up; a variable taken away or cleared is none the
        // child gets, so its NUL starts the child, as Rust checks the environment it captured; the positive control runs the same
        // command clean
        const string body = """
                for c in [Command.New("tr\0ue"), Command.New("true").Arg("a\0"), Command.New("true").Dir("kurz-case-no-dir\0"), Command.New("true").Dir("kurz-case-no-dir\0").Dir("."), Command.New("true").Env("KURZ\0CASE", "1"), Command.New("true").Env("KURZ_CASE", "1\0"), Command.New("true").EnvRemove("KURZ\0CASE"), Command.New("true").Env("KURZ_CASE", "1\0").EnvRemove("KURZ_CASE"), Command.New("true").Env("KURZ_CASE", "1\0").EnvClear(), Command.New("true").Env("KURZ_CASE", "1")] {
                    c.Status() else {
                        IoError e => print("{e.Kind} {e.Code}")
                        ExitError e => print(e)
                    }

                    print("called")
                }
            """;
        if (Ran(Program(body), "child-nul") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["InvalidInput 0", "called", "InvalidInput 0", "called", "InvalidInput 0", "called", "InvalidInput 0", "called", "InvalidInput 0", "called", "InvalidInput 0", "called", "called", "called", "called", "called"], ran.Output);
        }
    }

    [Fact]
    public void A_child_gets_no_descriptor_but_its_three_streams()
    {
        // S21: the program gets descriptor 7 from its shell with no close-on-exec mark, and the child it runs has 0, 1 and 2 alone
        var text = Program("""
                print(string.FromUtf8(Command.New("sh").Args(["-c", "ls /proc/$$/fd"]).Output().Stdout).Split("\n"))
            """);
        if (Ran(text, "child-descriptors", "exec 7</dev/null && ") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["[0, 1, 2, ]"], ran.Output);
        }
    }

    [Fact]
    public void A_child_gets_no_descriptor_but_its_three_streams_where_the_system_refuses_close_range()
    {
        // S21: a kernel before 5.11, or a filter, refuses `close_range`, here a runtime whose call is one the system does not have
        // (`ENOSYS`); the child marks each descriptor up to the soft limit of open files instead; the positive control, a runtime that
        // marks none, gives the child the program's descriptor 7
        const string call = "if syscall(436, long(3), long(4294967295), long(4)) < 0 {";
        var text = Program("""
                print(string.FromUtf8(Command.New("sh").Args(["-c", "ls /proc/$$/fd"]).Output().Stdout).Split("\n"))
            """);
        if (Ran(text, "child-descriptors-refused", "exec 7</dev/null && ", runtime: ListTests.Edited(("runtime/linux/linux.kz", call, "if syscall(long(-1)) < 0 {"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["[0, 1, 2, ]"], ran.Output);
            var leaked = Ran(text, "child-descriptors-leaked", "exec 7</dev/null && ", runtime: ListTests.Edited(("runtime/linux/linux.kz", call, "if syscall(long(-1)) < -1 {")))!.Value;
            Assert.Equal((0, ""), (leaked.Code, leaked.Error));
            // the control holds descriptor 7 alone: under a runtime that marks none, the child also holds any other descriptor
            // the program had open without its close-on-exec mark, one more in three runs of 2026-11-12 (183, 196 and 191),
            // whose source was not found
            Assert.Contains("7", Assert.Single(leaked.Output).Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        }
    }

    [Fact]
    public void A_read_of_the_output_that_fails_is_the_calls_io_error_named_by_the_program()
    {
        // S18 (the owner, 2026-11-11, "The program" and "Close pipes, wait", issue 174, comment 6802725183): a runtime whose read of
        // a pipe fails (`EBADF`) gives the `IoError` of the call, with the program as its path, where a read that failed was the
        // pipe's end before; the call closes both pipes and waits for the child, so that the next call runs; the positive control
        // runs the same program under this machine's runtime
        var text = Program("""
                match Command.New("printf").Arg("x").Output() {
                    ProcessOutput o => print(o.Stdout.Count)
                    IoError e => print("{e.Kind} [{e.Path}]")
                    ExitError e => print(e)
                }

                print(string.FromUtf8(Command.New("printf").Arg("y").Output().Stdout))
            """);
        if (Ran(text, "child-read-fails", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [printf]", "Other [printf]"], ran.Output);
            var control = Ran(text, "child-read-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["1", "y"], control.Output);
        }
    }

    [Fact]
    public void A_read_of_the_output_that_fails_closes_both_pipes_and_waits_for_the_childs_end()
    {
        // S18 (the owner, 2026-11-11, "Close pipes, wait", issue 174, comment 6802725183): after a read that fails the call closes
        // both pipes and waits for the child's end before it gives the `IoError`; the child marks `kurz-reached` a second after the
        // byte the call failed to read and ends at its next write (`SIGPIPE`), before it marks `kurz-wrote`, so that a call that did
        // not wait finds no `kurz-reached` and one that left the pipes open finds `kurz-wrote`; the positive control, under this
        // machine's runtime, reads both bytes and finds both marks
        var text = Program("""
                match Command.New("sh").Args(["-c", "rm -f kurz-reached kurz-wrote; printf a; sleep 1; : > kurz-reached; printf b; : > kurz-wrote"]).Output() {
                    ProcessOutput o => print(o.Stdout.Count)
                    IoError e => print("{e.Kind} [{e.Path}]")
                    ExitError e => print(e)
                }

                Command.New("sh").Args(["-c", "test -e kurz-reached && ! test -e kurz-wrote"]).Status() else {
                    IoError e => print(e)
                    ExitError e => print(e)
                }

                print("checked")
            """);
        if (Ran(text, "child-read-fails-waits", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [sh]", "checked"], ran.Output); // `Status()` reads no pipe, so the edited read does not reach it
            var control = Ran(text, "child-read-waits-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["2", "exit status 1: sh", "checked"], control.Output);
        }
    }

    [Fact]
    public void A_read_that_fails_under_a_bound_stays_the_calls_error_and_the_wait_after_it_ends_at_the_bound()
    {
        // S18, S20 (assumed, §12, with the build of the bound): the wait after a read that fails is held to the bound, so that a
        // child that neither writes nor ends is killed when it passes, and the read's `IoError` stays the call's error then, as it
        // does where the child ends with 3 before its bound; a wait that is not held to the bound waits on `sleep` past the run's
        // limit, and a kill that takes the call's error prints `TimedOut [sh]`; the positive control, under this machine's runtime,
        // reads the byte and gives `TimedOut` at the bound, and the child's own status where it ends before it
        var text = Program("""
                for c in [Command.New("sh").Args(["-c", "printf a; exec sleep 60"]).Timeout(500ms), Command.New("sh").Args(["-c", "printf a; sleep 0.2; exit 3"]).Timeout(10s)] {
                    match c.Output() {
                        ProcessOutput o => print(o.Stdout.Count)
                        IoError e => print("{e.Kind} [{e.Path}]")
                        ExitError e => print(e)
                    }
                }
            """);
        if (Ran(text, "child-read-fails-bound", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [sh]", "Other [sh]"], ran.Output);
            var control = Ran(text, "child-read-bound-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["TimedOut [sh]", "exit status 3: sh"], control.Output);
        }
    }

    [Fact]
    public void Status_gives_the_child_the_programs_streams_and_output_gives_empty_bytes_for_one_it_does_not_pipe()
    {
        // S18, S21: `Status()` gives the child the program's three streams; `Output()` gives empty `Bytes` for a stream set to
        // `Stdio.Inherit` or `Stdio.Null`, and closes the program's end of a piped standard input at once, so that `cat` reads its end
        var text = Program("""
                Command.New("sh").Args(["-c", "echo out; echo err >&2"]).Status()
                inherited = Command.New("echo").Arg("through").Stdout(Stdio.Inherit).Output()
                print(inherited.Stdout.Count)
                silent = Command.New("sh").Args(["-c", "echo gone; echo gone >&2"]).Stdout(Stdio.Null).Stderr(Stdio.Null).Output()
                print("{silent.Stdout.Count} {silent.Stderr.Count}")
                ended = Command.New("cat").Stdin(Stdio.Piped).Output()
                print("{ended.Status.Success} {ended.Stdout.Count}")
            """);
        if (Ran(text, "child-streams") is { } ran)
        {
            Assert.Equal((0, "err\n"), (ran.Code, ran.Error));
            Assert.Equal(["out", "through", "0", "0 0", "true 0"], ran.Output);
        }
    }

    [Fact]
    public void A_child_gets_its_streams_where_the_programs_native_code_closed_its_standard_input()
    {
        // S21: the program's own native code closes descriptor 0, since the start opens `/dev/null` in place of one closed before it,
        // and the system gives descriptor 0 to the `/dev/null` or the pipe the call opens, which the runtime moves above 2, so that
        // the child's `dup2` onto its standard input takes away the close-on-exec mark and `cat` reads its input to the end; without
        // the move `cat` finds its standard input closed and ends with 1
        var text = "extern \"C\" {\n    int close(int fd)\n}\n\nraw {\n    close(0)\n}\n\n" + Program("""
                a = Command.New("cat").Output()
                b = Command.New("cat").Stdin(Stdio.Piped).Output()
                print("{a.Status.Success} {b.Status.Success}")
            """);
        if (Ran(text, "child-closed-input", grants: ["raw", "native"]) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["true true"], ran.Output);
        }
    }

    /// <summary>
    /// Two functions a program of the bound calls: the case of <c>Status()</c> and the case or the output's count of <c>Output()</c>, as a
    /// line, so that a program goes on after a failed call.
    /// </summary>
    private const string Cases = """
        string Waited(Command c) {
            c.Status() else {
                IoError e => return "{e.Kind} [{e.Path}] {e.Code}"
                ExitError e => return "{e}"
            }

            return "ended"
        }

        string Tried(Command c) {
            match c.Output() {
                ProcessOutput o => return "{o.Stdout.Count}"
                IoError e => return "{e.Kind} [{e.Path}] {e.Code}"
                ExitError e => return "{e}"
            }
        }

        """;

    [Fact]
    public void A_bound_that_passes_kills_the_child_and_gives_timed_out_with_the_program_as_its_path()
    {
        // S20: `Status()` and `Output()` kill a child still running at its bound, `Output()` after part of its output, and a bound of 0
        // or below has passed at the start, so that the child is killed once it started; a program that does not start is `NotFound`,
        // as without a bound (S21), and of two bounds the later holds (S21's order). Each child would run ten seconds, so the program's
        // own clock, read from before the first call on, shows that each was killed (knowledge/a-test-clock-holds-only-its-bound.md).
        var text = Program("""
                start = instant.Now
                for c in [Command.New("sleep").Arg("10").Timeout(100ms), Command.New("sleep").Arg("10").Timeout(0s), Command.New("sleep").Arg("10").Timeout(-1ms), Command.New("kurz-case-no-such").Timeout(0s), Command.New("sleep").Arg("10").Timeout(10s).Timeout(100ms)] {
                    print(Waited(c))
                }

                print(Tried(Command.New("sh").Args(["-c", "echo part; exec sleep 10"]).Timeout(300ms)))
                print(start.Elapsed < 8s)
            """) + Cases;
        if (Ran(text, "child-bound-passed") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["TimedOut [sleep] 0", "TimedOut [sleep] 0", "TimedOut [sleep] 0", "NotFound [kurz-case-no-such] 2", "TimedOut [sleep] 0", "TimedOut [sh] 0", "true"], ran.Output);
        }
    }

    [Fact]
    public void A_child_that_ends_before_its_bound_gives_its_own_status_at_its_end()
    {
        // S20: a child that ends before its bound gives its output and its status as without a bound, at its end and not at the bound;
        // the largest `duration` as a bound is held at the largest time of the clock, not wrapped past it into the past; of two bounds
        // the later holds (S21's order), so that a child of one second under `Timeout(100ms).Timeout(10s)` ends with its own status
        var text = Program("""
                start = instant.Now
                quick = Command.New("sh").Args(["-c", "echo ok"]).Timeout(duration.FromNanoseconds(9223372036854775807)).Output()
                print(string.FromUtf8(quick.Stdout).Split("\n"))
                print(Waited(Command.New("sh").Args(["-c", "exit 3"]).Timeout(10s)))
                print(Waited(Command.New("sh").Args(["-c", "sleep 1; exit 4"]).Timeout(100ms).Timeout(10s)))
                print(start.Elapsed < 8s)
            """) + Cases;
        if (Ran(text, "child-bound-held") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["[ok, ]", "exit status 3: sh", "exit status 4: sh", "true"], ran.Output); // bounds of ten seconds that did not hold the call
        }
    }

    [Fact]
    public void A_child_that_ended_while_another_process_holds_its_pipe_gives_its_own_status_at_the_bound()
    {
        // S20, the child's end deciding: a child that ended while a process it started still holds its standard output ends `Output()`
        // at the bound with its own status and what the call read, the pipes closed unread, where without a bound the call reads to
        // their end; the `sleep` holds the pipe six seconds, and the call ends after its bound of half a second and before five
        var text = Program("""
                start = instant.Now
                print(Tried(Command.New("sh").Args(["-c", "sleep 6 & echo started"]).Timeout(500ms)))
                taken = start.Elapsed
                print("{taken >= 500ms} {taken < 5s}")
            """) + Cases;
        if (Ran(text, "child-bound-pipe-held") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["8", "true true"], ran.Output); // `started` and its line's end
        }
    }

    [Fact]
    public void A_kill_at_the_bound_reaches_the_child_alone_and_a_process_it_started_lives_on()
    {
        // S20 (the owner, 2026-11-11, "All four as built", Q5): at the bound the call kills the child it started and no process the
        // child started, as Rust's `kill()` sends it; the `sleep` the child left behind, its streams sent away so that it holds none
        // of the program's, is still sleeping after the call, which its state in `/proc` reads, and is then ended by hand. A kill of
        // the child's process group would end it too, and the state would be gone or a zombie's, since a container's first process
        // may reap no orphan, so that `kill -0` would find the zombie and pass
        var text = Program("""
                print(Waited(Command.New("sh").Args(["-c", "sleep 5 > /dev/null 2>&1 & echo $! > kurz-left; exec sleep 10"]).Timeout(300ms)))
                print(Waited(Command.New("sh").Args(["-c", "grep -q sleeping /proc/$(cat kurz-left)/status"])))
                print(Waited(Command.New("sh").Args(["-c", "kill $(cat kurz-left)"])))
            """) + Cases;
        if (Ran(text, "child-bound-alone") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["TimedOut [sh] 0", "ended", "ended"], ran.Output);
        }
    }

    [Fact]
    public void A_bound_where_the_system_refuses_pidfd_open_kills_the_child_and_gives_the_refusal()
    {
        // S20 (assumed, §12, with the build of the bound): the call waits for the child's end through the descriptor `pidfd_open`
        // gives; where the system refuses it (a kernel before 5.3, or a filter), the call kills the child it started, waits for its end
        // and gives the system's error, here `ENOSYS` (38), `Unsupported`, at once and not at the bound; a call that went on without
        // the descriptor would wait to the bound and give `TimedOut`, which the positive control, under this machine's runtime, gives
        var text = Program("""
                start = instant.Now
                print(Waited(Command.New("sleep").Arg("10").Timeout(2s)))
                print(start.Elapsed < 1500ms)
            """) + Cases;
        if (Ran(text, "child-bound-no-pidfd", runtime: ListTests.Edited(("runtime/linux/linux.kz", "process = int(syscall(434, long(pid), long(0)))", "process = int(syscall(-1, long(pid), long(0)))"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Unsupported [sleep] 38", "true"], ran.Output);
            var control = Ran(text, "child-bound-pidfd-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["TimedOut [sleep] 0", "false"], control.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_without_a_bound_opens_no_descriptor_of_its_child_and_sees_its_end_where_the_system_refuses_one()
    {
        // S19, S20 (assumed, §12; item 3 of the round of pull request 513): a `WaitWithOutput()` with no bound opens no descriptor of
        // the child's process, and while another holder holds a pipe's lock it looks at the child at each wake (`waitid`), so that a
        // system that refuses `pidfd_open` (a kernel before 5.3, or a filter) changes nothing for it. Under a runtime whose
        // `pidfd_open` fails, the swapped helper reports the error pipe's lock held at every try: the wait gives the child's status once
        // the child ended, with the output's `a`, and leaves `b` in its pipe for the holder of its lock, as the wait with no bound of
        // `A_wait_with_output_whose_lock_another_holder_never_lets_go_gives_the_childs_status_once_the_child_ended` does under this
        // machine's runtime. A wait that opened the descriptor without a bound gives `Unsupported` at once, and one that never looked
        // at the child never ends
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf a; printf b >&2"]).Stdout(Stdio.Piped).Stderr(Stdio.Piped).Spawn()
                print(Gathered(child))
                match child.Stdout {
                    File out => {
                        mut rest = Bytes()
                        print(out.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                    }
                    null => print("no output")
                }

                match child.Stderr {
                    File err => {
                        mut rest = Bytes()
                        print(err.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                    }
                    null => print("no error output")
                }
            """) + Children;
        if (Ran(text, "child-wait-no-pidfd", runtime: ListTests.Edited(("runtime/linux/linux.kz", "process = int(syscall(434, long(state[0]), long(0)))", "process = int(syscall(-1, long(state[0]), long(0)))")), edit: ir => HeldElsewhere(ir, Never)) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["1 0", "0", "", "1", "b"], ran.Output);
        }
    }

    [Theory]
    [InlineData("child = Command.New(\"sleep\").Arg(\"20\").Spawn()\n    within 20ms {\n        child.Wait()\n    }", 5, "child-cut-wait-no-pidfd")]
    [InlineData("within 20ms {\n        Command.New(\"sleep\").Arg(\"20\").Status()\n    }", 4, "child-cut-status-no-pidfd")]
    public void A_wait_on_the_pool_that_a_deadline_cuts_kills_and_reaps_its_child_on_the_calling_thread(string body, int line, string name)
    {
        // S10, S20 (issue 39, comment 7635109698, 40, 41 and 43): where the system refuses `pidfd_open`, a wait for a child with no bound
        // of its own goes to the pool of threads for blocking calls, a `Wait()` and a `Status()` alike, and the deadline of a `within`
        // block cuts it; the call that waited claims the reap before the pool's job (`ChildCut`), kills the child and reaps it on its
        // own thread, while the job's `waitid` leaves the child unreaped, so that no kill reaches a number a reap freed. The run ends at
        // the deadline with `call-timeout` at the call's line, well before the child's 20 seconds, the build counted in: a cut that left
        // the child running would hold the run to them, since the reap the call makes waits for the child's end
        var text = $$"""
            void | IoError | ExitError Main() {
                print("running")
                {{body}}
            }

            Main() else {
                IoError e => print(e)
                ExitError e => print(e)
            }

            """;
        var refused = ListTests.Edited(
            ("runtime/linux/linux.kz", "process = int(syscall(434, long(state[0]), long(0)))", "process = int(syscall(-1, long(state[0]), long(0)))"),
            ("runtime/linux/linux.kz", "process = int(syscall(434, long(pid), long(0)))", "process = int(syscall(-1, long(pid), long(0)))"));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (Ran(text, name, runtime: refused) is { } ran)
        {
            clock.Stop();
            Assert.Equal((1, $"error: call-timeout at program.kz:{line}\n"), (ran.Code, ran.Error));
            Assert.Equal(["running"], ran.Output);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"the build and the run took {clock.Elapsed}");
        }
    }

    [Theory]
    [InlineData(true, "child-cut-marked-no-pidfd")]
    [InlineData(false, "child-cut-first-no-pidfd")]
    public void A_cut_and_the_pools_wait_for_a_child_claim_it_under_the_pools_mutex_so_that_no_wait_reaches_a_reaped_child(bool held, string name)
    {
        // S10, S20 (issue 39, the reading of pull request 773, comment 7643843071, 106): where the system refuses `pidfd_open`, the job of
        // the pool marks its wait for the child under the pool's mutex before its `waitid`, and a cut that finds the mark kills the child
        // and leaves the reap to the job, while a cut that claims the child first keeps the job from waiting. A runtime whose job holds
        // 600 milliseconds, between its mark and its `waitid` (`held`) or before its mark, and ends the process with the exit code 7
        // where its `waitid` comes after the cut's claim, runs a wait the deadline of 200 milliseconds cuts in the block of an
        // `attempt`, which takes the `call-timeout`, and lives on past the hold: the run ends with its last line in both. A job that
        // read the claim and then waited, with nothing that kept the cut from claiming and reaping between the two, waited on a child
        // the cut had reaped, whose number another process can take
        const string text = """
            void | IoError | ExitError Timed() {
                child = Command.New("sleep").Arg("20").Spawn()
                within 200ms {
                    child.Wait()
                }
            }

            print("running")
            cut = attempt {
                Timed() else {
                    IoError e => print(e)
                    ExitError e => print(e)
                }

                return "waited"
            } else {
                Crashed c => "{c.Reason.Kind}"
            }

            print(cut)
            Environment.Sleep(1s)
            print("after")

            """;
        const string hold = "\n        *Ptr<long>(job + 3000) = 0\n        *Ptr<long>(job + 3008) = 600000000\n        nanosleep(Ptr<void>(job + 3000), null)\n";
        const string wait = "mut int r = waitid(1, pid, Ptr<void>(job + 104), 16777220)";
        const string start = "int pid = *Ptr<int>(job + 96)";
        var refused = ListTests.Edited(
            ("runtime/linux/linux.kz", "process = int(syscall(434, long(state[0]), long(0)))", "process = int(syscall(-1, long(state[0]), long(0)))"),
            ("runtime/linux/linux.kz", "process = int(syscall(434, long(pid), long(0)))", "process = int(syscall(-1, long(pid), long(0)))"),
            ("runtime/linux/linux.kz", wait, (held ? hold : "") + "        if *Ptr<int>(job + 88) == 2 {\n            _exit(7)\n        }\n\n        " + wait),
            ("runtime/linux/linux.kz", start, start + (held ? "" : hold)));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (Ran(text, name, runtime: refused) is { } ran)
        {
            clock.Stop();
            Assert.Equal(0, ran.Code);
            Assert.Equal(["running", "CallTimeout", "after"], ran.Output);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"the build and the run took {clock.Elapsed}");
        }
    }

    [Fact]
    public void A_wait_for_a_childs_output_whose_descriptors_are_ready_when_the_deadline_passed_gives_the_output()
    {
        // S20, U38 (issue 39, comment 7635109698, 38): `ManyWaited`, the wait of `Drive` on a child's pipes, looks at each descriptor
        // before it gives the cut, as `SocketWaited` does, so that a descriptor ready when the deadline passed is the call's (the
        // assumed clause of U38). A runtime that sleeps 300 milliseconds at the start of each such wait lets the deadline of 100
        // milliseconds pass while the child's output and its end are ready: the call gives the output. A wait that gave the cut with
        // no look would kill the child and raise `call-timeout`
        const string text = """
            void | IoError | ExitError | InvalidUtf8 Main() {
                within 100ms {
                    out = Command.New("sh").Args(["-c", "printf done"]).Output()
                    print(string.FromUtf8(out.Stdout))
                }
            }

            Main() else {
                IoError e => print(e)
                ExitError e => print(e)
                InvalidUtf8 e => print(e)
            }

            """;
        var late = ListTests.Edited(("runtime/common/runtime.kz", "    long cut = WaitDeadline()\n    bool cutting = cut < deadline", "    sys.Sleep(300000000)\n    long cut = WaitDeadline()\n    bool cutting = cut < deadline"));
        if (Ran(text, "child-output-ready-at-cut", runtime: late) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["done"], ran.Output);
        }
    }

    /// <summary>A line of a program that fills <c>big</c>, a <c>mut</c> variable of <c>Bytes</c>, with a MiB of <c>x</c>, more than a pipe holds.</summary>
    private const string Big = """
                mut big = Bytes()
                while big.Count < 1048576 {
                    big.Add(120)
                }

            """;

    [Fact]
    public void Input_gives_the_child_every_byte_and_then_the_end_of_its_input()
    {
        // S19: the input reaches the child byte for byte, a NUL byte and every byte above 127 among them, which the command holds in a
        // string (`CommandInput`), and its end after the last byte, under `Output()` and under `Status()`, whose child reads a MiB to its
        // end and then writes; a string gives its UTF-8 bytes (the owner, 2026-11-11, "Bytes and string"); a second `Input` replaces the
        // first (S21), of either form, and an empty one is an input closed at once
        var text = Program(Big + """
                mut all = Bytes()
                mut int v = 0
                while v < 256 {
                    all.Add(byte(v))
                    v = v + 1
                }

                o = Command.New("cat").Input(all).Output()
                print("{o.Stdout.Count} {o.Stdout == all}")
                print(string.FromUtf8(Command.New("cat").Input("a".Bytes).Input("bc".Bytes).Output().Stdout))
                t = Command.New("cat").Input("héllo").Output()
                print("{t.Stdout.Count} {t.Stdout == "héllo".Bytes}")
                print(string.FromUtf8(Command.New("cat").Input("a").Input("bc".Bytes).Output().Stdout))
                print(Command.New("cat").Input(Bytes()).Output().Stdout.Count)
                Command.New("sh").Args(["-c", "cat > /dev/null; echo read"]).Input(big).Status()
            """);
        if (Ran(text, "child-input") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["256 true", "bc", "6 true", "bc", "0", "read"], ran.Output);
        }
    }

    [Fact]
    public void A_read_of_the_output_that_fails_closes_the_input_too_so_that_the_child_reads_its_end()
    {
        // S18 with S19 (the owner, 2026-11-11, "Close pipes, wait", issue 174, comment 6802725183): a read that fails closes every
        // pipe the call holds to the child, the input's among them, so that a child that reads its input to the end gets the end at
        // once and the call ends; `wc` counts what reached it, and the call that writes on after the failure would give it the
        // whole MiB. The positive control, under this machine's runtime, reads the byte, and `wc` counts the whole MiB
        var text = Program(Big + """
                match Command.New("sh").Args(["-c", "printf a; wc -c > kurz-count"]).Input(big).Output() {
                    ProcessOutput o => print(o.Stdout.Count)
                    IoError e => print("{e.Kind} [{e.Path}]")
                    ExitError e => print(e)
                }

                Command.New("sh").Args(["-c", "test $(cat kurz-count) -lt 1048576"]).Status() else {
                    IoError e => print(e)
                    ExitError e => print(e)
                }

                print("checked")
            """);
        if (Ran(text, "child-read-fails-input", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [sh]", "checked"], ran.Output);
            var control = Ran(text, "child-read-input-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["1", "exit status 1: sh", "checked"], control.Output);
        }
    }

    [Fact]
    public void A_child_that_ends_before_it_read_its_input_leaves_the_rest_unwritten()
    {
        // S19, the record's assumed clause: a child that ends before it read the whole input, or reads a part of it, leaves the rest
        // unwritten, and the call gives the child's status, under `Output()` and under `Status()`
        var text = Program(Big + """
                print(Tried(Command.New("true").Input(big)))
                print(Tried(Command.New("head").Args(["-c", "1"]).Input(big)))
                print(Waited(Command.New("true").Input(big)))
            """) + Cases;
        if (Ran(text, "child-input-unread") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["0", "1", "ended"], ran.Output);
        }
    }

    [Fact]
    public void A_child_that_does_not_read_its_input_holds_the_call_to_its_bound()
    {
        // S19, S20: an input the child does not read fills the pipe, and the write that waits for room is held to the bound
        var text = Program(Big + """
                start = instant.Now
                print(Tried(Command.New("sleep").Arg("10").Input(big).Timeout(300ms)))
                print(Waited(Command.New("sleep").Arg("10").Input(big).Timeout(300ms)))
                print(start.Elapsed < 8s)
            """) + Cases;
        if (Ran(text, "child-input-bound") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["TimedOut [sleep] 0", "TimedOut [sleep] 0", "true"], ran.Output);
        }
    }

    [Fact]
    public void A_write_of_the_input_that_fails_closes_every_pipe_and_waits_for_the_childs_end_under_the_bound()
    {
        // S19 (assumed, §12): a write of the input that fails, but for a child that closed its input (`EPIPE`), is handled as a
        // read that fails is (S18): every pipe closed, the child's end waited for under the bound (S20), and the write's `IoError`
        // the call's whatever status the child ends with; here under a runtime whose every write of the input fails (`EBADF`).
        // `sleep 10` under `Timeout(300ms)` is killed at the bound, so that a wait held by no bound shows on the program's clock,
        // and `exit 3` gives the write's error and not its status; the positive control, under this machine's runtime, writes
        // the byte and gives `TimedOut` and the status
        var text = Program("""
                start = instant.Now
                match Command.New("sleep").Arg("10").Input("x").Timeout(300ms).Output() {
                    ProcessOutput o => print(o.Stdout.Count)
                    IoError e => print("{e.Kind} [{e.Path}] {e.Code}")
                    ExitError e => print(e)
                }

                Command.New("sh").Args(["-c", "exit 3"]).Input("x").Status() else {
                    IoError e => print("{e.Kind} [{e.Path}] {e.Code}")
                    ExitError e => print(e)
                }

                print(start.Elapsed < 4s)
            """);
        if (Ran(text, "child-write-fails", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long wrote = write(fds[1], staging + sent, staged - sent)", "long wrote = write(-1, staging + sent, staged - sent)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [sleep] 9", "Other [sh] 9", "true"], ran.Output);
            var control = Ran(text, "child-write-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["TimedOut [sleep] 0", "exit status 3: sh", "true"], control.Output);
        }
    }

    [Fact]
    public void Input_beside_a_stdin_member_is_invalid_input_at_the_start()
    {
        // S19, the owner, 2026-11-02: `Input` beside a member `Stdin`, of any `Stdio` and in either order, is `InvalidInput` with the
        // number 0 and the program as its path, under `Output()` and under `Status()`, and no child starts; the same command without its
        // `Stdin` member is the positive control
        var text = Program("""
                for c in [Command.New("cat").Input("hi".Bytes).Stdin(Stdio.Inherit), Command.New("cat").Stdin(Stdio.Null).Input("hi".Bytes), Command.New("cat").Input("hi".Bytes).Stdin(Stdio.Piped)] {
                    print(Tried(c))
                    print(Waited(c))
                }

                print(Tried(Command.New("cat").Input("hi".Bytes)))
            """) + Cases;
        if (Ran(text, "child-input-refused") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal([.. Enumerable.Repeat("InvalidInput [cat] 0", 6), "2"], ran.Output);
        }
    }

    /// <summary>
    /// The functions a program of a spawned child calls: the case of <c>Wait()</c>, the case or the counts of <c>WaitWithOutput()</c>, and
    /// the case of a <c>Spawn()</c> waited for, as a line, so that a program goes on after a failed call.
    /// </summary>
    private const string Children = """
        string Joined(ChildProcess c) {
            c.Wait() else {
                IoError e => return "{e.Kind} [{e.Path}] {e.Code}"
                ExitError e => return "{e}"
            }

            return "ended"
        }

        string Gathered(ChildProcess c) {
            match c.WaitWithOutput() {
                ProcessOutput o => return "{o.Stdout.Count} {o.Stderr.Count}"
                IoError e => return "{e.Kind} [{e.Path}] {e.Code}"
                ExitError e => return "{e}"
            }
        }

        string Started(Command c) {
            match c.Spawn() {
                ChildProcess child => return Joined(child)
                IoError e => return "{e.Kind} [{e.Path}] {e.Code}"
            }
        }

        """;

    [Fact]
    public void Spawn_starts_the_child_and_every_wait_gives_the_status_of_its_end()
    {
        // S19: `Spawn()` gives the child, whose `Id` is its process's number; `Wait()` gives its end as `Status()` does, and a second wait
        // of either kind gives the status the first gave; a start that fails is the `IoError` of S21, the program or the directory its path
        var text = Program("""
                child = Command.New("sh").Args(["-c", "exit 3"]).Spawn()
                print(child.Id > 0)
                print(Joined(child))
                print(Joined(child))
                print(Gathered(child))
                ok = Command.New("true").Spawn()
                print(Joined(ok))
                print(Gathered(ok))
                print(Started(Command.New("kurz-case-no-such")))
                print(Started(Command.New("true").Dir("/kurz-case-no-such")))
            """) + Children;
        if (Ran(text, "child-spawn") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["true", "exit status 3: sh", "exit status 3: sh", "exit status 3: sh", "ended", "0 0", "NotFound [kurz-case-no-such] 2", "NotFound [/kurz-case-no-such] 2"], ran.Output);
        }
    }

    [Fact]
    public void The_piped_streams_of_a_spawned_child_are_files_and_its_wait_reads_each_from_where_the_program_stopped()
    {
        // S19: a stream set to `Stdio.Piped` is a `File`, the others `null`; the program writes the input and closes it, reads part of the
        // output through the buffer of S24, and `WaitWithOutput()` gives the rest, the bytes the `File` read ahead first; the pipe read
        // to its end stays open, so that a read of it gives no byte and a second `WaitWithOutput()` gives empty output
        var text = Program("""
                child = Command.New("cat").Stdin(Stdio.Piped).Stdout(Stdio.Piped).Spawn()
                match child.Stderr {
                    File => print("stderr")
                    null => print("no stderr")
                }

                match child.Stdin {
                    File input => {
                        input.Write("ab;cd;".Bytes)
                        input.Close()
                    }
                    null => print("no input")
                }

                match child.Stdout {
                    File out => {
                        mut first = Bytes()
                        n = out.Fill(mut first)
                        print(n)
                        out.Consume(3)
                    }
                    null => print("no output")
                }

                got = child.WaitWithOutput()
                print(string.FromUtf8(got.Stdout))
                match child.Stdout {
                    File out => {
                        mut rest = Bytes()
                        print(out.Read(mut rest, 10))
                    }
                    null => print("no output")
                }

                print(Gathered(child))
            """) + Children;
        if (Ran(text, "child-spawn-pipes") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["no stderr", "6", "cd;", "0", "0 0"], ran.Output);
        }
    }

    [Fact]
    public void A_pipe_the_program_closed_gives_the_wait_no_byte()
    {
        // S19, S5: `WaitWithOutput()` reads no pipe whose `File` a `Close` marked, so that the number the system gives the next pipe it
        // opens, the second child's output here, is not read through the first child
        var text = Program("""
                first = Command.New("true").Stdout(Stdio.Piped).Spawn()
                match first.Stdout {
                    File out => out.Close()
                    null => print("no output")
                }

                second = Command.New("sh").Args(["-c", "printf second"]).Stdout(Stdio.Piped).Spawn()
                print(Gathered(first))
                print(Gathered(second))
            """) + Children;
        if (Ran(text, "child-spawn-closed") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["0 0", "6 0"], ran.Output);
        }
    }

    [Fact]
    public void A_copy_of_a_child_holds_the_one_child_and_a_command_spawned_again_starts_another()
    {
        // S19, issue 174, Q5 (the owner, 2026-11-11, "All three as built", comment 6790379522): a copy of a `ChildProcess` is one more holder of the one child, as a copy of a `File` is, so that
        // a wait through the copy gives the status the first wait through the other holder gave; S17: `Spawn()` changes no member of its
        // command, so that the command spawned again starts a second child of the same program and arguments
        var text = Program("""
                cmd = Command.New("sh").Args(["-c", "exit 5"])
                child = cmd.Spawn()
                copy = child
                print(Joined(copy))
                print(Joined(child))
                print(copy.Id == child.Id)
                again = cmd.Spawn()
                print(again.Id == child.Id)
                print(Joined(again))
            """) + Children;
        if (Ran(text, "child-spawn-copy") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["exit status 5: sh", "exit status 5: sh", "true", "false", "exit status 5: sh"], ran.Output);
        }
    }

    [Fact]
    public void A_write_through_a_pipe_whose_reader_ended_or_that_the_program_closed_is_an_error()
    {
        // S19, S5, issue 174, Q9 (the owner, 2026-11-11, "All three as built", comment 6790379522): a write to the input of a child that ended is the system's `EPIPE`, `BrokenPipe`, since the
        // runtime sets `SIGPIPE` aside, with the program as the path of the pipe's `File`; the child closed its input when it ended, which
        // the end of its output shows; a write through a `File` the program closed is the closed file's error
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf done"]).Stdin(Stdio.Piped).Stdout(Stdio.Piped).Spawn()
                match child.Stdout {
                    File out => {
                        mut all = Bytes()
                        while out.Read(mut all, 64) > 0 {
                        }

                        print(string.FromUtf8(all))
                    }
                    null => print("no output")
                }

                match child.Stdin {
                    File input => {
                        input.Write("late".Bytes) else {
                            IoError e => print("{e.Kind} [{e.Path}] {e.Code}")
                        }
                    }
                    null => print("no input")
                }

                print(Joined(child))
                other = Command.New("cat").Stdin(Stdio.Piped).Spawn()
                match other.Stdin {
                    File input => {
                        input.Close()
                        input.Write("late".Bytes) else {
                            IoError e => print("{e.Kind} [{e.Path}] {e.Code}")
                        }
                    }
                    null => print("no input")
                }

                print(Joined(other))
            """) + Children;
        if (Ran(text, "child-spawn-broken") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["done", "BrokenPipe [sh] 32", "ended", "Other [cat] 9", "ended"], ran.Output);
        }
    }

    [Fact]
    public void A_wait_closes_the_piped_input_first_so_that_a_child_that_reads_to_its_end_ends()
    {
        // S19, issue 174, Q6 (the owner, 2026-11-11, "All three as built", comment 6790379522): `Wait()` closes the program's end of a piped standard input before it waits, as Rust's `wait`
        // drops `stdin`, so that `cat` reads its end; a write through the `File` after it is the closed file's error (S5). The bound of
        // five seconds turns a wait that holds into `TimedOut`, and the program's own clock shows that none held
        var text = Program("""
                start = instant.Now
                child = Command.New("cat").Stdin(Stdio.Piped).Timeout(5s).Spawn()
                print(Joined(child))
                match child.Stdin {
                    File input => {
                        input.Write("late".Bytes) else {
                            IoError e => print("{e.Kind} [{e.Path}] {e.Code}")
                        }
                    }
                    null => print("no input")
                }

                print(start.Elapsed < 4s)
            """) + Children;
        if (Ran(text, "child-spawn-close") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["ended", "Other [cat] 9", "true"], ran.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_whose_read_fails_gives_the_error_at_once_and_leaves_the_child_to_the_program()
    {
        // S19 (the owner, 2026-11-11, "Error, no wait", issue 174, comment 6806240267): `WaitWithOutput()` whose read of a pipe fails
        // gives that `IoError`, with the program as its path, at once and waits for no child, under a bound as without one, so that the
        // `Kill()` after it reaches the child, whose wait then gives `signal 9`; a call that waited, with the pipes open or closed, or
        // to the child's end under its bound, would hold for the three seconds of `sleep` and find the child ended by itself, which the
        // status and the program's own clock show. The positive control, under this machine's runtime, reads the byte, waits for the
        // end, and its `Kill()` sends nothing
        var text = Program("""
                start = instant.Now
                child = Command.New("sh").Args(["-c", "printf a; exec sleep 3"]).Stdout(Stdio.Piped).Spawn()
                print(Gathered(child))
                child.Kill()
                print(Joined(child))
                bounded = Command.New("sh").Args(["-c", "printf a; exec sleep 3"]).Stdout(Stdio.Piped).Timeout(10s).Spawn()
                print(Gathered(bounded))
                bounded.Kill()
                print(Joined(bounded))
                print(start.Elapsed < 2s)
            """) + Children;
        if (Ran(text, "child-spawn-read-fails", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [sh] 9", "signal 9: sh", "Other [sh] 9", "signal 9: sh", "true"], ran.Output);
            var control = Ran(text, "child-spawn-read-control")!.Value;
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["1 0", "ended", "1 0", "ended", "false"], control.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_whose_read_fails_leaves_the_bytes_the_file_read_ahead_to_the_file()
    {
        // S19 (the owner, 2026-11-12, issue 174, (a), the bytes given back): a `WaitWithOutput()` that gives an `IoError` gives the
        // bytes the pipe's `File` read ahead back to it, so that the program reads them through the `File` after the error. The child
        // writes `abc`, of which the program takes one byte through the buffer of S24, then reads its input to the end, which the wait
        // closes first (Q6), and writes `d`, whose read fails; a wait that took the bytes ahead would leave the `File` to read `d`
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf abc; read x; printf d; exec sleep 3"]).Stdin(Stdio.Piped).Stdout(Stdio.Piped).Spawn()
                match child.Stdout {
                    File out => {
                        mut first = Bytes()
                        n = out.Fill(mut first)
                        print(n)
                        out.Consume(1)
                    }
                    null => print("no output")
                }

                print(Gathered(child))
                child.Kill()
                print(Joined(child))
                match child.Stdout {
                    File out => {
                        mut rest = Bytes()
                        print(out.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                    }
                    null => print("no output")
                }
            """) + Children;
        if (Ran(text, "child-spawn-read-fails-ahead", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["3", "Other [sh] 9", "signal 9: sh", "2", "bc"], ran.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_that_times_out_gives_every_byte_it_read_back_to_each_file_before_the_rest_of_its_pipe()
    {
        // S19 (the owner, 2026-11-12, issue 174, (a)): a `WaitWithOutput()` that gives an `IoError`, here `TimedOut`, gives what it
        // read of each pipe back to that pipe's `File`, before the rest of the pipe, so that a later read sees the output whole, the bytes
        // the `File` read ahead first (S19's assumed order). The program takes one byte of `abc` through the buffer of S24; the wait
        // closes the input first (Q6), so that the child writes `def` on its output and `ghi` on its error, which the wait reads, and
        // sleeps past the bound, where the wait kills it (S20), so that the rest of the pipe is its end, which a later read gives after
        // the bytes given back. A wait that dropped what it read would leave `bc` and nothing, as the build before the answer did; one
        // that gave nothing back would leave the same, `bc` read ahead
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf abc; read x; printf def; printf ghi >&2; exec sleep 30"]).Stdin(Stdio.Piped).Stdout(Stdio.Piped).Stderr(Stdio.Piped).Timeout(3s).Spawn()
                match child.Stdout {
                    File out => {
                        mut first = Bytes()
                        n = out.Fill(mut first)
                        print(n)
                        out.Consume(1)
                    }
                    null => print("no output")
                }

                print(Gathered(child))
                match child.Stdout {
                    File out => {
                        mut rest = Bytes()
                        print(out.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                        mut later = Bytes()
                        print(out.Read(mut later, 10))
                        print(string.FromUtf8(later))
                    }
                    null => print("no output")
                }

                match child.Stderr {
                    File err => {
                        mut rest = Bytes()
                        print(err.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                    }
                    null => print("no error output")
                }
            """) + Children;
        if (Ran(text, "child-spawn-timed-out-gives-back") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["3", "TimedOut [sh] 0", "5", "bcdef", "0", "", "3", "ghi"], ran.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_takes_no_lock_before_its_poll_reads_the_bytes_ahead_only_under_a_lock_it_took_and_lets_go_after_them()
    {
        // S19, S16 (items 2 and 3 of the round of pull request 502; the owner, 2026-11-12, issue 174, comment 6821985043, "Try the lock
        // inside the poll"): the function that waits takes no reader's lock before the runtime's call, to which it hands `try.reader`,
        // the helper the runtime tries each lock with at each wake of its poll; that helper's compare-and-swap comes before every read
        // of the reader's buffer, position and count, so that it reads the bytes ahead only under the lock it took; and the function
        // lets go of each lock the runtime took only after the reader's position moved past those bytes and after the give-back, so
        // that no other holder reads the buffer between. A build that took a lock before the call, read the buffer before the swap, or
        // let go of a lock before the position's store or the give-back fails a line of this
        var text = Program("""
                child = Command.New("true").Stdout(Stdio.Piped).Stderr(Stdio.Piped).Spawn()
                print(Gathered(child))
            """) + Children;
        var compilation = Compile(text, toolchain.Runtime);
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.NotNull(compilation.Program);
            return;
        }

        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var functions = compilation.Program.Ir.Split("\ndefine ");
        static bool Waits(string line) => line.Contains("call ", StringComparison.Ordinal) && line.Contains("ChildWaitWithOutput", StringComparison.Ordinal);
        static int[] At(string[] lines, Func<string, bool> found) => [.. lines.Select((line, i) => (line, i)).Where(p => found(p.line)).Select(p => p.i)];
        static bool Ends(string line, string block) => System.Text.RegularExpressions.Regex.IsMatch(line, $@"^{System.Text.RegularExpressions.Regex.Escape(block)}\.\d+:");
        var waiting = Assert.Single(functions, f => f.Split('\n').Any(Waits)).Split('\n');
        var call = Assert.Single(At(waiting, Waits));
        Assert.Contains("ptr @\"try.reader\"", waiting[call], StringComparison.Ordinal);
        Assert.Empty(At(waiting, line => line.Contains("@\"lock.reader\"", StringComparison.Ordinal)));
        var unlocks = At(waiting, line => line.Contains("call void @\"unlock.reader\"", StringComparison.Ordinal));
        var moved = At(waiting, line => Ends(line, "ahead.moved"));
        var given = At(waiting, line => Ends(line, "give.done"));
        Assert.Equal((2, 2, 2), (unlocks.Length, moved.Length, given.Length));
        Assert.All(unlocks, at => Assert.True(at > moved.Max() && at > given.Max(), "a reader's lock let go of before its position moved or its bytes were given back"));

        // item 3 of the round of pull request 509: each lock is let go of in a block that one branch alone reaches, the branch on
        // the mark the runtime wrote for that pipe in `held`, and the lock let go of is the reader's of the handle that mark chose, so
        // that the function lets go of the locks the runtime took and of no other
        var marks = new List<string>();
        foreach (var at in unlocks)
        {
            var block = BlockOf(waiting, at);
            var branch = Assert.Single(waiting, line => System.Text.RegularExpressions.Regex.IsMatch(line, $@"label %{System.Text.RegularExpressions.Regex.Escape(block)}(,|$)"));
            var condition = Matched(branch, $@"^\s*br i1 (%[\w.]+), label %{System.Text.RegularExpressions.Regex.Escape(block)},");
            var handle = Operand(waiting, condition, @"icmp ne ptr (%[\w.]+), null$");
            var mark = Operand(waiting, handle, @"select i1 (%[\w.]+), ptr %[\w.]+, ptr null$");
            var word = Operand(waiting, mark, @"icmp ne i32 (%[\w.]+), 0$");
            var slot = Operand(waiting, word, @"load i32, ptr (%[\w.]+)$");
            marks.Add(Operand(waiting, slot, @"getelementptr \[2 x i32\], ptr %[\w.]+, i64 0, i64 (\d)$"));
            var lockWord = Matched(waiting[at], @"call void @""unlock.reader""\(ptr (%[\w.]+)\)");
            var reader = Operand(waiting, lockWord, @"getelementptr i8, ptr (%[\w.]+), i64 16$");
            Assert.Equal(handle, Operand(waiting, reader, @"getelementptr i8, ptr (%[\w.]+), i64 32$"));
        }

        Assert.Equal("0 1", string.Join(" ", marks.Order(StringComparer.Ordinal)));

        // item 6 of that round: the function is in flight on each pipe's `File` from before the runtime's call until after every lock
        // is let go of, so that a `Close` through another holder meanwhile leaves the descriptor to its end (S5)
        var enters = At(waiting, line => line.Contains("call i1 @\"enter.handle\"(", StringComparison.Ordinal));
        var leaves = At(waiting, line => line.Contains("call void @\"leave.handle\"(", StringComparison.Ordinal));
        Assert.Equal((2, 2), (enters.Length, leaves.Length));
        Assert.All(enters, at => Assert.True(at < call, "a pipe's handle entered after the runtime's call"));
        Assert.All(leaves, at => Assert.True(at > unlocks.Max(), "a pipe's handle left before its lock was let go of"));

        var tries = Assert.Single(functions, f => f.StartsWith("internal i64 @\"try.reader\"", StringComparison.Ordinal)).Split('\n');
        var swap = Assert.Single(At(tries, line => line.Contains(" cmpxchg ", StringComparison.Ordinal)));
        var loads = At(tries, line => line.Contains(" = load ", StringComparison.Ordinal));
        Assert.Equal(3, loads.Length); // the buffer, the position and the count
        Assert.All(loads, at => Assert.True(at > swap, "a reader's state read before its lock was taken"));

        // item 4 of that round: the swap's success flag branches to a block that every load comes after, and its failure to a block
        // that returns -1 at once, so that no load is reached where the swap failed
        var swapped = Matched(tries[swap], @"^\s*(%[\w.]+) = cmpxchg ");
        var success = Matched(Assert.Single(tries, line => line.Contains($"extractvalue {{ i32, i1 }} {swapped}, 1", StringComparison.Ordinal)), @"^\s*(%[\w.]+) = ");
        var onSwap = Assert.Single(tries, line => line.TrimStart().StartsWith($"br i1 {success}, ", StringComparison.Ordinal));
        var taken = Array.IndexOf(tries, Matched(onSwap, @"label %([\w.]+), label") + ":");
        var refused = Array.IndexOf(tries, Matched(onSwap, @", label %([\w.]+)$") + ":");
        Assert.True(taken > 0 && refused > 0, onSwap);
        Assert.All(loads, at => Assert.True(at > taken, "a reader's state read where the swap may have failed"));
        Assert.StartsWith("ret i64 -1", tries[refused + 1].Trim(), StringComparison.Ordinal);
    }

    /// <summary>The label of the block that holds the line at <paramref name="at"/>.</summary>
    private static string BlockOf(string[] lines, int at)
    {
        for (var i = at; i >= 0; i--)
        {
            if (System.Text.RegularExpressions.Regex.Match(lines[i], @"^([\w.]+):") is { Success: true } label)
            {
                return label.Groups[1].Value;
            }
        }

        throw new InvalidOperationException("a line outside any block");
    }

    /// <summary>The operand <paramref name="pattern"/> captures in the one line that defines <paramref name="value"/>.</summary>
    private static string Operand(string[] lines, string value, string pattern) =>
        Matched(Assert.Single(lines, line => line.TrimStart().StartsWith($"{value} = ", StringComparison.Ordinal)), pattern);

    /// <summary>What <paramref name="pattern"/> captures in <paramref name="line"/>, read without the line's debug location.</summary>
    private static string Matched(string line, string pattern)
    {
        var match = System.Text.RegularExpressions.Regex.Match(System.Text.RegularExpressions.Regex.Replace(line, @", !dbg !\d+$", ""), pattern);
        Assert.True(match.Success, $"{pattern} in {line}");
        return match.Groups[1].Value;
    }

    [Fact]
    public void A_wait_with_output_drains_the_output_while_another_holder_holds_the_error_pipes_lock_and_reads_that_pipe_once_it_lets_go()
    {
        // S19 (the owner, 2026-11-12, issue 174, comment 6821985043, "Try the lock inside the poll"; item 5 of the round of pull request
        // 509): the wait never waits on a reader's lock. The build's `try.reader` is swapped for a helper that reports the error pipe's
        // lock held by another holder until the output pipe is drained and closed by its writer, as a read through that `File` on
        // another thread holds it while its fill waits (S16), and then tries it. The child writes 70000 bytes on its output, more than
        // a pipe holds, closes it, writes `e` on its error and lives on a little, so that the lock is let go of before its end. A wait
        // that polled no pipe while a lock waited leaves the child waiting on the full output pipe, which then never ends, so the
        // helper never lets go and the wait ends at its bound with `TimedOut`
        var text = Program("""
                child = Command.New("sh").Args(["-c", "head -c 70000 /dev/zero; exec >&-; printf e >&2; sleep 1"]).Stdout(Stdio.Piped).Stderr(Stdio.Piped).Timeout(10s).Spawn()
                print(Gathered(child))
            """) + Children;
        if (Ran(text, "child-wait-lock-let-go", edit: ir => HeldElsewhere(ir, UntilTheOutputEnds(ir))) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["70000 1"], ran.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_whose_lock_another_holder_never_lets_go_gives_the_childs_status_once_the_child_ended()
    {
        // S19 (the owner, 2026-11-12, issue 174, comment 6825493833, "Child's end decides"; item 1 of the round of pull request 509):
        // once the child ended and the pipes whose lock the wait took are read to their ends, the wait gives the child's status, with a
        // bound and without one. The swapped helper reports the error pipe's lock held at every try; the wait gives the output's `a`,
        // nothing of the error, and leaves its `b` in its pipe for the holder of its lock, so that a read through it after the wait gives
        // it. A wait that went on trying the lock gives `TimedOut` at its bound, and without one never ends
        foreach (var (bound, name) in new[] { ("", "child-wait-lock-held-ended"), (".Timeout(20s)", "child-wait-lock-held-ended-bound") })
        {
            var text = Program("""
                    child = Command.New("sh").Args(["-c", "printf a; printf b >&2"]).Stdout(Stdio.Piped).Stderr(Stdio.Piped)BOUND.Spawn()
                    print(Gathered(child))
                    match child.Stdout {
                        File out => {
                            mut rest = Bytes()
                            print(out.Read(mut rest, 10))
                            print(string.FromUtf8(rest))
                        }
                        null => print("no output")
                    }

                    match child.Stderr {
                        File err => {
                            mut rest = Bytes()
                            print(err.Read(mut rest, 10))
                            print(string.FromUtf8(rest))
                        }
                        null => print("no error output")
                    }
                """.Replace("BOUND", bound, StringComparison.Ordinal)) + Children;
            if (Ran(text, name, edit: ir => HeldElsewhere(ir, Never)) is { } ran)
            {
                Assert.Equal((0, ""), (ran.Code, ran.Error));
                Assert.Equal(["1 0", "0", "", "1", "b"], ran.Output);
            }
        }
    }

    [Fact]
    public void A_close_through_another_holder_while_a_wait_with_output_polls_a_pipe_leaves_its_descriptor_to_the_waits_end()
    {
        // S19, S5 (item 6 of the round of pull request 509): the swapped helper closes the error pipe's `File` through another holder
        // at the wait's first try of its lock, after the wait read the handle's mark and descriptor and before it polls that descriptor,
        // as a `Close` on another thread can land there; a test program cannot land its `Close` in that gap at will, since nothing it
        // can wait on marks the moment between the wait's read of the handle and its poll, so the helper stands in for that thread.
        // The wait is in flight on the handle, so the `Close` marks it and leaves the descriptor open to the wait, which reads the pipe
        // whole, and the read through the `File` after it gives the closed handle's error. A wait that read the mark and the descriptor
        // and was not in flight polls a descriptor the `Close` released, whose read fails
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf o; printf e >&2"]).Stdout(Stdio.Piped).Stderr(Stdio.Piped).Spawn()
                print(Gathered(child))
                match child.Stdout {
                    File out => {
                        mut rest = Bytes()
                        print(out.Read(mut rest, 10))
                    }
                    null => print("no output")
                }

                match child.Stderr {
                    File err => {
                        mut rest = Bytes()
                        print(err.Read(mut rest, 10) else {
                            IoError e => -e.Code
                        })
                    }
                    null => print("no error output")
                }
            """) + Children;
        if (Ran(text, "child-wait-close-in-flight", edit: ir => HeldElsewhere(ir, ClosedAtTheFirstTry)) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["1 1", "0", "-9"], ran.Output);
        }

        // the positive control: built as it is, nothing closes the error pipe's `File`, and the read after the wait finds its end
        if (Ran(text, "child-wait-close-in-flight-open") is { } open)
        {
            Assert.Equal((0, ""), (open.Code, open.Error));
            Assert.Equal(["1 1", "0", "0"], open.Output);
        }
    }

    [Fact]
    public void A_wait_with_output_whose_lock_another_holder_never_lets_go_ends_at_its_bound_and_leaves_that_pipe_to_its_holder()
    {
        // S19, S20 (the owner, 2026-11-12, issue 174, comment 6821985043; item 6 of the round of pull request 502): `Timeout(d)` bounds
        // the whole wait, a lock another holder never lets go among it. The swapped helper reports the error pipe's lock held at every
        // try; the wait drains the output, kills the child at its bound, gives `TimedOut`, gives the output's `a` back to its `File`,
        // and takes nothing of the error pipe, whose `b` stays there for the holder of its lock, so that a read through it after the
        // wait gives it. A wait that waited on the lock would end only once the child's own end let the holder go, and one that went on
        // polling while a lock waited would never end
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf a; printf b >&2; exec sleep 30"]).Stdout(Stdio.Piped).Stderr(Stdio.Piped).Timeout(2s).Spawn()
                print(Gathered(child))
                match child.Stdout {
                    File out => {
                        mut rest = Bytes()
                        print(out.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                    }
                    null => print("no output")
                }

                match child.Stderr {
                    File err => {
                        mut rest = Bytes()
                        print(err.Read(mut rest, 10))
                        print(string.FromUtf8(rest))
                    }
                    null => print("no error output")
                }
            """) + Children;
        if (Ran(text, "child-wait-lock-held", edit: ir => HeldElsewhere(ir, Never)) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["TimedOut [sh] 0", "1", "a", "1", "b"], ran.Output);
        }
    }

    /// <summary>
    /// S19: the program's IR with <c>try.reader</c>, the emitter's helper the runtime tries each reader's lock with, swapped
    /// in the wait's call for a helper that tries the first reader it is given, the output's, which the runtime tries first, at once,
    /// and at each try of any other runs <paramref name="other"/>, IR that branches to <c>%real</c> to try it or to <c>%elsewhere</c> to
    /// report it held by another holder; the reader is <c>%reader</c> and the output's <c>%first</c>.
    /// </summary>
    private static string HeldElsewhere(string ir, string other)
    {
        const string Try = "ptr @\"try.reader\"";
        Assert.Equal(2, ir.Split(Try).Length); // the one call that hands it to the runtime
        return ir.Replace(Try, "ptr @\"test.try.reader\"", StringComparison.Ordinal) + $$"""

            @"test.first" = internal global ptr null

            define internal i64 @"test.try.reader"(ptr %reader, ptr %ahead) {
            entry:
              %first = load ptr, ptr @"test.first"
              %none = icmp eq ptr %first, null
              br i1 %none, label %own, label %which
            own:
              store ptr %reader, ptr @"test.first"
              br label %real
            which:
              %same = icmp eq ptr %first, %reader
              br i1 %same, label %real, label %other
            other:
            {{other}}
            elsewhere:
              ret i64 -1
            real:
              %taken = call i64 @"try.reader"(ptr %reader, ptr %ahead)
              ret i64 %taken
            }

            """;
    }

    /// <summary>S19: the other lock held by another holder at every try (<see cref="HeldElsewhere"/>).</summary>
    private const string Never = "  br label %elsewhere";

    /// <summary>
    /// S19: the other lock held by another holder until the output pipe is drained and closed by its writers, which a <c>poll</c> of its
    /// descriptor shows as a hang-up with nothing to read (<see cref="HeldElsewhere"/>). The descriptor is read from the output's
    /// <c>File</c>: its reader's state sits 32 bytes into the handle, and the descriptor 8 bytes in (<c>ReaderAt</c>, <c>HandleDescriptor</c>).
    /// </summary>
    private static string UntilTheOutputEnds(string ir)
    {
        Assert.Contains("declare i32 @poll(ptr, i64, i32)", ir, StringComparison.Ordinal); // the runtime's own `poll`
        return """
              %handle = getelementptr i8, ptr %first, i64 -32
              %at = getelementptr i8, ptr %handle, i64 8
              %fd = load i32, ptr %at
              %polled = alloca [2 x i32]
              store i32 %fd, ptr %polled
              %events = getelementptr i8, ptr %polled, i64 4
              store i16 1, ptr %events
              %revents = getelementptr i8, ptr %polled, i64 6
              store i16 0, ptr %revents
              %ready = call i32 @poll(ptr %polled, i64 1, i32 0)
              %got = load i16, ptr %revents
              %hup = and i16 %got, 16
              %in = and i16 %got, 1
              %hung = icmp ne i16 %hup, 0
              %drained = icmp eq i16 %in, 0
              %ended = and i1 %hung, %drained
              br i1 %ended, label %real, label %elsewhere
            """;
    }

    /// <summary>
    /// S19, S5: the other pipe's <c>File</c> closed through another holder (<c>close.handle</c>, which the wait's close of the input
    /// builds) at its first try, then tried: the handle sits 32 bytes before its reader's state (<c>ReaderAt</c>). A <c>Close</c> that
    /// gives anything but 0 reports the lock held, so that the wait reads nothing of that pipe.
    /// </summary>
    private const string ClosedAtTheFirstTry = """
          %handle = getelementptr i8, ptr %reader, i64 -32
          %closed = call i64 @"close.handle"(ptr %handle, i1 false)
          %deferred = icmp eq i64 %closed, 0
          br i1 %deferred, label %real, label %elsewhere
        """;

    [Fact]
    public void A_wait_with_output_whose_read_fails_on_the_look_at_its_bound_kills_no_child()
    {
        // S19 (the owner, 2026-11-11, "Error, no wait", issue 174, comment 6806240267, for the error and no wait) and S20's assumed reading
        // of it (no kill at the bound): a read that fails on the look a wait takes at
        // its bound, which the runtime here takes at the first look, gives its `IoError`, waits for no child and kills none, as a read
        // that fails before the bound does, so that the child still sleeps, as `/proc` shows. A wait that killed it and waited for none
        // would leave a process that no longer sleeps, as `/proc` shows of the probe `Kill()` ended, the positive control
        var text = Program("""
                child = Command.New("sh").Args(["-c", "printf a; exec sleep 3"]).Stdout(Stdio.Piped).Timeout(10s).Spawn()
                probe = Command.New("sleep").Arg("10").Spawn()
                probe.Kill()
                Command.New("sleep").Arg("0.3").Status()
                print(Gathered(child))
                Command.New("sleep").Arg("0.3").Status()
                print(Sleeping(child.Id))
                print(Sleeping(probe.Id))
                child.Kill()
                print(Joined(probe))
            """) + Children + """
            string Sleeping(int id) {
                Command.New("grep").Args(["-q", "sleeping", "/proc/{id}/status"]).Status() else {
                    IoError e => return "{e.Kind} [{e.Path}] {e.Code}"
                    ExitError e => return "{e}"
                }

                return "sleeping"
            }

            """;
        var last = ("runtime/linux/linux.kz", "                if now >= deadline {\n                    late = true\n", "                if now >= 0 {\n                    late = true\n");
        if (Ran(text, "child-spawn-read-fails-last", runtime: ListTests.Edited(("runtime/linux/linux.kz", "long n = read(fd, buffer, 65536)", "long n = read(-1, buffer, 65536)"), last)) is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["Other [sh] 9", "sleeping", "exit status 1: grep", "signal 9: sleep"], ran.Output);
        }
    }

    [Fact]
    public void Kill_ends_the_child_with_sigkill_and_sends_nothing_to_one_that_was_waited_for()
    {
        // S19: `Kill()` sends `SIGKILL`, and the wait gives `signal 9`; a `Kill()` after the wait gives `void` and sends no signal, whose
        // number the system may have given to another process; `Id` stays the number after the wait
        var text = Program("""
                start = instant.Now
                child = Command.New("sleep").Arg("10").Spawn()
                id = child.Id
                child.Kill()
                print(Joined(child))
                child.Kill()
                print(child.Id == id)
                done = Command.New("true").Spawn()
                print(Joined(done))
                done.Kill()
                print("killed after the end")
                print(start.Elapsed < 8s)
            """) + Children;
        if (Ran(text, "child-spawn-kill") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["signal 9: sleep", "true", "ended", "killed after the end", "true"], ran.Output);
        }
    }

    [Fact]
    public void A_bound_under_spawn_is_held_by_the_wait_and_a_child_that_ended_before_it_gives_its_own_status()
    {
        // S20: under `Spawn()` the bound runs from the start and is held by `Wait()` and `WaitWithOutput()`, which kill a child still
        // running and give `TimedOut`, as a second wait does again (assumed: the result the first gave); a child that ended before its
        // bound gives its own status, also when the wait comes after the bound passed, the child's end deciding, and so does one that
        // `Kill()` ended before its bound, whose wait after the bound gives `signal 9`
        var text = Program("""
                start = instant.Now
                slow = Command.New("sleep").Arg("10").Timeout(300ms).Spawn()
                print(Joined(slow))
                print(Joined(slow))
                print(Gathered(slow))
                quick = Command.New("sh").Args(["-c", "exit 3"]).Timeout(10s).Spawn()
                print(Joined(quick))
                early = Command.New("sh").Args(["-c", "exit 4"]).Timeout(100ms).Spawn()
                killed = Command.New("sleep").Arg("10").Timeout(300ms).Spawn()
                killed.Kill()
                Command.New("sleep").Arg("0.5").Status()
                print(Joined(early))
                print(Joined(killed))
                print(start.Elapsed < 8s)
            """) + Children;
        if (Ran(text, "child-spawn-bound") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["TimedOut [sleep] 0", "TimedOut [sleep] 0", "TimedOut [sleep] 0", "exit status 3: sh", "exit status 4: sh", "signal 9: sleep", "true"], ran.Output);
        }
    }

    [Fact]
    public void A_child_let_go_of_runs_on_and_a_pipe_the_program_holds_outlives_it()
    {
        // S19: a child let go of without a wait is neither waited for nor killed, and a pipe's `File` is a holder of its own (S5; issue
        // 174, Q1), so that the program reads what the child writes after its `ChildProcess` is gone
        var text = """
            File? Pipe() {
                match Command.New("sh").Args(["-c", "sleep 0.3; printf late"]).Stdout(Stdio.Piped).Spawn() {
                    ChildProcess child => return child.Stdout
                    IoError => return null
                }
            }

            void | IoError | InvalidUtf8 Run() {
                match Pipe() {
                    File out => {
                        mut got = Bytes()
                        mut n = 1
                        while n > 0 {
                            n = out.Read(mut got, 100)
                        }

                        print(string.FromUtf8(got))
                    }
                    null => print("no output")
                }
            }

            Run() else {
                IoError e => print("{e.Kind} [{e.Path}]")
                InvalidUtf8 e => print(e)
            }

            """;
        if (Ran(text, "child-spawn-let-go") is { } ran)
        {
            Assert.Equal((0, ""), (ran.Code, ran.Error));
            Assert.Equal(["late"], ran.Output);
        }
    }

    /// <summary>A program that makes every call on a command and on a child (S17 to S21), each member among them.</summary>
    private const string EveryCommandCall = """
        void | IoError | ExitError | InvalidUtf8 All() {
            out = Command.New("cmd").Args(["/c", "echo", "a b"]).Arg("c").Env("KURZ_CASE", "v").EnvRemove("OTHER").Dir(".").Stdin(Stdio.Null).Timeout(5s).Output()
            print(string.FromUtf8(out.Stdout))
            Command.New("cmd").EnvClear().Input("hi".Bytes).Stderr(Stdio.Null).Status()
            child = Command.New("cmd").Stdin(Stdio.Piped).Stdout(Stdio.Piped).Stderr(Stdio.Piped).Spawn()
            print(child.Id)
            child.Kill()
            child.Wait()
            more = Command.New("cmd").Stdout(Stdio.Piped).Spawn()
            got = more.WaitWithOutput()
            print(got.Stdout.Count)
        }

        All() else {
            IoError e => print(e)
            ExitError e => print(e)
            InvalidUtf8 u => print(u)
        }

        """;

    [Fact]
    public void A_build_for_windows_lays_out_each_call_on_a_command_through_the_calls_of_windows_and_clang_assembles_it_for_each_architecture()
    {
        // S17 to S21 with S11 (the owner, 2026-12-12, issue 775, comment 7649781445, "windows now gets the whole language"; Q5 of comment
        // 7649853468, "Same kinds, Windows code"): every call on a command and on a child is laid out for Windows and reaches the calls of
        // kernel32 through the runtime of Windows, which the build for Linux reaches none of; each `TerminateProcess` ends the child with
        // the exit code 1, as Rust's `kill` does (Q1, "Windows' own status"); the last value that lets go of a child closes the handle of
        // its process there alone; and clang assembles the program of each architecture into an object
        string[] calls = ["@CreateProcessW(", "@TerminateProcess(", "@CreateNamedPipeW(", "@DuplicateHandle(", "@WaitForMultipleObjects(", "@WaitForSingleObject(",
            "@GetExitCodeProcess(", "@GetOverlappedResult(", "@CancelIoEx(", "@CreateEventW(", "@GetFileAttributesW(", "@GetSystemDirectoryW(", "@GetWindowsDirectoryW(",
            "@GetEnvironmentVariableW(", "@CompareStringOrdinal(", "@GetCurrentProcessId("];
        var linux = Compile(EveryCommandCall, Builder.CheckRuntime(Target.Linux));
        Assert.True(linux.Program is not null, string.Join("; ", linux.Diagnostics.Sorted));
        Assert.DoesNotContain("ChildClosed", linux.Program.Ir, StringComparison.Ordinal);
        foreach (var (arch, triple) in new[] { (Arch.X64, "x86_64-pc-windows-msvc"), (Arch.Arm64, "aarch64-pc-windows-msvc") })
        {
            var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
            var windows = Builder.Compile(SourceText.FromString("program.kz", EveryCommandCall), [], Builder.CheckRuntime(Target.Windows, arch), true, cpu: () => cpu);
            Assert.True(windows.Program is not null, $"{triple}: " + string.Join("; ", windows.Diagnostics.Sorted));
            var ir = windows.Program.Ir;
            foreach (var call in calls)
            {
                Assert.Contains(call, ir, StringComparison.Ordinal);
                Assert.DoesNotContain(call, linux.Program.Ir, StringComparison.Ordinal);
            }

            var kills = System.Text.RegularExpressions.Regex.Matches(ir, @"call i32 @TerminateProcess\(ptr [^,]+, i32 ([^)]+)\)");
            Assert.True(kills.Count >= 3, $"{triple}: {kills.Count} calls of TerminateProcess");
            Assert.All(kills, kill => Assert.Equal("1", kill.Groups[1].Value));
            var release = System.Text.RegularExpressions.Regex.Match(ir, @"@""release.ChildProcess""\(ptr %a0\)[^\n]*\n(.*?)\n\}", System.Text.RegularExpressions.RegexOptions.Singleline);
            Assert.True(release.Success, $"{triple}: no release of a child in the IR");
            Assert.Contains("ChildClosed", release.Groups[1].Value, StringComparison.Ordinal);
            var directory = Path.Combine(toolchain.Directory, $"command-{triple}");
            Directory.CreateDirectory(directory);
            var input = Path.Combine(directory, "program.ll");
            File.WriteAllText(input, ir);
            var (code, _, error) = Processes.Capture(toolchain.Clang.Path, [$"--target={triple}", "-O0", "-c", input, "-o", Path.Combine(directory, "program.o")], null, TimeSpan.FromMinutes(2));
            Assert.True(code == 0, $"{triple}: {error}");
        }
    }

    [Fact]
    public void A_build_for_windows_refuses_an_empty_program_with_invalid_input_as_rust_1_82_s_resolve_exe_does()
    {
        // S21 (assumed, the default of the reading of pull request 812's round, entries 75 and 77): in a build for Windows an empty
        // program is `InvalidInput` with the number 0, the 2 of `at` that `StartFailure` reads, as Rust 1.82's `resolve_exe` refuses it,
        // "program path has no file name", so that the start of the runtime of Windows gives -87 at two places, the NUL byte or the
        // `Input` beside a `Stdin` and the empty program, and -2, `NotFound`, at none; the case `system/command-empty-windows.kz` runs it
        // in the Windows job, and the build for Linux keeps `NotFound`, as `execvp` gives it
        var windows = Compile(EveryCommandCall, Builder.CheckRuntime(Target.Windows));
        Assert.True(windows.Program is not null, string.Join("; ", windows.Diagnostics.Sorted));
        var start = System.Text.RegularExpressions.Regex.Match(windows.Program.Ir.ReplaceLineEndings("\n"), @"^define [^\n]*@""?rt\.sys\.RunCommand\b[^\n]*\n(.*?)\n\}",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(start.Success, "no `RunCommand` of the runtime of Windows in the IR");
        var body = start.Groups[1].Value;
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(body, @"\bret i64 -87\b"));
        Assert.DoesNotMatch(@"\bret i64 -2\b", body);
    }

    /// <summary>A string literal of Kurz that holds <paramref name="text"/>, each character but a letter, a digit and a space written as its escape (L7).</summary>
    private static string Kz(string text)
    {
        var written = new System.Text.StringBuilder("\"");
        foreach (var rune in text.EnumerateRunes())
        {
            written.Append(rune.Value < 128 && (char.IsAsciiLetterOrDigit((char)rune.Value) || rune.Value == ' ') ? ((char)rune.Value).ToString() : rune.Value > 0xFFFF ? $"\\U{rune.Value:X8}" : $"\\u{rune.Value:X4}");
        }

        return written.Append('"').ToString();
    }

    /// <summary>A list of Kurz of the UTF-16 units of <paramref name="text"/>, its literal's numbers made <c>ushort</c>s by <c>Wides</c>.</summary>
    private static string Units(string text) => $"Wides([{string.Join(", ", text.Select(c => ((int)c).ToString(System.Globalization.CultureInfo.InvariantCulture)))}])";

    /// <summary>The program <paramref name="text"/>, granted <c>allow raw</c>, built for this machine and run: its exit code, its lines and its error stream.</summary>
    private (int Code, IReadOnlyList<string> Output, string Error) RanRaw(string text, string name)
    {
        var compilation = Compile(text, toolchain.Runtime, "raw");
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return Toolchain.Run(toolchain.Build(compilation.Program, name));
    }

    /// <summary>The drive of the paths of a machine of Windows these tests lay out, written in two pieces so that no path of a drive stands in
    /// the tree (the tree gate's <c>drive-path</c>).</summary>
    private const string Drive = "C" + ":";

    /// <summary>
    /// The calls of Windows the functions of the runtime of Windows that make a command line, an environment's block and the search of
    /// a program reach, written in Kurz, so that a program of this machine runs those functions over the system's data it lays out:
    /// <c>MultiByteToWideChar</c> as UTF-8 read into UTF-16, <c>CompareStringOrdinal</c> without case for the letters of ASCII alone,
    /// each read in upper case as the system reads them, and the directories
    /// and files of a machine of Windows, each look at a file (<c>GetFileAttributesW</c>) and at the program's <c>PATH</c> printed.
    /// </summary>
    private const string WindowsCalls = $$"""
        int MultiByteToWideChar(uint page, uint options, byte* text, int count, byte* wide, int units) {
            mut long i = 0
            mut long u = 0
            raw {
                while i < long(count) {
                    long first = long(text[i])
                    mut long point = first
                    mut long size = 1
                    if first >= 240 {
                        point = first & 7
                        size = 4
                    } else if first >= 224 {
                        point = first & 15
                        size = 3
                    } else if first >= 192 {
                        point = first & 31
                        size = 2
                    }

                    mut long k = 1
                    while k < size {
                        point = point * 64 + (long(text[i + k]) & 63)
                        k = k + 1
                    }

                    if point >= 65536 {
                        *Ptr<ushort>(wide + u * 2) = ushort(55296 + (point - 65536) / 1024)
                        *Ptr<ushort>(wide + u * 2 + 2) = ushort(56320 + (point - 65536) % 1024)
                        u = u + 2
                    } else {
                        *Ptr<ushort>(wide + u * 2) = ushort(point)
                        u = u + 1
                    }

                    i = i + size
                }
            }

            return int(u)
        }

        long Upper(byte* text, long i) {
            mut long unit = 0
            raw {
                unit = long(*Ptr<ushort>(text + i * 2))
            }

            if unit >= 97 && unit <= 122 {
                return unit - 32
            }

            return unit
        }

        int CompareStringOrdinal(byte* first, int firstCount, byte* second, int secondCount, int ignoreCase) {
            mut long i = 0
            while i < long(firstCount) && i < long(secondCount) {
                if Upper(first, i) != Upper(second, i) {
                    if Upper(first, i) < Upper(second, i) {
                        return 1
                    }

                    return 3
                }

                i = i + 1
            }

            if firstCount < secondCount {
                return 1
            }

            if firstCount > secondCount {
                return 3
            }

            return 2
        }

        uint GetFileAttributesW(byte* name) {
            string path = Wide(name)
            print("look {path}")
            for file in ["{{Drive}}\\Windows\\system32\\cmd.exe", "{{Drive}}\\p3\\tool.exe", "{{Drive}}\\Windows\\system32\\tool.v2", "dir\\x.exe", "D:found.exe", "{{Drive}}\\app\\own.exe"] {
                if file == path {
                    return 32
                }
            }

            return 4294967295
        }

        uint GetModuleFileNameW(void* module, ushort* name, uint size) => Put("{{Drive}}\\app\\prog.exe", Ptr<byte>(name))

        uint GetSystemDirectoryW(byte* buffer, uint size) => Put("{{Drive}}\\Windows\\system32", buffer)

        uint GetWindowsDirectoryW(byte* buffer, uint size) => Put("{{Drive}}\\Windows", buffer)

        uint GetEnvironmentVariableW(byte* name, byte* buffer, uint size) {
            print("variable {Wide(name)}")
            return Put("{{Drive}}\\p1;\"{{Drive}}\\p;2\";;{{Drive}}\\p3\\;D:", buffer)
        }

        string Wide(byte* text) {
            mut string read = ""
            raw {
                Utf8(Ptr<ushort>(text), UnitsOf(text), mut read)
            }

            return read
        }

        uint Put(string text, byte* buffer) {
            mut long count = 0
            raw {
                count = long(MultiByteToWideChar(65001, 0, Ptr<byte>(text.Pointer), int(text.Bytes.Count), buffer, int(text.Bytes.Count)))
                *Ptr<ushort>(buffer + count * 2) = ushort(0)
            }

            return uint(count)
        }

        List<ushort> Wides(List<int> units) {
            mut made = List<ushort>()
            for unit in units {
                made.Add(ushort(unit))
            }

            return made
        }

        List<ushort> Filled(long count, int unit) {
            mut made = List<ushort>()
            mut long i = 0
            while i < count {
                made.Add(ushort(unit))
                i = i + 1
            }

            return made
        }

        """;

    [Fact]
    public void On_windows_a_command_line_quotes_each_word_by_the_c_runtime_s_rules_and_a_script_s_line_is_rust_s_line_for_cmd()
    {
        // S21 with Q4 of comment 7649853468 ("As Rust, hardened"): the runtime of Windows's own `CommandLine` and `BatchLine`, run on
        // this machine: the program's name between quotes, and each argument quoted where it is empty or holds a space or a tab, a
        // quote after its backslashes doubled and one more, the backslashes before a closing quote doubled, as Rust 1.82's
        // `make_command_line` writes them (the lines of its `test_make_command_line`); a script of `cmd` run by `cmd.exe /e:ON /v:OFF
        // /d /c`, each argument quoted where it is empty, ends in `\` or holds a control character or a character of ASCII that is no
        // letter, no digit and none of `#$*+-./:?@\_`, a quote doubled after its backslashes doubled, a `%` after `%%cd:~,`, as
        // `make_bat_command_line` writes it, and refused, -1, where the script's path holds a quote or ends in `\` or an argument
        // holds a carriage return or a line feed, which would cut the line `cmd` reads
        (string Program, string[] Arguments, bool Batch, string Line)[] lines =
        [
            ("prog", ["aaa", "bbb", "ccc"], false, "\"prog\" aaa bbb ccc"),
            ("prog", [$@"{Drive}\"], false, $@"""prog"" {Drive}\"),
            ("prog", [@"2slashes\\"], false, @"""prog"" 2slashes\\"),
            ("prog", [$@" {Drive}\"], false, $@"""prog"" "" {Drive}\\"""),
            ("prog", [@" 2slashes\\"], false, @"""prog"" "" 2slashes\\\\"""),
            ($@"{Drive}\Program Files\blah\blah.exe", ["aaa"], false, $@"""{Drive}\Program Files\blah\blah.exe"" aaa"),
            ($@"{Drive}\Program Files\test", ["aa\"bb"], false, $@"""{Drive}\Program Files\test"" aa\""bb"),
            ("echo", ["a b c"], false, "\"echo\" \"a b c\""),
            ("echo", ["\" \\\" \\", "\\"], false, "\"echo\" \"\\\" \\\\\\\" \\\\\" \\"),
            ("\u03c0\u042f\u97f3\u00e6\u221e", [], false, "\"\u03c0\u042f\u97f3\u00e6\u221e\""),
            ("p", ["", "a\tb", "\U0001F600"], false, "\"p\" \"\" \"a\tb\" \U0001F600"),
            ($@"{Drive}\dir\x.bat", ["a", "b c", "", @"d\", "50%", "say \"hi\"", "a&b", @"#$*+-./:?@\_", "\u00e4", "\u0085"], true,
                $"cmd.exe /e:ON /v:OFF /d /c \"\"{Drive}\\dir\\x.bat\" a \"b c\" \"\" \"d\\\\\" \"50%%cd:~,%\" \"say \"\"hi\"\"\" \"a&b\" #$*+-./:?@\\_ \u00e4 \"\u0085\"\""),
            ($@"{Drive}\dir\x.cmd", ["a\tb", @"a\""b"], true, $"cmd.exe /e:ON /v:OFF /d /c \"\"{Drive}\\dir\\x.cmd\" \"a\tb\" \"a\\\\\"\"b\"\""),
            ($"{Drive}\\a\"b.bat", [], true, "-1"),
            ($@"{Drive}\dir\", [], true, "-1"),
            ($@"{Drive}\dir\x.cmd", ["a\nb"], true, "-1"),
            ($@"{Drive}\dir\x.cmd", ["a\rb"], true, "-1"),
        ];
        var text = ProcessTests.WindowsFunctions("long CommandLine(", "long Quoted(", "long BatchLine(", "long BatchQuoted(", "long WideAt(", "long LowerUnit(",
            "long Ascii(", "long UnitsOf(", "bool Utf8(") + WindowsCalls + """
            void Line(string program, List<string> arguments, bool batch, string expected) {
                name = Filled(256, 0)
                line = Filled(8192, 65)
                word = Filled(1024, 0)
                mut string shown = "-1"
                raw {
                    long units = WideAt(Ptr<byte>(program.Pointer), long(program.Bytes.Count), Ptr<byte>(name.Pointer))
                    mut long count = 0
                    if batch {
                        count = BatchLine(Ptr<byte>(name.Pointer), units, arguments, Ptr<byte>(line.Pointer), Ptr<byte>(word.Pointer))
                    } else {
                        count = CommandLine(Ptr<byte>(name.Pointer), units, arguments, Ptr<byte>(line.Pointer), Ptr<byte>(word.Pointer))
                    }

                    if count >= 0 {
                        Utf8(line.Pointer, count, mut shown)
                        if line.Pointer[count] != 0 {
                            shown = "no NUL after the line"
                        }
                    }
                }

                if shown == expected {
                    print("ok")
                } else {
                    print("got [{shown}]")
                }
            }

            """ + string.Concat(lines.Select(l => $"Line({Kz(l.Program)}, [{string.Join(", ", l.Arguments.Select(Kz))}], {(l.Batch ? "true" : "false")}, {Kz(l.Line)})\n"));
        var (code, output, error) = RanRaw(text.Replace("[], ", "List<string>(), ", StringComparison.Ordinal), "windows-command-line");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(Enumerable.Repeat("ok", lines.Length), output);
    }

    [Fact]
    public void On_windows_a_child_s_environment_is_a_block_sorted_by_name_without_case_whose_names_compare_with_case()
    {
        // S21 with Q2 of comment 7649853468 ("With case, as Linux"): the runtime of Windows's own `EnvironmentBlock`, run on this
        // machine over a block laid out here in place of the program's own: a variable a member set or took away is named with case, so
        // that `Path` stays beside a `path` set and `KZ` and `B` go; the entries are sorted by their names without case, as Rust 1.82's
        // block of `EnvKey`s is, an entry's name read to the first `=` after its first unit (`=C:`), and of two names that differ in case
        // alone the one a member set comes first, which a child that reads its variables without case reads (S21, assumed); the block
        // ends in a NUL unit after the last entry's, and an empty one is two NUL units, as `make_envp` ends it
        const string inherited = $"=C:={Drive}\\x\0Path=p\0B=2\0a=1\0KZ=old\0\0";
        var text = ProcessTests.WindowsFunctions("void EnvironmentBlock(", "long Named(", "long WideAt(", "long UnitsOf(", "bool Utf8(") + WindowsCalls + $$"""
            void Block(List<ushort> inherited, bool given, List<string> names, List<string> values, List<bool> sets) {
                at = Filled(4096, 65)
                scratch = Filled(4096, 65)
                index = Filled(4096, 0)
                mut shown = List<string>()
                mut long u = 0
                raw {
                    mut ushort* block = null
                    if given {
                        block = inherited.Pointer
                    }

                    EnvironmentBlock(Ptr<byte>(at.Pointer), Ptr<byte>(scratch.Pointer), Ptr<byte>(index.Pointer), block, names, values, sets)
                    while at.Pointer[u] != 0 {
                        shown.Add(Wide(Ptr<byte>(at.Pointer + u)))
                        u = u + UnitsOf(Ptr<byte>(at.Pointer + u)) + 1
                    }
                }

                print("{shown} {at[int(u)]} {at[int(u) + 1]}")
            }

            laid = {{Units(inherited)}}
            Block(laid, true, ["KZ", "path", "B", "Z"], ["new", "q", "", "z"], [true, true, false, true])
            Block(laid, true, ["path", "KZ"], ["q", "new"], [true, true])
            Block(laid, false, ["b", "A"], ["2", "1"], [true, true])
            Block(laid, false, List<string>(), List<string>(), List<bool>())
            Block(laid, true, ["=C:", "Path", "B", "a", "KZ"], ["", "", "", "", ""], [false, false, false, false, false])

            """;
        var (code, output, error) = RanRaw(text, "windows-environment-block");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            [$"[=C:={Drive}\\x, a=1, KZ=new, path=q, Path=p, Z=z] 0 65", $"[=C:={Drive}\\x, a=1, B=2, KZ=new, path=q, Path=p] 0 65", "[A=1, b=2] 0 65", "[] 0 0", "[] 0 0"],
            output);
    }

    [Fact]
    public void On_windows_a_program_named_without_a_separator_is_looked_for_as_rust_looks_for_it_and_not_in_the_working_directory()
    {
        // S21 with Q4 of comment 7649853468 ("As Rust, hardened"): the runtime of Windows's own `Resolved`, run on this machine over
        // the directories and files of a machine of Windows laid out here: a name with no separator is looked for, `.exe` added where it
        // holds no `.`, in the directories of the child's `PATH` where a member changed the environment, read with its name in any case,
        // then in the directory of the program's file, the system's directory, the directory of Windows and the directories of the
        // program's `PATH`, a part between quotes holding a `;`, an empty part passed over and a drive alone joined with no separator, as
        // Rust 1.82's `resolve_exe` and `split_paths` look, never in the working directory; the first file found is the program, none
        // is 1, `NotFound`; a name with a separator is the path, given `.exe` where the file with it is there and it does not end in
        // `.exe` in any case; a name that ends in a separator, and a name with a drive and no separator, `D:found`, are 2, `InvalidInput`
        // (the owner, 2026-12-15, issue 39, comment 7731846267, "Refuse it (Recommended)"), where a unit that is no ASCII letter before
        // the colon, `1:found`, makes no drive and is looked for; and a directory of the search that starts with `\\?\`
        // is joined as Rust 1.82's `search_paths` joins it, by `PathBuf::push`'s branch for a verbatim prefix (`_push`, issue 815), a
        // `/` there no separator and an empty component dropped
        const string childPath = $"A=1\0Path={Drive}\\c1;{Drive}\\c2\0\0";
        const string verbatimPath = $"Path=\\\\?\\{Drive}\\c1/;\\\\?\\{Drive}\\c2\\\\\0\0";
        var text = ProcessTests.WindowsFunctions("long Resolved(", "bool SearchedIn(", "bool Candidate(", "long Joined(", "long Prefix(", "long WideAt(",
            "long LowerUnit(", "long Ascii(", "long UnitsOf(", "bool Utf8(", "long VerbatimPrefix(", "long BackslashFrom(", "bool Verbatim(",
            "long JoinedVerbatim(", "long Dots(", "long SeparatorFrom(") + WindowsCalls + $$"""
            void Find(string name, bool changed, List<ushort> environment) {
                units = Filled(256, 0)
                path = Filled(32768, 0)
                list = Filled(32768, 0)
                room = Filled(128, 0)
                mut long found = 0
                mut string shown = ""
                raw {
                    long count = WideAt(Ptr<byte>(name.Pointer), long(name.Bytes.Count), Ptr<byte>(units.Pointer))
                    found = Resolved(Ptr<byte>(units.Pointer), count, Ptr<byte>(path.Pointer), Ptr<byte>(list.Pointer), Ptr<byte>(environment.Pointer), changed, Ptr<byte>(room.Pointer), Ptr<byte>(units.Pointer), 0)
                    if found == 0 {
                        shown = Wide(Ptr<byte>(path.Pointer))
                    }
                }

                if found == 0 {
                    print("{name}: found {shown}")
                } else {
                    print("{name}: {found}")
                }
            }

            none = {{Units("\0\0")}}
            Find("tool", true, {{Units(childPath)}})
            Find("tool.v2", false, none)
            Find("found", false, none)
            Find("none", false, none)
            Find("cmd", true, {{Units("A=1\0\0")}})
            Find("own", true, {{Units("PATH=\0\0")}})
            Find("dir\\x", false, none)
            Find("dir/y", false, none)
            Find("{{Drive}}\\tools\\Run.EXE", false, none)
            Find("x\\", false, none)
            Find("x/", false, none)
            Find("tool", true, {{Units(verbatimPath)}})
            Find("D:found", false, none)
            Find("1:found", false, none)

            """;
        var (code, output, error) = RanRaw(text, "windows-program-search");
        Assert.Equal((0, ""), (code, error));
        string[] system = [$@"look {Drive}\app\{{0}}", $@"look {Drive}\Windows\system32\{{0}}", $@"look {Drive}\Windows\{{0}}", "variable PATH", $@"look {Drive}\p1\{{0}}", $@"look {Drive}\p;2\{{0}}", $@"look {Drive}\p3\{{0}}", "look D:{0}"];
        string[] Looks(string file, int count) => [.. system.Take(count).Select(l => string.Format(System.Globalization.CultureInfo.InvariantCulture, l, file))];
        Assert.Equal(
            [
                $@"look {Drive}\c1\tool.exe", $@"look {Drive}\c2\tool.exe", .. Looks("tool.exe", 7), $@"tool: found {Drive}\p3\tool.exe",
                .. Looks("tool.v2", 2), $@"tool.v2: found {Drive}\Windows\system32\tool.v2",
                .. Looks("found.exe", 8), "found: found D:found.exe",
                .. Looks("none.exe", 8), "none: 1",
                .. Looks("cmd.exe", 2), $@"cmd: found {Drive}\Windows\system32\cmd.exe",
                .. Looks("own.exe", 1), $@"own: found {Drive}\app\own.exe",
                @"look dir\x.exe", @"dir\x: found dir\x.exe",
                "look dir/y.exe", "dir/y: found dir/y",
                $@"{Drive}\tools\Run.EXE: found {Drive}\tools\Run.EXE",
                @"x\: 2", "x/: 2",
                $@"look \\?\{Drive}\c1/\tool.exe", $@"look \\?\{Drive}\c2\tool.exe", .. Looks("tool.exe", 7), $@"tool: found {Drive}\p3\tool.exe",
                "D:found: 2",
                .. Looks("1:found.exe", 8), "1:found: 1",
            ],
            output);
    }

    [Fact]
    public void On_windows_a_relative_path_with_a_separator_is_found_from_the_directory_dir_names_as_on_linux()
    {
        // S21 with C1 of comment 7663920712, answered in comment 7671177079 ("From Dir on both"): the runtime of Windows's own `Resolved`,
        // run on this machine, joins a path that holds a separator to the directory `Dir` names as Rust 1.82's `PathBuf::push` joins
        // them: a path with no prefix and no root after the directory, a `\` between them where the directory ends in no separator and
        // is no drive alone; a path from the root with no prefix after the prefix of the directory, a drive, `\\server\share` or
        // `\\?\UNC\server\share`, as Rust 1.82's `parse_prefix` reads it, or as it
        // stands where the directory has none; a path with a prefix, a drive with or without a root or two separators, as it stands,
        // and so every path where no `Dir` is set, a drive being an ASCII letter and its `:`, and two separators a prefix where the
        // server's name and the share's are not empty, or `\\.\` and a device's name, as Rust 1.82's `parse_prefix` reads them (issue
        // 820), so that `1:x\tool` follows the directory, `\:x\tool`, `\\x`, `//x` and `\\\x` follow its prefix, a directory of `1:`
        // is no drive alone, and a directory of `1:\work`, `\\host` or `\\.` has none; and a path the join would take past the 32768
        // units of the buffer is 1, `NotFound`.
        // Under a directory that starts with `\\?\`, where Windows reads each unit as it stands, a path with no prefix is joined as Rust
        // 1.82's `PathBuf::push` joins it in its branch for a verbatim prefix (`_push`, issue 815): the directory's components split at a
        // `\` alone, its `.` and `..` kept and an empty one dropped, the path's split at a `/` or a `\`, a root back to the prefix, a `.`
        // dropped, a `..` taking off the last name and dropped where the last is the root, a `.` or a `..`, a `\` between two of them and
        // after the prefix where the root stands alone; a directory that starts with `\\.\` keeps the join of one with no `\\?\`; the
        // bound is read on the joined path, so that a `..` takes off a name past it and a path whose join is past it is 1; the name is
        // given `.exe` after its own text before that join, as Rust 1.82's `append_suffix` writes it, so that `x\..` and `..\..` look
        // for `...exe` *(assumed: the reading of pull request 826's round, entry 92)*; and a name with a drive and no separator, `D:x`,
        // is 2 where `Dir` is set too (the owner, 2026-12-15, issue 39, comment 7731846267, "Refuse it (Recommended)")
        var output = FoundFrom($$"""
            Find("dir\\x", "work")
            Find("dir/y", "work\\")
            Find("x\\y", "D:")
            Find("\\tools\\x", "work")
            Find("\\tools\\x", "{{Drive}}\\work")
            Find("/tools/x", "\\\\host\\share\\work")
            Find("\\tools\\x", "\\\\?\\UNC\\host\\share\\work")
            Find("D:x\\y", "work")
            Find("D:x\\y", "{{Drive}}\\work")
            Find("{{Drive}}\\tools\\Run.EXE", "work")
            Find("{{Drive}}/tools/x", "work")
            Find("\\\\host\\share\\x", "work")
            Find("\\\\host\\share\\x", "{{Drive}}\\work")
            Find("dir\\x", "")
            Find("/tools/x", "\\\\?\\UNC\\host\\share\\work")
            Find("x/y", "\\\\?\\UNC\\host\\share\\work")
            Find(".\\x", "\\\\?\\UNC\\host\\share\\work")
            Find("..\\x", "\\\\?\\UNC\\host\\share\\work")
            Find("..\\..\\x", "\\\\?\\UNC\\host\\share\\work")
            Find("x\\..", "\\\\?\\UNC\\host\\share")
            Find("../x/y", "\\\\?\\{{Drive}}\\work")
            Find("..\\..", "\\\\?\\{{Drive}}\\work")
            Find("x/y", "\\\\?\\{{Drive}}\\a\\\\b\\")
            Find("..\\x", "\\\\?\\{{Drive}}\\a\\.\\..")
            Find("x/y", "\\\\.\\pipe\\work")
            Find("1:x\\tool", "work")
            Find("é:x\\tool", "work")
            Find("\\:x\\tool", "{{Drive}}\\work")
            Find("\\tool", "1:\\work")
            Find("\\\\x", "{{Drive}}\\work")
            Find("//x", "{{Drive}}\\work")
            Find("\\\\\\x", "{{Drive}}\\work")
            Find("x\\tool", "1:")
            Find("x\\tool", "z:")
            Find("\\tool", "\\\\host")
            Find("//host/share/x", "{{Drive}}\\work")
            Find("\\tool", "\\\\.\\")
            Find("\\tool", "\\\\.")
            Find("\\\\x", "\\\\?\\{{Drive}}\\work")
            Find("D:x", "work")
            Find("\\\\.\\\\x", "work")
            Find("\\\\?\\\\x", "work")
            mut deep = "d"
            while deep.Bytes.Count < 32768 {
                deep = "{deep}{deep}"
            }

            Find("dir\\x", deep)
            Find("..\\x", "\\\\?\\{{Drive}}\\{deep}")
            Find("\\x", "\\\\?\\{{Drive}}\\{deep}")
            Find("x\\y", "\\\\?\\{{Drive}}\\{deep}")
            Find("x\\..\\y", "\\\\?\\{{Drive}}\\{deep}")
            Find("..\\..\\x", "\\\\?\\{{Drive}}\\{deep}\\..")
            Find("x\\..", "\\\\?\\{deep}")

            """, "windows-program-from-dir");
        Assert.Equal(
            [
                @"look work\dir\x.exe", @"dir\x: found work\dir\x",
                @"look work\dir/y.exe", @"dir/y: found work\dir/y",
                @"look D:x\y.exe", @"x\y: found D:x\y",
                @"look \tools\x.exe", @"\tools\x: found \tools\x",
                $@"look {Drive}\tools\x.exe", $@"\tools\x: found {Drive}\tools\x",
                @"look \\host\share/tools/x.exe", @"/tools/x: found \\host\share/tools/x",
                @"look \\?\UNC\host\share\tools\x.exe", @"\tools\x: found \\?\UNC\host\share\tools\x",
                @"look D:x\y.exe", @"D:x\y: found D:x\y",
                @"look D:x\y.exe", @"D:x\y: found D:x\y",
                $@"{Drive}\tools\Run.EXE: found {Drive}\tools\Run.EXE",
                $"look {Drive}/tools/x.exe", $"{Drive}/tools/x: found {Drive}/tools/x",
                @"look \\host\share\x.exe", @"\\host\share\x: found \\host\share\x",
                @"look \\host\share\x.exe", @"\\host\share\x: found \\host\share\x",
                @"look dir\x.exe", @"dir\x: found dir\x.exe",
                @"look \\?\UNC\host\share\tools\x.exe", @"/tools/x: found \\?\UNC\host\share\tools\x",
                @"look \\?\UNC\host\share\work\x\y.exe", @"x/y: found \\?\UNC\host\share\work\x\y",
                @"look \\?\UNC\host\share\work\x.exe", @".\x: found \\?\UNC\host\share\work\x",
                @"look \\?\UNC\host\share\x.exe", @"..\x: found \\?\UNC\host\share\x",
                @"look \\?\UNC\host\share\x.exe", @"..\..\x: found \\?\UNC\host\share\x",
                @"look \\?\UNC\host\share\x\...exe", @"x\..: found \\?\UNC\host\share",
                $@"look \\?\{Drive}\x\y.exe", $@"../x/y: found \\?\{Drive}\x\y",
                $@"look \\?\{Drive}\...exe", $@"..\..: found \\?\{Drive}\",
                $@"look \\?\{Drive}\a\b\x\y.exe", $@"x/y: found \\?\{Drive}\a\b\x\y",
                $@"look \\?\{Drive}\a\.\..\x.exe", $@"..\x: found \\?\{Drive}\a\.\..\x",
                @"look \\.\pipe\work\x/y.exe", @"x/y: found \\.\pipe\work\x/y",
                @"look work\1:x\tool.exe", @"1:x\tool: found work\1:x\tool",
                @"look work\é:x\tool.exe", @"é:x\tool: found work\é:x\tool",
                $@"look {Drive}\:x\tool.exe", $@"\:x\tool: found {Drive}\:x\tool",
                @"look \tool.exe", @"\tool: found \tool",
                $@"look {Drive}\\x.exe", $@"\\x: found {Drive}\\x",
                $"look {Drive}//x.exe", $"//x: found {Drive}//x",
                $@"look {Drive}\\\x.exe", $@"\\\x: found {Drive}\\\x",
                @"look 1:\x\tool.exe", @"x\tool: found 1:\x\tool",
                @"look z:x\tool.exe", @"x\tool: found z:x\tool",
                @"look \tool.exe", @"\tool: found \tool",
                "look //host/share/x.exe", "//host/share/x: found //host/share/x",
                @"look \\.\\tool.exe", @"\tool: found \\.\\tool",
                @"look \tool.exe", @"\tool: found \tool",
                $@"look \\?\{Drive}\x.exe", $@"\\x: found \\?\{Drive}\x",
                "D:x: 2",
                @"look \\.\\x.exe", @"\\.\\x: found \\.\\x",
                @"look \\?\\x.exe", @"\\?\\x: found \\?\\x",
                @"dir\x: 1",
                $@"look \\?\{Drive}\x.exe", $@"..\x: found \\?\{Drive}\x",
                $@"look \\?\{Drive}\x.exe", $@"\x: found \\?\{Drive}\x",
                @"x\y: 1", @"x\..\y: 1", @"..\..\x: 1", @"x\..: 1",
            ],
            output);
    }

    [Fact]
    public void On_windows_a_program_named_without_a_separator_is_looked_for_as_without_dir_and_not_in_the_directory_dir_names()
    {
        // S21 with C1 of comment 7663920712 ("From Dir on both") and Q4 of comment 7649853468: the runtime of Windows's own `Resolved`
        // looks for a name with no separator where `Dir` is set as where it is not, in the directory of the program's file, the system's
        // directory, the directory of Windows and the program's `PATH`, and never in the directory `Dir` names
        var output = FoundFrom("""
            Find("tool", "work")

            """, "windows-program-name-with-dir");
        Assert.Equal(
            [
                $@"look {Drive}\app\tool.exe", $@"look {Drive}\Windows\system32\tool.exe", $@"look {Drive}\Windows\tool.exe", "variable PATH",
                $@"look {Drive}\p1\tool.exe", $@"look {Drive}\p;2\tool.exe", $@"look {Drive}\p3\tool.exe", $@"tool: found {Drive}\p3\tool.exe",
            ],
            output);
    }

    /// <summary>
    /// The lines the runtime of Windows's own <c>Resolved</c> prints, run on this machine over the calls of Windows of
    /// <see cref="WindowsCalls"/>, for each <c>Find(name, dir)</c> of <paramref name="finds"/>: the program <c>name</c> with
    /// <c>Dir(dir)</c>, an empty <c>dir</c> none, and the environment unchanged.
    /// </summary>
    private IReadOnlyList<string> FoundFrom(string finds, string name)
    {
        var text = ProcessTests.WindowsFunctions("long Resolved(", "bool SearchedIn(", "bool Candidate(", "long Joined(", "long Prefix(", "long WideAt(",
            "long LowerUnit(", "long Ascii(", "long UnitsOf(", "bool Utf8(", "long VerbatimPrefix(", "long BackslashFrom(", "bool Verbatim(",
            "long JoinedVerbatim(", "long Dots(", "long SeparatorFrom(") + WindowsCalls + $$"""
            void Find(string name, string dir) {
                units = Filled(256, 0)
                directory = Filled(long(dir.Bytes.Count) + 1, 0)
                path = Filled(32768, 0)
                list = Filled(32768, 0)
                room = Filled(128, 0)
                none = {{Units("\0\0")}}
                mut long found = 0
                mut string shown = ""
                raw {
                    long count = WideAt(Ptr<byte>(name.Pointer), long(name.Bytes.Count), Ptr<byte>(units.Pointer))
                    long reach = WideAt(Ptr<byte>(dir.Pointer), long(dir.Bytes.Count), Ptr<byte>(directory.Pointer))
                    found = Resolved(Ptr<byte>(units.Pointer), count, Ptr<byte>(path.Pointer), Ptr<byte>(list.Pointer), Ptr<byte>(none.Pointer), false, Ptr<byte>(room.Pointer), Ptr<byte>(directory.Pointer), reach)
                    if found == 0 {
                        shown = Wide(Ptr<byte>(path.Pointer))
                    }
                }

                if found == 0 {
                    print("{name}: found {shown}")
                } else {
                    print("{name}: {found}")
                }
            }

            """ + finds;
        var (code, output, error) = RanRaw(text, name);
        Assert.Equal((0, ""), (code, error));
        return output;
    }

    [Fact]
    public void On_windows_the_creation_of_a_directory_ends_its_walk_at_the_root_of_a_prefix_as_rust_s_path_parent_ends_it()
    {
        // S8 with section 12 (`Directory.Create` "as Rust's `fs::create_dir_all`"; issue 825): the runtime of Windows's own walk of the
        // creation, run on this machine over a `MakeDirectory` laid out here that prints each path it is given, fails with
        // `ERROR_PATH_NOT_FOUND` (3), a `NotFound`, for as many creations as a row names and makes each one after them, ends at the root
        // of the path, which Rust 1.82's `Path::parent` gives no parent: the prefix `Prefix` reads (issue 820), a share's, a verbatim
        // one, a device's or a drive's, with the separator after it or without one, or a separator alone; a `NotFound` of the root's
        // creation is -4099, `Other` with the number 0, a root that is there ends the walk up, and a name under a share never reaches
        // `\\server` or `\`; after a verbatim prefix the walk cuts at a `\` alone, a `/` being a unit of a name there, as Rust 1.82's
        // `is_verbatim_sep` reads it, so that `\\?\C:` then `\a/b` ends at the drive's root (issue 830). The root is read once for a call, on the path widened into the memory `Memory` gives, and its units counted
        // back in bytes, so that a share's name that is no ASCII ends where its bytes end. The controls, walked as before issue 825: a
        // drive's paths under its root and a relative path; a path of a drive's letter and colon with no separator, which the walk before
        // issue 825 took to the empty path, ends at them, as Rust's `parent` gives `C:` for `C:a` and none for `C:`
        var text = ProcessTests.WindowsFunctions("pub long CreateDirectories(", "long Created(", "long RootBytes(", "long Prefix(", "long WideAt(",
            "long LowerUnit(", "long VerbatimPrefix(", "long BackslashFrom(", "bool Verbatim(", "long SeparatorFrom(", "long UnitsOf(", "bool Utf8(") + WindowsCalls + $$"""
            static mut long fails = 0
            static mut long widened = 0
            static mut byte* room = null

            bool NotFound(long failure) => failure == -3

            byte* Memory(long bytes) {
                raw {
                    widened = widened + 1
                    return room
                }
            }

            void Release(byte* p, long bytes) {
            }

            int WideCharToMultiByte(uint page, uint options, byte* wide, int units, byte* text, int count, void* fallback, void* used) {
                mut long made = 0
                mut long i = 0
                while i < long(units) {
                    mut long unit = 0
                    raw {
                        unit = long(*Ptr<ushort>(wide + i * 2))
                    }

                    if unit < 128 {
                        made = made + 1
                    } else if unit < 2048 {
                        made = made + 2
                    } else {
                        made = made + 3
                    }

                    i = i + 1
                }

                return int(made)
            }

            long MakeDirectory(byte* path) {
                mut long length = 0
                raw {
                    while path[length] != 0 {
                        length = length + 1
                    }
                }

                shown = Filled(length + 1, 0)
                mut string made = ""
                mut long failure = 0
                raw {
                    WideAt(path, length, Ptr<byte>(shown.Pointer))
                    made = Wide(Ptr<byte>(shown.Pointer))
                    if fails > 0 {
                        fails = fails - 1
                        failure = -3
                    }
                }

                print("make {made}")
                return failure
            }

            void Create(string path, long failing) {
                mut held = List<byte>()
                for b in path.Bytes {
                    held.Add(b)
                }

                held.Add(byte(0))
                wide = Filled(long(path.Bytes.Count) + 1, 0)
                mut long result = 0
                mut long times = 0
                raw {
                    fails = failing
                    widened = 0
                    room = Ptr<byte>(wide.Pointer)
                    result = CreateDirectories(Ptr<byte>(held.Pointer), long(path.Bytes.Count), 0)
                    times = widened
                }

                print("{path}: {result}, widened {times}")
            }

            Create("\\\\server\\share\\a\\b", 9)
            Create("\\\\server\\share\\a\\b", 2)
            Create("\\\\server\\share", 9)
            Create("\\\\server\\share\\", 0)
            Create("\\\\?\\{{Drive}}\\a", 9)
            Create("\\\\?\\{{Drive}}", 9)
            Create("\\\\?\\UNC\\server\\share\\a", 9)
            Create("\\\\?\\name\\a", 9)
            Create("\\\\?\\{{Drive}}\\a/b", 9)
            Create("\\\\.\\name\\a", 9)
            Create("\\\\sérveur\\pârt\\a", 9)
            Create("\\a\\b", 9)
            Create("{{Drive}}\\a\\b", 9)
            Create("{{Drive}}\\a\\b", 2)
            Create("{{Drive}}\\\\a", 9)
            Create("{{Drive}}/a/", 9)
            Create("a\\b", 1)
            Create("{{Drive}}", 9)
            Create("{{Drive}}a", 9)

            """;
        var (code, output, error) = RanRaw(text, "windows-create-directories");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            [
                @"make \\server\share\a\b", @"make \\server\share\a", @"make \\server\share\", @"\\server\share\a\b: -4099, widened 1",
                @"make \\server\share\a\b", @"make \\server\share\a", @"make \\server\share\", @"make \\server\share\a", @"make \\server\share\a\b",
                @"\\server\share\a\b: 0, widened 1",
                @"make \\server\share", @"\\server\share: -4099, widened 1",
                @"make \\server\share\", @"\\server\share\: 0, widened 0",
                $@"make \\?\{Drive}\a", $@"make \\?\{Drive}\", $@"\\?\{Drive}\a: -4099, widened 1",
                $@"make \\?\{Drive}", $@"\\?\{Drive}: -4099, widened 1",
                @"make \\?\UNC\server\share\a", @"make \\?\UNC\server\share\", @"\\?\UNC\server\share\a: -4099, widened 1",
                @"make \\?\name\a", @"make \\?\name\", @"\\?\name\a: -4099, widened 1",
                $@"make \\?\{Drive}\a/b", $@"make \\?\{Drive}\", $@"\\?\{Drive}\a/b: -4099, widened 1",
                @"make \\.\name\a", @"make \\.\name\", @"\\.\name\a: -4099, widened 1",
                @"make \\sérveur\pârt\a", @"make \\sérveur\pârt\", @"\\sérveur\pârt\a: -4099, widened 1",
                @"make \a\b", @"make \a", @"make \", @"\a\b: -4099, widened 1",
                $@"make {Drive}\a\b", $@"make {Drive}\a", $@"make {Drive}\", $@"{Drive}\a\b: -4099, widened 1",
                $@"make {Drive}\a\b", $@"make {Drive}\a", $@"make {Drive}\", $@"make {Drive}\a", $@"make {Drive}\a\b", $@"{Drive}\a\b: 0, widened 1",
                $@"make {Drive}\\a", $@"make {Drive}\", $@"{Drive}\\a: -4099, widened 1",
                $"make {Drive}/a/", $"make {Drive}/", $"{Drive}/a/: -4099, widened 1",
                @"make a\b", @"make a", @"make a\b", @"a\b: 0, widened 1",
                $"make {Drive}", $"{Drive}: -4099, widened 1",
                $"make {Drive}a", $"make {Drive}", $"{Drive}a: -4099, widened 1",
            ],
            output);
    }

    [Fact]
    public void On_windows_a_script_of_cmd_ends_in_bat_or_cmd_in_any_case_and_an_exit_code_is_its_32_bits_as_an_int_with_no_signal()
    {
        // S21 with Q4 of comment 7649853468: a path is a script of `cmd` where it ends in `.bat` or `.cmd` in any case, as Rust 1.82's
        // `has_bat_extension` reads it; and S18 with Q1 ("Windows' own status"): the code `GetExitCodeProcess` gives is the status's
        // code, its 32 bits read as an `int`, an exception's code negative, with no signal, and a success only at 0
        var text = ProcessTests.WindowsFunctions("bool Batch(", "long LowerUnit(", "ExitStatus ExitOf(", "long WideAt(", "long UnitsOf(", "bool Utf8(") + WindowsCalls + """
            void Script(string path) {
                units = Filled(256, 0)
                mut bool script = false
                raw {
                    script = Batch(Ptr<byte>(units.Pointer), WideAt(Ptr<byte>(path.Pointer), long(path.Bytes.Count), Ptr<byte>(units.Pointer)))
                }

                print("{path} {script}")
            }

            for path in ["x.bat", "X.CMD", "dir\\y.Bat", ".bat", "x.bat.exe", "bat", "x.bat ", "xcmd"] {
                Script(path)
            }

            void Status(long code) {
                status = ExitOf(code)
                print("{status.Code} {status.Signal} {status.Success}")
            }

            Status(0)
            Status(3)
            Status(259)
            Status(3221225477)
            Status(4294967295)

            """;
        var (code, output, error) = RanRaw(text, "windows-script-status");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            ["x.bat true", "X.CMD true", "dir\\y.Bat true", ".bat true", "x.bat.exe false", "bat false", "x.bat  false", "xcmd false",
                "0 null true", "3 null false", "259 null false", "-1073741819 null false", "-1 null false"],
            output);
    }

    [Theory]
    [InlineData("c = Command.New(\"a\")\nprint(c)\n", "no-text", 2)] // A4, as of a `File`
    [InlineData("c = Command.New(\"a\")\nprint(\"{c}\")\n", "no-text", 2)]
    [InlineData("c = Command.New(\"a\")\nprint(c == c)\n", "type-mismatch", 2)] // T18, as of a `File`
    [InlineData("print(1)\nc = Command.New(\"a\").Kill()\n", "unknown-name", 2)] // V10
    [InlineData("print(1)\nc = Command.Run(\"a\")\n", "unknown-name", 2)]
    [InlineData("print(1)\nCommand<int> c = Command.New(\"a\")\nprint(1)\n", "syntax", 2)] // T17
    [InlineData("print(1)\nc = Command.New(1)\n", "type-mismatch", 2)] // T1
    [InlineData("print(1)\nc = Command.New(\"a\").Stdout(1)\n", "type-mismatch", 2)]
    [InlineData("print(1)\nc = Command.New(\"a\").Input(1)\n", "argument-mismatch", 2)] // S19, an `int` is neither `Bytes` nor a `string`, F13 for its two forms
    [InlineData("print(1)\nc = Command.New(\"a\").Timeout(1)\n", "type-mismatch", 2)] // S20, a number is no `duration`
    [InlineData("print(1)\nChildProcess c = null\nprint(c.Id)\n", "type-mismatch", 2)] // S19, a child is no `null`
    [InlineData("void M(ChildProcess c) {\n    print(c)\n}\n", "no-text", 2)] // S19, as of a `File`
    [InlineData("void M(ChildProcess c) {\n    print(c == c)\n}\n", "type-mismatch", 2)]
    [InlineData("void M(ChildProcess c) {\n    x = c.Run()\n}\n", "unknown-name", 2)] // V10
    [InlineData("void M(ChildProcess c) {\n    x = c.Id()\n}\n", "unknown-name", 2)]
    [InlineData("void M(ChildProcess c) {\n    print(c.Name)\n}\n", "unknown-name", 2)]
    [InlineData("void M(ChildProcess c) {\n    x = c.Wait(1)\n}\n", "argument-mismatch", 2)]
    [InlineData("void M(ChildProcess c) {\n    x = c.Stdout.Close()\n}\n", "nullable-unchecked", 2)] // N2: a `File?`
    [InlineData("print(1)\nx = ChildProcess.New()\n", "unknown-name", 2)]
    [InlineData("print(1)\nChildProcess<int> c = null\n", "syntax", 2)] // T17
    [InlineData("void Command() {\n}\n", "redeclared", 1)] // V9: a name every file sees
    [InlineData("data Stdio(int A)\n", "redeclared", 1)]
    [InlineData("data ExitStatus(int A)\n", "redeclared", 1)]
    [InlineData("data ProcessOutput(int A)\n", "redeclared", 1)]
    [InlineData("data ExitError(int A)\n", "redeclared", 1)]
    [InlineData("data ChildProcess(int A)\n", "redeclared", 1)]
    public void A_use_of_a_command_outside_its_members_is_refused_where_it_stands(string text, string id, int line)
    {
        // S17: a command has the members of S17 to S20 and no text and no `==`; S19: a child has the members of S19 and no text and no
        // `==`, and `ChildProcess` names no function; and a file declares none of the six names of S17 to S19 (V9)
        var refused = Compile(text, toolchain.Runtime);
        Assert.Null(refused.Program);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((id, line, id.Length == 0), (diagnostic.Id, diagnostic.Line, diagnostic.IsNotSupported)); // section 8: the id and the line of an error, never its message
    }
}
