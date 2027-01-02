using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Kurz.Compiler.Emit;

namespace Kurz.Compiler.Build;

/// <summary> Y26: the files <c>kurz test --coverage</c> writes beside its report: <paramref name="Lcov"/> for <c>--lcov</c>, one file in
/// the form of lcov, which editors and coverage services read, and <paramref name="Html"/> for <c>--html</c>, a folder with a page for each
/// file of the program (assumed); null for one that was not asked for.
/// </summary>
public sealed record CoverageOptions(string? Lcov, string? Html);

/// <summary> Y26: what ran of a program under <c>kurz test --coverage</c>. Each process of a test counts into a file of its own place, which
/// the profile runtime of LLVM maps into memory in its continuous mode, so that the counts of a test that crashed or passed its bound are
/// there as those of one that passed. The runtime adds the counts of a process up with those the file has, so that a place serves one test
/// after another and the files are as many as the tests that run at one moment and the programs of the run (<see cref="Around"/>). At the
/// end <c>llvm-profdata</c> joins the files and <c>llvm-cov</c> gives the lines and the functions (<see cref="Report"/>).
/// </summary>
public sealed class CoverageRun(Coverage counted, CoverageTools tools, CoverageOptions options, string executable, string directory)
{
    /// <summary>The variable that names the file a program built with LLVM's profile runtime counts into.</summary>
    private const string Variable = "LLVM_PROFILE_FILE";

    private readonly string counts = Directory.CreateDirectory(Path.Combine(directory, "coverage")).FullName;
    private readonly Lock gate = new();
    private readonly SortedSet<int> free = [];
    private readonly List<string> uncounted = [];
    private int places;

    /// <summary>
    /// Runs the program of the number <paramref name="program"/> (<see cref="Builder.ExecutableOf"/>) through <paramref name="run"/>, which gets the environment
    /// of the process, <paramref name="environment"/> with the file it counts into; <paramref name="name"/> says whose counts are missing where the process
    /// changed no file of its place: every one counts its own start (<see cref="Coverage.Start"/>), so that one that calls no function of the program changes it too.
    /// A program that the process starts gets the variable too: another one built to count writes a file of its own, whose functions
    /// the tested program does not have, so that the report shows none of them.
    /// </summary>
    public T Around<T>(int program, string name, IReadOnlyDictionary<string, string?> environment, Func<IReadOnlyDictionary<string, string?>, T> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        int place;
        lock (gate)
        {
            place = free.Count > 0 ? free.Min : places++;
            free.Remove(place);
        }

        var before = Written();
        try
        {
            // `%m` is the mark of the program, under which the runtime adds up what one process after another counts, and `%c` the continuous mode
            return run(new Dictionary<string, string?>(environment, StringComparer.Ordinal) { [Variable] = Path.Combine(counts, Of("%m%c")) });
        }
        finally
        {
            var after = Written();
            lock (gate)
            {
                if (after.SequenceEqual(before))
                {
                    uncounted.Add(name);
                }

                free.Add(place);
            }
        }

        // the mark of what the files of the place hold, that of nothing where there is none or an empty one
        byte[] Written()
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var file in new DirectoryInfo(counts).GetFiles(Of("*")).Where(f => f.Length > 0).OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                hash.AppendData(SHA256.HashData(stream));
            }

