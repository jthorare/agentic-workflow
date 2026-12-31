using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.LinearReads;
using static Aw.Sindri.Tests.LinearIssues.LinearIssueRows;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// 'linear_move_state' as one process wires it: the real block and port, the real edit handler over a scripted Linear, and <see cref="CardGateRig"/>'s real card gate and run rows. The issue is
/// ENG-12, In Progress in Linear and in Sindri's copy.
/// </summary>
internal sealed class LinearStateRig
{
    internal const string Issue = "00000000-0000-4000-8000-00000000010c";
    internal const string Todo = "00000000-0000-4000-8000-000000000051";
    internal const string Progress = "00000000-0000-4000-8000-000000000052";
    internal const string Review = "00000000-0000-4000-8000-000000000053";
    internal const string Done = "00000000-0000-4000-8000-000000000055";

    private static readonly NodeId _node = NodeId.From("move");
    private static readonly LinearStateOption[] _states = [new(Todo, "Todo", "unstarted", 1), new(Progress, "In Progress", "started", 2), new(Review, "In Review", "started", 3), new(Done, "Done", "completed", 4)];

    private FakeLinearSideFacts _side = new FakeLinearSideFacts().WithTeamsPicked(picked: true)
        .WithTeam(new LinearLookupsResponse(new LinearTeamRef(EngId, "ENG", "Engineering"), KnownInstants.Epoch, _states, [], [], []));
    private readonly FakeLinearIssueFacts _facts = new FakeLinearIssueFacts().WithSource(Connected(Viewer));
    private Error? _recordFailure;

    private int _seenCalls;

    private LinearStateRig(CardGateRig cards)
    {
        Cards = cards;
        Grant = new PausingLinearWriteGate(cards.H.Boards.Slice.Callers);
        Synced(Progress);
        ChangedInLinear(Progress);
    }

    internal CardGateRig Cards { get; }

    internal FakeContextLinearWrites Writes { get; } = new();

    internal PausingLinearWriteGate Grant { get; }

    /// <summary>How many changes went to Linear.</summary>
    internal int Sent => Writes.Calls.Count(static c => string.Equals(c.Method, "Change", StringComparison.Ordinal));

    /// <summary>The id of the state the issue has in Linear.</summary>
    internal string InLinear => Writes.Calls.Skip(_seenCalls).LastOrDefault(static c => c.Change is not null)?.Change?.StateId.Value.Value ?? ByHand;

    private string ByHand { get; set; } = Progress;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    internal static async Task<LinearStateRig> Start() => new(await CardGateRig.Start());

    internal static string Name(string state) => _states.Single(s => string.Equals(s.Uuid, state, StringComparison.Ordinal)).Name;

    internal static string Named(string name) => _states.Single(s => string.Equals(s.Name, name, StringComparison.Ordinal)).Uuid;

    /// <summary>The issue's state in Linear becomes <paramref name="state"/>, by someone else's hand.</summary>
    internal void ChangedInLinear(string state)
    {
        (ByHand, _seenCalls) = (state, Writes.Calls.Count);
        Writes.SetLive(Live(state));
    }

    /// <summary>Sindri's stored copy says <paramref name="state"/>.</summary>
    internal void Synced(string state) =>
        _ = _facts.WithDetails(new LinearIssueDetailFacts(Row("ENG-12", Viewer, stateId: state), "The description", Removed: false, []));

    internal void RemovedInLinear() =>
        _ = _facts.WithDetails(new LinearIssueDetailFacts(Row("ENG-12", Viewer), "The description", Removed: true, []));

    internal void WithTeamUnpicked() => _side = new FakeLinearSideFacts().WithTeamsPicked(picked: true);

    internal void WithEmptyStates() => _side = new FakeLinearSideFacts().WithTeamsPicked(picked: true)
        .WithTeam(new LinearLookupsResponse(new LinearTeamRef(EngId, "ENG", "Engineering"), KnownInstants.Epoch, [], [], [], []));

    internal void FailRecording(Error? error) => _recordFailure = error;

