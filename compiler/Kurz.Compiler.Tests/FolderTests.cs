using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// F5, F10: a folder that holds <c>project.kz</c> is one program of its own <c>.kz</c> files. A corpus case is one file, so what several
/// files do stands here: what they see of each other, the file and the line every text names, the one file with top-level code, and what
/// the command says to a folder it cannot build.
/// </summary>
public sealed class FolderTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-folder-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    /// <summary>A folder <c>shop</c> with these files; its path, with <c>/</c> in it on every system, as a person may type it.</summary>
    private string Shop(params (string Name, string Text)[] files)
    {
        var shop = Path.Combine(root, "shop");
        foreach (var (name, text) in files)
        {
            var path = Path.Combine(shop, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        return shop.Replace('\\', '/');
    }

    /// <summary>The command as a process that runs in <paramref name="directory"/>, the suite's own where it is null, with no word about a crash's stack.</summary>
    private static (int Code, string Output, string Error) Kurz(string? directory, params string[] arguments)
    {
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, .. arguments], directory, TimeSpan.FromMinutes(2));
        return (code, output.Replace("\r\n", "\n", StringComparison.Ordinal), error.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    /// <summary>The diagnostics of a program of these files, each as the command writes it.</summary>
    private List<string> Refused(string[] grants, params (string Name, string Text)[] files)
    {
        var source = SourceText.FromFiles("shop", files.Select(f => SourceText.FromString(f.Name, f.Text)).ToList());
        var compilation = Builder.Compile(source, grants, toolchain.Runtime, testBuild: true);
        Assert.Null(compilation.Program);
        return compilation.Diagnostics.Sorted.Select(d => d.At(source)).ToList();
    }

    private const string Users = """
        data User(string Name)

        string Greeting(User user) {
            if user.Name == "" {
                throw "no name"
            }

            return "hello {user.Name}"
        }
        """;

    [Fact]
    public void The_files_of_a_folder_are_one_program_whose_errors_name_the_file_and_its_line()
    {
        // Greeting and User are private to the folder (F9), and main.kz stands before users.kz, whose names it reads (F6)
        var shop = Shop(("project.kz", "// nothing the build reads\n"), ("main.kz", "print(Greeting(User(\"Ada\")))\nprint(Greeting(User(\"\")))\n"), ("users.kz", Users),
            (".users.kz", "an editor's copy"), ("inner/other.kz", "another namespace"), ("notes.txt", "no source"));
        var (code, output, error) = Kurz(null, "run", shop);
        Assert.Equal((1, "hello Ada\n"), (code, output));
        // the trace names each file whole, the first of the line tables and the others, whose directory LLVM keeps apart
        Assert.Equal($"error: thrown at {shop}/users.kz:5:\nno name\n"
            + (OperatingSystem.IsLinux() ? $"  at Greeting in {shop}/users.kz:5\n  at main in {shop}/main.kz:2\n" : string.Empty), error);

        // project.kz stands for its folder, and with nothing named the current folder is the program, whose files are named alone
        Assert.Equal((code, output, error), Kurz(null, "run", shop + "/project.kz"));
        var doubled = shop.Replace("/shop", "//shop", StringComparison.Ordinal); // the folder is named as it was typed
        Assert.StartsWith($"error: thrown at {doubled}/users.kz:5:\n", Kurz(null, "run", doubled + "/project.kz").Error, StringComparison.Ordinal);
        var here = Kurz(shop, "run");
        Assert.Equal((1, "hello Ada\n"), (here.Code, here.Output));
        Assert.Equal("error: thrown at users.kz:5:\nno name\n" + (OperatingSystem.IsLinux() ? "  at Greeting in users.kz:5\n  at main in main.kz:2\n" : string.Empty), here.Error);
    }

    [Fact]
    public void A_build_of_a_folder_writes_the_program_into_it_under_its_name_and_never_over_a_file_it_reads()
    {
        var shop = Shop(("project.kz", ""), ("main.kz", "print(Two())\n"), ("two.kz", "int Two() => 2\n"));
        var program = Path.Combine(shop, OperatingSystem.IsWindows() ? "shop.exe" : "shop");
        Assert.Equal((0, "", ""), Kurz(shop, "build"));
        Assert.Equal((0, "2"), (Processes.Capture(program, [], null, TimeSpan.FromSeconds(30)) is var ran ? ran.Code : 1, ran.Output.Trim()));
        File.Delete(program);
        Assert.Equal((0, "", ""), Kurz(null, "build", shop));
        Assert.True(File.Exists(program));

        foreach (var file in new[] { "two.kz", "project.kz" })
        {
            var over = $"{shop}/{file}";
            Assert.Equal((1, "", $"error: the executable would be written over its source\n  note: both are {over}\n  help: name another output with -o\n"), Kurz(null, "build", shop, "-o", over));
        }

        Assert.Equal("int Two() => 2\n", File.ReadAllText(Path.Combine(shop, "two.kz")));

        // a folder whose own name ends in .kz: its program is no file a second build reads
        var named = Path.Combine(root, "x.kz");
        Directory.Move(shop, named);
        Assert.Equal((0, "", ""), Kurz(null, "build", named));
        Assert.Equal((0, "", ""), Kurz(null, "build", named));
        Assert.True(File.Exists(Path.Combine(named, OperatingSystem.IsWindows() ? "x.exe" : "x")));
    }

    [Fact]
    public void The_file_that_makes_a_folder_a_program_is_found_as_the_file_system_finds_it()
    {
        // without regard to case on Windows, where `Project.kz` is that file and no source; a source as any other on Linux
        var shop = Shop(("Project.kz", ""), ("main.kz", "print(2)\n"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.StartsWith("error: no project.kz in the folder\n", Kurz(null, "build", shop).Error, StringComparison.Ordinal);
            var both = Shop(("project.kz", ""), ("Project.kz", "int Three() => 3\n"), ("main.kz", "print(Three())\n"));
            Assert.Equal((0, "3\n", ""), Kurz(null, "run", both));
            return;
        }

        Assert.Equal((0, "", ""), Kurz(null, "build", shop));
        Assert.Equal((0, "", ""), Kurz(null, "build", shop + "/Project.kz"));
        File.Delete(Path.Combine(shop, "main.kz"));
        Assert.StartsWith("error: no source in the folder\n", Kurz(null, "build", shop).Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Kurz_test_runs_the_tests_of_every_file_in_the_order_of_their_names_and_names_each_in_its_file()
    {
        var shop = Shop(("project.kz", ""), ("b.kz", "test \"b\" {\n    check Two() == 3\n}\n"), ("a.kz", "int Two() => 2\n\ntest \"a\" {\n    check Two() == 2\n}\n"));
        var (code, output, error) = Kurz(null, "test", "--seed", "1", shop);
        Assert.Equal((1, ""), (code, error));
        Assert.Equal($"test \"a\" ... ok\ntest \"b\" ... FAILED (seed 1)\n    check-failed \"Two() == 3 (2 == 3)\" at {shop}/b.kz:2\n2 tests: 1 passed, 1 failed, 0 not run\n", output);

        // a test that ends at its bound is named by the runner itself, at the test's line in its file
        File.WriteAllText(Path.Combine(shop, "b.kz"), "\ntest \"b\" within 1s {\n    while true {\n    }\n}\n");
        Assert.Contains($"    call-timeout \"timed out after 1s\" at {shop}/b.kz:2\n", Kurz(null, "test", shop).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Top_level_code_in_a_second_file_is_an_error_there_and_declarations_are_none()
    {
        // CS8802: one error for each further file, at its first statement that is code
        var second = Refused([], ("a.kz", "print(1)\n"), ("b.kz", "int Two() => 2\n\nprint(Two())\nprint(3)\n"), ("c.kz", "x = 1\nprint(x)\n"));
        Assert.Collection(second,
            e => Assert.StartsWith("b.kz:3: second-top-level: ", e, StringComparison.Ordinal),
            e => Assert.StartsWith("c.kz:1: second-top-level: ", e, StringComparison.Ordinal));
        Assert.All(second, e => Assert.Contains(" line 1 of a.kz", e, StringComparison.Ordinal));

        // a file that cannot be read to its end leaves its error alone, since no program is checked
        Assert.StartsWith("c.kz:1: syntax: ", Assert.Single(Refused([], ("a.kz", "print(1)\n"), ("b.kz", "\nprint(2)\n"), ("c.kz", "int F( {\n"))), StringComparison.Ordinal);

        // every form that declares, beside the start: a type, a function, state, a test, a cache, a C function and a const assert
        var source = SourceText.FromFiles("shop",
        [
            SourceText.FromString("a.kz", "data D(int X)\nstatic mut count = 0\ntest \"t\" {\n    check true\n}\ncache users<int, int> for 1min\nextern \"C\" {\n    int abs(int value)\n}\nconst assert(1 == 1, \"one\")\n"),
            SourceText.FromString("b.kz", "print(D(1).X)\n"),
        ]);
        var compilation = Builder.Compile(source, ["raw", "native"], toolchain.Runtime, testBuild: true);
        Assert.Equal([], compilation.Diagnostics.Sorted.Select(d => d.At(source)));
        Assert.NotNull(compilation.Program);
    }

    [Fact]
    public void An_error_stands_in_its_file_and_a_line_its_text_names_carries_the_file()
    {
        // two files give one name: V9 at the second; the errors of every file in one run, by file and then by line
        var errors = Refused([], ("a.kz", "test \"one\" {\n}\nint F() => \"x\"\n"), ("b.kz", "\n\ntest \"one\" {\n}\nint G() => \"y\"\n"));
        Assert.Collection(errors,
            e => Assert.StartsWith("a.kz:3: type-mismatch: ", e, StringComparison.Ordinal),
            e =>
            {
                Assert.StartsWith("b.kz:3: syntax: ", e, StringComparison.Ordinal);
                Assert.Contains(" line 1 of a.kz", e, StringComparison.Ordinal);
            },
            e => Assert.StartsWith("b.kz:5: type-mismatch: ", e, StringComparison.Ordinal));

        // a line of `std/` is none of the program's: the overloads of a function of its own are named in its file
        var overloads = Assert.Single(Refused([], ("a.kz", "int One() => 1\n"), ("b.kz", "\nHttpServer.Serve(1)\n")));
        Assert.StartsWith("b.kz:2: argument-mismatch: ", overloads, StringComparison.Ordinal);
        Assert.Equal(2, overloads.Split(" of std/std.kz: ").Length - 1);
        Assert.DoesNotContain(" of b.kz", overloads, StringComparison.Ordinal);
        var hidden = Assert.Single(Refused([], ("a.kz", "int One() => 1\n"), ("b.kz", "\nm = Match(\"a\", 0, 1, List<int>(), List<string>())\n")));
        Assert.StartsWith("b.kz:2: not-visible: ", hidden, StringComparison.Ordinal);
        Assert.Contains(" of std/std.kz is private", hidden, StringComparison.Ordinal);
        var own = Assert.Single(Refused([], ("a.kz", "int F(int a) => a\nint F(int a, int b) => a + b\n"), ("b.kz", "\nprint(F(\"x\"))\n")));
        Assert.Contains(" at line 1 of a.kz: ", own, StringComparison.Ordinal);
        Assert.Contains(" at line 2 of a.kz: ", own, StringComparison.Ordinal);

        // a file that ends inside a construct ends there: the next file's first line is no part of it, and the error names the first file's
        Assert.Equal(["a.kz:1"], Refused([], ("a.kz", "int F() => (1 +"), ("b.kz", "int G() => 2\n")).Select(e => string.Join(':', e.Split(':')[..2])).Distinct());
        Assert.Equal(["a.kz:2"], Refused([], ("a.kz", "int F() {\n    return 1"), ("b.kz", "print(1)\n")).Select(e => string.Join(':', e.Split(':')[..2])).Distinct());
    }

    [Fact]
    public void A_keyword_of_one_file_is_used_in_another_whose_line_an_error_inside_its_expansion_names()
    {
        // J2: an error of the template's own code is the declaration's, at its line in the declaration's file, and no use reports it
        var declared = Assert.Single(Refused(["keywords"],
            ("main.kz", "\n\n\n\nrefuse \"b\"\n"), ("words.kz", "keyword refuse <string text> {\n    throw \"{text}{nowhere}\"\n}\n")));
        Assert.StartsWith("words.kz:2: unknown-name: ", declared, StringComparison.Ordinal);

        // J1, J10: the declaration reaches every file of the folder; an error the running expansion raises names the use's file and line
        var source = SourceText.FromFiles("shop",
        [
            SourceText.FromString("main.kz", "\n\n\n\nrefuse \"b\"\n"),
            SourceText.FromString("words.kz", "keyword refuse <string text> {\n    throw text\n}\n"),
        ]);
        var compilation = Builder.Compile(source, ["keywords"], toolchain.Runtime, testBuild: true);
        Assert.Equal([], compilation.Diagnostics.Sorted.Select(d => d.At(source)));
        var ran = Toolchain.Run(toolchain.Build(compilation.Program!, "folder-keyword"));
        Assert.Equal(1, ran.Code);
        Assert.StartsWith("error: thrown at main.kz:5:\nb\n", ran.Error, StringComparison.Ordinal);

        // J12, F5: neither a list that uses fill nor a use that adds an entry to it is code, so that each stands in a file beside the start
        var entries = SourceText.FromFiles("shop",
        [
            SourceText.FromString("a.kz", "List<int> xs\n\nkeyword one into xs {\n    1\n}\n"),
            SourceText.FromString("b.kz", "one\n"),
            SourceText.FromString("c.kz", "print(xs.Count)\n"),
        ]);
        var filled = Builder.Compile(entries, ["keywords"], toolchain.Runtime, testBuild: true);
        Assert.Equal([], filled.Diagnostics.Sorted.Select(d => d.At(entries)));
        var counted = Toolchain.Run(toolchain.Build(filled.Program!, "folder-entry"));
        Assert.Equal((0, "1"), (counted.Code, string.Concat(counted.Output)));
    }

    [Fact]
    public void A_folder_that_is_no_program_says_why()
    {
        var shop = Shop(("main.kz", "print(1)\n"));
        Assert.Equal((1, "", $"error: no project.kz in the folder\n  note: {shop} holds no project.kz\n  help: name a .kz file, or put a project.kz in the folder, whose .kz files are then one program\n"), Kurz(null, "run", shop));
        Assert.Equal((1, "", Command.Usage), Kurz(shop, "run")); // nothing named, and the current folder is no program

        File.WriteAllText(Path.Combine(shop, "project.kz"), "// a comment\n\nuse json \"json\" 1.2\n");
        Assert.Equal((1, "", $"{shop}/project.kz:3: not supported: a line of `project.kz`: the build reads nothing of the file but that the folder holds it (F10)\n"), Kurz(null, "run", shop));

        File.WriteAllText(Path.Combine(shop, "project.kz"), "");
        File.WriteAllText(Path.Combine(shop, "main.kz"), "int One() => 1\n");
        Assert.Equal((1, "", $"error: no top-level code in {shop}\n  note: the program starts at the statements at the top level of one of its files, and none has any\n  help: write them in one file of the folder\n"), Kurz(null, "run", shop));
        Assert.Equal((1, "", $"error: no test in {shop}\n  help: write a test as `test \"name\" {{ ... }}` at the top level of a file of the folder\n"), Kurz(null, "test", shop));

        File.Delete(Path.Combine(shop, "main.kz"));
        Assert.Equal((1, "", $"error: no source in the folder\n  note: {shop} holds no .kz file beside project.kz\n  help: put the program's files in the folder\n"), Kurz(null, "run", shop));
    }

    [Fact]
    public void Every_file_that_is_no_text_is_named_in_one_run_and_one_file_stays_a_program_of_its_own()
    {
        var shop = Shop(("project.kz", ""), ("a.kz", "print(1)\n"));
        File.WriteAllBytes(Path.Combine(shop, "b.kz"), [0x0A, 0xFF]);
        File.WriteAllBytes(Path.Combine(shop, "c.kz"), [0xFF]);
        Assert.Equal((1, "", $"{shop}/b.kz:2: invalid-source: the file is not valid UTF-8\n{shop}/c.kz:1: invalid-source: the file is not valid UTF-8\n"), Kurz(null, "run", shop));
        Assert.Equal((0, "1\n", ""), Kurz(null, "run", shop + "/a.kz"));
    }
}
