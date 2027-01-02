using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// H13, H14: a value written for the same build of a program and read back: that no bytes give a wrong value, a crash or a block that is not given
/// back, which builds are the same, and which types have no bytes. The values themselves are the corpus cases'.
/// </summary>
public sealed class SameBuildTests(Toolchain toolchain) : IClassFixture<Toolchain>, IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("kurz-same-build-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    private (int Code, string Output, string Error) Run(string text, string name, CheckedRuntime runtime)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        return (code, string.Join('|', output), error);
    }

    /// <summary>
    /// Each word of the bytes behind those in front, one after another, holds the place of each block and of each value beside one: a word that names a
    /// block, its label, its count and the parts of its items among them. A read gives a value, which writes and reads again as itself, or says
    /// that the bytes are damaged, and it says both, so that neither answer is the only one. Under the fenced allocator, where a byte read behind
    /// a block or after its end stops the program.
    /// </summary>
    [Fact]
    public void Whatever_place_a_word_of_the_bytes_holds_a_read_gives_a_whole_value_or_says_that_they_are_damaged()
    {
        const string Text = """
            data Chain(string Name, Chain? Next, Chain? Other)

            data Shape(string Name)
            data Circle(List<string> Names) : Shape
            data Square(Map<string, Shape> Held) : Shape

            union Json(int, string, List<Json>, Map<string, Json>)

            void Try<T>(string name, T value) {
                good = SameBuild.Write(value)
                mut values = 0
                mut alike = 0
                mut others = 0
                mut damaged = 0
                mut at = 64
                while at < good.Count {
                    for place in 0..<good.Count / 16 {
                        mut changed = good
                        for k in 0..<8 {
                            changed[at + k] = byte(k == 0 ? place * 16 & 255 : k == 1 ? place / 16 : 0)
                        }

                        match SameBuild.Read<T>(changed) {
                            T read => {
                                values = values + 1
                                alike = alike + (Same<T>(SameBuild.Write(read)) ? 1 : 0)
                            }
                            OtherBuild => others = others + 1
                            Invalid => damaged = damaged + 1
                        }
                    }

                    at = at + 8
                }

                print("{name}: {values > 0} {values == alike} {others} {damaged > 0}")
            }

            bool Same<T>(Bytes written) {
                match SameBuild.Read<T>(written) {
                    T read => return SameBuild.Write(read) == written
                    OtherBuild => return false
                    Invalid => return false
                }
            }

            last = Chain("c", null, null)
            Try("chain", Chain("a", Chain("b", last, last), last))
            names = ["x", "y"]
            mut held = Map<string, Shape>()
            held["one"] = Circle("c", names)
            List<Shape> shapes = [Circle("d", names), Square("s", held)]
            Try("shapes", shapes)
            mut fields = Map<string, Json>()
            fields["a"] = 1
            fields["b"] = "text"
            List<Json> items = [fields, "text", 3]
            Json json = [items, fields, items]
            Try("json", json)

            """;
        foreach (var (name, runtime) in new[] { ("plain", toolchain.Runtime), ("fenced", ListTests.Fenced) })
        {
            Assert.Equal((0, "chain: true true 0 true|shapes: true true 0 true|json: true true 0 true", ""), Run(Text, "same-build-places-" + name, runtime));
        }
    }

    /// <summary>
    /// No block reaches itself: one that names itself or a block behind it is damaged, and so are bytes with a block that nothing names and a
    /// place at which no block starts, one inside a block, in front of the first and behind the last among them. The first two lines are the control: the
    /// places the changes stand at are those of the names, and the bytes as they were written give the value.
    /// </summary>
    [Fact]
    public void A_block_that_names_itself_or_one_behind_it_or_that_nothing_names_is_damaged()
    {
        const string Text = """
            data Chain(int Value, Chain? Next)

            string Read(Bytes given) {
                match SameBuild.Read<Chain>(given) {
                    Chain chain => return "{chain}"
                    OtherBuild => return "another build"
                    Invalid => return "damaged"
                }
            }

            // two blocks, the inner one first, behind the 64 bytes in front, and the value, the place of the outer one
            good = SameBuild.Write(Chain(1, Chain(2, null)))
            print("{good.Count} {good[128]} {good[112]} {good[80]}")
            print(Read(good))

            // the outer block names itself, the inner one the outer one, and the inner one itself
            for i in 0..2 {
                mut changed = good
                changed[[112, 80, 80][i]] = byte([96, 96, 64][i])
                print(Read(changed))
            }

            // the value names the inner block, so that nothing names the outer one, and then a place at which no block starts
            for place in [64, 72, 48, 128, 144] {
                mut changed = good
                changed[128] = byte(place)
                print(Read(changed))
            }

            """;
        Assert.Equal(
            (0, "144 96 64 0|Chain { Value = 1, Next = Chain { Value = 2, Next = null } }|" + string.Join('|', Enumerable.Repeat("damaged", 8)), ""),
            Run(Text, "same-build-itself", ListTests.Fenced));
    }

    /// <summary>A read gives back what it made of damaged bytes, wherever in them the damage stands, and a value once nothing holds it: 40,000 reads
    /// of 848 bytes each stand in a megabyte.</summary>
    [Fact]
    public void Reads_of_good_and_of_damaged_bytes_give_back_every_block_they_made()
    {
        const string Text = """
            data Shape(string Name)
            data Circle(List<string> Names) : Shape
            data Square(Map<string, Shape> Held) : Shape

            int Outcome(Bytes given) {
                match SameBuild.Read<List<Shape>>(given) {
                    List<Shape> read => return read.Count
                    OtherBuild => return 1
                    Invalid => return 2
                }
            }

            names = ["a longer name of a circle", "another one"]
            mut held = Map<string, Shape>()
            held["one"] = Circle("c", names)
            held["two"] = Shape("plain")
            List<Shape> shapes = [Circle("d", names), Square("s", held), Circle("c", ["x"])]
            bytes = SameBuild.Write(shapes)
            mut good = 0
            mut damaged = 0
            for i in 0..<20000 {
                mut changed = bytes
                changed[64 + i * 8 % (bytes.Count - 64)] = 255
                damaged = damaged + (Outcome(changed) == 2 ? 1 : 0)
                good = good + (Outcome(bytes) == 3 ? 1 : 0)
            }

            print("{bytes.Count} {good} {damaged > 10000}")

            """;
        Assert.Equal((0, "848 20000 true", ""), Run(Text, "same-build-given-back", ListTests.Bytes() with { Limit = 1048576 }));
    }

    /// <summary>Neither call walks a value by calls of itself: one 300,000 values deep, whose walk would take more than the 8 MiB of a stack at 28 bytes a level.</summary>
    [Fact]
    public void A_value_of_any_depth_is_written_and_read()
    {
        const string Text = """
            data Chain(int Value, Chain? Next)

            mut chain = Chain(0, null)
            for i in 1..300000 {
                chain = Chain(i, chain)
            }

            match SameBuild.Read<Chain>(SameBuild.Write(chain)) {
                Chain read => {
                    mut Chain? at = read
                    mut sum = 0L
                    while at != null {
                        sum = sum + at.Value
                        at = at.Next
                    }

                    print(sum)
                }
                OtherBuild => print("another build")
                Invalid => print("damaged")
            }

            """;
        Assert.Equal((0, "45000150000", ""), Run(Text, "same-build-deep", toolchain.Runtime));
    }

    private const string Keeper = """
        data Page(string Title, int Size, Map<string, int> Marks)

        if args[0] == "write" {
            mut marks = Map<string, int>()
            marks["a"] = 7
            File.WriteAll(args[1], SameBuild.Write(Page("start", Size(), marks))) else { IoError x => throw "{x}" }
        } else {
            bytes = File.ReadAll(args[1]) else { IoError x => throw "{x}" }
            match SameBuild.Read<Page>(bytes) {
                Page page => print("{page.Title} {page.Size} {page.Marks["a"] ?? 0}")
                OtherBuild => print("another build")
                Invalid => print("damaged")
            }
        }

        """;

    /// <summary>Builds the folder or the file, writes a page with the program and gives the path of the program and that of the bytes.</summary>
    private (string Program, string Bytes) Kept(string source, string name, params string[] options)
    {
        var program = Path.Combine(root, name + (OperatingSystem.IsWindows() ? ".exe" : ""));
        Assert.Equal((0, "", ""), CommandTests.Kurz(["build", .. options, source, "-o", program]));
        var bytes = Path.Combine(root, name + ".bytes");
        Assert.Equal((0, "", ""), Processes.Capture(program, ["write", bytes], root, TimeSpan.FromSeconds(30)));
        return (program, bytes);
    }

    private string Folder(string name, string size)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "project.kz"), "");
        File.WriteAllText(Path.Combine(folder, "main.kz"), Keeper.ReplaceLineEndings("\n"));
        File.WriteAllText(Path.Combine(folder, "size.kz"), $"int Size() => {size}\n");
        return folder;
    }

    private string Read(string program, string bytes)
    {
        var (code, output, error) = Processes.Capture(program, ["read", bytes], root, TimeSpan.FromSeconds(30));
        Assert.Equal((0, ""), (code, error));
        return output.TrimEnd();
    }

    /// <summary>
    /// The same sources built in two folders are one build, and so is one file under two names; a program with one other line, and the build for
    /// release beside the test build, are other builds. The bytes of a map with one entry are the same from two processes, whose keys of the hash
    /// differ, so that no hash stands in them.
    /// </summary>
    [Fact]
    public void The_same_sources_are_one_build_wherever_they_stand_and_another_line_or_a_release_build_is_another()
    {
        var one = Kept(Folder("one", "3"), "a");
        var two = Kept(Folder("two", "3"), "b");
        var other = Kept(Folder("other", "4"), "c");
        var release = Kept(Path.Combine(root, "one"), "d", "--release");
        Assert.Equal("start 3 7", Read(two.Program, one.Bytes));
        Assert.Equal("start 3 7", Read(one.Program, two.Bytes));
        Assert.Equal(File.ReadAllBytes(one.Bytes), File.ReadAllBytes(two.Bytes));
        Assert.Equal("another build", Read(other.Program, one.Bytes));
        Assert.Equal("another build", Read(release.Program, one.Bytes));
        Assert.Equal("start 3 7", Read(release.Program, release.Bytes)); // the control of the line before it

        var alone = Keeper.ReplaceLineEndings("\n") + "int Size() => 5\n";
        File.WriteAllText(Path.Combine(root, "first.kz"), alone);
        File.WriteAllText(Path.Combine(root, "second.kz"), alone);
        var first = Kept(Path.Combine(root, "first.kz"), "e");
        var second = Kept(Path.Combine(root, "second.kz"), "f");
        Assert.Equal("start 5 7", Read(second.Program, first.Bytes));
    }

    [Theory]
    [InlineData("print(SameBuild.Write(1, 2).Count)", "1 argument-mismatch: ")]
    [InlineData("print(SameBuild.Write().Count)", "1 argument-mismatch: ")]
    [InlineData("print(SameBuild.Write<int, int>(1).Count)", "1 syntax: ")]
    [InlineData("print(SameBuild.Write<int>(1L).Count)", "1 narrowing-conversion: ")]
    [InlineData("print(SameBuild.Write(null).Count)", "1 type-mismatch: ")]
    [InlineData("print(SameBuild.Write((int n) => n).Count)", "1 cannot-infer: ")]
    [InlineData("match SameBuild.Read<int>(\"a\") {\n    else => print(1)\n}", "1 type-mismatch: ")]
    [InlineData("match SameBuild.Read<void>(Bytes()) {\n    else => print(1)\n}", "1 void-type-argument: ")]
    [InlineData("print(SameBuild.Write(Command.New(\"a\")).Count)", "1 no-bytes: ")]
    [InlineData("print(SameBuild.Write([Sha256.New()]).Count)", "1 no-bytes: ")]
    [InlineData("void F(File f) {\n    print(SameBuild.Write(f).Count)\n}\n\nprint(1)", "2 no-bytes: ")]
    [InlineData("void F(TcpStream s) {\n    print(SameBuild.Write([s]).Count)\n}\n\nprint(1)", "2 no-bytes: ")]
    [InlineData("data Place(string Name, byte* At)\n\nvoid F(Place p) {\n    print(SameBuild.Write(p).Count)\n}\n\nprint(1)", "4 no-bytes: ")]
    [InlineData("class Owner(int N)\ndata Tag(string Label, weak Owner? Keeper)\n\nvoid F(Tag t) {\n    print(SameBuild.Write(t).Count)\n}\n\nprint(1)", "5 not supported: `SameBuild.Write` of `Tag`, where `Tag.Keeper` holds a `weak Owner?` (H14)")]
    [InlineData("interface Named {\n    string Name()\n}\n\nclass Box(Named Of)\nvoid F(Box b) {\n    print(SameBuild.Write(b).Count)\n}\n\nprint(1)", "7 no-bytes: ")]
    [InlineData("class Box(int N)\nprint(SameBuild.Write([Box(1)]).Count)", "2 not supported: `SameBuild.Write` of `List<Box>`, where a part of the value is a `Box` (H14)")]
    [InlineData("print(SameBuild.Write(Vector128.Create(1, 2, 3, 4)).Count)", "1 not supported: ")]
    [InlineData("mut t = TextBuilder()\nt.Append(\"a\")\nprint(SameBuild.Write(t).Count)", "3 not supported: ")]
    public void A_use_that_does_not_fit_is_refused(string text, string said)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text + "\n"), [], toolchain.Runtime, testBuild: true);
        var line = Assert.Single(compilation.Diagnostics.Sorted.Select(d => $"{d.Line} {(d.IsError ? d.Id : "not supported")}: {d.Message}"));
        Assert.StartsWith(said, line, StringComparison.Ordinal);
    }

    /// <summary>
    /// H14: the error names the field that leads to the part without bytes, in a second instance of a generic type that derives too, and in a
    /// copy of a generic function that function.
    /// </summary>
    [Theory]
    [InlineData("data Place(string Name, byte* At)\n\nvoid F(Place p) {\n    print(SameBuild.Write(p).Count)\n}\n\nprint(1)", "`Place.At`")]
    [InlineData("data Shape(string Name)\ndata Marked<T>(T Mark) : Shape\n\nprint(Marked(\"a\", 1).Mark)\nprint(Marked(\"b\", Secret(\"c\")).Name)\nprint(SameBuild.Write(Shape(\"d\")).Count)", "`Marked.Mark`")]
    [InlineData("int Size<T>(T value) => SameBuild.Write(value).Count\n\nf = () => 1\nprint(Size(1))\nprint(Size(f))", "`Size<")]
    [InlineData("bool Reads<T>(Bytes from) => match SameBuild.Read<T>(from) {\n    OtherBuild => false\n    Invalid => false\n    else => true\n}\n\nprint(Reads<int | Invalid>(Bytes()))", "`Reads<")]
    public void The_error_names_the_field_that_leads_to_the_part_and_the_function_whose_copy_lacks_it(string text, string named)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text + "\n"), [], toolchain.Runtime, testBuild: true);
        var error = Assert.Single(compilation.Diagnostics.Sorted);
        Assert.Equal(ErrorIds.NoBytes, error.Id);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
    }
}
