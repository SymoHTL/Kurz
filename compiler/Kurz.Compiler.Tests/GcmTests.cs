using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Kurz.Compiler.Build;
using Kurz.Compiler.Emit;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>
/// AES-256-GCM and XAES-256-GCM of <c>std/</c> (H9, H10): the bytes <c>AesGcm.Encrypt</c> gives for every count of bytes from 0 to 300 are those
/// .NET gives, which calls OpenSSL on Linux and CNG on Windows, and those of <c>XAesGcm.Encrypt</c> are the ones the specification's steps make of .NET's AES and
/// AES-GCM; each comes back from <c>Decrypt</c>, which gives <c>Tampered</c> for one changed byte at every place and for every shorter
/// count, each of these through the CPU's instructions and without them; and a key or a nonce of another length ends the program with its text,
/// a check that stands before either way.
/// </summary>
public sealed class GcmTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>The test of the CPU for the cipher, as <c>std/</c> writes it at each place, and the one of 64-bit Arm's beside it.</summary>
    private const string Tested = "X86.Aes.IsSupported && X86.Pclmulqdq.IsSupported && X86.Ssse3.IsSupported";

    private const string TestedOnArm = "Arm.Aes.IsSupported";

    // the message of the programs here, more than half of whose bytes are 128 and more, and what they cut of it
    private const string Setup = """
        mut message = Bytes()
        while message.Count < 5000 {
            message.Add(byte((message.Count * 151 + 200) % 256))
        }

        key = message[0..<32]
        nonce = message[32..<56]

        """;

    private static byte[] Message() => Enumerable.Range(0, 5000).Select(i => (byte)((i * 151 + 200) % 256)).ToArray();

    /// <summary>The counts of bytes the programs encrypt: every one around the blocks and the runs of eight blocks, a page and more.</summary>
    private static IEnumerable<int> Counts() => Enumerable.Range(0, 301).Concat([1023, 1024, 4056, 4096, 5000]);

    /// <summary><c>std/</c> as it is, whose test of the CPU reads the word of this machine; for `native`, where the test is a constant, but on 64-bit
    /// Arm, where no build names a CPU with these sets (R18); and with the tests turned <c>false</c>, the code without the instructions alone.</summary>
    private IEnumerable<(CheckedRuntime Runtime, Cpu? Cpu, string Name, bool Word)> Ways()
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            Assert.True(System.Runtime.Intrinsics.Arm.Aes.IsSupported, "this machine lacks AES, so the path through its instructions is not run here");
            yield return (toolchain.Runtime, null, "gcm-tested", true);
            yield return (ListTests.Edited(("std/std.kz", TestedOnArm, "false")), null, "gcm-plain", false);
            yield break;
        }

        var named = toolchain.Clang.DescribeCpu("native", x86: true, out _)!;
        Assert.Contains("X86.Aes", named.Classes); // this machine has the instructions, so that the path through them is run
        Assert.Contains("X86.Pclmulqdq", named.Classes);
        yield return (toolchain.Runtime, null, "gcm-tested", true);
        yield return (toolchain.Runtime, named, "gcm-named", false);
        yield return (ListTests.Edited(("std/std.kz", Tested, "false")), null, "gcm-plain", false);
    }

    private (int Code, IReadOnlyList<string> Output, string Error) Run(string text, CheckedRuntime runtime, Cpu? cpu, string name, bool? word = null, bool testBuild = true)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], runtime, testBuild, cpu: cpu is null ? null : () => cpu);
        Assert.True(compilation.Program is not null, string.Join("; ", compilation.Diagnostics.Sorted));
        if (word is { } reads)
        {
            Assert.Equal((name, reads), (name, compilation.Program.Ir.Contains("load i64, ptr @kz.cpu", StringComparison.Ordinal)));
        }

        var (code, output, error) = Toolchain.Run(toolchain.Build(compilation.Program, name));
        return (code, [.. output], error);
    }

    /// <summary>The encrypted bytes and the tag behind them, as .NET makes them.</summary>
    private static byte[] Encrypted(byte[] key, byte[] nonce, byte[] plain, byte[] associated)
    {
        var made = new byte[plain.Length + 16];
        using var cipher = new AesGcm(key, 16);
        cipher.Encrypt(nonce, plain, made.AsSpan(0, plain.Length), made.AsSpan(plain.Length), associated);
        return made;
    }

    /// <summary>The key of XAES-256-GCM for a nonce's first 12 bytes, by the steps of the specification (C2SP, "XAES-256-GCM").</summary>
    private static byte[] Derived(byte[] key, byte[] nonce)
    {
        using var aes = Aes.Create();
        aes.Key = key;
#pragma warning disable CA5358 // one block of AES is what the specification's steps take; no text is encrypted so
        byte[] Block(byte[] block) => aes.EncryptEcb(block, PaddingMode.None);
#pragma warning restore CA5358
        var l = Block(new byte[16]);
        var k1 = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            k1[i] = (byte)((l[i] << 1) | (i < 15 ? l[i + 1] >> 7 : 0));
        }

        k1[15] ^= (byte)((l[0] >> 7) * 0x87);
        byte[] Part(byte counter)
        {
            byte[] m = [0, counter, (byte)'X', 0, .. nonce[..12]];
            return Block([.. m.Select((b, i) => (byte)(b ^ k1[i]))]);
        }

        return [.. Part(1), .. Part(2)];
    }

    [Fact]
    public void Every_count_of_bytes_is_encrypted_as_dotnet_encrypts_it_with_the_instructions_and_without_them()
    {
        // the associated bytes are 0 to 48, each count of them met within 49 counts of the text, whole blocks among them; each way in the test build and in the release build, and the first one
        // under the allocator that makes every block it frees inaccessible too
        var text = Setup + $$"""
            mut differ = 0

            int Unequal(Bytes | Tampered opened, Bytes plain) => match opened {
                Bytes b => b == plain ? 0 : 1
                Tampered => 1
            }

            for n in [{{string.Join(", ", Counts())}}] {
                plain = message[0..<n]
                associated = message[100..<100 + n * 5 % 49]
                a = AesGcm.Encrypt(key, nonce[0..<12], plain, associated)
                x = XAesGcm.Encrypt(key, nonce, plain, associated)
                print("{Hex.Encode(a)} {Hex.Encode(x)}")
                differ = differ + Unequal(AesGcm.Decrypt(key, nonce[0..<12], a, associated), plain)
                differ = differ + Unequal(XAesGcm.Decrypt(key, nonce, x, associated), plain)
            }

            print(differ)

            """;
        var message = Message();
        var (key, nonce) = (message[..32], message[32..56]);
        var derived = Derived(key, nonce);
        var expected = Counts().Select(n =>
        {
            var associated = message[100..(100 + (n * 5 % 49))];
            return Convert.ToHexStringLower(Encrypted(key, nonce[..12], message[..n], associated)) + " "
                + Convert.ToHexStringLower(Encrypted(derived, nonce[12..], message[..n], associated));
        }).Append("0").ToList();
        foreach (var (runtime, cpu, name, word) in Ways().Append((ListTests.Fenced, null, "gcm-fenced", true)))
        {
            foreach (var testBuild in (bool[])[true, false])
            {
                var (code, output, error) = Run(text, runtime, cpu, testBuild ? name : name + "-release", word, testBuild);
                Assert.Equal((name, testBuild, 0, ""), (name, testBuild, code, error));
                Assert.Equal(expected, output);
            }
        }
    }

    [Fact]
    public void One_changed_byte_anywhere_and_every_shorter_count_is_tampered()
    {
        // 150 bytes of text are a run of eight blocks, a block and 6 bytes; the first line is the positive control
        var text = Setup + """
            Bytes Changed(Bytes from, int at) {
                mut b = from
                b[at] = byte(int(b[at]) ^ (1 << (at % 8)))
                return b
            }

            int Opened(Bytes | Tampered got) => match got {
                Bytes => 1
                Tampered => 0
            }

            plain = message[60..<210]
            beside = message[0..<20]
            a = AesGcm.Encrypt(key, nonce[0..<12], plain, beside)
            x = XAesGcm.Encrypt(key, nonce, plain, beside)
            print(Opened(AesGcm.Decrypt(key, nonce[0..<12], a, beside)) + Opened(XAesGcm.Decrypt(key, nonce, x, beside)))
            mut tried = 0
            mut opened = 0
            for i in 0..<a.Count {
                opened = opened + Opened(AesGcm.Decrypt(key, nonce[0..<12], Changed(a, i), beside)) + Opened(XAesGcm.Decrypt(key, nonce, Changed(x, i), beside))
                opened = opened + Opened(AesGcm.Decrypt(key, nonce[0..<12], a[0..<i], beside)) + Opened(XAesGcm.Decrypt(key, nonce, x[0..<i], beside))
                tried = tried + 4
            }

            for i in 0..<beside.Count {
                opened = opened + Opened(AesGcm.Decrypt(key, nonce[0..<12], a, Changed(beside, i))) + Opened(XAesGcm.Decrypt(key, nonce, x, Changed(beside, i)))
                opened = opened + Opened(AesGcm.Decrypt(key, nonce[0..<12], a, beside[0..<i])) + Opened(XAesGcm.Decrypt(key, nonce, x, beside[0..<i]))
                tried = tried + 4
            }

            for i in 0..<32 {
                opened = opened + Opened(AesGcm.Decrypt(Changed(key, i), nonce[0..<12], a, beside)) + Opened(XAesGcm.Decrypt(Changed(key, i), nonce, x, beside))
                tried = tried + 2
            }

            for i in 0..<24 {
                opened = opened + Opened(XAesGcm.Decrypt(key, Changed(nonce, i), x, beside))
                tried = tried + 1
                if i < 12 {
                    opened = opened + Opened(AesGcm.Decrypt(key, Changed(nonce, i)[0..<12], a, beside))
                    tried = tried + 1
                }
            }

            print("{opened} of {tried}")

            """;
        foreach (var (runtime, cpu, name, word) in Ways())
        {
            var (code, output, error) = Run(text, runtime, cpu, name + "-tampered", word);
            Assert.Equal((name, 0, ""), (name, code, error));
            Assert.Equal(["2", "0 of 844"], output);
        }
    }

    [Theory]
    [InlineData("AesGcm.Encrypt(key[0..<16], nonce[0..<12], plain, plain)", "a key of 16 bytes, and AES-256-GCM takes 32")]
    [InlineData("AesGcm.Encrypt(key, nonce, plain, plain)", "a nonce of 24 bytes, and AES-256-GCM takes 12")]
    [InlineData("AesGcm.Decrypt(message[0..<33], nonce[0..<12], plain, plain)", "a key of 33 bytes, and AES-256-GCM takes 32")]
    [InlineData("AesGcm.Decrypt(key, nonce[0..<11], plain, plain)", "a nonce of 11 bytes, and AES-256-GCM takes 12")]
    [InlineData("XAesGcm.Encrypt(Bytes(), nonce, plain, plain)", "a key of 0 bytes, and XAES-256-GCM takes 32")]
    [InlineData("XAesGcm.Encrypt(key, nonce[0..<12], plain, plain)", "a nonce of 12 bytes, and XAES-256-GCM takes 24")]
    [InlineData("XAesGcm.Decrypt(key[0..<31], nonce, plain, plain)", "a key of 31 bytes, and XAES-256-GCM takes 32")]
    [InlineData("XAesGcm.Decrypt(key, message[0..<25], plain, plain)", "a nonce of 25 bytes, and XAES-256-GCM takes 24")]
    public void A_key_or_a_nonce_of_another_length_ends_the_program_with_its_text(string call, string said)
    {
        const string Count = "int Count(Bytes | Tampered got) => match got {\n    Bytes b => b.Count\n    Tampered => -1\n}\n";
        var text = Setup + Count + $"plain = message[0..<20]\nprint(\"{{key.Count}} {{nonce.Count}}\")\nprint(Count({call}))\n";
        var (code, output, error) = Run(text, toolchain.Runtime, null, "gcm-length");
        Assert.Equal((1, "32 24"), (code, string.Join('|', output)));
        var lines = error.Split('\n');
        Assert.StartsWith("error: thrown at std/std.kz:", lines[0], StringComparison.Ordinal);
        Assert.Equal(said, lines[1]);
    }
}
