using System.Reflection;
using System.Text;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// S43: the files a program takes into its executable. A corpus case is one file beside other cases, so what a path reaches, what a folder
/// leaves out and how often the bytes stand in the executable stand here.
/// </summary>
public sealed class EmbedTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-embed-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Put(string name, params byte[] bytes)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>The files every program here may name.</summary>
    private void Site()
    {
        Put("site/page.html", "<p>Grüße</p>\r\n"u8.ToArray());
        Put("site/data.bin", 0, 1, 255, (byte)'"', (byte)'\\');
        Put("site/css/a.css", "a {}"u8.ToArray());
        Put("site/none.txt");
        Put("site/.env", "secret"u8.ToArray());
        Put("site/.git/config", "secret"u8.ToArray());
        Put("bad.txt", [(byte)'a', (byte)'\n', 255]);
        Directory.CreateDirectory(Path.Combine(root, "empty"));
    }

    private Compilation Compiled(string text) =>
        Builder.Compile(SourceText.FromString("main.kz", text).From(Path.Combine(root, "main.kz")), [], toolchain.Runtime, testBuild: true);

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    [Fact]
    public void A_program_prints_the_files_of_the_build_wherever_it_runs()
    {
        Site();
        File.WriteAllText(Path.Combine(root, "main.kz"), """
            text = File.EmbedText("site/page.html")
            print("{text.Bytes.Count} {text.EndsWith("</p>\r\n")}")
            print(File.Embed("site/data.bin"))
            files = Directory.Embed("site")
            mut names = List<string>()
            for name, bytes in files {
                names.Add("{name} {bytes.Count}")
            }
            names.Sort()
            print(names)
            print("{File.EmbedText("site/none.txt") == ""} {File.Embed("site/.env").Count} {Directory.Embed("empty").Count}")
            // a string made of the bytes shares them, and ends as a literal does
            print("{string.FromUtf8Lossy(File.Embed("site/page.html")) == text} {string.FromUtf8Lossy(files["css/a.css"] ?? [])} {string.FromUtf8Lossy(File.Embed("site/none.txt")) == ""}")
            """);
        var program = Path.Combine(root, OperatingSystem.IsWindows() ? "main.exe" : "main");
        var (built, _, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "build", Path.Combine(root, "main.kz"), "-o", program], null, TimeSpan.FromMinutes(2));
        Assert.Equal((0, string.Empty), (built, error));
        Directory.Delete(Path.Combine(root, "site"), recursive: true);
        var (code, output, _) = Processes.Capture(program, [], Path.Combine(root, "empty"), TimeSpan.FromMinutes(1));
        Assert.Equal((0, "16 true\n[0, 1, 255, 34, 92]\n[css/a.css 4, data.bin 5, none.txt 0, page.html 16]\ntrue 6 0\ntrue a {} true\n"),
            (code, output.Replace("\r\n", "\n", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("File.Embed(\"../main.kz\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"site/../bad.txt\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"/etc/hostname\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"C:page.html\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"site\\\\page.html\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"./bad.txt\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"site//page.html\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"\")", "a path stays in the folder of this file")]
    [InlineData("Directory.Embed(\".\")", "a path stays in the folder of this file")]
    [InlineData("File.Embed(\"none.txt\")", "the folder of this file holds no `none.txt` (")]
    [InlineData("File.Embed(\"site/none.html\")", "`site` holds no `none.html` (")]
    [InlineData("File.Embed(\"site/Page.html\")", "`site` holds no `Page.html`, but `page.html` (")]
    [InlineData("File.Embed(\"bad.txt/a\")", "`bad.txt` is no folder (")]
    [InlineData("File.Embed(\"site\")", "it is a folder, which `Directory.Embed` takes (")]
    [InlineData("Directory.Embed(\"bad.txt\")", "it is a file, which `File.Embed` takes (")]
    [InlineData("File.EmbedText(\"bad.txt\")", "line 2 of it holds a byte that is no UTF-8")]
    [InlineData("File.Embed(name)", "`File.Embed` takes its path as a literal with no hole")]
    [InlineData("Directory.Embed(\"{name}\")", "`Directory.Embed` takes its path as a literal with no hole")]
    public void A_path_that_leads_nowhere_or_elsewhere_stops_the_build_at_the_call(string call, string why)
    {
        Site();
        var compilation = Compiled($"name = \"site\"\nprint(name)\nprint({call})\n");
        var error = Assert.Single(compilation.Diagnostics.Sorted);
        Assert.Equal(("not-embedded", 3), (error.Id, error.Line));
        Assert.Contains(why, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_link_is_refused_on_the_way_at_the_end_and_inside_a_folder()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // where a link takes a right that the account of a run may lack
        }

        Site();
        Directory.CreateSymbolicLink(Path.Combine(root, "way"), Path.Combine(root, "site"));
        File.CreateSymbolicLink(Path.Combine(root, "end.txt"), "/etc/hostname");
        File.CreateSymbolicLink(Path.Combine(root, "empty", "inside.txt"), "/etc/hostname");
        foreach (var (call, why) in new[] { ("File.Embed(\"way/page.html\")", "`way` is a link"), ("File.Embed(\"end.txt\")", "`end.txt` is a link"), ("Directory.Embed(\"empty\")", "`inside.txt` in it is a link") })
        {
            var error = Assert.Single(Compiled($"print({call})\n").Diagnostics.Sorted);
            Assert.Equal("not-embedded", error.Id);
            Assert.Contains(why, error.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>S43, J4: the keyword's file writes a template's path, wherever a use stands, and its error is the declaration's (E1).</summary>
    [Fact]
    public void A_path_in_a_template_is_the_keywords_own_and_its_error_stands_at_the_declaration_alone()
    {
        Site();
        Compilation Granted(string text) =>
            Builder.Compile(SourceText.FromString("main.kz", text).From(Path.Combine(root, "main.kz")), ["keywords"], toolchain.Runtime, testBuild: true);
        const string Says = "keyword page <string name> {\n    print(name)\n    print(File.EmbedText(\"site/none.html\"))\n}\npage \"a\"\npage \"b\"\n";
        var error = Assert.Single(Granted(Says).Diagnostics.Sorted);
        Assert.Equal((3, "not-embedded"), (error.Line, error.Id));
        Assert.Contains("c\"a {}\"", Granted(Says.Replace("none.html", "css/a.css", StringComparison.Ordinal)).Program!.Ir, StringComparison.Ordinal);
        error = Assert.Single(Granted("keyword page <string text> {\n    print(text)\n}\npage File.EmbedText(\"site/none.html\")\n").Diagnostics.Sorted);
        Assert.Equal((4, "not-embedded"), (error.Line, error.Id));
    }

    [Fact]
    public void Pure_code_and_the_condition_of_a_when_take_files_in_and_a_text_holds_its_byte_order_mark()
    {
        Site();
        Put("mark.txt", 0xEF, 0xBB, 0xBF, (byte)'a');
        var ir = Compiled("""
            pure int Size() => File.Embed("site/data.bin").Count

            actor Room {
                pub int Enter(int n) when n < File.Embed("site/data.bin").Count => n + Size()
            }

            room = spawn Room()
            print("{room.Enter(1)} {File.EmbedText("mark.txt")}")
            """).Program!.Ir;
        Assert.Contains("c\"\\EF\\BB\\BFa\"", ir, StringComparison.Ordinal);
    }

    [Fact]
    public void The_bytes_stand_in_the_module_once_however_many_calls_and_files_give_them()
    {
        Site();
        Put("site/copy.bin", 0, 1, 255, (byte)'"', (byte)'\\');
        var ir = Compiled("""
            int Same<T>(T x) => File.Embed("site/data.bin").Count
            print("{Same(1)} {Same("a")} {File.Embed("site/data.bin").Count} {Directory.Embed("site").Count}")
            """).Program!.Ir;
        Assert.Equal(1, Count(ir, "[5 x i8] c\"\\00\\01\\FF\\22\\5C\""));
        Assert.Equal(1, Count(ir, "c\"a {}\""));
        Assert.DoesNotContain("secret", ir, StringComparison.Ordinal);
    }

    [Fact]
    public void A_path_counts_from_the_file_that_writes_the_call_and_from_the_current_folder_in_a_text()
    {
        Put("shop/project.kz");
        Put("shop/main.kz", "use inner\nprint(inner.Told())\nprint(File.EmbedText(\"told.txt\"))\n"u8.ToArray());
        Put("shop/told.txt", "outer"u8.ToArray());
        Put("shop/inner/a.kz", "pub string Told() => File.EmbedText(\"told.txt\")\n"u8.ToArray());
        Put("shop/inner/told.txt", "inner"u8.ToArray());
        var elsewhere = Directory.CreateDirectory(Path.Combine(root, "elsewhere")).FullName;
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "run", Path.Combine(root, "shop")], elsewhere, TimeSpan.FromMinutes(2));
        Assert.Equal((0, "inner\nouter\n", string.Empty), (code, output.Replace("\r\n", "\n", StringComparison.Ordinal), error));

        (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "exec", "print(File.EmbedText(\"told.txt\"))"], Path.Combine(root, "shop"), TimeSpan.FromMinutes(2));
        Assert.Equal((0, "outer\n", string.Empty), (code, output.Replace("\r\n", "\n", StringComparison.Ordinal), error));
    }

    /// <summary>A program in <c>shop</c> beside the folder <c>pages</c>, which its <c>project.kz</c> names by <paramref name="lines"/>.</summary>
    private void Shop(string lines, string main, string inner)
    {
        Put("pages/a.html", "page"u8.ToArray());
        Put("pages/css/b.css", "b {}"u8.ToArray());
        Put("bad.txt", 1);
        Put("shop/project.kz", Encoding.UTF8.GetBytes(lines));
        Put("shop/main.kz", Encoding.UTF8.GetBytes(main));
        Put("shop/inner/a.kz", Encoding.UTF8.GetBytes(inner));
    }

    /// <summary>What the build says of <c>shop</c>, empty where it takes it.</summary>
    private string Said()
    {
        using var said = new StringWriter();
        if (new ProgramPath(Path.Combine(root, "shop"), true).Read(said) is not { } source)
        {
            return said.ToString().Replace(Path.Combine(root, "shop"), "shop", StringComparison.Ordinal);
        }

        return string.Join('\n', Builder.Compile(source, source.Grants, toolchain.Runtime, testBuild: true).Diagnostics.Sorted.Select(d => d.At(source))).Replace(Path.Combine(root, "shop"), "shop", StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_outside_that_project_kz_names_is_read_by_every_file_of_the_program()
    {
        Shop("embed \"../pages\" as \"web\" // the site\n", "use inner\nprint(inner.Told())\nprint(File.EmbedText(\"web/a.html\"))\nfor name, bytes in Directory.Embed(\"web\") {\n    print(\"{name} {bytes.Count}\")\n}\n",
            "pub string Told() => File.EmbedText(\"web/css/b.css\")\n");
        var (code, output, error) = Processes.Capture(CommandTests.Host, [CommandTests.Dll, "run", "shop"], root, TimeSpan.FromMinutes(2));
        Assert.Equal((0, "b {}\npage\na.html 4\ncss/b.css 4\n", string.Empty), (code, output.Replace("\r\n", "\n", StringComparison.Ordinal), error));
    }

    /// <summary>H15: a program that names <c>Binary</c> is compiled with lines of <c>std/</c> behind its own, and it reads the folder outside as before them.</summary>
    [Fact]
    public void A_program_that_writes_its_types_as_bytes_reads_a_folder_outside_too()
    {
        Shop("embed \"../pages\" as \"web\"\n", "data User([DataId(Number: 1)] int Id)\nprint(Binary.Write(User(1)).Count)\nprint(File.EmbedText(\"web/a.html\"))\n", "pub int One() => File.Embed(\"web/a.html\").Count\n");
        Assert.Equal(string.Empty, Said());
    }

    /// <summary>Each property of a text but for its lines and files is the same with one more part behind it, so a property that is added to <see cref="SourceText"/> cannot stay behind.</summary>
    [Fact]
    public void A_text_with_one_more_part_keeps_all_that_its_project_gives_it()
    {
        var sample = new DocSample("a.kz", 1, "print(2)\n", null, null) { Name = "Add (line 1)" };
        var text = SourceText.FromFiles("shop", [SourceText.FromString("a.kz", "print(1)\n")], ["raw"], "allow raw\n", [new OutsideFolder("web", root)]).With(sample);
        var more = text.With(new SourcePart("std/std.kz", 0, 0, 0) { Library = true }, "print(3)\n");
        Assert.Equal(["a.kz", "a.kz", "std/std.kz"], more.Files.Select(f => f.Name));
        var kept = typeof(SourceText).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(p => p.Name is not ("Text" or "Files" or "LineCount" or "Embeds")).ToList();
        Assert.All(kept, p =>
        {
            var given = p.GetValue(text);
            Assert.False(given is null or false or "" or System.Collections.ICollection { Count: 0 }, $"the text of this test gives `{p.Name}` no value");
            Assert.Equal(given, p.GetValue(more));
        });
        Assert.Contains(kept, p => p.Name == nameof(SourceText.Outside));
    }

    [Theory]
    [InlineData("../none", "web", "`..` holds no `none`")]
    [InlineData("../Pages", "web", "`..` holds no `Pages`, but `pages`")]
    [InlineData("../pages/js", "web", "`../pages` holds no `js`")]
    [InlineData("none", "web", "the folder of the program holds no `none`")]
    [InlineData("../bad.txt", "web", "`../bad.txt` is no folder")]
    [InlineData("../pages/../pages", "web", "the path of a folder is written as names")]
    [InlineData("/etc", "web", "the path of a folder is written as names")]
    [InlineData("", "web", "the path of a folder is written as names")]
    [InlineData("../pages", "", "the name behind `as` is one name")]
    [InlineData("../pages", "a/b", "the name behind `as` is one name")]
    [InlineData("../pages", ".web", "the name behind `as` is one name")]
    [InlineData("../pages", "Inner", "`Inner` stands in the folder of the program")]
    public void A_line_that_names_no_folder_outside_is_an_error_at_that_line_whoever_reads_it(string path, string name, string why)
    {
        Shop($"allow raw\nembed \"{path}\" as \"{name}\"\n", "print(1)\n", "int One() => 1\n");
        Assert.StartsWith($"shop/project.kz:2: not-embedded: `{path}` is not taken in: {why}", Said(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_name_of_a_folder_outside_is_given_once_and_hides_nothing()
    {
        Shop("embed \"../pages\" as \"web\"\nembed \"../pages/css\" as \"web\"\n", "print(1)\n", "int One() => 1\n");
        Assert.StartsWith("shop/project.kz:2: not-embedded: `../pages/css` is not taken in: a line above it gives the name `web` (S43)", Said(), StringComparison.Ordinal);

        Shop("embed \"../pages\" as \"web\"\n", "print(File.EmbedText(\"web/none.html\"))\n", "int One() => File.Embed(\"web/a.html\").Count\n");
        Put("shop/inner/web/a.html");
        Assert.Equal("""
            shop/inner/a.kz:1: not-embedded: `web/a.html` is not taken in: `web` stands in the folder of this file, and a line of `project.kz` gives a folder outside that name (S43)
            shop/main.kz:1: not-embedded: `web/none.html` is not taken in: `web` holds no `none.html` (S43)
            """.ReplaceLineEndings("\n"), Said());
    }
}
