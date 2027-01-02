using System.Buffers.Binary;
using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// H12: <c>Uuid</c>: that an id of <c>Uuid.New</c> holds the time it was made at and one of <c>Uuid.NewRandom</c> its version, its variant and
/// 122 random bits, that texts and orders are those .NET gives the same 16 bytes, and what a program is refused.
/// </summary>
public sealed class UuidTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private (int Code, string Output, string Error) Run(string text, string name, bool tests = false, ulong seed = 0)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true, tests: tests, seed: seed);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        return (code, string.Join('|', output), error);
    }

    /// <summary>An id as .NET holds it, and its two halves as a program writes them.</summary>
    private static (Guid Id, string High, string Low) Halves(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return (new Guid(bytes, bigEndian: true), $"0x{BinaryPrimitives.ReadUInt64BigEndian(bytes):X16}UL", $"0x{BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan(8)):X16}UL");
    }

    [Fact]
    public void A_new_id_holds_the_time_it_was_made_at_and_random_bits_behind_it()
    {
        // each id between two readings of the clock: its 48 bits of milliseconds and its 12 of their fraction, which cut less than 245
        // nanoseconds off, as one number of nanoseconds; and each of the 62 random bits is set in 35 to 65 of 100 ids, 1,000 of them
        const string Text = """
            long Now() => (timestamp.Now - timestamp.FromUnixSeconds(0)).WholeNanoseconds

            mut outside = 0
            mut marks = 0
            mut set = List<int>()
            for bit in 0..<62 {
                set.Add(0)
            }

            mut seen = Map<Uuid, int>()
            for i in 0..<1000 {
                before = Now()
                id = Uuid.New()
                after = Now()
                made = long(id.High >> 16) * 1_000_000 + long(id.High & 0xFFFUL) * 1_000_000 / 4096
                if made < before - 245 || made > after {
                    outside = outside + 1
                }

                if (id.High >> 12 & 15UL) != 7UL || id.Low >> 62 != 2UL {
                    marks = marks + 1
                }

                for bit in 0..<62 {
                    set[bit] = set[bit] + int(id.Low >> bit & 1UL)
                }

                seen[id] = i
            }

            print("{outside} {marks} {seen.Count} {from n in set where n < 350 || n > 650 count}")

            """;
        Assert.Equal((0, "0 0 1000 0", ""), Run(Text, "uuid-new"));
    }

    [Fact]
    public void A_random_id_holds_its_version_its_variant_and_122_random_bits()
    {
        const string Text = """
            mut marks = 0
            mut high = List<int>()
            mut low = List<int>()
            for bit in 0..<64 {
                high.Add(0)
                low.Add(0)
            }

            mut seen = Map<Uuid, int>()
            for i in 0..<1000 {
                id = Uuid.NewRandom()
                if (id.High >> 12 & 15UL) != 4UL || id.Low >> 62 != 2UL {
                    marks = marks + 1
                }

                for bit in 0..<64 {
                    high[bit] = high[bit] + int(id.High >> bit & 1UL)
                    low[bit] = low[bit] + int(id.Low >> bit & 1UL)
                }

                seen[id] = i
            }

            fixed = (List<int> bits) => from n in bits where n < 350 || n > 650 count
            print("{marks} {seen.Count} {fixed(high)} {fixed(low)}")

            """;
        Assert.Equal((0, "0 1000 4 2", ""), Run(Text, "uuid-random")); // the four bits of the version and the two of the variant are the same in every id
    }

    [Fact]
    public void A_run_of_kurz_test_draws_an_id_from_its_seed()
    {
        const string Text = "test \"draws\" {\n    print(Uuid.NewRandom())\n    print(Uuid.New().Low)\n}\n";
        var first = Run(Text, "uuid-seed-7", tests: true, seed: 7);
        Assert.Equal((0, ""), (first.Code, first.Error));
        Assert.Equal(first, Run(Text, "uuid-seed-7-again", tests: true, seed: 7));
        Assert.NotEqual(first.Output, Run(Text, "uuid-seed-8", tests: true, seed: 8).Output);
    }

    [Fact]
    public void The_text_of_an_id_and_the_reading_of_one_are_dotnet_s()
    {
        var random = new Random(1033);
        var program = "Uuid Read(string text) {\n    match Uuid.Parse(text) {\n        Uuid id => return id\n        ParseError e => return Uuid(0UL, 0UL)\n    }\n}\n\nvoid Show(ulong high, ulong low, string upper) {\n    id = Uuid(high, low)\n    print(\"{id} {Read(\"{id}\") == id} {Read(upper) == id}\")\n}\n\n";
        var wanted = new List<string>();
        for (var i = 0; i < 200; i++)
        {
            var (id, high, low) = Halves(random);
            program += $"Show({high}, {low}, \"{id.ToString().ToUpperInvariant()}\")\n";
            wanted.Add($"{id} true true");
        }

        Assert.Equal((0, string.Join('|', wanted), ""), Run(program, "uuid-text"));
    }

    [Fact]
    public void A_text_with_another_character_at_any_place_is_no_id()
    {
        // each of the 36 places with a character that stands beside the digits or beside the hyphen in ASCII, a text a character shorter and
        // longer, one of 35 characters and 36 bytes, and the forms in braces, as a URN and without the hyphens
        const string Text = """
            text = "0198c0de-7a3b-7e41-9c55-2f0a1b2c3d4e".Bytes
            mut wrong = 0
            for i in 0..<36 {
                for c in [44, 45, 46, 47, 48, 57, 58, 64, 65, 70, 71, 96, 97, 102, 103, 0, 255] {
                    mut other = text
                    other[i] = byte(c)
                    digit = (c >= 48 && c <= 57) || (c >= 65 && c <= 70) || (c >= 97 && c <= 102)
                    fits = i == 8 || i == 13 || i == 18 || i == 23 ? c == 45 : digit
                    Uuid | ParseError read = Uuid.Parse(string.FromUtf8Lossy(other))
                    given = match read {
                        Uuid id => 1
                        ParseError e => e.Kind == ParseKind.InvalidDigit ? 0 : 2
                    }
                    if given != (fits ? 1 : 0) {
                        wrong = wrong + 1
                    }
                }
            }

            print(wrong)
            for other in ["0198c0de-7a3b-7e41-9c55-2f0a1b2c3d4", "0198c0de-7a3b-7e41-9c55-2f0a1b2c3d4ea", "é198c0de-7a3b-7e41-9c55-2f0a1b2c3d4", "\{0198c0de-7a3b-7e41-9c55-2f0a1b2c3d4e}", "urn:uuid:0198c0de-7a3b-7e41-9c55-2f0a1b2c3d4e", "0198c0de7a3b7e419c552f0a1b2c3d4e", "", " "] {
                match Uuid.Parse(other) {
                    Uuid id => print(id)
                    ParseError e => print(e.Kind)
                }
            }

            """;
        Assert.Equal((0, "0|InvalidDigit|InvalidDigit|InvalidDigit|InvalidDigit|InvalidDigit|InvalidDigit|Empty|InvalidDigit", ""), Run(Text, "uuid-wrong"));
    }

    [Fact]
    public void Ids_stand_in_the_order_of_their_bytes_as_dotnet_orders_them()
    {
        // every pair of 24 ids, among them ones that differ in one half alone and in the highest bit of a half, under each operator, and the
        // sorts, a query and a nullable list among them
        var random = new Random(9562);
        var ids = Enumerable.Range(0, 16).Select(_ => Halves(random)).ToList();
        foreach (var (high, low) in new[] { (0UL, 0UL), (0UL, 1UL), (0UL, 1UL << 63), (1UL, 0UL), (1UL, ulong.MaxValue), (1UL << 63, 0UL), (ulong.MaxValue, 0UL), (ulong.MaxValue, ulong.MaxValue) })
        {
            var bytes = new byte[16];
            BinaryPrimitives.WriteUInt64BigEndian(bytes, high);
            BinaryPrimitives.WriteUInt64BigEndian(bytes.AsSpan(8), low);
            ids.Add((new Guid(bytes, bigEndian: true), $"0x{high:X16}UL", $"0x{low:X16}UL"));
        }

        var program = $$"""
            ids = [{{string.Join(", ", ids.Select(i => $"Uuid({i.High}, {i.Low})"))}}]
            mut signs = ""
            for a in ids {
                for b in ids {
                    signs = "{signs}{(a < b ? "<" : a > b ? ">" : "=")}{(a <= b ? 1 : 0)}{(a >= b ? 1 : 0)}{(a == b ? 1 : 0)}"
                }
            }

            print(signs)
            mut sorted = ids
            sorted.Sort()
            print(string.Join(" ", from i in sorted select "{i}"))
            mut unstable = ids
            unstable.SortUnstable()
            mut keyed = ids
            keyed.SortBy(i => i)
            mut back = List<Uuid?>()
            back.Add(null)
            for i in ids {
                back.Add(i)
            }

            back.Sort()
            print("{unstable == sorted} {keyed == sorted} {(from i in ids order by i) == sorted} {(from i in ids min) == sorted[0]} {(from i in ids max) == sorted[sorted.Count - 1]} {back[0] == null} {back[1] == sorted[0]}")

            """;
        var signs = string.Concat(ids.SelectMany(a => ids.Select(b => a.Id.CompareTo(b.Id) switch { < 0 => "<100", > 0 => ">010", _ => "=111" })));
        var sorted = string.Join(' ', ids.Select(i => i.Id).Order());
        Assert.Equal((0, $"{signs}|{sorted}|true true true true true true true", ""), Run(program, "uuid-order"));
    }

    [Theory]
    [InlineData("print(Uuid.New() < \"a\")", "1 type-mismatch: ")]
    [InlineData("print(Uuid.New().New())", "1 static-mismatch: ")]
    [InlineData("print(Uuid.Empty)", "1 unknown-name: ")]
    [InlineData("print(Uuid.New().Version)", "1 unknown-name: ")]
    [InlineData("print(Uuid.New().Time)", "1 unknown-name: ")]
    [InlineData("Uuid id = Uuid.Parse(\"a\")\nprint(id)", "1 unlisted-case: ")]
    [InlineData("data OrderId(int N) : Uuid\nprint(1)", "1 not supported: a data type derived from `Uuid`, whose body has `static` methods (D6, D16, K7)")]
    [InlineData("data Uuid(int N)\nprint(1)", "1 redeclared: ")]
    public void A_use_that_does_not_fit_is_refused(string text, string said)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text + "\n"), [], toolchain.Runtime, testBuild: true);
        var line = Assert.Single(compilation.Diagnostics.Sorted.Select(d => $"{d.Line} {(d.IsError ? d.Id : "not supported")}: {d.Message}"));
        Assert.StartsWith(said, line, StringComparison.Ordinal);
    }
}
