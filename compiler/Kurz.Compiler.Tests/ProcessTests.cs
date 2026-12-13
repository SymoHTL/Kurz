using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on the command line, the environment and the clock (S13 to S15; design record, section 12) that no corpus case
/// pins, since a case runs with no argument, no variable of its own and no file of a known time: <c>args</c> holds the words the
/// process was given and <c>Environment.Args()</c> the program's name before them (S13, "Both"); an argument that is not UTF-8
/// ends the process with <c>invalid-argument</c> where it is read, before the first statement with no place and no trace for
/// <c>args</c> and at the call with both for <c>Environment.Args()</c>, and not at all where nothing reads it (S13, "Refused, as
/// Rust"); a variable gives its value, and one that is not set, whose value is not UTF-8, or whose name is empty or holds <c>=</c>
/// or a NUL byte the <c>EnvError</c> of its kind (S14, "An outcome, as Rust"); <c>timestamp.Now</c> is the time of the wall clock
/// and <c>File.Modified</c> a file's or a directory's time to the nanosecond, with the edges of the 64 bits of a <c>timestamp</c>
/// (S15); a build for Windows reads the first four through the calls of Windows (design record, section 12, the owner, 2026-12-12, issue
/// 775) and lays out <c>File.Modified</c>, as every call on a file (S11). Each program runs under the runtime of
/// this machine; a run the shell starts runs on Linux alone, and on Windows those tests hold the build instead.
/// </summary>
public sealed class ProcessTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static Compilation Compile(string text, CheckedRuntime runtime) => Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);

    /// <summary>
    /// The program built for this machine and started by <c>/bin/sh</c> as <c>exec "$0" &lt;words&gt;</c> after the shell command
    /// <paramref name="setup"/>, with <c>KURZ_TRACE</c> set to <paramref name="trace"/>, or taken away where it is null; its exit code,
    /// its lines and its error stream, with the executable's path. On Windows a <paramref name="refused"/> program, one the build says
    /// <c>not supported</c> to (a read of standard input, S11, S22), is held to no program built, and any other to its build; one with no setup and
    /// no word runs there too, started with no shell, as the shell's <c>exec</c> starts it here; the others are null there.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error, string Executable)? Ran(string text, string name, string words, string setup = "", string? trace = "0", bool refused = false)
    {
        if (Builder.HostTarget == Target.Windows)
        {
            var built = Compile(text, toolchain.Runtime);
            Assert.Equal(refused, built.Program is null);
            if (built.Program is null || setup != "" || words != "")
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
        if (Ran("print(1)\n", "argument-unread", bad, refused: false) is { } unread)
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
    internal static string WindowsFunctions(params string[] heads)
    {
        var lines = File.ReadAllText(Path.Combine(CorpusTests.Root, "runtime", "windows", "windows.kz")).ReplaceLineEndings("\n").Split('\n');
        return string.Concat(heads.Select(head =>
        {
            var first = Array.FindIndex(lines, l => l.StartsWith(head, StringComparison.Ordinal));
            Assert.True(first >= 0, $"no `{head}` in the runtime of Windows");
            var last = Array.IndexOf(lines, "}", first);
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
        // 12, the owner, 2026-12-12, issue 775, Q2, "With case, as Linux"), so that neither `PATH` nor `path` finds `Path`, nor `ä` `Ä`;
        // a name is no prefix of another, `KZ` beside `KZA`, the entries of the drives, `=C:=x`, are named by none, and a value runs to
        // its entry's end, `=` among it; a value whose UTF-16 holds a surrogate that is not one of a pair is 2, `NotUnicode`, and a pair is
        // the code point's UTF-8; an empty name and one that holds `=` are 1 before the block is taken, as on Linux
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
        // `GetCommandLineW` gives, split by the rules of Microsoft's C runtime (section 12, the owner, 2026-12-12, pull request 776,
        // comment 7651550433, Q1): the first word, the program's name, takes a quote as a switch of the quotes and a backslash as itself,
        // where a word after it takes a run of backslashes before a quote as half of them and, where they are odd, the quote as itself;
        // inside quotes a doubled quote is one quote, a quote at the line's end keeps its word, empty or not, and an unclosed quote runs
        // to the end; spaces and tabs part the words; an empty line, or none, is the program's file, which `GetModuleFileNameW` names,
        // as Rust's split gives it. A word whose UTF-16 holds a surrogate that is not one of a pair gives its number, counted from 1,
        // with the words before it added (Q2), and the program's name is read only where the read starts there, as on Linux. Two lines
        // are those .NET writes for the words of `The_arguments_and_a_variable_reach_a_program_started_with_no_shell_as_the_system_gives_them`
        // and of `CommandTests.Run_and_exec_give_the_program_the_words_after_the_first_dashes_as_they_were_given`, quoted by those rules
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
        // S28: the runtime of Windows's own `Sleep`, run on this machine over a `SleepEx` laid out here, which counts the milliseconds it
        // is given and sleeps none: whole milliseconds rounded up, which the system's wait ends at its resolution (section 12, the owner,
        // 2026-12-12, issue 775, comment 7649853468, Q6a), at most 4294967294 at a call, since 4294967295 is `INFINITE`, a wait that
        // never ends, the calls after it sleeping the rest, the longest a `long` of nanoseconds holds among them (assumed: the build's
        // reading); no time, or less, calls nothing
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
        // rules of Microsoft's C runtime gives back the words .NET quoted into it by those rules (section 12, the owner, 2026-12-12, pull
        // request 776, comment 7651550433, Q1), each word's UTF-16 put in UTF-8, and a variable's name compares with case there too
        // (issue 775, Q2): `KZ_CASE` is set and `kz_case` is not present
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
        // S25 (section 12, the owner, 2026-11-04, the monotonic clock, Q4 (a) and Q5 (a)): .NET's `Stopwatch` reads
        // `clock_gettime(CLOCK_MONOTONIC)` on Linux (minipal_hires_ticks) and `QueryPerformanceCounter` on Windows, the clocks the
        // runtime reads there (the owner, 2026-12-12, issue 775, Q3, "QPC, as Rust"), so a reading taken between two of its reads lies
        // between them, and the reading's text is a duration's (A12), from `days` down with each unit at most once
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
        // S13 to S15, S25, S28 (section 12, the owner, 2026-12-12, issue 775): the build emits the call of Windows the runtime reads
        // through, and the command line is split by the runtime's own code, so that no build links `shell32`, where the system's split
        // stands (pull request 776, comment 7651550433, Q1); the control is a program that reads none of them: it calls neither the
        // command line nor the environment's block, and its runtime reads both clocks for its own ends (U23, U24)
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
        // (section 12, the owner, 2026-12-12, issue 775); the control: the build for Linux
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
        // S15, S11: `File.Modified` is a call on a file, which a build for Windows lays out (the owner, 2026-12-12, issue 775, comment
        // 7649781445), reading the time of the file's last write through `GetFileInformationByHandle`
        const string text = "print(1)\nmatch File.Modified(\"a.txt\") {\n    timestamp t => print(t)\n    IoError e => print(e)\n}\n";
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        Assert.Contains("@GetFileInformationByHandle(", built.Program.Ir, StringComparison.Ordinal);
        Assert.NotNull(Compile(text, Builder.CheckRuntime(Target.Linux)).Program);
    }

    // S23 and F17: the exit code, which no corpus case pins, since a case that expects output ends with 0 (section 12, the owner,
    // 2026-11-01, "Top-level return n + Exit" and "0, silently"): `Environment.Exit(code)` ends the process at once, from the top level
    // or from a function, with what was printed before it kept and nothing after it run; a `return` with an `int` among the top-level
    // statements ends it with that code, a narrower integer widened into it; Linux takes the low 8 bits of either, and Windows its 32 bits,
    // -1 as 4294967295, which .NET reads back as -1 (the owner, 2026-11-11, "Build it for Windows"). On Windows the program runs as the
    // corpus runner starts one, with no argument.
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
        // section 8: a test pins the id and the line of an error, never its message (the owner, 2026-10-02)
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
        // S23, F17: a build for Windows, made on any machine, emits both forms (the owner, 2026-11-11, "Build it for Windows"); the
        // control is a run of a program, `Command`, which it still says `not supported` to, at its line (S11, S17)
        var built = Compile(text, Builder.CheckRuntime(Target.Windows));
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var refused = Compile("Command.New(\"true\").Status() else {\n    IoError e => print(e)\n    ExitError e => print(e)\n}\n" + text, Builder.CheckRuntime(Target.Windows));
        Assert.Null(refused.Program);
        var diagnostic = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal((DiagnosticKind.NotSupported, 1), (diagnostic.Kind, diagnostic.Line));
    }
}
