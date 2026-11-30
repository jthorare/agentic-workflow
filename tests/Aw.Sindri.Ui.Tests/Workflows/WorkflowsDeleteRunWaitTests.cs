using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The Delete confirm while it waits for a cancelled run to end, third round (#4682): where the cancel's answer lands, which reads see the run end, and the way out.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteRunWaitTests
{
    private const string Waiting = "Cancel sent. Waiting for the run to end.";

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

    // every property the page says changed from now on, in order
    private static List<string> Told(WorkflowsPageViewModel page)
    {
        var told = new List<string>();
        page.PropertyChanged += (_, e) => told.Add(e.PropertyName ?? string.Empty);
        return told;
    }

    [Fact]
    public async Task A_cancel_answer_that_lands_on_the_reopened_Delete_form_turns_Delete_off_and_says_waiting()
    {
        var page = await RunForm();
        ServeRunAs("waiting");
        _f.Server.CancelWorkflowRunGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelling = page.CancelDeleteRun(Token);
        page.Back();   // the run form can't be closed while its cancel is on the way; leaving the workflow closes it
        await page.OpenWorkflow(Slug, Token);
        page.RequestDelete();
        Assert.Equal((true, true), (page.IsDeleteOffForm, page.CanConfirmDelete));
        var told = Told(page);

        _f.Server.CancelWorkflowRunGate.SetResult();
        await cancelling;

        // the cancel went out, so Delete is held; the form has to say so, or Delete looks on and does nothing (#4682)
        Assert.Equal((true, false, Waiting), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
        Assert.Contains(nameof(WorkflowsPageViewModel.CanConfirmDelete), told, StringComparer.Ordinal);
    }
}
