using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Features.TestWorkflow;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.RunWorkflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Runs the agent session of a run starts by itself ('sindri wf run', 'sindri wf rerun' or their MCP tools; boards spec REQ-9, NoBabysitterLaunchWhenHandsOff): the new run takes the
/// card of the run that launched the session, so the gate refuses it and hands-off finds it. A run the owner starts takes none.
/// </summary>
public sealed class CardGateSessionTests
{
    private const string Child = "board-child";

    private readonly FakeGraphLaunchRuns _launches = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_of_a_card_bound_run_is_refused_a_start_while_the_card_is_hands_off()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var workflow = await rig.Callable(Child, 2);
        _launches.Record(A.FirstLaunchId, (await rig.Fire(card, 1)).Value.RunId);
        _ = (await rig.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;   // the flag alone: the parent's cancel has not landed yet
        using var session = Session(rig);

        var started = await Run(rig);

        Assert.Equal("SND-BOARD-003", started.Error.Code);
        Assert.Empty((await rig.Runs.InFlight(workflow, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Hands_off_cancels_a_run_the_session_of_a_card_bound_run_started()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _ = await rig.Callable(Child, 2);
        var parent = (await rig.Fire(card, 1)).Value.RunId;
        _launches.Record(A.FirstLaunchId, parent);
        WorkflowRunId child;
        using (var session = Session(rig))
        {
            child = (await Run(rig, """{"repo":"api"}""")).Value.Run;
        }

        using var human = rig.H.Boards.Human();
        var on = await rig.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);

        Assert.Equal(Sorted([parent, child]), Sorted(on.Value.Cancelled), StringComparer.Ordinal);
        Assert.Equal(Sorted([parent, child]), Sorted(rig.Canceller.Cancelled), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_bound_to_one_card_cannot_start_a_run_for_another_card_even_when_its_own_is_hands_off()
    {
        var rig = await CardGateRig.Start();
        var own = await rig.Card("a");
        var other = await rig.Card("b");
        var workflow = await rig.Callable(Child, 2);
        _launches.Record(A.FirstLaunchId, (await rig.Fire(own, 1)).Value.RunId);
        _ = (await rig.H.Cards(rig.Gate).SetHandsOff(new BoardCardFlagging(own, HandsOff: true), Token)).Value;
        using var session = Session(rig);

        var started = await Run(rig, new JsonObject { ["cardId"] = other.Value }.ToJsonString());

        Assert.Equal(SindriErrors.CardHandsOff.Code, started.Error.Code);
        Assert.Contains(own.Value, started.Error.Message, StringComparison.Ordinal);
        Assert.Contains(other.Value, started.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await rig.Runs.InFlight(workflow, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_the_session_of_an_unbound_run_starts_carries_no_card()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        _launches.Record(A.FirstLaunchId, (await rig.Fire(card: null, 1)).Value.RunId);
        using var session = Session(rig);

        var trigger = await Trigger(rig, (await Run(rig)).Value.Run);

        Assert.False(JsonNode.Parse(trigger)!.AsObject().ContainsKey("launchCard"));   // why: a stored trigger is a JSON object
        Assert.Null(CardBoundRun.CardOf(trigger));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_a_runs_session_starts_on_its_card_names_that_run()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        _ = await rig.Callable(Child, 2);
        var parent = (await rig.Fire(card, 1)).Value.RunId;
        _launches.Record(A.FirstLaunchId, parent);
        using var session = Session(rig);

        var trigger = await Trigger(rig, (await Run(rig)).Value.Run);

        Assert.Equal(parent.Value, (string?)JsonNode.Parse(trigger)!.AsObject()["launchRun"]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_the_owner_starts_carries_no_card_and_asks_for_no_launch()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        _launches.Fault = SindriErrors.LaunchNotFound.With("the owner's start must not read this");
        using var human = rig.H.Boards.Human();

        var started = await Run(rig);

        Assert.Null(CardBoundRun.CardOf(await Trigger(rig, started.Value.Run)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_payload_cant_write_the_inherited_card()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        using var human = rig.H.Boards.Human();

        var started = await Run(rig, """{"launchCard":"crd_0123","parentRun":"nightly@1:1"}""");

        Assert.Null(CardBoundRun.CardOf(await Trigger(rig, started.Value.Run)));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_launching_run_that_cant_be_read_starts_nothing(bool launchUnknown)
    {
        var rig = await CardGateRig.Start();
        var workflow = await rig.Callable(Child, 2);
        if (!launchUnknown)
        {
            _launches.Record(A.FirstLaunchId, CardGateRig.Run(99));   // no such row
        }

        using var session = Session(rig);

        var started = await Run(rig);

        Assert.Equal((launchUnknown ? SindriErrors.LaunchNotFound : SindriErrors.GraphRunNotFound).Code, started.Error.Code);
        Assert.Empty(rig.Launcher.Launched);
        Assert.Empty((await rig.Runs.InFlight(workflow, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_re_runs_an_unbound_run_binds_the_new_run_to_its_own_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var source = await Ended(rig, card: null, 1);
        _launches.Record(A.FirstLaunchId, (await rig.Fire(card, 2)).Value.RunId);
        using var session = Session(rig);

        var again = await Rerun(rig, source);

        var trigger = await Trigger(rig, again.Value.Run);
        Assert.Equal(card, CardBoundRun.CardOf(trigger));
        var caller = (await _launches.RunOf(A.FirstLaunchId, Token)).Value;
        Assert.Equal(caller!.Value.Value, CardBoundRun.StartedBy(trigger));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_bound_to_one_card_cannot_re_run_another_cards_run_while_the_owner_still_keeps_the_source_card()
    {
        var rig = await CardGateRig.Start();
        var own = await rig.Card("a");
        var other = await rig.Card("b");
        var source = await Ended(rig, other, 1);
        _launches.Record(A.FirstLaunchId, (await rig.Fire(own, 2)).Value.RunId);
        _ = (await rig.H.Cards(rig.Gate).SetHandsOff(new BoardCardFlagging(own, HandsOff: true), Token)).Value;

        Result<RerunWorkflowRunResponse> bySession;
        using (Session(rig))
        {
            bySession = await Rerun(rig, source);
        }

        using var human = rig.H.Boards.Human();
        var byOwner = await Rerun(rig, source);

        Assert.Equal(SindriErrors.CardHandsOff.Code, bySession.Error.Code);
        Assert.Contains(own.Value, bySession.Error.Message, StringComparison.Ordinal);
        Assert.Contains(other.Value, bySession.Error.Message, StringComparison.Ordinal);
        Assert.Equal(other, CardBoundRun.CardOf(await Trigger(rig, byOwner.Value.Run)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_re_run_by_a_session_whose_run_cant_be_read_starts_nothing()
    {
        var rig = await CardGateRig.Start();
        var source = await Ended(rig, card: null, 1);
        _launches.Record(A.FirstLaunchId, CardGateRig.Run(99));   // no such row
        using var session = Session(rig);

        var again = await Rerun(rig, source);

        Assert.Equal(SindriErrors.GraphRunNotFound.Code, again.Error.Code);
        Assert.Empty((await rig.Runs.InFlight(CardGateRig.Workflow, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_a_cards_own_agent_starts_is_bound_to_its_card()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        var card = await rig.Card("a");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, card);
        using var session = Session(rig);

        var run = await Run(rig);

        Assert.True(run.IsSuccess, run.IsError ? run.Error.Message : null);
        Assert.Equal(card, CardBoundRun.CardOf(await Trigger(rig, run.Value.Run)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cards_own_agent_cannot_start_a_run_for_another_card()
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        var own = await rig.Card("a");
        var other = await rig.Card("b");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, own);
        using var session = Session(rig);

        var run = await Run(rig, $"{{\"cardId\":\"{other.Value}\"}}");

        Assert.Equal(SindriErrors.CardHandsOff.Code, run.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_hands_off_or_removed_card_refuses_the_run_its_own_agent_starts(bool handsOff)
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        var card = await rig.Card("a");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, card);
        var cards = rig.H.Cards(rig.Gate);
        _ = handsOff
            ? (await cards.SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value
            : (await cards.SetRemoved(new BoardCardArchiving(card, Archived: true), Token)).Value;
        using var session = Session(rig);

        var run = await Run(rig);

        Assert.Equal(SindriErrors.CardHandsOff.Code, run.Error.Code);
        Assert.Empty((await rig.Runs.InFlight(CardGateRig.Workflow, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cards_own_agent_cannot_re_run_another_cards_run()
    {
        var rig = await CardGateRig.Start();
        var own = await rig.Card("a");
        var other = await rig.Card("b");
        var source = await Ended(rig, other, 1);
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, own);
        using var session = Session(rig);

        var again = await Rerun(rig, source);

        Assert.Equal(SindriErrors.CardHandsOff.Code, again.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_re_run_by_a_cards_own_agent_takes_its_card()
    {
        var rig = await CardGateRig.Start();
        var card = await rig.Card("a");
        var source = await Ended(rig, card: null, 1);
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, card);
        using var session = Session(rig);

        var again = await Rerun(rig, source);

        Assert.Equal(card, CardBoundRun.CardOf(await Trigger(rig, again.Value.Run)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cards_own_agent_cannot_test_with_another_cards_payload()
    {
        var rig = await CardGateRig.Start();
        await Testable(rig);
        var own = await rig.Card("a");
        var other = await rig.Card("b");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, own);
        using var session = Session(rig);

        var tested = await Test(rig, $"{{\"cardId\":\"{other.Value}\"}}");

        Assert.Equal(SindriErrors.CardHandsOff.Code, tested.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_test_run_by_a_cards_own_agent_takes_its_card()
    {
        var rig = await CardGateRig.Start();
        await Testable(rig);
        var card = await rig.Card("a");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, card);
        using var session = Session(rig);

        var tested = await Test(rig, payload: null);

        Assert.True(tested.IsSuccess, tested.IsError ? tested.Error.Message : null);
        Assert.Equal(card, CardBoundRun.CardOf(await Trigger(rig, tested.Value.Run)));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_run_by_a_cards_own_agent_sees_its_files_only_when_Sindri_knows_the_card(bool known)
    {
        var rig = await CardGateRig.Start();
        await Testable(rig);
        var card = await rig.Card("a");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, card, known);
        using var session = Session(rig);

        var tested = await Test(rig, $$"""{"cardId":"{{card.Value}}"}""");

        Assert.True(tested.IsSuccess, tested.IsError ? tested.Error.Message : null);
        Assert.Equal(card, CardBoundRun.CardOf(await Trigger(rig, tested.Value.Run)));   // hands-off finds it either way
        Assert.Equal(known ? card : null, AttachmentCard.Of(await Trigger(rig, tested.Value.Run), beganTrigger: null));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_workflow_a_cards_own_agent_runs_sees_its_files_only_when_Sindri_knows_the_card(bool known)
    {
        var rig = await CardGateRig.Start();
        _ = await rig.Callable(Child, 2);
        var card = await rig.Card("a");
        _launches.Record(A.FirstLaunchId, run: null);
        _launches.Tie(A.FirstLaunchId, card, known);
        using var session = Session(rig);

        var ran = await Run(rig);

        Assert.True(ran.IsSuccess, ran.IsError ? ran.Error.Message : null);
        Assert.Equal(card, CardBoundRun.CardOf(await Trigger(rig, ran.Value.Run)));
        Assert.Equal(known ? card : null, AttachmentCard.Of(await Trigger(rig, ran.Value.Run), beganTrigger: null));
    }

    // a workflow the test's checker accepts: the other tests' workflows hold block types it does not know
    private static async Task Testable(CardGateRig rig) =>
        _ = (await rig.Workflows.Create(WorkflowId.From("WF-" + new string('0', 31) + "7"), WorkflowSlug.From(Child), WorkflowWrites.WorkflowWriteRig.SampleGraph(), "owner", Token)).Value;

    private ValueTask<Result<TestWorkflowResponse>> Test(CardGateRig rig, string? payload) =>
        new TestWorkflowService(rig.Workflows, rig.Runs, rig.Starter, new FixtureChecker(), rig.H.Boards.Slice.Clock, rig.H.Boards.Slice.Callers, _launches)
            .Handle(new TestWorkflowRequest(WorkflowSlug.From(Child), Revision: null, payload, TriggerEvent: null, Pins: null, WithModel: false, WithAgents: false, "session:s1"), Token);

    private static IDisposable Session(CardGateRig rig) => rig.H.Boards.Slice.Callers.Enter(A.Caller().Launched().Build());

    private ValueTask<Result<RunWorkflowResponse>> Run(CardGateRig rig, string? payload = null) =>
        new RunWorkflowService(rig.Workflows, rig.Runs, rig.Starter, _launches, rig.H.Boards.Slice.Callers, rig.H.Boards.Slice.Clock, new FixtureChecker())
            .Handle(new RunWorkflowRequest(WorkflowSlug.From(Child), payload, "session:s1"), Token);

    private ValueTask<Result<RerunWorkflowRunResponse>> Rerun(CardGateRig rig, WorkflowRunId source) =>
        new RerunWorkflowRunService(rig.Workflows, rig.Runs, rig.Starter, rig.H.Boards.Slice.Callers, skills: null, _launches)
            .Handle(new RerunWorkflowRunRequest(source, "start", Input: null, "session:s1"), Token);

    private static async Task<WorkflowRunId> Ended(CardGateRig rig, BoardCardId? card, int occurrence)
    {
        var run = (await rig.Fire(card, occurrence)).Value.RunId;
        return (await rig.Runs.SetStatus(run, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value.Id;
    }

    private static async Task<string> Trigger(CardGateRig rig, WorkflowRunId run) => (await rig.Runs.Get(run, Token)).Value.Trigger;

    private static List<string> Sorted(IEnumerable<WorkflowRunId> runs) => [.. runs.Select(static r => r.Value).Order(StringComparer.Ordinal)];
}
