using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>#4785: in a re-run, a step the engine took from the source run says "Reused from run #N" on its chip, and pressing the chip's run opens the source.</summary>
[Lane(TestLane.Unit)]
public sealed class RunReusedTests
{
    private const string NewRun = "morning-check@1:4";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorkflowsPageViewModel> OpenedRerun(bool startRestored, string source = RunId)
    {
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewRun;
        run["trigger"] = JsonNode.Parse($$"""{"kind":"rerun","of":"{{source}}","fromNode":"agent"}""");
        run["triggerKind"] = "rerun";
        if (startRestored)
        {
            run["nodes"]![0]!["restored"] = true;
        }

        _f.Server.WorkflowRunAnswers[NewRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(NewRun, Token);
        return page;
    }

    private static NodeRunViewModel Row(WorkflowsPageViewModel page, string node) => page.Run.Groups.Single(g => string.Equals(g.Node, node, StringComparison.Ordinal)).Runs[0];

    [Fact]
    public async Task A_restored_step_reads_Reused_from_the_source_run_in_place_of_its_status_chip()
    {
        var page = await OpenedRerun(startRestored: true);

        var start = Row(page, "start");
        Assert.True(start.IsReused);
        Assert.False(start.ShowsStatusChip);
        Assert.Equal("Reused from run #1", start.ReusedText);
        Assert.Equal(RunId, start.ReusedFromId);
        Assert.False(Row(page, "agent").IsReused);
        Assert.True(Row(page, "agent").ShowsStatusChip);
    }

    // Test runs count from 1,000,000,000 (WorkflowRunNumbers.TestFirst); the page shows their place in that count (#5360).
    [Theory]
    [InlineData("morning-check@1:1000000000", "test run #1")]
    [InlineData("morning-check@1:1000000011", "test run #12")]
    [InlineData("morning-check@1:999999999", "run #999999999")]   // the highest live number
    public async Task A_re_run_of_a_test_run_names_it_by_a_short_test_number_on_the_chip_and_under_the_header(string source, string name)
    {
        var page = await OpenedRerun(startRestored: true, source);

        Assert.Equal("Reused from " + name, Row(page, "start").ReusedText);
        Assert.Equal("Re-run of " + name + " from Check the repos", page.Run.RerunOfText);
        Assert.Equal(source, page.Run.RerunOfId);   // the link still opens the run by its whole id
    }

    [Fact]
    public async Task A_re_run_with_no_restored_step_has_no_reused_chip()
    {
        var page = await OpenedRerun(startRestored: false);

        Assert.All(page.Run.Groups.SelectMany(static g => g.Runs), static r => Assert.False(r.IsReused));
    }

    [Fact]
    public async Task The_source_run_a_reused_chip_names_opens_when_the_page_opens_it()
    {
        var page = await OpenedRerun(startRestored: true);

        await page.OpenRun(Row(page, "start").ReusedFromId, Token);

        Assert.Equal(RunId, page.Run.Id);
        Assert.All(page.Run.Groups.SelectMany(static g => g.Runs), static r => Assert.False(r.IsReused));
    }
}
