using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Infrastructure.Home;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>The aw-meta owner-answer adapter against the contract, and what it runs and how it maps each way the run ends.</summary>
[Lane(TestLane.Unit)]
public sealed class AwMetaOwnerAnswererTests : MetaOwnerAnswererContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override IMetaOwnerAnswerer Create() => Answerer(new FakeToolRunner(new ToolRun(ToolOutcome.Exited, 0, "{}")));

    [Fact]
    public async Task It_runs_owner_answer_with_the_question_the_text_and_the_team_and_no_shell()
    {
        var runner = new FakeToolRunner(new ToolRun(ToolOutcome.Exited, 0, "{}"));

        _ = await Answerer(runner).Answer("aw-dec15", 7, "use 7480; rm -rf /", Token);

        var call = Assert.Single(runner.Calls);
        Assert.Equal("/opt/aw/aw-meta", call.FileName);
        Assert.Equal(["owner-answer", "q7", "--answer", "use 7480; rm -rf /", "--json", "--team", "aw-dec15"], [.. call.Arguments]);
    }

    [Theory]
    [InlineData("Missing", "not on the PATH")]
    [InlineData("TimedOut", "time limit")]
    [InlineData("Cancelled", "nothing was recorded")]
    public async Task A_run_that_does_not_exit_is_refused_and_says_why(string outcome, string words)
    {
        var result = await Answerer(new FakeToolRunner(new ToolRun(Enum.Parse<ToolOutcome>(outcome), ExitCode: -1, ""))).Answer("aw-dec15", 7, "x", Token);

        Assert.True(result.IsError);
        Assert.Contains(words, result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_nonzero_exit_is_refused_without_echoing_what_aw_meta_printed()
    {
        var result = await Answerer(new FakeToolRunner(new ToolRun(ToolOutcome.Exited, 3, "secret-output"))).Answer("aw-dec15", 7, "x", Token);

        Assert.True(result.IsError);
        Assert.Contains("exited 3", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-output", result.Error.Message, StringComparison.Ordinal);
    }

    private static AwMetaOwnerAnswerer Answerer(FakeToolRunner runner) => new(runner, static name => name == AwMetaTeamReader.ProgramVariable ? "/opt/aw/aw-meta" : null);
}
