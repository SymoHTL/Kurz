using Kurz.Compiler.Build;
using Kurz.Compiler.Text;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary> U12, U47, Z5: the lint <c>move-copies</c> at a <c>move</c> of a value that another variable of the function is proven to hold (design record,
/// section 3): each way a value gets into another variable, each way the proof ends, and each place that takes with <c>move</c>. A program the lint says
/// nothing about is one of the rows, since a warning that is wrong is the defect the lint has to avoid. No row reads the holder behind the <c>move</c>, which
/// ends it too (U12).
/// </summary>
public sealed class HeldValueTests(Toolchain toolchain) : IClassFixture<Toolchain>
{
    private const string Before = """
        class Job(mut int N)
        class Box {
            pub mut Job? Item = null
            pub mut weak Job? Seen = null
            pub void Clear() {
                Item = null
            }
        }
        class Holder(Job Item)
        class Made {
            pub mut int N = 0
            pub Made(Job job) {
                N = job.N
            }
        }
        data Card(string Name, Job Item)
        int Count(Job job) => job.N
        void Emptied(Box full) => full.Clear()
        actor Worker {
            pub void Run(Job job) => print(job.N)
        }
        w = spawn Worker()
        one = Job(1)

        """;

    private List<string> Lints(string text)
    {
        var compilation = Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true);
        return compilation.Diagnostics.Sorted.Select(d => $"{d.Line} {d.Id}").ToList();
    }

    /// <summary>The program moves the value behind <paramref name="between"/>; <paramref name="held"/> says whether the lint stands at the move.</summary>
    [Theory]
    [InlineData("mut jobs = List<Job>()\njobs.Add(one)", true)]
    [InlineData("mut jobs = List<Job>()\njobs.Insert(0, one)", true)]
    [InlineData("mut jobs = [Job(2)]\njobs[0] = one", true)]
    [InlineData("mut jobs = Map<string, Job>()\njobs[\"a\"] = one", true)]
    [InlineData("box = Box()\nbox.Item = one", true)]
    [InlineData("box = Box()\nbox.Seen = one", true)]
    [InlineData("mut same = Job(2)\nprint(same.N)\nsame = one", true)]
    [InlineData("mut jobs = [Job(3)]\nprint(jobs.Count)\njobs = [Job(2), one]", true)]
    [InlineData("mut held = Holder(Job(2))\nprint(held.Item.N)\nheld = Holder(one)", true)]
    [InlineData("mut card = Card(\"b\", Job(2))\nprint(card.Name)\ncard = Card(\"a\", one)", true)]
    [InlineData("mut cards = [Card(\"b\", Job(2))]\nprint(cards.Count)\ncards = [Card(\"a\", one)]", true)]
    [InlineData("mut jobs = List<Job>()\njobs.Add(one)\njobs.Add(Job(2))\njobs.Insert(0, Job(3))", true)] // an item more lets go of none
    [InlineData("mut jobs = List<Job>()\njobs.Add(one)\nprint(one.N)", true)] // a read of the value itself lets go of none
    [InlineData("mut made = Made(Job(2))\nprint(made.N)\nmade = Made(one)", false)] // a constructor of the body keeps what it likes
    [InlineData("print(Count(one))", false)]
    [InlineData("mut jobs = List<Job>()\njobs.Add(copy one)", false)]
    [InlineData("mut jobs = List<Job>()\njobs.Add(one)\njobs.Clear()", false)]
    [InlineData("mut jobs = List<Job>()\njobs.Add(one)\njobs = List<Job>()", false)]
    [InlineData("mut jobs = List<Job>()\njobs.Add(one)\nprint(jobs.Count)", false)] // a read of the holder ends the proof, whatever it does
    [InlineData("mut jobs = List<Job>()\nif one.N > 1 {\n    jobs.Add(one)\n}", false)]
    [InlineData("if one.N > 0 {\n    mut jobs = List<Job>()\n    jobs.Add(one)\n}", false)]
    [InlineData("box = Box()\nbox.Item = one\nbox.Clear()", false)]
    [InlineData("box = Box()\nsame = box\nbox.Item = one\nEmptied(same)", false)] // another name of the instance
    [InlineData("box = Box()\nclear = () => box.Clear()\nbox.Item = one\nclear()", false)]
    [InlineData("box = Box()\nbox.Item = one\nprint(one.N)", false)] // what an instance holds reaches it, so a read of the value is one of its region
    public void A_move_of_what_another_variable_is_proven_to_hold_warns(string between, bool held)
    {
        var text = $"{Before}{between}\nw.Run(move one)\n";
        var line = text.Split('\n').Length - 1;
        Assert.Equal(held ? [$"{line} move-copies"] : [], Lints(text));
        // the mark before the statement silences it, and is one too many where nothing warns (E5)
        Assert.Equal(held ? [] : [$"{line} allow-unneeded"], Lints(text.Replace("\nw.Run(move one)", "\nallow move-copies w.Run(move one)", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A list, a map or a <c>data</c> value that is moved: a change through its own name gives it a block of its own (M3), which no holder has, so a read of its <c>mut</c>
    /// variable ends the proof, whatever it does.
    /// </summary>
    [Theory]
    [InlineData("List<Job>", "a = [one]\nmut b = [Job(2)]\nprint(b.Count)\nb = a", true)]
    [InlineData("List<Job>", "a = [one]\nmut outer = List<List<Job>>()\nouter.Add(a)\nprint(a.Count)", true)] // no `mut`, so no read changes it
    [InlineData("List<Job>", "mut a = [one]\nmut b = [Job(2)]\nprint(b.Count)\na.Add(Job(2))\nb = a", true)]
    [InlineData("List<Job>", "mut a = [one]\nmut b = [Job(2)]\nprint(b.Count)\nb = a\na.Add(Job(2))", false)]
    [InlineData("List<Job>", "a = [one]\nmut b = [Job(2)]\nprint(b.Count)\nb = a\nb.Add(Job(2))", false)] // the item gives the second name a list of its own
    [InlineData("List<Job>", "mut a = [one]\nmut b = [Job(2)]\nprint(b.Count)\nb = a\na.Clear()", false)]
    [InlineData("List<Job>", "mut a = [one]\nmut b = [Job(2)]\nprint(b.Count)\nb = a\na[0] = Job(2)", false)]
    [InlineData("List<Job>", "mut a = [one]\nmut outer = List<List<Job>>()\nouter.Add(a)\na.Add(Job(2))", false)]
    [InlineData("List<Job>", "mut a = [one]\nmut outer = List<List<Job>>()\na.Add(Job(2))\nouter.Add(a)", true)]
    [InlineData("Map<string, Job>", "mut a = Map<string, Job>()\nmut outer = List<Map<string, Job>>()\na[\"x\"] = one\nouter.Add(a)", true)]
    [InlineData("Map<string, Job>", "mut a = Map<string, Job>()\nmut outer = List<Map<string, Job>>()\nouter.Add(a)\na[\"x\"] = one", false)]
    [InlineData("Card", "mut a = Card(\"a\", one)\nmut b = a\nprint(a.Name)\nprint(b.Name)\na = Card(\"b\", one)\nb = a", true)]
    [InlineData("Card", "mut a = Card(\"a\", one)\nmut b = Card(\"c\", Job(2))\nprint(b.Name)\nb = a\na = a with { Name = \"b\" }", false)]
    public void A_move_of_a_value_that_is_no_instance_warns_until_its_variable_is_read(string type, string between, bool held)
    {
        var text = $"{Before}actor Taker {{\n    pub void Take({type} held) => print(\"taken\")\n}}\nt = spawn Taker()\nw.Run(copy one)\n{between}\nt.Take(move a)\n";
        Assert.Equal(held ? [$"{text.Split('\n').Length - 1} move-copies"] : [], Lints(text));
    }

    /// <summary>Each place that takes with <c>move</c> into another actor warns, a call in the same actor does not: its <c>move</c> copies nothing (U12).</summary>
    [Theory]
    [InlineData("actor Own(Job First) {\n    pub int Get() => First.N\n}\nprint((spawn Own(move one)).Get())", 1)]
    [InlineData("parallel {\n    Print(move one)\n    print(2)\n}", 1)]
    [InlineData("n = attempt {\n    return Taken(move one)\n} else {\n    Crashed => 0\n}\nprint(n)", 1)]
    [InlineData("print(Taken(move one))", 0)]
    public void A_place_that_crosses_into_another_actor_warns(string taking, int lints)
    {
        var text = $"{Before}void Print(move Job job) => print(job.N)\nint Taken(move Job job) => job.N\nw.Run(copy one)\nmut jobs = List<Job>()\njobs.Add(one)\n{taking}\n";
        var line = Array.FindIndex(text.Split('\n'), l => l.Contains("(move one)", StringComparison.Ordinal)) + 1;
        Assert.Equal(Enumerable.Repeat($"{line} move-copies", lints), Lints(text));
    }

    /// <summary>M7: a <c>mut</c> parameter may put another instance in the place of the one it was given, which the holder keeps.</summary>
    [Fact]
    public void An_instance_given_to_a_mut_parameter_is_held_by_none()
    {
        const string renew = "void Renew(mut Job j) {\n    j = Job(j.N + 1)\n}\nw.Run(copy one)\nmut two = Job(2)\nmut jobs = List<Job>()\n";
        var line = (Before + renew).Split('\n').Length + 2;
        Assert.Equal([$"{line} move-copies"], Lints($"{Before}{renew}Renew(mut two)\njobs.Add(two)\nw.Run(move two)\n"));
        Assert.Empty(Lints($"{Before}{renew}jobs.Add(two)\nRenew(mut two)\nw.Run(move two)\n"));
    }

    /// <summary>The text names the variable that holds the value and the line at which it took it.</summary>
    [Fact]
    public void The_text_names_the_holder_and_its_line()
    {
        var text = Before + "mut jobs = List<Job>()\njobs.Add(one)\nw.Run(move one)\n";
        var line = text.Split('\n').Length - 2;
        var message = Assert.Single(Builder.Compile(SourceText.FromString("program.kz", text), [], toolchain.Runtime, testBuild: true).Diagnostics.Sorted).Message;
        Assert.Contains("`jobs`", message, StringComparison.Ordinal);
        Assert.Contains($"line {line}", message, StringComparison.Ordinal);
    }
}
