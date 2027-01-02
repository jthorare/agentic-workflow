using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.ListWorkflows;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Auto-move (issue 5567): a run that a binding started and that succeeded moves its card to the binding's outcome column once, also when the
/// step runs twice or after a restart; the person's move, hands-off or binding edit during the run wins; a run that did not succeed moves nothing.
/// </summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Succeeded_bound_run_moves_the_card_once_and_starts_the_next_column_workflow()
    {
        var (rig, card, run) = await AutoMoveRig();
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Review", BoardBindingRules.EventEnter, "bug-to-pr"), Token)).IsSuccess);
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var first = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();
        var again = await rig.Outcomes.Settle(run, Token);   // a Temporal retry of the finish step

        Assert.True(first.IsSuccess && first.Value);
        Assert.True(again.IsSuccess && !again.Value);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(2, rig.Starter.Started.Count);   // the move entered In Review, whose binding started its workflow once
        Assert.Equal(BoardAutoMoveReasons.Moved, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_whose_step_reported_done_without_code_leaves_the_card_for_the_owner()   // FRN-9006
    {
        var (rig, card, run) = await AutoMoveRig();
        const string Output = """{"outcome":"no_code","report":{"kind":"done","summary":"Working as designed."}}""";
        _ = (await rig.Runs.RecordNodeRun(new NodeRun(run, NodeId.From("bug_fix"), 0, NodeRunStatus.Succeeded, Input: null, Output, Truncated: false, Error: null, Usage: null), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();

        Assert.True(settled.IsSuccess && !settled.Value);
        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal("In Progress", shown.Column);
        Assert.Equal(BoardAutoMoveReasons.DoneWithoutCode, shown.AutoMove?.Reason);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("stopped", "In Progress", BoardAutoMoveReasons.NotDone)]
    [InlineData("nothing", "In Progress", BoardAutoMoveReasons.NotDone)]
    [InlineData("later", "In Progress", BoardAutoMoveReasons.NotDone)]
    [InlineData("done", "In Review", BoardAutoMoveReasons.Moved)]
    public async Task Only_a_run_that_says_done_or_nothing_at_all_moves_the_card(string kind, string column, string reason)
    {
        var (rig, card, run) = await AutoMoveRig();
        var output = new JsonObject { ["kind"] = kind, ["text"] = "Stopped at Review the plan.", ["by"] = "person" }.ToJsonString();
        _ = (await rig.Runs.RecordNodeRun(new NodeRun(run, NodeId.From("ended"), 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);

        _ = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();

        Assert.Equal(column, (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(reason, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_whose_revision_cannot_be_read_stays_unsettled_and_the_next_pass_reads_how_it_ended()
    {
        var (rig, card, run) = await AutoMoveRig();
        await Said(rig, run, "ended", "stopped");
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var broken = new BoardRunOutcomes(rig.Bindings, rig.Runs, new RevisionCountingWorkflowStore(rig.Workflows) { Broken = 1 }, rig.Cards, rig.Gate, rig.Dispatcher, new BoardRunPass());

        var failed = await broken.Settle(run, Token);
        await rig.CatchUp();

        Assert.True(failed.IsError);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Null(await Decision(rig, run));
        _ = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();
        Assert.Equal(BoardAutoMoveReasons.NotDone, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_whose_revision_no_longer_exists_moves_its_card_as_before()
    {
        var (rig, card, run) = await AutoMoveRig();
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var gone = new BoardRunOutcomes(rig.Bindings, rig.Runs, new RevisionCountingWorkflowStore(rig.Workflows) { Gone = 1 }, rig.Cards, rig.Gate, rig.Dispatcher, new BoardRunPass());

        var settled = await gone.Settle(run, Token);
        await rig.CatchUp();

        Assert.True(settled.IsSuccess);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stopped_run_on_a_board_with_auto_move_off_says_auto_move_is_off()
    {
        var (rig, _, run) = await AutoMoveRig();
        Assert.True((await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: false), Token)).IsSuccess);
        await rig.CatchUp();
        await Said(rig, run, "ended", "stopped");
        await End(rig, run, WorkflowRunStatus.Succeeded);

        _ = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();

        Assert.Equal(BoardAutoMoveReasons.AutoMoveOff, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stopped_run_of_a_card_a_person_moved_says_the_person_moved_it()
    {
        var (rig, card, run) = await AutoMoveRig();
        await HumanMove(rig, card.Id, "Drafts");
        await Said(rig, run, "ended", "stopped");
        await End(rig, run, WorkflowRunStatus.Succeeded);

        _ = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();

        Assert.Equal(BoardAutoMoveReasons.MovedByPerson, (await Decision(rig, run))?.Reason);
    }

    // why: a called run that stopped holds its caller's card; 'nothing' there may be one empty step of a run that did work
    [Theory, Trait("Lane", "unit")]
    [InlineData("stopped", "In Progress")]
    [InlineData("nothing", "In Review")]
    public async Task A_run_that_says_nothing_itself_is_held_by_a_called_run_that_stopped(string kind, string column)
    {
        var (rig, card, run) = await AutoMoveRig();
        var parent = (await rig.Runs.Get(run, Token)).Value;
        var child = WorkflowRunId.From("plan@1:1");
        _ = (await rig.Runs.Insert(parent with { Id = child, Trigger = new JsonObject { ["kind"] = "call", ["parentRun"] = run.Value }.ToJsonString(), Status = WorkflowRunStatus.Succeeded }, Token)).Value;
        await Said(rig, child, "ended", kind);
        _ = (await rig.Runs.RecordNodeRun(new NodeRun(run, NodeId.From("call"), 0, NodeRunStatus.Succeeded, Input: null, new JsonObject { ["runId"] = child.Value }.ToJsonString(), Truncated: false, Error: null, Usage: null), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);

        _ = await rig.Outcomes.Settle(run, Token);
        await rig.CatchUp();

        Assert.Equal(column, (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    private static async Task Said(Rig rig, WorkflowRunId run, string node, string kind)
    {
        var output = new JsonObject { ["kind"] = kind, ["text"] = "Stopped at Review the plan.", ["by"] = "person" }.ToJsonString();
        _ = (await rig.Runs.RecordNodeRun(new NodeRun(run, NodeId.From(node), 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null), Token)).Value;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_that_ended_before_a_restart_moves_its_card_once_in_the_pass_after_it()
    {
        var (rig, card, run) = await AutoMoveRig();
        await End(rig, run, WorkflowRunStatus.Succeeded);
        await rig.Restart();   // serve stopped between the run's end and the move

        var pass = await rig.Outcomes.SettleEnded(Token);
        await rig.CatchUp();
        await rig.Restart();
        var next = await rig.Outcomes.SettleEnded(Token);

        Assert.Equal(1, pass.Value);
        Assert.Equal(0, next.Value);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_the_person_moved_during_the_run_stays_where_they_put_it()
    {
        var (rig, card, run) = await AutoMoveRig();
        await HumanMove(rig, card.Id, "To Do");
        await HumanMove(rig, card.Id, "In Progress");   // back in the bound column: a new run, and the old one must not move the card
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(BoardAutoMoveReasons.MovedByPerson, (await Decision(rig, run))?.Reason);
        var shown = await rig.Harness.Detail(card.Id);
        Assert.Equal(BoardAutoMoveReasons.MovedByPerson, shown.Card.AutoMove?.Reason);
        Assert.Contains(shown.History, l => l.Change == BoardCardChange.AutoMove && string.Equals(l.Target, "run:" + run.Value, StringComparison.Ordinal));
        await HumanMove(rig, card.Id, "Drafts");
        Assert.Null((await rig.Harness.Detail(card.Id)).Card.AutoMove);   // the next move takes the note off
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_the_person_already_put_in_the_outcome_column_stays_there_without_a_note()
    {
        var (rig, card, run) = await AutoMoveRig();
        await HumanMove(rig, card.Id, "In Review");
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Review", null), (shown.Column, shown.AutoMove));
        Assert.Equal(BoardAutoMoveReasons.AlreadyThere, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_set_during_the_run_keeps_the_card_also_after_it_is_turned_off_again()
    {
        var (rig, card, run) = await AutoMoveRig();
        var current = (await rig.Harness.Detail(card.Id)).Card;
        var flagged = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true, current.Version), Token)).Value;
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);
        _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: false, flagged.Card.Version), Token)).Value;
        await rig.CatchUp();
        var later = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.True(later.IsSuccess && !later.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(BoardAutoMoveReasons.HandsOff, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_turned_on_and_off_while_the_run_goes_keeps_the_card()
    {
        var (rig, card, run) = await AutoMoveRig();
        var flagged = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true), Token)).Value;
        _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: false, flagged.Card.Version), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal(BoardAutoMoveReasons.HandsOff, (await rig.Harness.Detail(card.Id)).Card.AutoMove?.Reason);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(WorkflowRunStatus.Failed)]
    [InlineData(WorkflowRunStatus.Cancelled)]
    public async Task A_run_that_did_not_succeed_moves_nothing(WorkflowRunStatus status)
    {
        var (rig, card, run) = await AutoMoveRig();
        await End(rig, run, status);

        var settled = await rig.Outcomes.Settle(run, Token);
        var pass = await rig.Outcomes.SettleEnded(Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal(0, pass.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_binding_edited_during_the_run_keeps_the_card()
    {
        var (rig, card, run) = await AutoMoveRig();
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "Done"), Token)).IsSuccess);
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && !settled.Value);
        Assert.Equal("In Progress", (await rig.Harness.Detail(card.Id)).Card.Column);
        Assert.Equal(BoardAutoMoveReasons.BindingChanged, (await Decision(rig, run))?.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_still_going_is_left_alone_and_settles_when_it_ends()
    {
        var (rig, card, run) = await AutoMoveRig();

        var early = await rig.Outcomes.Settle(run, Token);
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var ended = await rig.Outcomes.Settle(run, Token);

        Assert.True(early.IsSuccess && !early.Value);
        Assert.True(ended.IsSuccess && ended.Value);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pr_the_run_bound_to_its_card_does_not_count_as_a_move()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Cards.Upsert(new BoardCardUpsert(card.Board, card.Source!, card.Title, card.IssueKey, PrimaryPr: "acme/api#7"), Token)).Value;   // raises the card's version, as a 'bug to PR' workflow does
        Assert.True((await rig.Harness.Detail(card.Id)).Card.Version > card.Version);
        await End(rig, run, WorkflowRunStatus.Succeeded);

        var settled = await rig.Outcomes.Settle(run, Token);

        Assert.True(settled.IsSuccess && settled.Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_step_that_died_after_the_move_starts_the_next_workflow_when_it_is_tried_again()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Enter("In Review", destination: null), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var held = (await rig.Harness.Detail(card.Id)).Card;
        _ = (await rig.Cards.Move(new BoardCardMoving(card.Id, "In Review", held.Version, Automated: true) { Run = run }, Token)).Value;   // the move landed, then the process died
        await rig.Restart();

        var pass = await rig.Outcomes.SettleEnded(Token);

        Assert.Equal(0, pass.Value);   // nothing left to move
        Assert.Equal(2, rig.Starter.Started.Count);
        Assert.Equal(BoardAutoMoveReasons.Moved, (await Decision(rig, run))?.Reason);
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_was_moved_before_a_crash_is_recorded_as_moved_also_when_it_is_hands_off_by_then()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Enter("In Review", destination: null), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var held = (await rig.Harness.Detail(card.Id)).Card;
        var landed = (await rig.Cards.Move(new BoardCardMoving(card.Id, "In Review", held.Version, Automated: true) { Run = run }, Token)).Value;   // the move landed, then the process died
        _ = (await rig.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true, landed.Card.Version), Token)).Value;
        await rig.Restart();

        Assert.Equal(0, (await rig.Outcomes.SettleEnded(Token)).Value);
        await rig.CatchUp();

        var decision = await Decision(rig, run);
        Assert.Equal((true, BoardAutoMoveReasons.Moved, "In Review"), (decision?.Moved, decision?.Reason, decision?.Column));
        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Review", null), (shown.Column, shown.AutoMove));
        _ = Assert.Single(rig.Starter.Started);   // hands-off: the workflow of In Review does not start
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_second_workflow_of_a_column_says_that_another_workflow_moved_the_card()
    {
        var (rig, card, _) = await AutoMoveRig();
        var first = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        await SaveUnchecked(rig, first, "bnd_second", "In Progress", "Drafts");   // a second workflow on In Progress, with another outcome column
        await HumanMove(rig, card.Id, "To Do");
        await HumanMove(rig, card.Id, "In Progress");
        var both = rig.Starter.Started.Skip(1).Select(static s => s.RunId).ToList();
        Assert.Equal(2, both.Count);
        foreach (var run in both)
        {
            await End(rig, run, WorkflowRunStatus.Succeeded);
        }

        Assert.True((await rig.Outcomes.Settle(both[0], Token)).Value);
        await rig.CatchUp();
        Assert.False((await rig.Outcomes.Settle(both[1], Token)).Value);
        await rig.CatchUp();

        Assert.Equal(BoardAutoMoveReasons.MovedByWorkflow, (await Decision(rig, both[1]))?.Reason);
        Assert.Contains("another workflow moved it", (await rig.Harness.Detail(card.Id)).Card.AutoMove?.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_pass_after_a_start_looks_up_no_run_that_a_person_or_a_schedule_started()
    {
        using var pass = new BoardRunPass();
        var byHand = WorkflowRunId.From("bug-to-pr@1:1");
        var bound = WorkflowRunId.From("bug-to-pr@1:2");
        var unknown = WorkflowRunId.From("bug-to-pr@1:3");
        pass.Started(byHand, """{"kind":"manual"}""");
        pass.Started(bound, """{"kind":"board_binding","bindingId":"bnd_0123456789abcdef","bindingRevision":1}""");
        var rerunBound = WorkflowRunId.From("bug-to-pr@1:5");
        var rerunManual = WorkflowRunId.From("bug-to-pr@1:6");
        pass.Started(rerunBound, """{"kind":"rerun","original":{"kind":"board_binding","bindingId":"bnd_0123456789abcdef","bindingRevision":1}}""");
        pass.Started(rerunManual, """{"kind":"rerun","original":{"kind":"manual"}}""");
        var cut = WorkflowRunId.From("bug-to-pr@1:4");
        pass.Started(cut, """{"kind":"man""");

        pass.Ended(byHand, succeeded: true);
        pass.Ended(bound, succeeded: true);
        pass.Ended(rerunBound, succeeded: true);
        pass.Ended(rerunManual, succeeded: true);
        pass.Ended(cut, succeeded: true);
        pass.Ended(unknown, succeeded: true);   // its start was not read: looked up, never guessed

        Assert.Equal([bound, unknown, cut, rerunBound], pass.Pending.OrderBy(static r => r.Value, StringComparer.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rerun_of_a_board_bound_run_still_moves_the_card_on_success()
    {
        var (rig, card, run) = await AutoMoveRig();
        var started = (await rig.Runs.Get(run, Token)).Value;
        var original = JsonNode.Parse(started.Trigger)!.AsObject();
        var rerunTrigger = new JsonObject
        {
            ["kind"] = WorkflowRunNumbers.Rerun,
            ["of"] = run.Value,
            ["fromNode"] = "autoplan",
            ["by"] = "human:cli",
            ["original"] = original,
        };
        var rerun = WorkflowRunId.From("bug-to-pr@1:88");
        _ = (await rig.Runs.Insert(started with { Id = rerun, Trigger = rerunTrigger.ToJsonString() }, Token)).Value;
        await End(rig, rerun, WorkflowRunStatus.Succeeded);

        Assert.True((await rig.Outcomes.Settle(rerun, Token)).Value);
        await rig.CatchUp();

        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal("In Review", shown.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_an_older_version_started_moves_nothing_and_records_nothing()
    {
        var (rig, card, run) = await AutoMoveRig();
        var started = (await rig.Runs.Get(run, Token)).Value;
        var trigger = JsonNode.Parse(started.Trigger)!.AsObject();
        Assert.True(trigger.Remove(BoardRunTrigger.CardVersionField));   // what the dispatcher wrote before this fix
        var old = WorkflowRunId.From("bug-to-pr@1:77");
        _ = (await rig.Runs.Insert(started with { Id = old, Trigger = trigger.ToJsonString() }, Token)).Value;
        await End(rig, old, WorkflowRunStatus.Succeeded);
        await rig.Restart();

        var pass = await rig.Outcomes.SettleEnded(Token);

        Assert.Equal(0, pass.Value);
        Assert.Null(await Decision(rig, old));
        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Progress", null), (shown.Column, shown.AutoMove));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Auto_move_turned_on_after_the_run_ended_does_not_move_the_card_later()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: false), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);
        _ = (await rig.Outcomes.Settle(run, Token)).Value;
        _ = (await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: true), Token)).Value;
        await rig.Restart();

        var pass = await rig.Outcomes.SettleEnded(Token);

        Assert.Equal(0, pass.Value);
        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Progress", null), (shown.Column, shown.AutoMove));   // off means quiet: nothing to explain on the card
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Saving_a_binding_that_closes_a_circle_is_refused_and_names_every_column()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(Enter("To Do", "In Progress"), Token)).Value;
        _ = (await rig.Bindings.Save(Enter("In Progress", "In Review"), Token)).Value;

        var closed = await rig.Bindings.Save(Enter("In Review", "To Do"), Token);
        var open = await rig.Bindings.Save(Enter("In Review", "Drafts"), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, closed.Error.Code);
        Assert.Contains("In Review -> To Do -> In Progress -> In Review", closed.Error.Message, StringComparison.Ordinal);
        Assert.True(open.IsSuccess);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Turning_a_paused_half_of_a_circle_back_on_is_refused()
    {
        var rig = await Rig.Start();
        var half = (await rig.Bindings.Save(Enter("To Do", "In Progress"), Token)).Value.Binding;
        _ = (await rig.Bindings.SetState(State(half, paused: true), Token)).Value;
        _ = (await rig.Bindings.Save(Enter("In Progress", "To Do"), Token)).Value;   // fine while the other half is paused

        var resumed = await rig.Bindings.SetState(State(half, paused: false), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, resumed.Error.Code);
        Assert.Contains("To Do -> In Progress -> To Do", resumed.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_circle_saved_before_the_check_stops_and_the_card_says_so_until_a_person_moves_it()
    {
        var (rig, card, _) = await AutoMoveRig();
        var first = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        await SaveUnchecked(rig, first, "bnd_old-half", "In Review", "In Progress");

        for (var ended = 0; ended < rig.Starter.Started.Count && ended < 10; ended++)
        {
            await End(rig, rig.Starter.Started[ended].RunId, WorkflowRunStatus.Succeeded);
            Assert.True((await rig.Outcomes.Settle(rig.Starter.Started[ended].RunId, Token)).IsSuccess);
        }

        Assert.Equal(3, rig.Starter.Started.Count);   // In Progress (the person), In Review, In Progress; a second In Review would close the circle
        var stopped = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Progress", BoardAutoMoveReasons.ChainStopped), (stopped.Column, stopped.AutoMove?.Reason));

        await HumanMove(rig, card.Id, "In Review");
        Assert.Equal(4, rig.Starter.Started.Count);   // a person's move starts a new chain
        Assert.Null((await rig.Harness.Detail(card.Id)).Card.AutoMove);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_moves_the_card_round_and_round_starts_each_column_once()
    {
        var (rig, card, _) = await AutoMoveRig();

        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);

        Assert.Equal(2, rig.Starter.Started.Count);   // the person's move, and the session's first entry
        var stopped = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Progress", BoardAutoMoveReasons.ChainStopped), (stopped.Column, stopped.AutoMove?.Reason));   // the move itself stands
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Mate_moving_a_chain_stopped_card_back_into_a_bound_column_resets_the_chain_and_dispatches_while_regular_session_hits_chain_stopped()
    {
        var (rig, card, _) = await AutoMoveRig();

        // A regular session looping the card back into In Progress hits chain-stopped.
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        Assert.Equal(2, rig.Starter.Started.Count);
        Assert.Equal(BoardAutoMoveReasons.ChainStopped, (await rig.Harness.Detail(card.Id)).Card.AutoMove?.Reason);

        // Centralized Mate moving the card out and back into In Progress resets the chain, clears chain-stopped, and dispatches.
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Mate);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Mate);
        Assert.Equal(3, rig.Starter.Started.Count);
        Assert.Null((await rig.Harness.Detail(card.Id)).Card.AutoMove);

        // Regular sessions remain protected by chain-stopped after Mate's retrigger.
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        Assert.Equal(4, rig.Starter.Started.Count);
        Assert.Equal(BoardAutoMoveReasons.ChainStopped, (await rig.Harness.Detail(card.Id)).Card.AutoMove?.Reason);
    }

    private static Func<IDisposable> Phone(Rig rig) =>
        () => rig.Harness.Boards.Slice.Callers.Enter(CallerContext.Remote(DeviceId.From("dev_" + new string('4', 32)), new SequentialIdGenerator()));

    // why: a paired device is the owner on their phone, so its move starts and stops what a move at the keyboard does (issue 5561)
    [Fact, Trait("Lane", "unit")]
    public async Task A_card_moved_on_the_phone_starts_the_workflow_again()
    {
        var (rig, card, _) = await AutoMoveRig();

        await Move(rig, card.Id, "To Do", Phone(rig));
        await Move(rig, card.Id, "In Progress", Phone(rig));
        await Move(rig, card.Id, "To Do", Phone(rig));
        await Move(rig, card.Id, "In Progress", Phone(rig));

        Assert.Equal(3, rig.Starter.Started.Count);
        Assert.Null((await rig.Harness.Detail(card.Id)).Card.AutoMove);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_moved_on_the_phone_during_the_run_counts_as_moved_by_hand()
    {
        var (rig, card, run) = await AutoMoveRig();
        await Move(rig, card.Id, "To Do", Phone(rig));
        await Move(rig, card.Id, "In Progress", Phone(rig));
        await End(rig, run, WorkflowRunStatus.Succeeded);

        Assert.False((await rig.Outcomes.Settle(run, Token)).Value);
        Assert.Equal(BoardAutoMoveReasons.MovedByPerson, (await Decision(rig, run))?.Reason);
    }

    // A binding like 'model' written straight to the ledger, past the checks of a save.
    private static async Task SaveUnchecked(Rig rig, BoardBindingRow model, string id, string column, string destination, string eventKind = BoardBindingRules.EventEnter)
    {
        var slice = rig.Harness.Boards.Slice;
        var saved = new BoardBindingSaved(BoardBindingId.From(id), model.Board, column, eventKind, ActionName: null, Filter: null,
            model.Workflow, model.WorkflowRevision, model.SpecHash, model.Repo, InputMap: null, OutcomeDestination: destination, Revision: 1);
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardBindingSaved, saved, $"board.binding:{id}:r1"), slice.Held.Current!, Token)).Value;
        await rig.CatchUp();
    }

    private static SaveBoardBindingRequest Enter(string column, string? destination) =>
        new(BoardCardsHarness.Bugs.Value, column, BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: destination);

    private static SetBoardBindingStateRequest State(BoardBindingRow binding, bool paused) =>
        new(BoardCardsHarness.Bugs.Value, binding.Id.Value, Paused: paused, Disabled: false);

    // A board with Auto-move on, a binding 'enter In Progress -> bug-to-pr, then In Review', and a card the person moved into In Progress: its run.
    private static async Task<(Rig Rig, BoardCardRow Card, WorkflowRunId Run)> AutoMoveRig()
    {
        var rig = await Rig.Start();
        Assert.True((await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, "bug-to-pr", OutcomeDestination: "In Review"), Token)).IsSuccess);
        Assert.True((await rig.Bindings.SetAutoMove(new SetBoardSettingsRequest(BoardCardsHarness.Bugs.Value, AutoMove: true), Token)).IsSuccess);
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        await HumanMove(rig, card.Id, "In Progress");
        var (_, run) = Assert.Single(rig.Starter.Started);
        return (rig, card, run);
    }

    private static Task HumanMove(Rig rig, BoardCardId card, string column) => Move(rig, card, column, rig.Harness.Boards.Human);

    private static async Task Move(Rig rig, BoardCardId card, string column, Func<IDisposable> caller)
    {
        var current = (await rig.Harness.Detail(card)).Card;
        using (caller())
        {
            var move = new MoveBoardCardService(rig.Gate, rig.Cards, rig.Harness.Boards.Slice.Callers, rig.Dispatcher, rig.Port);
            Assert.True((await move.Handle(new MoveBoardCardRequest(card.Value, column, current.Version), Token)).IsSuccess);
        }

        await rig.CatchUp();
    }

    // The run ends: its row, and the 'workflow.run.finished' event the finish step mirrors into the ledger (cancelled has its own event).
    private static async Task End(Rig rig, WorkflowRunId run, WorkflowRunStatus status)
    {
        _ = (await rig.Runs.SetStatus(run, status, outputs: null, error: null, Token)).Value;
        var slice = rig.Harness.Boards.Slice;
        if (status != WorkflowRunStatus.Cancelled)
        {
            var name = status == WorkflowRunStatus.Succeeded ? "succeeded" : "failed";
            var entry = slice.Events.Entry(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run, name, Error: null, "test", WorkflowRunMode.Live), $"{EventTypes.WorkflowRunFinished}:{run.Value}");
            _ = (await slice.Store.Append(entry, slice.Held.Current!, Token)).Value;
        }

        await rig.CatchUp();
    }

    private static async Task<BoardBindingSettled?> Decision(Rig rig, WorkflowRunId run)
    {
        var slice = rig.Harness.Boards.Slice;
        var recorded = (await slice.Store.ByKey(BoardRunOutcomeRules.Key(run), Token)).Value;
        return recorded is null ? null : slice.Events.Payload<BoardBindingSettled>(recorded).Value;
    }
}
