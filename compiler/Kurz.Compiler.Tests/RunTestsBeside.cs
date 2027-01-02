using Xunit;
using Xunit.Abstractions;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The other half of the built cases of <see cref="RunTests"/>, every second one, in a class of their own, since xunit runs the tests of a class one
/// after another and classes beside one another: that class with all of them took 2212 of the 2319 seconds of its part of the suite on Windows
/// (run 53000495282). What a run of a case is held to stands at its method there.
/// </summary>
public sealed class RunTestsBeside(Toolchain toolchain, ITestOutputHelper output) : IClassFixture<Toolchain>
{
    private readonly RunTests tests = new(toolchain, output);

    [Theory]
    [MemberData(nameof(RunTests.CasesBeside), MemberType = typeof(RunTests))]
    public void A_built_case_runs_as_its_header_says(string relativePath) => tests.A_built_case_runs_as_its_header_says(relativePath);

    [Theory]
    [MemberData(nameof(RunTests.CasesBeside), MemberType = typeof(RunTests))]
    public void A_built_case_runs_as_its_header_says_where_no_freed_block_can_be_read(string relativePath) =>
        tests.A_built_case_runs_as_its_header_says_where_no_freed_block_can_be_read(relativePath);
}
