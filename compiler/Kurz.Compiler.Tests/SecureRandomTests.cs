using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// H11: <c>SecureRandom.Key</c> and <c>SecureRandom.Bytes</c>: that the two give other bytes at every call and every value of a byte, what a
/// program is refused of them, that a run of <c>kurz test</c> draws them from its seed, and, on Linux, that the call waits for the system's
/// randomness where a map's first keys do not, and where it goes when the system refuses the call.
/// </summary>
public sealed class SecureRandomTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private static string TargetFile => $"runtime/{Runtime.Directory(Builder.HostTarget!.Value)}/{Runtime.Directory(Builder.HostTarget!.Value)}.kz";

    private (int Code, string Output, string Error) Run(string text, CheckedRuntime runtime, string name, bool tests = false, ulong seed = 0)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild: true, tests: tests, seed: seed);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        return (code, string.Join('|', output), error);
    }

    [Fact]
    public void Each_call_gives_the_count_asked_for_and_other_bytes()
    {
        const string Text = """
            mut keys = Map<string, int>()
            for i in 0..<200 {
                keys[Hex.Encode(SecureRandom.Bytes(32))] = i
                keys[Hex.Encode(SecureRandom.Key(32).Declassify())] = i
            }

            print(keys.Count)
            mut seen = Map<int, int>()
            for b in SecureRandom.Bytes(65536) {
                seen[int(b)] = (seen[int(b)] ?? 0) + 1
            }

            // each value of a byte stands about 256 times among 65536, and one that stands under 100 or over 500 times is no chance
            mut far = 0
            for b in 0..<256 {
                count = seen[b] ?? 0
                if count < 100 || count > 500 {
                    far = far + 1
                }
            }

            print("{seen.Count} {far}")
            print("{SecureRandom.Key(0).Count} {SecureRandom.Bytes(1).Count} {SecureRandom.Key(1000003).Count}")

            """;
        Assert.Equal((0, "400|256 0|0 1 1000003", ""), Run(Text, toolchain.Runtime, "random-bytes"));
    }

    [Theory]
    [InlineData("Bytes key = SecureRandom.Key(32)\nprint(key.Count)", "1 type-mismatch")]
    [InlineData("print(SecureRandom.Key(32))", "1 secret-logged")]
    [InlineData("print(SecureRandom.Next())", "1 unknown-name")]
    [InlineData("print(SecureRandom.Bytes(\"32\").Count)", "1 type-mismatch")]
    [InlineData("print(SecureRandom.Bytes().Count)", "1 argument-mismatch")]
    public void A_use_of_them_that_does_not_fit_is_refused(string text, string said)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text + "\n"), [], toolchain.Runtime, testBuild: true);
        Assert.Equal(said, Assert.Single(compilation.Diagnostics.Sorted.Select(d => $"{d.Line} {d.Id}")));
    }

    [Fact]
    public void A_count_below_0_ends_the_call_with_its_text()
    {
        var (code, output, error) = Run("print(\"before\")\nprint(SecureRandom.Bytes(\"abc\".Bytes.Count - 5).Count)\n", toolchain.Runtime, "random-negative");
        Assert.Equal((1, "before"), (code, output));
        Assert.Contains("\na count of -2 bytes, and a program asks for 0 or more\n", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_of_kurz_test_draws_them_from_its_seed()
    {
        // Y11: the draws of the seed, so that a failed test fails again under the seed its line names
        const string Text = "test \"draws\" {\n    print(Hex.Encode(SecureRandom.Bytes(20)))\n    print(Hex.Encode(SecureRandom.Key(20).Declassify()))\n}\n";
        var first = Run(Text, toolchain.Runtime, "random-seed-7", tests: true, seed: 7);
        var again = Run(Text, toolchain.Runtime, "random-seed-7-again", tests: true, seed: 7);
        var other = Run(Text, toolchain.Runtime, "random-seed-8", tests: true, seed: 8);
        Assert.Equal((0, ""), (first.Code, first.Error));
        Assert.Equal(first, again);
        Assert.NotEqual(first.Output, other.Output);
        Assert.NotEqual(first.Output.Split('|')[0], first.Output.Split('|')[1]);
    }

    [Fact]
    public void A_system_that_gives_none_ends_the_program_with_random_failed()
    {
        var refused = ListTests.Edited((TargetFile, "pub bool Unguessable(byte* bytes, long count)", "pub bool Unguessable(byte* bytes, long count) => false\n\nbool Given(byte* bytes, long count)"));
        const string Text = "print(\"before\")\nprint(SecureRandom.Key(32).Count)\n";
        Assert.Equal((1, "before", "error: random-failed\n"), Run(Text, refused, "random-none"));
        Assert.Equal((0, "before|32", ""), Run(Text, toolchain.Runtime, "random-some")); // the control
        Assert.Equal((0, "1", ""), Run("mut m = Map<int, int>()\nm[1] = 1\nprint(m.Count)\n", refused, "random-none-map")); // a map's keys are drawn by another call
    }

    [Fact]
    public void On_linux_the_call_waits_for_the_system_s_randomness_and_reads_dev_urandom_after_that_wait_where_it_is_refused()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // `ProcessPrng` alone, with no wait and no file to fall back to
        }

        // The flag 0 waits and the flags 1 and 4 do not: a call that asked with one of them would not be found by these edits, which refuse a text
        // that is not there.
        const string Text = "print(SecureRandom.Bytes(32).Count)\nprint(SecureRandom.Bytes(32) == SecureRandom.Bytes(32))\n";
        const string Failed = "error: random-failed\n";
        const string Head = "pub bool Unguessable(byte* bytes, long count) {";
        (string Path, string Old, string New)[] Refused(int error) =>
        [
            (TargetFile, "getrandom(bytes + at, count - at, 0)", "Refused()"),
            (TargetFile, Head, $"long Refused() {{\n    raw {{\n        *__errno_location() = {error}\n    }}\n\n    return -1L\n}}\n\n{Head}"),
        ];
        Assert.Equal((0, "32|false", ""), Run(Text, ListTests.Edited(Refused(38)), "random-enosys"));
        Assert.Equal((0, "32|false", ""), Run(Text, ListTests.Edited(Refused(1)), "random-eperm"));
        Assert.Equal((1, "", Failed), Run(Text, ListTests.Edited(Refused(5)), "random-eio")); // an error that refuses no call is a failure

        // the controls: without the file, and without the file whose first readable moment is the wait
        (string Path, string Old, string New) noWait = (TargetFile, @"""/dev/random\0""", @"""/dev/no-random\0""");
        Assert.Equal((1, "", Failed), Run(Text, ListTests.Edited([.. Refused(38), (TargetFile, @"""/dev/urandom\0""", @"""/dev/no-urandom\0""")]), "random-no-urandom"));
        Assert.Equal((1, "", Failed), Run(Text, ListTests.Edited([.. Refused(38), noWait]), "random-no-wait"));

        // the wait stands before the read: a read that ends the program with 7 is not reached where the wait fails, and is where it does not
        const string Read = "bool Urandom(byte* bytes, long count) {";
        (string Path, string Old, string New) ends = (TargetFile, Read, $"{Read}\n    raw {{\n        _exit(7)\n    }}\n");
        Assert.Equal((1, "", Failed), Run(Text, ListTests.Edited([.. Refused(38), noWait, ends]), "random-wait-first"));
        Assert.Equal((7, "", ""), Run(Text, ListTests.Edited([.. Refused(38), ends]), "random-read-ends"));
    }

    [Fact]
    public void On_linux_an_answer_of_fewer_bytes_is_followed_by_a_call_for_the_others()
    {
        if (!OperatingSystem.IsLinux())
        {
            return; // `ProcessPrng` gives all or none
        }

        // Five bytes at a call: were the rest left as the block held it, the two would be equal there or nearly so. Of 59 drawn bytes each is equal
        // to its other by one chance in 256.
        const string Text = "a = SecureRandom.Bytes(64)\nb = SecureRandom.Bytes(64)\nmut same = 0\nfor i in 5..<64 {\n    if a[i] == b[i] {\n        same = same + 1\n    }\n}\n\n"
            + "print(\"{a.Count} {same < 12}\")\n";
        var few = ListTests.Edited((TargetFile, "getrandom(bytes + at, count - at, 0)", "getrandom(bytes + at, count - at < 5L ? count - at : 5L, 0)"));
        Assert.Equal((0, "64 true", ""), Run(Text, few, "random-few"));
    }
}
