using System.Text;
using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// Y20: <c>check snapshot(value)</c> under <c>kurz test</c>, and <c>--accept</c>, which writes the texts into the source and beside it. The
/// corpus holds the two compile errors of the form: a case reads its own file alone and its command has no option, so none shows
/// <c>--accept</c> or a text in <c>snapshots/</c>.
/// </summary>
public sealed class SnapshotTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-snapshots-").FullName.Replace('\\', '/');

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string Written(string name, string text)
    {
        var path = $"{root}/{name}";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string Held(string name) => File.ReadAllText($"{root}/{name}");

    /// <summary>What the command writes, the folder of the test's files taken off the names; <c>CI</c> as <paramref name="ci"/> gives it.</summary>
    private (int Code, string Output, string Error) Kurz(string[] arguments, string? ci = null)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--seed", "5", .. arguments], null, TimeSpan.FromMinutes(3), new Dictionary<string, string?> { ["CI"] = ci });
        string Named(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace($"{root}/", string.Empty, StringComparison.Ordinal);
        return (code, Named(output), Named(error));
    }

    [Fact]
    public void Accept_writes_a_text_with_no_line_feed_beside_its_value_and_the_run_after_it_passes()
    {
        const string Source = "// é\r\ntest \"adds\" {\r\n    total = 41\r\n    check snapshot(total) // the sum\r\n    check snapshot(\"a \\\"b\\\" \\{c} \\\\ \\t\\u202E\", \"old\")\r\n    check total == 41\r\n}\r\n";
        var file = Written("users.kz", "\uFEFF" + Source);
        Assert.Equal((1, "test \"adds\" ... FAILED (seed 5)\n    check-failed \"snapshot(total): no stored text\" at users.kz:4\n    new:    \"41\"\n    help: `kurz test --seed 5 --accept users.kz` stores the new text\n1 test: 0 passed, 1 failed, 0 not run\n", ""), Kurz([file]));
        Assert.Equal("\uFEFF" + Source, Encoding.UTF8.GetString(File.ReadAllBytes(file)));

        const string Second = "\"a \\\"b\\\" \\{c} \\\\ \\t\\u202E\"";
        Assert.Equal((0, $"test \"adds\" ... ok\n    snapshot accepted at users.kz:4\n    new:    \"41\"\n    snapshot accepted at users.kz:5\n    stored: \"old\"\n    new:    {Second}\n1 test: 1 passed, 0 failed, 0 not run\n", "2 snapshots written (seed 5)\n"), Kurz(["--accept", file]));
        Assert.Equal("\uFEFF" + Source.Replace("(total)", "(total, \"41\")", StringComparison.Ordinal).Replace("\"old\"", Second, StringComparison.Ordinal), Encoding.UTF8.GetString(File.ReadAllBytes(file)));

        Assert.Equal((0, "test \"adds\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz([file]));
        var kept = File.GetLastWriteTimeUtc(file);
        Assert.Equal((0, "test \"adds\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", "0 snapshots written (seed 5)\n"), Kurz(["--accept", file]));
        Assert.Equal(kept, File.GetLastWriteTimeUtc(file));
    }

    [Fact]
    public void A_text_with_a_line_feed_stands_in_its_file_and_a_change_shows_the_lines_that_differ()
    {
        static string Test(string value) => $"test \"report: a/b\" {{\n    check snapshot({value})\n    check snapshot(\"two\\n2\")\n}}\n";
        var file = Written("users.kz", Test("\"1\\n2\\n3\\n4\\n5\\n6  \\n7\""));
        Assert.Equal(0, Kurz(["--accept", file]).Code);
        Assert.Equal("1\n2\n3\n4\n5\n6  \n7\n", Held("snapshots/users.report%3A a%2Fb.snap"));
        Assert.Equal("two\n2\n", Held("snapshots/users.report%3A a%2Fb.2.snap"));
        Assert.Equal((0, ""), (Kurz([file]) is var (code, _, error) ? (code, error) : default));

        Written("snapshots/users.report%3A a%2Fb.snap", "1\r\n2\r\n3\r\n4\r\n5\r\n6  \r\n7\r\n"); // version control that turns line ends
        Assert.Equal(0, Kurz([file]).Code);

        Written("users.kz", Test("\"1\\n2\\n3\\n4\\n5\\n6\\n\\u001B7\\n\""));
        Assert.Equal((1, """
            test "report: a/b" ... FAILED (seed 5)
                check-failed "snapshot(\"1\\n2\\n3\\n4\\n5\\n6\\n\\u001B7\\n\"): the text differs" at users.kz:2
                stored in snapshots/users.report%3A a%2Fb.snap
                @@ line 3 @@
                  3
                  4
                  5
                - 6··
                - 7
                + 6
                + \u001B7
                +
                help: `kurz test --seed 5 --accept users.kz` stores the new text
            1 test: 0 passed, 1 failed, 0 not run

            """.ReplaceLineEndings("\n"), ""), Kurz([file]));
    }

    [Fact]
    public void A_text_that_changes_its_size_changes_its_place_and_a_file_no_check_reads_is_named()
    {
        var file = Written("users.kz", "test \"a\" {\n    check snapshot(\"x\\ny\", \"x\")\n    check snapshot(7)\n}\n");
        Written("snapshots/users.a.2.snap", "one\ntwo\n");
        Written("snapshots/users.gone.snap", "old\n");
        Written("snapshots/other.gone.snap", "old\n");
        var (code, output, error) = Kurz(["--accept", file]);
        Assert.Equal((0, "note: the text at users.kz:2 is taken out of the source: the new one has a line feed and stands in snapshots/users.a.snap\nnote: snapshots/users.a.2.snap is removed: the new text has no line feed and stands at users.kz:3\nnote: no check reads snapshots/users.gone.snap\n2 snapshots written (seed 5)\n"), (code, error));
        Assert.Contains("    - one\n    - two\n    + 7\n", output, StringComparison.Ordinal);
        Assert.Equal("test \"a\" {\n    check snapshot(\"x\\ny\")\n    check snapshot(7, \"7\")\n}\n", Held("users.kz"));
        Assert.Equal("x\ny\n", Held("snapshots/users.a.snap"));
        Assert.False(File.Exists($"{root}/snapshots/users.a.2.snap"));
        Assert.Equal((0, "note: no check reads snapshots/users.gone.snap\n"), (Kurz([file]) is var (after, _, said) ? (after, said) : default));
    }

    [Fact]
    public void Accept_stores_no_text_of_a_test_that_fails_or_gives_two_and_none_where_CI_is_set()
    {
        const string Source = "test \"wrong\" {\n    check snapshot(1)\n    check 1 == 2\n}\n\ntest \"loop\" {\n    for i in 0..<2 {\n        check snapshot(i)\n    }\n}\n\ntest \"same\" {\n    for i in 0..<2 {\n        check snapshot(i / 2)\n    }\n}\n";
        var file = Written("users.kz", Source);
        Assert.Equal((1, "", "error: accept (CI is set)\n  note: a run that stores what its tests gave checks no snapshot\n  help: run the tests with --accept on your machine and commit the texts it writes\n"), Kurz(["--accept", file], "true"));
        Assert.Equal((1, """
            test "wrong" ... FAILED (seed 5)
                check-failed "1 == 2 (1 == 2)" at users.kz:3
                no snapshot of a test that fails is stored
            test "loop" ... FAILED (seed 5)
                snapshot(i) at users.kz:8 gave two texts, and a check stores one:
                one: "0"
                two: "1"
            test "same" ... ok
                snapshot accepted at users.kz:14
                new:    "0"
            3 tests: 1 passed, 2 failed, 0 not run

            """.ReplaceLineEndings("\n"), "1 snapshot written (seed 5)\n"), Kurz(["--accept", file]));
        Assert.Equal(Source.Replace("(i / 2)", "(i / 2, \"0\")", StringComparison.Ordinal), Held("users.kz"));
    }

    [Fact]
    public void A_text_that_cannot_be_stored_fails_the_run_and_leaves_what_stands()
    {
        const string Source = "test \"Adds\" {\n    check snapshot(\"1\\n2\")\n}\n\ntest \"adds\" {\n    check snapshot(\"3\\n4\")\n}\n\ntest \"end\" {\n    check snapshot(\"5\\n6\\r\")\n}\n";
        var file = Written("users.kz", Source);
        var (code, _, error) = Kurz(["--accept", file]);
        Assert.Equal(1, code);
        Assert.Equal(1, error.Split("is the file of another test, whose name differs in the case of its letters at most").Length - 1);
        Assert.Contains("error: the snapshot at users.kz:10 is not stored\n  note: the text has a carriage return at its end or before a line break, which its file does not keep\n1 snapshot written (seed 5)\n", error, StringComparison.Ordinal);
        Assert.Equal(Source, Held("users.kz"));
        Assert.Equal("1\n2\n", Held("snapshots/users.Adds.snap"));
        Assert.Single(Directory.GetFiles($"{root}/snapshots"));

        file = Written("bytes.kz", "test \"a\" {\n    check snapshot(\"1\\n2\")\n}\n");
        File.WriteAllBytes($"{root}/snapshots/bytes.a.snap", [0x31, 0xFF]);
        Assert.Contains("no stored text\" at bytes.kz:2\n    snapshots/bytes.a.snap is not valid UTF-8\n    + 1\n    + 2\n    help: take that file away or mend it, since `--accept` writes over no text it did not show\n", Kurz([file]).Output, StringComparison.Ordinal);
        Assert.Equal((1, "error: the snapshot at bytes.kz:2 is not stored\n  note: snapshots/bytes.a.snap is not valid UTF-8\n0 snapshots written (seed 5)\n"), (Kurz(["--accept", file]) is var (bad, _, kept) ? (bad, kept) : default));
        Assert.Equal([0x31, 0xFF], File.ReadAllBytes($"{root}/snapshots/bytes.a.snap"));
    }

    [Fact]
    public void Accept_neither_writes_over_nor_removes_a_file_that_changed_during_the_run_or_that_no_check_read()
    {
        // the first check's file changes during the run; the second one's text turns large and its file is there already
        var source = $"test \"a\" {{\n    File.WriteAll(\"{root}/snapshots/users.a.snap\", \"by hand\\nkept\\n\".Bytes) else {{\n        IoError e => throw e\n    }}\n    check snapshot(7)\n}}\n\ntest \"b\" {{\n    check snapshot(\"3\\n4\", \"3\")\n}}\n";
        var file = Written("users.kz", source);
        Written("snapshots/users.a.snap", "1\n2\n");
        Written("snapshots/users.b.snap", "a person's\n");
        var (code, _, error) = Kurz(["--accept", file]);
        Assert.Equal((1, "error: the snapshot at users.kz:5 is not stored\n  note: snapshots/users.a.snap changed while the tests ran\nerror: the snapshot at users.kz:9 is not stored\n  note: snapshots/users.b.snap is there and no check read it: take it away, or take the text beside the value out\nnote: no check reads snapshots/users.b.snap\n0 snapshots written (seed 5)\n"), (code, error));
        Assert.Equal(source, Held("users.kz"));
        Assert.Equal("by hand\nkept\n", Held("snapshots/users.a.snap"));
        Assert.Equal("a person's\n", Held("snapshots/users.b.snap"));
    }

    [Fact]
    public void A_source_that_changed_during_the_run_is_an_error_for_each_of_its_texts_and_no_file_of_one_stays()
    {
        var file = Written("users.kz", $"test \"a\" {{\n    File.WriteAll(\"{root}/users.kz\", \"// by hand\\n\".Bytes) else {{\n        IoError e => throw e\n    }}\n    check snapshot(7)\n    check snapshot(\"3\\n4\", \"3\")\n}}\n");
        var (code, _, error) = Kurz(["--accept", file]);
        const string Why = " is not stored\n  note: users.kz changed while the tests ran\n";
        Assert.Equal((1, $"error: the snapshot at users.kz:5{Why}error: the snapshot at users.kz:6{Why}0 snapshots written (seed 5)\n"), (code, error));
        Assert.Equal("// by hand\n", Held("users.kz"));
        Assert.Empty(Directory.GetFiles($"{root}/snapshots"));
    }

    [Fact]
    public void The_command_of_the_help_line_holds_the_options_of_the_build_and_quotes_a_path_with_a_space()
    {
        var file = Written("two words.kz", "test \"a\" {\n    check snapshot(1)\n}\n");
        Assert.Contains("\n    help: `kurz test --seed 5 --accept --release --allocator counted \"two words.kz\"` stores the new text\n", Kurz(["--release", "--allocator", "counted", file]).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_of_files_stores_each_text_beside_its_own_file_and_writes_to_no_case_with_a_header()
    {
        // its snapshot has no stored text, as the lines of its header say, so that `--accept` had one to write
        const string Case = "// expect: throws check-failed at 10\n// | test \"c\" ... FAILED (seed 0)\n// |     check-failed \"snapshot(3): no stored text\" at three.kz:10\n// |     new:    \"3\"\n// | 1 test: 0 passed, 1 failed, 0 not run\n// command: test\n// rules: Y20\n\ntest \"c\" {\n    check snapshot(3)\n}\n";
        Written("cases/one.kz", "test \"a\" {\n    check snapshot(1)\n}\n");
        Written("cases/in/two.kz", "test \"b\" {\n    check snapshot(\"1\\n2\")\n}\n");
        Written("cases/three.kz", Case);
        Written("cases/shop/project.kz", "");
        Written("cases/shop/a.kz", "test \"s\" {\n    check snapshot(\"3\\n4\")\n}\n");
        Written("cases/shop/b.kz", "test \"t\" {\n    check snapshot(5)\n}\n");
        Assert.Equal((0, """
            test in/two.kz: "b" ... ok
                snapshot accepted at in/two.kz:2
                + 1
                + 2
            test one.kz: "a" ... ok
                snapshot accepted at one.kz:2
                new:    "1"
            test shop: "s" ... ok
                snapshot accepted at shop/a.kz:2
                + 3
                + 4
            test shop: "t" ... ok
                snapshot accepted at shop/b.kz:2
                new:    "5"
            test "three.kz" ... ok
            5 tests: 5 passed, 0 failed, 0 not run

            """.ReplaceLineEndings("\n"), "4 snapshots written (seed 5)\n"), Kurz(["--accept", $"{root}/cases"]));
        Assert.Equal("test \"a\" {\n    check snapshot(1, \"1\")\n}\n", Held("cases/one.kz"));
        Assert.Equal("1\n2\n", Held("cases/in/snapshots/two.b.snap"));
        Assert.Equal("3\n4\n", Held("cases/shop/snapshots/a.s.snap"));
        Assert.Equal("test \"t\" {\n    check snapshot(5, \"5\")\n}\n", Held("cases/shop/b.kz"));
        Assert.Equal(Case, Held("cases/three.kz"));
        Assert.Equal((0, ""), (Kurz([$"{root}/cases"]) is var (code, _, error) ? (code, error) : default));

        Written("cases/in/two.kz", "test \"b\" {\n    check snapshot(\"1\\n2\\r\")\n}\n");
        var (refused, output, said) = Kurz(["--accept", $"{root}/cases"]);
        Assert.Equal((1, "error: the snapshot at in/two.kz:2 is not stored\n  note: the text has a carriage return at its end or before a line break, which its file does not keep\n0 snapshots written (seed 5)\n"), (refused, said));
        Assert.EndsWith("5 tests: 5 passed, 0 failed, 0 not run\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_s_text_is_the_one_print_writes_under_the_fenced_allocator_too_and_the_words_of_an_event_hold_it()
    {
        var file = Written("value.kz", "data Point(int X, int Y)\n\nclass Shape(string Name) {\n    pub string Text() => \"shape {Name}\"\n}\n\ntest \"texts\" {\n    check snapshot(Point(1, 2), \"Point \\{ X = 1, Y = 2 }\")\n    check snapshot(Shape(\"a\"), \"shape a\")\n    check snapshot([1, 2], \"[1, 2]\")\n    check snapshot(\"a\\r\\nb\", \"a\\nb\")\n    check snapshot(true, \"no\")\n}\n");
        foreach (var allocator in (string[][])[[], ["--allocator", "fenced"]])
        {
            var (code, output, _) = Kurz([.. allocator, "--format", "json", file]);
            Assert.Equal(1, code);
            Assert.Contains("\"output\":\"check-failed \\\"snapshot(true): the text differs\\\" at value.kz:12\\nstored: \\\"no\\\"\\nnew:    \\\"true\\\"\\nhelp: ", output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_sample_of_documentation_holds_no_snapshot()
    {
        var (code, output, _) = Kurz([Written("sample.kz", "/// ```\n/// check snapshot(1)\n/// ```\nint One() => 1\n")]);
        Assert.Equal(1, code);
        Assert.Contains("        sample.kz:2: snapshot-outside: `check snapshot(...)` stands in a `test` block, and in no sample of documentation (Y20, Y19)\n", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a", "a", "")]
    [InlineData("1\n2", "1\n2\n3", "@@ line 1 @@|  1|  2|+ 3")]
    [InlineData("1\n2\n3\n4\n5\n6\n7\n8\n9", "0\n2\n3\n4\n5\n6\n7\n8", "@@ line 1 @@|- 1|+ 0|  2|  3|  4|@@ line 6 @@|  6|  7|  8|- 9")]
    [InlineData("a\nb\nc", "b\nc\na", "@@ line 1 @@|- a|  b|  c|+ a")]
    [InlineData(null, "x \n\ty\n\u00A0·\\\n\u3164·  ", "+ x·|+ \\ty|+ \\u00A0·\\\\|+ \\u3164\\u00B7··")]
    public void The_lines_that_differ_have_three_around_them(string? stored, string now, string lines) => Assert.Equal(lines, string.Join('|', SnapshotText.Diff(stored, now)));

    [Theory]
    [InlineData("plain é 😀", "\"plain é 😀\"")]
    [InlineData("{x} \"q\" \\", "\"\\{x} \\\"q\\\" \\\\\"")]
    [InlineData("\0\r\n\t\u200D\u2028", "\"\\u0000\\r\\n\\t\\u200D\\u2028\"")]
    [InlineData("\U000E0041", "\"\\U000E0041\"")]
    [InlineData("\uA7CE\u20C1\U000323B0\u0378\U0003347A", "\"\uA7CE\u20C1\U000323B0\\u0378\\U0003347A\"")] // three characters of Unicode 17, and two numbers that are none there
    public void A_text_s_literal_gives_the_text_back(string text, string literal)
    {
        Assert.Equal(literal, SnapshotText.Literal(text));
        Assert.Equal(text, SnapshotText.Of(literal));
    }

    /// <summary>
    /// Issue K1253: the letters, the digits and the pairs of capital and small letters are those of the tables that X3 pins, whatever .NET this command
    /// runs on. The characters are fixed: two letters of Unicode 17, its sign of a currency, and a number that is no character there.
    /// </summary>
    [Fact]
    public void The_name_of_a_text_s_file_reads_the_pinned_version_of_Unicode()
    {
        Assert.Equal("a%2Eb.\uA7CE\u0663z9 -_%E2%83%81%CD%B8%C2%BD.2.snap", Snapshots.FileName("shop/a.b.kz", "\uA7CE\u0663z9 -_\u20C1\u0378\u00BD", 2));
        Assert.True(PinnedUnicode.SameButCase("a/\uA7CE.Z", "a/\uA7CF.z") && PinnedUnicode.SameButCase("\u00C9", "\u00E9") && PinnedUnicode.SameButCase("\u1F80", "\u1F88") && PinnedUnicode.SameButCase("\uFB05", "\uFB06"));
        Assert.False(PinnedUnicode.SameButCase("stra\u00DFe", "strasse") || PinnedUnicode.SameButCase("a", "b") || PinnedUnicode.SameButCase("a", "ab"));
        foreach (var c in Enumerable.Range(0, 128))
        {
            Assert.Equal(char.IsAsciiLetterOrDigit((char)c), PinnedUnicode.IsLetterOrDigit(c));
            Assert.Equal(c is <= 32 or 127, PinnedUnicode.IsUnprinted(c));
        }
    }
}
