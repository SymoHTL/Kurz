using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>Y23: <c>kurz test --changed</c> as a person runs it, against a Git repository each test makes. No case of the corpus shows it, since a case's command has no option.</summary>
public sealed class ChangedRunTests : IDisposable
{
    private const string Program = "int One() => 1\n\nint Two() => 2\n\ntest \"one\" {\n    check One() == 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n";
    private const string None = "error: no test reaches a change since HEAD\n  help: a checkout with nothing changed since its last commit has none; `kurz test` runs every test\n";
    private const string Both = "test \"one\" ... ok\ntest \"two\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n";
    private const string OnlyOne = "test \"one\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n";

    private readonly string root = Directory.CreateTempSubdirectory("kurz-changed-").FullName;
    private readonly string cache = Directory.CreateTempSubdirectory("kurz-changed-cache-").FullName;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal); // Git writes its objects read-only, which Windows does not delete
        }

        Place.Remove(root); // takes a name that is no UTF-8 too
        Directory.Delete(cache, recursive: true);
    }

    private (int Code, string Output, string Error) KurzAt(string? path, string? inside, params string[] arguments)
    {
        var variables = new Dictionary<string, string?> { ["XDG_CACHE_HOME"] = cache, ["LOCALAPPDATA"] = cache, ["CI"] = "true", ["KURZ_TRACE"] = "0", ["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(root) };
        if (path is not null)
        {
            variables["PATH"] = path;
        }

        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "test", "--changed", .. arguments], inside is null ? root : Path.Combine(root, inside), TimeSpan.FromMinutes(5), variables);
        return (code, output.ReplaceLineEndings("\n"), error.ReplaceLineEndings("\n"));
    }

    private (int Code, string Output, string Error) Kurz(params string[] arguments) => KurzAt(null, null, arguments);

    private void Written(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, name))!);
        File.WriteAllText(Path.Combine(root, name), text);
    }

    private string Git(params string[] arguments)
    {
        var (code, output, error) = Processes.Capture("git", ["-c", "user.name=t", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false", .. arguments], root, TimeSpan.FromMinutes(1));
        Assert.True(code == 0, error);
        return output;
    }

    private void Committed()
    {
        Git("init", "-q");
        Git("add", "-A");
        Git("commit", "-q", "-m", "first");
    }

    [Fact]
    public void A_change_of_a_function_runs_the_tests_that_reach_it_and_a_comment_none()
    {
        Written("a.kz", Program);
        Committed();
        Assert.Equal((1, "", None), Kurz("a.kz"));
        Written("a.kz", "// first\n" + Program);
        Assert.Equal((1, "", None), Kurz("a.kz"));
        Written("a.kz", "// first\n" + Program.Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
        Assert.Equal((0, OnlyOne, ""), Kurz("a.kz"));
        Git("add", "-A"); // a change in the index differs from `HEAD` too
        Assert.Equal((0, OnlyOne, ""), Kurz("a.kz"));
        Written("a.kz", Program.Replace("=> 1", "=> 3", StringComparison.Ordinal));
        var (code, output, _) = Kurz("--filter", "one", "a.kz");
        Assert.Equal((1, true), (code, output.EndsWith("2 tests: 0 passed, 1 failed, 1 not run\n", StringComparison.Ordinal)));
        Assert.Equal((1, "", "error: no picked test reaches a change since HEAD\n  note: 1 that --filter, --only and --exclude leave out does\n  help: run `kurz test --changed` without them\n"), Kurz("--filter", "two", "a.kz"));
    }

    [Fact]
    public void The_generated_inputs_of_a_test_run_with_its_rows_where_what_the_test_reaches_changed()
    {
        const string program = "int One() => 1\n\ntest \"one\" (int a) rows (1) {\n    check One() * 0 == a *% 0\n}\n\ntest \"two\" (int a) {\n    check a == a\n}\n";
        Written("a.kz", program);
        Committed();
        Assert.Equal((1, "", None), Kurz("a.kz"));
        Written("a.kz", program.Replace("=> 1", "=> 2", StringComparison.Ordinal));
        Assert.Equal((0, "test \"one\" (1) ... ok\ntest \"one\" ... ok (100 inputs)\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Kurz("a.kz"));
    }

    [Fact]
    public void A_change_in_a_folder_outside_that_project_kz_names_runs_every_test()
    {
        // S43: no text of the program names what a test reads there, so that it counts as a file beside the program does
        Written("shop/project.kz", "embed \"../data\" as \"data\"\n");
        Written("shop/main.kz", "test \"one\" {\n    check File.EmbedText(\"data/in.txt\") != \"c\"\n}\n\ntest \"two\" {\n    check true\n}\n");
        Written("data/in.txt", "a");
        Written("other/in.txt", "a");
        Committed();
        Assert.Equal((1, "", None), Kurz("shop"));
        Written("other/in.txt", "b");
        Written("data/.in.txt", "b");
        Assert.Equal((1, "", None), Kurz("shop"));
        Written("data/in.txt", "b");
        Assert.Equal((0, Both, "note: every test runs: data/in.txt differs from HEAD, and a test can read any file of the folder\n"), Kurz("shop"));
    }

    [Fact]
    public void The_program_at_HEAD_takes_its_files_from_the_folder_it_stands_in_wherever_the_command_runs()
    {
        // S43: `in.txt` stands beside the program and not in the folder the command runs in
        const string program = "int One() => 1\nint Two() => 2\nint Size() => File.Embed(\"in.txt\").Count\n\ntest \"one\" {\n    check One() > 0\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n\ntest \"size\" {\n    check Size() == 2\n}\n";
        Written("app/a.kz", program);
        Written("app/in.txt", "ab");
        Committed();
        Assert.Equal((1, "", None), Kurz("app/a.kz"));
        Written("app/a.kz", program.Replace("=> 1", "=> 2", StringComparison.Ordinal));
        // `size` can read a file of the program, so that any change of it reaches it, and `two` alone stays; a program at HEAD that does not compile runs all three
        Assert.Equal((0, "test \"one\" ... ok\ntest \"size\" ... ok\n3 tests: 2 passed, 0 failed, 1 not run\n", ""), Kurz("app/a.kz"));
    }

    [Fact]
    public void The_line_of_rows_that_run_alone_stands_where_what_the_test_reaches_changed()
    {
        const string program = "class Cart(int n) {\n    pub int Items() => n\n}\n\nint Other() => 1\n\ntest \"cart\" (Cart cart) rows (Cart(1)) {\n    check cart.Items() > 0\n}\n\ntest \"other\" {\n    check Other() > 0\n}\n";
        Written("a.kz", program);
        Committed();
        Assert.Equal((1, "", None), Kurz("a.kz"));
        Written("a.kz", program.Replace("=> n", "=> n + 0", StringComparison.Ordinal));
        Assert.Equal((0, "test \"cart\" (Cart(1)) ... ok\ntest \"cart\" ... no inputs (`Cart` has no generator)\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Kurz("a.kz"));
        Written("a.kz", program.Replace("=> 1", "=> 2", StringComparison.Ordinal));
        Assert.Equal((0, "test \"other\" ... ok\n3 tests: 1 passed, 0 failed, 2 not run\n", ""), Kurz("a.kz"));
    }

    [Fact]
    public void A_declaration_that_moves_to_another_folder_or_a_use_line_that_names_another_runs_what_reaches_it()
    {
        // F10: `Thing` calls the `Base` of the folder it stands in, and no text and no order of the declarations changes
        Written("shop/project.kz", "");
        Written("shop/main.kz", "use a\nuse b\n\ntest \"thing\" {\n    check Thing(1).Sum() < 100\n}\n\ntest \"other\" {\n    check b.Other() == 1\n}\n");
        Written("shop/a/a.kz", "int Base() => 10\n");
        Written("shop/a/thing.kz", "pub data Thing(int N) {\n    pub int Sum() => N + Base()\n}\n");
        Written("shop/b/base.kz", "int Base() => 20\n");
        Written("shop/b/other.kz", "pub int Other() => 1\n");
        Committed();
        Assert.Equal((1, "", None), Kurz("shop"));
        File.Move(Path.Combine(root, "shop/a/thing.kz"), Path.Combine(root, "shop/b/a.kz"));
        Assert.Equal((0, "test \"thing\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), Kurz("shop"));

        // a `use` line decides what a name of its file means, which its declarations do not say
        Git("add", "-A");
        Git("commit", "-q", "-m", "second");
        Assert.Equal((1, "", None), Kurz("shop"));
        Written("shop/main.kz", "use b\n\ntest \"thing\" {\n    check Thing(1).Sum() < 100\n}\n\ntest \"other\" {\n    check b.Other() == 1\n}\n");
        Assert.Equal((0, "test \"thing\" ... ok\ntest \"other\" ... ok\n2 tests: 2 passed, 0 failed, 0 not run\n", ""), Kurz("shop"));

        // the text of a declaration inside a folder changes, and the test that reaches it by the folder runs
        Git("add", "-A");
        Git("commit", "-q", "-m", "third");
        Assert.Equal((1, "", None), Kurz("shop"));
        Written("shop/b/other.kz", "pub int Other() => 2 - 1\n");
        Assert.Equal((0, "test \"other\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), Kurz("shop"));
    }

    [Fact]
    public void A_folders_program_is_read_at_HEAD_file_by_file_and_from_a_folder_inside_the_repository()
    {
        Written("shop/project.kz", "// shop\n");
        Written("shop/a.kz", "int One() => 1\n\nint Two() => 2\n");
        Written("shop/b.kz", "test \"one\" {\n    check One() == 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n");
        Written("other/note.txt", "x");
        Committed();
        Written("other/note.txt", "y"); // outside the program's folder
        Assert.Equal((1, "", None), KurzAt(null, "shop"));
        Written("shop/a.kz", "int One() => 2 - 1\n\nint Two() => 2\n");
        Assert.Equal((0, "test \"one\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), KurzAt(null, "shop"));
        Written("shop/a.kz", "int One() => 1\n");
        Written("shop/c.kz", "int Two() => 2\n"); // moved to an untracked file: no change of what a test reaches
        Assert.Equal((1, "", None), Kurz("shop"));
    }

    [Fact]
    public void Another_file_of_the_folder_that_differs_runs_every_test_but_for_what_no_test_is_held_to()
    {
        Written("a.kz", Program);
        Written("data/in.txt", "1");
        Written(".gitignore", "*.log\n");
        Committed();
        foreach (var name in new[] { "x.log", ".hidden/x", "a.kz~", OperatingSystem.IsWindows() ? "a.exe" : "a" })
        {
            Written(name, "x");
        }

        Assert.Equal((1, "", None), Kurz("a.kz"));
        Written("data/in.txt", "2");
        Assert.Equal((0, Both, "note: every test runs: data/in.txt differs from HEAD, and a test can read any file of the folder\n"), Kurz("a.kz"));
        Written("b.txt", "2");
        Assert.Equal((0, Both, "note: every test runs: b.txt and 1 more differ from HEAD, and a test can read any file of the folder\n"), Kurz("a.kz"));
    }

    [Fact]
    public void Where_HEAD_gives_no_program_to_compare_every_test_runs_and_a_note_says_why()
    {
        Git("init", "-q");
        Written("a.kz", Program);
        Assert.Equal((0, Both, "note: every test runs: HEAD holds no commit\n"), Kurz("a.kz"));
        Written("b.kz", "int One() =>\n");
        Git("add", "b.kz");
        Git("commit", "-q", "-m", "first");
        File.Delete(Path.Combine(root, "b.kz"));
        Git("rm", "-q", "--cached", "b.kz");
        Git("commit", "-q", "-m", "none");
        Assert.Equal((0, Both, "note: every test runs: HEAD does not hold the program\n"), Kurz("a.kz"));
        Written("a.kz", "int One() =>\n");
        Git("add", "a.kz");
        Git("commit", "-q", "-m", "broken");
        Written("a.kz", Program);
        Assert.Equal((0, Both, "note: every test runs: the program at HEAD does not compile\n"), Kurz("a.kz"));
    }

    [Fact]
    public void A_file_whose_changes_Git_was_told_not_to_look_for_is_read()
    {
        Written("a.kz", Program);
        Committed();
        foreach (var flag in new[] { "--assume-unchanged", "--skip-worktree" })
        {
            Git("update-index", flag, "a.kz");
            Assert.Equal((1, "", None), Kurz("a.kz"));
            Written("a.kz", Program.Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
            Assert.Equal("", Git("status", "--porcelain")); // what Git says of it
            Assert.Equal((0, OnlyOne, ""), Kurz("a.kz"));
            Written("a.kz", Program);
            Git("update-index", "--no" + flag[1..], "a.kz");
        }
    }

    [Fact]
    public void Another_file_whose_changes_Git_was_told_not_to_look_for_counts_as_one_that_differs_and_one_deleted_too()
    {
        const string note = "note: every test runs: Git was told not to compare d.txt, and a test can read any file of the folder\n";
        Written("a.kz", Program);
        Written("d.txt", "1");
        Committed();
        Git("update-index", "--assume-unchanged", "d.txt");
        Assert.Equal((0, Both, note), Kurz("a.kz"));
        File.Delete(Path.Combine(root, "d.txt"));
        Assert.Equal("", Git("status", "--porcelain")); // what Git says of it
        Assert.Equal((0, Both, note), Kurz("a.kz"));
        Git("update-index", "--no-assume-unchanged", "d.txt");
        Git("update-index", "--skip-worktree", "d.txt");
        Assert.Equal((1, "", None), Kurz("a.kz")); // a file a sparse checkout leaves out
    }

    [Fact]
    public void The_files_Git_ignores_are_told_from_the_others_whatever_their_names()
    {
        Written(".gitignore", "*.log\nout/\n");
        Written("kept.log", "1");
        Git("init", "-q");
        Git("add", "-A", "-f");
        Git("commit", "-q", "-m", "first");
        IReadOnlySet<string> Ignored(params string[] paths) => Build.Git.Ignored(root, paths, Environment.GetEnvironmentVariable("PATH"));
        Assert.Equal(["[b].log", "out/a.txt", "x.log"], Ignored("a.txt", "x.log", "kept.log", "[b].log", "out/a.txt").Order(StringComparer.Ordinal));
        Assert.Empty(Ignored("a.txt"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal([":(top)y.log"], Ignored(":(top)y.log", ":a.txt")); // no name on Windows holds a colon
            Directory.CreateSymbolicLink(Path.Combine(root, "link"), Path.Combine(root, "out"));
            Assert.Equal(["x.log", "z.log"], Ignored("x.log", "link/a.log", "z.log").Order(StringComparer.Ordinal)); // Git says nothing of what is behind a link
        }
    }

    [Fact]
    public void The_files_a_submodule_ignores_are_told_by_its_own_settings_and_those_after_them_by_the_repositorys()
    {
        Written("inner/.gitignore", "*.tmp\n");
        Git("-C", "inner", "init", "-q");
        Git("-C", "inner", "add", "-A");
        Git("-C", "inner", "commit", "-q", "-m", "inner");
        Written(".gitignore", "*.log\n");
        Git("init", "-q");
        Git("add", "-A"); // a repository in the folder is taken as a submodule
        Git("commit", "-q", "-m", "first");
        Assert.StartsWith("160000 ", Git("ls-files", "-s", "inner"), StringComparison.Ordinal);
        IReadOnlySet<string> Ignored(params string[] paths) => Build.Git.Ignored(root, paths, Environment.GetEnvironmentVariable("PATH"));
        Assert.Equal(["a.log", "b.log", "inner/x.tmp"], Ignored("a.log", "inner/x.tmp", "inner/x.log", "b.log", "b.tmp").Order(StringComparer.Ordinal));
        Directory.Move(Path.Combine(root, "inner", ".git"), Path.Combine(root, "gone")); // as one that is not checked out
        Assert.Equal(["a.log", "b.log"], Ignored("a.log", "inner/x.tmp", "inner/y.tmp", "b.log").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_change_of_the_project_file_runs_the_test_that_can_read_it_and_a_folder_named_as_a_source_is_none()
    {
        Written("project.kz", "// one\n");
        Written("a.kz", "test \"plain\" {\n    check 1 == 1\n}\n\ntest \"reads\" {\n    text = File.ReadAll(\"project.kz\") else {\n        IoError => return\n    }\n    check text.Count > 0\n}\n");
        Written("old.kz/b.txt", "1");
        Committed();
        Assert.Equal((1, "", None), Kurz());
        Written("project.kz", "// two\n");
        Assert.Equal((0, "test \"reads\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), Kurz());
    }

    [Fact]
    public void The_program_at_HEAD_has_the_grants_of_its_own_project_file()
    {
        const string Raw = "int One() {\n    x = 1\n    raw {\n        return *&x\n    }\n}\n\n";
        const string Tests = "int Two() => 2\n\ntest \"one\" {\n    check One() == 1\n}\n\ntest \"two\" {\n    check Two() == 2\n}\n";
        Written("project.kz", "allow raw\n");
        Written("a.kz", Raw + Tests);
        Committed();
        Assert.Equal((1, "", None), Kurz());
        Written("a.kz", Raw + Tests.Replace("=> 2", "=> 1 + 1", StringComparison.Ordinal));
        Assert.Equal((0, "test \"two\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), Kurz());
        Written("project.kz", "// no grant\n");
        Written("a.kz", "int One() => 1\n\n" + Tests); // each program with its own: the one at HEAD with the grant, this one without
        Assert.Equal((0, "test \"one\" ... ok\n2 tests: 1 passed, 0 failed, 1 not run\n", ""), Kurz());
    }

    [Fact]
    public void A_filter_whose_name_no_option_can_switch_off_is_refused_with_what_to_do()
    {
        Written("a.kz", Program);
        Committed();
        Git("config", "filter.a=b.clean", "cat");
        Assert.Equal((1, "", "error: changed (git failed)\n  note: the setting `filter.a=b.clean` names a program, and no option of git can leave it out\n"
            + "  help: give that filter a name with no `=` in the settings of Git, or run `kurz test` without --changed\n"), Kurz("a.kz"));
    }

    [Fact]
    public void A_filter_or_a_submodule_whose_name_is_no_UTF_8_is_refused_since_no_file_and_no_option_can_name_it()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // `printf` writes the bytes, and no name of a file there holds such ones
        }

        Written("a.kz", Program);
        Committed();
        Shell("printf '[filter \"a\\377b\"]\\n\\tclean = cat\\n' >> .git/config");
        Assert.Equal((1, "", "error: changed (git failed)\n  note: the setting `filter.a\uFFFDb.clean` names a program, and its name is no UTF-8\n"
            + "  help: give that filter a name in UTF-8 in the settings of Git, or run `kurz test` without --changed\n"), Kurz("a.kz"));
        Shell("git config --unset-all \"$(printf 'filter.a\\377b.clean')\"");
        Shell("d=$(printf 'm\\377'); mkdir \"$d\" && cd \"$d\" && git init -q && git -c user.name=t -c user.email=t@example.com commit -q --allow-empty -m inner && cd .. && git add -A 2> .git/said");
        Assert.Equal((1, "", "error: changed (git failed)\n  note: the name of the submodule `m\uFFFD` is no UTF-8\n"
            + "  help: give the folder of that submodule a name in UTF-8, or run `kurz test` without --changed\n"), Kurz("a.kz"));
    }

    private void Shell(string line)
    {
        var (code, _, error) = Processes.Capture("sh", ["-c", line], root, TimeSpan.FromMinutes(1));
        Assert.True(code == 0, error);
    }

    [Fact]
    public void A_program_that_the_repositorys_settings_name_does_not_run()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // the programs are scripts of `sh`
        }

        Written("a.kz", Program);
        Committed();
        Written("run", $"#!/bin/sh\ntouch '{root}/.git/ran'\ncat\n");
        File.SetUnixFileMode(Path.Combine(root, "run"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.Move(Path.Combine(root, "run"), Path.Combine(root, ".git", "run"));
        Git("config", "core.fsmonitor", $"{root}/.git/run");
        Git("config", "filter.f.clean", $"{root}/.git/run");
        Git("config", "filter.f.required", "true");
        Written(".git/info/attributes", "*.kz filter=f\n");
        Written("a.kz", Program.Replace("=> 1", "=> 9", StringComparison.Ordinal).Replace("== 1", "== 9", StringComparison.Ordinal)); // of the same length, so that Git reads it
        Assert.Equal((0, OnlyOne, ""), Kurz("a.kz"));
        Assert.False(File.Exists(Path.Combine(root, ".git", "ran")));
        Git("status");
        Assert.True(File.Exists(Path.Combine(root, ".git", "ran"))); // Git alone runs it
    }

    [Fact]
    public void No_repository_no_git_and_a_git_that_fails_are_refused_by_name()
    {
        Written("a.kz", Program);
        Assert.Equal((1, "", "error: changed (no Git repository)\n  note: --changed runs the tests that reach what differs from HEAD\n  help: run it on a program in a Git repository, or run `kurz test` without --changed\n"), Kurz("a.kz"));
        Assert.Equal((1, "", "error: changed (git was not found)\n  note: no folder of PATH holds it\n  help: install Git, or run `kurz test` without --changed\n"), KurzAt(cache, null, "a.kz"));
        Committed();
        Written(".git/config", "[core\n");
        var (code, output, error) = Kurz("a.kz");
        Assert.Equal((1, ""), (code, output));
        Assert.StartsWith("error: changed (git failed)\n  note: fatal: bad config", error, StringComparison.Ordinal);
        Assert.EndsWith("  help: run `git status` in the program's folder, or run `kurz test` without --changed\n", error, StringComparison.Ordinal);
    }

    [Fact]
    public void What_does_not_go_with_it_is_refused_before_the_build_and_JSON_keeps_its_events()
    {
        Directory.CreateDirectory(Path.Combine(root, "cases"));
        Assert.Equal((1, "", "error: --changed takes a program, not case files\n  help: name one file with `test` blocks, or a folder that holds project.kz\n"), Kurz("cases"));
        Assert.Equal((1, "", "error: changed (not with --mutate)\n  note: --mutate runs every test against each change it makes\n  help: run the two one after the other\n"), Kurz("--mutate", "a.kz"));
        Written("a.kz", Program);
        Committed();
        Written("a.kz", Program.Replace("=> 1", "=> 2 - 1", StringComparison.Ordinal));
        var lines = Kurz("--format", "json", "a.kz").Output.TrimEnd('\n').Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Contains("\"name\":\"one\",\"result\":\"passed\"", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"output\":\"2 tests: 1 passed, 0 failed, 1 not run\"", lines[1], StringComparison.Ordinal);
    }
}
