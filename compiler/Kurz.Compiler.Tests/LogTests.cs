using System.Globalization;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> The lines of a log call on standard error (chapter 17), which no corpus case can hold, its header holding standard output
/// alone: the layout of a line, its category, the levels and the default, a call site that is off, <c>KURZ_LOG</c>'s entries and its
/// refusals, and a write the system refuses, and the error line of a crash after a line. Each program is built for this machine, Linux or
/// Windows (section 12), and started with <c>KURZ_LOG</c> as its test sets it; a program whose standard error a shell command sets up, so
/// that its writes fail, is started by <c>/bin/sh</c> after it, on Linux alone.
/// </summary>
public sealed partial class LogTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    [GeneratedRegex(@"^(?<time>[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}\.[0-9]{3}Z) (?<rest>.*)$")]
    private static partial Regex Stamped();

    /// <summary>
    /// The program built for this machine and run with <c>KURZ_TRACE=0</c> and <c>KURZ_LOG</c> set to <paramref name="filter"/>, or taken
    /// away where it is null: its exit code, its lines and its error stream. With a <paramref name="setup"/>, a shell command that sets up
    /// its standard error, <c>/bin/sh</c> starts it as <c>exec "$0"</c> after it, and the run is null on Windows, which has no such shell.
    /// </summary>
    private (int Code, IReadOnlyList<string> Output, string Error)? Ran(string text, string name, string? filter = null, string setup = "")
    {
        if (setup != "" && Builder.HostTarget == Target.Windows)
        {
            return null;
        }

        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, name);
        var environment = new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = filter };
        var (code, output, error) = setup == ""
            ? Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment)
            : Processes.Capture("/bin/sh", ["-c", $"{setup}exec \"$0\"", executable], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), environment);
        return (code, Toolchain.Lines(output), error);
    }

    /// <summary>The lines of an error stream with the time of each cut off, each time read as RFC 3339 with milliseconds in UTC and held to the run's.</summary>
    private static List<string> Unstamped(string error, DateTime before, DateTime after)
    {
        var lines = new List<string>();
        foreach (var line in Toolchain.Lines(error))
        {
            var match = Stamped().Match(line);
            Assert.True(match.Success, $"a line without a time: {line}");
            var time = DateTime.ParseExact(match.Groups["time"].Value, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            Assert.InRange(time, before.AddSeconds(-1), after.AddSeconds(1));
            lines.Add(match.Groups["rest"].Value);
        }

        return lines;
    }

    /// <summary>The lines of a run's error stream, as <see cref="Unstamped"/> cuts them, with its exit code and its output.</summary>
    private (int Code, IReadOnlyList<string> Output, List<string> Lines)? Logged(string text, string name, string? filter = null)
    {
        var before = DateTime.UtcNow;
        if (Ran(text, name, filter) is not { } run)
        {
            return null;
        }

        return (run.Code, run.Output, Unstamped(run.Error, before, DateTime.UtcNow));
    }

    [Fact]
    public void A_line_holds_the_time_the_level_the_category_the_message_and_each_field_a_string_in_quotes()
    {
        const string text = "id = 17\nwho = \"a \\\"b\\\" \\\\ c\"\nLog.Information(\"Paid {id} by { who }\")\nprint(\"done\")\n";
        if (Logged(text, "log-line") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["done"], run.Output);
            Assert.Equal(["Information program: Paid 17 by a \"b\" \\\\ c id=17 who=\"a \\\"b\\\" \\\\ c\""], run.Lines); // a `\` in the message as `\\`
        }
    }

    [Fact]
    public void A_line_feed_and_a_carriage_return_in_the_message_or_a_field_are_written_as_escapes_on_one_line_a_backslash_in_the_message_as_two()
    {
        // the message ends with a line feed, then `\` and `n`: written `\n` and `\\n`, so that the escape reads back
        const string text = "note = \"one\\ntwo\\rthree\"\nLog.Warning(\"note {note} {7}\\n\\\\n\")\n";
        if (Logged(text, "log-breaks") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Warning program: note one\\ntwo\\rthree 7\\n\\\\n note=\"one\\ntwo\\rthree\" 7=7"], run.Lines);
        }
    }

    [Fact]
    public void A_format_in_a_hole_formats_the_message_and_the_field_keeps_the_value_s_own_text()
    {
        // X13: the message takes the format, the field the value's own text, as .NET's message templates keep the
        // value of `{Price:F2}` for its field; a nullable number writes `null` in both
        const string text = "price = 3.14159\nint? none = null\nLog.Information(\"price {price:F2} of { price :E1}, {none:D3}\")\n";
        if (Logged(text, "log-format") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Information program: price 3.14 of 3.1E+000, null price=3.14159 price=3.14159 none=null"], run.Lines);
        }
    }

    [Fact]
    public void The_category_is_the_class_whose_method_holds_the_call_and_outside_a_class_the_files_name()
    {
        const string text = "class Orders {\n    pub void Pay() {\n        Log.Information(\"in a method\")\n    }\n}\n\nvoid Top() {\n    Log.Information(\"in a function\")\n}\n\no = Orders()\no.Pay()\nTop()\nLog.Information(\"at the top\")\n";
        if (Logged(text, "log-category") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Information Orders: in a method", "Information program: in a function", "Information program: at the top"], run.Lines);
        }
    }

    [Fact]
    public void The_category_of_a_call_in_the_body_of_a_data_type_or_a_named_union_is_the_types_name()
    {
        // P6: a method, a lambda in one and a method that `KURZ_LOG` turns on by the type's name (P5), as a class's
        const string text = "data Price(int Cents) {\n    pub void Show() {\n        Log.Information(\"in a method\")\n        f = () => Log.Information(\"in a lambda\")\n        f()\n        Log.Debug(\"turned on\")\n    }\n}\n\ndata Card(int Number)\n\ndata Cash(int Cents)\n\nunion Pay(Card, Cash) {\n    pub void Show() {\n        Log.Information(\"in a union\")\n    }\n}\n\nPrice(5).Show()\nPay p = Card(1)\np.Show()\nLog.Debug(\"off\")\n";
        if (Logged(text, "log-data-category", "Information,Price=Debug") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Information Price: in a method", "Information Price: in a lambda", "Debug Price: turned on", "Information Pay: in a union"], run.Lines);
        }
    }

    /// <summary>P8: the chain ID in the span of a line, which the test names by a letter of its own for each chain, in the order they appear.</summary>
    [GeneratedRegex(@"\{chain=([0-9a-f]{32})\}")]
    private static partial Regex SpanChain();

    [Fact]
    public void A_line_written_while_a_message_runs_holds_the_actors_span_with_the_chain_of_that_message()
    {
        // P8: a line of an actor's method and a line a function writes while the message runs hold the actor's type and the message's
        // chain between the level and the category, the category staying the function's; the line of the crash takes the span of the
        // actor it names with the chain of the message that crashed; each call of the top-level code starts a chain of its own, and
        // a line of the top-level code holds no span, before the actor and after it
        const string text = "void Note(int n) {\n    Log.Information(\"noted {n}\")\n}\n\nactor Keeper {\n    mut int total = 0\n\n    pub int Add(int n) {\n        total = total + n\n        Note(total)\n        Log.Information(\"added {n}\")\n        return total\n    }\n\n    pub void Fail() {\n        Log.Warning(\"failing\")\n        throw \"down\"\n    }\n}\n\nLog.Information(\"at the top\")\nk = spawn Keeper()\nprint(k.Add(2))\nsend k.Fail()\nprint(k.Add(3))\nNote(0)\n";
        if (Logged(text, "log-in-message") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["2", "3"], run.Output);
            var chains = new List<string>();
            var named = run.Lines.Select(line => SpanChain().Replace(line, chain =>
            {
                if (!chains.Contains(chain.Groups[1].Value))
                {
                    chains.Add(chain.Groups[1].Value);
                }

                return $"{{chain={(char)('A' + chains.IndexOf(chain.Groups[1].Value))}}}";
            })).ToList();
            Assert.Equal(
            [
                "Information program: at the top",
                "Information Keeper{chain=A}: program: noted 2 n=2",
                "Information Keeper{chain=A}: Keeper: added 2 n=2",
                "Warning Keeper{chain=B}: Keeper: failing",
                "Error Keeper{chain=B}: Kurz.Actor: Keeper#1 crashed: thrown \"down\" at program.kz:17",
                "Information Keeper{chain=C}: program: noted 3 n=3",
                "Information Keeper{chain=C}: Keeper: added 3 n=3",
                "Information program: noted 0 n=0",
            ], named);
        }
    }

    /// <summary>P8, U17: the span of a line that names a branch of its chain, the chain and the branch each a group.</summary>
    [GeneratedRegex(@"\{chain=([0-9a-f]{32})(?: branch=([0-9a-f]{16}))?\}")]
    private static partial Regex SpanBranch();

    [Fact]
    public void A_line_written_in_a_branch_of_a_chain_names_that_branch()
    {
        // P8 with U17 (issue K1114): each `send` in a message and each statement of a `parallel` block starts a branch of the message's
        // chain, which a line of the code that runs in it names after the chain, the line of a crash too; a line of a call and one of the
        // block of an `attempt` belong to the branch of the code that waits for them, here the chain's first, so that they carry the chain alone
        const string text = """
            actor Worker {
                pub void Do(int n) {
                    Log.Information("did {n}")
                    if n == 3 {
                        throw "down"
                    }
                }
            }

            actor Boss {
                pub void Start(Worker to) {
                    send to.Do(1)
                    send to.Do(2)
                    to.Do(4)
                    attempt { to.Do(5) } else {
                        Crashed c => {}
                    }

                    parallel {
                        to.Do(6)
                    }

                    send to.Do(3)
                }
            }

            worker = spawn Worker()
            boss = spawn Boss()
            boss.Start(worker)
            worker.Do(7)
            """;
        if (Logged(text, "log-in-branch") is { } run)
        {
            Assert.Equal(0, run.Code);
            var seen = new List<string>();
            char Letter(string id)
            {
                if (!seen.Contains(id))
                {
                    seen.Add(id);
                }

                return (char)('A' + seen.IndexOf(id));
            }

            var named = run.Lines.Select(line => SpanBranch().Replace(line, span =>
                span.Groups[2].Success ? $"{{chain={Letter(span.Groups[1].Value)} branch={Letter(span.Groups[2].Value)}}}" : $"{{chain={Letter(span.Groups[1].Value)}}}")).ToList();
            Assert.Equal(
            [
                "Information Worker{chain=A branch=B}: Worker: did 1 n=1",
                "Information Worker{chain=A branch=C}: Worker: did 2 n=2",
                "Information Worker{chain=A}: Worker: did 4 n=4",
                "Information Worker{chain=A}: Worker: did 5 n=5",
                "Information Worker{chain=A branch=D}: Worker: did 6 n=6",
                "Information Worker{chain=A branch=E}: Worker: did 3 n=3",
                "Error Worker{chain=A branch=E}: Kurz.Actor: Worker#1 crashed: thrown \"down\" at program.kz:5",
                "Information Worker{chain=F}: Worker: did 7 n=7",
            ], named);
        }
    }

    [Fact]
    public void A_call_in_a_lambda_takes_the_category_of_the_code_that_holds_it_and_a_member_named_Log_leaves_the_log_call()
    {
        // P6 for a lambda in a method and at the top, and P1 for a method named `Log` of the type whose method logs
        const string text = "class Orders {\n    pub void Log() {\n        print(\"own\")\n    }\n\n    pub void Pay() {\n        f = () => Log.Information(\"in a lambda\")\n        f()\n        Log.Information(\"in a method\")\n    }\n}\n\no = Orders()\no.Log()\no.Pay()\ng = () => Log.Information(\"at the top\")\ng()\n";
        if (Logged(text, "log-lambda") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["own"], run.Output);
            Assert.Equal(["Information Orders: in a lambda", "Information Orders: in a method", "Information program: at the top"], run.Lines);
        }
    }

    [Fact]
    public void A_call_in_a_fields_default_or_a_property_takes_the_name_of_its_type()
    {
        // P6: a log call gives nothing, so it stands in a field's default or a property inside a lambda
        const string text = "class Orders {\n    () => void report = () => Log.Information(\"in a field's default\")\n\n    pub () => void Notice => () => Log.Information(\"in a property\")\n\n    pub void Pay() {\n        report()\n        n = Notice\n        n()\n    }\n}\n\no = Orders()\no.Pay()\n";
        if (Logged(text, "log-member-category") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Information Orders: in a field's default", "Information Orders: in a property"], run.Lines);
        }
    }

    [Fact]
    public void Log_alone_and_before_a_member_reaches_a_field_named_Log()
    {
        // P1, K7: a parameter of a primary constructor named `Log`, whose type has an `Information` of its own, which
        // `Log.Information` calls, as C#'s lookup of a simple name finds a member of the enclosing type first
        const string text = "class Sink {\n    pub void Information(string s) {\n        print(s)\n    }\n}\n\nclass Orders(Sink Log) {\n    pub void Pay() {\n        Log.Information(\"a log call\")\n        this.Log.Information(\"through this\")\n        s = Log\n        s.Information(\"by its name alone\")\n    }\n}\n\no = Orders(Sink())\no.Pay()\n";
        if (Logged(text, "log-member-named-log") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["a log call", "through this", "by its name alone"], run.Output);
            Assert.Empty(run.Lines);
        }
    }

    [Fact]
    public void In_a_property_or_a_fields_default_a_field_named_Log_is_reached_and_a_method_named_Log_leaves_the_log_call()
    {
        // P1 outside the type's methods: a parameter of a primary constructor named `Log`, whose type has an `Information` of its own,
        // which `Log.Information` calls in a field's default and in a property, each inside a lambda (K7, issue K827; a property and a
        // field's default read as a method is, assumed), and
        // properties that give the member by its name alone and through `this`; and a method named `Log`, called in a property's lambda, beside
        // which `Log.Information` stays a log call
        const string text = "class Sink {\n    pub void Information(string s) {\n        print(s)\n    }\n}\n\nclass Orders(Sink Log) {\n    () => void report = () => Log.Information(\"in a field's default\")\n\n    pub () => void Notice => () => Log.Information(\"in a property\")\n\n    pub Sink Kept => Log\n\n    pub Sink Through => this.Log\n\n    pub void Pay() {\n        report()\n        n = Notice\n        n()\n        k = Kept\n        k.Information(\"the member through a property\")\n        t = Through\n        t.Information(\"the member through this in a property\")\n    }\n}\n\nclass Audit {\n    pub void Log() {\n        print(\"the method Log\")\n    }\n\n    pub () => void Call => () => Log()\n\n    pub void Run() {\n        c = Call\n        c()\n        Log.Information(\"a log call beside a method named Log\")\n    }\n}\n\no = Orders(Sink())\no.Pay()\na = Audit()\na.Run()\n";
        if (Logged(text, "log-member-outside-a-method") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["in a field's default", "in a property", "the member through a property", "the member through this in a property", "the method Log"], run.Output);
            Assert.Equal(["Information Audit: a log call beside a method named Log"], run.Lines);
        }
    }

    [Theory]
    [InlineData("class Sink {\n    pub void Information(string s) {\n        print(\"sink {s}\")\n    }\n\n    pub void Foo(string s) {\n        print(\"foo {s}\")\n    }\n}\n\nclass Orders {\n    pub Sink Log => Sink()\n\n    pub void Pay() {\n        Log.Information(\"a\")\n    }\n}\n\no = Orders()\no.Pay()\n", 0, "sink a")]
    [InlineData("class Sink {\n    pub void Information(string s) {\n        print(\"sink {s}\")\n    }\n}\n\nclass Orders {\n    () => void report = () => Log.Information(\"in a default\")\n    Sink Log = Sink()\n\n    pub void Pay() {\n        report()\n    }\n}\n\no = Orders()\no.Pay()\n", 8, "")]
    [InlineData("class Sink {\n    pub void Information(string s) {\n        print(\"sink {s}\")\n    }\n}\n\nclass Orders {\n    () => void report = () => Log.Information(\"in a default\")\n\n    pub Sink Log => Sink()\n\n    pub void Pay() {\n        report()\n    }\n}\n\no = Orders()\no.Pay()\n", 8, "")]
    public void Log_before_a_member_reaches_a_property_named_Log_and_in_the_default_of_a_field_before_one_named_Log_is_unknown_name(string text, int line, string printed)
    {
        // P1, K7: `Log` before a member reads a property named `Log`, and in the default of a field declared before a field named `Log`, or
        // in a field's default of a class with a property named `Log`, it is `unknown-name` at that line, as `Log` alone is there, as C#'s
        // lookup of a simple name finds a member of the enclosing type first and C#'s CS0236 refuses an instance member in a field's
        // initializer, where C# refuses more, a field declared before the default among them, which K7 lets a default read (assumed)
        if (line > 0)
        {
            var refused = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
            Assert.Equal([("unknown-name", line)], refused.Diagnostics.Sorted.Select(d => (d.Id, d.Line)));
            return;
        }

        if (Logged(text, "log-member-property-named-log") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal([printed], run.Output);
            Assert.Empty(run.Lines);
        }
    }

    [Fact]
    public void With_nothing_set_a_call_site_is_on_from_information_and_each_level_writes_its_name()
    {
        const string text = "Log.Trace(\"t\")\nLog.Debug(\"d\")\nLog.Information(\"i\")\nLog.Warning(\"w\")\nLog.Error(\"e\")\nLog.Critical(\"c\")\n";
        if (Logged(text, "log-levels") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Information program: i", "Warning program: w", "Error program: e", "Critical program: c"], run.Lines);
        }

        if (Logged(text, "log-levels-trace", "Trace") is { } all)
        {
            Assert.Equal(["Trace program: t", "Debug program: d", "Information program: i", "Warning program: w", "Error program: e", "Critical program: c"], all.Lines);
        }
    }

    [Fact]
    public void A_call_site_that_is_off_runs_no_hole_and_one_that_is_on_runs_each_hole_once_each_time_it_is_reached()
    {
        const string text = "int Counted() {\n    print(\"counted\")\n    return 1\n}\n\nmut i = 0\nwhile i < 2 {\n    Log.Debug(\"debug {Counted()}\")\n    Log.Information(\"information {Counted()} {i}\")\n    i = i + 1\n}\n";
        if (Logged(text, "log-off") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["counted", "counted"], run.Output);
            Assert.Equal(["Information program: information 1 0 Counted()=1 i=0", "Information program: information 1 1 Counted()=1 i=1"], run.Lines);
        }

        if (Logged(text, "log-off-warning", "Warning") is { } off)
        {
            Assert.Equal(0, off.Code);
            Assert.Empty(off.Output);
            Assert.Empty(off.Lines);
        }

        if (Logged(text, "log-off-debug", "Debug") is { } on)
        {
            Assert.Equal(4, on.Output.Count);
            Assert.Equal(["Debug program: debug 1 Counted()=1", "Information program: information 1 0 Counted()=1 i=0", "Debug program: debug 1 Counted()=1", "Information program: information 1 1 Counted()=1 i=1"], on.Lines);
        }
    }

    [Fact]
    public void A_log_call_in_a_generic_function_is_one_call_site_for_every_type_it_is_emitted_for()
    {
        // the body is emitted once for each type argument, the call's node the same in each: one global for the site
        const string text = "void Show<T>(T value, int n) {\n    Log.Information(\"shown {n}\")\n}\n\nShow(1, 1)\nShow(\"one\", 2)\nShow(true, 3)\n";
        if (Logged(text, "log-generic") is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(["Information program: shown 1 n=1", "Information program: shown 2 n=2", "Information program: shown 3 n=3"], run.Lines);
        }
    }

    private const string Shop = "class ShopOrders {\n    pub void Run() {\n        Log.Debug(\"orders debug\")\n        Log.Information(\"orders information\")\n    }\n}\n\nclass ShopItems {\n    pub void Run() {\n        Log.Warning(\"items warning\")\n        Log.Error(\"items error\")\n    }\n}\n\norders = ShopOrders()\norders.Run()\nitems = ShopItems()\nitems.Run()\nLog.Information(\"top information\")\nLog.Warning(\"top warning\")\n";

    [Theory]
    [InlineData("", "orders information|items warning|items error|top information|top warning")] // as none
    [InlineData(" wArNiNg , shop=Error,SHOPORDERS=Debug,,", "orders debug|orders information|items error|top warning")] // the longest prefix, no regard to case, spaces and empty entries
    [InlineData("ShopOrders=Debug,ShopOrders=Critical", "items warning|items error|top information|top warning")] // the last of two alike
    [InlineData("Shop=Debug,ShopOrders=Warning", "items warning|items error|top information|top warning")] // the longer prefix, written after the shorter
    [InlineData("ShopOrders=Warning,Shop=Debug", "items warning|items error|top information|top warning")] // the longer prefix, written before the shorter
    [InlineData("None,ShopItems=Error", "items error")] // `None` above every level
    [InlineData("Debug,Error", "items error")] // the last bare level
    public void KURZ_LOG_sets_the_level_of_a_category_by_its_longest_prefix_else_by_its_bare_level(string filter, string expected)
    {
        if (Logged(Shop, $"log-filter-{Math.Abs(filter.GetHashCode(StringComparison.Ordinal))}", filter) is { } run)
        {
            Assert.Equal(0, run.Code);
            Assert.Equal(expected.Split('|'), run.Lines.Select(l => l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..]));
        }
    }

    [Theory]
    [InlineData("Verbose", "error: log-filter (Verbose)\n")]
    [InlineData("Warning, Shop=Loud ,Debug", "error: log-filter (Shop=Loud)\n")]
    [InlineData("=Debug", "error: log-filter (=Debug)\n")]
    [InlineData("Shop = Debug", "error: log-filter (Shop = Debug)\n")]
    public void A_KURZ_LOG_with_an_entry_that_is_no_level_ends_the_start_with_log_filter_naming_the_entry(string filter, string error) =>
        Refused(filter, "", error);

    [Fact]
    public void A_KURZ_LOG_that_is_not_UTF_8_ends_the_start_with_log_filter_not_unicode()
    {
        // on Linux the byte 0xFF, which a shell sets; on Windows a value whose UTF-16 holds a surrogate that is not one of a pair, which the
        // runtime of Windows reads as a value that is not UTF-8 (section 12, assumed there), set with no shell
        if (Builder.HostTarget == Target.Windows)
        {
            Refused("Debug\uD800", "", "error: log-filter (not unicode)\n");
            return;
        }

        Refused(null, "export KURZ_LOG=\"$(printf 'Debug\\377')\"; ", "error: log-filter (not unicode)\n");
    }

    /// <summary>
    /// A program with a log call, started with <c>KURZ_LOG</c> set to <paramref name="filter"/>, after <paramref name="setup"/> where it is
    /// one, ends with the exit code 1 and <paramref name="error"/> alone, while the same program under a filter of levels and a program with
    /// no log call under <paramref name="filter"/> and <paramref name="setup"/> run.
    /// </summary>
    private void Refused(string? filter, string setup, string error)
    {
        const string text = "print(\"start\")\nLog.Information(\"x\")\n";
        if (Ran(text, $"log-refused-{Math.Abs((filter + setup).GetHashCode(StringComparison.Ordinal))}", filter, setup) is { } run)
        {
            Assert.Equal((1, error), (run.Code, run.Error));
            Assert.Empty(run.Output);
        }

        // the positive controls: the same program with a filter of levels, and a program with no log call, which reads no `KURZ_LOG`
        if (Ran(text, "log-refused-control", " Warning ,Shop=Debug") is { } control)
        {
            Assert.Equal((0, ""), (control.Code, control.Error));
            Assert.Equal(["start"], control.Output);
        }

        if (Ran("print(\"start\")\n", "log-refused-none", filter, setup) is { } none)
        {
            Assert.Equal((0, ""), (none.Code, none.Error));
            Assert.Equal(["start"], none.Output);
        }
    }

    [Fact]
    public void A_crash_after_a_line_writes_its_error_line_below_the_line_as_it_stands()
    {
        // the line is written at its call, so that the crash line of section 6 follows it, unchanged
        const string text = "n = 0\nLog.Information(\"before\")\nprint(10 / n)\n";
        var before = DateTime.UtcNow;
        if (Ran(text, "log-crash") is { } run)
        {
            Assert.Equal(1, run.Code);
            var lines = Toolchain.Lines(run.Error);
            Assert.Equal(2, lines.Count);
            Assert.Equal(["Information program: before"], Unstamped(lines[0] + "\n", before, DateTime.UtcNow));
            Assert.Equal("error: divide-by-zero at program.kz:3", lines[1]);
        }
    }

    [Theory]
    [InlineData("print(1)\nLog.Information(\"x\")\n", true, true)]
    [InlineData("actor A {\n    pub void Go() {\n        Log.Information(\"x\")\n    }\n}\n\na = spawn A()\na.Go()\n", true, true)]
    [InlineData("actor A {\n    pub void Go() {\n        throw \"down\"\n    }\n}\n\na = spawn A()\nsend a.Go()\n", false, true)]
    [InlineData("actor A per node {\n    pub void Go() {\n        throw \"down\"\n    }\n}\n\nsend A.Go()\n", false, true)]
    [InlineData("actor A per node {\n    pub void Go() {\n    }\n}\n\nprint(1)\n", false, false)]
    [InlineData("attempt {\n    print([1][3])\n} else {\n    Crashed => {}\n}\n", false, true)]
    [InlineData("print(1)\n", false, false)]
    public void A_build_for_windows_writes_a_log_call_s_line_and_reads_KURZ_LOG_at_the_start_as_a_build_for_linux_does(string text, bool logs, bool reads)
    {
        // P4 to P6, P8, U24 (section 12): a build for Windows emits a log call as a build for Linux does, in an actor's method too, the runtime's `LogLine` writing its line with the
        // time the target's `Now` read before it in the same function, the wall clock (S15); and it reads `KURZ_LOG` before the first statement of a program with a log call, a
        // `spawn`, a message that starts a `per node` actor or an `attempt`, whose crash writes a line, through the target's `Variable`, on Windows the block
        // `GetEnvironmentStringsW` gives, and the runtime's `LogFilter`; a program with none of the four reads none. The control is the build for Linux; the runs are the other tests
        foreach (var target in new[] { Target.Windows, Target.Linux })
        {
            var built = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(target), testBuild: true);
            Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
            var ir = built.Program.Ir.ReplaceLineEndings("\n");
            Assert.Equal(logs, Regex.IsMatch(ir, @"call void @[^\n(]*LogLine[^\n(]*\(i32 2, "));
            Assert.Equal(logs, Regex.IsMatch(ir, @"call i1 @[^\n(]*\bNow\b[^\n(]*\(ptr [^\n]*\n(?:(?!define )[^\n]*\n)*?[^\n]*call void @[^\n(]*LogLine[^\n(]*\(i32 2, "));
            Assert.Equal(reads, ir.Contains("c\"KURZ_LOG\"", StringComparison.Ordinal));
            Assert.Equal(reads, Regex.IsMatch(ir, @"call i32 @[^\n(]*LogFilter[^\n(]*\("));
            Assert.Equal(reads && target == Target.Windows, ir.Contains("@GetEnvironmentStringsW(", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("void F() {\n    Log.Information(\"x\")\n}\n\nprint(1)\n", true, false)]
    [InlineData("actor A {\n    pub int One() => 1\n}\n\nvoid F() {\n    print(spawn A().One())\n}\n\nprint(1)\n", true, true)]
    [InlineData("void F() {\n    print(2)\n}\n\nprint(1)\n", false, false)]
    public void What_a_function_holds_counts_for_the_two_variables_of_a_start_whether_something_calls_it_or_not(string text, bool log, bool threads)
    {
        // P5, U1, U35 (section 6): the start reads `KURZ_LOG` and `KURZ_THREADS` by what the program holds, and nothing in these programs
        // calls `F`
        var built = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux), testBuild: true);
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        Assert.Equal(log, built.Program.Ir.Contains("c\"KURZ_LOG\"", StringComparison.Ordinal));
        Assert.Equal(threads, built.Program.Ir.Contains("c\"KURZ_THREADS\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Log.Information(\"a\")\n", "", "Warning Kurz.Log: dropped 1 line")]
    [InlineData("Log.Information(\"a\")\nLog.Error(\"b\")\n", "", "Warning Kurz.Log: dropped 2 lines")]
    [InlineData("Log.Information(\"a\")\n", "Kurz.Log=None", "Warning Kurz.Log: dropped 1 line")] // whatever level the filter gives `Kurz.Log`
    public void A_write_the_system_refuses_raises_nothing_and_the_next_line_written_says_how_many_were_dropped(string dropped, string filter, string line)
    {
        // standard error appends to a file already past the limit of a file's size, so that a write fails with EFBIG and no signal;
        // the program empties the file, and the next line is written
        var text = "void | IoError Empty() {\n    File.WriteAll(\"log.txt\", \"\".Bytes)\n}\n\n" + dropped + "Empty() else {\n    IoError e => print(e)\n}\n\nLog.Information(\"c\")\nLog.Information(\"d\")\nprint(\"done\")\n";
        var name = $"log-dropped-{dropped.Length}-{filter.Length}";
        var before = DateTime.UtcNow;
        if (Ran(text, name, filter, "printf '%0600d' 0 > log.txt; trap '' XFSZ; ulimit -f 1; exec 2>>log.txt; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["done"], run.Output);
            var log = File.ReadAllText(Path.Combine(toolchain.Directory, name, "log.txt"));
            Assert.Equal([line, "Information program: c", "Information program: d"], Unstamped(log, before, DateTime.UtcNow));
        }
    }

    [Fact]
    public void The_line_that_names_dropped_lines_holds_no_span_before_an_actors_line_and_print_in_an_actor_writes_none()
    {
        // P8: the line of `Kurz.Log` that names the lines dropped before it holds no span, written in the one write of the line of
        // an actor's message, which holds the actor's; a `print` of that message writes its value alone
        const string text = "void | IoError Empty() {\n    File.WriteAll(\"log.txt\", \"\".Bytes)\n}\n\nactor Keeper {\n    pub int Add(int n) {\n        print(\"adding\")\n        Log.Information(\"added {n}\")\n        return n\n    }\n}\n\nLog.Information(\"a\")\nEmpty() else {\n    IoError e => print(e)\n}\n\nk = spawn Keeper()\nprint(k.Add(2))\n";
        const string name = "log-dropped-actor";
        var before = DateTime.UtcNow;
        if (Ran(text, name, setup: "printf '%0600d' 0 > log.txt; trap '' XFSZ; ulimit -f 1; exec 2>>log.txt; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["adding", "2"], run.Output);
            var log = File.ReadAllText(Path.Combine(toolchain.Directory, name, "log.txt"));
            Assert.Equal(["Warning Kurz.Log: dropped 1 line", "Information Keeper{chain=A}: Keeper: added 2 n=2"],
                Unstamped(log, before, DateTime.UtcNow).Select(line => SpanChain().Replace(line, "{chain=A}")).ToList());
        }
    }

    [Fact]
    public void Lines_dropped_after_the_last_line_written_are_named_by_no_line()
    {
        // as in the theory above, `a` is refused and the program empties the file, where a line after it would be written; the program
        // ends with no line after it, and nothing is written at its exit
        const string text = "void | IoError Empty() {\n    File.WriteAll(\"log.txt\", \"\".Bytes)\n}\n\nLog.Information(\"a\")\nEmpty() else {\n    IoError e => print(e)\n}\n\nprint(\"done\")\n";
        if (Ran(text, "log-dropped-last", setup: "printf '%0600d' 0 > log.txt; trap '' XFSZ; ulimit -f 1; exec 2>>log.txt; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["done"], run.Output);
            Assert.Equal("", File.ReadAllText(Path.Combine(toolchain.Directory, "log-dropped-last", "log.txt")));
        }
    }

    [Fact]
    public void A_line_the_system_takes_in_part_is_dropped_once_and_a_line_feed_ends_it_before_the_next_line()
    {
        // standard error appends to a file under a limit of 512 bytes: `a` is refused at 600 bytes; at 430, the 58 bytes of the line of
        // the dropped lines fit and `b`, 48 bytes, is cut after 24; the program empties the file, and `c` follows a line feed and the
        // line of the one dropped line, `b`, since the line before it was taken whole
        var text = "void | IoError Put(string text) {\n    File.WriteAll(\"log.txt\", text.Bytes)\n}\n\n" +
            "Log.Information(\"a\")\nPut(\"" + new string('0', 430) + "\") else {\n    IoError e => print(e)\n}\n\n" +
            "Log.Information(\"b\")\nPut(\"\") else {\n    IoError e => print(e)\n}\n\nLog.Information(\"c\")\nprint(\"done\")\n";
        var before = DateTime.UtcNow;
        if (Ran(text, "log-cut", setup: "printf '%0600d' 0 > log.txt; trap '' XFSZ; ulimit -f 1; exec 2>>log.txt; ") is { } run)
        {
            Assert.Equal((0, ""), (run.Code, run.Error));
            Assert.Equal(["done"], run.Output);
            var log = File.ReadAllText(Path.Combine(toolchain.Directory, "log-cut", "log.txt"));
            Assert.StartsWith("\n", log, StringComparison.Ordinal);
            Assert.Equal(["Warning Kurz.Log: dropped 1 line", "Information program: c"], Unstamped(log[1..], before, DateTime.UtcNow));
        }
    }

    [Fact]
    public void The_time_of_a_line_in_a_test_reads_the_clock_that_advance_moved()
    {
        // Y10 with F14: in the build of `kurz test` the time of a line reads the clock `advance` moved, a line the program writes and
        // the line of an actor's crash (U24), and the next test's line reads the clock with no offset (F6)
        const string text = """
            actor Crasher {
                pub void Fail() {
                    throw "down"
                }
            }

            test "ten days on" {
                advance 10days
                Log.Information("later")
                c = spawn Crasher()
                send c.Fail()
                advance 0s
            }

            test "back" {
                Log.Information("now")
            }

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "log-advanced");
        var before = DateTime.UtcNow;
        var (code, output, error) = Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30), new Dictionary<string, string?> { ["KURZ_TRACE"] = "0", ["KURZ_LOG"] = null });
        var after = DateTime.UtcNow;
        Assert.Equal((0, "test \"ten days on\" ... ok\ntest \"back\" ... ok\n2 tests: 2 passed, 0 failed\n"), (code, output));
        var lines = Toolchain.Lines(error);
        Assert.Equal(3, lines.Count);
        // a line of the test's own actor holds no span (P8, assumed in section 12), the crash of the actor it spawned holds that actor's, with the
        // branch of the `send` that brought its message (U17)
        Assert.Equal(["Information program: later", "Error Crasher{chain=A branch=B}: Kurz.Actor: Crasher#2 crashed: thrown \"down\" at program.kz:3"],
            Unstamped($"{lines[0]}\n{lines[1]}\n", before.AddDays(10), after.AddDays(10)).Select(line => SpanBranch().Replace(line, span => span.Groups[2].Success ? "{chain=A branch=B}" : "{chain=A}")).ToList());
        Assert.Equal(["Information program: now"], Unstamped($"{lines[2]}\n", before, after));
    }

    [Fact]
    public void A_case_runs_with_no_KURZ_LOG_of_the_environment_the_suite_runs_in()
    {
        // the corpus's runner takes the variable away (`Toolchain.Run`), so that a case with a log call runs at P3's default level; a
        // program another suite starts meanwhile inherits the variable, which a program with a log call or a `spawn` reads (U24), and
        // this suite's take it away; a program's line at `Debug`, which `Trace` turns on and the default leaves off, shows the variable on
        // every system, Windows among them, which has no `/usr/bin/env`
        var compilation = Builder.Compile(SourceText.FromString("program.kz", "Log.Debug(\"x\")\n"), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var executable = toolchain.Build(compilation.Program, "log-suite-variable");
        var was = Environment.GetEnvironmentVariable("KURZ_LOG");
        Environment.SetEnvironmentVariable("KURZ_LOG", "Trace");
        try
        {
            Assert.EndsWith(" Debug program: x\n", Processes.Capture(executable, [], Path.GetDirectoryName(executable), TimeSpan.FromSeconds(30)).Error, StringComparison.Ordinal); // the positive control
            var run = Toolchain.Run(executable, null);
            Assert.Equal((0, ""), (run.Code, run.Error));
        }
        finally
        {
            Environment.SetEnvironmentVariable("KURZ_LOG", was);
        }
    }
}
