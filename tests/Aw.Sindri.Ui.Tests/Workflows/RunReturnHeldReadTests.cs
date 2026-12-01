using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #4693: the way back from a run opened through "Open that run" (#4672), with one of its reads held. Whatever the person does while a read is in flight
/// is where the page stays: the read's answer moves nothing.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RunReturnHeldReadTests
{
    private const string Called = "nightly@1:7";
    private const string OtherParent = "morning-check@1:2";
    private const string OtherCalled = "nightly@1:8";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The failed golden as a run whose 'run_workflow' step called a run that failed, as Sindri serves it (the served 'calledRun' is where the button goes, #4672).
    private static RouteAnswer ParentRun(string id, string called)
    {
        var error = "SND-GRAPH-102: the called run " + called + " failed: node 'ask_more' failed: SND-GRAPH-135: the run has used 548 of its 100-token budget, so 'ask_more' did not start";
        var served = Golden("workflow-runs-run", "failed");
        served["id"] = id;
        served["error"] = "node 'agent' failed: " + error;
        var node = served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!.AsObject();
        node["error"] = error;
        node["failure"] = new JsonObject
        {
            ["code"] = "SND-GRAPH-102",
            ["step"] = "Run workflow",
            ["sentence"] = "The run it called failed. A step didn't start: the run used its whole token budget.",
            ["fixLabel"] = "Open that run",
            ["fixCommand"] = null,
            ["secondaryLabel"] = null,
            ["detail"] = error,
            ["calledRun"] = called,
        };
        return new RouteAnswer(HttpStatusCode.OK, served.ToJsonString());
    }

    private static RouteAnswer CalledRun(string id)
    {
        var called = Golden("workflow-runs-run", "finished");
        called["id"] = id;
        called["slug"] = "nightly";
        return new RouteAnswer(HttpStatusCode.OK, called.ToJsonString());
    }

    // Two runs of Morning check, each with a step whose called run of Nightly failed; the page is on the first called run, opened through "Open that run".
    private async Task<WorkflowsPageViewModel> OnTheCalledRun()
    {
        _f.Server.WorkflowRunAnswers[RunId] = ParentRun(RunId, Called);
        _f.Server.WorkflowRunAnswers[OtherParent] = ParentRun(OtherParent, OtherCalled);
        _f.Server.WorkflowRunAnswers[Called] = CalledRun(Called);
        _f.Server.WorkflowRunAnswers[OtherCalled] = CalledRun(OtherCalled);
        var nightly = Golden("workflows-slug", "found");
        nightly["slug"] = "nightly";
        _f.Server.WorkflowAnswers["nightly"] = new RouteAnswer(HttpStatusCode.OK, nightly.ToJsonString());
        _f.Server.WorkflowRunsAnswers["nightly"] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        await page.OpenFailedStep(Token);
        Assert.Equal((true, Called), (page.IsRun, page.Run.Id));
        return page;
    }

    // The crumb pressed, the parent run's pre-read answered, and the read of the parent workflow's runs held: the page is on the parent workflow's runs level, the parent run not opened yet.
    private async Task<(Task<bool> Returning, TaskCompletionSource Held)> HeldOnTheParentWorkflow(WorkflowsPageViewModel page)
    {
        var held = new TaskCompletionSource();
        _f.Server.WorkflowGates[Slug] = held;
        var returning = page.ReturnToParentRun(Token);
        for (var i = 0; i < 500 && !(page.IsRuns && string.Equals(page.Runs.Slug, Slug, StringComparison.Ordinal)); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(page.IsRuns && string.Equals(page.Runs.Slug, Slug, StringComparison.Ordinal), "the page never reached the parent workflow's runs");
        Assert.False(returning.IsCompleted, "the read of the parent workflow's runs was not held");
        return (returning, held);
    }

    [Fact]
    public async Task Back_to_the_list_while_the_parent_workflows_runs_are_read_keeps_the_page_on_the_list()
    {
        // the pre-read answered, so the first guard (still on the called run) has passed; only the guard after the awaited OpenWorkflow keeps the page here
        var page = await OnTheCalledRun();
        var (returning, held) = await HeldOnTheParentWorkflow(page);

        page.Back();   // up to the list
        held.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.True(page.IsList, "the page was pulled to the parent run after the person went back to the list");
    }

    [Fact]
    public async Task Another_workflow_opened_while_the_parent_workflows_runs_are_read_stays_open()
    {
        var page = await OnTheCalledRun();
        var (returning, held) = await HeldOnTheParentWorkflow(page);

        await page.OpenWorkflow("nightly", Token);
        held.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.Equal((true, "nightly"), (page.IsRuns, page.Runs.Slug));
    }

    [Fact]
    public async Task Another_run_opened_and_left_while_the_parent_workflows_runs_are_read_keeps_the_page_on_the_runs()
    {
        // level and slug are as the way back left them, but the person opened another run of the parent workflow and came back: the page is theirs now
        var page = await OnTheCalledRun();
        var (returning, held) = await HeldOnTheParentWorkflow(page);

        await page.OpenRun(OtherParent, Token);
        page.Back();
        held.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.True(page.IsRuns, "the page was pulled to the parent run after the person opened another run and went back");
        Assert.Equal((Slug, OtherParent), (page.Runs.Slug, page.Run.Id));
    }

    // The crumb pressed on the first called run, and its read of the parent run held: later reads of that run answer at once, this one waits for the gate.
    private (Task<bool> Returning, TaskCompletionSource Held) HeldOnTheParentRunsRead(WorkflowsPageViewModel page)
    {
        var held = new TaskCompletionSource();
        _f.Server.WorkflowRunGates[RunId] = held;
        var returning = page.ReturnToParentRun(Token);
        _ = _f.Server.WorkflowRunGates.Remove(RunId);
        Assert.False(returning.IsCompleted, "the read of the parent run was not held");
        return (returning, held);
    }

    // The person gives the held way back up: up to the called workflow's runs, over to the other run of Morning check, and through its "Open that run" to the run it called.
    private static async Task<string> ThroughTheOtherOpenThatRun(WorkflowsPageViewModel page)
    {
        page.Back();
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(OtherParent, Token);
        var crumb = "Back to " + page.Runs.Title + "'s run";
        await page.OpenFailedStep(Token);
        Assert.Equal((true, OtherCalled, crumb), (page.IsRun, page.Run.Id, page.CrumbName));
        return crumb;
    }

    [Fact]
    public async Task A_way_back_whose_read_answers_late_leaves_a_run_opened_through_another_Open_that_run_alone()
    {
        // #4693 item 3: the first way back is in flight when the person opens another called run. Its answer finds a way back on the page, but not the one it was started for
        var page = await OnTheCalledRun();
        var (returning, held) = HeldOnTheParentRunsRead(page);
        var crumb = await ThroughTheOtherOpenThatRun(page);

        held.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.Equal((true, OtherCalled), (page.IsRun, page.Run.Id));
        Assert.Equal(crumb, page.CrumbName);   // the way back of the run on screen is still its own
    }

    [Fact]
    public async Task A_way_back_whose_late_read_says_its_parent_is_gone_says_nothing_on_a_run_opened_through_another_Open_that_run()
    {
        var page = await OnTheCalledRun();
        var (returning, held) = HeldOnTheParentRunsRead(page);
        var crumb = await ThroughTheOtherOpenThatRun(page);
        _ = _f.Server.WorkflowRunAnswers.Remove(RunId);   // the held read answers 404 SND-GRAPH-101: the first parent run is gone

        held.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.Equal((true, OtherCalled, false), (page.IsRun, page.Run.Id, page.Run.HasNotice));
        Assert.Equal(crumb, page.CrumbName);   // the other parent run is still there: its way back stays
    }

    [Fact]
    public async Task A_way_back_whose_read_answers_late_leaves_the_same_called_run_opened_again_alone()
    {
        // the same press a second time makes a new way back to the same two runs: the first one's late answer is still not its own
        var page = await OnTheCalledRun();
        var (returning, held) = HeldOnTheParentRunsRead(page);
        page.Back();
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        await page.OpenFailedStep(Token);
        Assert.Equal((true, Called), (page.IsRun, page.Run.Id));

        held.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.Equal((true, Called), (page.IsRun, page.Run.Id));
        Assert.True(await page.ReturnToParentRun(Token), "the second way back was taken away by the first one's answer");
    }
}