            return hash.GetHashAndReset();
        }

        string Of(string mark) => string.Create(CultureInfo.InvariantCulture, $"{place}-{program}-{mark}.profraw");
    }

    /// <summary>What the run covered: the table for a person, the events for <c>--format json</c>, and what went wrong, for which the run ends with 1.</summary>
    public sealed record Result(string Text, string Events, string Error)
    {
        public bool Failed => Error.Length > 0;
    }

    /// <summary>How many lines or functions can run, and how many of them did.</summary>
    private sealed record Counts(int Count, int Covered)
    {
        public static Counts operator +(Counts a, Counts b) => new(a.Count + b.Count, a.Covered + b.Covered);

        /// <summary>Rounded down, so that 100% says that nothing was missed.</summary>
        public string Percent => string.Create(CultureInfo.InvariantCulture, $"{(Count == 0 ? 100 : 100L * Covered / Count)}%");

        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Covered}/{Count}");
    }

    /// <summary>A file of the program in the report: its counted lines, its functions, the runs of its lines that did not run, and the functions nothing called.</summary>
    private sealed record Row(string Name, Counts Lines, Counts Functions, IReadOnlyList<(int First, int Last)> NotRun, IReadOnlyList<(string Name, int Line)> NeverCalled);

    /// <summary>Joins the counts and reads them, and writes the files that were asked for.</summary>
    public Result Report()
    {
        var error = new StringBuilder();
        foreach (var name in uncounted.Distinct())
        {
            error.Append($"error: coverage (no counts from {name})\n  note: its process ended before it could count, or could not write its file, and the report leaves out what it ran\n  help: see that {counts} has room, and run it again\n");
        }

        try
        {
            var files = Directory.GetFiles(counts, "*.profraw").Where(f => new FileInfo(f).Length > 0).Order(StringComparer.Ordinal).ToList();
            var joined = Path.Combine(counts, "joined.profdata");
            if (files.Count > 0)
            {
                Run(tools.Profdata, ["merge", "-sparse", "-o", joined, .. files]);
            }

            string[] profile = files.Count > 0 ? [$"-instr-profile={joined}"] : ["-empty-profile"]; // every test is skipped
            var lcov = Run(tools.Cov, ["export", "-format=lcov", executable, .. profile]);
            if (options.Lcov is { } file)
            {
                Written(file, () => File.WriteAllText(file, lcov));
            }

            if (options.Html is { } folder && Written(folder, () => FirstPage(folder)))
            {
                Run(tools.Cov, ["show", "-format=html", "-show-line-counts-or-regions", "-show-region-summary=false", "-show-branch-summary=false", $"-output-dir={folder}", executable, .. profile]);
            }

            var rows = Rows(lcov);
            return new Result(Table(rows), string.Concat(rows.Select(Event)) + Event(Total(rows)), error.ToString());
        }
        catch (ToolchainException e)
        {
            return new Result(string.Empty, string.Empty, error + e.Message);
        }

        // an empty first page, over which `llvm-cov` writes its own: where it cannot write one, it fails, and the table with it
        static void FirstPage(string folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "index.html"), []);
        }

        bool Written(string path, Action write)
        {
            try
            {
                write();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                error.Append($"error: coverage ({path} cannot be written)\n  note: {e.Message}\n  help: name a path in a folder that exists and that you may write to\n");
                return false;
            }
        }
    }

    /// <summary>
    /// What a tool wrote to its standard output. What it writes to its standard error is a failure where it ends with 0 too: <c>llvm-cov</c> says there that it
    /// left out functions whose counts do not fit their mapping, and a report without them would show less than it says.
    /// </summary>
    private string Run(string tool, string[] arguments)
    {
        var (code, output, error) = Processes.Capture(tool, arguments, null, TimeSpan.FromMinutes(5));
        return code == 0 && error.Length == 0 ? output : throw new ToolchainException(
            $"error: coverage ({Path.GetFileNameWithoutExtension(tool)} failed)\n  note: {tool} exited with {code.ToString(CultureInfo.InvariantCulture)} and wrote:\n    {error.TrimEnd().Replace("\n", "\n    ", StringComparison.Ordinal)}\n  help: see that {counts} has room, and install LLVM {Clang.PinnedMajor.ToString(CultureInfo.InvariantCulture)} again where the tool itself fails\n");
    }

    /// <summary>The rows of the files with code that can run, in the order of the program's files, from the lines of lcov's form.</summary>
    private List<Row> Rows(string lcov)
    {
        var named = counted.Functions.ToDictionary(f => f.Unique, StringComparer.Ordinal);
        var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        var lines = new SortedDictionary<int, bool>();
        var functions = new List<(Coverage.CountedFunction Function, bool Ran)>();
        var file = string.Empty;
        foreach (var line in lcov.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            var value = line[(line.IndexOf(':', StringComparison.Ordinal) + 1)..];
            var parts = value.Split(',', 2);
            switch (line.Split(':')[0])
            {
                case "SF":
                    file = value;
                    break;
                case "DA":
                    lines[int.Parse(parts[0], CultureInfo.InvariantCulture)] = parts[1].Split(',')[0] != "0";
                    break;
                case "FNDA" when named.TryGetValue(parts[1], out var function):
                    functions.Add((function, parts[0] != "0"));
                    break;
                case "end_of_record":
                    rows[file] = new Row(string.Empty, new Counts(lines.Count, lines.Values.Count(ran => ran)), new Counts(functions.Count, functions.Count(f => f.Ran)), Missed(lines),
                        [.. functions.Where(f => !f.Ran).Select(f => (f.Function.Name, f.Function.Line)).OrderBy(f => f.Line)]);
                    lines.Clear();
                    functions.Clear();
                    break;
            }
        }

        return [.. counted.Files.Index().Where(f => rows.ContainsKey(f.Item)).Select(f => rows[f.Item] with { Name = counted.Names[f.Index] })];
    }

    /// <summary>The runs of lines that did not run, each over the lines between them that hold no code.</summary>
    private static List<(int First, int Last)> Missed(SortedDictionary<int, bool> lines)
    {
        var missed = new List<(int First, int Last)>();
        var before = true;
        foreach (var (line, ran) in lines)
        {
            if (!ran)
            {
                if (before)
                {
                    missed.Add((line, line));
                }
                else
                {
                    missed[^1] = missed[^1] with { Last = line };
                }
            }

            before = ran;
        }

        return missed;
    }

    private static Row Total(List<Row> rows) => new("total", rows.Aggregate(new Counts(0, 0), (sum, r) => sum + r.Lines), rows.Aggregate(new Counts(0, 0), (sum, r) => sum + r.Functions), [], []);

    private static string Table(List<Row> rows)
    {
        List<Row> all = [.. rows, Total(rows)];
        var name = all.Max(r => r.Name.Length + 5);
        name = Math.Max(name, "coverage".Length + 5);
        var fraction = all.Max(r => r.Lines.ToString().Length);
        var text = new StringBuilder("\n").Append("coverage".PadRight(name)).Append("lines".PadRight(fraction + 8)).Append("functions\n");
        foreach (var r in all)
        {
            text.Append(r.Name.PadRight(name)).Append(r.Lines.ToString().PadLeft(fraction)).Append(r.Lines.Percent.PadLeft(5)).Append("   ").Append(r.Functions).Append('\n');
            List<string> said = [];
            if (r.NotRun.Count > 0)
            {
                said.Add("not run: " + string.Join(", ", r.NotRun.Select(n => string.Create(CultureInfo.InvariantCulture, $"{n.First}{(n.Last == n.First ? string.Empty : $"-{n.Last}")}"))));
            }

            if (r.NeverCalled.Count > 0)
            {
                said.Add("never called: " + string.Join(", ", r.NeverCalled.Select(f => string.Create(CultureInfo.InvariantCulture, $"`{f.Name}` (line {f.Line})"))));
            }

            if (said.Count > 0)
            {
                text.Append("  ").AppendJoin("; ", said).Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>An event of <c>--format json</c> (Y18), one for each file and one for the total, before the summary's (assumed).</summary>
    private static string Event(Row row)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("type", "coverage");
            json.WritePropertyName("name");
            json.WriteRawValue(TestRunner.Quoted(row.Name));
            Write("lines", row.Lines);
            Write("functions", row.Functions);
            if (row.Name != "total")
            {
                json.WriteStartArray("notRun");
                foreach (var (first, last) in row.NotRun)
                {
                    json.WriteStartArray();
                    json.WriteNumberValue(first);
                    json.WriteNumberValue(last);
                    json.WriteEndArray();
                }

                json.WriteEndArray();
                json.WriteStartArray("neverCalled");
                foreach (var (name, line) in row.NeverCalled)
                {
                    json.WriteStartObject();
                    json.WritePropertyName("name");
                    json.WriteRawValue(TestRunner.Quoted(name));
                    json.WriteNumber("line", line);
                    json.WriteEndObject();
                }

                json.WriteEndArray();
            }

            json.WriteEndObject();

            void Write(string name, Counts counts)
            {
                json.WriteStartObject(name);
                json.WriteNumber("count", counts.Count);
                json.WriteNumber("covered", counts.Covered);
                json.WriteEndObject();
            }
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }
}
