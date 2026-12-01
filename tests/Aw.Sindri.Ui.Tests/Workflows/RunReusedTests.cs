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

    private async Task<WorkflowsPageViewModel> OpenedRerun(bool startRestored)
    {
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewRun;
        run["trigger"] = JsonNode.Parse($$"""{"kind":"rerun","of":"{{RunId}}","fromNode":"agent"}""");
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
