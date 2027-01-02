using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The decisions on the command line, the environment and the clock (S13 to S15; design record, section 12), and on the parts of a path and the current directory (S35, S36), that no
/// corpus case pins, since a case runs with no argument, no variable of its own and no file of a known time: <c>args</c> holds the words the process was given and <c>Environment.Args()</c> the
/// program's name before them (S13); an argument that is not UTF-8 ends the process with <c>invalid-argument</c> where it is read, before the first statement with no place and no trace
/// for <c>args</c> and at the call with both for <c>Environment.Args()</c>, and not at all where nothing reads it (S13); a variable gives its value, and one that is not set,
/// whose value is not UTF-8, or whose name is empty or holds <c>=</c> or a NUL byte the <c>EnvError</c> of its kind (S14); <c>timestamp.Now</c> is the time of the wall
/// clock and <c>File.Modified</c> a file's or a directory's time to the nanosecond, with the edges of the 64 bits of a <c>timestamp</c> (S15); a build for Windows reads the first four through
/// the calls of Windows (design record, section 12) and lays out <c>File.Modified</c>, as every call on a file (S11). Each program runs under the runtime of this machine; a run the shell starts
/// runs on Linux alone, and on Windows those tests hold the build instead.
/// </summary>
public sealed class ProcessTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime) => Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);

    /// <summary>
    /// The program built for this machine and started by <c>/bin/sh</c> as <c>exec "$0" &lt;words&gt;</c> after the shell command
    /// <paramref name="setup"/>, with <c>KURZ_TRACE</c> set to <paramref name="trace"/>, or taken away where it is null; its exit code,
    /// its lines and its error stream, with the executable's path. On Windows the program is held to its build; one with no setup and
    /// no word runs there too, started with no shell, as the shell's <c>exec</c> starts it here; the others are null there.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error, string Executable)? Ran(string text, string name, string words, string setup = "", string? trace = "0")
    {
        if (Builder.HostTarget == Target.Windows)
        {
            var built = Compile(text, toolchain.Runtime);
            Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
            if (setup != "" || words != "")
            {
                return null;
            }

            var program = toolchain.Build(built.Program, name);
            var started = Processes.Capture(program, [], Path.GetDirectoryName(program), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = trace });
            return (started.Code, Toolchain.Lines(started.Output), started.Error, program);
        }

        var compilation = Compile(text, toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        var (code, output, error) = Processes.Capture("/bin/sh", ["-c", $"{setup}exec \"$0\" {words}", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = trace });
        return (code, Toolchain.Lines(output), error, executable);
    }

    [Fact]
    public void The_arguments_are_the_words_the_process_was_given_and_the_whole_list_names_the_program_first()
    {
        const string text = "print(args)\nall = Environment.Args()\nprint(all.Count)\nprint(all[0])\n";
        if (Ran(text, "arguments-words", "a 'b c' ''") is { } given)
        {
            Assert.Equal((0, ""), (given.Code, given.Error));
            Assert.Equal(["[a, b c, ]", "4", given.Executable], given.Output);
        }

        if (Ran(text, "arguments-none", "") is { } none)
        {
            Assert.Equal((0, ""), (none.Code, none.Error));
            Assert.Equal(["[]", "1", none.Executable], none.Output);
        }
    }

    [Fact]
    public void An_argument_that_is_not_utf8_ends_the_process_with_invalid_argument_where_it_is_read()
    {
        const string bad = "ok \"$(printf 'x\\377')\"";

        // `args`, made before the first statement: no line printed, no place and no trace, with the trace switched on
        if (Ran("print(1)\nprint(args)\n", "argument-top", bad, trace: null) is { } top)
        {
            Assert.Equal((1, "error: invalid-argument\n"), (top.Code, top.Error));
            Assert.Empty(top.Output);
        }

        if (Ran("print(1)\nprint(args)\n", "argument-top-control", "ok x", trace: null) is { } control)
        {
            Assert.Equal((0, ""), (control.Code, control.Error)); // the positive control
            Assert.Equal(["1", "[ok, x]"], control.Output);
        }

        // a top-level code names `args` where a lambda's body or a branch that never runs does (S13)
        foreach (var (text, name) in new[] { ("f = () => args.Count\nif false {\n    print(f())\n}\nprint(1)\n", "argument-lambda"), ("if false {\n    print(args)\n}\nprint(1)\n", "argument-branch") })
        {
            if (Ran(text, name, bad, trace: null) is { } refused)
            {
                Assert.Equal((1, "error: invalid-argument\n"), (refused.Code, refused.Error));
                Assert.Empty(refused.Output);
            }

            if (Ran(text, $"{name}-control", "ok x", trace: null) is { } accepted)
            {
                Assert.Equal((0, ""), (accepted.Code, accepted.Error)); // the positive control
                Assert.Equal(["1"], accepted.Output);
            }
        }

        // `Environment.Args()`, at its call with its place and its trace
        if (Ran("print(1)\nall = Environment.Args()\nprint(all.Count)\n", "argument-call", bad, trace: null) is { } call)
        {
            Assert.Equal((1, "error: invalid-argument at program.kz:2\n  at main in program.kz:2\n"), (call.Code, call.Error));
            Assert.Equal(["1"], call.Output);
        }

        // `args` holds the words and not the program's name, which `Environment.Args()` checks too: the name is a link to the executable
        // whose name is not UTF-8, which the setup starts in place of the shell
        static string Named(string link) => $"ln -sf \"$0\" \"./{link}-$(printf 'x\\377')\" && exec \"./{link}-$(printf 'x\\377')\" ok; ";
        if (Ran("print(args)\n", "argument-name-args", "", Named("argument-name-args")) is { } words)
        {
            Assert.Equal((0, ""), (words.Code, words.Error));
            Assert.Equal(["[ok]"], words.Output);
        }

        if (Ran("print(1)\nall = Environment.Args()\nprint(all.Count)\n", "argument-name-all", "", Named("argument-name-all"), trace: null) is { } named)
        {
            Assert.Equal((1, "error: invalid-argument at program.kz:2\n  at main in program.kz:2\n"), (named.Code, named.Error));
            Assert.Equal(["1"], named.Output);
        }

        // a program that reads no argument does not look at them
        if (Ran("print(1)\n", "argument-unread", bad) is { } unread)
        {
            Assert.Equal((0, ""), (unread.Code, unread.Error));
            Assert.Equal(["1"], unread.Output);
        }
    }

    [Fact]
    public void A_variable_gives_its_value_and_one_not_set_not_utf8_or_misnamed_gives_the_env_error_of_its_kind()
    {
        const string text = """
            string Read(string name) => Environment.Variable(name) else {
                EnvError e => "{e} {e.Kind}"
            }

            print(Read("KZ_SET"))
            print(Read("KZ_EMPTY") == "")
            print(Read("KZ_BAD"))
            print(Read("KZ_NOT"))
            print(Read(""))
            print(Read("KZ_EQ=x"))
            print(Read("KZ_SET\0"))

            """;

        // `KZ_EQ=x` would find `KZ_EQ`'s `y` through `getenv`, which reads the name up to its end and the `=` after it in `KZ_EQ=x=y`
        var setup = "export KZ_SET=value KZ_EMPTY= KZ_BAD=\"$(printf 'a\\377')\" KZ_EQ=x=y; unset KZ_NOT; ";
        if (Ran(text, "variables", "", setup) is { } read)
        {
            Assert.Equal((0, ""), (read.Code, read.Error));
            Assert.Equal(
                ["value", "true", "not unicode: KZ_BAD NotUnicode", "not present: KZ_NOT NotPresent", "not present:  NotPresent", "not present: KZ_EQ=x NotPresent", "not present: KZ_SET\0 NotPresent"],
                read.Output);
        }
    }

    /// <summary>
    /// The functions of the runtime of Windows, <c>runtime/windows/windows.kz</c>, whose first lines start with <paramref name="heads"/>, each
    /// to the line that closes it, so that a program of this machine runs their code over the system's data laid out by the program in
    /// place of the calls of Windows, which the program declares as functions of its own.
    /// </summary>
    internal static string WindowsFunctions(params string[] heads) => FunctionsOf(Path.Combine("runtime", "windows", "windows.kz"), heads);

    /// <summary>The functions of the file <paramref name="file"/> of the repository, as <see cref="WindowsFunctions"/> gives those of the runtime of Windows.</summary>
    private static string FunctionsOf(string file, params string[] heads)
    {
        var lines = File.ReadAllText(Path.Combine(CorpusTests.Root, file)).ReplaceLineEndings("\n").Split('\n');
        return string.Concat(heads.Select(head =>
        {
            var first = Array.FindIndex(lines, l => l.StartsWith(head, StringComparison.Ordinal));
            Assert.True(first >= 0, $"no `{head}` in `{file}`");
            var last = lines[first].EndsWith('{') ? Array.IndexOf(lines, "}", first) : first; // a function of one expression is one line
            return string.Join('\n', lines[first..(last + 1)]) + "\n\n";
        }));
    }

    /// <summary>The program <paramref name="text"/>, granted <c>allow raw</c>, built for this machine and run with no argument: its exit code, its lines and its error stream.</summary>
    private (int Code, IReadOnlyList<string> Output, string Error) RanRaw(string text, string name)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw"], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
        return (code, Toolchain.Lines(output), error);
    }

    [Fact]
    public void On_windows_a_variable_is_found_in_the_environment_s_block_with_case_and_a_lone_surrogate_in_its_value_is_not_unicode()
    {
        // S14: the runtime of Windows's own `Variable`, run on this machine over a block laid out here in place of the one
        // `GetEnvironmentStringsW` gives, which it frees once for each read that took it: a name compares with case, as on Linux (section
        // 12), so that neither `PATH` nor `path` finds `Path`, nor `ä` `Ä`; a name is no prefix of another, `KZ` beside `KZA`, the entries
        // of the drives, `=C:=x`, are named by none, and a value runs to its entry's end, `=` among it; a value whose UTF-16 holds a
        // surrogate that is not one of a pair is 2, `NotUnicode`, and a pair is the code point's UTF-8; an empty name and one that holds
        // `=` are 1 before the block is taken, as on Linux
        string[] entries = ["=C:=x", "Path=x;y", "KZA=1", "KZ=v", "E=", "BAD=a\uD800", "LOW=\uDC00x", "END=x\uD800", "PAIR=\uD83D\uDE00", "\u00C4=1", "\uD83D\uDE00=x", "A=B=C"];
        var units = string.Concat(entries.Select(e => e + "\0")) + "\0";
        string[] names = ["Path", "PATH", "path", "KZ", "KZA", "KZAB", "K", "E", "BAD", "LOW", "END", "PAIR", "\u00C4", "\u00E4", "\uD83D\uDE00", "A", "C:", "", "A=B"];
        var text = WindowsFunctions("pub int Variable(", "long Named(", "bool Utf8(") + $$"""
            static mut ushort* given = null
            static mut int freed = 0

            ushort* GetEnvironmentStringsW() {
                raw {
                    return given
                }
            }

            int FreeEnvironmentStringsW(ushort* block) {
                raw {
                    freed = freed + 1
                }

                return 1
            }

            void Read(List<ushort> block, string name) {
                mut string value = ""
                mut int found = 0
                string key = "{name}\0"
                raw {
                    given = block.Pointer
                    found = Variable(key.Pointer, mut value)
                }

                print("{name}: {found} [{value}]")
            }

            List<ushort> laid = [{{string.Join(", ", units.Select(c => ((int)c).ToString(CultureInfo.InvariantCulture)))}}]
            {{string.Concat(names.Select(n => $"Read(laid, \"{n}\")\n"))}}
            raw {
                print(freed)
            }

            """;
        var (code, output, error) = RanRaw(text, "windows-variable");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            ["Path: 0 [x;y]", "PATH: 1 []", "path: 1 []", "KZ: 0 [v]", "KZA: 0 [1]", "KZAB: 1 []", "K: 1 []", "E: 0 []", "BAD: 2 []", "LOW: 2 []", "END: 2 []",
                "PAIR: 0 [\uD83D\uDE00]", "\u00C4: 0 [1]", "\u00E4: 1 []", "\uD83D\uDE00: 0 [x]", "A: 0 [B=C]", "C:: 1 []", ": 1 []", "A=B: 1 []", "17"],
            output);
    }

    [Fact]
    public void On_windows_the_arguments_are_the_command_line_split_by_the_c_runtime_s_rules_and_a_lone_surrogate_is_an_invalid_argument()
    {
        // S13: the runtime of Windows's own `Arguments`, run on this machine over a command line laid out here in place of the one
        // `GetCommandLineW` gives, split by the rules of Microsoft's C runtime (section 12): the first word, the program's name, takes a quote
        // as a switch of the quotes and a backslash as itself, where a word after it takes a run of backslashes before a quote as half of them
        // and, where they are odd, the quote as itself; inside quotes a doubled quote is one quote, a quote at the line's end keeps its word,
        // empty or not, and an unclosed quote runs to the end; spaces and tabs part the words; an empty line, or none, is the program's file,
        // which `GetModuleFileNameW` names, as Rust's split gives it. A word whose UTF-16 holds a surrogate that is not one of a pair gives
        // its number, counted from 1, with the words before it added, and the program's name is read only where the read starts there, as
        // on Linux. Two lines are those .NET writes for the words of
        // `The_arguments_and_a_variable_reach_a_program_started_with_no_shell_as_the_system_gives_them` and of
        // `CommandTests.Run_and_exec_give_the_program_the_words_after_the_first_dashes_as_they_were_given`, quoted by those rules
        (string Line, int Skip, bool Given)[] reads =
        [
            ("prog a \"b c\" \"\" \u00E4\uD83D\uDE00", 1, true), ("prog a \"b c\" \"\" \u00E4\uD83D\uDE00", 0, true),
            (@"""my dir\prog\""x y", 0, true), ("pro\"g a\"b\tc", 0, true),
            (@"p a\\""b c"" d\\\""e f\\g i\\\\""j k"" l\""m h\", 1, true),
            (@"p ""a""""b"" """" """""""" ""x""""", 0, true), ("p \"\"", 0, true), ("p \"a", 0, true), ("p a \"", 0, true),
            ("p\t\t a\t \tb  ", 0, true), (" a b", 0, true),
            ("", 0, true), ("", 1, true), ("", 0, false),
            ("\"dir\\prog.exe\" a \"b c\" \"\" \"d\\\"e\" f\\ \"g\\\\\\\"h\" \u00E4\uD83D\uDE00", 1, true), ("\"dir\\place-0f\\program.exe\" a -- --release \"b c\"", 0, true),
            ("p x y\uD800 z", 1, true), ("p \uDC00", 1, true), ("p \uD83D\uDE00 \uDE00\uD83D", 1, true), ("p\uD800 a", 1, true), ("p\uD800 a", 0, true),
        ];
        var text = WindowsFunctions("pub int Arguments(", "bool Added(", "bool Utf8(") + $$"""
            static mut ushort* commandLine = null
            static mut int fileNames = 0

            ushort* GetCommandLineW() {
                raw {
                    return commandLine
                }
            }

            uint GetModuleFileNameW(void* module, ushort* name, uint size) {
                List<ushort> file = [{{string.Join(", ", @"dir\kz prog.exe".Select(c => ((int)c).ToString(CultureInfo.InvariantCulture)))}}]
                raw {
                    fileNames = fileNames + 1
                    mut int i = 0
                    while i < file.Count {
                        name[long(i)] = file[i]
                        i = i + 1
                    }
                }

                return uint(file.Count)
            }

            void Read(List<ushort> laid, int skip, bool given) {
                mut got = List<string>()
                mut int result = 0
                raw {
                    commandLine = null
                    if given {
                        commandLine = laid.Pointer
                    }

                    result = Arguments(skip, mut got)
                }

                print("{result} {got}")
            }

            {{string.Concat(reads.Select(r => $"Read([{string.Join(", ", (r.Line + "\0").Select(c => ((int)c).ToString(CultureInfo.InvariantCulture)))}], {r.Skip}, {(r.Given ? "true" : "false")})\n"))}}
            raw {
                print(fileNames)
            }

            """;
        var (code, output, error) = RanRaw(text, "windows-arguments");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            [
                "0 [a, b c, , \u00E4\uD83D\uDE00]", "0 [prog, a, b c, , \u00E4\uD83D\uDE00]", @"0 [my dir\prog\x, y]", "0 [prog ab, c]",
                @"0 [a\b c, d\""e, f\\g, i\\j k, l""m, h\]", @"0 [p, a""b, , "", x""]", "0 [p, ]", "0 [p, a]", "0 [p, a, ]", "0 [p, a, b]", "0 [, a, b]",
                @"0 [dir\kz prog.exe]", "0 []", @"0 [dir\kz prog.exe]", "0 [a, b c, , d\"e, f\\, g\\\"h, \u00E4\uD83D\uDE00]",
                @"0 [dir\place-0f\program.exe, a, --, --release, b c]", "3 [x]", "2 []", "3 [\uD83D\uDE00]", "0 [a]", "1 []", "3",
            ],
            output);
    }

    [Fact]
    public void On_windows_a_sleep_is_whole_milliseconds_rounded_up_and_a_wait_past_the_longest_call_is_slept_in_several()
    {
        // S28: the runtime of Windows's own `Sleep`, run on this machine over a `SleepEx` laid out here, which counts the
        // milliseconds it is given and sleeps none: whole milliseconds rounded up, which the system's wait ends at its resolution
        // (section 12), at most 4294967294 at a call, since 4294967295 is `INFINITE`, a wait that never ends, the calls after it
        // sleeping the rest, the longest a `long` of nanoseconds holds among them (assumed: the build's reading); no time, or less,
        // calls nothing
        long[] waits = [0, -5, 1, 1000000, 1000001, 4294967294L * 1000000, 4294967295L * 1000000, 4294967296L * 1000000, 50L * 86400 * 1000000000, long.MaxValue];
        var text = WindowsFunctions("pub void Sleep(") + $$"""
            static mut long calls = 0
            static mut long slept = 0
            static mut long longest = 0

            uint SleepEx(uint milliseconds, int alertable) {
                raw {
                    calls = calls + 1
                    slept = slept + long(milliseconds)
                    if long(milliseconds) > longest {
                        longest = long(milliseconds)
                    }
                }

                return 0
            }

            void Slept(long nanoseconds) {
                raw {
                    calls = 0
                    slept = 0
                    longest = 0
                }

                Sleep(nanoseconds)
                raw {
                    print("{calls} {slept} {longest}")
                }
            }

            {{string.Concat(waits.Select(w => $"Slept({w.ToString(CultureInfo.InvariantCulture)})\n"))}}
            """;
        var (code, output, error) = RanRaw(text, "windows-sleep");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            [
                "0 0 0", "0 0 0", "1 1 1", "1 1 1", "1 2 2", "1 4294967294 4294967294", "2 4294967295 4294967294", "2 4294967296 4294967294",
                "2 4320000000 4294967294", "2148 9223372036855 4294967294",
            ],
            output);
    }

    [Fact]
    public void The_arguments_and_a_variable_reach_a_program_started_with_no_shell_as_the_system_gives_them()
    {
        // S13, S14 on the runtime of this machine, with no shell between: on Windows the runtime's split of the command line by the
        // rules of Microsoft's C runtime gives back the words .NET quoted into it by those rules (section 12), each word's UTF-16
        // put in UTF-8, and a variable's name compares with case there too (issue K775, Q2): `KZ_CASE` is set and `kz_case` is not
        // present
        const string text = "print(args)\nprint(Environment.Variable(\"KZ_CASE\") else {\n    EnvError e => \"{e}\"\n})\nprint(Environment.Variable(\"kz_case\") else {\n    EnvError e => \"{e}\"\n})\n";
        var compilation = Compile(text, toolchain.Runtime);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "arguments-no-shell");
        var (code, output, error) = Processes.Capture(executable, ["a", "b c", "", "d\"e", "f\\", "g\\\"h", "\u00E4\uD83D\uDE00"], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30),
            new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KZ_CASE"] = "v" });
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(["[a, b c, , d\"e, f\\, g\\\"h, \u00E4\uD83D\uDE00]", "v", "not present: kz_case"], Toolchain.Lines(output));
    }

    [Fact]
    public void The_clock_is_the_systems_wall_clock()
    {
        var before = DateTime.UtcNow;
        if (Ran("print(timestamp.Now)\n", "clock", "") is { } read)
        {
            var after = DateTime.UtcNow;
            Assert.Equal((0, ""), (read.Code, read.Error));

            // .NET reads seven digits of a second: the clock's nine are cut to them, and the two ends given a second each
            var text = Regex.Replace(Assert.Single(read.Output), @"(\.\d{7})\d+Z$", "$1Z");
            var now = DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            Assert.InRange(now, before.AddSeconds(-1), after.AddSeconds(1));
        }
    }

    [Fact]
    public void The_monotonic_clock_is_the_systems_CLOCK_MONOTONIC_and_shows_its_time_since_the_zero()
    {
        // S25 (section 12, the monotonic clock, Q4 (a) and Q5 (a)): .NET's `Stopwatch` reads `clock_gettime(CLOCK_MONOTONIC)` on Linux
        // (minipal_hires_ticks) and `QueryPerformanceCounter` on Windows, the clocks the runtime reads there, so a reading taken
        // between two of its reads lies between them, and the reading's text is a duration's (A12), from `days` down with each unit at
        // most once
        var before = Stopwatch.GetTimestamp();
        if (Ran("print(instant.Now)\n", "monotonic", "") is { } read)
        {
            var after = Stopwatch.GetTimestamp();
            Assert.Equal((0, ""), (read.Code, read.Error));
            var text = Assert.Single(read.Output);
            var parts = Regex.Match(text, @"^(?:(\d+)days)? ?(?:(\d+)h)? ?(?:(\d+)min)? ?(?:(\d+)s)? ?(?:(\d+)ms)? ?(?:(\d+)us)? ?(?:(\d+)ns)?$");
            Assert.True(parts.Success && text.Length > 0, text);
            long[] sizes = [86_400_000_000_000, 3_600_000_000_000, 60_000_000_000, 1_000_000_000, 1_000_000, 1_000, 1];
            var nanoseconds = sizes.Select((size, i) => parts.Groups[i + 1].Success ? long.Parse(parts.Groups[i + 1].Value, CultureInfo.InvariantCulture) * size : 0).Sum();
            Assert.InRange(nanoseconds, Nanoseconds(before), Nanoseconds(after));
        }
    }

    /// <summary>A reading of <see cref="Stopwatch"/> in nanoseconds.</summary>
    private static long Nanoseconds(long ticks) => (long)((Int128)ticks * 1_000_000_000 / Stopwatch.Frequency);

    [Fact]
    public void Two_reads_of_the_clock_keep_their_order_and_a_file_just_written_has_a_time_of_this_minute()
    {
        // S15 gives no order where the system's clock is set back, so the corpus cases print none: this test assumes that nothing sets
        // the clock of this machine back while it runs, that the file system's time agrees with the clock, and a run under a minute
        const string text = """
            void | IoError Times() {
                first = timestamp.Now
                second = timestamp.Now
                print(second >= first)
                File.WriteAll("stamped.txt", "x".Bytes)
                written = File.Modified("stamped.txt")
                print(written <= timestamp.Now)
                print(timestamp.Now - written < 1min)
                File.Delete("stamped.txt")
            }

            Times() else {
                IoError e => print(e)
            }

            """;
        if (Ran(text, "clock-order", "") is { } read)
        {
            Assert.Equal((0, ""), (read.Code, read.Error));
            Assert.Equal(["true", "true", "true"], read.Output);
        }
    }

    [Fact]
    public void The_time_of_a_file_or_a_directory_is_its_last_write_to_the_nanosecond_and_one_a_timestamp_does_not_hold_is_invalid_data()
    {
        // the edges of the 64 bits (T24) after 1970 on the build's file system and before it in the memory of /dev/shm, a tmpfs, whose
        // times reach 1677 where ext4's stop at 1901; on Windows, whose `FILETIME` counts 100 nanoseconds (S15), the edges of the multiples
        // of 100 nanoseconds the 64 bits hold, each time set through .NET beside the program, on a file system that keeps it whole
        var low = $"/dev/shm/kurz-{Guid.NewGuid():N}";
        const string text = """
            void Show(string path) {
                match File.Modified(path) {
                    timestamp t => print(t)
                    IoError e => print("{e} {e.Kind}")
                }
            }

            Show("top.txt")
            Show("over.txt")
            Show("before.txt")
            Show("folder")
            Show("{low}-low")
            Show("{low}-lower")

            """;
        if (Builder.HostTarget == Target.Windows)
        {
            var built = Compile(text.Replace("{low}-lower", "lower.txt", StringComparison.Ordinal).Replace("{low}-low", "low.txt", StringComparison.Ordinal), toolchain.Runtime);
            Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
            var executable = toolchain.Build(built.Program, "file-modified");
            var directory = Path.GetDirectoryName(executable)!;
            var epoch = DateTime.UnixEpoch.Ticks;
            foreach (var (path, ticks) in new[] { ("top.txt", epoch + 92233720368547758), ("over.txt", epoch + 92233720368547759), ("before.txt", epoch - 15000000), ("low.txt", epoch - 92233720368547758), ("lower.txt", epoch - 92233720368547759) })
            {
                File.WriteAllBytes(Path.Combine(directory, path), []);
                File.SetLastWriteTimeUtc(Path.Combine(directory, path), new DateTime(ticks, DateTimeKind.Utc));
            }

            Directory.SetLastWriteTimeUtc(Directory.CreateDirectory(Path.Combine(directory, "folder")).FullName, new DateTime(epoch + 17000000002500000, DateTimeKind.Utc));
            var (code, output, error) = Toolchain.Run(executable);
            Assert.Equal((0, ""), (code, error));
            Assert.Equal(
                ["2262-04-11T23:47:16.854775800Z", "invalid data: over.txt InvalidData", "1969-12-31T23:59:58.500Z", "2023-11-14T22:13:20.250Z", "1677-09-21T00:12:43.145224200Z", "invalid data: lower.txt InvalidData"],
                output);
            return;
        }

        var setup = $"touch -d @9223372036.854775807 top.txt && touch -d @9223372036.854775808 over.txt && touch -d @-1.5 before.txt && mkdir -p folder && touch -d @1700000000.25 folder && touch -d @-9223372036.854775808 {low}-low && touch -d @-9223372036.854775809 {low}-lower && ";
        try
        {
            if (Ran(text.Replace("{low}", low, StringComparison.Ordinal), "file-modified", "", setup) is { } read)
            {
                Assert.Equal((0, ""), (read.Code, read.Error));
                Assert.Equal(
                    ["2262-04-11T23:47:16.854775807Z", "invalid data: over.txt InvalidData", "1969-12-31T23:59:58.500Z", "2023-11-14T22:13:20.250Z", "1677-09-21T00:12:43.145224192Z", $"invalid data: {low}-lower InvalidData"],
                    read.Output);
            }
        }
        finally
        {
            if (Builder.HostTarget != Target.Windows) // no /dev/shm, whose absence File.Delete refuses
            {
                File.Delete($"{low}-low");
                File.Delete($"{low}-lower");
            }
        }
    }

    [Theory]
    [InlineData("data EnvError(int Code)\nprint(1)\n", 1)]
    [InlineData("int EnvError = 1\nprint(EnvError)\n", 1)]
    [InlineData("enum EnvKind { Missing }\nprint(1)\n", 1)]
    [InlineData("data Environment(int Code)\nprint(1)\n", 1)]
    [InlineData("int Environment = 1\nprint(Environment)\n", 1)]
    [InlineData("void Environment() {\n}\n\nprint(1)\n", 1)]
    [InlineData("int Twice(int EnvKind) => EnvKind * 2\n\nprint(Twice(1))\n", 1)]
    [InlineData("int Read() {\n    EnvError = 1\n    return EnvError\n}\n\nprint(Read())\n", 2)] // and its read reports nothing more (E1)
    public void A_files_own_declaration_named_like_the_environment_is_redeclared_and_only_there(string text, int line)
    {
        // S14, V9: the names every file sees, as a file's own `InvalidUtf8` (T15), in every form H1 names for the names of hashing
        var refused = Compile(text, Builder.CheckRuntime(Target.Linux));
        Assert.Null(refused.Program);
        Assert.Equal(("redeclared", line), (Assert.Single(refused.Diagnostics.Items).Id, Assert.Single(refused.Diagnostics.Items).Line));
        Assert.NotNull(Compile(text.Replace("Env", "Own", StringComparison.Ordinal), Builder.CheckRuntime(Target.Linux)).Program); // the positive control
    }

    [Theory]
    [InlineData("print(1)\nprint(args)\n", "GetCommandLineW", true)]
    [InlineData("print(Environment.Args())\n", "GetCommandLineW", true)]
    [InlineData("print(Environment.Variable(\"HOME\") else {\n    EnvError e => \"{e}\"\n})\n", "GetEnvironmentStringsW", true)]
    [InlineData("print(1)\nprint(timestamp.Now)\n", "GetSystemTimePreciseAsFileTime", false)]
    [InlineData("print(1)\nprint(instant.Now)\n", "QueryPerformanceCounter", false)]
    [InlineData("instant? t = null\nprint(1)\nif t != null {\n    print(t.Elapsed)\n}\n", "QueryPerformanceCounter", false)]
    [InlineData("print(1)\nEnvironment.Sleep(1ms)\n", "QueryPerformanceCounter", false)] // S28: a wait reads the clock
    public void A_build_for_windows_reads_the_command_line_the_environment_and_the_clock_through_the_calls_of_windows(string text, string call, bool own)
    {
        // S13 to S15, S25, S28 (section 12): the build emits the call of Windows the runtime reads through, and the command line is
        // split by the runtime's own code, so that no build links `shell32`, where the system's split stands; the control is a program
        // that reads none of them: it calls neither the command line nor the environment's block, and its runtime reads both clocks
        // for its own ends (U23, U24)
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        Assert.Contains($"@{call}(", built.Program.Ir, StringComparison.Ordinal);
        Assert.Contains("kernel32", built.Program.Libraries);
        Assert.DoesNotContain("shell32", built.Program.Libraries);
        var none = Compile("print(1)\n", Builder.CheckRuntime(Target.Windows));
        Assert.True(none.Program is not null, string.Join("; ", none.Diagnostics.Sorted));
        Assert.Equal(!own, none.Program.Ir.Contains($"@{call}(", StringComparison.Ordinal));
    }

    [Fact]
    public void A_build_for_windows_of_a_test_builds_advance_as_it_builds_the_clock_it_moves()
    {
        // Y10: `advance` moves the clocks a build of `kurz test` reads, so it builds where their reads are built, Windows among them
        // (section 12); the control: the build for Linux
        const string text = "test \"moves\" {\n    start = instant.Now\n    advance 1s\n    print(start.Elapsed >= 1s)\n}\n";
        foreach (var target in new[] { Target.Windows, Target.Linux })
        {
            var built = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(target), testBuild: true, tests: true);
            Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        }
    }

    [Fact]
    public void A_build_for_windows_takes_the_time_of_a_file_as_every_call_on_a_file()
    {
        // S15, S11: `File.Modified` is a call on a file, which a build for Windows lays out, reading the time of the file's last write
        // through `GetFileInformationByHandle`
        const string text = "print(1)\nmatch File.Modified(\"a.txt\") {\n    timestamp t => print(t)\n    IoError e => print(e)\n}\n";
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        Assert.Contains("@GetFileInformationByHandle(", built.Program.Ir, StringComparison.Ordinal);
        Assert.NotNull(Compile(text, Builder.CheckRuntime(Target.Linux)).Program);
    }

    // S23 and F17: the exit code, which no corpus case pins, since a case that expects output ends with 0 (section 12):
    // `Environment.Exit(code)` ends the process at once, from the top level or from a function, with what was printed
    // before it kept and nothing after it run; a `return` with an `int` among the top-level statements ends it with that
    // code, a narrower integer widened into it; Linux takes the low 8 bits of either, and Windows its 32 bits, -1 as
    // 4294967295, which .NET reads back as -1. On Windows the program runs as the corpus runner starts one, with no
    // argument.
    [Theory]
    [InlineData("print(\"a\")\nEnvironment.Exit(3)\nprint(\"b\")\n", "exit-top", 3, "a", 3)]
    [InlineData("int Stop(int code) {\n    print(\"stop\")\n    Environment.Exit(code)\n}\n\nprint(Stop(4))\n", "exit-function", 4, "stop", 4)]
    [InlineData("Environment.Exit(256)\n", "exit-256", 0, "", 256)]
    [InlineData("Environment.Exit(257)\n", "exit-257", 1, "", 257)]
    [InlineData("Environment.Exit(-1)\n", "exit-minus-one", 255, "", -1)]
    [InlineData("print(\"a\")\nif args.Count == 0 {\n    return 5\n}\nprint(\"b\")\n", "return-five", 5, "a", 5)]
    [InlineData("return 300\n", "return-300", 44, "", 300)]
    [InlineData("byte b = 7\nreturn b\n", "return-byte", 7, "", 7)]
    [InlineData("print(\"a\")\nreturn\n", "return-bare", 0, "a", 0)]
    public void A_program_ends_with_the_code_its_exit_or_its_top_level_return_gives(string text, string name, int code, string output, int? windowsCode)
    {
        string[] lines = output == "" ? [] : [output];
        if (Builder.HostTarget == Target.Windows)
        {
            var compilation = Compile(text, toolchain.Runtime);
            if (windowsCode is not { } expected)
            {
                Assert.Null(compilation.Program);
                return;
            }

            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var executable = toolchain.Build(compilation.Program, name);
            var (exit, printed, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0" });
            Assert.Equal((expected, ""), (exit, error));
            Assert.Equal(lines, Toolchain.Lines(printed));
            return;
        }

        if (Ran(text, name, "") is { } run)
        {
            Assert.Equal((code, ""), (run.Code, run.Error));
            Assert.Equal(lines, run.Output);
        }
    }

    [Theory]
    [InlineData("long code = 3\nreturn code\n", "narrowing-conversion", 2)]
    [InlineData("ulong code = 3\nreturn code\n", "narrowing-conversion", 2)] // T7, whatever the signedness
    [InlineData("uint code = 3\nreturn code\n", "sign-mix", 2)] // T23
    [InlineData("return \"stop\"\n", "type-mismatch", 1)]
    [InlineData("void Stop() {\n}\n\nreturn Stop()\n", "syntax", 4)] // O10
    [InlineData("Environment.Exit(\"stop\")\n", "type-mismatch", 1)]
    [InlineData("long code = 3\nEnvironment.Exit(code)\n", "narrowing-conversion", 2)]
    public void An_exit_code_that_is_no_int_is_refused_where_it_stands(string text, string id, int line)
    {
        // section 8: a test pins the id and the line of an error, never its message
        var refused = Compile(text, Builder.CheckRuntime(Target.Linux));
        Assert.Null(refused.Program);
        var error = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((id, line), (error.Id, error.Line));
        Assert.NotNull(Compile(text.Replace("long code", "int code", StringComparison.Ordinal).Replace("uint code", "int code", StringComparison.Ordinal).Replace("\"stop\"", "3", StringComparison.Ordinal).Replace("return Stop()", "return 3", StringComparison.Ordinal),
            Builder.CheckRuntime(Target.Linux)).Program); // the positive control
    }

    [Theory]
    [InlineData("mut xs = List<int>()\nreturn xs\n    .Add(2)\n", "syntax")] // O10
    [InlineData("s = \"ab\"\nreturn s\n    .Trim()\n", "type-mismatch")]
    public void Both_refusals_of_a_top_level_return_stand_at_the_line_of_its_value(string text, string id)
    {
        // E1: the line of the smallest part that is wrong, the value, which starts on the line after the `return`
        var refused = Compile(text, Builder.CheckRuntime(Target.Linux));
        Assert.Null(refused.Program);
        var error = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((id, 3), (error.Id, error.Line));
        Assert.NotNull(Compile("xs = [1]\nreturn xs\n    .Count\n", Builder.CheckRuntime(Target.Linux)).Program); // the positive control
    }

    [Theory]
    [InlineData("print(1)\nEnvironment.Exit(3)\n")]
    [InlineData("x = 2\nif x > 1 {\n    return 3\n}\n")]
    public void A_build_for_windows_takes_the_exit_code(string text)
    {
        // S23, F17: a build for Windows, made on any machine, emits both forms; the control is what the emitter lays out on no target, a `mut`
        // parameter of a lambda, which it says `not supported` to, at its line (M7)
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var refused = Compile("mut xs = [1]\nxs.SortBy((mut int x) => x)\n" + text, Builder.CheckRuntime(Target.Windows));
        Assert.Null(refused.Program);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 2), (diagnostic.Kind, diagnostic.Line));
    }

    // ---- the parts of a path and the current directory (S35, S36) ----------------------------------------------------

    /// <summary>The letter and the colon of a drive.</summary>
    private const string Drive = "C" + ":";

    /// <summary>
    /// The library's calls on a path and the reading of a path by the runtime of Windows, run on this machine, the calls as functions of the
    /// program's own: <c>Show(path)</c> prints the folder, the name and the extension of a path and <c>Join(path, added)</c> the two joined.
    /// </summary>
    private static string WindowsPaths =>
        WindowsFunctions("pub long RootBytes(", "pub long PrefixBytes(", "pub bool SlashIsName(", "pub byte Separator(", "long PathUnit(", "bool IsDrive(", "long Prefix(", "bool Verbatim(",
            "long VerbatimPrefix(", "long BackslashFrom(", "long SeparatorFrom(")
        + FunctionsOf(Path.Combine("std", "std.kz"), "bool SeparatesPath(", "long LastName(", "byte* PathCut(", "pub byte* PathFolder(", "long FileNameEnd(", "pub byte* PathName(",
            "pub byte* PathExtension(", "pub byte* PathCombined(", "byte* PathPushed(").Replace("sys.", "", StringComparison.Ordinal)
        + """
            byte* Allocate(long size) {
                raw {
                    return Bytes.Allocate(size)
                }
            }

            byte* StringBlock(long size) => Allocate(size)

            void Free(byte* p, long size) {
                raw {
                    Bytes.FromRaw(p, size)
                }
            }

            void Copy(byte* to, byte* from, long count) {
                raw {
                    for i in 0..<int(count) {
                        to[i] = from[i]
                    }
                }
            }

            // what a call gave: the path itself, the empty string or the block it made
            string Of(string path, byte* bytes, long made) {
                if made <= 0 {
                    return made == -1 ? path : ""
                }

                raw {
                    return string.FromUtf8(Bytes.FromRaw(bytes, made)) else { InvalidUtf8 => "no UTF-8" }
                }
            }

            void Show(string path) {
                mut long made = 0
                mut long asked = 0
                raw {
                    byte* bytes = path.Pointer
                    long n = path.Bytes.Count
                    byte* first = PathFolder(bytes, n, mut made, mut asked)
                    folder = Of(path, first, made)
                    byte* second = PathName(bytes, n, mut made, mut asked)
                    name = Of(path, second, made)
                    byte* third = PathExtension(bytes, n, mut made, mut asked)
                    print("{folder} | {name} | {Of(path, third, made)}")
                }
            }

            void Join(string path, string added) {
                mut long made = 0
                mut long asked = 0
                raw {
                    byte* bytes = PathCombined(path.Pointer, path.Bytes.Count, added.Pointer, added.Bytes.Count, mut made, mut asked)
                    print(Of(path, bytes, made))
                }
            }

            """;

    [Fact]
    public void On_windows_a_path_is_cut_where_rust_s_path_cuts_it_there()
    {
        // S35 with section 12: the library's cuts of a path over the root and the prefix that the runtime of Windows reads. Both separators part two
        // names, and behind `\\?\` the `\` alone does; the root of a drive, of a share and of a device, with the separator after it or without one, is
        // its own folder and has no name; the folder of a name behind a drive's letter is the drive; a letter alone names a drive, a digit none. Every
        // result is the one Rust 1.82's `parent`, `file_name` and `extension` give, but for two rows: a root gives itself for its folder,
        // and a name alone gives `.`
        (string Path, string Parts)[] rows =
        [
            ($@"{Drive}\a\b.txt", $@"{Drive}\a | b.txt | .txt"), ($@"{Drive}\a", $@"{Drive}\ | a | "), ($@"{Drive}\", $@"{Drive}\ |  | "), (Drive, $"{Drive} |  | "),
            ($"{Drive}shop.db", $"{Drive} | shop.db | .db"), ($@"{Drive}a\b", $"{Drive}a | b | "), ($"{Drive}.", $"{Drive} |  | "), ($"{Drive}/a/", $"{Drive}/ | a | "),
            (@"a/b\c", "a/b | c | "), ("shop.db", ". | shop.db | .db"), ("", ". |  | "), (@"\x", @"\ | x | "), ("/x", "/ | x | "), (@"a\.\", ". | a | "), (@"a\..", "a |  | "),
            (@"1:\a", "1: | a | "),
            (@"\\server\share\a\b.c", @"\\server\share\a | b.c | .c"), (@"\\server\share\a", @"\\server\share\ | a | "), (@"\\server\share\", @"\\server\share\ |  | "),
            (@"\\server\share", @"\\server\share |  | "), (@"\\sérveur\pârt\ä", @"\\sérveur\pârt\ | ä | "),
            ($@"\\?\{Drive}\a/b", $@"\\?\{Drive}\ | a/b | "), ($@"\\?\{Drive}\a\.", $@"\\?\{Drive}\a |  | "), ($@"\\?\{Drive}\a\..", $@"\\?\{Drive}\a |  | "),
            ($@"\\?\{Drive}\", $@"\\?\{Drive}\ |  | "), (@"\\?\UNC\server\share\x", @"\\?\UNC\server\share\ | x | "), (@"\\?\name\x", @"\\?\name\ | x | "),
            (@"\\.\name\x", @"\\.\name\ | x | "), (@"\\.\name", @"\\.\name |  | "),
        ];
        var text = WindowsPaths + string.Concat(rows.Select(r => $"Show(\"{r.Path.Replace(@"\", @"\\", StringComparison.Ordinal)}\")\n"));
        var (code, output, error) = RanRaw(text, "windows-path-parts");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(rows.Select(r => r.Parts), output);
    }

    [Fact]
    public void On_windows_two_paths_are_joined_as_rust_s_path_join_joins_them_there()
    {
        // S35 with section 12, as Rust 1.82's `PathBuf::push`: a second path with a drive or a share stands alone, one that starts with a separator goes
        // behind the drive or the share of the first, and every other one behind the first path and a `\`, where that ends in no separator and is no
        // drive's letter alone. Behind `\\?\`, where Windows reads a path as it stands, the names go in one by one: a `/` between two of them becomes a
        // `\`, a `.` goes, and a `..` takes the last name off, but never another `..` or the root
        (string First, string Second, string Joined)[] rows =
        [
            ("data", "shop.db", @"data\shop.db"), ("data/", "shop.db", "data/shop.db"), (@"data\", "shop.db", @"data\shop.db"), ("", "x", "x"), ("a", @"\b", @"\b"),
            ($@"{Drive}\a", @"\b", $@"{Drive}\b"), ($@"{Drive}\a", "/b", $"{Drive}/b"), ($@"{Drive}\a", @"D" + @":\x", @"D" + @":\x"), ($@"{Drive}\a", $"{Drive}b", $"{Drive}b"),
            ($@"{Drive}\a", @"\\server\share\x", @"\\server\share\x"), (Drive, "x", $"{Drive}x"), (Drive, "", Drive), ($@"{Drive}\", "a", $@"{Drive}\a"),
            ($@"{Drive}\a", "", $@"{Drive}\a\"), ($@"{Drive}\a", "b/../c", $@"{Drive}\a\b/../c"),
            (@"\\server\share\a", @"\b", @"\\server\share\b"), (@"\\server\share", "x", @"\\server\share\x"),
            ($@"\\?\{Drive}\a", "b/../c", $@"\\?\{Drive}\a\c"), ($@"\\?\{Drive}\a", @".\x", $@"\\?\{Drive}\a\x"), ($@"\\?\{Drive}\a", @"..\..\..\x", $@"\\?\{Drive}\x"),
            ($@"\\?\{Drive}\a", @"\b", $@"\\?\{Drive}\b"), ($@"\\?\{Drive}\a", "/b//c/", $@"\\?\{Drive}\b\c"), ($@"\\?\{Drive}\a", "", $@"\\?\{Drive}\a\"),
            ($@"\\?\{Drive}\a\", "x", $@"\\?\{Drive}\a\x"), (@"\\?\UNC\server\share", "x", @"\\?\UNC\server\share\x"), ($@"\\?\{Drive}\a\..", "../x", $@"\\?\{Drive}\a\..\x"),
            ($@"\\?\{Drive}\", "ä/ö", $@"\\?\{Drive}\ä\ö"),
        ];
        static string Text(string path) => path.Replace(@"\", @"\\", StringComparison.Ordinal);
        var text = WindowsPaths + string.Concat(rows.Select(r => $"Join(\"{Text(r.First)}\", \"{Text(r.Second)}\")\n"));
        var (code, output, error) = RanRaw(text, "windows-path-combine");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(rows.Select(r => r.Joined), output);
    }

    [Fact]
    public void On_windows_the_current_directory_is_read_whole_however_long_it_is()
    {
        // S36 with section 12 (issue K1027): the runtime of Windows's own `CurrentDirectory`, run on this machine over a `GetCurrentDirectoryW` laid out
        // here, which gives the count of the units it wrote, or, where the room is too small, the count it needs with the NUL: a name of 511 units fits
        // the first room of 512 and one of 512 does not, one that grew between two calls is asked for again, a lone surrogate is -4096, `InvalidData`,
        // and a call that fails gives the failure; each room is given back
        var text = WindowsFunctions("pub long CurrentDirectory(", "bool Utf8(") + """
            static mut long length = 0
            static mut long grows = 0
            static mut ushort letter = 97
            static mut long calls = 0
            static mut long held = 0

            byte* Memory(long bytes) {
                raw {
                    held = held + bytes
                    return Bytes.Allocate(bytes)
                }
            }

            void Release(byte* p, long bytes) {
                raw {
                    held = held - bytes
                    Bytes.FromRaw(p, bytes)
                }
            }

            long Failed() => -5

            uint GetCurrentDirectoryW(uint units, byte* buffer) {
                raw {
                    calls = calls + 1
                    long now = length
                    length = length + grows
                    grows = 0
                    if now < 0 {
                        return 0
                    }

                    if now >= long(units) {
                        return uint(now + 1)
                    }

                    for i in 0..<int(now) {
                        Ptr<ushort>(buffer)[i] = letter
                    }

                    return uint(now)
                }
            }

            void Read(long count, long more, ushort unit) {
                mut directory = ""
                mut long result = 0
                raw {
                    length = count
                    grows = more
                    letter = unit
                    calls = 0
                    result = CurrentDirectory(mut directory)
                    print("{result}, {directory.Bytes.Count} bytes, {calls} calls, {held} held")
                }
            }

            Read(3, 0, 97)
            Read(511, 0, 97)
            Read(512, 0, 97)
            Read(40000, 0, 228)
            Read(600, 1, 97)
            Read(3, 0, 55296)
            Read(-1, 0, 97)

            """;
        var (code, output, error) = RanRaw(text, "windows-current-directory");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(
            [
                "0, 3 bytes, 1 calls, 0 held", "0, 511 bytes, 1 calls, 0 held", "0, 512 bytes, 2 calls, 0 held", "0, 80000 bytes, 2 calls, 0 held", "0, 601 bytes, 3 calls, 0 held",
                "-4096, 0 bytes, 1 calls, 0 held", "-5, 0 bytes, 1 calls, 0 held",
            ],
            output);
    }

    [Fact]
    public void The_current_directory_is_the_system_s_answer_and_one_that_was_removed_or_is_no_utf8_is_an_IoError_without_a_path()
    {
        // S36 with section 12 (issue K1027): a folder behind a link is read with the link resolved, whatever `PWD` says; one deeper than the system's
        // longest path, 4096 bytes on Linux, is read whole; one that was removed is `NotFound` with the number 2, and one whose name is no UTF-8
        // `InvalidData` with the number 0; the error's path is empty. Each folder is made and removed by the shell, since .NET names none of them, and the
        // shell of the deep one is started anew in each folder, which `cd` could not enter by its whole path
        const string text = "match Environment.CurrentDirectory {\n    string d => print(d)\n    IoError e => print(\"{e}, {e.Kind}, {e.Code}, [{e.Path}]\")\n}\n";
        if (Ran(text, "current-directory", "") is not { } plain)
        {
            return;
        }

        Assert.Equal((0, ""), (plain.Code, plain.Error));
        var folder = Path.GetDirectoryName(plain.Executable)!;
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.Equal([folder], plain.Output, StringComparer.OrdinalIgnoreCase);
            return;
        }

        var real = Processes.Capture("/bin/sh", ["-c", "pwd -P"], folder, TimeSpan.FromSeconds(30)).Output.TrimEnd('\n');
        Assert.Equal([real], plain.Output);
        IReadOnlyList<string> In(string script)
        {
            var (code, output, error) = Processes.Capture("/bin/sh", ["-c", script, plain.Executable], folder, TimeSpan.FromSeconds(30));
            Assert.Equal((0, ""), (code, error));
            return Toolchain.Lines(output);
        }

        Assert.Equal([$"{real}/held"], In("mkdir held && ln -s held link && cd link && PWD=/ \"$0\"; cd ..; rm link; rmdir held"));
        Assert.Equal(["not found, NotFound, 2, []"], In("mkdir gone && cd gone && rmdir ../gone && \"$0\""));
        Assert.Equal(["invalid data, InvalidData, 0, []"], In("n=$(printf 'b\\377d') && mkdir \"$n\" && cd \"$n\" && \"$0\"; cd ..; rmdir \"$n\""));
        var name = new string('d', 250);
        var deep = Assert.Single(In($$"""
            printf '%s\n' 'if [ "$1" = 0 ]; then exec "$2"; fi' 'mkdir {{name}} && env -C {{name}} sh "$3" $(($1 - 1)) "$2" "$3"' > deep.sh
            sh deep.sh 20 "$0" "$PWD/deep.sh"
            rm -r deep.sh {{name}}
            """));
        Assert.Equal(real + string.Concat(Enumerable.Repeat("/" + name, 20)), deep);
    }

    [Fact]
    public void On_windows_the_path_of_the_program_is_read_whole_and_a_call_that_fails_or_cuts_it_gives_the_failure()
    {
        // S44 with section 12: the runtime of Windows's own `ProcessPath`, run on this machine over a `GetModuleFileNameW` laid out here, which gives
        // the count of the units it wrote, and the whole room where the path was cut: the longest path of Windows, 32767 units, fits, a lone surrogate
        // is -4096, `InvalidData`, and a call that fails gives the failure; the room is given back
        var text = WindowsFunctions("pub long ProcessPath(", "bool Utf8(") + """
            static mut long length = 0
            static mut ushort letter = 97
            static mut long held = 0

            byte* Memory(long bytes) {
                raw {
                    held = held + bytes
                    return Bytes.Allocate(bytes)
                }
            }

            void Release(byte* p, long bytes) {
                raw {
                    held = held - bytes
                    Bytes.FromRaw(p, bytes)
                }
            }

            long Failed() => -5

            uint GetModuleFileNameW(void* module, ushort* name, uint size) {
                raw {
                    long fits = length < long(size) ? length : long(size) - 1
                    for i in 0..<int(fits) {
                        name[long(i)] = letter
                    }

                    name[fits] = 0
                    return length < long(size) ? uint(length) : size
                }
            }

            void Read(long count, ushort unit) {
                mut path = ""
                mut long result = 0
                raw {
                    length = count
                    letter = unit
                    result = ProcessPath(mut path)
                    print("{result}, {path.Bytes.Count} bytes, {held} held")
                }
            }

            Read(3, 97)
            Read(32767, 228)
            Read(40000, 97)
            Read(3, 55296)
            Read(0, 97)

            """;
        var (code, output, error) = RanRaw(text, "windows-process-path");
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(["0, 3 bytes, 0 held", "0, 65534 bytes, 0 held", "-5, 0 bytes, 0 held", "-4096, 0 bytes, 0 held", "-5, 0 bytes, 0 held"], output);
    }

    [Fact]
    public void The_path_of_the_program_is_its_file_s_and_one_that_was_removed_or_is_no_utf8_is_an_IoError_without_a_path()
    {
        // S44 with section 12: a program started by a link gives the file's own path, one whose file is renamed while it runs the new one, and one whose
        // file is removed `NotFound` with the number 2, where Linux writes ` (deleted)` behind the path; a file whose name ends so and stands there has
        // its path, and one whose name is no UTF-8 is `InvalidData` with the number 0; the error's path is empty
        const string text = """
            void Tell() {
                match Environment.ProcessPath() {
                    string p => print(p)
                    IoError e => print("{e}, {e.Kind}, {e.Code}, [{e.Path}]")
                }
            }

            Tell()
            if args.Count == 2 {
                File.Rename(args[0], args[1]) else { IoError e => print(e) }
                Tell()
                File.Delete(args[1]) else { IoError e => print(e) }
                Tell()
            }

            """;
        if (Ran(text, "process-path", "") is not { } plain)
        {
            return;
        }

        Assert.Equal((0, ""), (plain.Code, plain.Error));
        var folder = Path.GetDirectoryName(plain.Executable)!;
        if (Builder.HostTarget == Target.Windows)
        {
            Assert.Equal([plain.Executable], plain.Output, StringComparer.OrdinalIgnoreCase);
            return;
        }

        var real = Processes.Capture("/bin/sh", ["-c", "pwd -P"], folder, TimeSpan.FromSeconds(30)).Output.TrimEnd('\n');
        var own = $"{real}/{Path.GetFileName(plain.Executable)}";
        Assert.Equal([own], plain.Output);
        IReadOnlyList<string> In(string script)
        {
            var (code, output, error) = Processes.Capture("/bin/sh", ["-c", script, plain.Executable], folder, TimeSpan.FromSeconds(30));
            Assert.Equal((0, ""), (code, error));
            return Toolchain.Lines(output);
        }

        Assert.Equal([own], In("ln -s \"$0\" link && ./link; rm link"));
        Assert.Equal([$"{real}/one", $"{real}/two", "not found, NotFound, 2, []"], In("cp \"$0\" one && ./one one two"));
        Assert.Equal([$"{real}/one", $"{real}/two", "not found, NotFound, 2, []"], In("cp \"$0\" one && : > 'two (deleted)' && ./one one two; rm 'two (deleted)'")); // another file stands at the marked path
        Assert.Equal([$"{real}/one (deleted)"], In("cp \"$0\" 'one (deleted)' && './one (deleted)'; rm 'one (deleted)'"));
        Assert.Equal(["invalid data, InvalidData, 0, []"], In("n=$(printf 'b\\377d') && cp \"$0\" \"$n\" && \"./$n\"; rm \"$n\""));
    }
}
