using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> K7 (design record, section 4): inside a type with a member that has the name of the member's own type, the name is the type before
/// a <c>(</c> and before a member that no value of the type has, and the member elsewhere. The corpus holds the shapes a program shows; here
/// stand the other places the rule reaches and what it leaves alone.
/// </summary>
public sealed class MemberNamedAsItsTypeTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Types = """
        data Price(int Cents) {
            pub static Price Zero() => Price(0)

            pub static Price | Invalid Made(int n) {
                if n < 0 {
                    return Invalid
                }

                return Price(n)
            }
        }

        enum Mode { Plain, Sealed }

        flags Access { Read, Write }

        data Box<T>(T Held) {
            pub static Box<T> Of(T x) => Box<T>(x)
        }

        class Shop(int n) {
            pub static int Most = 9

            pub int Size() => n
        }

        actor Counter {
            pub int One() => 1
        }


        """;

    private static readonly int Above = Types.Count(c => c == '\n');

    [Theory]
    [InlineData("class C(Price Price) {\n    () => int F = () => Price.Zero().Cents + Price(2).Cents + Price.Cents\n\n    pub int Now() => F()\n}")] // a field's default, in a lambda
    [InlineData("data D(int n) {\n    pub Price Price = Price(4)\n    pub int More = Price(2).Cents + Price.Cents\n}")] // the defaults of a data type's body
    [InlineData("data D(Price Price) {\n    pub static Price Free() => Price.Zero()\n\n    pub static Price Last() => Price(7)\n}")] // code with no value
    [InlineData("actor C(mut Price Price) {\n    pub int Now() {\n        Price = Price(5)\n        n = attempt {\n            Price(5).Cents + Price.Cents + Price.Zero().Cents\n        } else {\n            else => 0\n        }\n        return n\n    }\n}")] // an `attempt`, which holds the field's value under its name
    [InlineData("class C(Price Price) {\n    pub Price Now(int n) => Price.Made(n) else {\n        Invalid => Price\n    }\n}")] // the cases of the type's function
    [InlineData("class C(Price Price) {\n    pub pure int Now() => Price(1).Cents + Price.Zero().Cents + Price.Cents\n}")] // F19 reads the function that is called
    [InlineData("class C(Price Price) {\n    pub int Now(int n) requires n < Price(1).Cents + Price.Zero().Cents => n\n}")] // a contract
    [InlineData("class C(Access Access) {\n    pub bool Now() => Access == Access.Read || Access == Access.None\n}")]
    [InlineData("class C(int n) {\n    pub static Mode Mode = Mode.Sealed\n\n    pub bool Now() => Mode == Mode.Sealed\n}")] // K18
    [InlineData("class C(int n) {\n    pub int Mode => n\n\n    pub static bool Now() => Mode.Plain == Mode.Plain\n}")] // a property is not in sight there
    [InlineData("class C(Box<int> Box) {\n    pub int Now() => Box(3).Held + Box.Of(4).Held + Box.Held\n}")] // T19, T27
    [InlineData("class C(Shop Shop) {\n    pub int Now() => Shop.Most + Shop.Size()\n}")]
    [InlineData("data D(int Counter, int Box, int List) {\n    pub int Now() {\n        c = spawn Counter()\n        return c.One() + Box<int>(3).Held + Counter + Box + List<int>().Count + List\n    }\n}")] // assumed, taken with the answer
    [InlineData("class C(File File) {\n    pub bool Now() => File.Exists(\"x\") else {\n        else => false\n    }\n}")] // the types every file sees
    [InlineData("class C(mut TcpListener TcpListener, mut TcpStream? TcpStream) {\n    pub bool Now() {\n        TcpListener = TcpListener.Bind(\"127.0.0.1:0\") else {\n            else => return false\n        }\n        TcpStream = TcpStream.Connect(\"127.0.0.1:1\") else {\n            else => return false\n        }\n        return TcpStream != null\n    }\n}")]
    [InlineData("class C(mut Sha256 Sha256) {\n    pub int Now() {\n        Sha256 = Sha256.New()\n        return Sha256.Hash(\"a\".Bytes).Count + Sha256.Finish().Count\n    }\n}")]
    [InlineData("class C(mut Hmac? Hmac) {\n    pub int Now() {\n        Hmac = Hmac.NewSha256(\"k\".Bytes)\n        return Hmac.Sha256(\"k\".Bytes, \"a\".Bytes).Count\n    }\n}")]
    [InlineData("class C(Command Command) {\n    pub Command Now() => Command.New(\"x\")\n}")]
    [InlineData("class C(Regex Regex) {\n    pub bool Now() => Regex.New(\"a\").IsMatch(\"a\") && Regex.IsMatch(\"a\")\n}")]
    [InlineData("class C(Secret<int> Secret) {\n    pub int Now() => Secret(4).Declassify() + Secret.Declassify()\n}")]
    [InlineData("class C(mut TextBuilder TextBuilder, mut Bytes Bytes) {\n    pub void Now() {\n        TextBuilder = TextBuilder()\n        Bytes = Bytes()\n        Bytes.Add(1)\n    }\n}")]
    [InlineData("class C(Uuid Uuid) {\n    pub bool Now() => Uuid.New() == Uuid\n}")] // a type of `std/`
    public void The_name_of_such_a_member_is_its_type_where_the_type_fits(string type) => Assert.Empty(Errors(type));

    [Theory]
    [InlineData("class C(int Price) {\n    pub int Now() => Price(1).Cents\n}", ErrorIds.TypeMismatch, 2)] // K7
    [InlineData("class C(int n) {\n    pub static int Price = 3\n\n    pub int Now() => Price(1).Cents\n}", ErrorIds.TypeMismatch, 4)]
    [InlineData("class C(int n) {\n    pub int Mode => n\n\n    pub Mode Now() => Mode.Plain\n}", ErrorIds.UnknownName, 4)]
    [InlineData("class C(int n) {\n    pub static int Mode = 3\n\n    pub Mode Now() => Mode.Plain\n}", ErrorIds.UnknownName, 4)]
    [InlineData("class C(List<Price> Price) {\n    pub int Now() => Price(1).Cents\n}", ErrorIds.TypeMismatch, 2)] // a list of it is another type
    [InlineData("class C(File File) {\n    pub int Now() => File.Nope(\"x\")\n}", ErrorIds.UnknownName, 2)]
    [InlineData("class C(File File) {\n    pub string Now(string path) => File.EmbedText(path)\n}", ErrorIds.NotEmbedded, 2)] // S43: the type's, which the build answers
    [InlineData("class C(Shop Shop) {\n    pub void Now() {\n        Shop.Most = 3\n    }\n}", ErrorIds.AssignImmutable, 3)] // K18
    [InlineData("class C(Price Price) {\n    pub Price Now() => Price(\"a\")\n}", ErrorIds.TypeMismatch, 2)] // the errors of the call it is
    [InlineData("class C(Counter Counter) {\n    pub int Now() => Counter().One()\n}", ErrorIds.SpawnRequired, 2)] // U2
    [InlineData("class C(Mode Mode) {\n    pub Mode Now() => Mode(1)\n}", ErrorIds.Syntax, 2)] // D18
    [InlineData("class C(Access Access) {\n    pub Access Now() => Access(1)\n}", ErrorIds.Syntax, 2)] // D19
    public void A_member_of_another_type_stays_the_member_and_a_call_of_the_type_has_the_types_errors(string type, string id, int line) =>
        Assert.Equal([(id, Above + line)], Errors(type));

    private List<(string Id, int Line)> Errors(string type) =>
        Builder.Compile(SourceText.FromString("program.kz", Types + type + "\n\nprint(1)\n"), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted
            .Select(d => (d.IsError ? d.Id : d.Message, d.Line)).ToList();
}
