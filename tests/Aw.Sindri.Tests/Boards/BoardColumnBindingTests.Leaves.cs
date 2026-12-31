using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// "Leaves this column" after Auto-move (issue 5567): a card that Auto-move takes out of a column has left it, as after a move by hand. The check on save follows
/// those bindings too, a circle that was saved earlier runs until the chain stops, and the board names the bindings that form it.
/// </summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Auto_move_starts_the_workflow_of_the_column_the_card_left_and_then_the_one_of_the_column_it_entered()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Leaves("In Progress", destination: null), Token)).Value;
        _ = (await rig.Bindings.Save(Enter("In Review", destination: null), Token)).Value;
        await rig.CatchUp();
        await End(rig, run, WorkflowRunStatus.Succeeded);

        Assert.True((await rig.Outcomes.Settle(run, Token)).Value);
        await rig.CatchUp();
        _ = (await rig.Outcomes.Settle(run, Token)).Value;   // a retry starts neither again

        Assert.Equal(["enter In Progress", "exit In Progress", "enter In Review"], StartedBy(rig));
        var exit = JsonNode.Parse(rig.Starter.Started[1].Request.Trigger)!;
        var enter = JsonNode.Parse(rig.Starter.Started[2].Request.Trigger)!;
        Assert.Equal("In Review", exit["destination"]?.GetValue<string>());
        Assert.True(exit["moveSeq"]?.GetValue<long>() > 0);
        Assert.Equal(exit["moveSeq"]!.GetValue<long>(), enter["moveSeq"]?.GetValue<long>());
        Assert.Equal("In Review", (await rig.Harness.Detail(card.Id)).Card.Column);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_step_that_died_after_the_move_still_starts_the_workflow_of_the_column_the_card_left()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Leaves("In Progress", destination: null), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);
        var held = (await rig.Harness.Detail(card.Id)).Card;
        _ = (await rig.Cards.Move(new BoardCardMoving(card.Id, "In Review", held.Version, Automated: true) { Run = run }, Token)).Value;   // the move landed, then the process died
        await rig.Restart();

        _ = (await rig.Outcomes.SettleEnded(Token)).Value;

        Assert.Equal(["enter In Progress", "exit In Progress"], StartedBy(rig));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task When_both_workflows_of_one_move_name_an_outcome_column_the_first_moves_the_card_and_the_card_says_so()
    {
        var (rig, card, run) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Leaves("In Progress", "Drafts"), Token)).Value;
        _ = (await rig.Bindings.Save(Enter("In Review", "Done"), Token)).Value;
        await End(rig, run, WorkflowRunStatus.Succeeded);
        _ = (await rig.Outcomes.Settle(run, Token)).Value;
        await rig.CatchUp();
        var both = rig.Starter.Started.Skip(1).Select(static s => s.RunId).ToList();
        Assert.Equal(2, both.Count);
        foreach (var started in both)
        {
            await End(rig, started, WorkflowRunStatus.Succeeded);
        }

        Assert.True((await rig.Outcomes.Settle(both[0], Token)).Value);
        await rig.CatchUp();
        Assert.False((await rig.Outcomes.Settle(both[1], Token)).Value);
        await rig.CatchUp();

        var shown = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("Drafts", BoardAutoMoveReasons.MovedByWorkflow), (shown.Column, shown.AutoMove?.Reason));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_In_Progress_and_In_Review_circle_is_refused_whichever_half_is_saved_last(bool leavesLast)
    {
        var rig = await Rig.Start();
        var enter = Enter("In Progress", "In Review");
        var leaves = Leaves("In Progress", "In Progress");
        _ = (await rig.Bindings.Save(leavesLast ? enter : leaves, Token)).Value;

        var closed = await rig.Bindings.Save(leavesLast ? leaves : enter, Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, closed.Error.Code);
        Assert.Contains(leavesLast ? "In Review -> In Progress -> In Review" : "In Progress -> In Review -> In Progress", closed.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Switching_a_leaves_binding_back_on_is_refused_when_it_closes_a_circle()
    {
        var rig = await Rig.Start();
        var leaves = (await rig.Bindings.Save(Leaves("In Progress", "In Progress"), Token)).Value.Binding;
        _ = (await rig.Bindings.SetState(State(leaves, paused: true), Token)).Value;
        _ = (await rig.Bindings.Save(Enter("In Progress", "In Review"), Token)).Value;

        var resumed = await rig.Bindings.SetState(State(leaves, paused: false), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, resumed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_leaves_bindings_that_each_bring_the_card_back_are_a_circle()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(Leaves("To Do", "To Do"), Token)).Value;   // alone it ends: To Do has no workflow

        var closed = await rig.Bindings.Save(Leaves("Drafts", "Drafts"), Token);

        Assert.Equal(SindriErrors.BoardBindingLoop.Code, closed.Error.Code);
        Assert.Contains("To Do -> Drafts -> To Do", closed.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_leaves_binding_that_ends_the_chain_or_has_no_outcome_column_is_saved()
    {
        var rig = await Rig.Start();
        _ = (await rig.Bindings.Save(Enter("In Progress", "In Review"), Token)).Value;
        _ = (await rig.Bindings.Save(Enter("In Review", "Done"), Token)).Value;

        Assert.True((await rig.Bindings.Save(Leaves("In Progress", destination: null), Token)).IsSuccess);
        Assert.True((await rig.Bindings.Save(Leaves("Done", "To Do"), Token)).IsSuccess);   // nothing takes a card out of Done on its own
        Assert.True((await rig.Bindings.Save(Leaves("To Do", "Done"), Token)).IsSuccess);   // nor does Auto-move take one out of To Do
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_leaves_circle_that_was_saved_before_the_check_runs_until_the_chain_stops_and_is_named()
    {
        var (rig, card, _) = await AutoMoveRig();
        var first = Assert.Single((await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value);
        Assert.Empty(BoardBindingCircles.Sentences([first]));
        await SaveUnchecked(rig, first, "bnd_old-leaves", "In Progress", "In Progress", BoardBindingRules.EventExit);

        for (var ended = 0; ended < rig.Starter.Started.Count && ended < 10; ended++)
        {
            await End(rig, rig.Starter.Started[ended].RunId, WorkflowRunStatus.Succeeded);
            Assert.True((await rig.Outcomes.Settle(rig.Starter.Started[ended].RunId, Token)).IsSuccess);
            await rig.CatchUp();
        }

        Assert.Equal(["enter In Progress", "exit In Progress", "enter In Progress"], StartedBy(rig));
        var stopped = (await rig.Harness.Detail(card.Id)).Card;
        Assert.Equal(("In Progress", BoardAutoMoveReasons.ChainStopped), (stopped.Column, stopped.AutoMove?.Reason));

        var listed = (await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value;
        var circle = Assert.Single(BoardBindingCircles.Sentences(listed));
        Assert.Contains("bug-to-pr (on enter of In Progress)", circle, StringComparison.Ordinal);
        Assert.Contains("bug-to-pr (on exit of In Progress)", circle, StringComparison.Ordinal);
        Assert.True((await rig.Bindings.Save(Enter("Drafts", "Done"), Token)).IsSuccess);   // a binding outside the circle is still saved
        Assert.Equal(SindriErrors.BoardBindingLoop.Code, (await rig.Bindings.Save(Enter("In Progress", "In Review"), Token)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_takes_the_card_out_again_and_again_starts_the_leaves_workflow_once()
    {
        var (rig, card, _) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Leaves("In Progress", destination: null), Token)).Value;
        await rig.CatchUp();

        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);

        Assert.Equal(["enter In Progress", "exit In Progress", "enter In Progress"], StartedBy(rig));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_person_who_takes_the_card_out_by_hand_starts_the_leaves_workflow_every_time()
    {
        var (rig, card, _) = await AutoMoveRig();
        _ = (await rig.Bindings.Save(Leaves("In Progress", destination: null), Token)).Value;
        await rig.CatchUp();
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        await Move(rig, card.Id, "To Do", rig.Harness.Boards.Session);   // stopped: the session's second time
        await Move(rig, card.Id, "In Progress", rig.Harness.Boards.Session);
        var before = StartedBy(rig).Count(static s => string.Equals(s, "exit In Progress", StringComparison.Ordinal));

        await HumanMove(rig, card.Id, "To Do");
        await HumanMove(rig, card.Id, "In Progress");
        await HumanMove(rig, card.Id, "To Do");

        Assert.Equal(before + 2, StartedBy(rig).Count(static s => string.Equals(s, "exit In Progress", StringComparison.Ordinal)));
    }

    private static SaveBoardBindingRequest Leaves(string column, string? destination) =>
        new(BoardCardsHarness.Bugs.Value, column, BoardBindingRules.EventExit, "bug-to-pr", OutcomeDestination: destination);

    // '<event> <column>' of the binding behind each started run, in order
    private static List<string> StartedBy(Rig rig) =>
        [.. rig.Starter.Started.Select(static s => JsonNode.Parse(s.Request.Trigger)!).Select(static t => $"{t["event"]} {t["column"]}")];
}
