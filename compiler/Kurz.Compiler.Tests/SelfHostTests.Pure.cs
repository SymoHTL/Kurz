using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Corpus;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Syntax;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>F19 (issue K1276): the word <c>pure</c> in stage 1, held to this compiler's pass.</summary>
public sealed partial class SelfHostTests
{
    /// <summary>
    /// The cases in which this compiler finds more than stage 1: it reads the text of a function with type parameters once, for whatever type they
    /// can be, and stage 1 the code of each copy, whose types are known. Each one is a function whose copies all keep their promise.
    /// </summary>
    private static readonly IReadOnlySet<string> ReadForAnyType = new HashSet<string>(StringComparer.Ordinal)
    {
        "classes/text-call-through-limit-actor.kz", // an actor can meet the limit, and no copy calls one
        "types/generic-calls-itself-with-lambda.kz", // `T` can be a function, and is an `int`
    };

    /// <summary>The fewest programs of the test below that stage 1 has to follow whole: 997 of 1005 were on 2026-12-31. The others hold what it does not read without the word either, but for two, which have a function with type parameters that nothing calls.</summary>
    private const int PureFloor = 990;

    /// <summary>
    /// F19: every function with a body of every corpus case that runs says <c>pure</c>, but for a property and for one with a word before it other than
    /// <c>pub</c>, <c>virtual</c> and <c>override</c>, and both compilers find the same errors in it, by their lines and their texts. The corpus holds
    /// calls of all kinds that sixteen cases of the word cannot, so that a call that stage 1 takes for one which reaches nothing shows here. A program that has another error with the word, as an <c>override</c> of a method without it, is left out.
    /// </summary>
    [Fact]
    public void Stage_1_finds_what_the_functions_of_the_corpus_reach_as_this_compiler_does()
    {
        var expected = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var programs = CorpusTests.CaseFiles().AsParallel().Select(c => (Case: c, Read: Promised(c))).Where(p => p.Read is not null)
            .OrderBy(p => p.Case, StringComparer.Ordinal).ToList();
        var directory = Path.Combine(stage1.Toolchain.Directory, "stage1-pure");
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var (relativePath, read) in programs)
            {
                var file = relativePath.Replace('/', '_');
                File.WriteAllText(Path.Combine(directory, file), read!.Value.Text);
                expected[file] = read.Value.Errors;
            }

            var found = expected.Keys.ToDictionary(f => f, _ => new List<string>(), StringComparer.Ordinal);
            var unread = new SortedDictionary<string, string>(StringComparer.Ordinal);
            Parallel.ForEach(expected.Keys.Chunk(Chunk), files =>
            {
                var (_, written, error) = Processes.Capture(stage1.Executable,
                    ["check", .. Std, "--allow", "raw", "--allow", "native", "--allow", "keywords", "--runtime", stage1.TestIr, .. files], directory, CheckLimit);
                Assert.Equal("", written);
                foreach (var line in Toolchain.Lines(error))
                {
                    lock (found)
                    {
                        if (Regex.Match(line, NotSupportedForm) is { Success: true } open)
                        {
                            unread.TryAdd(open.Groups["file"].Value, open.Groups["text"].Value);
                        }
                        else if (Regex.Match(line, ErrorForm) is { Success: true } match && match.Groups["id"].Value != "warning")
                        {
                            found[match.Groups["file"].Value].Add($"{match.Groups["line"].Value} {match.Groups["id"].Value} {match.Groups["text"].Value}");
                        }
                    }
                }
            });

            var held = expected.Keys.Where(f => !unread.ContainsKey(f)).ToList();
            output.WriteLine($"{expected.Count} programs whose functions say `pure`, {held.Count} of them followed by stage 1, with {held.Sum(f => expected[f].Count)} errors; the others:");
            foreach (var why in unread.Values.GroupBy(w => w, StringComparer.Ordinal).OrderByDescending(g => g.Count()))
            {
                output.WriteLine($"{why.Count(),6}  {why.Key}");
            }

