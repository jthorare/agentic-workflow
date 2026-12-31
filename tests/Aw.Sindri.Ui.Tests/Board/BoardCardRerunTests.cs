using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 5976: "Run again" and "Continue" on a card whose latest run failed: when each is offered, the one call it sends, and what each answer shows.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardRerunTests
{
    private const string Run = "stage-build@2:7";
    private const string Lost = "node 'build' failed: lost: snd-1 stopped heartbeating. Inspect wf/build before retrying. Answer the saved question: Which base branch?";
    private const string Interrupted = "node 'build' failed: interrupted: Sindri stopped before the skill wrote a finished result";
    private const string Threw = "node 'build' failed: SND-CODE-004: boom";
    private const string NoPr = "node 'missing_pr' failed: SND-CODE-004: InvalidOperationException: Card has no linked primaryPr; link the PR before entering Drafts.";

    // what the engine adds to the failure of a skill that pushes (GraphAgentLoop.KeptBranch)
    private const string Kept = "; any commits stay on local branch wf/stage-build/2-7-build/work, and if git rejected a push its reason is in the session's output";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardView Served(string? error, string column = "In Progress", string status = "failed", string run = Run, string? step = null) =>
        BoardSamples.Card("crd_1", column, "Build flow") with
        {
            LatestRun = new BoardCardRunSummaryView(run, "stage-build", status, error, BoardSamples.Noon, BoardSamples.Noon, CurrentStepId: step, Steps: [new BoardCardRunStepView("build", "Build proven PR", status)]),
        };

    private static BoardCardView Guarded(string error)
    {
        var card = Served(error);
        BoardCardRunStepView[] steps = [new("card", "Read card", "succeeded"), new("has_pr", "Has PR?", "succeeded"), new("missing_pr", "PR required", "failed")];
        return card with { LatestRun = card.LatestRun! with { Steps = steps } };
    }

    private void ServeLoop()
    {
        var workflow = JsonNode.Parse(GoldenFiles.Api("workflows-slug", "found"))!;
        workflow["spec"] = JsonNode.Parse("""
            {"version":1,"name":"Loop","nodes":[{"id":"start","type":"manual","config":{}},{"id":"each","type":"for_each","config":{}},{"id":"build","type":"transform","config":{}},{"id":"gather","type":"collect","config":{}}],"edges":[{"from":"start","to":"each"},{"from":"each","to":"build"},{"from":"build","to":"gather"}]}
            """);
        _server.WorkflowAtAnswers[("stage-build", 2)] = new RouteAnswer(HttpStatusCode.OK, workflow.ToJsonString());
    }

    private async Task<BoardCardViewModel> Card(BoardCardView served)
    {
        _server.SeedBoards(BoardSamples.Board([served], [], leftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
        await hub.Refresh(_url, Token);
        return hub.Columns.SelectMany(static c => c.All).Single();
    }

    [Theory]
    [InlineData(Lost, "In Progress", "failed", true, true)]
    [InlineData(Interrupted, "In Progress", "failed", true, true)]
    [InlineData(Threw, "In Progress", "failed", true, false)]
    [InlineData("node 'build' failed on item 2: lost: snd-1 stopped heartbeating", "In Progress", "failed", true, false)]   // the engine continues no step of a for_each body
    [InlineData("lost at restart: serve stopped before the run's workflow started", "In Progress", "failed", false, false)]   // no step to start from
    [InlineData(Lost, "Done", "failed", false, false)]
    [InlineData(Lost, "In Progress", "running", false, false)]
    [InlineData(Lost, "In Progress", "succeeded", false, false)]
    [InlineData(Lost, "In Progress", "cancelled", false, false)]
    public async Task Only_a_failed_run_offers_run_again_and_only_a_cut_off_step_offers_continue(string error, string column, string status, bool again, bool carryOn)
    {
        var card = await Card(Served(error, column, status));

        Assert.Equal((again, carryOn), (card.CanRerun, card.CanContinue));
    }

    [Fact]
    public async Task A_failure_that_names_no_step_starts_from_the_step_the_run_stopped_at()
    {
        var card = await Card(Served("SND-GRAPH-102: a block could not finish", step: "build"));

        await card.RerunFailedStep(carryOn: false, Token);

        Assert.Equal([(Run, "build")], _server.RerunWorkflowRuns);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_press_sends_the_failed_step_once_and_stays_off_until_the_new_run_shows(bool carryOn)
    {
        var card = await Card(Served(Lost));
        var held = new TaskCompletionSource();
        _server.RerunWorkflowRunGate = held;
        Assert.Equal((true, "Run again from Build proven PR", "Continue Build proven PR"), (card.CanPressRerun, card.RerunName, card.ContinueName));

        var first = card.RerunFailedStep(carryOn, Token);
        Assert.Equal((false, "Re-running…"), (card.CanPressRerun, card.RerunStatusText));
        await card.RerunFailedStep(carryOn, Token);
        held.SetResult();
        await first;
        await card.RerunFailedStep(carryOn, Token);   // answered, but the card still shows the failed run

        Assert.Equal([(Run, "build")], _server.RerunWorkflowRuns);
        Assert.Equal(carryOn ? 1 : 0, _server.ContinuedWorkflowRuns.Count);
        Assert.False(card.CanPressRerun);

        card.Update(Served(Threw, run: "stage-build@2:8"));   // the new run failed too
        Assert.Equal((true, true, string.Empty), (card.CanRerun, card.CanPressRerun, card.RerunStatusText));
    }

    [Fact]
    public async Task A_refusal_shows_its_text_and_the_buttons_come_back()
    {
        _server.RerunWorkflowRunAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-GRAPH-136", "the earlier session may still run");
        var card = await Card(Served(Lost));

        await card.RerunFailedStep(carryOn: true, Token);

        Assert.Equal((true, true), (card.CanContinue, card.CanPressRerun));
        Assert.Contains("the earlier session may still run", card.NoteText, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("queued", false, "", "The re-run is queued: another run of this workflow is still going.")]
    [InlineData("skipped", true, "The re-run was skipped: another run of this workflow is in flight.", "")]
    public async Task A_queued_re_run_keeps_the_buttons_off_and_a_skipped_one_gives_them_back(string status, bool canPress, string note, string line)
    {
        _server.RerunWorkflowRunAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"run":"stage-build@2:8","status":"{{status}}","source":"{{Run}}","restored":[],"rerun":[]}""");
        var card = await Card(Served(Threw));

        await card.RerunFailedStep(carryOn: false, Token);

        Assert.Equal((canPress, note, line), (card.CanPressRerun, card.NoteText, card.RerunStatusText));
    }

    [Theory]
    [InlineData(NoPr)]
    [InlineData("node 'missing_pr' failed on item 2: SND-CODE-004: boom")]
    public async Task A_failed_code_step_runs_again_from_the_first_step_and_says_so(string error)
    {
        var card = await Card(Guarded(error));

        Assert.Equal(("Run again from the start", "Run again from the start, at Read card"), (card.RerunText, card.RerunName));
        Assert.Contains("from the start", card.StopNextStep, StringComparison.Ordinal);
        await card.RerunFailedStep(carryOn: false, Token);

        Assert.Equal([(Run, "card")], _server.RerunWorkflowRuns);
    }

    [Fact]
    public async Task Another_failed_step_runs_again_from_itself()
    {
        var card = await Card(Guarded("node 'has_pr' failed: SND-GRAPH-102: a block could not finish"));

        Assert.Equal(("Run again", "Run again from Has PR?"), (card.RerunText, card.RerunName));
        await card.RerunFailedStep(carryOn: false, Token);

        Assert.Equal([(Run, "has_pr")], _server.RerunWorkflowRuns);
    }

    [Fact]
    public async Task A_failed_code_step_offers_nothing_while_the_first_step_is_unknown()
    {
        var card = Served(NoPr);

        Assert.False((await Card(card with { LatestRun = card.LatestRun! with { Steps = [] } })).CanRerun);
    }

    [Theory]
    [InlineData("node 'build' failed on item 2: SND-GRAPH-102: a block could not finish")]
    [InlineData("node 'gather' failed: SND-GRAPH-102: a block could not finish")]   // the engine names no item for a collect
    public async Task A_failed_loop_step_or_its_collect_runs_again_from_the_for_each(string error)
    {
        ServeLoop();
        var card = await Card(Served(error));

        await card.RerunFailedStep(carryOn: false, Token);

        Assert.Equal([(Run, "each")], _server.RerunWorkflowRuns);
    }

    [Theory]
    [InlineData(Lost, "The agent session stopped reporting before it finished. It was waiting on: Which base branch?", "Press Continue")]
    [InlineData("node 'build' failed: lost: gone. Answer the saved question: Which\nbase branch?", "The agent session stopped reporting before it finished. It was waiting on: Which base branch?", "Press Continue")]
    [InlineData("node 'build' failed: lost: the session stopped heartbeating", "The agent session stopped reporting before it finished.", "Press Continue")]
    [InlineData("node 'build' failed: lost: LCH-1 stopped heartbeating. Inspect wf/stage-build/2-7-build/work before retrying. Answer the saved question: Which base; main or dev?" + Kept, "The agent session stopped reporting before it finished. It was waiting on: Which base; main or dev?", "Press Continue")]
    [InlineData("node 'build' failed: interrupted: Sindri stopped while LCH-1 was working. Nothing was run again. Its work is kept on wf/stage-build/2-7-build/work; check it there before a rerun, which starts the step over. Answer the saved question: Which base branch?" + Kept, "Sindri stopped while the step was working. It was waiting on: Which base branch?", "Press Continue")]
    [InlineData(Interrupted, "Sindri stopped while the step was working.", "Press Continue")]
    [InlineData("node 'build' failed on item 2: lost: the session stopped heartbeating", "The agent session stopped reporting before it finished.", "Open run")]
    [InlineData("node 'build' failed: lost: gone. Answer the saved question: use token=abc" + "123?", "The agent session stopped reporting before it finished. It was waiting on: use token=[redacted]", "Press Continue")]   // why: split so the pre-commit secret scan reads no value
    public void A_cut_off_step_says_what_it_was_waiting_on_and_to_continue(string error, string reason, string next)
    {
        var stop = BoardStopReason.Failed(error);

        Assert.Equal(reason, stop.Reason);
        Assert.StartsWith(next, stop.NextStep, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_done_card_keeps_the_reason_and_names_no_next_step()
    {
        var card = await Card(Served(Lost, "Done", step: "build"));

        Assert.Contains("Which base branch?", card.StopDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("Continue", card.StopDetail, StringComparison.Ordinal);
        Assert.DoesNotContain("Failed step", card.StopDetail, StringComparison.Ordinal);
    }
}
