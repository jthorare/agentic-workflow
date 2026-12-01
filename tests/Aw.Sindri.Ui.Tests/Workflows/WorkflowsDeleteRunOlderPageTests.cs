using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// The Delete confirm while it waits for a cancelled run that sits on an older page of runs (Show older runs; #4689): a re-read of the newest page does not bring that
/// run's row again, so the wait reads the run itself, by id, after each runs read. A run on the newest page needs no such read.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowsDeleteRunOlderPageTests
{
    private const string Waiting = "Cancel sent. Waiting for the run to end.";
    private const string Unread = "Cancel sent. The run couldn't be read just now, so check it before you delete.";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string At(int occurrence) => string.Create(CultureInfo.InvariantCulture, $"{Slug}@1:{occurrence}");

    // A page of runs, newest first: each occurrence started that many minutes before the fixture's clock.
    private static RouteAnswer Runs(bool more, params (int Occurrence, string Status)[] runs)
    {
        var rows = new JsonArray();
        foreach (var (occurrence, status) in runs)
        {
            rows.Add(new JsonObject
            {
                ["id"] = At(occurrence),
                ["revision"] = 1,
                ["status"] = status,
                ["trigger"] = "schedule",
                ["startedAt"] = Now.AddMinutes(-occurrence).ToString("O", CultureInfo.InvariantCulture),
                ["endedAt"] = null,
                ["error"] = null,
            });
        }

        return new RouteAnswer(HttpStatusCode.OK, new JsonObject { ["slug"] = Slug, ["runs"] = rows, ["more"] = more }.ToJsonString());
    }

    // the run read by id (GET /sindri/workflow-runs/{run}) answers the run in this status from now on
    private void ServeRunById(string status)
    {
        var run = Golden("workflow-runs-run", "running");
        run["status"] = status;
        _f.ServeRun(run);
    }

    // morning-check served off and opened, with the 115's run (morning-check@1:1, still waiting) either on the older page that Show older runs loaded or on the
    // newest page; its delete is refused with the 115 golden: the run form. Read by id, the run is still going.
    private async Task<WorkflowsPageViewModel> RunForm(bool onOlderPage)
    {
        var list = Golden("workflows", "list-two");
        list["workflows"]![0]!["activeRevision"] = null;
        _f.ServeList(list);
        _f.Server.WorkflowRunsAnswers[Slug] = onOlderPage
            ? Runs(more: true, (5, "succeeded"), (4, "succeeded"), (3, "failed"))
            : Runs(more: true, (5, "succeeded"), (4, "succeeded"), (1, "waiting"));
        _f.Server.WorkflowRunsPageAnswer = static (_, before) => string.Equals(before, At(3), StringComparison.Ordinal) ? Runs(more: false, (2, "succeeded"), (1, "waiting")) : null;
        ServeRunById("running");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        if (onOlderPage)
        {
            await page.ShowOlderRuns(Token);
            Assert.Equal(5, page.Runs.Rows.Count);
        }

        _f.Server.DeleteWorkflowAnswer = RouteAnswer.Problem("workflows-slug", "archive-in-flight");
        page.RequestDelete();
        await page.ConfirmDelete(Token);
        Assert.True(page.IsDeleteInFlightForm);
        return page;
    }

    // the cancel was accepted and the run, on the older page, has not ended: the Delete form waits
    private async Task<WorkflowsPageViewModel> WaitingOnOlderPage()
    {
        var page = await RunForm(onOlderPage: true);
        await page.CancelDeleteRun(Token);
        Assert.Equal((true, false, Waiting), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
        return page;
    }

    [Fact]
    public async Task An_awaited_run_on_an_older_page_is_read_by_id_so_its_end_turns_Delete_on()
    {
        var page = await WaitingOnOlderPage();
        var reads = _f.Server.WorkflowRunCalls;
        ServeRunById("cancelled");   // the run ended; the newest page, read again, still does not hold it

        await page.Show(Url, Token);   // the read the page makes when the event stream says a run moved

        Assert.Equal((true, true, "The run was cancelled."), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));   // not held until another workflow is opened (#4689)
        Assert.Equal(reads + 1, _f.Server.WorkflowRunCalls);   // one read of that run per runs read
        Assert.Equal("cancelled", page.Runs.Served(RunId)?.Status);   // and the older page's row no longer says the run is going
        Assert.Equal(5, page.Runs.Rows.Count);
    }

    [Fact]
    public async Task An_awaited_run_on_an_older_page_that_can_not_be_read_by_id_turns_Delete_on_and_says_to_check_it()
    {
        var page = await WaitingOnOlderPage();
        _ = _f.Server.WorkflowRunAnswers.Remove(RunId);   // the fake now answers the run's read with the not-found problem

        await page.Show(Url, Token);

        // the page can't see that run end, so it does not hold Delete for good: the run is loaded, so the line says the read failed, not that it is unseen (#4731)
        Assert.Equal((true, true, Unread), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task An_awaited_run_on_an_older_page_that_is_still_going_when_read_by_id_keeps_Delete_off()
    {
        var page = await WaitingOnOlderPage();

        await page.Show(Url, Token);

        Assert.Equal((true, false, Waiting), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }

    [Fact]
    public async Task An_awaited_run_on_the_newest_page_is_never_read_by_id()
    {
        var page = await RunForm(onOlderPage: false);
        var reads = _f.Server.WorkflowRunCalls;

        await page.CancelDeleteRun(Token);
        await page.Show(Url, Token);

        Assert.Equal((true, false, Waiting), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
        Assert.Equal(reads, _f.Server.WorkflowRunCalls);   // every runs read brings that run's row: no second call
        _f.Server.WorkflowRunsAnswers[Slug] = Runs(more: true, (5, "succeeded"), (4, "succeeded"), (1, "cancelled"));
        await page.Show(Url, Token);

        Assert.Equal((true, "The run was cancelled."), (page.CanConfirmDelete, page.DeleteRunNewsText));
        Assert.Equal(reads, _f.Server.WorkflowRunCalls);
    }

    [Fact]
    public async Task The_list_level_does_not_read_the_awaited_run()
    {
        var page = await WaitingOnOlderPage();
        page.Back();   // to the list: the workflow's runs are no longer read, so its run is not either
        var reads = _f.Server.WorkflowRunCalls;

        await page.Show(Url, Token);

        Assert.Equal(reads, _f.Server.WorkflowRunCalls);
    }

    [Fact]
    public async Task A_read_of_the_awaited_run_that_lands_after_another_workflow_was_opened_says_nothing_there()
    {
        var page = await WaitingOnOlderPage();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.WorkflowRunGates[RunId] = gate;
        ServeRunById("cancelled");
        _f.Server.WorkflowRunsAnswers["weekly-report"] = Runs(more: false, (9, "succeeded"));
        var reading = page.Show(Url, Token);   // the run's read is on its way

        await page.OpenWorkflow("weekly-report", Token);
        page.RequestDelete();
        gate.SetResult();
        await reading;

        // the answer is about morning-check's run: weekly-report's Delete form holds no line about it, and its Delete is not held
        Assert.Equal("weekly-report", page.Runs.Slug);
        Assert.Equal((true, true, string.Empty), (page.IsDeleteOffForm, page.CanConfirmDelete, page.DeleteRunNewsText));
    }
}
