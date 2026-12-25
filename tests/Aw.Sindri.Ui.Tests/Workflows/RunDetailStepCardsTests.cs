using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The run page's step cards (#6567): each is headed by the title its graph box has, and the skipped steps fold into one line.</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailStepCardsTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_step_card_is_headed_by_the_title_the_graph_shows()
    {
        var run = await _f.OpenedRun(Token);

        Assert.Equal(["When called", "Check the repos"], run.Groups.Select(g => g.HeaderText), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_step_the_read_revision_does_not_have_keeps_its_id()
    {
        var served = WorkflowsFixture.Golden("workflow-runs-run", "finished");
        Step(served, "agent")["node"] = "removed_later";
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.Equal("removed_later", run.Groups[1].HeaderText);
    }

    [Fact]
    public async Task A_run_with_no_skipped_step_shows_every_card_and_no_skipped_line()
    {
        var run = await _f.OpenedRun(Token);

        Assert.Equal((2, false), (run.ShownGroups.Count, run.HasSkipped));
    }

    [Theory]
    [InlineData(1, "1 step skipped")]
    [InlineData(2, "2 steps skipped")]
    public async Task Skipped_steps_fold_into_one_line(int count, string expected)
    {
        var served = WorkflowsFixture.Golden("workflow-runs-run", "finished");
        foreach (var node in served["nodes"]!.AsArray().TakeLast(count))
        {
            node!["status"] = "skipped";
        }

        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.Equal((true, expected, 2 - count, count), (run.HasSkipped, run.SkippedText, run.ShownGroups.Count, run.SkippedGroups.Count));
    }

    [Fact]
    public async Task A_loop_step_with_one_item_that_ran_is_not_folded_away()
    {
        var served = WorkflowsFixture.Golden("workflow-runs-run", "finished");
        var skipped = Step(served, "agent").DeepClone();
        (skipped["itemIndex"], skipped["status"]) = (2, "skipped");
        Step(served, "agent")["itemIndex"] = 1;
        served["nodes"]!.AsArray().Add(skipped);
        _f.ServeRun(served);

        var run = await _f.OpenedRun(Token);

        Assert.Equal((2, false), (run.ShownGroups.Count, run.HasSkipped));
    }

    private static JsonNode Step(JsonNode served, string node) => served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], node, StringComparison.Ordinal))!;
}
