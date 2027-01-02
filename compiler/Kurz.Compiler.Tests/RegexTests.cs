using System.Text;
using System.Text.RegularExpressions;
using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions of regular expressions (G1 to G5) that the corpus cases do not pin. The checker's reading of a literal pattern
/// (<see cref="RegexPattern"/>) is a copy of the standard library's parse and count, so a program built here gives every pattern of a
/// list, written by hand and generated, to <c>Regex.New</c> at run time and prints what it makes, which the copy must give alike: the
/// error and its byte, or a pattern that builds, on both sides of the bound of the automaton (G2). The matches of both engines are held
/// to .NET's backtracking engine, whose leftmost-first order is Rust's, over generated patterns of ASCII letters, classes, anchors,
/// groups, alternatives and repetitions greedy and lazy, on generated texts without a line end, where the two read every construct
/// alike; .NET's matches are walked as Rust's <c>find_iter</c> walks them, an empty match that ends where the last one ended passed
/// over; so are the backtracking engine's backreferences, look-arounds and atomic groups. Both programs run a second time under the
/// allocator that makes every block it frees inaccessible.
/// </summary>
public sealed class RegexTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const int Seed = 1101;

    /// <summary>
    /// Patterns written by hand, each with the reading Rust's <c>regex-syntax</c> 0.8 gives it in the words of <c>RegexError</c>, but
    /// where G2 or G4 states Kurz's own, which its comment names: each kind of error at its byte, constructs the linear engine does
    /// not take, the levels of nesting, and the bound.
    /// </summary>
    private static readonly (string Pattern, string Reading)[] Written =
    [
        ("", "ok"), ("a", "ok"), ("a)", "syntax at 1"), ("(a", "syntax at 0"), ("((a)", "syntax at 0"), ("[a", "syntax at 0"),
        ("[]", "syntax at 0"), ("[]a]", "ok"), ("[^]a]", "ok"), ("a{", "syntax at 1"), ("a{1", "syntax at 1"), ("a{1,", "syntax at 1"),
        ("a{2,1}", "syntax at 1"), ("a{,2}", "syntax at 2"), ("{1}", "syntax at 0"), ("*a", "syntax at 0"), ("a**", "ok"),
        ("a|*", "syntax at 2"), ("(?", "syntax at 0"), ("(?:", "syntax at 0"), ("(?i", "syntax at 3"), ("(?i)", "ok"),
        ("(?i-i)", "syntax at 4"), ("(?ii)", "syntax at 3"), ("(?-)", "syntax at 2"), ("(?z)", "syntax at 2"),
        ("(?R)", "ok"), ("(?u)", "ok"), ("(?R)(?m)^$", "ok"), ("(?u-u)", "syntax at 4"),
        // under `(?-u)` Rust's translator, after the parse and the levels, refuses a construct that would match a byte of no character
        ("(?-u).", "syntax at 5"), ("(?-u).(", "syntax at 6"), ("(?-u:.)(?u:.)", "syntax at 5"), ("(?-u)a{2}.", "syntax at 9"),
        ("(?-u)\\xFF", "syntax at 5"), ("(?-u)\\D", "syntax at 5"), ("(?-u)[^a]", "syntax at 5"), ("(?-u)[\\Da]", "syntax at 6"),
        ("(?-u)[[:^alpha:]]", "syntax at 6"), ("(?-u)[^[:alpha:]]", "syntax at 5"), ("(?-u)[[a][^b]]", "syntax at 9"),
        ("(?-u)[a&&[^b]]", "syntax at 9"), ("(?-u)[a-é]", "syntax at 8"), ("(?-u)[^é]", "syntax at 7"),
        ("(?-u)é", "ok"), ("(?-u)\\x{e9}", "ok"), ("(?-u)\\B", "ok"), ("(?-u)\\w\\d\\s\\b\\b{start}", "ok"),
        ("(?U)a*", "ok"), ("(?x) a b # c", "ok"), ("(?s).", "ok"), ("(?m)^a$", "ok"), ("\\", "syntax at 0"), ("\\q", "syntax at 0"),
        ("\\d\\D\\w\\W\\s\\S", "ok"), ("\\x41", "ok"), ("\\x{1F600}", "ok"), ("\\x{110000}", "syntax at 3"), ("\\x4", "syntax at 3"),
        ("\\u0041", "ok"),
        // G4: the classes of Unicode by their names, as Rust's crate reads them; a name it does not know is refused by its translator
        ("\\pL", "ok"), ("\\p{L}", "ok"), ("\\PL", "ok"), ("\\P{L}", "ok"), ("\\p{Greek}", "ok"), ("\\p{sc=Greek}", "ok"),
        ("\\p{scx:Greek}", "ok"), ("\\p{gc!=L}", "ok"), ("\\P{gc!=L}", "ok"), ("\\p{age=6.0}", "ok"), ("\\p{age=V1_1}", "ok"),
        ("\\p{Alphabetic}", "ok"), ("\\p{wb=ALetter}", "ok"), ("\\p{gcb=LV}", "ok"), ("\\p{sb=STerm}", "ok"), ("\\p{Any}", "ok"),
        ("\\p{ASCII}", "ok"), ("\\p{Assigned}", "ok"), ("\\p{sc}", "ok"), ("\\p{cf}", "ok"), ("\\p{lc}", "ok"), ("\\p{gc=any}", "ok"),
        ("\\p{General_Category=Lu}", "ok"), ("\\p{Script_Extensions=Greek}", "ok"), ("\\p{Emoji_Presentation}", "ok"),
        ("\\p{L}{10}", "ok"), ("(?x)\\p { G r e e k }", "ok"), ("(?x)\\p#c\nL", "ok"), ("[\\P{L}a]", "ok"), ("(?i)\\p{Lu}", "ok"),
        ("[\\p{L}--\\p{Greek}]", "ok"), ("\\p{scx=Hira}", "ok"), ("\\p{IsGreek}", "ok"), ("\\p{ISGREEK}", "ok"),
        ("\\p{Bidi_Mirrored}", "ok"),
        ("\\p{age=17.0}", "ok"), // the version the build pins, 17.0.0, where Rust's crate 1.13 holds 16.0.0 and refuses it
        ("\\p{ Is_Greek }", "syntax at 0"), ("a\\p{Foo}", "syntax at 1"), ("a\\pQ", "syntax at 1"), ("(?-u)a\\pL", "syntax at 6"),
        ("a[b\\p{Foo}]", "syntax at 3"), ("a\\p", "syntax at 3"), ("a\\p{L", "syntax at 5"), ("a\\p\\d", "syntax at 3"),
        ("a\\p{^L}", "syntax at 1"), ("a\\p{isc}", "syntax at 1"), ("\\p{IsC}", "syntax at 0"), ("\\p{is}", "syntax at 0"),
        ("\\p{Cs}", "syntax at 0"), ("\\p{Unknown}", "syntax at 0"), ("\\p{gc}", "syntax at 0"), ("\\p{bc=L}", "syntax at 0"),
        ("\\p{Alphabetic=Yes}", "syntax at 0"), ("\\pé", "syntax at 0"), ("\\p{gc=Foo}", "syntax at 0"), ("\\p{Foo=L}", "syntax at 0"),
        ("\\p{a:b=c}", "syntax at 0"), ("\\p{Foo}(", "syntax at 7"), ("(?-u)\\p{Foo}", "syntax at 5"), ("\\p{Foo}\\p{Bar", "syntax at 13"),
        ("[\\p{Foo}", "syntax at 0"), ("\\p{I_sGreek}", "syntax at 0"), ("\\p{Is_C}", "syntax at 0"),
        ("\\p{Full_Composition_Exclusion}", "syntax at 0"),
        ("\\p{L}{1000}", "ok"), // the bound of G2, where Rust's automaton counts its states otherwise and is too big
        ("\\p{L}{655357}", "too big at 0"), // the numbers of the class's ranges count in the bound (G2), where `a{655357}` builds
        ("\\k<a>", "unsupported at 0"), // the backtracking engine's (G4), where Rust's syntax has no such escape
        ("\\1", "unsupported at 0"), ("(a)\\1", "unsupported at 3"), ("\\<", "ok"), ("\\>", "ok"), ("\\b{start}", "ok"),
        ("\\A\\z", "ok"), ("\\Z", "syntax at 0"), ("\\G", "syntax at 0"), ("(?=a)", "unsupported at 0"), ("(?!a)", "unsupported at 0"),
        ("(?<=a)", "unsupported at 0"), ("(?<!a)", "unsupported at 0"),
        ("(?>a)", "unsupported at 0"), // the backtracking engine's (G4), where Rust's syntax has no such group
        ("(?<n>a)", "ok"), ("(?P<n>a)", "ok"), ("(?<n>a)(?<n>b)", "syntax at 10"), ("(?<1n>a)", "syntax at 3"),
        ("(?<>a)", "syntax at 3"), ("(?P=n)", "syntax at 2"), ("[[:alpha:]]", "ok"), ("[[:word:]]", "ok"), ("[[:foo:]]", "ok"),
        ("[a-]", "ok"), ("[-a]", "ok"), ("[z-a]", "syntax at 1"), ("[a&&b]", "ok"), ("[a--b]", "ok"), ("[a~~b]", "ok"),
        ("[\\d-z]", "syntax at 1"), ("é(", "syntax at 2"), ("é{", "syntax at 2"), ("[é-a]", "syntax at 1"), ("a{1001}", "ok"),
        ("(?:a{1000}){1000}", "too big at 0"), ("(?:\\w{1000}){1000}", "too big at 0"),
        ("a{655357}", "ok"), // the bound's own line (G2), where Rust's automaton counts its states otherwise
        ("a{655358}", "too big at 0"), ("(a){327677}", "too big at 0"), ("x{4294967296}", "syntax at 2"), ("a{ 2 }", "ok"),
        ("a{2 ,3}", "ok"), ("a{2\u00a0}", "ok"), ("a{}", "syntax at 2"), ("a{x}", "syntax at 2"), ("a{,}", "syntax at 2"),
        ("a{99999999999}", "syntax at 2"), ("a{4294967295}", "too big at 0"), ("(?:){4294967295}", "ok"), ("\\b{4294967295}", "ok"),
        ("a{2}?", "ok"), ("(?x)a{2} ?", "ok"), ("a{2", "syntax at 1"), ("a{2,", "syntax at 1"), ("a{2x}", "syntax at 1"),
        ("(?)", "syntax at 1"), ("( ?)", "ok"), ("(?x)( ?)", "syntax at 6"), ("(?i-)", "syntax at 3"), ("(?--i)", "syntax at 3"),
        ("(?i:", "syntax at 0"), ("(?x)( ?:a)", "ok"), ("(?x)( a)", "ok"), ("(?<a", "syntax at 4"), ("(?<", "syntax at 3"),
        ("(?P<", "syntax at 4"), ("(?<a-", "syntax at 4"), ("(?<a²>x)", "ok"), ("(?<\u0663x>x)", "syntax at 3"),
        ("(?<a\u0301>x)", "syntax at 4"), ("(?<a.b[c]>x)", "ok"), ("(?<_1>x)", "ok"), ("\\x", "syntax at 2"), ("\\x{}", "syntax at 2"),
        ("\\x{D800}", "syntax at 3"), ("\\x{ 41 }", "syntax at 3"), ("\\x{000000041}", "ok"), ("\\x{FFFFFFFFF}", "syntax at 3"),
        ("(?x)\\x4 1", "ok"), ("\\é", "syntax at 0"), ("\\ ", "ok"), ("\\-", "ok"), ("\\b{end}", "ok"), ("\\b{start-half}", "ok"),
        ("\\b{end-half}", "ok"), ("\\b{foo}", "syntax at 3"), ("\\b{", "syntax at 0"), ("\\b{start", "syntax at 2"),
        ("\\B{start}", "syntax at 3"), ("\\b{2}", "ok"), ("(?x)\\b{ start }", "ok"), ("[\\<]", "syntax at 1"), ("[\\b]", "syntax at 1"),
        ("[\\b{start}]", "syntax at 1"), ("[a-\\d]", "syntax at 3"), ("[\\d-\\w]", "syntax at 1"), ("[--a]", "ok"), ("[]-a]", "ok"),
        ("[&&a]", "ok"), ("[a&&]", "ok"), ("[^-]", "ok"), ("[a-[]", "syntax at 1"), ("[[a]", "syntax at 0"), ("[a[]]", "syntax at 0"),
        ("[a-]b]", "ok"), ("(?x)[a - z]", "ok"), ("(?x)[z - a]", "syntax at 5"), ("(?x)[\\d - z]", "syntax at 5"),
        ("(?x)[a-#c\nz]", "ok"), ("(?x)[ ^a]", "ok"), ("[[:^digit:]]", "ok"), ("[:alpha:]", "ok"), ("((((a", "syntax at 3"),
        ("a))", "syntax at 1"), ("(a|b", "syntax at 0"), ("a|b)", "syntax at 3"), ("(?i)a(", "syntax at 5"), ("[a&&[b", "syntax at 4"),
        (")", "syntax at 0"),
        ("\\pL)", "syntax at 3"), // the first error of the pattern decides, as the parse reads it
        ("a)\\pL", "syntax at 1"),
        ("(?R)a)", "syntax at 5"),
        ("a)(?R)", "syntax at 1"),
        // the levels of Rust's `NestLimiter`, at most 250, each counted after the whole pattern was read, at the start of the node past it
        (Repeat("(", 250) + "a" + Repeat(")", 250), "ok"), (Repeat("(", 251) + "a" + Repeat(")", 251), "syntax at 250"),
        ("a" + Repeat("(", 249) + "a" + Repeat(")", 249), "ok"), ("a" + Repeat("(", 250) + "a" + Repeat(")", 250), "syntax at 250"),
        ("x" + Repeat("(x", 124) + "|y" + Repeat(")", 124), "ok"), ("x" + Repeat("(x", 125) + Repeat(")", 125) + "|y", "syntax at 249"),
        ("a" + Repeat("*", 250), "ok"), ("a" + Repeat("*", 251), "syntax at 0"),
        (Repeat("(?:", 250) + "a" + Repeat(")", 250), "ok"), (Repeat("(?:", 251) + "a" + Repeat(")", 251), "syntax at 750"),
        (Repeat("[", 250) + "a" + Repeat("]", 250), "ok"), (Repeat("[", 251) + "a" + Repeat("]", 251), "syntax at 250"),
        ("[" + Repeat("a&&", 249) + "b]", "ok"), ("[" + Repeat("a&&", 250) + "b]", "syntax at 1"),
        // an error the parse finds after the levels is the pattern's error: no level is counted before the whole pattern was read
        (Repeat("(", 251) + "a" + Repeat(")", 250), "syntax at 0"), (Repeat("(", 251) + "a" + Repeat(")", 251) + "\\", "syntax at 503"),
    ];

    private static string Repeat(string s, int count) => string.Concat(Enumerable.Repeat(s, count));

    /// <summary>The characters of the syntax, one of which is put into a generated pattern.</summary>
    private const string Syntax = "()[]{}*+?\\|^$.-,:<>";

    /// <summary>The largest count of one character under the bound of the automaton (G2), and the next.</summary>
    private static readonly string[] Bound = ["a{655357}", "a{655358}"];

    /// <summary>
    /// G3: the checker's copy of the parse and the count, and the standard library's <c>Regex.New</c> when the program runs, give each
    /// written pattern the reading written beside it, and every generated pattern the same reading as each other: the error's kind and
    /// byte, or a pattern that builds. The generated patterns hold the standard library's parse to the checker's and to no reading
    /// of Rust's crate; only the written rows hold both to readings asked of the crate. The generated patterns all build, and each of them with a character of the syntax put in at a
    /// place mostly does not.
    /// </summary>
    [Fact]
    public void The_checkers_reading_of_a_pattern_is_what_regex_new_gives_when_the_program_runs()
    {
        var generator = new Generator(Seed);
        var random = new Random(Seed + 1);
        foreach (var (p, reading) in Written)
        {
            Assert.True(Read(p) == reading, $"`{p}`: written `{reading}`, the checker reads `{Read(p)}`");
        }

        var patterns = Written.Select(w => w.Pattern).ToList();
        for (var i = 0; i < 150; i++)
        {
            var p = generator.Pattern();
            patterns.Add(p);
            var at = random.Next(p.Length + 1);
            patterns.Add(p[..at] + Syntax[random.Next(Syntax.Length)] + p[at..]);
        }

        Assert.DoesNotContain(patterns, p => p.Contains('"', StringComparison.Ordinal));
        var expected = Written.Select(w => w.Reading).Concat(patterns.Skip(Written.Length).Select(Read)).ToList();
        Assert.Contains(expected, e => e.StartsWith("syntax at ", StringComparison.Ordinal));
        Assert.Contains(expected, e => e.StartsWith("unsupported at ", StringComparison.Ordinal));
        Assert.Contains(expected, e => e.StartsWith("too big at ", StringComparison.Ordinal));
        Assert.True(expected.Count(e => e == "ok") > 150, "the generated patterns build");

        // the bound of the automaton (G2): the largest count of one character under it builds, the next is too big
        Assert.Equal(["ok", "too big at 0"], Bound.Select(Read));

        var program = new StringBuilder("patterns = [\n");
        foreach (var p in patterns)
        {
            program.Append("    \"").Append(Escaped(p)).Append("\",\n");
        }

        program.Append("]\nfor p in patterns {\n    match Regex.New(p) {\n        Regex re => print(\"ok\")\n        RegexError e => print(e)\n    }\n}\n");
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, ""), (ListTests.Fenced, "-fenced") })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", program.ToString()), [], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-parse" + suffix));
            Assert.Equal((0, ""), (code, error));
            Assert.Equal(expected.Count, output.Count);
            for (var i = 0; i < expected.Count; i++)
            {
                Assert.True(expected[i] == output[i], $"`{patterns[i]}`: the checker reads `{expected[i]}`, the program gives `{output[i]}`");
            }
        }
    }

    /// <summary>
    /// G2, G4: the matches of each engine, <c>Matches</c>, <c>Match</c> and <c>IsMatch</c>, each match's position, its length and
    /// every group's, are .NET's for the same pattern and text, walked as Rust's <c>find_iter</c> walks them, over 300 generated
    /// patterns and 12 texts each. The generator writes no named group, which .NET numbers after the others, no repetition of what
    /// can match nothing, where backtracking engines stop a loop early, and no line end in a text, where .NET's <c>$</c> matches before
    /// one.
    /// </summary>
    [Fact]
    public void Both_engines_find_the_matches_and_groups_a_leftmost_first_engine_finds()
    {
        var generator = new Generator(Seed + 2);
        var random = new Random(Seed + 3);
        var patterns = new List<(string Pattern, int Groups)>();
        for (var i = 0; i < 300; i++)
        {
            var p = generator.Pattern();
            Assert.Null(RegexPattern.Check(p));
            patterns.Add((p, generator.Groups));
        }

        string[] fixedTexts = ["", "a", "ab", "abcabc", "AB ab", "1a 2b"];
        var texts = fixedTexts.Concat(Enumerable.Range(0, 6).Select(_ => new string(Enumerable.Range(0, random.Next(9)).Select(_ => "abcAB1 "[random.Next(7)]).ToArray()))).ToList();
        var expected = new List<string>();
        foreach (var (p, groups) in patterns)
        {
            var dotnet = new Regex(p, RegexOptions.CultureInvariant);
            var lines = texts.Select(t => Walked(dotnet, groups, t)).ToList();
            expected.AddRange(lines); // the linear engine
            expected.AddRange(lines); // the backtracking engine
        }

        Assert.True(expected.Count(e => e.EndsWith("@-", StringComparison.Ordinal)) > 100, "texts no pattern matches");
        Assert.True(expected.Count(e => e.Contains(";-", StringComparison.Ordinal)) > 20, "groups that take no part");
        Assert.True(expected.Count(e => e.Contains(",0", StringComparison.Ordinal)) > 20, "empty matches");
        HoldToNet(patterns, texts, expected, "[false, true]", "regex-matches", 2);
    }

    /// <summary>
    /// G2: the backtracking engine's own constructs, a backreference by number and by name, the four look-arounds, a look-behind of
    /// any length among them, and the atomic group, match as .NET's do, held to .NET over written rows and 300 generated patterns of
    /// them, 19 texts each: a backreference of a group that took no part fails, one inside its own group reads the group's last text
    /// (<c>(a|b\1)+</c> matches <c>aba</c>), a positive look-around keeps its groups, and nothing backtracks into an atomic group.
    /// A look-behind reads its content from right to left, as .NET's does: a sequence last first, a repetition taken toward the
    /// text's start with its greed or laziness, an alternation in its order, a backreference ending at the position, a look-ahead
    /// inside it forward again and an atomic group in the direction it stands in, so that <c>(?&lt;=(a+))b</c> over <c>aaab</c>
    /// gives group 1 <c>aaa</c> from 0 and <c>(?&lt;=\1(a))b</c> matches <c>aab</c>; the match itself follows that reading, so that
    /// <c>(?&lt;=(?&gt;a+)a)b</c> matches <c>aaab</c> and <c>(?&lt;=(a+))b\1</c> matches <c>baaa</c> in <c>aaabaaa</c>; written
    /// rows and generated ones put groups inside it. The generator puts no repetition of what can match nothing. Under
    /// <c>(?i)</c> a backreference compares by the simple case folding, the flag in force at the backreference deciding
    /// (<c>(a)(?i)\1</c> matches <c>aA</c>, <c>(?i)(a)(?-i)\1</c> does not), and an empty look-behind holds at its position
    /// (<c>(?&lt;=)b</c>), as .NET's do; <c>k</c> and the Kelvin sign are one, a row with its own expectation, since .NET
    /// counts positions in UTF-16 units, and so is <c>(a*)*</c> on <c>aa</c>, where the loop that comes back with no character read
    /// gives group 1 as <c>aa</c> and .NET's last empty iteration leaves it empty (G2), inside a look-behind too, where
    /// <c>(?&lt;=(a*)*)b</c> on <c>aab</c> gives group 1 as <c>aa</c> from 0 and .NET's is empty.
    /// </summary>
    [Fact]
    public void The_backtracking_engine_reads_backreferences_look_arounds_and_atomic_groups_as_net_does()
    {
        string[] written =
        [
            @"(\w+) \1", @"\d+(?= kg)", @"(a|b\1)+", @"(?<=a+)b", @"(?<!a)b", @"(?>a+)b", @"(?>a|ab)c", @"(?=(a+))a*b\1",
            @"(?i)(a)\1", @"\2(a)(b)", @"(a)|\1b", @"(?!a)\w", @"(?<n>a)\k<n>", @"(?<=\b)a(?!a)", @"(?<=ab|b)a", @"a(?=b(?=c))",
            @"(a)(?i)\1", @"(?i)(a)(?-i)\1", @"(?<=)b", @"(?<=a*)b",
            @"(?<=(a+))b", @"(?<=(a+?))b", @"(?<=(a*)(a*))b", @"(?<=(a|aa))b", @"(?<=(a)\1)b", @"(?<=\1(a))b", @"(?<=(?i)\1(a))b",
            @"(?<=(?=(a))a)b", @"(?<=(?<=(a))b)c", @"(?<=(?>a+))b", @"(?<=(ab|a)+)c", @"(?<=^(a+))b", @"(?<=(\w+) )x",
            @"(?<=(?>(a+)))b", @"(?<=(?>(a+))a)b", @"(?<=(?>a+)a)b", @"(?<=(a+))b\1", @"(?<=(?>a|ab)c)",
        ];
        string[] atoms = ["a", "b", "[ab]", "(a|b)", "(a+)", "(b*)", @"\1", @"\2", "(?=a)", "(?!b)", "(?<=a)", "(?<!b)", "(?<=a+b?)",
            "(?>a+)", "(?>a|ab)", "a*", "b+?", "(?:ab|a)+", "(a|b)+", "(?=(ab))", "(?!(a))", "(?<=(a+))", "(?<=(a|ab)b?)",
            "(?<!(b))"];
        var random = new Random(Seed + 7);
        var patterns = written.Select(p => (p, Groups(p))).ToList();
        while (patterns.Count < written.Length + 300)
        {
            var p = string.Concat(Enumerable.Range(0, random.Next(1, 5)).Select(_ => atoms[random.Next(atoms.Length)]));
            var groups = Groups(p);
            if ((p.Contains(@"\1", StringComparison.Ordinal) && groups < 1) || (p.Contains(@"\2", StringComparison.Ordinal) && groups < 2))
            {
                continue; // a backreference to a group the pattern does not have is `Syntax` here and refused by .NET
            }

            patterns.Add((p, groups));
        }

        Assert.All(patterns, p => Assert.Null(RegexPattern.Check(p.Item1, backtracking: true)));
        Assert.All(patterns.Take(written.Length), p => Assert.NotNull(RegexPattern.Check(p.Item1))); // the linear engine takes none of the written ones
        string[] fixedTexts = ["", "a", "ab", "aba", "aab b", "say hello hello there", "5 m, 12 kg", "aA", "abab", "abc", "aaab", "Aab", "abac",
            "hi there x", "aaabaaa"];
        var texts = fixedTexts.Concat(Enumerable.Range(0, 4).Select(_ => new string(Enumerable.Range(0, random.Next(8)).Select(_ => "aab "[random.Next(4)]).ToArray()))).ToList();
        var expected = new List<string>();
        foreach (var (p, groups) in patterns)
        {
            var dotnet = new Regex(p, RegexOptions.CultureInvariant);
            expected.AddRange(texts.Select(t => Walked(dotnet, groups, t)));
        }

        Assert.True(expected.Count(e => !e.EndsWith("@-", StringComparison.Ordinal)) > 500, "texts a pattern matches");
        Assert.True(expected.Count(e => e.Contains(";-", StringComparison.Ordinal)) > 50, "groups that take no part");
        HoldToNet(patterns, texts, expected, "[true]", "regex-backtracking", 1);

        var folded = Builder.Compile(SourceText.FromString("program.kz", """
            re = Regex.New(r"(?i)(k)\1", backtracking: true) // a literal pattern: a `Regex`, checked by the compiler
            for t in ["akKELVIN", "KKELVINk", "kx"] {
                found = re.Match(t)
                if found != null {
                    print("{found.Index},{found.Length}")
                } else {
                    print("-")
                }
            }

            for loop in [Regex.New(r"(a*)*"), Regex.New(r"(a*)*", backtracking: true)] {
                m = loop.Match("aa")
                if m != null {
                    g = m.Group(1)
                    if g != null {
                        print("{m.Index},{m.Length},{g.Index},{g.Length}")
                    }
                }
            }

            behind = Regex.New(r"(?<=(a*)*)b", backtracking: true)
            after = behind.Match("aab")
            if after != null {
                h = after.Group(1)
                if h != null {
                    print("{after.Index},{after.Length},{h.Index},{h.Length}")
                }
            }

            """.Replace("KELVIN", "\u212A", StringComparison.Ordinal)), [], toolchain.Runtime, testBuild: true); // U+212A
        Assert.True(folded.Program is not null, string.Join("; ", folded.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(folded.Program, "regex-backtracking-fold"));
        Assert.Equal((0, ""), (code, error));
        // the Kelvin sign is three bytes, `K` and `k` one each; then `(a*)*` on `aa`, whose group 1 is `aa` on both engines, where
        // .NET's last iteration reads no character and leaves it empty at 2; then the same loop inside a look-behind, `(?<=(a*)*)b`
        // on `aab`, whose group 1 is `aa` from 0, where .NET's is empty
        Assert.Equal(["1,4", "0,4", "-", "0,2,0,2", "0,2,0,2", "2,1,0,2"], output);
        var empty = new Regex("(a*)*").Match("aa").Groups[1];
        Assert.Equal((true, 2, 0), (empty.Success, empty.Index, empty.Length));
        var behindNet = new Regex("(?<=(a*)*)b").Match("aab");
        Assert.Equal((true, 2, true, 0), (behindNet.Success, behindNet.Index, behindNet.Groups[1].Success, behindNet.Groups[1].Length));
    }

    /// <summary>
    /// G2, G3: the errors only the backtracking engine's parse gives, each with its kind and byte, in the checker's parse and in the
    /// standard library's at run time: a backreference to a group the pattern does not have, by number or by name, is <c>Syntax</c>
    /// at its <c>\</c>, and before a construct the parse refuses, where the parse read no such group before it stopped
    /// (<c>\9(</c>, <c>\2[\1]</c>, and <c>\2(a)\q(b)</c>, whose group 2 stands after the <c>\q</c>), also where that construct is
    /// a group the pattern's end leaves open before the backreference (<c>(\9</c>, <c>(a\3</c>, <c>(a)(\3</c> and <c>(a\2</c>, which
    /// .NET 10 reports at the backreference), while the parse's own error stands where the group was read (<c>\1(a</c>) or the
    /// backreference comes after it (<c>a)\2</c>); one inside a class is
    /// <c>Unsupported</c> at its <c>\</c>; <c>\k</c> without its <c>&lt;name&gt;</c> is <c>Syntax</c>; and a number reads every
    /// digit after the <c>\</c>, <c>\0</c> <c>Unsupported</c> as on the linear engine. Patterns that build are the positive control.
    /// </summary>
    [Fact]
    public void The_backtracking_engine_refuses_a_reference_to_no_group_at_its_backslash()
    {
        (string Pattern, string Reading)[] rows =
        [
            (@"\2(a)", "syntax at 0"), (@"\k<b>(?<a>x)", "syntax at 0"), (@"a\10(b)", "syntax at 1"), (@"\2(a", "syntax at 0"),
            (@"\9(", "syntax at 0"), (@"\2[\1]", "syntax at 0"), (@"\2(a)\q(b)", "syntax at 0"), (@"\1(a", "syntax at 2"),
            (@"a)\2", "syntax at 1"), (@"(\9", "syntax at 1"), (@"(a\3", "syntax at 2"), (@"(a)(\3", "syntax at 4"), (@"(a\2", "syntax at 2"),
            (@"[\1]", "unsupported at 1"), (@"(a)[^\1]", "unsupported at 5"), (@"\k", "syntax at 0"), (@"\ka", "syntax at 0"),
            (@"(a\1", "syntax at 0"), (@"\8\9(", "syntax at 0"),
            (@"(a)\0", "unsupported at 3"), (@"(a)\1", "ok"), (@"(?<n>a)\k<n>", "ok"), (@"\1(a)", "ok"),
        ];
        Assert.All(rows, r => Assert.Equal(r.Reading, RegexPattern.Check(r.Pattern, backtracking: true) is { } f ? RegexPattern.Words(f.Kind, f.At) : "ok"));
        var program = new StringBuilder("patterns = [\n");
        foreach (var (p, _) in rows)
        {
            program.Append("    \"").Append(Escaped(p)).Append("\",\n");
        }

        program.Append("]\nfor p in patterns {\n    match Regex.New(p, backtracking: true) {\n        Regex re => print(\"ok\")\n"
            + "        RegexError e => print(e)\n    }\n}\n");
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program.ToString()), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-backtracking-errors"));
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(rows.Select(r => r.Reading), output);
    }

    /// <summary> G4 and the default of question 1: the classes of <c>\p</c> are in a program whose patterns can need them, one made
    /// when the program runs or a literal that holds <c>\p</c> or <c>\P</c>, and the table of a program whose patterns are all
    /// literals without them counts none of them; a program carries one table, whichever its patterns are, and a program that runs a
    /// <c>\p</c> reads them.
    /// </summary>
    [Fact]
    public void The_classes_of_p_are_carried_by_a_program_whose_patterns_can_need_them()
    {
        string Ir(string source)
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", source), [], toolchain.Runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            return compilation.Program.Ir;
        }

        var none = Ir("print(Regex.New(\"a+\").IsMatch(\"a\"))\n");
        Assert.DoesNotContain("regex.tables.p", none, StringComparison.Ordinal);
        Assert.Matches(@"@""regex\.tables"" = private unnamed_addr constant \[\d+ x i32\] \[(i32 \d+, ){6}i32 0, ", none);
        var literal = Ir("print(Regex.New(r\"\\p{Greek}\").IsMatch(\"a\"))\nprint(Regex.New(\"b\").IsMatch(\"b\"))\n");
        Assert.Matches(@"@""regex\.tables"" = private unnamed_addr constant \[\d+ x i32\] \[(i32 \d+, ){6}i32 [1-9]\d*, ", literal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(literal, @"@""regex\.tables[^""]*"" ="));
        var made = Ir("s = \"a\"\nmatch Regex.New(s) {\n    Regex re => print(re.IsMatch(\"a\"))\n    RegexError e => print(e)\n}\nprint(Regex.New(\"b\").IsMatch(\"b\"))\n");
        Assert.Matches(@"@""regex\.tables"" = private unnamed_addr constant \[\d+ x i32\] \[(i32 \d+, ){6}i32 [1-9]\d*, ", made);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(made, @"@""regex\.tables[^""]*"" ="));
        var program = "s = r\"\\p{Greek}+\"\nmatch Regex.New(s) {\n    Regex re => print(re.Match(\"ab αβ\")?.Value)\n    RegexError e => print(e)\n}\n"
            + "print(Regex.New(r\"\\P{L}+\").Match(\"ab12\")?.Value)\n";
        var built = Builder.Compile(SourceText.FromString("program.kz", program), [], toolchain.Runtime, testBuild: true);
        Assert.True(built.Program is not null, string.Join("; ", built.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(built.Program, "regex-classes"));
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(["αβ", "12"], output);
    }

    /// <summary>The groups of a pattern the tests generate: its <c>(</c>s that open no <c>(?</c>.</summary>
    private static int Groups(string pattern) => Enumerable.Range(0, pattern.Length)
        .Count(i => pattern[i] == '(' && (i == 0 || pattern[i - 1] != '\\') && (i + 1 >= pattern.Length || pattern[i + 1] != '?'))
        + pattern.Split("(?<n>").Length - 1;

    /// <summary>
    /// The rows, a pattern's texts on each engine, that a fenced program of <see cref="HoldToNet"/> holds at most. The fence maps each
    /// block a program makes and gives it back at its free, and a search makes many: the backtracking engine's 6422 rows in one program
    /// made 818441 blocks, 1.8 percent of them for the lines it prints, and ran 4.7 s under the fence and 0.13 s without it alone, and
    /// up to 7.9 s while the whole suite ran, in the dev container on 2026-11-19; in the `gates` job it met the 30 s of a program's run
    /// (runs 43260266243, 43624514303 and 43634665720). Its time grows with its blocks alone, its two halves 2.3 s and 2.4 s, so a
    /// fenced program of 1500 rows makes about a quarter of the blocks of the one that met the limit.
    /// </summary>
    private const int FencedRows = 1500;

    /// <summary>
    /// A program that runs every pattern on each engine <paramref name="engines"/> names, a Kurz list of the flag's values, and
    /// prints for each text the line <see cref="Walked"/> writes of .NET's matches, held to <paramref name="expected"/> under both
    /// runtimes, the fenced one among them, whose run takes the patterns in programs of at most <see cref="FencedRows"/> rows.
    /// </summary>
    private void HoldToNet(List<(string Pattern, int Groups)> patterns, List<string> texts, List<string> expected, string engines, string name, int perPattern)
    {
        var program = Matching(patterns, texts, engines);
        var size = Math.Max(1, FencedRows / (texts.Count * perPattern)); // the patterns of a fenced program
        foreach (var (runtime, suffix, each) in new[] { (toolchain.Runtime, "", patterns.Count), (ListTests.Fenced, "-fenced", size) })
        {
            var output = new List<string>();
            for (var start = 0; start < patterns.Count; start += each)
            {
                output.AddRange(Matched(program, start, Math.Min(start + each, patterns.Count), runtime, $"{name}{suffix}-{start / each}"));
            }

            Assert.Equal(expected.Count, output.Count);
            for (var i = 0; i < expected.Count; i++)
            {
                var (p, _) = patterns[i / (texts.Count * perPattern)];
                Assert.True(expected[i] == output[i], $"`{p}` on `{texts[i % texts.Count]}`: .NET finds `{expected[i]}`, the program `{output[i]}`");
            }
        }
    }

    /// <summary>The lines the program <paramref name="program"/> of <see cref="Matching"/> prints for the patterns from <paramref name="start"/> up to <paramref name="end"/>.</summary>
    private IReadOnlyList<string> Matched(string program, int start, int end, CheckedRuntime runtime, string name)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", $"from = {start}\nto = {end}\n{program}"), [], runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, lines, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        Assert.True(code == 0 && error.Length == 0, $"`{name}` from pattern {start}: exit {code}, error `{error}`");
        return lines;
    }

    /// <summary>The program of <see cref="HoldToNet"/> behind the two numbers of the patterns it takes.</summary>
    private static string Matching(List<(string Pattern, int Groups)> patterns, List<string> texts, string engines)
    {
        var program = new StringBuilder("patterns = [\n");
        foreach (var (p, _) in patterns)
        {
            program.Append("    \"").Append(Escaped(p)).Append("\",\n");
        }

        program.Append("]\ngroups = [").Append(string.Join(", ", patterns.Select(p => p.Groups))).Append("]\ntexts = [\n");
        foreach (var t in texts)
        {
            program.Append("    \"").Append(Escaped(t)).Append("\",\n");
        }

        program.Append("]\nengines = ").Append(engines).Append("""

            for k in from..<to {
                for engine in engines {
                match Regex.New(patterns[k], backtracking: engine) {
                    Regex re => {
                        for t in texts {
                            mut line = ""
                            for m in re.Matches(t) {
                                line = "{line}[{m.Index},{m.Length}"
                                for g in 0..<groups[k] {
                                    found = m.Group(g + 1)
                                    if found != null {
                                        line = "{line};{found.Index},{found.Length}"
                                    } else {
                                        line = "{line};-"
                                    }
                                }

                                line = "{line}]"
                            }

                            first = re.Match(t)
                            if first != null {
                                print("{line}{re.IsMatch(t)}@{first.Index}")
                            } else {
                                print("{line}{re.IsMatch(t)}@-")
                            }
                        }
                    }
                    RegexError e => print(e)
                }
                }
            }

            """);
        return program.ToString();
    }

    // the changes of the standard library that turn a part of a search off, or make it small (issue K1357)
    private static readonly (string Path, string Old, string New) NoTries =
        ("std/std.kz", "        if backtracking || firsts.Count > 64 || names.Count > 32 || count > 4096 {\n", "        if count > 0 {\n");

    private static readonly (string Path, string Old, string New) NoDfa =
        ("std/std.kz", "        if 2 * (4 * (width + states) + 32) + 8 * states > 2097152 {\n", "        if states > 0 {\n");

    private static readonly (string Path, string Old, string New) ShortWindow =
        ("std/std.kz", "        words = (n - at) / 64 + 1 < 512 / rows ? (n - at) / 64 + 1 : 512 / rows\n", "        words = 1\n");

    private static readonly (string Path, string Old, string New) OneStart =
        ("std/std.kz", "                if tries >= most && n - at > 512 {\n", "                if tries >= 1 && most < 100 {\n");

    private static readonly (string Path, string Old, string New) LoopsApart =
        ("std/std.kz", "=> (ops[body] == 1 || ops[body] == 2) && Past(body + 1) == split\n", "=> body + split < 0\n");

    /// <summary>
    /// G2 (issue K1357): each way a search can take finds the same matches and groups: the Pike VM alone, the lazy DFA before it, and
    /// the tries before both, these with a window of 64 positions, which longer ways leave, with one start before the DFA is asked, and
    /// with every loop as the states it is built of. 300 generated patterns run over 13 texts by the standard library as it is and
    /// with a change for each; the Pike VM's lines for the texts of up to 8 characters are .NET's, whose engine takes time exponential
    /// in a longer one for some of the patterns.
    /// </summary>
    [Fact]
    public void The_tries_the_lazy_dfa_and_the_pike_vm_find_the_same_matches()
    {
        var generator = new Generator(Seed + 12);
        var random = new Random(Seed + 13);
        var patterns = new List<(string Pattern, int Groups)>();
        for (var i = 0; i < 300; i++)
        {
            patterns.Add((generator.Pattern(), generator.Groups));
        }

        string[] pieces = ["a", "b", "c", "A", "B", "1", " ", "ab", "aaaa", "bcbc", "é", "日"];
        string Text(int count, int most) => string.Concat(Enumerable.Range(0, count).Select(_ => pieces[random.Next(most)]));
        var texts = new List<string> { "", "ab", Text(3, 7), Text(5, 7), Text(8, 7), Text(8, 7) };
        var shorter = texts.Count;
        texts.AddRange([Text(30, 9), Text(60, 12), Text(100, 10), Text(200, 12), new string('a', 90), Text(700, 9), Text(700, 12)]);
        var program = Matching(patterns, texts, "[false]");
        var pike = Matched(program, 0, patterns.Count, ListTests.Edited(NoTries, NoDfa), "regex-pike");
        Assert.Equal(patterns.Count * texts.Count, pike.Count);
        for (var i = 0; i < pike.Count; i++)
        {
            var (p, groups) = patterns[i / texts.Count];
            if (i % texts.Count < shorter)
            {
                Assert.Equal(Walked(new Regex(p, RegexOptions.CultureInvariant), groups, texts[i % texts.Count]), pike[i]);
            }
        }

        foreach (var (name, runtime) in new[] { ("regex-tries", toolchain.Runtime), ("regex-dfa", ListTests.Edited(NoTries)), ("regex-window", ListTests.Edited(ShortWindow)),
            ("regex-window-pike", ListTests.Edited(ShortWindow, NoDfa)), ("regex-one-start", ListTests.Edited(OneStart)), ("regex-loops-apart", ListTests.Edited(LoopsApart)) })
        {
            var lines = Matched(program, 0, patterns.Count, runtime, name);
            Assert.Equal(pike.Count, lines.Count);
            for (var i = 0; i < pike.Count; i++)
            {
                Assert.True(pike[i] == lines[i], $"{name}, `{patterns[i / texts.Count].Pattern}` on `{texts[i % texts.Count]}`: the Pike VM finds `{pike[i]}`, the search `{lines[i]}`");
            }
        }
    }

    /// <summary>
    /// G2 (issue K1357): which part of a search answers, told by a standard library that writes the making of the lazy DFA's cache and of the
    /// Pike VM's lists to the error stream: the tries alone a short text and one whose match stands near its start, and a long one where no
    /// text stands that is part of every match, whether it starts one or not; the DFA too where 64 starts gave no match and more than 512
    /// bytes are left, and the tries again for the match it finds; and the Pike VM where a match is longer than the window of 32768
    /// positions, or where a pattern has more than 32 groups, for which nothing is tried.
    /// </summary>
    [Fact]
    public void The_tries_answer_a_search_before_the_lazy_dfa_and_the_pike_vm_are_made()
    {
        const string program = """
            string Times(string part, int count) {
                mut text = TextBuilder()
                for i in 0..<count {
                    text.Append(part)
                }

                return "{text}"
            }

            void Told(string name, Regex re, string text) {
                eprint(name)
                print("{re.Match(text)?.Index}")
            }

            words = Times("ab c ", 200)
            tail = "{words}aby"
            many = Times("a", 40000)
            Told("short", Regex.New(r"\w+=(\w+)\.txt"), "in a=notes.txt")
            Told("near", Regex.New("[ab]+[cd]"), "abc {words}")
            Told("inside", Regex.New("[ab]+x"), words)
            Told("first", Regex.New("xa+"), words)
            Told("late", Regex.New("[ab]+[xy]"), tail)
            Told("long", Regex.New("a([ab]*)[cd]"), "{many}d")
            Told("groups", Regex.New(Times("(a)", 32)) else { RegexError => Regex.New("b") }, Times("a", 40))

            """;
        var told = ListTests.Edited(
            ("std/std.kz", "    RegexDfa Lazy() {\n", "    RegexDfa Lazy() {\n        eprint(\"dfa\")\n"),
            ("std/std.kz", "        size.Add(0)\n        size.Add(0)\n", "        eprint(\"pike\")\n        size.Add(0)\n        size.Add(0)\n"));
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), [], told, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-told"));
        Assert.True(code == 0, $"exit code {code}: {error}");
        Assert.Equal(["3", "0", "null", "null", "1000", "0", "0"], output);
        string[] answered = ["short", "near", "inside", "first", "late", "dfa", "long", "dfa", "pike", "groups", "dfa", "pike"];
        Assert.Equal(answered, error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// G2 (issue K1357): the tries take time in proportion to the text, for patterns whose ways a backtracking engine walks a number of
    /// times exponential in it: each over 200 characters with no match and with one behind them, few enough that the block of a search
    /// holds every way put aside, all within the 30 s of a program's run. Without the notes, with <c>on = (held &amp; bit) == 0</c> as <c>on = true</c>, the program
    /// does not end in them (run by hand on 2026-12-31).
    /// </summary>
    [Fact]
    public void The_tries_take_time_in_proportion_to_the_text()
    {
        const string program = """
            mut some = TextBuilder()
            for i in 0..<200 {
                some.Append("a")
            }

            text = "{some}"
            ended = "{some}b"
            for p in ["(?:a|aa)*[bc]", "(?:(?:a*)*)*[bc]", "(?:a+)+[bc]", "a*a*a*a*[bc]", "(a+)+?[bc]", "a*?a*?[bc]", "(?:a|a)+(?:a|a)+[bc]"] {
                match Regex.New(p) {
                    Regex re => print("{re.IsMatch(text)} {re.Matches(text).Count} {re.Match(ended)?.Length}")
                    RegexError e => print(e)
                }
            }

            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program), [], ListTests.Edited(NoDfa), testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-linear"));
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(Enumerable.Repeat("false 0 201", 7), output);
    }

    /// <summary>
    /// G5: <c>Replace</c> reads its replacement as Rust's <c>replace_all</c> does, each row with the text Rust's reading gives: a number
    /// and a name after <c>$</c>, the longest run of letters, digits and <c>_</c>, a number written with a <c>0</c> or a <c>+</c> before
    /// it, as Rust's <c>usize</c> parse reads one, <c>${name}</c> ended at its brace, <c>$$</c>, and a <c>$</c> that names no group (at
    /// the end, before a byte of no name, before a <c>{</c> without its <c>}</c>), which is a <c>$</c>; a group that does not exist, of
    /// a number too large for any, of the empty name or of a name no group has, and one that did not take part, give no text. A
    /// replacement that empties the text, a text with no match and a text of two-byte characters are rows too. <c>Split</c> adds the
    /// groups that took part, in the order of their numbers, and splits at an empty match as <c>Matches</c> walks one (G4). The program
    /// runs a second time under the allocator that makes every block it frees inaccessible.
    /// </summary>
    [Fact]
    public void Replace_reads_the_replacement_as_rust_does_and_split_adds_the_groups_that_took_part()
    {
        const string Dates = @"(?<y>\d+)-(\d+)";
        (string Pattern, string Text, string Replacement, string Expected)[] replaced =
        [
            (Dates, "a 12-34 b", "$1", "a 12 b"),
            (Dates, "a 12-34 b", "$y", "a 12 b"),
            (Dates, "a 12-34 b", "${y}x", "a 12x b"),
            (Dates, "a 12-34 b", "$yx", "a  b"), // the longest run names `yx`, which no group has
            (Dates, "a 12-34 b", "$2$1", "a 3412 b"),
            (Dates, "a 12-34 b", "$0", "a 12-34 b"),
            (Dates, "a 12-34 b", "$01", "a 12 b"),
            (Dates, "a 12-34 b", "${01}", "a 12 b"),
            (Dates, "a 12-34 b", "${+1}", "a 12 b"),
            (Dates, "a 12-34 b", "${+}", "a  b"),
            (Dates, "a 12-34 b", "$3", "a  b"),
            (Dates, "a 12-34 b", "$99999999999999999999999", "a  b"),
            (Dates, "a 12-34 b", "${}", "a  b"),
            (Dates, "a 12-34 b", "${é}", "a  b"),
            (Dates, "a 12-34 b", "$$1", "a $1 b"),
            (Dates, "a 12-34 b", "$", "a $ b"),
            (Dates, "a 12-34 b", "x$", "a x$ b"),
            (Dates, "a 12-34 b", "$-", "a $- b"),
            (Dates, "a 12-34 b", "$+1", "a $+1 b"), // a `+` is no byte of a name after a bare `$`
            (Dates, "a 12-34 b", "$é", "a $é b"),
            (Dates, "a 12-34 b", "${y", "a ${y b"),
            (Dates, "a 12-34 b", "$y${", "a 12${ b"),
            ("(a)|(b)", "ab", "[$1|$2]", "[a|][|b]"),
            ("a", "banana", "", "bnn"),
            ("a+", "aaa", "", ""),
            ("z", "abc", "$1", "abc"),
            ("é", "aéb", "ü", "aüb"),
            ("x*", "axb", "-", "-a-b-"),
        ];
        (string Pattern, string Text, string Expected)[] split =
        [
            ("(a)|(b)", "xaybz", "[x, a, y, b, z]"),
            ("(?<s>[a-z])(=)", "1a=2b=3", "[1, a, =, 2, b, =, 3]"),
            ("", "ab", "[, a, b, ]"),
            ("é", "aéb", "[a, b]"),
            ("x", "abc", "[abc]"),
        ];
        var program = new StringBuilder();
        var expected = new List<string>();
        for (var i = 0; i < replaced.Length; i++)
        {
            var (pattern, text, replacement, result) = replaced[i];
            program.Append($"v{i} = Regex.New(r\"{pattern}\").Replace(r\"{text}\", r\"{replacement}\")\nprint(\"<{{v{i}}}>\")\n");
            expected.Add($"<{result}>");
        }

        for (var i = 0; i < split.Length; i++)
        {
            var (pattern, text, result) = split[i];
            program.Append($"s{i} = Regex.New(r\"{pattern}\").Split(r\"{text}\")\nprint(s{i})\n");
            expected.Add(result);
        }

        program.Append("print(Regex.New(\"x\").Split(\"\").Count)\n");
        expected.Add("1");
        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, ""), (ListTests.Fenced, "-fenced") })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", program.ToString()), [], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-replace" + suffix));
            Assert.Equal((0, ""), (code, error));
            Assert.Equal(expected, output);
        }
    }

    /// <summary>
    /// G4: the constructs .NET does not read as Rust does, each row with the matches Rust's <c>regex</c> 1.13 gives, written by hand as
    /// it writes them, each match's start and end: the start and the end of a word, <c>\b{start}</c> and <c>\&lt;</c>, <c>\b{end}</c>
    /// and <c>\&gt;</c>, and the halves <c>\b{start-half}</c> and <c>\b{end-half}</c>, of Unicode's word characters; a class's
    /// <c>-</c> right after its <c>[</c> and its <c>]</c> first, each a character and no range; each side of <c>&amp;&amp;</c>,
    /// <c>--</c> and <c>~~</c> folded under <c>(?i)</c> before the operation, as Rust's translator folds them; an ASCII class folded
    /// under <c>(?i)</c> before it is negated, so that <c>[:^lower:]</c> takes no letter of either case; a range with white space
    /// around its <c>-</c> under <c>(?x)</c>; a counted repetition with white space inside its braces; and a repetition of what matches
    /// no character, taken at most once; under <c>(?mR)</c> a line's start and end at <c>\r</c>, <c>\n</c> and <c>\r\n</c>, and
    /// under <c>(?R)</c> a <c>.</c> that takes neither; under <c>(?-u)</c> ASCII's <c>\w</c>, <c>\d</c>, <c>\s</c>, word
    /// boundaries and folding, and a character above ASCII matched as its UTF-8; and the classes of <c>\p</c> and <c>\P</c>, folded
    /// under <c>(?i)</c> before <c>\P</c> or <c>!=</c> negates one, so that <c>(?i)\P{Lu}</c> takes no letter of either case where
    /// <c>\P{Lu}</c> takes the lower one, on both engines.
    /// </summary>
    [Fact]
    public void The_constructs_net_reads_otherwise_match_as_rust_matches_them()
    {
        (string Pattern, string Text, string Matches)[] rows =
        [
            (@"\b{start}\w", "ab cd", "0-1 3-4"),
            (@"\w\b{end}", "ab cd", "1-2 4-5"),
            (@"\<\w+", "ab cd", "0-2 3-5"),
            (@"\w+\>", "ab cd", "0-2 3-5"),
            (@"\b{start-half}x", "x ax xx", "0-1 5-6"),
            (@"x\b{end-half}", "x xa xx", "0-1 6-7"),
            (@"\b{start-half}", "a b", "0-0 2-2"),
            (@"\b{end-half}", "a b", "1-1 3-3"),
            ("é\\b{end}", "é é1", "0-2"),
            (@"(?x)\b{ end }a", "a", ""),
            ("[--a]+", "-a--b", "0-4"),
            ("[]-a]+", "]-a^b", "0-3"),
            ("[-a-c]+", "-b-d", "0-3"),
            ("(?i)[a&&A]", "aA", "0-1 1-2"),
            ("(?i)[k--K]", "kK\u212a", ""),
            ("(?i)[a~~A]+", "aAb", ""),
            ("(?i)[^a&&A]", "aAb", "2-3"),
            ("(?i)[[a]&&[A]]", "aA", "0-1 1-2"),
            ("(?i)[[:^lower:]]", "A]&K&", "1-2 2-3 4-5"),
            ("(?i)[^[:^lower:]]+", "aB1\u212a-", "0-2 3-6"),
            ("(?x)[a - c]+", "a-b c d", "0-1 2-3 4-5"),
            ("a{ 2 }", "aaa", "0-2"),
            ("(?:){5}", "ab", "0-0 1-1 2-2"),
            (@"\b{3}a", "a ba", "0-1"),
            ("(?mR)^b", "a\r\nb", "3-4"),
            ("(?mR)a$", "a\r\nb", "0-1"),
            ("(?mR)^$", "\r\n", "0-0 2-2"),
            ("(?mR)^", "a\rb\r\n\nc", "0-0 2-2 5-5 6-6"),
            ("(?mR)$", "a\rb\r\n\nc", "1-1 3-3 5-5 7-7"),
            ("(?R).", "x\r\n", "0-1"),
            ("(?R)(?s).", "\r", "0-1"),
            (@"(?-u)\w+", "éa_1", "2-5"),
            (@"(?-u)\s+", "a\u00a0 \tb", "3-5"),
            (@"(?-u)\d+", "\u066312", "2-4"),
            ("(?i-u)k", "K\u212ak", "0-1 4-5"),
            ("(?i-u)é", "É", ""),
            (@"(?-u:(?:\b))a", "éa", "2-3"),
            (@"(?-u)\b", "éa é", "2-2 3-3"),
            (@"(?-u)\B", "é", "0-0 2-2"),
            (@"(?-u)\b{start}\w", "éab", "2-3"),
            (@"\p{Greek}+", "abc αβγ", "4-10"),
            (@"\PL+", "ab12cd", "2-4"),
            (@"(?i)\p{Lu}", "aB", "0-1 1-2"),
            (@"(?i)\P{Lu}", "aB1", "2-3"),
            (@"\p{gc!=L}", "a1", "1-2"),
            (@"\P{gc!=L}", "a1", "0-1"),
            (@"[^\p{L}]", "a1", "1-2"),
            (@"\p{sc=Han}+", "x漢字y", "1-7"),
            (@"[\p{L}&&\p{Greek}]+", "aαb", "1-3"),
            (@"\p{N}+", "x٣4ⅷ", "1-7"),
            (@"\p{age=1.1}", "a€", "0-1"),
            (@"\p{age=2.1}", "€", "0-3"),
            (@"\p{Any}", "é", "0-2"),
            (@"\p{ASCII}+", "aé", "0-1"),
            (@"\pZ", "a b", "1-2"),
            (@"\p{scx=Hira}+", "ア゛ー", "3-9"),
            (@"\p{wb=Numeric}+", "a12", "1-3"),
            ("(?i)[\\p{Ll}]", "Kk\u212A", "0-1 1-2 2-5"),
            (@"\p{Lt}", "ǅ", "0-2"),
            (@"(?i)\P{Lu}", "aB1", "2-3"), (@"(?i)\p{gc!=Lu}", "aB1", "2-3"), (@"\P{Lu}", "aB1", "0-1 2-3"),
        ];
        // the rows of the classes of \p once more on the backtracking engine, which reads the same classes (issue
        // K176)
        var classes = rows.Where(r => r.Pattern.Contains("\\p", StringComparison.Ordinal) || r.Pattern.Contains("\\P", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(classes);
        var runs = rows.Select(r => (r, "")).Concat(classes.Select(r => (r, ", backtracking: true"))).ToArray();
        var program = new StringBuilder();
        for (var i = 0; i < runs.Length; i++)
        {
            var ((pattern, text, _), flag) = runs[i];
            program.Append($"mut line{i} = \"\"\nfor m in Regex.New(\"{Escaped(pattern)}\"{flag}).Matches(\"{Escaped(text)}\") {{\n")
                .Append($"    if line{i} != \"\" {{\n        line{i} = \"{{line{i}}} \"\n    }}\n\n")
                .Append($"    line{i} = \"{{line{i}}}{{m.Index}}-{{m.Index + m.Length}}\"\n}}\n\n")
                .Append($"print(\"<{{line{i}}}>{{Regex.New(\"{Escaped(pattern)}\"{flag}).IsMatch(\"{Escaped(text)}\")}}\")\n");
        }

        foreach (var (runtime, suffix) in new[] { (toolchain.Runtime, ""), (ListTests.Fenced, "-fenced") })
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", program.ToString()), [], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-rust" + suffix));
            Assert.Equal((0, ""), (code, error));
            // `IsMatch` is the lazy DFA's answer alone on the linear engine, and Rust's answer is whether a match was found
            Assert.Equal(runs.Select(r => $"<{r.r.Matches}>{(r.r.Matches.Length > 0 ? "true" : "false")}"), output);
        }
    }

    /// <summary>
    /// G2: the lazy DFA's cache of 2 MiB fills and is emptied, and the searches give the Pike VM's answers all the same:
    /// <c>[ab]*a[ab]{15}[cd]</c> over random <c>a</c>s and <c>b</c>s makes a new DFA state at almost every character, one for each way
    /// the last 16 characters can read, each of 4 bytes for every column (a class for <c>a</c>, <c>b</c>, <c>c</c> with <c>d</c> and every other
    /// character, and the end of the text) and every member, and 32 of its own, so that the cache holds some 24,000 of them, which
    /// some 30,000 characters fill. No text stands inside every match, which the search would look for first (issue K1357), and the tries before
    /// the DFA leave their window at the first start. The program runs again with a standard library that writes each emptying and each move to the
    /// Pike VM to the error stream, which holds the path of each search: each of its three searches of the shorter two texts, of
    /// 60,000 characters, empties the cache twice, the DFA then giving its answer from the states made after the second emptying,
    /// and each of the longer three, of 130,000, three times, where at the fourth the searches had read fewer than 10 bytes for
    /// each state and the DFA gave the search up to the Pike VM. A text of each length ends in <c>c</c>, with an
    /// <c>a</c> 16 characters before it in one and a <c>b</c> in the other, so that one has the one match and the other none;
    /// <c>IsMatch</c>, <c>Match</c> and <c>Matches</c> are held to the answer of .NET's non-backtracking engine for each, which its
    /// backtracking one would take time quadratic in the text's length to give.
    /// </summary>
    [Fact]
    public void The_lazy_dfa_gives_the_pike_vms_answers_after_its_cache_is_emptied()
    {
        var random = new Random(Seed + 11);
        var body = new string(Enumerable.Range(0, 130000).Select(_ => "ab"[random.Next(2)]).ToArray());
        var shorter = body[..60000];
        string[] texts = [body + "a" + new string('b', 15) + "c", body + "b" + new string('b', 15) + "c", body,
            shorter + "a" + new string('b', 15) + "c", shorter + "b" + new string('b', 15) + "c"];
        const string pattern = "[ab]*a[ab]{15}[cd]";
        var dotnet = new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        var expected = texts.Select(t => dotnet.Match(t) is { Success: true } m ? $"true {m.Index},{m.Length} 1" : "false - 0").ToList();
        Assert.Equal(["true 0,130017 1", "false - 0", "false - 0", "true 0,60017 1", "false - 0"], expected);
        var program = new StringBuilder("texts = [\n");
        foreach (var t in texts)
        {
            program.Append("    \"").Append(t).Append("\",\n");
        }

        program.Append($$"""
            ]
            re = Regex.New(r"{{pattern}}")
            for t in texts {
                first = re.Match(t)
                if first != null {
                    print("{re.IsMatch(t)} {first.Index},{first.Length} {re.Matches(t).Count}")
                } else {
                    print("{re.IsMatch(t)} - {re.Matches(t).Count}")
                }
            }

            """);
        var compilation = Builder.Compile(SourceText.FromString("program.kz", program.ToString()), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, "regex-dfa-cache"));
        Assert.Equal((0, ""), (code, error));
        Assert.Equal(expected, output);
        var told = ListTests.Edited(
            ("std/std.kz", "            off = true\n            return false\n", "            eprint(\"off\")\n            off = true\n            return false\n"),
            ("std/std.kz", "        clears = clears + 1\n", "        clears = clears + 1\n        eprint(\"emptied\")\n"));
        var watched = Builder.Compile(SourceText.FromString("program.kz", program.ToString()), [], told, testBuild: true);
        Assert.True(watched.Program is not null, string.Join("; ", watched.Diagnostics.Sorted));
        var (toldCode, toldOutput, toldError) = Toolchain.Run(toolchain.Build(watched.Program, "regex-dfa-cache-told"));
        Assert.True(toldCode == 0, $"exit code {toldCode}: {toldError}");
        Assert.Equal(expected, toldOutput);
        // `Match`, `IsMatch` and `Matches` for each text, each with a cache of its own
        string[] given = ["emptied", "emptied", "emptied", "off"], answered = ["emptied", "emptied"];
        var path = texts.SelectMany(t => Enumerable.Repeat(t.Length > 100000 ? given : answered, 3).SelectMany(x => x));
        Assert.Equal(path, toldError.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The line the program prints for a pattern and a text: .NET's matches walked as Rust's <c>find_iter</c>, then <c>IsMatch</c> and the first match's position.</summary>
    private static string Walked(Regex regex, int groups, string text)
    {
        var line = new StringBuilder();
        var at = 0;
        var last = -1;
        while (at <= text.Length)
        {
            var m = regex.Match(text, at);
            if (!m.Success)
            {
                break;
            }

            if (m.Length == 0 && m.Index == last)
            {
                at++; // Rust passes over an empty match that ends where the last match ended, one character on
                continue;
            }

            line.Append('[').Append(m.Index).Append(',').Append(m.Length);
            for (var g = 1; g <= groups; g++)
            {
                var group = m.Groups[g];
                line.Append(group.Success ? $";{group.Index},{group.Length}" : ";-");
            }

            line.Append(']');
            last = m.Index + m.Length;
            at = last;
        }

        var first = regex.Match(text);
        return $"{line}{(first.Success ? "true" : "false")}@{(first.Success ? first.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-")}";
    }

    /// <summary>The checker's reading of a pattern in the words of <c>RegexError</c>, or <c>ok</c>.</summary>
    private static string Read(string pattern) => RegexPattern.Check(pattern) is { } f ? RegexPattern.Words(f.Kind, f.At) : "ok";

    /// <summary>A pattern or a text written into a Kurz string literal: its backslash, its quote, its opening braces and its line ends escaped (L20).</summary>
    private static string Escaped(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("{", "\\{", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);

    /// <summary>
    /// G1 to G4: a use of a name of regular expressions that the build refuses, where it stands: a pattern written as a literal that
    /// does not build (G3), at the literal, whatever line the call starts on, but for a construct of Rust's syntax that the build does not
    /// hold (G4), which is <c>not supported</c> where it is the pattern's first error; a literal checked for the engine its flag
    /// names (G2), and not checked where the flag is no literal; a function of <c>Regex</c> other than <c>New</c>; a pattern that is no
    /// literal, whose call gives <c>Regex | RegexError</c>; and a file's own type, function, variable or parameter of one of the four names (V9),
    /// while a field takes the name.
    /// </summary>
    [Theory]
    [InlineData("print(Regex.New(\"a)\").IsMatch(\"a\"))\n", "regex-invalid", 1)] // G3: a syntax error
    [InlineData("print(1)\nprint(Regex.New(\n    \"(a\").IsMatch(\"a\"))\n", "regex-invalid", 3)] // at the literal's line
    [InlineData("print(Regex.New(\"(?=a)\").IsMatch(\"a\"))\n", "regex-invalid", 1)] // a construct the linear engine does not take (G2)
    [InlineData("print(Regex.New(r\"(a)\\1\").IsMatch(\"a\"))\n", "regex-invalid", 1)]
    [InlineData("print(Regex.New(r\"a{655358}\").IsMatch(\"a\"))\n", "regex-invalid", 1)] // past the bound of the automaton (G2)
    [InlineData("print(Regex.New(r\"(?:a{1000}){1000}\").IsMatch(\"a\"))\n", "regex-invalid", 1)]
    [InlineData("print(Regex.New(r\"\\p{L}\").IsMatch(\"a\"))\n", "", 0)] // G4: a class of Unicode by its name
    [InlineData("print(Regex.New(r\"a\\P{L}\").IsMatch(\"a\"))\n", "", 0)]
    [InlineData("print(Regex.New(r\"\\p{Foo}\").IsMatch(\"a\"))\n", "regex-invalid", 1)] // a name Rust's crate does not know
    [InlineData("print(Regex.New(\"(?-u).\").IsMatch(\"a\"))\n", "regex-invalid", 1)] // refused by Rust's translator (G4)
    [InlineData("print(Regex.New(\"(?R)(?-u:a)\").IsMatch(\"a\"))\n", "", 0)] // the flags `R` and `u` (G4)
    [InlineData("print(Regex.New(r\"a)\\p{L}\").IsMatch(\"a\"))\n", "regex-invalid", 1)] // the first error of the pattern decides
    [InlineData("print(Regex.New(r\"(a)\\1\", backtracking: true).IsMatch(\"aa\"))\n", "", 0)] // G2: the backtracking engine takes it
    [InlineData("print(Regex.New(r\"(a)\\1\", true).IsMatch(\"aa\"))\n", "", 0)] // the flag by its place, the second argument
    [InlineData("print(Regex.New(r\"(?<=a)b(?!c)(?>d)\", true).IsMatch(\"abd\"))\n", "", 0)]
    [InlineData("print(Regex.New(r\"(a)\\1\", false).IsMatch(\"aa\"))\n", "regex-invalid", 1)] // the linear engine does not
    [InlineData("print(Regex.New(r\"\\2(a)\", true).IsMatch(\"aa\"))\n", "regex-invalid", 1)] // no group 2
    [InlineData("print(Regex.New(r\"\\k<b>(?<a>x)\", true).IsMatch(\"aa\"))\n", "regex-invalid", 1)] // no group `b`
    [InlineData("b = true\nRegex re = Regex.New(r\"(a)\\1\", backtracking: b)\nprint(re)\n", "unlisted-case", 2)] // a flag that is no literal: checked when it runs (G3)
    [InlineData("b = false\nmatch Regex.New(r\"(a)\\1\", backtracking: b) {\n    Regex re => print(re)\n    RegexError e => print(e)\n}\n", "", 0)]
    [InlineData("print(Regex.New(\"a\", false).IsMatch(\"a\"))\n", "", 0)]
    [InlineData("print(Regex.New(\"a\", backtracking: false).IsMatch(\"a\"))\n", "", 0)]
    [InlineData("print(Regex.Make(\"a\"))\n", "unknown-name", 1)] // V10: `New` is the one function
    [InlineData("print(Regex.New<int>(\"a\"))\n", "syntax", 1)] // T17
    [InlineData("p = \"a\"\nRegex re = Regex.New(p)\nprint(re)\n", "unlisted-case", 2)] // G3: `Regex | RegexError`, whose error top-level code passes to no caller (O9)
    [InlineData("Regex re = Regex.New(\"a\")\nprint(re)\n", "", 0)] // a literal the checker read gives a `Regex`
    [InlineData("p = r\"a{655358}\"\nmatch Regex.New(\"{p}\") {\n    Regex re => print(re)\n    RegexError e => print(e)\n}\n", "", 0)] // an interpolation is read when the program runs
    [InlineData("data Regex(int A)\n", "redeclared", 1)] // V9: a name every file sees (G1)
    [InlineData("data Match(int A)\n", "redeclared", 1)]
    [InlineData("data RegexError(int A)\n", "redeclared", 1)]
    [InlineData("enum RegexKind { A }\n", "redeclared", 1)]
    [InlineData("int Regex() => 1\nprint(1)\n", "redeclared", 1)] // a function, a variable and a parameter of the name
    [InlineData("string RegexError = \"a\"\nprint(RegexError)\n", "redeclared", 1)]
    [InlineData("void Show(int Match) {\n    print(Match)\n}\n\nShow(1)\n", "redeclared", 1)]
    [InlineData("data Found(int Match)\n\nprint(Found(1).Match)\n", "", 0)] // while a field takes it
    public void A_use_of_a_regular_expression_the_build_refuses_is_refused_where_it_stands(string text, string id, int line)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        if (line == 0)
        {
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted)); // the positive control
            return;
        }

        Assert.Null(compilation.Program);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal((id, line, id.Length == 0), (diagnostic.Id, diagnostic.Line, diagnostic.IsNotSupported)); // section 8: the id and the line of an error, never its message
    }

    /// <summary>
    /// Patterns of the letters <c>a</c> to <c>c</c>, <c>A</c> and <c>1</c>, <c>.</c>, classes, anchors, groups numbered and not,
    /// alternatives and repetitions greedy and lazy, a fifth of them under <c>(?i)</c>; a repetition is put only after what cannot
    /// match nothing.
    /// </summary>
    private sealed class Generator(int seed)
    {
        private static readonly string[] Classes = ["[ab]", "[^a]", "[a-c]", "[A-Z]", "[^ ]", @"\d", @"\w", @"\s", @"\D", @"\W", "[a1]"];
        private static readonly string[] Anchors = ["^", "$", @"\b", @"\B", @"\A", @"\z"];
        private static readonly string[] Repetitions = ["*", "+", "?", "{2}", "{1,2}", "{0,2}", "{2,}", "*?", "+?", "??", "{1,2}?"];
        private readonly Random random = new(seed);

        /// <summary>The numbered groups of the last pattern.</summary>
        public int Groups { get; private set; }

        public string Pattern()
        {
            Groups = 0;
            var p = Alternatives(0, out _);
            return random.Next(5) == 0 ? "(?i)" + p : p;
        }

        private string Alternatives(int depth, out bool empty)
        {
            var count = random.Next(4) == 0 ? 2 : 1;
            var parts = new List<string>();
            empty = false;
            for (var i = 0; i < count; i++)
            {
                parts.Add(Sequence(depth, out var part));
                empty |= part;
            }

            return string.Join("|", parts);
        }

        private string Sequence(int depth, out bool empty)
        {
            var count = 1 + random.Next(3);
            var text = new StringBuilder();
            empty = true;
            for (var i = 0; i < count; i++)
            {
                text.Append(Piece(depth, out var piece));
                empty &= piece;
            }

            return text.ToString();
        }

        private string Piece(int depth, out bool empty)
        {
            var atom = Atom(depth, out empty, out var repeatable);
            if (!repeatable || empty || random.Next(3) != 0)
            {
                return atom;
            }

            var repetition = Repetitions[random.Next(Repetitions.Length)];
            empty = repetition[0] is '*' or '?' || repetition.StartsWith("{0", StringComparison.Ordinal);
            return atom + repetition;
        }

        private string Atom(int depth, out bool empty, out bool repeatable)
        {
            empty = false;
            repeatable = true;
            var pick = random.Next(depth < 2 ? 12 : 9);
            switch (pick)
            {
                case <= 3:
                    return "abcA1"[random.Next(5)].ToString();
                case 4:
                    return ".";
                case 5 or 6:
                    return Classes[random.Next(Classes.Length)];
                case 7:
                    empty = true;
                    repeatable = false;
                    return Anchors[random.Next(Anchors.Length)];
                case 8:
                    return "ab";
                case 9 or 10:
                    Groups++;
                    return "(" + Alternatives(depth + 1, out empty) + ")";
                default:
                    return "(?:" + Alternatives(depth + 1, out empty) + ")";
            }
        }
    }
}
