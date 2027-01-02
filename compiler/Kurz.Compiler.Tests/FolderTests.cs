using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// F5, F9, F10: a folder that holds <c>project.kz</c> is one program of its own <c>.kz</c> files and of those in the folders inside it, each of
/// which is a namespace. A corpus case is one file, so what several files do stands here: what they see of each other, the file and the line
/// every text names, the one file with top-level code, what <c>use</c> brings in, and what the command says to a folder it cannot build.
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
        var source = SourceText.FromFiles("shop", files.Select(f => SourceText.FromString(f.Name, f.Text).In(f.Name[..Math.Max(f.Name.LastIndexOf('/'), 0)])).ToList());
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
            (".users.kz", "an editor's copy"), ("inner/project.kz", ""), ("inner/other.kz", "another project"), ("notes.txt", "no source"));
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
        var asked = Assert.Single(Refused([], ("a.kz", "int One() => 1\n\nbool Ready() {\n    print(1)\n    return true\n}\n"), ("b.kz", "actor Room() {\n    pub int Take() when Ready() => 1\n}\n\nprint((spawn Room()).Take())\n")));
        Assert.StartsWith("b.kz:2: when-effect: ", asked, StringComparison.Ordinal);
        Assert.Contains(" at line 4 of a.kz; ", asked, StringComparison.Ordinal);

        // a file that ends inside a construct ends there: the next file's first line is no part of it, and the error names the first file's
        Assert.Equal(["a.kz:1"], Refused([], ("a.kz", "int F() => (1 +"), ("b.kz", "int G() => 2\n")).Select(e => string.Join(':', e.Split(':')[..2])).Distinct());
        Assert.Equal(["a.kz:2"], Refused([], ("a.kz", "int F() {\n    return 1"), ("b.kz", "print(1)\n")).Select(e => string.Join(':', e.Split(':')[..2])).Distinct());
    }

    [Fact]
    public void A_snapshot_is_stored_in_a_file_that_uses_a_keyword_of_another_file()
    {
        // Y20, J1: the store is given the text as a test's process writes it, the check's number and the count first
        const string Uses = "test \"a\" {\n    check snapshot(twice 4)\n}\n";
        var shop = Shop(("uses.kz", Uses));
        var source = SourceText.FromFiles("shop",
        [
            SourceText.FromString("uses.kz", Uses).From($"{shop}/uses.kz"),
            SourceText.FromString("words.kz", "keyword twice <int n> {\n    m = n * 2\n    m\n}\n"),
        ]);
        var compilation = Builder.Compile(source, ["keywords"], toolchain.Runtime, testBuild: true, tests: true);
        Assert.Equal([], compilation.Diagnostics.Sorted.Select(d => d.At(source)));
        var snapshots = new Snapshots(source, compilation.Program!.Snapshots, accept: true, "shop", root);
        Assert.True(snapshots.Around(0, asked =>
        {
            File.WriteAllBytes(asked!["accept::".Length..], [0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, (byte)'8']);
            return new TestResult(true, [], string.Empty, string.Empty);
        }).Passed);
        Assert.Equal((string.Empty, 1, false), snapshots.Store());
        Assert.Equal("test \"a\" {\n    check snapshot(twice 4, \"8\")\n}\n", File.ReadAllText($"{shop}/uses.kz"));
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

    /// <summary>
    /// F10, J1 (issue K1384): programs of several files, one of which uses a keyword or the word of a keyword that another one declares, each with
    /// what it prints, or with its one error up to the words the two compilers choose. <c>SelfHostTests</c> gives them to stage 1 too.
    /// </summary>
    internal static readonly (string What, string Expected, (string Name, string Text)[] Files)[] KeywordsOfOtherFiles =
    [
        // uses before and behind the declarations, in a test and in a folder inside the project (J1, Y1, F10); a template that uses the keywords of two files, one
        // of them behind its own (J8), and one that is a value (J11); names of the program like those that an expansion makes (J7); a part that one use writes
        // and a use in another file leaves out, with a name slot that the template reads (J2, J7); a list that uses in two files fill, declared in a third, in
        // the order of the files (J12, F5)
        ("what a file may use", "doubled 10 5\nearly 10\nearly 10\n3\nnote 4\nfour\nfour\nfour\nfour\n2\n41\n3\nlow\nother\n9\n/a 11\n/z 20\n/y -10\n",
        [
            ("a.kz", """
                // uses before the files of the declarations, a list filled here, names like those an expansion makes
                void Early() {
                    m_1 = 1
                    m_2 = 2
                    m_3 = 3
                    m_4 = 4
                    doubled 5
                    twice {
                        print("early {m_1 + m_2 + m_3 + m_4}")
                    }
                }

                route "/a" to n => n + 1

                int Half(int n) => n / 2

                """),
            ("b.kz", """
                keyword twice <block body> {
                    body
                    body
                }

                keyword doubled <int n> {
                    m = n * 2
                    print("doubled {m} {Half(m)}")
                }

                // J8: a keyword of its own file and one of a file behind it
                keyword fourfold <block body> {
                    twice {
                        pair {
                            body
                        }
                    }
                }

                keyword half <int n> {
                    Half(n)
                }

                keyword unless <bool ok> <block body> [else <block other>] {
                    if !ok {
                        body
                    } [else {
                        other
                    }]
                }

                """),
            ("k.kz", """
                keyword pair <block body> {
                    body
                    body
                }

                data Route(string Path, (int) => int Handler)

                keyword route <string path> to <(int) => int handler> into routes {
                    Route(path, handler)
                }

                keyword show <int n> [note <name c>] {
                    print(n)
                    [note(c)]
                }

                keyword start <name c> {
                    c = 41
                }

                """),
            ("list.kz", """
                List<Route> routes

                """),
            ("z.kz", """
                route "/z" to n => n * 2

                void note(int n) {
                    print("note {n}")
                }

                void Late() {
                    b = 4
                    show 3 note b
                }

                route "/y" to n => -n

                """),
            ("main.kz", """
                use low

                Early()
                Late()
                fourfold {
                    print("four")
                }

                start a
                show 2
                print(a)
                print(half 6)
                print(low.Told())
                for r in routes {
                    h = r.Handler
                    print("{r.Path} {h(10)}")
                }

                test "a keyword of another file" {
                    twice {
                        check Half(4) == 2
                    }
                }

                """),
            ("low/x.kz", """
                pub int Told() {
                    unless 1 > 2 {
                        print("low")
                    }
                    unless 2 > 1 {
                        print("none")
                    } else {
                        print("other")
                    }
                    return 9
                }

                """),
        ]),
        ("the word as a variable's name", "a.kz:3: reserved-word: `twice` is a keyword declared at line 1 of b.kz, and cannot be ", [("a.kz", "x = 1\nprint(x)\ntwice = 3\n"), ("b.kz", Twice)]),
        ("the word as a parameter's name", "a.kz:1: reserved-word: `twice` is a keyword declared at line 2 of b.kz, and cannot be ", [("a.kz", "int F(int twice) => 1\nprint(F(1))\n"), ("b.kz", "\n" + Twice)]),
        ("the word as a name in its own file", "b.kz:6: reserved-word: `twice` is a keyword this file declares, and cannot be ", [("a.kz", "print(1)\n"), ("b.kz", Twice + "\nint F(int twice) => 1\n")]),
        ("the word as a parameter's name in a folder inside", "low/x.kz:1: reserved-word: `twice` is a keyword declared at line 1 of b.kz, and cannot be ", [("a.kz", "print(1)\n"), ("b.kz", Twice), ("low/x.kz", "pub int F(int twice) => 1\n")]),
        ("the word as a function's name in a folder inside", "low/x.kz:1: reserved-word: `twice` is a keyword declared at line 1 of b.kz, and cannot be ", [("a.kz", "print(1)\n"), ("b.kz", Twice), ("low/x.kz", "pub int twice(int n) => n * 2\n")]),
        ("the word declared again", "b.kz:1: keyword-redefined: ", [("a.kz", Twice), ("b.kz", "keyword twice <block body> {\n    body\n}\n"), ("c.kz", "twice {\n    print(1)\n}\n")]),
        ("a use that leaves the pattern", "a.kz:1: keyword-no-match: ", [("a.kz", "twice 3\n"), ("b.kz", Twice)]),
        ("an error of the template itself", "b.kz:2: unknown-name: ", [("a.kz", "refuse \"b\"\n"), ("b.kz", "keyword refuse <string text> {\n    throw \"{text}{nowhere}\"\n}\n")]),
        ("a template with a variable named as a function of a third file", "b.kz:2: redeclared: ", [("a.kz", "shown 1\n"), ("b.kz", "keyword shown <int n> {\n    Half = n\n    print(Half)\n}\n"), ("c.kz", "int Half(int n) => n / 2\n")]),
        ("a template that reads a variable of the using file", "b.kz:2: unknown-name: ", [("a.kz", "level = 3\nshown 1\nprint(level)\n"), ("b.kz", "keyword shown <int n> {\n    print(n + level)\n}\n")]),
        ("a circle over two files", "c.kz:2: keyword-depth: ", [("a.kz", "one\n"), ("b.kz", "\nkeyword one {\n    two\n}\n"), ("c.kz", "keyword two {\n    one\n}\n")]),
        ("a list no file declares", "b.kz:1: keyword-entry: ", [("a.kz", "one\nprint(1)\n"), ("b.kz", "keyword one into xs {\n    1\n}\n")]),
        ("an entry of another type than the list's", "b.kz:1: type-mismatch: ", [("a.kz", "List<int> xs\n"), ("b.kz", "one\nprint(xs)\n"), ("c.kz", "keyword one into xs {\n    \"a\"\n}\n")]),
        // what a template reads is what its keyword's file sees, wherever the use stands: a function, a type and an enum of that file and what the folders it uses
        // give it, beside names of the using folder that are spelled the same, while the block a use gives reads the names around the use (J7)
        ("what a template reads", "root 3\nmid 4\nlow 3\nuser 5\n2 6 true\nmine own\nnone 1\n2 2 true\nroot 2\nroot 9\nlow 2\n",
        [
            ("words.kz", """
                use low

                data Tag(int N)

                enum Tone { Loud, Soft }

                string Show(int n) => "root {n}"

                User | int Made(int n) {
                    if n > 2 {
                        return User(n)
                    }
                    return n
                }

                keyword shown <int n> {
                    print(Show(n))
                }

                keyword around <int n> <block run> {
                    shown n
                    run
                    print(low.Show(n))
                }

                keyword kind <int n> {
                    match Made(n) {
                        User u => print("user {u.Id}")
                        int k => print("none {k}")
                    }
                    List<Tag> tags = [Tag(n), Tag(n + 1)]
                    tone = Tone.Soft
                    print("{tags.Count} {tags[1].N} {tone == Tone.Soft}")
                }

                test "a use in a test" {
                    shown 1
                    check Show(1) == "root 1"
                }
                """),
            ("main.kz", """
                use mid

                print(mid.Told())
                kind 1
                around 2 {
                    print(Show(9))
                }
                """),
            ("low/x.kz", """
                pub data User(int Id)

                pub string Show(int n) => "low {n}"
                """),
            ("mid/y.kz", """
                data User(string Name)

                data Tag(string Word)

                string Show(int n) => "mid {n}"

                pub string Told() {
                    around 3 {
                        print(Show(4))
                    }
                    kind 5
                    return "{User("mine").Name} {Tag("own").Word}"
                }
                """),
        ]),
        ("a name of a folder that the template's file may not read, told once", "words.kz:4: not-visible: ", [("words.kz", "use low\n\nkeyword shown <int n> {\n    print(low.Hush(n))\n}\n"), ("low/x.kz", "string Hush(int n) => \"low {n}\"\n\npub int Other() => 1\n"), ("main.kz", "print(1)\nshown 1\n")]),
    ];

    private const string Twice = "keyword twice <block body> {\n    body\n    body\n}\n";

    public static TheoryData<string> KeywordPrograms => [.. KeywordsOfOtherFiles.Select(p => p.What)];

    [Theory]
    [MemberData(nameof(KeywordPrograms))]
    public void A_file_uses_the_keywords_of_the_other_files_of_its_program(string what)
    {
        var (_, expected, files) = KeywordsOfOtherFiles.Single(p => p.What == what);
        if (expected.EndsWith('\n'))
        {
            var shop = Shop([("project.kz", "allow keywords\n"), .. files]);
            Assert.Equal((0, expected, ""), Kurz(null, "run", shop));
            var tested = Kurz(null, "test", shop);
            Assert.Equal((0, "1 test: 1 passed, 0 failed, 0 not run"), (tested.Code, tested.Output.TrimEnd().Split('\n')[^1]));
            return;
        }

        Assert.StartsWith(expected, Assert.Single(Refused(["keywords"], files)), StringComparison.Ordinal);
    }

    private const string Inner = "pub class Box(int N) {\n    internal mut int Seen = 1\n    internal static int Most = 2\n    internal static int One() => 1\n    internal int Half => N\n    internal int Two() => N * 2\n}\n";

    private const string Hidden = """
        data Kept(int N)

        pub class Box(mut Kept K, List<Kept> All)

        pub Box Boxed(int n) => Box(Kept(n), [Kept(n)])

        pub Kept Made(int n) => Kept(n)

        pub Kept? Maybe(int n) => n > 0 ? Kept(n) : null

        pub int Take(Kept k) => k.N

        pub int Each((Kept) => int f) => f(Kept(5))

        pub (int) => Kept Maker() => (int n) => Kept(n)

        """;

    private static (string Name, string Text)[] InText(string main, string text) => [("main.kz", $"use text\n\n{main}\n"), ("text/a.kz", text)];

    /// <summary>
    /// F9, F10 (issues K1390 and K1392): programs with a folder inside the project whose files declare each form a file can declare, and what the files of another
    /// folder see of it, and programs of two files whose error names a line of one of them, each with what it prints, or with its one error up to the words the two
    /// compilers choose. <c>SelfHostTests</c> gives them to stage 1 too.
    /// </summary>
    internal static readonly (string What, string Expected, (string Name, string Text)[] Files)[] FormsInFolders =
    [
        ("an `internal` member in the files of its folder", "2 9 2 2 8 9\n4 1\n",
        [
            ("main.kz", """
                use text

                b = Box(4)
                b.Touch()
                print(text.Of(b))
                print(text.Held(Cup(3)))

                """),
            ("text/a.kz", """
                pub class Box(int N) {
                    internal mut int Seen = 0

                    internal static int Limit = 9

                    internal static int Two() => 2

                    internal int Half => N / 2

                    internal int Twice() => N * 2

                    pub void Touch() {
                        Seen = Seen + 1
                    }
                }

                pub class Cup<T>(T One) {
                    internal T Kept() => One

                    internal int Many => [One].Count
                }

                """),
            ("text/b.kz", """
                pub string Of(Box b) {
                    b.Seen = b.Seen + 1
                    f = (int n) => n + b.Twice()
                    return "{b.Seen} {Box.Limit} {Box.Two()} {b.Half} {b.Twice()} {f(1)}"
                }

                pub string Held(Cup<int> c) => "{c.Kept() + 1} {c.Many}"

                test "in the folder" {
                    check Box(6).Half == 3
                }

                """)
        ]),
        ("functions of C in a folder", "4\n3\n4\n5\n",
        [
            ("main.kz", """
                use text

                raw {
                    print(abs(-4))
                }
                print(text.Size(-3))
                print(text.Half(9))
                print(text.Through(7))

                """),
            ("text/a.kz", """
                extern "C" {
                    int abs(int n)
                    int atoi(byte* text)
                }

                pub int Size(int n) {
                    raw {
                        return abs(n)
                    }
                }

                pub extern "C" int Half(int n) => n / 2

                extern "C" int Third(int n) => n / 3

                pub int Through(int n) => Half(n) + Third(n)

                """)
        ]),
        ("a cache in two folders", "made 1\nname 1\nother 1\nname 1\nmade 1\nname 1\n",
        [
            ("main.kz", """
                use text
                use other

                print(text.Name(1))
                print(other.Name(1))
                print(text.Name(1))
                text.Forget()
                print(text.Name(1))

                """),
            ("text/a.kz", """
                cache names<int, string> for 5min

                pub string Name(int n) => cached names[n] {
                    print("made {n}")
                    "name {n}"
                }

                pub void Forget() {
                    names.Remove(1)
                    names.Clear()
                }

                """),
            ("other/a.kz", """
                cache names<int, string> for 5min

                pub string Name(int n) => cached names[n] {
                    "other {n}"
                }

                """)
        ]),
        ("the attributes of two folders", "Id \no Name \nId Last \nA \n",
        [
            ("main.kz", """
                use text
                use other

                data User([text.Key] int Id, [other.Key, Loud] string Name)

                data Row([Big] int A, [Loud] int B)

                print(text.Keys<User>())
                print(other.Keys<User>())
                print(text.Keys<Kept>())
                print(text.Big<Row>())

                """),
            ("text/a.kz", """
                pub data KeyAttribute : Attribute

                pub data BigAttribute : Attribute

                data SmallAttribute : Attribute

                pub data Kept([Key] [Small] int Id, string Name, [Small, Key] int Last)

                pub string Keys<T>() {
                    mut found = ""
                    for f in T.Fields {
                        if f.Has<KeyAttribute>() {
                            found = "{found}{f.Name} "
                        }
                    }
                    return found
                }

                pub string Big<T>() {
                    mut found = ""
                    for f in T.Fields {
                        if f.Has<BigAttribute>() {
                            found = "{found}{f.Name} "
                        }
                    }
                    return found
                }

                """),
            ("other/a.kz", """
                pub data KeyAttribute : Attribute

                pub data LoudAttribute : Attribute

                pub string Keys<T>() {
                    mut found = "o "
                    for f in T.Fields {
                        if f.Has<KeyAttribute>() {
                            found = "{found}{f.Name} "
                        }
                    }
                    return found
                }

                """)
        ]),
        ("a type without `pub` behind a function with it", "3\n3\n2\n6\n2\nnone\n",
        [
            ("main.kz", """
                use text
                use other

                data Mine(int A)

                print(text.Out())
                print(text.Same(Mine(3)).A)
                print(text.Count([Mine(1), Mine(2)]))
                print(other.Through())
                print(Holds(2).Seen())
                match text.Either(0) {
                    string s => print(s)
                    else => print("another")
                }

                """),
            ("text/a.kz", """
                data Kept(int N)

                pub Kept Made(int n) => Kept(n)

                pub int Out() => Made(3).N

                pub interface Gives {
                    Kept Get()
                    int Count()
                }

                pub class Holds(int N) : Gives {
                    prot Kept Under() => Kept(N)

                    pub Kept Get() => Under()

                    pub int Count() => 1

                    pub int Seen() => Get().N
                }

                pub Kept | string Either(int n) => n > 0 ? Kept(n) : "none"

                pub T Same<T>(T x) => x

                pub int Count<T>(List<T> xs) {
                    mut n = 0
                    for x in xs {
                        y = [Same(x)]
                        n = n + y.Count
                    }
                    return n
                }

                """),
            ("other/a.kz", """
                use text

                data Own(int B)

                pub int Through() => text.Same(Own(5)).B + text.Count([Own(1)])

                """)
        ]),
        ("a function with `pub` beside one without", "8\n4 aa any 1 text b\nany 1\n",
        [
            ("main.kz", """
                use text

                print(text.Twice(4))
                print(text.Both())
                print(text.Told(4))

                """),
            ("text/a.kz", """
                pub int Twice(int n) => n * 2

                string Twice(string s) => "{s}{s}"

                pub string Both() => "{Twice(2)} {Twice("a")} {Told(1)} {Told("b")}"

                string Told(string s) => "text {s}"

                pub string Told<T>(T x) => "any {[x].Count}"

                """)
        ]),
        ("one name for a variable and for another folder's declaration", "3\n4\n6\n19\n",
        [
            ("main.kz", """
                use text

                Total = 3
                print(Total)
                print(text.Total(Total))
                Hidden = 4
                print(Hidden + text.Total(1))
                n = 5
                count = n + 1
                T = 7
                print(count + T + text.Sum([1, 2]) + text.Same(2))

                """),
            ("text/a.kz", """
                data Hidden(int N)

                pub int Total(int n) => Hidden(n).N + 1

                pub int Sum(List<int> xs) {
                    mut count = 0
                    for n in xs {
                        count = count + n
                    }
                    f = (int n) => n + count
                    return f(1)
                }

                pub T Same<T>(T n) => n

                """)
        ]),
        ("the holes of a string over several lines", "a up b {x} \u00011_b\n  Word { Text = c }\n\n2 0007\n7\n",
        [
            ("main.kz", """"
                use text

                s = """
                    a {text.Up("b")} \{x} \u00011_b
                      {Word("c")}

                    {1 + 1} {text.Line():D4}
                    """
                print(s)
                print(text.Line())

                """"),
            ("text/a.kz", """"
                pub data Word(string Text)

                pub string Up(string s) => "up {s}"

                pub int Line() {
                    t = """
                        {Up("é")} {Word("w").Text}
                        """
                    return t.Bytes.Count
                }

                """")
        ]),
        ("a value for the run in two folders", "3\n",
        [
            ("main.kz", """
                use text

                data Desk(int N)

                per run Desk made = Desk(text.Of(1))

                print(text.Of(2))

                test "in the project's own folder" {
                    check made.N == 2
                }

                """),
            ("text/a.kz", """
                data Shelf(string Name)

                per run Shelf made = Shelf("a")

                per run Shelf second = Shelf("{made.Name}{Of(2)}")

                pub int Of(int n) => n + 1

                test "in the folder" {
                    check made.Name == "a"
                    check second.Name == "a3"
                }

                """)
        ]),
        ("a member with the name of its type, which its folder keeps to itself, with a `?` and beside arguments of types", "7 0 3 6 3 true\n",
        [
            ("main.kz", """
                use text

                s = text.Opened()
                print("{s.Left()} {text.Fresh().Left()} {s.Pages()} {s.Sum()} {s.Named()} {s.Has()}")

                """),
            ("text/a.kz", """
                data Budget(int Pages)

                class Desk {
                    pub int Of(Budget b) => b.Pages
                }

                class Many(List<Budget> Budget, Map<int, Budget> Named)

                pub class Store {
                    mut Budget? Budget = null
                    Desk Desk = Desk()

                    pub int Left() => Budget?.Pages ?? 0

                    pub void Fill() {
                        Budget = Budget(7)
                    }

                    pub int Pages() => Desk.Of(Budget(3))

                    pub int Sum() {
                        of = Many([Budget(1), Budget(5)], Map<int, Budget>())
                        return of.Budget[0].Pages + of.Budget[1].Pages + of.Named.Count
                    }

                    pub int Named() {
                        mut of = Map<int, Budget>()
                        of[2] = Budget(3)
                        return of[2]?.Pages ?? 0
                    }

                    pub bool Has() => Budget != null
                }

                pub Store Fresh() => Store()

                pub Store Opened() {
                    s = Store()
                    s.Fill()
                    return s
                }

                """)
        ]),
        ("a member with the name of its type, which the file's own folder or one that it uses declares", "5 true 6 2 30\n",
        [
            ("main.kz", """
                use util

                class Own(User User) {
                    pub int Now() => User(4).Id + User.Zero().Id + User.Id
                }

                class Slow(Disk Disk, int By) : Disk {
                    pub int Size() => Sized(Disk, By)
                }

                int Sized(Disk of, int times) => of.Size() * times

                s = util.Shop(User(1), Mode.Sealed)
                print("{s.Now()} {s.Is()} {Own(User(2)).Now()} {s.Two(User(3))} {Slow(util.Fast(), 3).Size()}")

                """),
            ("util/user.kz", """
                pub data User(int Id) {
                    pub static User Zero() => User(0)
                }

                pub enum Mode { Plain, Sealed }

                pub interface Disk {
                    int Size()
                }

                pub class Fast : Disk {
                    pub int Size() => 10
                }

                """),
            ("util/shop.kz", """
                pub class Shop(User User, Mode Mode) {
                    pub int Now() => User(4).Id + User.Zero().Id + User.Id

                    pub bool Is() => Mode == Mode.Sealed

                    pub int Two(User other) => Counted([User, other], Mode)
                }

                int Counted(List<User> them, Mode mode) => mode == Mode.Sealed ? them.Count : 0

                """)
        ]),
        ("a member with the name of a type that the project's own folder alone declares", "7 5 3\n",
        [
            ("main.kz", "use text\n\ndata Budget(int Pages)\n\nprint(\"{text.Desk(6).Next()} {text.Four().Five()} {Budget(3).Pages}\")\n"),
            ("text/a.kz", "pub class Desk(int Budget) {\n    pub int Next() => Budget + 1\n}\n\npub class Four {\n    pub int Budget() => 4\n\n    pub int Five() => Budget() + 1\n}\n")
        ]),
        ("a field of another type with the name of a folder's type", "main.kz:4: type-mismatch: ",
        [
            ("main.kz", "use util\n\nclass Own(int User) {\n    pub int Now() => User(4).Id\n}\n"),
            ("util/user.kz", "pub data User(int Id)\n")
        ]),
        // what another folder's file is told: one error each
        ("a method with `internal`", "main.kz:4: not-visible: `Two` of `Box` is `internal` to the folder that declares its class: a method", InText("b = Box(4)\nprint(b.Two())", Inner)),
        ("a property with `internal`", "main.kz:4: not-visible: `Half` of `Box` is `internal` to the folder that declares its class: a property", InText("b = Box(4)\nprint(\"{b.Half}\")", Inner)),
        ("a field with `internal`", "main.kz:4: not-visible: `Seen` of `Box` is `internal` to the folder that declares its class: a field", InText("b = Box(4)\nb.Seen = 2", Inner)),
        ("a `static` method with `internal`", "main.kz:3: not-visible: `One` of `Box` is `internal` to the folder that declares its class: a method", InText("print(Box.One())", Inner)),
        ("a `static` field with `internal`", "main.kz:3: not-visible: `Most` of `Box` is `internal` to the folder that declares its class: a field", InText("print(Box.Most)", Inner)),
        ("an `internal` method in a class of another folder that derives from its class", "main.kz:4: not-visible: `Two` of `",
            InText("class Own(int M) : Box(M) {\n    pub int Three() => Two()\n}\n\nprint(Own(1).Three())", "pub class Box(int N) {\n    internal int Two() => N * 2\n}\n")),
        ("`internal` in an actor", "text/a.kz:2: not supported: ", InText("print(1)", "pub actor A(int N) {\n    internal int Two() => N\n}\n")),
        ("a cache of another folder", "main.kz:3: not-visible: `names` is for the files of the folder `text` alone: ", InText("print(text.names)", "cache names<int, string> for 5min\n")),
        ("a cache of another folder behind `cached`", "main.kz:3: syntax: expected `)`, found ", InText("print(cached text.names[1] {\n    \"a\"\n})", "cache names<int, string> for 5min\n")),
        ("an attribute without `pub`", "main.kz:4: not-visible: `KeyAttribute` is for the files of the folder `text` alone: ", InText("data User(\n    [text.Key] int Id)\n\nprint(User(1))", "data KeyAttribute : Attribute\n")),
        ("an attribute that two folders declare", "main.kz:4: ambiguous-name: `KeyAttribute` is a type of `",
            [("main.kz", "use text\nuse other\n\ndata User([Key] int Id)\n\nprint(User(1))\n"), ("other/a.kz", "pub data KeyAttribute : Attribute\n"), ("text/a.kz", "pub data KeyAttribute : Attribute\n")]),
        ("a function of C behind the folder's name", "main.kz:3: unknown-name: the folder `text` has no declaration `abs`", InText("print(text.abs(-4))", "extern \"C\" {\n    int abs(int n)\n}\n")),
        ("a function of C that two files declare", "text/a.kz:2: redeclared: the name `abs` is declared already, and a C declaration has one name",
            InText("extern \"C\" {\n    int abs(int n)\n}\n\nprint(1)", "extern \"C\" {\n    int abs(int n)\n}\n")),
        ("a function of C with the name of a function of the project's own folder, called in its file", "text/a.kz:2: redeclared: the name `abs` is declared already, and a C declaration has one name",
            InText("int abs(int n) => n\n\nprint(abs(1))", "extern \"C\" {\n    int abs(int n)\n}\n\npub int Near(int n) {\n    raw {\n        return abs(n)\n    }\n}\n")),
        ("a value of a type without `pub`", "main.kz:3: not-visible: a `Kept` is for the files of the folder `text` alone, and `Made` gives one", InText("print(text.Made(3).N)", Hidden)),
        ("a variable of a type without `pub`", "main.kz:3: not-visible: a `Kept` is for the files of the folder `text` alone, and `Made` gives one", InText("k = text.Made(3)\nprint(1)", Hidden)),
        ("an argument of a type without `pub`", "main.kz:3: not-visible: a `Kept` is for the files of the folder `text` alone, and `Made` gives one", InText("print(text.Take(text.Made(3)))", Hidden)),
        ("a field of a type without `pub` on the way to a number", "main.kz:4: not-visible: a `Kept` is for the files of the folder `text` alone, and `K` gives one", InText("b = text.Boxed(2)\nprint(b.K.N)", Hidden)),
        ("a field of a type without `pub` on the way to an assignment", "main.kz:4: not-visible: a `Kept` is for the files of the folder `text` alone, and `K` gives one", InText("b = text.Boxed(2)\nb.K.N = 4", Hidden)),
        ("a list of a type without `pub`", "main.kz:4: not-visible: a `Kept` is for the files of the folder `text` alone, and `All` gives one", InText("b = text.Boxed(2)\nprint(b.All.Count)", Hidden)),
        ("a loop over a type without `pub`", "main.kz:4: not-visible: a `Kept` is for the files of the folder `text` alone, and `All` gives one", InText("b = text.Boxed(2)\nfor k in b.All {\n    print(1)\n}", Hidden)),
        ("a lambda over a type without `pub`", "main.kz:3: not-visible: a `Kept` is for the files of the folder `text` alone, and this gives one", InText("print(text.Each(k => 1))", Hidden)),
        ("a function over a type without `pub`", "main.kz:3: not-visible: a `Kept` is for the files of the folder `text` alone, and `Maker` gives one", InText("f = text.Maker()\nprint(1)", Hidden)),
        ("a subject of a type without `pub`", "main.kz:3: not-visible: a `Kept` is for the files of the folder `text` alone, and `Maybe` gives one", InText("match text.Maybe(1) {\n    null => print(1)\n    else => print(2)\n}", Hidden)),
        ("a call that fits the function without `pub` alone", "main.kz:3: type-mismatch: a `string` where an `int` ", InText("print(text.Twice(\"a\"))", "pub int Twice(int n) => n * 2\n\nstring Twice(string s) => s\n")),
        ("a variable with the name of a type that the file sees", "main.kz:3: redeclared: `Word` is a type of the folder `text`, which the file uses: give the variable another name", InText("int Of(int Word) => Word\n\nprint(Of(2))", "pub data Word(int N)\n")),
        ("a variable with the name of another folder's function, called", "main.kz:4: type-mismatch: an `int` is no function", InText("Twice = 3\nprint(Twice(2))", "pub int Twice(int n) => n * 2\n")),
        ("a variable of the top-level code read in a folder", "text/a.kz:1: unknown-name: ", InText("b = 4\nprint(b + text.Of(1))", "pub int Of(int n) => b + n\n")),
        ("the line of an error behind a string over several lines", "main.kz:7: unknown-name: no ", InText("s = \"\"\"\n    a {text.Up(\"b\")}\n    c\n    \"\"\"\nprint(s + nothing)", "pub string Up(string s) => s\n")),
        ("a value for the run of another folder", "main.kz:3: not-visible: `made` is for the files of the folder `text` alone: ", InText("print(text.made.N)", "data Kept(int N)\n\nper run Kept made = Kept(3)\n")),
        ("a text that names the line of a wait in another file", "main.kz:2: static-wait: `Holds.Seen` calls `Look`, which calls `File.Exists` at line 3 of a.kz: ",
            [("a.kz", "int One() => 1\n\nbool Look(string p) => File.Exists(p) else {\n    else => false\n}\n"), ("main.kz", "class Holds() {\n    static bool Seen = Look(\"a\")\n\n    pub bool Get() => Seen\n}\n\nprint(Holds().Get())\n")]),
        ("a text that names the line of a cache in another file", "main.kz:2: redeclared: `looks` is the cache declared at line 3 of a.kz, ",
            [("a.kz", "int One() => 1\n\ncache looks<string, int> for 1h max 4\n"), ("main.kz", "void Go() {\n    looks = 1\n    print(looks)\n}\n\nGo()\n")]),
        ("a text that names the line of a `move` behind another file", "main.kz:8: used-after-move: `xs` is used after `move xs` at line 7 of main.kz; ",
            [("a.kz", "int One() => 1\n"), ("main.kz", "actor Takes() {\n    pub void Put(List<int> xs) => print(xs.Count)\n}\n\nt = spawn Takes()\nxs = [1]\nt.Put(move xs)\nprint(xs.Count)\n")]),
        ("a text that names the line of an `attempt lend` behind another file", "main.kz:4: lent-read: `kept` is lent to the block of `attempt lend kept` at line 7 of main.kz, ",
            [("a.kz", "int One() => 1\n"), ("main.kz", "actor Desk() {\n    mut List<int>? kept = null\n\n    pub int Ask() => kept?.Count ?? 0\n\n    pub int Lend() {\n        attempt lend kept {\n            return kept?.Count ?? 0\n        } else {\n            Crashed => 0\n        }\n        return 1\n    }\n}\n\nprint((spawn Desk()).Ask())\n")]),
    ];

    /// <summary>How many tests these files declare, each on a line of its own.</summary>
    internal static int TestsIn((string Name, string Text)[] files) => files.Sum(f => f.Text.Split('\n').Count(l => l.StartsWith("test ", StringComparison.Ordinal)));

    /// <summary>The last line of <c>kurz test</c> where every test passed.</summary>
    internal static string AllPassed(int tests) => $"{tests} test{(tests == 1 ? "" : "s")}: {tests} passed, 0 failed, 0 not run";

    public static TheoryData<string> FormPrograms => [.. FormsInFolders.Select(p => p.What)];

    [Theory]
    [MemberData(nameof(FormPrograms))]
    public void A_folder_inside_the_project_declares_what_the_project_s_own_does_and_shows_what_has_pub(string what)
    {
        var (_, expected, files) = FormsInFolders.Single(p => p.What == what);
        if (expected.EndsWith('\n'))
        {
            var shop = Shop([("project.kz", "allow raw\nallow native\n"), .. files]);
            Assert.Equal((0, expected, ""), Kurz(null, "run", shop));
            if (TestsIn(files) is > 0 and var tests)
            {
                var tested = Kurz(null, "test", shop);
                Assert.Equal((0, AllPassed(tests)), (tested.Code, tested.Output.TrimEnd().Split('\n')[^1]));
            }

            return;
        }

        Assert.StartsWith(expected, Assert.Single(Refused(["raw", "native"], files)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_variable_with_the_name_of_a_function_of_C_is_told_as_one_whatever_the_project_s_own_folder_declares()
    {
        // R16, F10: the function of C is `redeclared` beside the type of the project's own folder, and the variable is beside the function, as in a file alone
        var files = InText("data abs(int N)\n\nprint(abs(1))", "extern \"C\" {\n    int abs(int n)\n}\n\npub int Near(int n) {\n    abs = n\n    return abs\n}\n");
        Assert.Collection(Refused(["raw", "native"], files),
            e => Assert.StartsWith("text/a.kz:2: redeclared: the name `abs` is declared already, and a C declaration has one name", e, StringComparison.Ordinal),
            e => Assert.StartsWith("text/a.kz:6: redeclared: `abs` is visible already", e, StringComparison.Ordinal));
    }

    [Fact]
    public void A_value_for_the_run_of_a_folder_that_fails_is_named_without_the_folder()
    {
        // Y15, F10: the note of the runner has the name the source writes, and none of what stands between the folder and it
        var shop = Shop(("project.kz", ""), ("main.kz", "print(1)\n"), ("text/a.kz", """
            data Port(int N)

            int Fall(int n) => 10 / n

            per run Port shared = Port(Fall(0))

            test "never run" {
                check shared.N == 3
            }

            """));
        var tested = Kurz(null, "test", "--seed", "7", shop);
        Assert.Equal((1, true), (tested.Code, tested.Error.Contains("note: the value for the run `shared` failed, so no test ran (seed 7)", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_use_in_another_folder_hands_no_value_of_a_type_without_pub_to_its_block()
    {
        // F9: the template reads its own type, and the block of the use is code of the folder the use stands in
        const string Having = "data Box(int N)\n\nkeyword having <name b> <int n> <block run> {\n    b = Box(n)\n    run\n}\n";
        const string Uses = "pub int Told() {\n    having x 3 {\n        print(x.N)\n    }\n    return 2\n}\n";
        (string, string) main = ("main.kz", "use mid\n\nprint(mid.Told())\n");
        Assert.StartsWith("mid/y.kz:3: not-visible: ", Assert.Single(Refused(["keywords"], [("b.kz", Having), ("mid/y.kz", Uses), main])), StringComparison.Ordinal);
        Assert.Equal((0, "3\n2\n", ""), Kurz(null, "run", Shop([("project.kz", "allow keywords\n"), ("b.kz", "pub " + Having), ("mid/y.kz", Uses), main])));
    }

    [Fact]
    public void The_line_allow_raw_of_the_project_file_is_the_grant_of_the_folder_s_files()
    {
        // R7, F19: each file of the folder may hold what asks for the grant, and none may without the line, whatever a header line of a case says
        var shop = Shop(("project.kz", "// what this program does is unchecked\nallow raw // the grant\n"), ("main.kz", "raw {\n    print(Told(3))\n}\n"),
            ("told.kz", "vouch pure int Told(int n) {\n    print(\"told\")\n    return n\n}\n\ntest \"told\" {\n    check Told(2) == 2\n}\n"),
            ("doc.kz", "/// Gives `n`.\n/// ```\n/// check Asked(2) == 2\n/// ```\nint Asked(int n) => n\n"),
            ("low/word.kz", "pub int First(string s) {\n    raw {\n        return int(*s.Pointer)\n    }\n}\n\ntest \"first\" {\n    check First(\"a\") == 97\n}\n"));
        Assert.Equal((0, "told\n3\n", ""), Kurz(null, "run", shop));
        Assert.Equal((0, "told\n3\n", ""), Kurz(null, "run", "--release", shop));
        var tested = Kurz(null, "test", shop); // the program of a sample is the folder's too
        Assert.Equal((0, "3 tests: 3 passed, 0 failed, 0 not run"), (tested.Code, tested.Output.TrimEnd().Split('\n')[^1]));

        File.WriteAllText(Path.Combine(shop, "project.kz"), "// allow: raw\n");
        var refused = Kurz(null, "run", shop);
        Assert.Equal((1, ""), (refused.Code, refused.Output));
        Assert.Equal([$"{shop}/low/word.kz:2: raw-not-allowed", $"{shop}/main.kz:1: raw-not-allowed", $"{shop}/told.kz:1: raw-not-allowed"], refused.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l[..l.IndexOf(": ", l.IndexOf("raw-not", StringComparison.Ordinal), StringComparison.Ordinal)]));
        Assert.StartsWith($"{shop}/told.kz:1: raw-not-allowed: ", Kurz(null, "run", shop + "/told.kz").Error, StringComparison.Ordinal); // a file alone has no project
    }

    [Fact]
    public void The_lines_allow_native_and_allow_keywords_of_the_project_file_are_grants_of_the_folder_s_files()
    {
        // R16, J1, J10: one grant to a line, in any order and one written twice as one: a file declares functions of C, another a keyword that the
        // others use, in the command that runs the program and in the one that runs its tests and the samples of its documentation
        var shop = Shop(("project.kz", "allow keywords\nallow native // the C library\n\nallow raw\nallow native\n"), ("main.kz", "twice {\n    print(Far(-3))\n}\n"),
            ("words.kz", "keyword twice <block body> {\n    body\n    body\n}\n"),
            ("c.kz", "extern \"C\" {\n    int abs(int n)\n}\n\n/// The distance of `n` from 0.\n/// ```\n/// check Far(-1) == 1\n/// ```\nint Far(int n) {\n    raw {\n        return abs(n)\n    }\n}\n\ntest \"far\" {\n    twice {\n        check Far(-2) == 2\n    }\n}\n"));
        Assert.Equal((0, "3\n3\n", ""), Kurz(null, "run", shop));
        var tested = Kurz(null, "test", shop);
        Assert.Equal((0, "2 tests: 2 passed, 0 failed, 0 not run"), (tested.Code, tested.Output.TrimEnd().Split('\n')[^1]));

        // each file says what it lacks, and names the line that gives it; the grant `native` gives no `raw`, which the call of such a function asks for
        const string Line = ", a line of `project.kz` in a folder built as one program (";
        File.WriteAllText(Path.Combine(shop, "project.kz"), "allow raw\n");
        Assert.Equal((1, "", $"{shop}/c.kz:1: native-not-allowed: a block of C functions needs the grant `allow native`{Line}R16)\n{shop}/words.kz:1: keyword-grant: a `keyword` needs the grant `allow keywords`{Line}J10)\n"), Kurz(null, "run", shop));
        File.WriteAllText(Path.Combine(shop, "project.kz"), "allow native\nallow keywords\n");
        Assert.Equal((1, "", $"{shop}/c.kz:10: raw-not-allowed: a `raw` block needs the grant `allow raw`{Line}R7)\n"), Kurz(null, "run", shop));
        File.WriteAllText(Path.Combine(shop, "c.kz"), "extern \"C\" {\n    int abs(int n)\n}\n\nint Far(int n) => abs(n)\n");
        Assert.StartsWith($"{shop}/c.kz:5: raw-required: ", Kurz(null, "run", shop).Error, StringComparison.Ordinal);

        // R7: a file named alone is a program of its own, which has no `project.kz`, whatever file of that name stands beside it
        Assert.StartsWith($"{shop}/c.kz:1: native-not-allowed: a block of C functions needs the grant `allow native`{Line}R16)\n", Kurz(null, "run", shop + "/c.kz").Error, StringComparison.Ordinal);
        Assert.StartsWith($"{shop}/words.kz:1: keyword-grant: a `keyword` needs the grant `allow keywords`{Line}J10)\n", Kurz(null, "run", shop + "/words.kz").Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_that_is_no_program_says_why()
    {
        var shop = Shop(("main.kz", "print(1)\n"));
        Assert.Equal((1, "", $"error: no project.kz in the folder\n  note: {shop} holds no project.kz\n  help: name a .kz file, or put a project.kz in the folder, whose .kz files are then one program\n"), Kurz(null, "run", shop));
        Assert.Equal((1, "", Command.Usage), Kurz(shop, "run")); // nothing named, and the current folder is no program

        foreach (var line in new[] { "use json \"json\" 1.2", "allow", "allow files", "allow raw native", "allow native, keywords", "raw", "allow raw \"json\"", "allow \"native\"" })
        {
            File.WriteAllText(Path.Combine(shop, "project.kz"), $"allow raw\n\n{line}\n");
            Assert.Equal((1, "", $"{shop}/project.kz:3: not supported: a line of `project.kz`: the build reads `allow raw`, `allow native`, `allow keywords` and `embed \"folder\" as \"name\"` alone (F10)\n"), Kurz(null, "run", shop));
        }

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

    // ---- F9, F10: a folder inside the project as a namespace ------------------------------------------------------

    // a program that catches what a folder's functions end with, and the folder
    private const string Reasons = """
        use text

        int Done(int which) => match which {
            0 => text.Tears()
            1 => text.Long("a::b")
            2 => text.Fails()
            else => 1
        }

        string Reason(int which) {
            v = attempt { Done(which) } else {
                Crashed c => return "{c.Reason} at {c.Place.Line}"
            }
            return "{v}"
        }

        for i in 0..3 {
            print(Reason(i))
        }
        """;

    private const string ReasonsPrint = "Worn { Page = 3 } at 9\nRuntimeError { Kind = ContractFailed, Detail = requires of Long: s != \"a::b\" (a::b != a::b) } at 3\nRuntimeError { Kind = CalleeCrashed, Detail =  } at 24\n1\n";

    private const string Thrown = """
        data Worn(int Page)

        pub int Long(string s) requires s != "a::b" {
            return s.Bytes.Count
        }

        pub int Tears() {
            if Long("a") == 1 {
                throw Worn(3)
            }

            return 0
        }

        actor Counter {
            pub int Next() {
                if Long("ab") == 3 {
                    return 1
                }
                throw "no number"
            }
        }

        pub int Fails() => (spawn Counter()).Next()
        """;

    private const string Words = """
        pub data Word(string Text)

        // the folder's own, beside the other's
        string Mark() => "!"

        pub string Trim(string s) => "{s.Trim()}{Mark()}"
        """;

    [Fact]
    public void A_folder_inside_the_project_is_a_namespace_whose_names_a_file_reaches_by_its_use_lines()
    {
        // three folders and the program declare `Trim`, and two folders `Mark`: each file means its own, and `as` tells two folders of one name apart
        var shop = Shop(("project.kz", ""),
            ("main.kz", """
                use text
                use a/util
                use b/util as other

                data Row(Word Of, int Count)

                string Trim(string s) => "own {s}"

                Word w = text.Word("one")
                print(Row(w, 2))
                print(Trim(" x "))
                print(text.Trim(" x "))
                print("{util.Trim(" x ")} {other.Trim(" x ")}")
                print(text.Word("a") == Word("a"))
                """),
            ("text/words.kz", Words),
            ("a/util/trim.kz", "use text\n\npub string Trim(string s) => \"a {text.Trim(s)}\"\n"),
            ("b/util/trim.kz", "pub string Trim(string s) => \"b {Mark()}\"\n"),
            ("b/util/more.kz", "string Mark() => \"mark of b\"\n"));
        const string said = "Row { Of = Word { Text = one }, Count = 2 }\nown  x \nx!\na x! b mark of b\ntrue\n";
        Assert.Equal((0, said, ""), Kurz(null, "run", shop));
        Assert.Equal((0, said, ""), Kurz(null, "run", "--release", shop));
    }

    [Fact]
    public void A_name_behind_a_folder_stands_wherever_a_name_can()
    {
        var shop = Shop(("project.kz", ""),
            ("main.kz", """
                use shapes as s

                data Row([s.Tag] int Id, [Tag] int Of, int Count)

                double Area(s.Any a) => match a {
                    s.Circle c => c.R
                    s.Square => 1.0
                }

                string Said(s.Colour c) => match c {
                    s.Colour.Red => "red"
                    s.Colour.Green => "green"
                }

                string Found(int n) {
                    c = s.Find(n) else {
                        s.NotThere e => return "nothing: {e}"
                    }
                    return "{c.R}"
                }

                class Round(double r) : s.Base {
                    pub override double Area() => r * 2.0
                }

                int Tagged<T>() {
                    mut n = 0
                    for f in T.Fields {
                        if f.Has<s.TagAttribute>() {
                            n = n + 1
                        }
                    }
                    return n
                }

                print(Area(s.Circle(3.0)) + Area(s.Square(3.0)))
                print("{Said(s.Colour.Red)} {Found(0)} {Found(1)}")
                print(s.Box.Of<int>(4).Held)
                print(s.Box<List<s.Circle>>([s.Circle(1.0)]))
                print(Round(2.0).Told())
                print(Tagged<Row>())
                many = List<s.Colour>()
                print(many.Count)

                // an actor, with its type arguments, under the policy of its crash
                counter = spawn s.Counter(3)
                print(counter.Next())
                kept = spawn s.Shelf<int>(5) on crash stop
                print(kept.Top())

                // a variable with the name of a function of the folder is the variable, in every statement after it
                area = 7
                if area > 6 {
                    print("{area} {s.area(2)}")
                }
                each = (int n) => n + area
                print(each(1))
                """),
            ("shapes/shapes.kz", """
                pub actor Counter(mut int N) {
                    pub int Next() {
                        N = N + 1
                        return N
                    }
                }

                pub actor Shelf<T: Crosses>(T Held) {
                    pub T Top() => Held
                }

                pub int area(int side) => side * side

                pub data TagAttribute : Attribute

                pub union Any(Circle, Square)

                pub data Circle(double R)

                pub data Square(double A)

                pub enum Colour { Red, Green }

                pub data NotThere

                pub Circle | NotThere Find(int n) {
                    if n == 0 {
                        return NotThere
                    }

                    return Circle(2.0)
                }

                pub data Box<T>(T Held) {
                    pub static Box<T> Of(T one) => Box<T>(one)
                }

                string Named() => "of the folder"

                pub class Base() {
                    pub virtual double Area() => 1.0

                    pub string Told() => "{Named()} {Area()}"

                    // hides the folder's function in the class (K7)
                    string Named() => "of the class"
                }
                """));
        Assert.Equal((0, "4\nred nothing: NotThere 2\n4\nBox { Held = [Circle { R = 1 }] }\nof the class 4\n2\n0\n4\n5\n7 4\n8\n", ""), Kurz(null, "run", shop));
    }

    [Theory]
    // the words are under test here beside the id and the line: which folder has the name, and what to write in its place
    // `use`: a folder that is not there, two of one name, and a name of the file's own folder
    [InlineData("use nowhere\n", 1, "unknown-name", "no folder `nowhere`")]
    [InlineData("use text\nuse a/text\n", 2, "redeclared", "`text` is `text` already, by the `use` at line 1 of main.kz: write `use a/text as ...`")]
    [InlineData("use text as t\nuse a/text as t\n", 2, "redeclared", "`t` is `text` already")]
    [InlineData("use text as Own\nint Own() => 1\n", 1, "redeclared", "`Own` is a function at line 2 of main.kz already")]
    // a name that every file sees is none that a folder can take in one file, by `as` or by the folder's own name
    [InlineData("use text as File\nprint(File.Exists(\"x\"))\n", 1, "redeclared", "`File` is a name that every file sees: write `use text as ...`")]
    [InlineData("use text as List\nprint(List.Trim(\"\"))\n", 1, "redeclared", "`List` is a name that every file sees")]
    [InlineData("use a/Path\nprint(1)\n", 1, "redeclared", "`Path` is a name that every file sees: write `use a/Path as ...`")]
    [InlineData("use text as t\nprint(text.Trim(\"\"))\n", 2, "unknown-name", "`text`")]
    // what a bare name means: a type of a folder in use, and no function
    [InlineData("use text\nprint(Trim(\"\"))\n", 2, "unknown-name", "`Trim` is a function of the folder `text`: write `text.Trim`")]
    [InlineData("print(Word(\"\"))\n", 1, "unknown-name", "`Word`")]
    [InlineData("use text\nuse a/text as t\nprint(Word(\"\"))\n", 3, "ambiguous-name", "`Word` is a type of `text` and of `a/text`: write `text.Word` or `t.Word`")]
    [InlineData("use text\nuse a/text as t\nmut Word? kept = null\nprint(kept == null)\n", 3, "ambiguous-name", "`Word` is a type of `text` and of `a/text`: write `text.Word`")]
    [InlineData("use text\nmut Kept? kept = null\nprint(kept == null)\n", 2, "not-visible", "`Kept` is for the files of the folder `text` alone")]
    [InlineData("use text\nmut text = 1\nprint(text)\n", 2, "redeclared", "`text` is the folder `text`, which the file uses")]
    [InlineData("use text\nprint(text.Nothing())\n", 2, "unknown-name", "the folder `text` has no declaration `Nothing`")]
    [InlineData("use text\ntext.Trim x = 1\n", 2, "unknown-name", "the folder `text` has no type `Trim`")]
    [InlineData("use text\ntext = 1\nprint(text)\n", 2, "redeclared", "`text` is the folder `text`, which the file uses")]
    [InlineData("use text\nWord = 1\nprint(Word)\n", 2, "redeclared", "`Word` is a type of the folder `text`, which the file uses")]
    [InlineData("use text\nword = text.Word(\"\")\nprint(spawn word.Text())\n", 3, "syntax", "`Text` is behind a value")]
    [InlineData("use text\nprint(spawn text.Word(\"\"))\n", 2, "type-mismatch", "`text.Word` is no actor")]
    // F9: what a folder keeps to itself, a type among it wherever its value would come out
    [InlineData("use text\nprint(text.Mark())\n", 2, "not-visible", "`Mark` is for the files of the folder `text` alone")]
    [InlineData("use text\nprint(text.Kept(1))\n", 2, "not-visible", "`Kept` is for the files of the folder `text` alone")]
    [InlineData("use text\nprint(Kept(1))\n", 2, "not-visible", "`Kept` is for the files of the folder `text` alone")]
    [InlineData("use text\nk = text.Fresh()\n", 2, "not-visible", "a `Kept` is for the files of the folder `text` alone, and `Fresh` gives one")]
    [InlineData("use text\nprint(text.All().Count)\n", 2, "not-visible", "a `Kept` is for the files of the folder `text` alone, and `All` gives one")]
    [InlineData("use text\nint Reads<T>() {\n    match T.Kind {\n        TypeKind.Data => return 1\n        else => return text.All().Count\n    }\n}\nprint(Reads<int>())\n", 5, "not-visible", "`All` gives one")] // a copy for a type
    [InlineData("use text\nprint(text.Holder().Inner)\n", 2, "not-visible", "`internal`")]
    [InlineData("use text\nclass Own : text.Holder {\n    pub int Two() => Inner\n}\n", 3, "not-visible", "`Inner`")]
    [InlineData("use text\nprint(text.Twice(1, 2))\n", 2, "argument-mismatch", "the call passes 2 arguments to 1 parameter")] // the overload without `pub` is none of another folder's
    public void A_name_that_a_file_does_not_see_says_why(string main, int line, string id, string text)
    {
        const string kept = "\ndata Kept(int N)\n\npub Kept Fresh() => Kept(1)\n\npub List<Kept> All() => [Kept(1)]\n\npub class Holder() {\n    internal int Inner => 1\n}\n\npub int Twice(int n) => Twice(n, 2)\n\nint Twice(int n, int by_) => n * by_\n";
        var error = Assert.Single(Refused([], ("main.kz", main), ("text/words.kz", Words + kept), ("a/text/words.kz", "pub data Word(int N)\n"), ("a/Path/one.kz", "pub int One() => 1\n")));
        Assert.StartsWith($"main.kz:{line}: {id}: ", error, StringComparison.Ordinal);
        Assert.Contains(text, error, StringComparison.Ordinal);
    }

    [Theory]
    // K7: a member that the class shows hides the function, an overload without `pub` beside it or in a class between them among the rest
    [InlineData("pub class A() {\n    pub int F(int n) => n + 1\n    int F(string s) => 5\n}\n", "2", "2")]
    [InlineData("pub class B() {\n    pub int F(int n) => n + 1\n}\npub class A() : B {\n    int F(string s) => 5\n}\n", "2", "2")]
    [InlineData("pub class A() {\n    prot int F(int n) => n + 1\n}\n", "2", "2")]
    // F9: one without `pub` hides it in the class's own folder, as it does in one file, and is none that another folder knows
    [InlineData("pub class A() {\n    int F(string s) => 5\n}\n", "not-visible: `F` of `A` is private to its class", "101")]
    [InlineData("pub class A() {\n    internal int F(int n) => n + 1\n}\n", "2", "101")]
    [InlineData("pub class A() {\n    int G() => 5\n}\n", "101", "101")]
    public void A_name_alone_in_a_derived_class_means_in_a_folder_what_it_means_in_one_file(string classes, string together, string apart)
    {
        const string own = "int F(int n) => n + 100\n";
        const string derived = " {\n    pub int Call() => F(1)\n}\n";
        Said(together, ("main.kz", $"{classes}{own}class K() : A{derived}print(K().Call())\n"));
        Said(together, ("main.kz", "use a\nprint(a.K().Call())\n"), ("a/x.kz", $"{classes}{own}pub class K() : A{derived}"));
        Said(apart, ("main.kz", "use a\nprint(a.K().Call())\n"), ("a/x.kz", $"use c\n{own}pub class K() : c.A{derived}"), ("c/x.kz", classes));
        // each base by its own folder: one of the class's folder behind a class of another one
        Said(together, ("main.kz", "use a\nprint(a.K().Call())\n"), ("a/x.kz", $"use c\n{classes}{own}pub class K() : c.M{derived}"), ("c/x.kz", "use a\npub class M() : a.A { }\n"));
        Said(apart, ("main.kz", "use a\nprint(a.K().Call())\n"), ("a/x.kz", $"use c\n{own}pub class K() : c.M{derived}"), ("c/x.kz", $"{classes}pub class M() : A {{ }}\n"));
    }

    /// <summary>What a program of these files prints, or the start of its one error's text.</summary>
    private void Said(string expected, params (string Name, string Text)[] files)
    {
        var shop = Shop([("project.kz", ""), .. files]);
        var (code, output, error) = Kurz(null, "run", shop);
        Directory.Delete(shop, recursive: true);
        if (expected.Contains(':', StringComparison.Ordinal))
        {
            Assert.Equal((1, ""), (code, output));
            Assert.Contains(expected, Assert.Single(error.Split('\n', StringSplitOptions.RemoveEmptyEntries)), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal((0, expected + "\n", ""), (code, output, error));
        }
    }

    [Fact]
    public void A_folder_s_name_before_a_type_is_the_folder_beside_a_member_of_that_name_and_the_member_in_a_value()
    {
        Said("Line { text = Word { Text = a } } a", ("main.kz", "use text\n\ndata Line(text.Word text) {\n    pub string Told() => text.Text\n}\n\nl = Line(text.Word(\"a\"))\nprint(\"{l} {l.Told()}\")\n"), ("text/words.kz", Words));
    }

    [Fact]
    public void A_project_whose_own_folder_has_no_file_is_read_and_its_tests_run()
    {
        var shop = Shop(("project.kz", ""), ("text/words.kz", "pub int Two(int n) => n * 2\n\ntest \"two\" {\n    check Two(2) == 4\n}\n"));
        Assert.Equal((0, "test \"two\" ... ok\n1 test: 1 passed, 0 failed, 0 not run\n", ""), Kurz(null, "test", "--seed", "1", shop));
    }

    [Fact]
    public void The_text_of_a_const_assert_keeps_the_character_that_joins_a_folder_and_a_name()
    {
        // in the text itself, in the value of a hole, a string and a `char`, and beside a type of a folder, whose front goes
        foreach (var mark in new[] { "\\u0001", "{\"\\u0001\"}", "{'\\u0001'}" })
        {
            Assert.EndsWith("main.kz:2: const-assert-failed: x\\u00011_b end (T37)", Assert.Single(Refused([], ("main.kz", $"use text\nconst assert(1 == 2, \"x{mark}1_b end\")\n"), ("text/words.kz", Words))), StringComparison.Ordinal);
        }
        Assert.EndsWith("`Kept<Word>`: Word a\\u0001b (the `const assert` in `Kept`, T37)", Assert.Single(Refused([],
            ("main.kz", "use text\nvoid Kept<T>(T of) {\n    const assert(1 == 2, \"{T} a\\u0001b\")\n}\nKept(text.Word(\"\"))\n"), ("text/words.kz", Words))), StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_sees_its_own_names_and_none_of_the_program_that_uses_it()
    {
        // a value of a hidden type goes on inside its folder, and one that a generic function of the folder holds for its caller is the caller's
        Assert.Equal((0, "[Own { N = 1 }] 3\n", ""), Kurz(null, "run", Shop(("project.kz", ""),
            ("main.kz", "use text\n\ndata Own(int N)\n\nprint(\"{text.Twice(Own(1))} {text.Count()}\")\n"),
            ("text/words.kz", "data Kept(int N)\n\nList<Kept> All() => [Kept(3)]\n\npub int Count() => All()[0].N\n\npub List<T> Twice<T>(T one) => [one]\n"))));

        // a generic function that reads the fields of its caller's type holds the hidden types among them for it
        Assert.Equal((0, "Row Of: Own { N = 1 } Count: 2\n", ""), Kurz(null, "run", Shop(("project.kz", ""),
            ("main.kz", "use text\n\ndata Own(int N)\n\ndata Row(Own Of, int Count)\n\nprint(text.Shown(Row(Own(1), 2)))\n"),
            ("text/shown.kz", "pub string Shown<T>(T row) {\n    mut s = \"Row\"\n    for f in T.Fields {\n        held = f.Get(row)\n        s = \"{s} {f.Name}: {held}\"\n    }\n    return s\n}\n"))));

        // what code of a folder throws is held and told of in another, though its type is for the folder's own files, and no text has the folder
        var (code, output, error) = Kurz(null, "run", Shop(("project.kz", ""), ("main.kz", Reasons), ("text/words.kz", Thrown)));
        Assert.Equal((0, ReasonsPrint), (code, output));
        Assert.Contains(" Error Counter{", error, StringComparison.Ordinal);
        Assert.Contains("requires of Long: ", error, StringComparison.Ordinal);
        Assert.DoesNotContain("\u0001", error, StringComparison.Ordinal);

        // two folders use each other, by their types and by their functions
        Assert.Equal((0, "Page { Of = Book { Pages = 2 } } 3 2 1 0\n", ""), Kurz(null, "run", Shop(("project.kz", ""),
            ("main.kz", "use books\nuse pages\n\nprint(\"{pages.First(Book(2))} {books.Down(3)}\")\n"),
            ("books/book.kz", "use pages\n\npub data Book(int Pages) {\n    pub Page Front() => Page(this)\n}\n\npub string Down(int n) => n == 0 ? \"0\" : \"{n} {pages.Down(n)}\"\n"),
            ("pages/page.kz", "use books\n\npub data Page(Book Of)\n\npub Page First(Book b) => b.Front()\n\npub string Down(int n) => books.Down(n - 1)\n"))));

        var refused = Refused([], ("main.kz", "use text\n\nint Own() => 1\n\nprint(text.Up())\n"),
            ("text/a.kz", "pub int Up() => Own()\n"), ("text/b.kz", "int Down(int Own) => Own\n"), ("text/c.kz", "print(1)\nprint(2)\nx = 3\n"), ("text/d.kz", "keyword twice <int id> {\n    print(id)\n}\n"));
        Assert.Collection(refused,
            e => Assert.StartsWith("text/a.kz:1: unknown-name: ", e, StringComparison.Ordinal),
            e => Assert.StartsWith("text/b.kz:1: not supported: ", e, StringComparison.Ordinal),
            e => Assert.StartsWith("text/c.kz:1: second-top-level: ", e, StringComparison.Ordinal),
            e => Assert.StartsWith("text/d.kz:1: not supported: ", e, StringComparison.Ordinal));
    }

    [Fact]
    public void What_a_running_program_says_of_a_name_has_no_folder_and_a_text_with_two_colons_stays_whole()
    {
        // a trace, a crash's place and the text of a value; the error of the compiler names the folder where two declare the name
        var shop = Shop(("project.kz", ""),
            ("main.kz", "use a/util\n\nprint(util.Of(util.Word(\"x\")))\nprint(\"a::b\")\nprint(util.Of(util.Word(\"\")))\n"),
            ("a/util/word.kz", "pub data Word(string Text)\n\ndata Pair<T>(T First)\n\npub string Of(Word w) => \"{Pair(w)} {First(Pair(w), w.Text)}\"\n\nstring First<T>(Pair<T> p, string text) {\n    if text == \"\" {\n        throw \"a::b\"\n    }\n\n    return text\n}\n"));
        var (code, output, error) = Kurz(null, "run", shop);
        Assert.Equal((1, "Pair { First = Word { Text = x } } x\na::b\n"), (code, output));
        Assert.Equal($"error: thrown at {shop}/a/util/word.kz:9:\na::b\n"
            + (OperatingSystem.IsLinux() ? $"  at First<Word> in {shop}/a/util/word.kz:9\n  at Of in {shop}/a/util/word.kz:5\n  at main in {shop}/main.kz:5\n" : string.Empty), error);

        // the name of a case, a constant that the code reads (T33)
        Said("Word 1, int 2, Word", ("main.kz", "use text\n\nunion Part([DataId(Number: 1)] text.Word, [DataId(Number: 2)] int)\n\nstring Cases<T>() {\n    mut said = \"\"\n    for c in T.Cases {\n        said = \"{said}{c.Name} {c.Attribute<DataIdAttribute>()?.Number ?? 0}, \"\n    }\n\n    return said\n}\n\nstring First<T>() {\n    for c in T.Cases {\n        return c.Name\n    }\n\n    return \"\"\n}\n\nprint(\"{Cases<Part>()}{First<Part>()}\")\n"),
            ("text/words.kz", Words));

        var wrong = Refused([], ("main.kz", "use a/util\nuse text\nutil.Word w = text.Word(\"a::b\")\nprint(w)\n"), ("a/util/word.kz", "pub data Word(int N)\n"), ("text/words.kz", Words));
        Assert.Contains("a `text.Word` where an `util.Word` is required", Assert.Single(wrong), StringComparison.Ordinal);
        wrong = Refused([], ("main.kz", "use a/text as t\nuse text\nt.Word w = text.Word(\"x\")\nprint(w)\n"), ("a/text/word.kz", "pub data Word(int N)\n"), ("text/words.kz", Words));
        Assert.Contains("a `text.Word` where an `a/text.Word` is required", Assert.Single(wrong), StringComparison.Ordinal);
        Assert.Contains("a `Word` where an `int` is required", Assert.Single(Refused([], ("main.kz", "use text\nint w = text.Word(\"\")\nprint(w)\n"), ("text/words.kz", Words))), StringComparison.Ordinal);
    }

    [Fact]
    public void A_query_in_a_file_of_a_folder_gives_rows_with_fields_of_their_own()
    {
        // issue K1413: two files of the folder and the program's own file select the same names; the type of a row has no name a program can write (Q7), so no folder stands in front of it
        const string Main = "use shop\n\nall = [shop.User(1, 2), shop.User(2, 9)]\nprint(shop.Old(all))\nprint(shop.Young(all))\nprint(from u in all select { u.Id, After = \"x\" })\n";
        const string User = "pub data User(int Id, int Age)\n\n";
        Said("1 2 [{ Id = 1, After = 2 }]\n{ Id = 1, After = 3 } 11\n[{ Id = 1, After = x }, { Id = 2, After = x }]",
            ("main.kz", Main),
            ("shop/old.kz", User + "pub string Old(List<User> all) {\n    got = from u in all where u.Age < 9 select { u.Id, After = u.Age }\n    return \"{got.Count} {got[0].After} {got}\"\n}\n"),
            ("shop/young.kz", "pub string Young(List<User> all) {\n    got = from u in all order by u.Age select { u.Id, After = u.Age + 1 }\n    return \"{got[0]} {from u in all select u.Age aggregate 0, (a, b) => a + b}\"\n}\n"));
        Said("shop/old.kz:5: type-mismatch: a `{ int Id, int After }` is returned where the result is an `int`",
            ("main.kz", "use shop\nprint(shop.Old([shop.User(1, 2)]))\n"),
            ("shop/old.kz", User + "pub int Old(List<User> all) {\n    got = from u in all select { u.Id, After = u.Age }\n    return got[0]\n}\n"));
    }

    [Fact]
    public void The_tests_the_samples_and_the_mocks_of_a_folder_inside_the_project_run()
    {
        var shop = Shop(("project.kz", ""),
            ("main.kz", "use mail\n\nprint(1)\n\nclass Morning() {\n    pub int Hour() => 8\n\n    internal string Zone() => \"cet\"\n}\n\ntest \"a::b\" {\n    mock Clock with Morning\n    check mail.Told() == \"8 cet\"\n}\n"),
            ("mail/clock.kz", "use mail/zone\n\npub class Clock() {\n    pub int Hour() => 23\n\n    internal string Zone() => zone.Name()\n}\n\n/// Says the hour.\n/// ```\n/// check Told() == \"23 {zone.Name()}\"\n/// ```\npub string Told() => \"{Clock().Hour()} {Clock().Zone()}\"\n\ntest \"told\" {\n    check Told() == \"23 utc\"\n}\n"),
            ("mail/zone/zone.kz", "pub string Name() => \"utc\"\n"),
            ("my-notes/n.kz", "test \"in a folder that no `use` can name\" {\n    check One() == 1\n}\n\nint One() => 1\n"));
        var (code, output, error) = Kurz(null, "test", "--seed", "1", shop);
        Assert.Equal((0, ""), (code, error));
        Assert.Equal($"test \"told\" ... ok\ntest \"a::b\" ... ok\ntest \"in a folder that no `use` can name\" ... ok\ntest {shop}/mail/clock.kz: \"Told (line 10)\" ... ok\n4 tests: 4 passed, 0 failed, 0 not run\n", output);
    }

    /// <summary>
    /// F10: two links in a project that holds the folders <c>text</c> and <c>other/deep</c>, one to a folder whose file is no source and one that leads back to
    /// the project; none on Windows, where a link takes a right that an account may lack.
    /// </summary>
    internal static void Link(string shop)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Path.Combine(shop, "linked"), Path.Combine(shop, "other", "deep"));
            Directory.CreateSymbolicLink(Path.Combine(shop, "text", "round"), shop);
        }
    }

    [Fact]
    public void A_folder_with_a_project_of_its_own_and_one_whose_name_starts_with_a_dot_are_none_of_the_program()
    {
        var shop = Shop(("project.kz", ""), ("main.kz", "use text\n\nprint(text.One())\n"), ("text/one.kz", "pub int One() => 1\n"), ("text/.kept/x.kz", "no source"),
            (".git/x.kz", "no source"), ("other/project.kz", ""), ("other/x.kz", "no source"), ("other/deep/x.kz", "no source"), ("empty/notes.txt", "no source"));
        Link(shop);
        Assert.Equal((0, "1\n", ""), Kurz(null, "run", shop));
        foreach (var name in new[] { "other", "empty", "nowhere" })
        {
            File.WriteAllText(Path.Combine(shop, "main.kz"), $"use {name}\n\nprint(1)\n");
            Assert.StartsWith($"{shop}/main.kz:1: unknown-name: ", Kurz(null, "run", shop).Error, StringComparison.Ordinal);
        }

        // a file named alone has no folders
        Assert.StartsWith($"{shop}/main.kz:1: unknown-name: ", Kurz(null, "run", shop + "/main.kz").Error, StringComparison.Ordinal);
    }
}
