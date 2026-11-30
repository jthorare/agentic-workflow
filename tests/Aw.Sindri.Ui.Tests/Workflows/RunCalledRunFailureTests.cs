using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #4656: a run that failed because the run its 'run_workflow' step called failed shows the failure card like any other failed step, and the card's
/// button opens the called run instead of the step.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RunCalledRunFailureTests
{
    private const string Called = "nightly@1:7";
    private const string NodeError = "SND-GRAPH-102: the called run nightly@1:7 failed: node 'ask_more' failed: SND-GRAPH-135: the run has used 548 of its 100-token budget, so 'ask_more' did not start";
    private const string Sentence = "The run it called failed. A step didn't start: the run used its whole token budget.";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The failed golden, with its failed step turned into a 'run_workflow' step whose called run failed, as Sindri serves it.
    private Task<WorkflowsPageViewModel> OnTheParentRun() => OnTheParentRun(NodeError, Called);

    // The same with the failure's engine text and its served 'calledRun' given: the field decides where the button goes, the text does not (#4672).
    private async Task<WorkflowsPageViewModel> OnTheParentRun(string detail, string? calledRun)
    {
        var served = Golden("workflow-runs-run", "failed");
        served["error"] = "node 'agent' failed: " + NodeError;
        var node = served["nodes"]!.AsArray().Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!.AsObject();
        node["error"] = NodeError;
        node["failure"] = new JsonObject
        {
            ["code"] = "SND-GRAPH-102",
            ["step"] = "Run workflow",
            ["sentence"] = Sentence,
            ["fixLabel"] = "Open that run",
            ["fixCommand"] = null,
            ["secondaryLabel"] = null,
            ["detail"] = detail,
            ["calledRun"] = calledRun,
        };
        _f.ServeRun(served);
        var called = Golden("workflow-runs-run", "finished");
        called["id"] = Called;
        called["slug"] = "nightly";
        _f.Server.WorkflowRunAnswers[Called] = new RouteAnswer(HttpStatusCode.OK, called.ToJsonString());
        _f.Server.WorkflowAnswers["nightly"] = CalledWorkflow(archivedAt: null);
        _f.Server.WorkflowRunsAnswers["nightly"] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return page;
    }

    // The called workflow as Sindri serves it; a deleted workflow is archived and still answers, with the time it was archived.
    private static RouteAnswer CalledWorkflow(string? archivedAt)
    {
        var found = Golden("workflows-slug", "found");
        found["slug"] = "nightly";
        found["archivedAt"] = archivedAt;
        return new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
    }

    [Fact]
    public async Task The_card_names_the_step_says_the_sentence_and_keeps_the_engine_text_under_details()
    {
        var page = await OnTheParentRun();

        var failure = page.Run.Failure;
        Assert.NotNull(failure);
        Assert.Equal(("Failed at Run workflow", Sentence), (failure.HeadingText, failure.SentenceText));
        Assert.Equal("node 'agent' failed: " + NodeError, failure.DetailText);
        Assert.Equal((true, "Open that run", false), (failure.HasOpenFix, failure.OpenText, failure.HasCopyFix));
        Assert.False(page.Run.HasError, "the raw error line shows beside the card");
    }

    [Fact]
    public async Task Open_that_run_opens_the_called_run_on_its_own_workflow()
    {
        var page = await OnTheParentRun();

        await page.OpenFailedStep(Token);

        Assert.True(page.IsRun, "the page left the run level");
        Assert.Equal((Called, "nightly"), (page.Run.Id, page.Runs.Slug));
    }

    [Fact]
    public async Task Open_that_run_goes_to_the_served_called_run_whatever_the_engine_text_says()
    {
        var page = await OnTheParentRun("SND-GRAPH-102: the run this step started did not succeed", Called);

        await page.OpenFailedStep(Token);

        Assert.True(page.IsRun, "the page left the run level");
        Assert.Equal((Called, "nightly"), (page.Run.Id, page.Runs.Slug));
    }

    [Fact]
    public async Task A_failure_served_with_no_called_run_opens_the_step_whatever_the_engine_text_says()
    {
        var page = await OnTheParentRun(NodeError, calledRun: null);

        Assert.Null(page.Run.Failure?.CalledRun);
        await page.OpenFailedStep(Token);

        Assert.True(page.IsRuns, "the page did not go back up to the workflow");
    }

    [Theory]
    [InlineData("nightly")]
    [InlineData("@1:7")]
    public async Task A_called_run_id_with_no_workflow_in_it_opens_the_step(string served)
    {
        // #4672 item 7: a run id is "<slug>@<revision>:<n>"; one with no slug before an '@' names no workflow to open, and must not throw
        var page = await OnTheParentRun(NodeError, served);

        await page.OpenFailedStep(Token);

        Assert.True(page.IsRuns, "the page did not go back up to the workflow");
        Assert.Equal(Slug, page.Runs.Slug);
    }

    [Fact]
    public async Task Back_while_the_called_workflow_is_read_keeps_the_page_where_the_person_went()
    {
        var page = await OnTheParentRun();
        var gate = new TaskCompletionSource();
        _f.Server.WorkflowGates["nightly"] = gate;

        var opening = page.OpenFailedStep(Token);
        page.Back();
        gate.SetResult();
        await opening;

        Assert.False(page.IsRun, "the page went to the called run after the person left");
        Assert.NotEqual(Called, page.Run.Id, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Another_workflow_opened_while_the_called_one_is_read_stays_open()
    {
        var page = await OnTheParentRun();
        var gate = new TaskCompletionSource();
        _f.Server.WorkflowGates["nightly"] = gate;

        var opening = page.OpenFailedStep(Token);
        var other = page.OpenWorkflow(Slug, Token);
        gate.SetResult();
        await opening;
        await other;

        Assert.Equal((true, Slug), (page.IsRuns, page.Runs.Slug));
    }

    // "Open that run" pressed, its two pre-reads answered, and its read of the called workflow's runs held: the page is on the called workflow's runs level, the run not opened yet.
    // The run pre-read is held first so the workflow gate can be set after the workflow pre-read went through it (one gate per slug holds both reads of that workflow).
    private async Task<(Task Opening, TaskCompletionSource Held)> HeldOnTheCalledWorkflow(WorkflowsPageViewModel page)
    {
        var (preRead, held) = (new TaskCompletionSource(), new TaskCompletionSource());
        _f.Server.WorkflowRunGates[Called] = preRead;
        var opening = page.OpenFailedStep(Token);
        _f.Server.WorkflowGates["nightly"] = held;
        preRead.SetResult();
        for (var i = 0; i < 500 && !(page.IsRuns && string.Equals(page.Runs.Slug, "nightly", StringComparison.Ordinal)); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(page.IsRuns && string.Equals(page.Runs.Slug, "nightly", StringComparison.Ordinal), "the page never reached the called workflow's runs");
        Assert.False(opening.IsCompleted, "the read of the called workflow's runs was not held");
        return (opening, held);
    }

    [Fact]
    public async Task Another_workflow_opened_after_the_pre_reads_while_the_called_workflows_runs_are_read_stays_open()
    {
        // #4672 item 6: the pre-reads answered, so the first guard (still on the parent run) has passed; only the guard after the awaited OpenWorkflow keeps the page here
        var page = await OnTheParentRun();
        var (opening, held) = await HeldOnTheCalledWorkflow(page);

        var other = page.OpenWorkflow(Slug, Token);
        held.SetResult();
        await opening;
        await other;

        Assert.Equal((true, Slug), (page.IsRuns, page.Runs.Slug));
        Assert.NotEqual(Called, page.Run.Id, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Another_run_opened_and_left_while_the_called_workflows_runs_are_read_keeps_the_page_on_the_runs()
    {
        // #4672 item 8: level and slug are as the press left them, but the person opened another run of the called workflow and came back: the page is theirs now
        var page = await OnTheParentRun();
        var (opening, held) = await HeldOnTheCalledWorkflow(page);
        var another = Golden("workflow-runs-run", "finished");
        another["id"] = "nightly@1:8";
        another["slug"] = "nightly";
        _f.Server.WorkflowRunAnswers["nightly@1:8"] = new RouteAnswer(HttpStatusCode.OK, another.ToJsonString());

        await page.OpenRun("nightly@1:8", Token);
        page.Back();
        held.SetResult();
        await opening;

        Assert.True(page.IsRuns, "the page was pulled to the called run after the person opened another run and went back");
        Assert.NotEqual(Called, page.Run.Id, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_called_workflow_that_no_longer_exists_keeps_the_parent_run_open_and_says_so()
    {
        var page = await OnTheParentRun();
        _ = _f.Server.WorkflowAnswers.Remove("nightly");   // GET /sindri/workflows/nightly answers 404 SND-GRAPH-008

        await page.OpenFailedStep(Token);

        Assert.Equal((true, RunId, false), (page.IsRun, page.Run.Id, page.Run.IsFailed));
        Assert.Equal((true, "That run's workflow was deleted."), (page.Run.Failure!.HasOpenNote, page.Run.Failure.OpenNote));
    }

    [Fact]
    public async Task A_called_run_that_is_gone_keeps_the_parent_run_open_and_says_so()
    {
        var page = await OnTheParentRun();
        _ = _f.Server.WorkflowRunAnswers.Remove(Called);   // GET /sindri/workflow-runs/nightly@1:7 answers 404 SND-GRAPH-101

        await page.OpenFailedStep(Token);

        Assert.Equal((true, RunId, false), (page.IsRun, page.Run.Id, page.Run.IsFailed));
        Assert.Equal((true, "That run is no longer kept."), (page.Run.Failure!.HasOpenNote, page.Run.Failure.OpenNote));
    }

    [Fact]
    public async Task The_line_under_Open_that_run_stays_when_the_same_run_is_read_again()
    {
        // #4672 item 10: a workflow event of any workflow reads the open run again (Show on the run level); the line the person just read must not go with no press
        var page = await OnTheParentRun();
        _ = _f.Server.WorkflowRunAnswers.Remove(Called);
        await page.OpenFailedStep(Token);

        await page.Show(Url, Token);

        Assert.Equal((RunId, true, "That run is no longer kept."), (page.Run.Id, page.Run.Failure!.HasOpenNote, page.Run.Failure.OpenNote));
    }

    [Fact]
    public async Task Open_that_run_is_off_once_its_reads_said_the_run_is_gone_and_stays_off_when_the_run_is_read_again()
    {
        // #4672 item 12: the button stays where it is, turned off, so the line under it is the only thing left to read; a second press reads nothing
        var page = await OnTheParentRun();
        Assert.True(page.Run.Failure!.CanOpen, "the button is off before any press");
        _ = _f.Server.WorkflowRunAnswers.Remove(Called);
        await page.OpenFailedStep(Token);

        Assert.Equal((true, false), (page.Run.Failure!.HasOpenFix, page.Run.Failure.CanOpen));
        var reads = _f.Server.WorkflowRunCalls;
        await page.OpenFailedStep(Token);
        Assert.Equal(reads, _f.Server.WorkflowRunCalls);

        await page.Show(Url, Token);

        Assert.Equal((true, false, "That run is no longer kept."), (page.Run.Failure!.HasOpenFix, page.Run.Failure.CanOpen, page.Run.Failure.OpenNote));
    }

    [Fact]
    public async Task Open_that_run_is_off_once_its_reads_said_the_workflow_was_deleted()
    {
        var page = await OnTheParentRun();
        _ = _f.Server.WorkflowAnswers.Remove("nightly");

        await page.OpenFailedStep(Token);

        Assert.Equal((true, false), (page.Run.Failure!.HasOpenFix, page.Run.Failure.CanOpen));
    }

    [Fact]
    public async Task The_line_under_Open_that_run_does_not_follow_the_person_to_another_run()
    {
        var page = await OnTheParentRun();
        _ = _f.Server.WorkflowRunAnswers.Remove(Called);
        await page.OpenFailedStep(Token);
        var other = Golden("workflow-runs-run", "failed");
        other["id"] = "morning-check@1:2";
        _f.Server.WorkflowRunAnswers["morning-check@1:2"] = new RouteAnswer(HttpStatusCode.OK, other.ToJsonString());

        page.Back();
        await page.OpenRun("morning-check@1:2", Token);

        Assert.Equal(("morning-check@1:2", false), (page.Run.Id, page.Run.Failure!.HasOpenNote));
    }

    [Fact]
    public async Task A_deleted_workflow_whose_run_is_gone_says_the_workflow_was_deleted()
    {
        var page = await OnTheParentRun();
        _f.Server.WorkflowAnswers["nightly"] = CalledWorkflow("2026-01-01T00:00:00.0000000Z");
        _ = _f.Server.WorkflowRunAnswers.Remove(Called);

        await page.OpenFailedStep(Token);

        Assert.Equal((RunId, "That run's workflow was deleted."), (page.Run.Id, page.Run.Failure!.OpenNote));
    }

    [Fact]
    public async Task A_deleted_workflow_whose_run_is_kept_still_opens_the_run()
    {
        var page = await OnTheParentRun();
        _f.Server.WorkflowAnswers["nightly"] = CalledWorkflow("2026-01-01T00:00:00.0000000Z");

        await page.OpenFailedStep(Token);

        Assert.Equal((true, Called, false), (page.IsRun, page.Run.Id, page.Run.IsFailed));
    }

    [Fact]
    public async Task The_crumb_of_a_run_opened_through_Open_that_run_says_it_goes_back_to_the_parent_run()
    {
        var page = await OnTheParentRun();
        var parent = page.Runs.Title;

        await page.OpenFailedStep(Token);

        Assert.Equal((Called, "Back to " + parent + "'s run"), (page.Run.Id, page.CrumbName));
        Assert.Equal("Back to " + parent + "'s run", page.CrumbText);   // the words on the button say where it goes too, never the called workflow's name
    }

    [Theory]
    [InlineData("Morning check", "Back to Morning check's run")]
    [InlineData("Morning checks", "Back to Morning checks' run")]
    [InlineData("STATUS", "Back to STATUS' run")]
    public void The_way_back_names_the_parent_workflow_in_the_possessive(string workflow, string expected) =>
        Assert.Equal(expected, Labels.WfBackToRunOf(workflow));   // #4672 item 11: never "Morning checks's run"

    [Fact]
    public async Task The_crumb_of_a_run_opened_through_Open_that_run_goes_back_to_the_parent_run_once()
    {
        var page = await OnTheParentRun();
        await page.OpenFailedStep(Token);

        Assert.True(await page.ReturnToParentRun(Token), "the page had no way back to the parent run");

        Assert.Equal((true, RunId, Slug), (page.IsRun, page.Run.Id, page.Runs.Slug));
        Assert.False(await page.ReturnToParentRun(Token), "the way back to the parent run is still offered");
        Assert.Equal((page.Runs.Title, "Back to " + page.Runs.Title), (page.CrumbText, page.CrumbName));
    }

    [Fact]
    public async Task A_parent_run_that_is_gone_keeps_the_called_run_open_and_says_so()
    {
        // #4672 item 9: the way back reads the parent run before the page moves, as "Open that run" reads the called run
        var page = await OnTheParentRun();
        await page.OpenFailedStep(Token);
        _ = _f.Server.WorkflowRunAnswers.Remove(RunId);   // GET /sindri/workflow-runs/morning-check@1:1 answers 404 SND-GRAPH-101

        Assert.True(await page.ReturnToParentRun(Token), "the page had no way back to the parent run");

        Assert.Equal((true, Called, false), (page.IsRun, page.Run.Id, page.Run.IsFailed));
        Assert.Equal((true, "The run you came from is no longer kept."), (page.Run.HasNotice, page.Run.NoticeText));
        Assert.False(await page.ReturnToParentRun(Token), "the way back to a run that is gone is still offered");
        Assert.Equal("Back to " + page.Runs.Title, page.CrumbName);
    }

    [Fact]
    public async Task The_way_back_does_not_pull_the_page_when_the_person_left_during_the_parent_runs_read()
    {
        var page = await OnTheParentRun();
        await page.OpenFailedStep(Token);
        var gate = new TaskCompletionSource();
        _f.Server.WorkflowRunGates[RunId] = gate;

        var returning = page.ReturnToParentRun(Token);
        page.Back();   // up to the called workflow's runs
        gate.SetResult();
        Assert.True(await returning, "the page had no way back to the parent run");

        Assert.Equal((true, "nightly"), (page.IsRuns, page.Runs.Slug));
    }

    [Fact]
    public async Task The_way_back_to_the_parent_run_ends_when_the_person_goes_elsewhere()
    {
        var page = await OnTheParentRun();
        await page.OpenFailedStep(Token);

        page.Back();   // up to the called workflow's runs
        await page.OpenRun(Called, Token);   // and to the same run again, from its row

        Assert.Equal((true, Called), (page.IsRun, page.Run.Id));
        Assert.False(await page.ReturnToParentRun(Token), "the way back to the parent run is still offered");
        Assert.Equal("Back to " + page.Runs.Title, page.CrumbName);
    }

    [Fact]
    public async Task A_run_opened_from_its_row_has_no_way_back_to_another_run()
    {
        var page = await OnTheParentRun();

        Assert.False(page.GoBackToParentRun());
        Assert.True(page.IsRun, "the page left the run");
    }

    [Fact]
    public async Task Another_failed_step_still_opens_the_step()
    {
        _f.ServeRun("failed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);

        await page.OpenFailedStep(Token);

        Assert.True(page.IsRuns, "the page did not go back up to the workflow");
    }
}
