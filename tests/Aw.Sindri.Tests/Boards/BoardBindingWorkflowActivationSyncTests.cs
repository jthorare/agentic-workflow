using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Graph;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Activating a new revision of a workflow through <see cref="ActivateWorkflowService"/> automatically refreshes
/// non-disabled board bindings targeting that workflow so column dispatches never silently stall on SND-BOARD-009.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardBindingWorkflowActivationSyncTests
{
    private static readonly WorkflowId _primaryId = WorkflowId.From("WF-00000000000000000000000000000101");
    private static readonly WorkflowId _otherId = WorkflowId.From("WF-00000000000000000000000000000102");
    private static readonly WorkflowSlug _primarySlug = WorkflowSlug.From("bug-to-pr");
    private static readonly WorkflowSlug _otherSlug = WorkflowSlug.From("triage-only");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Activating_a_new_revision_refreshes_active_and_paused_bindings_and_dispatches_without_stale_error()
    {
        var rig = await SyncRig.Start();
        var filter = new BoardBindingFilter(HasIssue: true, IssueKeyPrefix: "ENG-");
        var inputMap = new Dictionary<string, string>(StringComparer.Ordinal) { ["bug"] = "{{card.issueKey}}" };
        var active = (await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, _primarySlug.Value,
            Filter: filter, InputMap: inputMap, OutcomeDestination: "In Review"), Token)).Value.Binding;
        await rig.Harness.Boards.CatchUp();
        var paused = await rig.SavePaused(BoardCardsHarness.Work.Value, "In Progress", _primarySlug.Value, "kick-off");
        await rig.Harness.Boards.CatchUp();

        var expectedHash = await rig.SaveAndActivateV2(_primaryId, _primarySlug, "Bug to PR v2");

        var refreshed = (await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value.Single(b => b.Id == active.Id);
        Assert.Equal((2, expectedHash, active.Revision + 1), (refreshed.WorkflowRevision, refreshed.SpecHash, refreshed.Revision));
        Assert.Equal((active.Board, active.Column, active.Event, active.ActionName, active.Repo, active.OutcomeDestination),
            (refreshed.Board, refreshed.Column, refreshed.Event, refreshed.ActionName, refreshed.Repo, refreshed.OutcomeDestination));
        Assert.Equal(filter, refreshed.Filter);
        Assert.Equal(inputMap, refreshed.InputMap);

        var refreshedPaused = (await rig.Bindings.List(BoardCardsHarness.Work, Token)).Value.Single(b => b.Id == paused.Id);
        Assert.Equal((2, expectedHash, true, false), (refreshedPaused.WorkflowRevision, refreshedPaused.SpecHash, refreshedPaused.Paused, refreshedPaused.Disabled));

        await rig.AssertCardMoveDispatchesOnRevision(2);
    }

    [Fact]
    public async Task Activating_a_new_revision_skips_disabled_bindings_and_bindings_for_other_workflows()
    {
        var rig = await SyncRig.Start();
        var disabled = (await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "To Do", BoardBindingRules.EventExit, _primarySlug.Value), Token)).Value.Binding;
        await rig.Harness.Boards.CatchUp();
        _ = (await rig.Bindings.SetState(new SetBoardBindingStateRequest(BoardCardsHarness.Bugs.Value, disabled.Id.Value, Paused: false, Disabled: true), Token)).Value;
        await rig.Harness.Boards.CatchUp();
        var other = (await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Work.Value, "To Do", BoardBindingRules.EventEnter, _otherSlug.Value), Token)).Value.Binding;
        await rig.Harness.Boards.CatchUp();

        _ = await rig.SaveAndActivateV2(_primaryId, _primarySlug, "Bug to PR v2");

        var untouchedDisabled = (await rig.Bindings.List(BoardCardsHarness.Bugs, Token)).Value.Single(b => b.Id == disabled.Id);
        Assert.Equal((1, disabled.SpecHash, true), (untouchedDisabled.WorkflowRevision, untouchedDisabled.SpecHash, untouchedDisabled.Disabled));

        var untouchedOther = (await rig.Bindings.List(BoardCardsHarness.Work, Token)).Value.Single(b => b.Id == other.Id);
        Assert.Equal((1, other.SpecHash, other.Revision), (untouchedOther.WorkflowRevision, untouchedOther.SpecHash, untouchedOther.Revision));
    }

    [Fact]
    public async Task Reactivating_the_already_pinned_revision_appends_no_extra_binding_saved_events()
    {
        var rig = await SyncRig.Start();
        _ = (await rig.Bindings.Save(new SaveBoardBindingRequest(
            BoardCardsHarness.Bugs.Value, "In Progress", BoardBindingRules.EventEnter, _primarySlug.Value), Token)).Value;
        await rig.Harness.Boards.CatchUp();
        var countBefore = rig.Harness.Count(EventTypes.BoardBindingSaved);

        await rig.Activate(_primarySlug, 1);

        Assert.Equal(countBefore, rig.Harness.Count(EventTypes.BoardBindingSaved));
    }

    private static GraphSpec SampleSpec(string name) =>
        GraphFixtures.Spec(
            [GraphFixtures.Trigger("daily"), GraphFixtures.Notify("done", name)],
            [GraphFixtures.Edge("daily", "done")]) with
        {
            Name = name,
        };

    private sealed class SyncRig(BoardCardsHarness harness, InMemoryWorkflowStore workflows, BoardCards cards, BoardBindings bindings, RecordingStarter starter, BoardBindingDispatcher dispatcher)
    {
        public BoardCardsHarness Harness { get; } = harness;

        public BoardBindings Bindings { get; } = bindings;

        public static async Task<SyncRig> Start()
        {
            var harness = await BoardCardsHarness.Start();
            var workflows = new InMemoryWorkflowStore(harness.Boards.Slice.Clock);
            _ = (await workflows.Create(_primaryId, _primarySlug, SampleSpec("Bug to PR v1"), "owner", Token)).Value;
            _ = (await workflows.Activate(_primaryId, 1, Token)).Value;
            _ = (await workflows.Create(_otherId, _otherSlug, SampleSpec("Triage v1"), "owner", Token)).Value;
            _ = (await workflows.Activate(_otherId, 1, Token)).Value;

            var gate = harness.Gate();
            var cards = harness.Cards(gate);
            var bindings = new BoardBindings(
                harness.Boards.Views.Views, harness.Boards.Slice.Store, harness.Boards.Slice.Held,
                harness.Boards.Slice.Events, harness.Boards.Views.Progress, workflows, harness.Boards.Slice.Clock);
            var starter = new RecordingStarter();
            var dispatcher = new BoardBindingDispatcher(bindings, starter, cards, gate, new RecordingColumnSkills(), new CardHistoryEntries());
            return new SyncRig(harness, workflows, cards, bindings, starter, dispatcher);
        }

        public async Task<BoardBindingRow> SavePaused(string board, string column, string workflow, string actionName)
        {
            var saved = (await Bindings.Save(new SaveBoardBindingRequest(board, column, BoardBindingRules.EventAction, workflow, ActionName: actionName), Token)).Value.Binding;
            await Harness.Boards.CatchUp();
            return (await Bindings.SetState(new SetBoardBindingStateRequest(board, saved.Id.Value, Paused: true, Disabled: false), Token)).Value.Binding;
        }

        public async Task<string> SaveAndActivateV2(WorkflowId id, WorkflowSlug slug, string name)
        {
            var specV2 = SampleSpec(name);
            var rev2 = (await workflows.Save(id, 1, specV2, "owner", Token)).Value;
            await Activate(slug, rev2.Revision);
            return GraphJson.Hash(specV2);
        }

        public async Task Activate(WorkflowSlug slug, int revision)
        {
            var log = new WorkflowChangeLog(Harness.Boards.Slice.Store, Harness.Boards.Slice.Held, Harness.Boards.Slice.Events, Harness.Boards.Slice.Callers);
            var activator = new ActivateWorkflowService(workflows, new FixtureChecker(), log, Harness.Boards.Slice.Callers, provisioner: null, boardBindings: Bindings);
            using (Harness.Boards.Human())
            {
                var activated = await activator.Handle(new ActivateWorkflowRequest(slug, revision, "owner"), Token);
                Assert.True(activated.IsSuccess, activated.IsError ? activated.Error.ToString() : null);
            }

            await Harness.Boards.CatchUp();
        }

        public async Task AssertCardMoveDispatchesOnRevision(int expectedRevision)
        {
            var added = (await cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Bugs, BoardCardIds.Local("sync-card-1"), "Fix crash", "ENG-55", "To Do"), Token)).Value.Card;
            await Harness.Boards.CatchUp();
            var moved = (await cards.Move(new BoardCardMoving(added.Id, "In Progress", added.Version), Token)).Value.Card;
            await Harness.Boards.CatchUp();

            var dispatched = (await dispatcher.DispatchDetailed(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, "To Do", "In Progress"), Token)).Value;
            var entry = Assert.Single(dispatched);
            Assert.True(entry.Dispatched, $"{entry.Code}: {entry.Reason}");
            var (request, _) = Assert.Single(starter.Started);
            Assert.Equal(expectedRevision, request.Revision);
        }
    }

    private sealed class FixtureChecker : IWorkflowChecker
    {
        public ValueTask<GraphValidator> Validator(CancellationToken cancellationToken) =>
            ValueTask.FromResult(GraphFixtures.Validator());
    }

    private sealed class RecordingStarter : IGraphRunStarter
    {
        internal List<(GraphStartRequest Request, WorkflowRunId RunId)> Started { get; } = [];

        public ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            var runId = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            Started.Add((request, runId));
            return ValueTask.FromResult(Results.Success(new GraphStart(GraphStartKind.Started, runId)));
        }
    }
}