            var differ = held.Where(f => !expected[f].Order(StringComparer.Ordinal).SequenceEqual(found[f].Order(StringComparer.Ordinal))).ToList();
            Assert.Equal(ReadForAnyType.Select(c => c.Replace('/', '_')).Order(StringComparer.Ordinal), differ.Order(StringComparer.Ordinal));
            Assert.All(differ, f => Assert.Empty(found[f].Except(expected[f])));
            Assert.True(held.Count >= PureFloor, $"stage 1 follows {held.Count} programs, fewer than {PureFloor}");
        }
        finally
        {
            Toolchain.Remove([directory]);
        }
    }

    /// <summary>F19: what the library's calls of the runtime do outside stands in one table in each compiler, and both say the same.</summary>
    [Fact]
    public void Stage_1_says_of_each_function_of_the_runtime_what_this_compiler_says()
    {
        var source = File.ReadAllText(Path.Combine(CorpusTests.Root, Stage1.SourcePath, "pure-calls.kz")).ReplaceLineEndings("\n");
        var start = source.IndexOf("string PureOfTheRuntime(", StringComparison.Ordinal);
        var body = source[start..source.IndexOf("\n}\n", start, StringComparison.Ordinal)];
        var own = RuntimeLine().Matches(body).Select(m => (Name: m.Groups[1].Value, Does: m.Groups[2].Success ? m.Groups[2].Value : null));
        Assert.Equal(ThrowSets.OfTheRuntime.Select(f => (Name: f.Key, Does: f.Value)).OrderBy(f => f.Name, StringComparer.Ordinal), own.OrderBy(f => f.Name, StringComparer.Ordinal));
    }

    [GeneratedRegex("\"([A-Z]\\w*)\"(?: => \"([^\"]*)\")?")]
    private static partial Regex RuntimeLine();

    // the case with the word before each of its functions, and the errors this compiler finds in it, null for a case of an error or of a command, one with no function
    // and one whose program has another error with the word
    private static (string Text, List<string> Errors)? Promised(string relativePath)
    {
        var (header, tree, frontEnd) = CorpusTests.ReadCase(relativePath);
        if (header.Expectation == Expectation.Error || header.Tests || frontEnd.HasErrors)
        {
            return null;
        }

        var lines = File.ReadAllText(Path.Combine(CorpusDirectory, relativePath)).ReplaceLineEndings("\n").Split('\n');
        var any = false;
        var functions = new List<FunctionDeclaration>();
        var written = new HashSet<int>();
        SemanticModelTests.Nodes.Collect(tree, functions);
        foreach (var f in functions.Where(f => !f.Property && (f.ExpressionBody is not null || f.BlockBody is not null)
            && (f.Modifiers & ~(Modifiers.Pub | Modifiers.Override | Modifiers.Virtual)) == 0))
        {
            any = true;
            if (written.Add(f.Line)) // a template's function stands in the tree at its uses too
            {
                lines[f.Line - 1] = BeforeItsWords().Replace(lines[f.Line - 1], "$1pure ", 1);
            }
        }

        var text = string.Join('\n', lines);
        var diagnostics = new DiagnosticBag();
        var program = Parser.Parse(SourceText.FromString("test.kz", text), diagnostics);
        if (!any || diagnostics.HasErrors)
        {
            return null;
        }

        Checker.Check(program, diagnostics, ["raw", "native", "keywords"], CorpusTests.StdChecker.Value);
        var errors = diagnostics.Sorted.Where(d => d.IsError || d.IsNotSupported).ToList();
        return errors.Exists(d => d.Id != ErrorIds.NotPure) ? null : (text, errors.ConvertAll(d => $"{d.Line} {d.Id} {d.Message}"));
    }

    [GeneratedRegex("^( *(?:pub )?)")]
    private static partial Regex BeforeItsWords();
}
