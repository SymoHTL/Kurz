using Xunit;
using Xunit.Abstractions;

namespace Kurz.Compiler.Tests;

/// <summary>
/// The tests of <see cref="SelfHostTests"/> that take longest and need nothing another test of it left, in a class of their own, since xunit runs
/// the tests of a class one after another and classes beside one another: that class whole took 1404 of the 2127 seconds of its part of the
/// suite on Windows (issue K1182, run 52838241219). What each test does stands at its method there. This class builds a stage 1 of its own, since
/// xunit shares a class's fixture with no other class, and <see cref="Stage1"/> makes one build at a time.
/// </summary>
public sealed class SelfHostTestsBeside(Stage1 stage1, ITestOutputHelper output) : IClassFixture<Stage1>
{
    private readonly SelfHostTests tests = new(stage1, output);

    [Theory]
    [MemberData(nameof(SelfHostTests.ReleasedCases), MemberType = typeof(SelfHostTests))]
    public void A_case_of_an_actor_stage_1_builds_for_release_runs_as_its_header_says_on_four_worker_threads(string relativePath) =>
        tests.A_case_of_an_actor_stage_1_builds_for_release_runs_as_its_header_says_on_four_worker_threads(relativePath);

    [Fact]
    public void Stage_1_runs_the_programs_this_suite_runs() => tests.Stage_1_runs_the_programs_this_suite_runs();

    [Fact]
    public void Stage_1_runs_a_folder_of_the_corpus_with_the_grants_its_headers_name() => tests.Stage_1_runs_a_folder_of_the_corpus_with_the_grants_its_headers_name();

    [Fact]
    public void A_program_stage_1_builds_keeps_the_writes_of_a_method_and_of_the_code_it_calls() =>
        tests.A_program_stage_1_builds_keeps_the_writes_of_a_method_and_of_the_code_it_calls();

    [Fact]
    public void Stage_1_runs_the_tests_under_many_seeds_as_this_command_does() =>
        tests.Stage_1_runs_the_tests_under_many_seeds_as_this_command_does();

    [Fact]
    public void Stage_1_runs_the_tests_a_change_reaches_as_this_command_does() =>
        tests.Stage_1_runs_the_tests_a_change_reaches_as_this_command_does();

    [Fact]
    public void Stage_1_ends_a_long_run_on_an_interrupt_as_this_command_does() =>
        tests.Stage_1_ends_a_long_run_on_an_interrupt_as_this_command_does();

    [Fact]
    public void Stage_1_ends_what_a_test_started_at_its_bound_and_at_a_signal() => tests.Stage_1_ends_what_a_test_started_at_its_bound_and_at_a_signal();

    [Fact]
    public void Stage_1_makes_each_change_of_a_program_as_this_command_does() =>
        tests.Stage_1_makes_each_change_of_a_program_as_this_command_does();

    [Fact]
    public void Stage_1_searches_the_inputs_of_a_test_for_a_time_as_this_command_does() =>
        tests.Stage_1_searches_the_inputs_of_a_test_for_a_time_as_this_command_does();

    [Fact]
    public void Stage_1_watches_a_program_as_this_command_does() =>
        tests.Stage_1_watches_a_program_as_this_command_does();

    [Fact]
    public void Stage_1_counts_what_the_tests_run_as_this_command_does() =>
        tests.Stage_1_counts_what_the_tests_run_as_this_command_does();

    [Fact]
    public void Stage_1_walks_the_orders_of_a_tests_actors_as_this_command_does() =>
        tests.Stage_1_walks_the_orders_of_a_tests_actors_as_this_command_does();

    [Fact]
    public void Stage_1_tests_a_program_as_this_command_does() =>
        tests.Stage_1_tests_a_program_as_this_command_does();

    [Theory]
    [MemberData(nameof(PackageTests.Packages), MemberType = typeof(PackageTests))]
    public void Stage_1_passes_the_tests_of_a_package(string package, int count) =>
        tests.Stage_1_passes_the_tests_of_a_package(package, count);

    [Fact]
    public void Stage_1_runs_the_samples_of_documentation_as_this_command_does() =>
        tests.Stage_1_runs_the_samples_of_documentation_as_this_command_does();

    [Fact]
    public void Stage_1_tests_the_case_files_of_a_folder_as_this_command_does() =>
        tests.Stage_1_tests_the_case_files_of_a_folder_as_this_command_does();

    [Fact]
    public void A_program_stage_1_builds_holds_a_list_no_longer_than_the_read_of_its_part() =>
        tests.A_program_stage_1_builds_holds_a_list_no_longer_than_the_read_of_its_part();

    [Fact]
    public void A_test_build_links_an_optimised_library_to_a_program_that_is_not() =>
        tests.A_test_build_links_an_optimised_library_to_a_program_that_is_not();

    [Fact]
    public void The_runtime_stage_1_writes_lets_go_of_every_block_it_made_once() =>
        tests.The_runtime_stage_1_writes_lets_go_of_every_block_it_made_once();

    [Fact]
    public void Stage_1_holds_and_stores_the_snapshots_this_command_does() =>
        tests.Stage_1_holds_and_stores_the_snapshots_this_command_does();

    [Theory]
    [InlineData("windows-x86-64", false)]
    [InlineData("windows-x86-64", true)]
    [InlineData("linux-arm64", false)]
    [InlineData("linux-arm64", true)]
    public void Stage_1_links_a_program_for_another_machine_with_a_runtime_made_for_it(string target, bool release) =>
        tests.Stage_1_links_a_program_for_another_machine_with_a_runtime_made_for_it(target, release);

    [Fact]
    public void Stage_1_builds_for_the_cpu_that_cpu_names_as_this_command_does() =>
        tests.Stage_1_builds_for_the_cpu_that_cpu_names_as_this_command_does();

}
