using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The trace of the calls below the error line of an exception that ends the process (design record, section 6), which the
/// runtime writes on Linux by the platform's unwinder and its own reader of the executable's file: the frames from the one that raised to
/// <c>main</c>, innermost first, under the names a trace shows and with the lines of the line tables, the frames of the runtime and of
/// the emitted code's helpers left out, a call inlined in a release build with the tables as a frame of its own, the cut after a hundred
/// frames, <c>KURZ_TRACE</c>, and the forms of a frame without a line and without a name; and the handler of a stack overflow, which
/// writes the error line and the trace from the fault on Linux. Windows writes no trace and has no such handler: there each test holds
/// the error line alone, or the system's end.
/// </summary>
public sealed partial class TraceTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    [GeneratedRegex(@"^  at (?<name>.+?)(?: in (?<place>[^ ]+:[0-9]+))?$")]
    private static partial Regex Frame();

    [GeneratedRegex(@"^  \.\.\. [0-9]+ more frames?$")]
    private static partial Regex Cut();

    [GeneratedRegex(@"^  at <unknown> \(0x[0-9a-f]+\)$")]
    private static partial Regex Unknown();

    /// <summary>
    /// An error stream cut where its trace starts: after <paramref name="error"/>, the text the caller expects, where the stream starts
    /// with it; else its lines up to the last that is no frame and no cut, which takes a line of a frame's form at the end of a thrown
    /// text into the trace, and the lines after it.
    /// </summary>
    internal static (string Error, IReadOnlyList<string> Trace) Split(string all, string? error = null)
    {
        if (error is not null && all.StartsWith(error, StringComparison.Ordinal))
        {
            return (error, Toolchain.Lines(all[error.Length..]));
        }

        var lines = Toolchain.Lines(all);
        var first = lines.Count;
        while (first > 0 && (Frame().IsMatch(lines[first - 1]) || Cut().IsMatch(lines[first - 1])))
        {
            first--;
        }

        return (string.Concat(lines.Take(first).Select(l => l + "\n")), lines.Skip(first).ToList());
    }

    /// <summary>
    /// The trace of a raise of the program's code: none on Windows; on Linux at least one frame, every frame with a line where the
    /// build has the line tables and none without, the first at <paramref name="place"/>, the error line's, where it has them, and the
    /// last <paramref name="last"/>, <c>main</c>, the actor's entry, where the caller names no other, or, where the trace is cut, a hundred
    /// frames and the cut line below them.
    /// </summary>
    internal static void AssertTrace(IReadOnlyList<string> trace, string place, bool lines, string last = "main")
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Empty(trace);
            return;
        }

        Assert.NotEmpty(trace);
        var cut = Cut().IsMatch(trace[^1]);
        var frames = trace.Take(cut ? trace.Count - 1 : trace.Count).Select(l => (Line: l, Match: Frame().Match(l))).ToList();
        Assert.All(frames, f => Assert.True(f.Match.Success && f.Match.Groups["place"].Success == lines, $"not a frame {(lines ? "with" : "without")} a line: {f.Line}"));
        if (cut)
        {
            Assert.Equal(100, frames.Count);
        }
        else
        {
            Assert.Equal(last, frames[^1].Match.Groups["name"].Value);
        }

        if (lines)
        {
            Assert.Equal(place, frames[0].Match.Groups["place"].Value);
        }
    }

    /// <summary>The error stream of a crash: its error lines and, on Linux, the trace below them; Windows writes no trace.</summary>
    private static string Expected(string error, params string[] trace) =>
        error + (OperatingSystem.IsLinux() ? string.Concat(trace.Select(l => l + "\n")) : string.Empty);

    private string Build(string text, string name, bool testBuild = true, bool lines = false, params string[] grants)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), grants, toolchain.Runtime, testBuild, lines);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        return toolchain.Build(compilation.Program, name);
    }

    private const string Down = "int Down(int n) {\n    if n == 0 {\n        return 1 / n\n    }\n\n    return Down(n - 1) + 1\n}\n\nprint(Down(3))\n";

    [Fact]
    public void A_thrown_text_whose_last_line_has_a_frames_form_stays_whole_where_the_caller_names_the_text()
    {
        const string error = "error: thrown at program.kz:3:\n  at Fail in program.kz:9\n";
        const string all = error + "  at Fail in program.kz:3\n  at main in program.kz:5\n";
        var (cut, trace) = Split(all, error);
        Assert.Equal(error, cut);
        Assert.Equal(["  at Fail in program.kz:3", "  at main in program.kz:5"], trace);
        Assert.Equal("error: thrown at program.kz:3:\n", Split(all).Error); // the positive control: the walk back takes that line
    }

    [Fact]
    public void A_raise_writes_the_frames_from_the_one_that_raised_to_main_innermost_first_with_their_lines()
    {
        var run = Toolchain.Run(Build(Down, "trace-down"), null);
        Assert.Equal(
            (1, Expected("error: divide-by-zero at program.kz:3\n", "  at Down in program.kz:3", "  at Down in program.kz:6", "  at Down in program.kz:6", "  at Down in program.kz:6", "  at main in program.kz:9")),
            (run.Code, run.Error));
    }

    [Fact]
    public void A_frame_is_named_as_the_trace_shows_it_with_the_type_arguments_of_an_instance_and_the_function_around_a_lambda()
    {
        // design record, section 6
        const string text = "T Pick<T>(T a, int d) {\n    print(10 / d)\n    return a\n}\n\nint Apply((int) => int f, int x) {\n    return f(x)\n}\n\n"
            + "int Twice(int x) {\n    return Apply(y => Pick(y, 0), x)\n}\n\nprint(Twice(5))\n";
        var run = Toolchain.Run(Build(text, "trace-names"), null);
        Assert.Equal(
            (1, Expected("error: divide-by-zero at program.kz:2\n", "  at Pick<int> in program.kz:2", "  at Twice.lambda in program.kz:11", "  at Apply in program.kz:7", "  at Twice in program.kz:11", "  at main in program.kz:14")),
            (run.Code, run.Error));
    }

    [Fact]
    public void A_frame_of_a_method_of_a_generic_data_type_names_the_type_with_the_type_arguments_of_the_copy_that_ran()
    {
        // D16, T19: `Pair<int, string>.At`, as a generic class's method is named
        const string text = "data Pair<A, B>(A First, List<B> Rest) {\n    pub B At(int i) => Rest[i]\n\n    pub B Later(int i) {\n        x = At(i)\n        return x\n    }\n}\n\nprint(Pair(1, [\"a\"]).Later(3))\n";
        var run = Toolchain.Run(Build(text, "trace-generic-data"), null);
        Assert.Equal(
            (1, Expected("error: index-out-of-range at program.kz:2\n", "  at Pair<int, string>.At in program.kz:2", "  at Pair<int, string>.Later in program.kz:5", "  at main in program.kz:10")),
            (run.Code, run.Error));
    }

    [Fact]
    public void A_frame_of_a_method_with_type_parameters_of_its_own_names_the_ones_its_call_gave()
    {
        // section 4, T19: `Box.At<bool>`, a method's own type arguments after its name, beside those of its type after the type
        const string text = "class Box(List<int> xs) {\n    pub T At<T>(int i, T other) {\n        print(xs[i])\n        return other\n    }\n}\n\n"
            + "data Pair<A, B>(A First, Box Rest) {\n    pub C Later<C>(C other) {\n        x = Rest.At(3, other)\n        return x\n    }\n}\n\nprint(Pair<int, string>(1, Box([1])).Later(true))\n";
        var run = Toolchain.Run(Build(text, "trace-own-parameters"), null);
        Assert.Equal(
            (1, Expected("error: index-out-of-range at program.kz:3\n", "  at Box.At<bool> in program.kz:3", "  at Pair<int, string>.Later<bool> in program.kz:10", "  at main in program.kz:15")),
            (run.Code, run.Error));

        // T35, issue 75: a constant among them by its value
        run = Toolchain.Run(Build("class Buffer(List<byte> bytes) {\n    pub byte At<const int N>() => bytes[N]\n}\n\nb = Buffer([1, 2])\nprint(b.At<1>())\nprint(b.At<4>())\n", "trace-own-constant"), null);
        Assert.Equal(["2"], run.Output);
        Assert.Equal(
            (1, Expected("error: index-out-of-range at program.kz:2\n", "  at Buffer.At<4> in program.kz:2", "  at main in program.kz:7")),
            (run.Code, run.Error));
    }

    [Fact]
    public void A_throw_writes_its_text_and_then_the_trace()
    {
        const string text = "void Fail(int n) {\n    if n == 0 {\n        throw \"no more\"\n    }\n\n    Fail(n - 1)\n}\n\nFail(1)\n";
        var run = Toolchain.Run(Build(text, "trace-throw"), null);
        Assert.Equal(
            (1, Expected("error: thrown at program.kz:3:\nno more\n", "  at Fail in program.kz:3", "  at Fail in program.kz:6", "  at main in program.kz:9")),
            (run.Code, run.Error));
    }

    /// <summary>
    /// The write calls a program makes on its standard error, each as its text: the program runs with a Unix socket of packets
    /// (<c>SOCK_SEQPACKET</c>) as that stream, which keeps one call's bytes from the next one's, where a pipe joins them; the <c>python3</c> that makes the
    /// socket is the one of the image the <c>gates</c> job runs in (HAZARD #15).
    /// </summary>
    private static IReadOnlyList<string> Written(string executable)
    {
        const string reader = "import json, os, socket, subprocess, sys; a, b = socket.socketpair(socket.AF_UNIX, socket.SOCK_SEQPACKET); p = subprocess.Popen([sys.argv[1]], stderr=b.fileno()); b.close(); [print(json.dumps(x.decode())) for x in iter(lambda: a.recv(65536), b'')]; sys.exit(p.wait())";
        var (code, output, error) = Processes.Capture("python3", ["-c", reader, executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30));
        Assert.True((1, "") == (code, error), $"exit {code}: {error}");
        return Toolchain.Lines(output).Select(l => System.Text.Json.JsonSerializer.Deserialize<string>(l)!).ToList();
    }

    [Fact]
    public void An_error_line_with_its_text_and_each_frame_of_the_trace_are_one_write_call_each()
    {
        // E3, O11 (issue K765): a line of another thread lands between two write calls, so the error line, with a text that fits the 504 bytes of the
        // runtime's `ErrorLine` beside it, is built on the stack and written in one, and a frame of the trace in one. A text that does not fit there is a
        // call of its own after the whole error line, with the line's end where the room has a byte for it. Read on Linux, whose sockets keep the calls apart; Windows
        // builds the error line by the same code and writes no trace
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        Assert.Equal(
            ["error: divide-by-zero at program.kz:3\n", "  at Down in program.kz:3\n", "  at Down in program.kz:6\n", "  at Down in program.kz:6\n", "  at Down in program.kz:6\n", "  at main in program.kz:9\n"],
            Written(Build(Down, "written-raise")));
        Assert.Equal(["error: thrown at program.kz:1:\nno more\n", "  at main in program.kz:1\n"], Written(Build("throw \"no more\"\n", "written-throw")));
        Assert.Equal(["error: index-out-of-range at program.kz:2:\ncapacity -5 is negative\n", "  at main in program.kz:2\n"], Written(Build("n = 0\nprint(TextBuilder(n - 5).Bytes.Count)\n", "written-bound")));

        // the lines that write a number under the error line
        Assert.Equal(["error: not-char-boundary at program.kz:1:\nbyte 1 is inside a code point\n", "  at main in program.kz:1\n"], Written(Build("print(\"\u00e9\".Substring(1, 1))\n", "written-inside")));

        // 504 bytes with the error line and the last line end, and one more
        const string head = "error: thrown at program.kz:1:\n";
        var fits = new string('x', 504 - head.Length - 1);
        Assert.Equal([$"{head}{fits}\n", "  at main in program.kz:1\n"], Written(Build($"throw \"{fits}\"\n", "written-fits")));
        Assert.Equal([$"{head}{fits}x", "\n", "  at main in program.kz:1\n"], Written(Build($"throw \"{fits}x\"\n", "written-full")));

        // a text that does not fit beside the line and fits the room by itself goes out with its line end; one of 504 bytes leaves none for it
        var beside = new string('z', 480);
        Assert.Equal([head, $"{beside}\n", "  at main in program.kz:1\n"], Written(Build($"throw \"{beside}\"\n", "written-beside")));
        var room = new string('w', 504);
        Assert.Equal([head, room, "\n", "  at main in program.kz:1\n"], Written(Build($"throw \"{room}\"\n", "written-room")));
        var past = new string('y', 505);
        Assert.Equal([head, past, "\n", "  at main in program.kz:1\n"], Written(Build($"throw \"{past}\"\n", "written-past")));

        var overflow = Written(Build("int Down(int n) {\n    return Down(n + 1) + 1\n}\n\nprint(Down(0))\n", "written-overflow"));
        Assert.Equal("error: stack-overflow at program.kz:2\n", overflow[0]);
        AssertOverflowTrace(overflow.Skip(1).Select(l => l.TrimEnd('\n')).ToList(), "  at Down in program.kz:2");
        Assert.All(overflow, l => Assert.Equal(l.Length - 1, l.IndexOf('\n', StringComparison.Ordinal)));
    }

    [Fact]
    public void The_frames_of_the_emitted_codes_helpers_are_left_out_as_the_runtimes_are()
    {
        // the lambda runs inside the helper that is the list's `SortBy`; a raise inside the runtime is shown from its caller, below
        const string text = "mut xs = List<int>()\nxs.Add(1)\nxs.Add(0)\nxs.SortBy(x => 10 / x)\n";
        var run = Toolchain.Run(Build(text, "trace-helper"), null);
        Assert.Equal((1, Expected("error: divide-by-zero at program.kz:4\n", "  at main.lambda in program.kz:4", "  at main in program.kz:4")), (run.Code, run.Error));
    }

    [Fact]
    public void A_function_the_linker_dropped_gives_no_frame_its_name_or_its_line()
    {
        // the linker drops a function of the runtime that no code calls and leaves its entry in the debug tables, at the address 0: the
        // reader took the range from there to the function's size for its code, so that a frame below that size had its name and its line.
        // The function here is larger than the whole program, and no program calls it
        const string mark = "// Whether a block waits for the top-level code to run it (`Post`), read under the lock of those blocks.\n";
        var unused = "pub long Unused(long from) {\n    mut long n = from\n" + string.Concat(Enumerable.Repeat("    n = n * 3 + from\n", 4000)) + "    return n\n}\n\n";
        var runtime = ListTests.Edited(("runtime/common/runtime.kz", mark, unused + mark));
        var compilation = Builder.Compile(SourceText.FromString("program.kz", Down), [], runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var run = Toolchain.Run(toolchain.Build(compilation.Program, "trace-dropped"), null);
        Assert.Equal(
            (1, Expected("error: divide-by-zero at program.kz:3\n", "  at Down in program.kz:3", "  at Down in program.kz:6", "  at Down in program.kz:6", "  at Down in program.kz:6", "  at main in program.kz:9")),
            (run.Code, run.Error));
    }

    [Fact]
    public async Task A_print_the_system_refuses_writes_the_trace_from_the_frame_of_the_print()
    {
        // `print-failed` is the runtime's raise: its frames are left out, and the trace starts at the caller of `print`
        const string text = "void Say(int n) {\n    print(n)\n}\n\nmut i = 0\nwhile i < 100000000 {\n    Say(i)\n    i = i + 1\n}\n";
        var info = new ProcessStartInfo(Build(text, "trace-print")) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment.Remove("KURZ_TRACE");
        using var process = Process.Start(info)!;
        try
        {
            process.StandardOutput.Close(); // the reader is gone: the next write is refused (a closed pipe)
            var error = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(30_000), "the program did not end once its output was closed");
            Assert.Equal((1, Expected("error: print-failed at program.kz:2\n", "  at Say in program.kz:2", "  at main in program.kz:7")), (process.ExitCode, await error));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    [Theory]
    [InlineData(149, 100, "  ... 51 more frames")]
    [InlineData(99, 100, "  ... 1 more frame")] // one frame is no plural
    [InlineData(98, 100, null)] // a hundred frames, the whole trace: no cut
    public void A_trace_is_cut_after_a_hundred_frames_with_a_line_that_counts_the_rest(int depth, int written, string? cut)
    {
        var text = $"int Deep(int n) {{\n    if n == 0 {{\n        return 1 / n\n    }}\n\n    return Deep(n - 1) + 1\n}}\n\nprint(Deep({depth}))\n";
        var run = Toolchain.Run(Build(text, $"trace-cut-{depth}"), null);
        var (error, trace) = Split(run.Error, "error: divide-by-zero at program.kz:3\n");
        Assert.Equal((1, "error: divide-by-zero at program.kz:3\n"), (run.Code, error));
        if (!OperatingSystem.IsLinux())
        {
            Assert.Empty(trace);
            return;
        }

        // depth + 1 calls of Deep and main's frame, of which a hundred are written
        Assert.Equal(written + (cut is null ? 0 : 1), trace.Count);
        Assert.All(trace.Take(written), l => Assert.Matches(Frame(), l));
        Assert.Equal(cut ?? (depth == 98 ? "  at main in program.kz:9" : null), trace[^1]);
    }

    [Fact]
    public void A_trace_is_cut_after_a_hundred_frames_where_the_reader_could_not_map_its_pages()
    {
        // the reader maps four pages, the third the table that counts the frames past the cut; where the system refuses them, every
        // frame is `<unknown>` and each frame past the hundredth counts one line, with no table: fifty calls of Deep more count fifty
        // lines more, and the frames a walk with no names cannot leave out count too, the raise's two below Deep's and the start's
        // four above main's, so that the depth 149 has 157 frames and 57 past the hundredth where the C library's start
        // has those four, which no rule fixes: the count holds at least the calls of Deep and main past the hundredth
        var counts = new List<int>();
        foreach (var depth in new[] { 149, 199 })
        {
            var text = $"int Deep(int n) {{\n    if n == 0 {{\n        return 1 / n\n    }}\n\n    return Deep(n - 1) + 1\n}}\n\nprint(Deep({depth}))\n";
            var refused = ListTests.Edited(("runtime/linux/linux.kz", "void* got = mmap(null, 16384, 3, 34, -1, 0)", "void* got = mmap(null, 16384, 3, 0, -1, 0)"));
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], refused, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var run = Toolchain.Run(toolchain.Build(compilation.Program, $"trace-cut-without-pages-{depth}"), null);
            var (error, trace) = Split(run.Error, "error: divide-by-zero at program.kz:3\n");
            Assert.Equal((1, "error: divide-by-zero at program.kz:3\n"), (run.Code, error));
            if (!OperatingSystem.IsLinux())
            {
                Assert.Empty(trace);
                return;
            }

            Assert.Equal(101, trace.Count);
            Assert.All(trace.Take(100), l => Assert.Matches(Unknown(), l));
            var cut = Regex.Match(trace[^1], @"^  \.\.\. ([0-9]+) more frames$");
            Assert.True(cut.Success, trace[^1]);
            counts.Add(int.Parse(cut.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.True(counts[0] >= 51, $"{counts[0]} frames past the cut");
        Assert.Equal(50, counts[1] - counts[0]);
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData(null, true)] // absent
    [InlineData("", true)]
    [InlineData("1", true)]
    [InlineData("00", true)]
    public void Kurz_trace_set_to_0_switches_the_trace_off_and_every_other_value_leaves_it_on(string? value, bool on)
    {
        var run = Toolchain.Run(Build(Down, $"trace-variable-{(value is null ? "absent" : value.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + value)}"), value);
        var (error, trace) = Split(run.Error, "error: divide-by-zero at program.kz:3\n");
        Assert.Equal((1, "error: divide-by-zero at program.kz:3\n"), (run.Code, error));
        Assert.Equal(on && OperatingSystem.IsLinux() ? 5 : 0, trace.Count);
        Assert.All(trace, l => Assert.True(Frame().IsMatch(l) || Cut().IsMatch(l), $"no frame and no cut: {l}"));
    }

    [Fact]
    public void A_release_build_names_its_frames_and_with_the_tables_writes_each_inlined_call_as_a_frame_of_its_own()
    {
        // both calls inlined into main at -O2: a release build has one frame, named by its symbol; with the tables the debug information
        // names the inlined calls, each with the line of its call
        const string text = "mut int z = 0\nint Half(int n) {\n    return 10 / n\n}\n\nint Twice(int n) {\n    return Half(n) * 2\n}\n\nprint(Twice(z))\n";
        var release = Toolchain.Run(Build(text, "trace-release", testBuild: false), null);
        Assert.Equal((1, Expected("error: divide-by-zero at program.kz:3\n", "  at main")), (release.Code, release.Error));

        var lines = Toolchain.Run(Build(text, "trace-release-lines", testBuild: false, lines: true), null);
        Assert.Equal(
            (1, Expected("error: divide-by-zero at program.kz:3\n", "  at Half in program.kz:3", "  at Twice in program.kz:7", "  at main in program.kz:10")),
            (lines.Code, lines.Error));
    }

    /// <summary>
    /// The trace of a stack overflow on Linux: a hundred frames named <paramref name="frame"/>, the frame of the call that did not fit
    /// first, and the cut line, whose count is past a thousand (the recursion fills the stack of the system's limit, megabytes).
    /// </summary>
    private static void AssertOverflowTrace(IReadOnlyList<string> trace, string frame)
    {
        Assert.Equal(101, trace.Count);
        Assert.All(trace.Take(100), l => Assert.Equal(frame, l));
        var cut = Regex.Match(trace[100], @"^  \.\.\. ([0-9]+) more frames$");
        Assert.True(cut.Success && long.Parse(cut.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) > 1000, trace[100]);
    }

    /// <summary>The exit code of a process Windows ends for an overflow of its stack, <c>STATUS_STACK_OVERFLOW</c>.</summary>
    private const int StackOverflowOnWindows = unchecked((int)0xC00000FD);

    [Fact]
    public void A_stack_overflow_writes_the_line_of_the_call_that_did_not_fit_and_the_trace_from_its_frame()
    {
        // design record, section 6: the root actor's overflow ends the process with the exit code 1, its error line names the call that did
        // not fit, and the trace starts at the frame that made it; Windows installs no handler, and the system ends the process there
        const string text = "int Down(int n) {\n    return Down(n + 1) + 1\n}\n\nprint(Down(0))\n";
        var built = Build(text, "overflow");
        var run = Toolchain.Run(built, null);
        if (!OperatingSystem.IsLinux())
        {
            Assert.Equal((StackOverflowOnWindows, ""), (run.Code, run.Error));
            return;
        }

        var (error, trace) = Split(run.Error, "error: stack-overflow at program.kz:2\n");
        Assert.Equal((1, "error: stack-overflow at program.kz:2\n"), (run.Code, error));
        AssertOverflowTrace(trace, "  at Down in program.kz:2");

        // KURZ_TRACE=0: the error line alone
        var off = Toolchain.Run(built, "0");
        Assert.Equal((1, "error: stack-overflow at program.kz:2\n"), (off.Code, off.Error));
    }

    [Fact]
    public void A_stack_overflow_in_a_release_build_has_the_note_in_place_of_its_line_and_with_the_tables_its_line()
    {
        // the call's result is printed after it, so that the optimizer keeps the recursion a call and does not turn it into a loop; the
        // run with the tables is the bound of the count past the cut: where every frame reads the file, its half a million frames take
        // minutes, past the 30 seconds of a run (seen 2026-10-29: 288 seconds with the table of counted addresses bypassed)
        const string text = "int Down(int n) {\n    int r = Down(n + 1)\n    print(r)\n    return r\n}\n\nprint(Down(0))\n";
        var release = Toolchain.Run(Build(text, "overflow-release", testBuild: false), null);
        var lines = Toolchain.Run(Build(text, "overflow-release-lines", testBuild: false, lines: true), null);
        if (!OperatingSystem.IsLinux())
        {
            Assert.Equal((StackOverflowOnWindows, "", StackOverflowOnWindows, ""), (release.Code, release.Error, lines.Code, lines.Error));
            return;
        }

        var (error, trace) = Split(release.Error, "error: stack-overflow (no line tables: build with --lines)\n");
        Assert.Equal((1, "error: stack-overflow (no line tables: build with --lines)\n"), (release.Code, error));
        AssertOverflowTrace(trace, "  at Down");

        (error, trace) = Split(lines.Error, "error: stack-overflow at program.kz:2\n");
        Assert.Equal((1, "error: stack-overflow at program.kz:2\n"), (lines.Code, error));
        AssertOverflowTrace(trace, "  at Down in program.kz:2");
    }

    [Fact]
    public void A_stack_overflow_inside_the_runtime_takes_the_line_of_the_innermost_frame_outside_it()
    {
        // `print` of an `int` runs the runtime's text of the value and the standard library's allocator below the program's frame, deeper
        // than a frame of `Down`: the fault comes inside them, the runtime's frames are passed and the standard library's are not (design
        // record, section 6)
        const string text = "void Down(int n) {\n    print(n)\n    Down(n + 1)\n}\n\nDown(0)\n";
        var run = Toolchain.Run(Build(text, "overflow-runtime"), null);
        if (!OperatingSystem.IsLinux())
        {
            Assert.Equal((StackOverflowOnWindows, ""), (run.Code, run.Error));
            return;
        }

        var (error, trace) = Split(run.Error);
        Assert.Equal(1, run.Code);
        var down = trace.ToList().IndexOf("  at Down in program.kz:2");
        Assert.True(down >= 0 && trace[down + 1] == "  at Down in program.kz:3", string.Join("\n", trace.Take(5)));
        var first = Frame().Match(trace[0]);
        Assert.Equal($"error: stack-overflow at {first.Groups["place"].Value}\n", error);
        Assert.All(trace.Take(down), l => Assert.Matches(@"^  at [A-Za-z.<>]+ in std[^ ]*\.kz:[0-9]+$", l));
    }

    [Fact]
    public void A_program_on_Windows_starts_with_the_guarantee_of_its_main_threads_stack_set_to_0x5000_bytes()
    {
        // design record, section 2: the guarantee keeps room on the main thread's stack for the system's dispatch of its overflow
        // exception, 0x5000 bytes set at the start; a query with 0 changes nothing and gives the guarantee in force. Linux keeps no
        // guarantee: its handler runs on the stack for signals (section 6)
        const string text = "extern \"C\" in \"kernel32\" {\n    int SetThreadStackGuarantee(uint* size)\n}\n\nmut uint size = 0\nraw {\n    SetThreadStackGuarantee(&size)\n}\n\nprint(size)\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), ["raw", "native"], toolchain.Runtime, true, false);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (!OperatingSystem.IsWindows())
        {
            return; // `kernel32` is a library of Windows alone
        }

        var run = Toolchain.Run(toolchain.Build(compilation.Program, "guarantee"), null);
        Assert.Equal((0, ""), (run.Code, run.Error));
        Assert.Equal(["20480"], run.Output);
    }

    [Fact]
    public void A_fault_outside_the_guard_page_ends_the_process_as_the_system_ends_it()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the handler of a fault on Linux: Windows installs none
        }

        // a read of the address 8: no stack overflow, so the handler sets the default back, and the fault ends the process with `SIGSEGV`
        // (11), which .NET reports as 128 plus the signal; the positive control is the overflow above, which the same handler writes
        var run = Toolchain.Run(Build("raw {\n    int* p = Ptr<int>(8)\n    print(*p)\n}\n", "fault-elsewhere", grants: "raw"), null);
        Assert.Equal((139, ""), (run.Code, run.Error));
    }

    [Fact]
    public void A_frame_whose_function_the_file_does_not_name_is_written_with_its_address_and_one_without_line_tables_with_its_name()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the forms of the file's reader on Linux: not run on Windows, which writes no trace
        }

        // the positive control: the build as it is, with its names and lines
        var built = Build(Down, "trace-file");
        Assert.Equal("  at Down in program.kz:3", Split(Toolchain.Run(built, null).Error).Trace[0]);

        // the symbol table taken out of the file (its type set to SHT_NULL): no frame has a name, and each is its address
        var nameless = Variant(built, "trace-nameless", ".symtab", (bytes, header) => BitConverter.TryWriteBytes(bytes.AsSpan(header + 4, 4), 0));
        var unknown = Split(Toolchain.Run(nameless, null).Error).Trace;
        Assert.True(unknown.Count >= 6, string.Join("\n", unknown)); // the runtime's frames, Down's four and main's, and the C library's start
        Assert.All(unknown, l => Assert.Matches(Unknown(), l));

        // the line tables taken out (their section renamed): every frame is named and has no line
        var lineless = Variant(built, "trace-lineless", ".debug_line", (bytes, header) => bytes[NameAt(bytes, header) + 1] = (byte)'_');
        Assert.Equal(["  at Down", "  at Down", "  at Down", "  at Down", "  at main"], Split(Toolchain.Run(lineless, null).Error).Trace);
    }

    [Fact]
    public void A_program_whose_file_another_process_holds_open_for_writing_does_not_start_and_its_run_has_no_trace()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the trace of Linux
        }

        // the cause of the empty traces of #K156: a file a process holds open for writing does not start while it does, and a child
        // started from this process holds each descriptor this one had open at the fork, up to the child's exec. Here the child opens
        // the file itself (`exec 3>>`, which changes no byte) and keeps it open while it waits, so that this process never holds it
        var program = Build(Down, "trace-held");
        var info = new ProcessStartInfo("sh", ["-c", "exec 3>>\"$0\" && echo open && exec sleep 60", program]) { UseShellExecute = false, RedirectStandardOutput = true };
        using var holder = Process.Start(info)!;
        try
        {
            Assert.Equal("open", holder.StandardOutput.ReadLine());
            var run = Toolchain.Run(program, null);
            Assert.Equal(-1, run.Code);
            Assert.EndsWith("Text file busy", run.Error);
            Assert.Empty(Split(run.Error).Trace);
        }
        finally
        {
            holder.Kill();
            holder.WaitForExit();
        }

        // the positive control: with the child ended no process holds the file, and the program starts and writes its trace
        Assert.Equal("  at Down in program.kz:3", Split(Toolchain.Run(program, null).Error).Trace[0]);
    }

    [Fact]
    public void A_variant_starts_while_other_threads_start_processes()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // the variants of the file's reader on Linux
        }

        // a hundred variants, each run as it is written, while two threads start processes as the other tests' builds and runs do:
        // this process holds no descriptor of a variant, so no child holds one, and every variant starts. The floor: the threads
        // started processes while the variants ran
        var built = Build(Down, "trace-starting");
        using var stop = new CancellationTokenSource();
        var starts = 0;
        var starters = Enumerable.Range(0, 2).Select(_ => new Thread(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (Processes.Capture("true", [], null, TimeSpan.FromSeconds(30)).Code == 0)
                {
                    Interlocked.Increment(ref starts);
                }
            }
        }) { IsBackground = true }).ToList();
        List<string> refused;
        int beside;
        try
        {
            starters.ForEach(t => t.Start());
            var before = Volatile.Read(ref starts);
            refused = Enumerable.Range(0, 100)
                .Select(_ => Toolchain.Run(Variant(built, "trace-starting-variant", ".symtab", (_, _) => { }), null))
                .Where(r => r.Code == -1).Select(r => r.Error).ToList();
            beside = Volatile.Read(ref starts) - before;
        }
        finally
        {
            stop.Cancel();
            starters.Where(t => t.IsAlive).ToList().ForEach(t => t.Join());
        }

        Assert.True(beside > 0, "no process started beside the variants");
        Assert.True(refused.Count == 0, $"{refused.Count} of 100 variants did not start, the first so: {refused.FirstOrDefault()}");
    }

    /// <summary>
    /// A copy of the build <paramref name="built"/> named <paramref name="name"/>, beside the builds, with the header of its section
    /// <paramref name="section"/> changed as <paramref name="change"/> does, which <c>cp</c> writes from a file of the changed bytes:
    /// a file a process holds open for writing does not start (<c>ETXTBSY</c>, "Text file busy"), and a child another test starts
    /// from this process holds each of its descriptors from the fork to the exec, so that a copy this process wrote itself did not
    /// start now and then, and its run had no trace (#K156).
    /// </summary>
    private string Variant(string built, string name, string section, Action<byte[], int> change)
    {
        var bytes = Path.Combine(toolchain.Directory, name + ".bytes");
        File.Copy(built, bytes, overwrite: true);
        Patch(bytes, section, change);
        var variant = Path.Combine(toolchain.Directory, name);
        Assert.Equal((0, "", ""), Processes.Capture("cp", [bytes, variant], null, TimeSpan.FromSeconds(30)));
        return variant;
    }

    /// <summary>Changes the header of the section named <paramref name="section"/> of an ELF file, or its name, as <paramref name="change"/> does.</summary>
    private static void Patch(string path, string section, Action<byte[], int> change)
    {
        var bytes = File.ReadAllBytes(path);
        var table = (int)BitConverter.ToInt64(bytes, 0x28);
        var size = BitConverter.ToUInt16(bytes, 0x3A);
        var count = BitConverter.ToUInt16(bytes, 0x3C);
        var found = Enumerable.Range(0, count).Select(i => table + (i * size)).Where(h => Name(bytes, NameAt(bytes, h)) == section).ToList();
        Assert.Single(found);
        change(bytes, found[0]);
        File.WriteAllBytes(path, bytes);
    }

    private static int NameAt(byte[] bytes, int header)
    {
        var table = (int)BitConverter.ToInt64(bytes, 0x28);
        var size = BitConverter.ToUInt16(bytes, 0x3A);
        var names = (int)BitConverter.ToInt64(bytes, table + (BitConverter.ToUInt16(bytes, 0x3E) * size) + 0x18);
        return names + BitConverter.ToInt32(bytes, header);
    }

    private static string Name(byte[] bytes, int at) => Encoding.ASCII.GetString(bytes, at, Array.IndexOf(bytes, (byte)0, at) - at);
}