    /// <summary>The card of a Linear issue on the Work board.</summary>
    internal async Task<BoardCardId> Card(string issue = Issue, string? key = "ENG-12")
    {
        // why: the rig's issue ids are uuids
        var source = BoardCardIds.Linear(issue, "acme")!;
        return (await Cards.H.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, source, "Login times out", key), Token)).Value.Card.Id;
    }

    /// <summary>The owner turns hands-off on, through the real slice.</summary>
    internal async Task<Result<BoardCardHandsOffResponse>> HandsOff(BoardCardId card)
    {
        using var human = Cards.H.Boards.Human();
        return await Cards.HandsOff().Handle(new SetBoardCardHandsOffRequest(card.Value, On: true), Token);
    }

    /// <summary>A running run with this trigger.</summary>
    internal async Task<WorkflowRunId> Run(int occurrence, string trigger) =>
        (await Cards.Runs.Insert(
            new WorkflowRun(CardGateRig.Run(occurrence), CardGateRig.Workflow, 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, Cards.H.Boards.Slice.Clock.GetUtcNow(), EndedAt: null), Token)).Value.Id;

    internal Task<WorkflowRunId> RunFor(BoardCardId? card, int occurrence = 1) => Run(occurrence, CardGateRig.Trigger(card));

    /// <summary>The re-run of <paramref name="of"/> from the move step, as the re-run service records it.</summary>
    internal Task<WorkflowRunId> Rerun(WorkflowRunId of, BoardCardId card, int occurrence) =>
        Run(occurrence, "{\"kind\":\"rerun\",\"of\":\"" + of.Value + "\",\"fromNode\":\"move\",\"payload\":{\"cardId\":\"" + card.Value + "\"}}");

    internal LinearStateMover Mover() => new(
        Cards.Runs, Cards.Gate, _facts, _side,
        new ChangeLinearIssueService(Grant, new FakeLinearWriteScope(), _side, _facts, Writes, new GetLinearIssueService(_facts, new FakeLinearItemLinks(), new FakeLinearWriteGate()), new FailingWriteRecorder(() => _recordFailure)),
        Cards.H.Boards.Slice.Callers,
        Cards.H.Boards.Views.Views);

    private sealed class FailingWriteRecorder(Func<Error?> failure) : ILinearWriteRecorder
    {
        public ValueTask<Error?> Record(LinearWrite write, CancellationToken cancellationToken) => ValueTask.FromResult(failure());

        public ValueTask<Error?> RecordProject(LinearProjectWrite write, CancellationToken cancellationToken) => ValueTask.FromResult(failure());
    }

    internal ValueTask<Result<LinearStateMoved>> Move(WorkflowRunId run, string state) => Mover().Move(new LinearStateMove(run, _node, Item: 0, state), Token);

    /// <summary>Runs the step and stores its row as the engine does: the outputs of a step that succeeded, what a failed one left otherwise.</summary>
    internal async Task<Result<BlockResult>> Step(WorkflowRunId run, string state)
    {
        var config = new JsonObject { ["state"] = state };
        var context = new BlockContext(run, _node, config, (JsonObject)config.DeepClone(), static _ => null);
        var result = await new LinearMoveStateBlock(Mover()).Execute(context, Token);
        var output = result.IsError ? context.FailureOutput : new JsonObject(result.Value.Outputs.Select(static o => KeyValuePair.Create(o.Key, o.Value?.DeepClone())));
        _ = (await Cards.Runs.RecordNodeRun(
            new NodeRun(run, _node, ItemIndex: 0, result.IsError ? NodeRunStatus.Failed : NodeRunStatus.Succeeded, Input: null, output?.ToJsonString(), Truncated: false, result.IsError ? result.Error.Message : null, Usage: null), Token)).Value;
        return result;
    }

    private static LinearIssueView Live(string state) => new(
        ExternalId.From(Issue), LinearIssueKey.Parse("ENG-12").Value, "ENG", "Title of ENG-12", "The description", ExternalId.From(state), Name(state), ExternalId.From(ViewerId), Priority: 2, Estimate: null,
        CycleId: null, ProjectId: null, ParentId: null, [], KnownInstants.Epoch.AddMinutes(-30));
}
