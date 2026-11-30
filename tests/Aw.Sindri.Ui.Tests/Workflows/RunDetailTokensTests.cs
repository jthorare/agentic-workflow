using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.ViewModels;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#3805: the run page's header shows the tokens the run used, against its budget when it has one; a run that used none and has no budget shows nothing.</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailTokensTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_run_with_a_budget_shows_used_over_budget()
    {
        var served = Golden("workflow-runs-run", "finished");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = 5000 };
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.Equal(("1,200 / 5,000 tokens", true), (run.TokensText, run.HasTokens));
    }

    [Fact]
    public async Task A_run_with_no_budget_shows_what_it_used()
    {
        var served = Golden("workflow-runs-run", "finished");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = null };
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.Equal("1,200 tokens", run.TokensText);
    }

    [Fact]
    public async Task A_run_that_used_none_and_has_no_budget_shows_nothing()
    {
        var run = await _f.OpenedRun(Token);

        Assert.Equal((string.Empty, false), (run.TokensText, run.HasTokens));
    }

    [Fact]
    public async Task A_run_that_ended_over_its_budget_shows_the_tokens_in_the_failed_colour()
    {
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = 1000 };
        served["error"] = "SND-GRAPH-135: the run has used 1200 of its 1000-token budget, so 'ask' did not start";
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.True(run.TokensOver);
    }

    [Fact]
    public async Task A_parent_whose_child_run_hit_the_budget_but_is_itself_under_its_own_keeps_the_quiet_colour()
    {
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = 100, ["budget"] = 1000 };
        served["error"] = "node 'sub' failed: SND-GRAPH-102: the called run nightly@1-1 failed: node 'ask' failed: SND-GRAPH-135: the run has used 1200 of its 1000-token budget, so 'ask' did not start";
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.False(run.TokensOver);
    }

    [Fact]
    public async Task A_parent_at_its_own_budget_whose_child_run_hit_the_budget_keeps_the_quiet_colour()
    {
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = 1000 };
        served["error"] = "node 'sub' failed: SND-GRAPH-102: the called run nightly@1-1 failed: node 'ask' failed: SND-GRAPH-135: the run has used 600 of its 500-token budget, so 'ask' did not start";
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.False(run.TokensOver);
    }

    [Fact]
    public async Task A_run_that_hit_its_budget_inside_a_loop_shows_the_tokens_in_the_failed_colour()
    {
        // a loop failure names its node and item once, then the bare error
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = 1000 };
        served["error"] = "node 'ask' failed on item 2: SND-GRAPH-135: the run has used 1200 of its 1000-token budget, so 'ask' did not start";
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.True(run.TokensOver);
    }

    [Theory]
    [InlineData(5000L)]
    [InlineData(null)]
    public async Task A_run_that_ended_on_its_own_budget_stays_in_the_failed_colour_when_the_budget_shown_is_a_later_one(long? shown)
    {
        // a run from before its budget was kept is served the profile's budget as it is now: raised, or taken away, since the run ended
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = shown };
        served["error"] = "node 'ask' failed: SND-GRAPH-135: the run has used 1200 of its 1000-token budget, so 'ask' did not start";
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.True(run.TokensOver);
    }

    [Fact]
    public async Task A_run_that_failed_for_another_reason_keeps_the_quiet_colour()
    {
        var served = Golden("workflow-runs-run", "failed");
        served["tokens"] = new JsonObject { ["used"] = 1200, ["budget"] = 5000 };
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.False(run.TokensOver);
    }

    [Theory]
    [InlineData(0L, 100L, "0 / 100 tokens")]
    [InlineData(150L, 100L, "150 / 100 tokens")]
    [InlineData(7L, null, "7 tokens")]
    public void The_label_says_used_and_budget(long used, long? budget, string expected) =>
        Assert.Equal(expected, Labels.WfRunTokens(new WorkflowRunTokens(used, budget)));

    [Fact]
    public void A_sindri_that_serves_no_tokens_shows_nothing() => Assert.Equal(string.Empty, Labels.WfRunTokens(tokens: null));
}
