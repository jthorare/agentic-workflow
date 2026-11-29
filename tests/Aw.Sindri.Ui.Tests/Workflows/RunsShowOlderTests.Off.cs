using System.Net;
using Aw.Sindri.Ui.Testing;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

// Show older runs (continued): a re-read that says the workflow is off (#4580).
public sealed partial class RunsShowOlderTests
{
    [Fact]
    public async Task A_Show_older_page_that_lands_after_a_re_read_said_off_is_dropped()
    {
        ServeNewest(more: true, (5, "running"), (4, "succeeded"), (3, "failed"));
        _f.Server.WorkflowRunsPageAnswer = (_, _) => Runs(more: false, (2, "succeeded"), (1, "succeeded"));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowRunsPageGate = gate;
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        var older = page.Runs.ShowMore(Url, Token);
        _f.Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-GRAPH-105", "'morning-check' has no active revision");   // turned off meanwhile

        await page.RetryRuns(Token);   // the re-read says "off" while Show older is on the way
        Assert.False(page.Runs.IsLoadingMore);
        gate.SetResult();
        await older;

        Assert.Empty(Ids(page.Runs));   // the page asked for before the pause never lands under the "off" line
        Assert.True(page.Runs.IsEmpty);
        Assert.False(page.Runs.IsLoadingMore);
        Assert.False(page.Runs.HasMore);
    }
}
