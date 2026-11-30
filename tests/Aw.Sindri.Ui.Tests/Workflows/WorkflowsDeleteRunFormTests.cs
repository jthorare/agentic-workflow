using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The Delete confirm's run form, second round (#4659): its Close, and Cancel the run, which holds Delete until the run has ended.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteRunFormTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // morning-check served off and opened; its delete is refused with the 115 golden, which names the run morning-check@1:1: the run form
    private async Task<WorkflowsPageViewModel> RunForm()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        Assert.True(page.IsDeleteInFlightForm);
        return page;
    }

    // the runs list as served from now on, with the 115's run (the last row of the golden) in the given status
    private void ServeRunAs(string status)
    {
        var runs = Golden("workflows-slug-runs", "list-three");
        runs["runs"]![2]!["status"] = status;
        _f.Server.WorkflowRunsAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, runs.ToJsonString());
    }

    [Fact]
    public async Task The_run_forms_first_button_reads_Close_and_the_other_forms_read_Cancel()
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        Assert.Equal("Cancel", page.DeleteCancelText);

        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        await page.ConfirmDelete(Token);

        Assert.Equal((true, "Close", "Cancel the run"), (page.IsDeleteInFlightForm, page.DeleteCancelText, page.DeleteCancelRunText));   // one cancel in the row, not two (#4659)
    }
}
