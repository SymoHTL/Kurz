using Kurz.Compiler.Build;
using Kurz.Compiler.Semantics;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> A field of an actor lent to the block of an <c>attempt</c> (U71), the end of a call by <c>fail</c> (U72), and a function
/// value of a message in such a block (U47), program by program (<see cref="Rows"/>, which <c>SelfHostTests</c> gives stage 1 too): what
/// is an error, and at which line.
/// </summary>
public sealed class LendTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    /// <summary>What stands before the members of a row: the types they name, and an actor that lends a list and an instance.</summary>
    private const string Head = """
        class Page {
            mut int n = 0

            pub int Next() {
                n = n + 1
                return n
            }

            pub string? Text => null
        }

        data Shelf(List<int> kept)

        actor Friend {
            pub int One() => 1
        }

        actor Desk {
            mut List<int>? kept = null
            mut Page? page = null
            mut Friend? friend = null
            mut List<int> always = []
            List<int>? fixed = null
            mut int count = 0

            pub int Keep() => attempt lend kept { 1 } else { Crashed => 0 }

            pub int Turn() => attempt lend page { 1 } else { Crashed => 0 }


        """;

    /// <summary>
    /// The rows, each a line <c>== what it is</c> and the members of the actor <see cref="Head"/> opens; an error stands as its id in a comment
    /// at the end of its line.
    /// </summary>
    private const string Table = """
        == a comparison with `null` on either side
            pub bool Ask() => kept == null || null != kept || this.kept != null || (kept) == null
        == an assignment of `null`
            pub void Close() {
                kept = null
                this.kept = null
            }
        == an assignment of a value
            pub void Open() {
                kept = [1] // lent-read
            }
        == an assignment of a value through `this`
            pub void Open() {
                this.kept = [1] // lent-read
            }
        == the value of a variable
            pub bool Ask() {
                held = kept // lent-read
                return held == null
            }
        == a read in a string
            pub string Ask() => "{kept}" // lent-read
        == a comparison in a string
            pub string Ask() => "{kept == null}"
        == a member after `?.`
            pub int Ask() => kept?.Count ?? 0 // lent-read
        == a member compared with `null`
            pub bool Ask() => page?.Text == null // lent-read
        == `null` compared with a member
            pub bool Ask() => null != page?.Text // lent-read
        == the left side of `??`
            pub List<int> Ask() => kept ?? [] // lent-read
        == an argument
            pub int Ask() => Of(kept) // lent-read

            int Of(List<int>? l) => l?.Count ?? 0
        == a field of the same name of another value
            pub int Ask(Shelf s) => s.kept.Count
        == the name of an argument
            pub int Ask() => Shelf(kept: [1]).kept.Count
        == a lambda of the actor that compares
            pub bool Ask() {
                asks = () => kept == null
                return asks()
            }
        == a lambda of the actor that reads
            pub int Ask() {
                asks = () => kept?.Count ?? 0 // lent-read
                return asks()
            }
        == a comparison in the block of an `attempt`
            pub bool Ask() => attempt { kept == null } else { Crashed => false } // lent-read
        == a comparison in a block that is lent another field
            pub bool Ask() => attempt lend page { kept == null } else { Crashed => false } // lent-read
        == a block that is lent the field and makes, changes and drops it
            pub int Fill() {
                return attempt lend kept {
                    mut all = kept ?? List<int>()
                    all.Add(1)
                    kept = all
                    if all.Count > 3 {
                        kept = null
                    }

                    return all.Count
                } else {
                    Crashed => 0
                }
            }
        == a member of the value called in the block
            pub int Next() {
                return attempt lend page {
                    open = page ?? Page()
                    page = open
                    return open.Next()
                } else {
                    Crashed => 0
                }
            }
        == a method that is not `pub` and lends
            pub int Ask() => Lent()

            int Lent() => attempt lend kept { 1 } else { Crashed => 0 }
        == no field of the name
            pub int Ask() => attempt lend missing { 1 } else { Crashed => 0 } // lend-target
        == a parameter
            pub int Ask(List<int>? l) => attempt lend l { 1 } else { Crashed => 0 } // lend-target
        == a field that is not `mut`
            pub int Ask() => attempt lend fixed { 1 } else { Crashed => 0 } // lend-target
        == a field that is a number
            pub int Ask() => attempt lend count { 1 } else { Crashed => 0 } // lend-target
        == a field that holds an actor
            pub int Ask() => attempt lend friend { 1 } else { Crashed => 0 } // lend-target
        == a field that holds an actor, lent and read
            pub int Ask() => attempt lend friend { 1 } else { Crashed => 0 } // lend-target

            pub int One() => friend?.One() ?? 0
        == a field that is not `mut`, lent and read
            pub int Ask() => attempt lend fixed { 1 } else { Crashed => 0 } // lend-target

            pub int Many() => fixed?.Count ?? 0
        == the lent field through `this` in its block
            pub int Ask() => attempt lend page { this.page?.Next() ?? 0 } else { Crashed => 0 } // not supported
        == a field that is never `null`
            pub int Ask() => attempt lend always { 1 } else { Crashed => 0 } // lend-target
        == a lambda that lends
            pub int Ask() {
                asks = () => attempt lend kept { 1 } else { Crashed => 0 } // lend-target
                return asks()
            }
        == a function that lends
            pub int Ask() => 1
        }

        int Lent() {
            return attempt lend kept { 1 } else { Crashed => 0 } // lend-target
        == a lend in a block of `on crash`
            pub void Ask() {
                helper = spawn Friend() on crash (e) {
                    n = attempt lend kept { 1 } else { Crashed => 0 } // lend-target
                    print(n)
                    restart
                }
                helper.One()
            }
        == a crash as an arm
            pub int Ask(int n) => attempt { 10 / n } else { Crashed c => fail c }
        == a crash as the last statement of an arm
            pub int Ask(int n) {
                return attempt { 10 / n } else {
                    Crashed c => {
                        count = count + 1
                        fail c
                    }
                }
            }
        == a crash in an `if`
            pub int Ask(int n) {
                return attempt { 10 / n } else {
                    Crashed c => {
                        if n > 0 {
                            fail c
                        }

                        return 0
                    }
                }
            }
        == a crash in a `void` method
            pub void Ask(int n) {
                attempt { print(10 / n) } else {
                    Crashed c => fail c
                }
            }
        == a crash in a method that is not `pub`
            pub int Ask(int n) => Asked(n)

            int Asked(int n) => attempt { 10 / n } else { Crashed c => fail c } // fail-target
        == a crash in the block of an `attempt`
            pub int Ask(int n) => attempt { attempt { 10 / n } else { Crashed c => fail c } } else { Crashed => 0 } // fail-target
        == a crash in a block of `on crash`
            pub void Ask() {
                helper = spawn Friend() on crash (e) {
                    attempt { print(1) } else { Crashed c => fail c } // fail-target
                    restart
                }
                helper.One()
            }
        == a crash in a method of a class
            pub int Ask() => 1
        }

        class Plain {
            pub int Ask(int n) {
                return attempt { 10 / n } else { Crashed c => fail c } // fail-target
            }
        == a crash in the top-level code
            pub int Ask() => 1
        }

        attempt { print(1) } else { Crashed c => fail c } // fail-target

        actor Other {
            pub int Ask() => 1
        == a number that fails
            pub int Ask(int n) {
                fail n // fail-target
            }
        == a crash in a function
            pub int Ask() => 1
        }

        int Asked(int n) {
            return attempt { 10 / n } else { Crashed c => fail c } // fail-target
        == a variable named `fail`
            pub int Ask() {
                fail = 1
                return fail
            }
        == a field named `lend`
            mut int lend = 0

            pub int Ask() {
                lend = lend + 1
                return attempt { 1 } else { Crashed => 0 }
            }
        == a method named `lend`
            int lend(int n) => n + 1

            pub int Ask() => attempt { 1 } else { Crashed => lend(1) }
        == a function value of the message in its own block
            pub int Run((int) => int code) => attempt { code(1) } else { Crashed => 0 }
        == a call of it with a lambda from inside the actor
            pub int Run((int) => int code) => attempt { code(1) } else { Crashed => 0 }

            pub int Own(int n) => Run(i => i + n)
        == a lend in the block of an `attempt`
            pub int Ask() => attempt { attempt lend kept { 1 } else { Crashed => 0 } } else { Crashed => 0 } // lend-target
        == a comparison before a lend in the block of an `attempt`
            pub int Ask() {
                return attempt {
                    if kept == null { // lent-read
                        return 1
                    }

                    return attempt lend kept { 1 } else { Crashed => 0 }
                } else {
                    Crashed => 0
                }
            }
        == another field in a block that is lent one, by its value
            pub int Ask() => attempt lend kept { count + always.Count } else { Crashed => 0 }
        == a lend in a statement of a `parallel` block
            pub int Ask() {
                parallel {
                    first = attempt lend kept { 1 } else { Crashed => 0 } // lend-target
                    second = 2
                }
                return first + second
            }
        == a lend in the value of a field
            mut int started = attempt lend kept { 1 } else { Crashed => 0 } // lend-target

            pub int Ask() => started
        == a lend in the top-level code
            pub int Ask() => 1
        }

        asked = attempt lend kept { 1 } else { Crashed => 0 } // lend-target
        print(asked)

        actor Other {
            pub int Ask() => 1
        == a crash in a lambda
            pub int Ask() {
                return attempt { 10 / count } else {
                    Crashed c => {
                        ends = () => {
                            fail c // fail-target
                        }
                        ends()
                        return 1
                    }
                }
            }
        == a crash in a statement of a `parallel` block
            pub int Ask() {
                parallel {
                    first = attempt { 1 } else { Crashed c => fail c } // fail-target
                    second = 2
                }
                return first + second
            }
        == a call of it from inside the actor with a lambda in a variable
            pub int Run((int) => int code) => attempt { code(1) } else { Crashed => 0 }

            pub int Own() {
                (int) => int code = i => i
                return Run(code)
            }
        == a call of it from inside the actor with a function value that no lambda shows
            pub int Run((int) => int code) => attempt { code(1) } else { Crashed => 0 }

            int Through((int) => int code) => Run(code) // not supported

            pub int Own() => Through(i => i)
        == two calls of it with a function value that no lambda shows
            pub int Run((int) => int code) => attempt { code(1) } else { Crashed => 0 }

            int Through((int) => int code) => Run(code) // not supported

            int Again((int) => int code) => Run(code) // not supported

            pub int Own() => Through(i => i) + Again(i => i)
        == a call of it from inside the actor with a lambda that captures a mutable instance
            pub int Run((int) => int code) => attempt { code(1) } else { Crashed => 0 }

            pub int Own() {
                fresh = Page()
                return Run(i => fresh.Next()) // not supported
            }
        """;

    private static readonly IReadOnlyList<(string What, string Members)> Programs =
        [.. $"\n{Table}".Split("\n== ", StringSplitOptions.RemoveEmptyEntries).Select(row => row.Split('\n', 2)).Select(p => (p[0], p[1]))];

    /// <summary>What each row of the table is, in its order.</summary>
    internal static readonly IReadOnlyList<string> Rows = [.. Programs.Select(p => p.What)];

    public static TheoryData<string> Whats()
    {
        var data = new TheoryData<string>();
        foreach (var row in Rows)
        {
            data.Add(row);
        }

        return data;
    }

    /// <summary>The program of the row <paramref name="what"/>, and the errors its comments name, each with its line.</summary>
    internal static (string Program, List<(string Id, int Line)> Errors) ProgramOf(string what)
    {
        var program = $"{Head}{Programs.Single(p => p.What == what).Members}\n}}\n";
        var errors = program.Split('\n').Select((line, at) => (Parts: line.Split(" // "), Line: at + 1)).Where(l => l.Parts.Length > 1).Select(l => (l.Parts[^1], l.Line)).ToList();
        return (program, errors);
    }

    private List<(string Id, int Line)> Errors(string program) =>
        Builder.Compile(SourceText.FromString("program.kz", program), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted
            .Where(d => d.Kind != DiagnosticKind.Warning).Select(d => (d.IsNotSupported ? "not supported" : d.Id, d.Line)).ToList();

    [Theory]
    [MemberData(nameof(Whats))]
    public void A_program_that_lends_a_field_or_ends_a_call_has_the_errors_its_comments_name(string what)
    {
        var (program, errors) = ProgramOf(what);
        Assert.Equal(errors, Errors(program));
    }

    [Fact]
    public void The_table_holds_programs_with_each_of_the_three_errors_and_programs_without_one()
    {
        var found = Rows.Select(ProgramOf).Select(p => p.Errors).ToList();
        foreach (var id in new[] { ErrorIds.LendTarget, ErrorIds.LentRead, ErrorIds.FailTarget })
        {
            Assert.Contains(found, errors => errors.Any(e => e.Id == id));
        }

        Assert.True(found.Count(errors => errors.Count == 0) >= 15, "fewer than 15 programs of the table build");
    }
}
