using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The decisions on links and permissions (S7, S8, S38, S39; design record, section 12) that no corpus case pins: what <c>File.Kind</c> says of a
/// path with a separator at its end, of a link to itself and of a path with a link on its way; the text of a link kept to the byte, up to the
/// longest one Linux takes, and given back after each call; what the two calls that delete refuse, on Windows the file of a running program, and how
/// they delete a read-only file there; the twelve permissions, each by its bit; and the byte of each architecture's <c>struct stat</c> the mode is
/// read at. Each program runs under the runtime of this machine and under the fenced allocator of <see cref="ListTests.Fenced"/>; on Windows, whose
/// links and answers the corpus's cases show, it is read alone, but for the one that deletes the file of a running program, which runs there alone.
/// </summary>
public sealed class LinkTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>The program built for this machine prints <paramref name="lines"/> under each of <paramref name="runtimes"/>, and leaves nothing behind.</summary>
    private void Ran(string text, string name, string[] lines, params CheckedRuntime[] runtimes)
    {
        foreach (var (runtime, at) in (runtimes.Length == 0 ? [toolchain.Runtime, ListTests.Fenced] : runtimes).Select((r, i) => (r, i)))
        {
            var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true);
            Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
            if (Builder.HostTarget == Target.Windows)
            {
                return;
            }

            var run = Toolchain.Run(toolchain.Build(compilation.Program, $"{name}-{at}"));
            Assert.Equal(lines, run.Output);
            Assert.Equal((0, ""), (run.Code, run.Error));
        }
    }

    [Fact]
    public void Kind_reads_the_last_name_of_a_path_itself_and_with_a_separator_after_it_what_a_link_leads_to() => Ran("""
        void Said(string path) {
            match File.Kind(path) {
                FileKind kind => print(kind)
                IoError e => print(e.Kind)
            }
        }

        void | IoError Kinds() {
            Directory.Create("kinds/dir")
            File.WriteAll("kinds/file", "1".Bytes)
            File.CreateSymbolicLink("kinds/to-file", "file")
            Directory.CreateSymbolicLink("kinds/to-dir", "dir")
            File.CreateSymbolicLink("kinds/lost", "none")
            File.CreateSymbolicLink("kinds/round", "round")
            for path in ["kinds/file", "kinds/dir", "kinds/to-file", "kinds/to-dir", "kinds/lost", "kinds/round", "/dev/null"] {
                Said(path)
            }

            for path in ["kinds/dir/", "kinds/to-dir/", "kinds/to-file/", "kinds/lost/", "kinds/round/"] {
                Said(path)
            }

            for path in ["kinds/to-dir/..", "kinds/none", "kinds/file/x", "", "kinds\0dir"] {
                Said(path)
            }

            for path in ["kinds/file", "kinds/to-file", "kinds/to-dir", "kinds/lost", "kinds/round"] {
                File.Delete(path)
            }

            Directory.Delete("kinds/dir")
            Directory.Delete("kinds")
        }

        Kinds() else {
            IoError e => print(e)
        }

        """, "link-kinds", ["File", "Directory", "Link", "Link", "Link", "Link", "Other",
            "Directory", "Directory", "NotADirectory", "NotFound", "FilesystemLoop",
            "Directory", "NotFound", "NotADirectory", "NotFound", "InvalidInput"]);

    /// <summary>A program that makes links of many texts and reads each, and then <c>ROUNDS</c> of a text of 4000 bytes.</summary>
    private const string Texts = """
        void | IoError Shown(string target) {
            File.CreateSymbolicLink("text", target) else {
                IoError e => {
                    print("{e.Kind} {e.Code} {e.Path}")
                    return
                }
            }
            read = File.LinkTarget("text")
            print("{read == target} {target.Bytes.Count}")
            File.Delete("text")
        }

        string Long(int count) {
            mut text = TextBuilder()
            for i in 0..<count {
                text.Append("t")
            }

            return "{text}"
        }

        void | IoError Texts() {
            for target in ["../a//b/", " two  words ", "Zürich/größe.txt", "..\\bills\\a", Long(4095), Long(4096), "", "a\0b"] {
                Shown(target)
            }

            for path in [".", "/dev/null", "none", "/dev/null/x", "a\0b"] {
                match File.LinkTarget(path) {
                    string target => print(target)
                    null => print("no link")
                    IoError e => print("{e.Kind} {e.Code}")
                }
            }

            for i in 0..<ROUNDS {
                File.CreateSymbolicLink("text", Long(4000))
                if File.LinkTarget("text") == null {
                    print("lost")
                }

                File.CreateSymbolicLink("text", Long(4000)) else {
                    IoError e => {}
                }
                File.Delete("text")
            }
        }

        Texts() else {
            IoError e => print(e)
        }

        """;

    private static readonly string[] TextsRead = ["true 8", "true 12", "true 19", "true 10", "true 4095", "InvalidFilename 36 text", "NotFound 2 text", "InvalidInput 0 text",
        "no link", "no link", "NotFound 2", "NotADirectory 20", "InvalidInput 0"];

    [Fact]
    public void LinkTarget_gives_the_text_of_the_link_to_the_byte_up_to_the_longest_one() =>
        Ran(Texts.Replace("ROUNDS", "4", StringComparison.Ordinal), "link-texts", TextsRead);

    [Fact]
    public void The_texts_of_a_link_are_given_back_after_each_call_that_made_or_read_it_or_was_refused() =>
        // 400 rounds of five texts of 4000 bytes, eight times the megabyte the program may hold
        Ran(Texts.Replace("ROUNDS", "400", StringComparison.Ordinal), "link-rounds", TextsRead, toolchain.Runtime with { Allocator = Allocator.Counted, Limit = 1048576 });

    [Fact]
    public void Each_of_the_two_calls_that_delete_takes_a_link_alone_and_no_directory_through_it() => Ran("""
        void Folder(string path) {
            Directory.Delete(path) else {
                IoError e => print("Directory {e.Kind}: {e.Path}")
            }
        }

        void Plain(string path) {
            File.Delete(path) else {
                IoError e => print("File {e.Kind}: {e.Path}")
            }
        }

        void | IoError Deletes() {
            Directory.Create("gone/dir")
            File.WriteAll("gone/dir/file", "1".Bytes)
            Directory.CreateSymbolicLink("gone/to-dir", "dir")
            File.CreateSymbolicLink("gone/to-file", "dir/file")
            File.CreateSymbolicLink("gone/lost", "none")

            // a separator at the end names what the link leads to
            Folder("gone/to-dir/")
            Plain("gone/to-dir/")
            Folder("gone/dir/file")
            Plain("gone/dir")
            Folder("gone/none")
            print(Directory.List("gone").Count)
            for path in ["gone/to-dir", "gone/to-file", "gone/lost"] {
                Folder(path)
            }

            print(Directory.List("gone"))
            print(Directory.List("gone/dir"))
            Plain("gone/dir/file")
            Folder("gone/dir")
            Folder("gone")
            print(File.Exists("gone"))
        }

        Deletes() else {
            IoError e => print(e)
        }

        """, "link-deletes", ["Directory NotADirectory: gone/to-dir/", "File NotADirectory: gone/to-dir/", "Directory NotADirectory: gone/dir/file",
            "File IsADirectory: gone/dir", "Directory NotFound: gone/none", "4", "[dir]", "[file]", "false"]);

    [Fact]
    public void Each_permission_is_set_and_read_by_its_own_bit_and_a_link_leads_both_calls_on() => Ran("""
        void | IoError Modes() {
            File.WriteAll("mode", "1".Bytes)
            mut all = UnixFileMode.None
            for name in [
                UnixFileMode.OtherExecute, UnixFileMode.OtherWrite, UnixFileMode.OtherRead,
                UnixFileMode.GroupExecute, UnixFileMode.GroupWrite, UnixFileMode.GroupRead,
                UnixFileMode.UserExecute, UnixFileMode.UserWrite, UnixFileMode.UserRead,
                UnixFileMode.StickyBit, UnixFileMode.SetGroup, UnixFileMode.SetUser,
            ] {
                File.SetUnixFileMode("mode", name)
                read = File.GetUnixFileMode("mode")
                print("{read} {read.Number}")
                all = all | name
            }

            File.SetUnixFileMode("mode", all)
            print(File.GetUnixFileMode("mode").Number)
            File.CreateSymbolicLink("to-mode", "mode")
            File.SetUnixFileMode("to-mode", UnixFileMode.UserRead)
            print("{File.GetUnixFileMode("to-mode")} {File.GetUnixFileMode("mode")} {File.Kind("to-mode")}")
            File.Delete("mode")
            for path in ["to-mode", "mode"] {
                File.SetUnixFileMode(path, all) else {
                    IoError e => print(e)
                }
                match File.GetUnixFileMode(path) {
                    UnixFileMode mode => print(mode)
                    IoError e => print(e)
                }
            }

            File.Delete("to-mode")
        }

        Modes() else {
            IoError e => print(e)
        }

        """, "link-modes", ["OtherExecute 1", "OtherWrite 2", "OtherRead 4", "GroupExecute 8", "GroupWrite 16", "GroupRead 32", "UserExecute 64", "UserWrite 128", "UserRead 256",
            "StickyBit 512", "SetGroup 1024", "SetUser 2048", "4095", "UserRead UserRead Link", "not found: to-mode", "not found: to-mode", "not found: mode", "not found: mode"]);

    [Theory]
    [InlineData(Arch.X64, 24)]
    [InlineData(Arch.Arm64, 16)]
    public void The_calls_that_read_a_mode_read_it_at_the_byte_of_the_architecture_s_struct_stat(Arch arch, int at)
    {
        // as `Directory.Create` does (S8): each Linux architecture's file gives the byte, the emitted call passes it on, and the runtime's function
        // reads the mode at the byte it was given
        var cpu = arch == Arch.X64 ? Cpu.Baseline : Cpu.ArmBaseline;
        const string text = "print(File.Kind(\"a\") else {\n    IoError => FileKind.Other\n})\nprint(File.GetUnixFileMode(\"a\") else {\n    IoError => UnixFileMode.None\n})\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Linux, arch), true, cpu: () => cpu);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
        Assert.Matches($@"\bi64 {at}\b", Body(ir, "StatModeAt"));
        foreach (var function in new[] { "EntryKind", "ModeOf" })
        {
            Assert.Matches($@"(%[\w.]+) = call i64 @""?rt\.sys\.StatModeAt\b[^\n(]*\(\)[^\n]*\n(?:[^\n]*\n)*?[^\n]*call i64 @""?rt\.sys\.{function}\b[^\n(]*\(ptr %[\w.]+, i64 \1\)", ir);
            Assert.Matches(@"store i64 %p1, ptr (%[\w.]+)\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*?(%[\w.]+) = load i64, ptr \1\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*?(%[\w.]+) = getelementptr i8, ptr %[\w.]+, i64 \2\b[^\n]*\n(?:[^\n]*\n)*?[^\n]*load i32, ptr \3\b", Body(ir, function));
        }
    }

    [Fact]
    public void A_build_for_windows_asks_for_a_link_without_the_right_and_once_more_with_no_such_flag_where_the_system_does_not_know_it()
    {
        // S38: the flag 2, `SYMBOLIC_LINK_FLAG_ALLOW_UNPRIVILEGED_CREATE`, came with Windows 10; a system without it answers 87. The corpus's cases
        // make links on Windows, where no run shows which call made them
        const string text = "Directory.CreateSymbolicLink(\"a\", \"b/c\") else {\n    IoError e => print(e)\n}\nprint(File.LinkTarget(\"a\") else {\n    IoError => null\n})\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Windows), true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
        var made = Body(ir, "CreateLink");
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Count(made, @"call [^\n]*@CreateSymbolicLinkW\("));
        Assert.Matches(@"@CreateSymbolicLinkW\((?:[^\n]*\n)+?[^\n]*\b87\b(?:[^\n]*\n)+?[^\n]*@CreateSymbolicLinkW\(", made);
        Assert.Contains("@DeviceIoControl(", Body(ir, "LinkTarget"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_build_for_windows_deletes_a_file_the_system_refused_once_more_by_a_flag_that_ignores_the_read_only_attribute()
    {
        // S7 (issue K1377): as Rust's `unlink` since 1.86, `DeleteFileW` first, and after `ERROR_ACCESS_DENIED` (5) alone the file opened with the right
        // `DELETE` and `FILE_FLAG_OPEN_REPARSE_POINT`, without `FILE_FLAG_BACKUP_SEMANTICS`, so that no directory is opened; both calls that delete go so
        const string text = "File.Delete(\"a\") else {\n    IoError e => print(e)\n}\nDirectory.Delete(\"b\") else {\n    IoError e => print(e)\n}\n";
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], Builder.CheckRuntime(Target.Windows), true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var ir = compilation.Program.Ir.ReplaceLineEndings("\n");
        Assert.Matches(@"@DeleteFileW\((?:[^\n]*\n)+?[^\n]*-5\b(?:[^\n]*\n)+?[^\n]*@CreateFileW\(ptr [^,\n]+, i32 65536, i32 7, ptr null, i32 3, i32 2097152, ptr null\)"
            + @"(?:[^\n]*\n)+?[^\n]*store i32 19,(?:[^\n]*\n)+?[^\n]*@SetFileInformationByHandle\(ptr [^,\n]+, i32 21, ptr [^,\n]+, i32 4\)", Body(ir, "Unlinked"));
        foreach (var call in new[] { "DeleteFile", "DeleteDirectory" })
        {
            var body = Body(ir, call);
            Assert.Matches(@"@""?rt\.sys\.Unlinked\b", body);
            Assert.DoesNotContain("@DeleteFileW(", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void On_windows_the_file_of_a_running_program_is_refused_to_File_Delete_and_stays()
    {
        const string text = """
            void | IoError | ExitError Delete() {
                File.WriteAll("held.exe", File.ReadAll("program.exe"))
                child = Command.New(".\\held.exe").Args(["wait"]).Stdin(Stdio.Piped).Spawn()
                File.Delete("held.exe") else {
                    IoError e => print(e)
                }

                print(File.Exists("held.exe"))
                match child.Stdin {
                    File input => input.Close()
                    null => print("no input")
                }
                child.Wait()
            }

            if args.Count > 0 {
                match Stdin.ReadLine() {
                    string line => print(line)
                    null => print("the parent let go")
                    else => print("no line")
                }
            } else {
                Delete() else {
                    IoError e => print(e)
                    ExitError e => print(e)
                }
            }
            """;
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (Builder.HostTarget != Target.Windows)
        {
            return; // Linux deletes the name of a program that runs
        }

        var run = Toolchain.Run(toolchain.Build(compilation.Program, "held-running"));
        Assert.Equal(["permission denied: held.exe", "true", "the parent let go"], run.Output); // the last line is the child's, which still ran
        Assert.Equal((0, ""), (run.Code, run.Error));
    }

    /// <summary>The body of a function of the runtime's <c>sys</c>.</summary>
    private static string Body(string ir, string function)
    {
        var body = System.Text.RegularExpressions.Regex.Match(ir, $@"^define [^\n]*@""?rt\.sys\.{function}\b[^\n]*\n(.*?)\n\}}",
            System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.True(body.Success, $"no `{function}` of the runtime in the IR");
        return body.Groups[1].Value;
    }
}
