using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace Kurz.Compiler.Tests;

/// <summary>The tests that hold a time and so run one after another, once every test that runs beside others has ended.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RunsAlone
{
    internal const string Name = "alone";
}

/// <summary>
/// The compare of the stages (<see cref="SelfHostTests.CompareStages"/>), whose budget is a time: beside the suite's other tests it measured
/// how busy the runner was (issue K933). Its class builds a stage 1 of its own, since xunit shares a class's fixture with no other class.
/// </summary>
[Collection(RunsAlone.Name)]
public sealed class SelfHostTestsAlone(Stage1 stage1, ITestOutputHelper output) : IClassFixture<Stage1>
{
    [Fact]
    public void Stage_2_writes_the_ir_stage_1_writes_for_its_own_source_and_every_case_stage_1_reads() =>
        new SelfHostTests(stage1, output).CompareStages();

    /// <summary>The times of runs of the forge, with a compiler as it should be and with one that read a program more than once (<see cref="SelfHostTests.CompareTimes"/>); the row of Arm
    /// that passes has the 75 s of the budget before in place of a run's time, since a run that passes there prints none.</summary>
    [Theory]
    [InlineData(true, Architecture.X64, 83.1, 27.9, true)]
    [InlineData(true, Architecture.X64, 60.7, 20.8, true)]
    [InlineData(true, Architecture.X64, 92.5, 17.6, false)]
    [InlineData(false, Architecture.X64, 61.2, 13.5, true)]
    [InlineData(false, Architecture.X64, 171.4, 21.9, false)]
    [InlineData(true, Architecture.Arm64, 75.0, 14.6, true)]
    [InlineData(true, Architecture.Arm64, 144.8, 14.6, false)]
    public void The_budget_of_the_compare_follows_the_machine_and_finds_a_slower_compiler(bool linux, Architecture machine, double compare, double runtime, bool within) =>
        Assert.Equal(within, TimeSpan.FromSeconds(compare) < SelfHostTests.CompareBudget(TimeSpan.FromSeconds(runtime), linux, machine));

    /// <summary>The collection of this class is one xunit runs beside no other, which <see cref="SelfHostTests.CompareBudget"/> rests on.</summary>
    [Fact]
    public void The_compare_of_the_stages_runs_beside_no_other_test()
    {
        var collection = typeof(SelfHostTestsAlone).GetCustomAttributesData().Single(a => a.AttributeType == typeof(CollectionAttribute));
        var definition = typeof(SelfHostTestsAlone).Assembly.GetTypes().SelectMany(t => t.GetCustomAttributesData())
            .Single(a => a.AttributeType == typeof(CollectionDefinitionAttribute) && Equals(a.ConstructorArguments[0].Value, collection.ConstructorArguments[0].Value));
        Assert.Contains(definition.NamedArguments, n => n.MemberName == nameof(CollectionDefinitionAttribute.DisableParallelization) && Equals(n.TypedValue.Value, true));
    }
}
