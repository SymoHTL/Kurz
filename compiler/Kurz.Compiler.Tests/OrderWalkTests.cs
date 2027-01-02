using Kurz.Compiler.Build;
using Xunit;

namespace Kurz.Compiler.Tests;

/// <summary>Y22: the walk of <c>--explore</c> over the orders of a test (<see cref="OrderWalk"/>), on tests that are functions here, and the text of <c>--schedule</c>.</summary>
public class OrderWalkTests
{
    private static readonly TestResult Good = new(true, [], "", "", Ms: 1);
    private static readonly TestResult Bad = new(false, ["check-failed"], "", "", Ms: 1);

    private static TestEntry Entry(string name) => new($"\"{name}\"", 1, TestRunner.DefaultBound, name, [], null);

    /// <summary>
    /// A test of <paramref name="actors"/>, each a count of its acts, every one but the last a send, in one turn after another: at a take the ready ones are the
    /// choice, and after each send but the last act of an actor, the sender against the others. It gives the letters in the order they acted.
    /// </summary>
    private static (string Trace, List<ChoicePoint> Met) Acted(int[] actors, ActorOrder order)
    {
        var met = new List<ChoicePoint>();
        var ready = Enumerable.Range(0, actors.Length).ToList();
        var left = actors.ToArray();
        var trace = "";
        int? turn = null;
        while (ready.Count > 0)
        {
            var at = turn ?? (ready.Count > 1 ? Chosen(ready.Count, false) : 0);
            var actor = ready[at];
            ready.RemoveAt(at);
            turn = null;
            while (true)
            {
                trace += (char)('a' + actor);
                if (--left[actor] == 0)
                {
                    break;
                }

                if (ready.Count > 0 && Chosen(ready.Count + 1, true) is var other and > 0)
                {
                    ready.Add(actor);
                    turn = other - 1;
                    break;
                }
            }
        }

        return (trace, met);

        int Chosen(int count, bool preempts)
        {
            met.Add(new ChoicePoint(count, preempts));
            return (int)order.Differs.FirstOrDefault(d => d.Choice == met.Count).Index;
        }
    }

    private static List<(ActorOrder Order, string Trace)> Walked(OrderWalk walk, int[] actors, Func<string, bool> passes, int together = 1)
    {
        var ran = new List<(ActorOrder, string)>();
        while (!walk.Ended)
        {
            var batch = new List<ActorOrder>();
            while (batch.Count < together && walk.Next() is { } order)
            {
                batch.Add(order);
            }

            Assert.NotEmpty(batch); // a walk that has not ended gives an order out once every result is taken
            foreach (var order in Enumerable.Reverse(batch)) // the results come in another order than the runs went out
            {
                var (trace, met) = Acted(actors, order);
                ran.Add((order, trace));
                walk.Took(order, passes(trace) ? Good : Bad, met);
            }
        }

        return ran;
    }

    private static int Factorial(int n) => n < 2 ? 1 : n * Factorial(n - 1);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Actors_that_send_nothing_are_walked_in_every_order_once_whatever_the_bound(int actors)
    {
        var walk = new OrderWalk(0, 1000);
        var ran = Walked(walk, [.. Enumerable.Repeat(1, actors)], _ => true);
        Assert.Equal(Factorial(actors), ran.Select(r => r.Trace).Distinct().Count());
        Assert.Equal((Factorial(actors), Factorial(actors), false), (ran.Count, walk.Ran, walk.Cut));
        Assert.Null(walk.Failed);
        Assert.Same(ActorOrder.Plain, ran[0].Order);
    }

