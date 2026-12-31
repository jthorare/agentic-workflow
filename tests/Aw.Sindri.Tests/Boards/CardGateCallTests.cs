using System.Text.Json.Nodes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Runs a 'run_workflow' node starts for a card-bound run (boards spec REQ-9, NoBabysitterLaunchWhenHandsOff): a called run is its own run, so cancelling its caller does not end
/// it. It inherits the caller's card, which makes the gate refuse it and hands-off find it, however deep the call is and whatever its payload holds.
/// </summary>
public sealed class CardGateCallTests
{
    private const string Child = "board-child";
    private const string Grandchild = "board-grandchild";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_child_of_a_card_bound_run_is_refused_while_the_card_is_hands_off()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var workflow = await rig.Callable(Child, 2);
        var parent = (await rig.Fire(card, 1)).Value.RunId;
        _ = (await rig.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;   // the flag alone: the parent's cancel has not landed yet

        var called = await rig.Call(parent, Child, new JsonObject { ["repo"] = "api" });

        Assert.Equal("SND-BOARD-003", called.Error.Code);
        Assert.Equal(parent, Assert.Single(rig.Launcher.Launched).Id);
        Assert.Empty((await rig.Runs.InFlight(workflow, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_finds_and_cancels_a_running_child_and_grandchild_whose_payloads_name_no_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _ = await rig.Callable(Child, 2);
        _ = await rig.Callable(Grandchild, 3);
        var parent = (await rig.Fire(card, 1)).Value.RunId;
        var child = (await rig.Call(parent, Child)).Value.Run;
        var grandchild = (await rig.Call(child, Grandchild, new JsonObject { ["repo"] = "api" })).Value.Run;
        var unbound = (await rig.Fire(card: null, 2)).Value.RunId;
        var stranger = (await rig.Call(unbound, Child)).Value.Run;
        using var human = rig.H.Boards.Human();

        var active = (await rig.CardRuns().Active(card, Token)).Value;
        var on = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);

        var family = Sorted([parent, child, grandchild]);
        Assert.Equal(family, Sorted(active.Select(static r => r.Id)), StringComparer.Ordinal);
        Assert.Equal(family, Sorted(on.Value.Cancelled), StringComparer.Ordinal);
        Assert.Equal(family, Sorted(rig.Canceller.Cancelled), StringComparer.Ordinal);
        Assert.Empty(on.Value.StillRunning);
        Assert.Equal(WorkflowRunStatus.Running, (await rig.Runs.Get(stranger, Token)).Value.Status);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_call_that_names_another_card_is_bound_to_that_one_and_so_is_what_it_calls()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var other = await rig.Card("b");
        _ = await rig.Callable(Child, 2);
        _ = await rig.Callable(Grandchild, 3);
        var parent = (await rig.Fire(card, 1)).Value.RunId;

        var child = (await rig.Call(parent, Child, new JsonObject { ["cardId"] = other.Value })).Value.Run;
        var grandchild = (await rig.Call(child, Grandchild)).Value.Run;

        Assert.Equal(parent, Assert.Single((await rig.CardRuns().Active(card, Token)).Value).Id);
        Assert.Equal(Sorted([child, grandchild]), Sorted((await rig.CardRuns().Active(other, Token)).Value.Select(static r => r.Id)), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_child_of_a_run_bound_to_no_card_carries_no_card()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        var parent = (await rig.Fire(card: null, 1)).Value.RunId;

        var child = (await rig.Call(parent, Child)).Value.Run;

        var trigger = (await rig.Runs.Get(child, Token)).Value.Trigger;
        Assert.False(JsonNode.Parse(trigger)!.AsObject().ContainsKey("cardId"));   // why: a stored trigger is a JSON object
        Assert.Null(CardBoundRun.CardOf(trigger));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_caller_whose_row_cant_be_read_starts_nothing()
    {
        var rig = await CardGateRig.Start();
        var workflow = await rig.Callable(Child, 2);

        var called = await rig.Call(CardGateRig.Run(99), Child);

        Assert.Equal(SindriErrors.GraphRunNotFound.Code, called.Error.Code);
        Assert.Empty(rig.Launcher.Launched);
        Assert.Empty((await rig.Runs.InFlight(workflow, Token)).Value);
    }

    private static List<string> Sorted(IEnumerable<WorkflowRunId> runs) => [.. runs.Select(static r => r.Value).Order(StringComparer.Ordinal)];
}
