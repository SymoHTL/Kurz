using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestCollectionOrderer("Kurz.Compiler.Tests.LongestFirst", "Kurz.Compiler.Tests")]

namespace Kurz.Compiler.Tests;

/// <summary>
/// Starts the classes whose tests take longest before the others. The tests of a class run one after another while classes run beside one
/// another, and xunit starts the classes in an order it draws anew for each run: where the longest class of a part began last, the part took its
/// whole time on top of the others' (issue K1182).
/// </summary>
public sealed class LongestFirst : ITestCollectionOrderer
{
    /// <summary>The classes that start first, the longest one first, as <c>tools/compiler_gate.py</c> names the longest of each part of a run.</summary>
    internal static readonly IReadOnlyList<Type> Longest = [typeof(SelfHostTests), typeof(SelfHostTestsBeside), typeof(RunTests), typeof(RunTestsBeside), typeof(CommandTests), typeof(ListTests), typeof(InputsTests)];

    /// <summary>The collections of <see cref="Longest"/> in its order, then every other in the order it came in.</summary>
    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections) =>
        testCollections.OrderBy(c => Enumerable.Range(0, Longest.Count).FirstOrDefault(i => c.DisplayName.Split(' ').Contains(Longest[i].FullName), Longest.Count));
}

public sealed class LongestFirstTests
{
    /// <summary>Takes xunit's messages, none of which says anything here.</summary>
    private sealed class NoSink : LongLivedMarshalByRefObject, IMessageSink
    {
        public bool OnMessage(IMessageSinkMessage message) => true;
    }

    /// <summary>The collection xunit makes for each class is the one <see cref="LongestFirst"/> looks for, and it moves no other.</summary>
    [Fact]
    public void The_longest_classes_start_first_and_the_others_stay_in_the_order_they_came_in()
    {
        var assembly = Reflector.Wrap(typeof(LongestFirst).Assembly);
        var collections = new CollectionPerClassTestCollectionFactory(new TestAssembly(assembly), new NoSink());
        ITestCollection Of(Type type) => collections.Get(Reflector.Wrap(type));
        Type[] others = [typeof(SelfHostTestsAlone), typeof(CheckerTests), typeof(LongestFirstTests)];
        var ordered = new LongestFirst().OrderTestCollections([.. others.Select(Of), .. LongestFirst.Longest.Reverse().Select(Of)]);
        Assert.Equal([.. LongestFirst.Longest.Select(t => Of(t).DisplayName), .. others.Select(t => Of(t).DisplayName)], ordered.Select(c => c.DisplayName));

        // xunit takes the orderer from the assembly by the names of its type and of its assembly
        var given = typeof(LongestFirst).Assembly.GetCustomAttributesData().Single(a => a.AttributeType == typeof(TestCollectionOrdererAttribute)).ConstructorArguments;
        Assert.Equal([typeof(LongestFirst).FullName, typeof(LongestFirst).Assembly.GetName().Name], given.Select(a => a.Value));
    }
}