    [Fact]
    public void The_bound_holds_the_preemptions_and_without_one_every_interleaving_is_reached()
    {
        // two actors of three acts each: C(6, 3) = 20 interleavings; without a preemption the two whole runs alone
        int[] actors = [3, 3];
        string[] Traces(int bound) => [.. Walked(new OrderWalk(bound, 100_000), actors, _ => true).Select(r => r.Trace).Distinct().Order(StringComparer.Ordinal)];
        Assert.Equal(["aaabbb", "bbbaaa"], Traces(0));
        Assert.Equal(20, Traces(9).Length);
        Assert.Contains("aabbba", Traces(1));
        Assert.DoesNotContain("ababab", Traces(1));
        Assert.Contains("ababab", Traces(9));
        foreach (var (order, _) in Walked(new OrderWalk(2, 100_000), actors, _ => true))
        {
            Assert.InRange(order.Preemptions, 0, 2);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(16)]
    public void The_order_that_fails_is_the_same_one_with_the_fewest_preemptions_however_many_run_at_once(int together)
    {
        var walk = new OrderWalk(3, 100_000);
        Walked(walk, [3, 3], trace => !trace.Contains("aba", StringComparison.Ordinal), together);
        var alone = new OrderWalk(3, 100_000);
        Walked(alone, [3, 3], trace => !trace.Contains("aba", StringComparison.Ordinal));
        Assert.Equal((alone.Failed!.Choices, alone.Ran, alone.Ms), (walk.Failed!.Choices, walk.Ran, walk.Ms));
        Assert.Contains("aba", Acted([3, 3], walk.Failed).Trace, StringComparison.Ordinal);
        Assert.DoesNotContain(Walked(new OrderWalk(walk.Failed.Preemptions - 1, 100_000), [3, 3], _ => true), r => r.Trace.Contains("aba", StringComparison.Ordinal));
        Assert.False(walk.Kept!.Passed);
    }

    [Fact]
    public void A_walk_that_meets_its_limit_with_orders_left_is_cut_and_one_that_ends_at_it_is_not()
    {
        (int, bool, bool) Of(int most, int together)
        {
            var walk = new OrderWalk(0, most);
            Walked(walk, [1, 1, 1], _ => true, together);
            return (walk.Ran, walk.Cut, walk.Failed is null);
        }

        foreach (var together in new[] { 1, 4 })
        {
            Assert.Equal((5, true, true), Of(5, together));
            Assert.Equal((6, false, true), Of(6, together));
            Assert.Equal((6, false, true), Of(7, together));
            Assert.Equal((1, true, true), Of(1, together));
        }
    }

    [Fact]
    public void A_run_that_does_not_repeat_the_one_it_follows_fails_and_says_so()
    {
        var walk = new OrderWalk(2, 100);
        walk.Took(walk.Next()!, Good, [new(2, false), new(3, false)]);
        walk.Took(walk.Next()!, Good, [new(2, false), new(3, false)]); // 1.1
        Assert.False(walk.Ended);
        Assert.Equal("2.1", walk.Next()!.Choices);
        var second = walk.Next()!;
        Assert.Equal("2.2", second.Choices);
        walk.Took(second, Good, [new(4, false), new(3, false)]);
        Assert.False(walk.Ended); // the result of 2.1 comes before it
        var other = new OrderWalk(2, 100);
        other.Took(other.Next()!, Good, [new(2, false), new(3, false)]);
        other.Took(other.Next()!, Good, [new(4, false), new(3, false)]);
        Assert.True(other.Ended);
        Assert.Equal("1.1", other.Failed!.Choices);
        Assert.StartsWith("the test does not repeat: after the same choices, other actors stood ready at choice 1", other.Kept!.Words[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Other_actors_at_an_equal_count_are_no_repeat_and_the_same_ones_are()
    {
        OrderWalk Second(ulong who, TestResult result)
        {
            var walk = new OrderWalk(2, 100);
            walk.Took(walk.Next()!, Good, [new(2, false, 7), new(2, false, 8)]);
            var next = walk.Next()!;
            Assert.Equal("1.1", next.Choices);
            walk.Took(next, result, [new(2, false, who), new(2, false, 9)]); // what stands ready after the choice that differs may be anything
            return walk;
        }

        Assert.Null(Second(7, Good).Failed);
        var failed = Second(7, Bad);
        Assert.Equal((false, "1.1"), (failed.Strayed, failed.Failed!.Choices));
        var strayed = Second(6, Good);
        Assert.True(strayed.Strayed);
        Assert.Equal(["the test does not repeat: after the same choices, other actors stood ready at choice 1", "help: a clock, a file, a socket or a sleep decides what its actors do; `advance` moves the clock with no wait"], strayed.Kept!.Words);
        Assert.Equal("check-failed", Second(6, Bad).Kept!.Words[0]); // its own words first
    }

    [Fact]
    public void The_text_of_an_order_reads_back_and_any_other_text_is_refused()
    {
        var order = new ActorOrder([(4, 1), (9, 2)]);
        var text = order.Text(Entry("a before b"));
        Assert.Matches("^[0-9a-f]{8}-4\\.1-9\\.2$", text);
        var (name, read) = ActorOrder.Parse(text)!.Value;
        Assert.Equal((ActorOrder.NameOf(Entry("a before b")), "4.1-9.2"), (name, read.Choices));
        Assert.NotEqual(name, ActorOrder.NameOf(Entry("b before a")));
        Assert.NotEqual(name, ActorOrder.NameOf(Entry("a before b") with { Row = "(1)" }));
        Assert.Equal("", ActorOrder.Parse(name)!.Value.Order.Choices);
        foreach (var wrong in new[] { "", "4.1", "7f3a9c2", "7F3A9C21", "7f3a9c21-", "7f3a9c21-4", "7f3a9c21-4.0", "7f3a9c21-0.1", "7f3a9c21-4.1-4.2", "7f3a9c21-9.1-4.1", "7f3a9c21-4.1.1", "7f3a9c21-+4.1", "7f3a9c21-4.1234567890123456789" })
        {
            Assert.Null(ActorOrder.Parse(wrong));
        }
    }

    [Fact]
    public void An_order_the_program_does_not_have_names_the_choice()
    {
        var order = new ActorOrder([(1, 1), (3, 2)]);
        Assert.Null(order.Misfit([new(2, false), new(5, true), new(3, false)]));
        Assert.Equal("it names choice 3, and this run made 2", order.Misfit([new(2, false), new(5, true)]));
        Assert.Equal("at choice 3 it takes 2, and this run had 0 to 1", order.Misfit([new(2, false), new(5, true), new(2, true)]));
    }

    [Fact]
    public void The_choices_of_a_file_cut_short_are_those_that_stand_whole()
    {
        byte[] bytes = [5, 0, 0, 0, 0, 0, 0, 0, 1, 2, 0, 0, 0, 0, 0, 255, 4, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0, 1];
        Assert.Equal([new ChoicePoint(2, true, 0xFF00000000000201), new ChoicePoint(2, false, 3)], ChoicePoint.Read(bytes));
    }
}
