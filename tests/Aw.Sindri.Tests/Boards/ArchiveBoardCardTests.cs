using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Remove from board and restore (SND-CARD-ARCHIVE): the card leaves the board and comes back unchanged, and nothing puts it back meanwhile.</summary>
public sealed class ArchiveBoardCardTests
{
    private const string Pr = "jthorare/agentic-workflow#7";
    private const string Mine = "LCH-0000000000000000000000000000000a";
    private const string Other = "LCH-0000000000000000000000000000000b";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed record Rig(BoardCardsHarness H, ICardAutomationGate Gate, FakeCardRuns Runs, ClosedIssues Issues)
    {
        public static async Task<Rig> Start()
        {
            var h = await BoardCardsHarness.Start();
            return new Rig(h, h.Gate(), new FakeCardRuns(), new ClosedIssues());
        }

        public ArchiveBoardCardService Service() => new(H.Cards(Gate), Gate, Runs, H.Boards.Views.Views, Issues, H.Boards.Slice.Callers);

        public async Task<BoardCardRow> Card(string key, string column = "In Review", string? issueKey = null, string? pr = null)
        {
            var made = await H.Cards(Gate).Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local(key), "Card " + key, issueKey, column, pr), Token);
            Assert.True(made.IsSuccess, made.IsError ? made.Error.ToString() : null);
            return made.Value.Card;
        }

        public async Task<BoardCardRow> Stored(BoardCardId card) => (await H.Detail(card)).Card;

        public async Task<BoardCardResponse> Set(BoardCardId card, bool archived, long? version = null)
        {
            var done = await Service().Handle(new ArchiveBoardCardRequest(card.Value, archived, version), Token);
            Assert.True(done.IsSuccess, done.IsError ? done.Error.ToString() : null);
            return done.Value;
        }

        // a launch as the launcher records it; a resume of a conversation carries the same session id
        public async Task Launched(string launch, string? session = null, string? run = null)
        {
            await H.Record(EventTypes.LaunchStarted,
                new LaunchStarted(
                    LaunchId.From(launch), A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), session is null ? null : SessionId.From(session), "sindri ITM-1",
                    new LaunchViewer("none", Label: null, ViewerOutcomeKind.Skipped, Code: null, Detail: null), ["tmux", "attach"], CatalogSource.Builtin, "hash")
                { Run = run, Node = run is null ? null : "build" },
                "launch.outcome:" + launch);
            await H.Boards.CatchUp();   // why: the command chain waits for the views before the service reads them
        }

        // the link a workflow step's agent leaves on its card (CardAgentLinks)
        public async Task Agent(BoardCardId card, string launch)
        {
            var linked = await H.Cards(Gate).Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(LaunchId.From(launch))), Token);
            Assert.True(linked.IsSuccess, linked.IsError ? linked.Error.ToString() : null);
            await H.Boards.CatchUp();   // why: the command chain waits for the views before the service reads them
        }

        public IDisposable Launch(string launch) => H.Boards.Slice.Callers.Enter(A.Caller().Launched(launch).Build());

        public async Task<ComposedBoard> Board()
        {
            await H.Boards.CatchUp();
            var read = await H.Boards.Reads().Handle(new GetBoardsRequest(BoardCardsHarness.Work.Value), Token);
            Assert.True(read.IsSuccess, read.IsError ? read.Error.ToString() : null);
            return read.Value.Board!;
        }
    }

    private sealed class ClosedIssues : IClosedIssueIndex
    {
        public HashSet<string> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Error? Fault { get; set; }

        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Fault is { } fault ? fault : Results.Success<IReadOnlySet<string>>(Keys));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(Mine)]
    [InlineData(Other)]   // why: a resume of the card's agent is a new launch of the same conversation
    public async Task A_cards_own_agent_cannot_remove_its_card(string caller)
    {
        var rig = await Rig.Start();
        BoardCardRow card;
        using (rig.H.Boards.Human())
        {
            card = await rig.Card("own");
            await rig.Launched(Mine, "conversation-1");
            await rig.Agent(card.Id, Mine);
            await rig.Launched(Other, "conversation-1");
        }

        using var agent = rig.Launch(caller);
        var refused = await rig.Service().Handle(new ArchiveBoardCardRequest(card.Id.Value), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
        Assert.Contains("sindri board card move " + card.Id.Value, refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, rig.H.Count(EventTypes.BoardCardArchiveSet));
        Assert.False((await rig.Stored(card.Id)).Removed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cards_own_agent_is_refused_when_its_session_link_is_missing()
    {
        var rig = await Rig.Start();
        BoardCardRow card;
        string first;
        using (rig.H.Boards.Human())
        {
            card = await rig.Card("unlinked");
            first = CardFirstLook.Id(card.Id, 0).Value;   // the launch Start makes from the card
            await rig.Launched(first);
        }

        using var agent = rig.Launch(first);
        var refused = await rig.Service().Handle(new ArchiveBoardCardRequest(card.Id.Value), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_agent_a_run_of_the_card_started_cannot_remove_it_without_a_session_link()
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var card = await rig.Card("run");
        await rig.H.Record(EventTypes.WorkflowRunStarted,
            new WorkflowRunStartedPayload(WorkflowRunId.From("stage@1:1"), WorkflowId.From("WF-00000000000000000000000000000001"), Revision: 1,
                "{\"payload\":{\"cardId\":\"" + card.Id.Value + "\"}}", "owner", WorkflowRunMode.Live),
            "run.started:1");
        await rig.Launched(Mine, run: "stage@1:1");

        using var agent = rig.Launch(Mine);
        var refused = await rig.Service().Handle(new ArchiveBoardCardRequest(card.Id.Value), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, refused.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cards_own_agent_can_restore_it()
    {
        var rig = await Rig.Start();
        BoardCardRow card;
        using (rig.H.Boards.Human())
        {
            card = await rig.Card("back");
            await rig.Launched(Mine);
            await rig.Agent(card.Id, Mine);
            _ = await rig.Set(card.Id, archived: true);
        }

        using var agent = rig.Launch(Mine);
        var restored = await rig.Set(card.Id, archived: false);

        Assert.False(restored.Card.Removed);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("session")]   // why: the owner's own agent session, which Sindri did not launch
    [InlineData("launched")]
    [InlineData("mate")]
    public async Task Another_agent_session_can_remove_the_card(string who)
    {
        var rig = await Rig.Start();
        BoardCardRow card;
        using (rig.H.Boards.Human())
        {
            card = await rig.Card("theirs");
            await rig.Launched(Mine, "conversation-1");
            await rig.Agent(card.Id, Mine);
            await rig.Launched(Other, "conversation-2");
        }

        using var caller = who switch { "session" => rig.H.Boards.Session(), "mate" => rig.H.Boards.Mate(), _ => rig.Launch(Other) };
        var removed = await rig.Set(card.Id, archived: true);

        Assert.True(removed.Card.Removed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_agent_of_another_card_can_remove_the_card()
    {
        var rig = await Rig.Start();
        BoardCardRow card;
        using (rig.H.Boards.Human())
        {
            card = await rig.Card("one");
            var another = await rig.Card("two");
            await rig.Launched(Mine);
            await rig.Agent(card.Id, Mine);
            await rig.Launched(Other);
            await rig.Agent(another.Id, Other);
        }

        using var agent = rig.Launch(Other);
        var removed = await rig.Set(card.Id, archived: true);

        Assert.True(removed.Card.Removed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_can_still_remove_a_card()
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var card = await rig.Card("owned");
        await rig.Launched(Mine);
        await rig.Agent(card.Id, Mine);

        var removed = await rig.Set(card.Id, archived: true);

        Assert.True(removed.Card.Removed);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("In Review", false)]
    [InlineData("Done", false)]
    [InlineData("In Progress", true)]
    public async Task A_removed_card_leaves_the_board_and_restore_brings_back_the_same_card(string column, bool handsOff)
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var card = await rig.Card("a", column, pr: Pr);
        if (handsOff)
        {
            card = (await rig.H.Cards(rig.Gate).SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true), Token)).Value.Card;
        }

        rig.H.Boards.Open(BoardPulls.Open(7));

        var removed = await rig.Set(card.Id, archived: true, card.Version);
        var off = await rig.Board();
        var events = rig.H.Boards.Slice.Store.Events.Count;
        var restored = await rig.Set(card.Id, archived: false, removed.Card.Version);
        var on = await rig.Board();

        Assert.Empty(off.Cards);
        Assert.Empty(off.PrOnly);   // why: its open PR must not come back as a PR-only card
        Assert.Equal(card.Id, Assert.Single(off.Removed!).Id);
        Assert.Equal((column, handsOff, Pr, card.Version + 2), (restored.Card.Column, restored.Card.HandsOff, restored.Card.PrimaryPr, restored.Card.Version));
        Assert.Equal(card.Id, Assert.Single(on.Cards).Card.Id);
        Assert.Null(on.Removed);
        Assert.Equal(events + 1, rig.H.Boards.Slice.Store.Events.Count);   // why: restore records itself and nothing else: no move, no run
        Assert.Equal([BoardCardChange.Removed, BoardCardChange.Restored], (await rig.H.Detail(card.Id)).History.TakeLast(2).Select(static l => l.Change));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(WorkflowRunStatus.Queued)]
    [InlineData(WorkflowRunStatus.Running)]
    [InlineData(WorkflowRunStatus.Waiting)]
    public async Task A_card_with_an_active_run_is_not_removed_and_the_run_is_left_alone(WorkflowRunStatus status)
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var card = await rig.Card("busy");
        var id = WorkflowRunId.From("stage@1:1");
        rig.Runs.Add(new WorkflowRun(id, WorkflowId.From("WF-00000000000000000000000000000001"), 1,
            "{\"payload\":{\"cardId\":\"" + card.Id.Value + "\"}}", status, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null));

        var refused = await rig.Service().Handle(new ArchiveBoardCardRequest(card.Id.Value), Token);

        Assert.Equal(SindriErrors.CardConflict.Code, refused.Error.Code);
        Assert.Contains(id.Value, refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(rig.Runs.Cancelled);
        Assert.False((await rig.Stored(card.Id)).Archived);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_automated_and_no_move_or_reopen_touches_a_removed_card_and_an_upsert_leaves_it_removed()
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var card = await rig.Card("synced", pr: Pr);
        _ = await rig.Set(card.Id, archived: true);

        var automated = await rig.Gate.Automated(card.Id, (_, _) => ValueTask.FromResult(Results.Success(value: true)), Token);
        var moved = await rig.H.Cards(rig.Gate).Move(new BoardCardMoving(card.Id, "Done"), Token);
        var reopened = await rig.H.Cards(rig.Gate).Reopen(new BoardCardReopening(card.Id, "again"), Token);
        var reverted = await rig.H.Cards(rig.Gate).ReopenReverted(Pr, "jthorare/agentic-workflow#8", Token);
        _ = await rig.Card("synced");
        _ = await rig.Card("synced");
        var after = await rig.Stored(card.Id);

        Assert.Equal(SindriErrors.CardHandsOff.Code, automated.Error.Code);
        Assert.Equal([SindriErrors.CardConflict.Code, SindriErrors.CardConflict.Code], [moved.Error.Code, reopened.Error.Code]);
        Assert.Empty(reverted.Value);
        Assert.True(after is { Archived: true, Removed: true });
        Assert.Equal(1, rig.H.Count(EventTypes.BoardCardAdded));
        Assert.Empty((await rig.Board()).Cards);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Restoring_a_card_that_cleanup_would_take_straight_back_off_turns_hands_off_on(bool closed, bool unreadable)
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var card = await rig.Card("closed", issueKey: "GH-12");
        _ = await rig.Set(card.Id, archived: true);
        if (closed)
        {
            _ = rig.Issues.Keys.Add("GH-12");
        }

        rig.Issues.Fault = unreadable ? SindriErrors.NotRunning.With("no tracker") : null;

        var restored = await rig.Set(card.Id, archived: false);
        var stored = await rig.Stored(card.Id);

        Assert.True(restored.Card.HandsOff && stored.HandsOff);
        Assert.False(stored.Removed || stored.Archived);
        Assert.NotNull((await rig.H.Detail(card.Id)).History[^1].Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_version_writes_nothing_a_repeat_writes_nothing_and_no_caller_is_refused()
    {
        var rig = await Rig.Start();
        BoardCardRow card;
        using (rig.H.Boards.Human())
        {
            card = await rig.Card("v");
        }

        var nobody = await rig.Service().Handle(new ArchiveBoardCardRequest(card.Id.Value), Token);
        using var human = rig.H.Boards.Human();
        var stale = await rig.Service().Handle(new ArchiveBoardCardRequest(card.Id.Value, Version: card.Version + 1), Token);
        var first = await rig.Set(card.Id, archived: true);
        var again = await rig.Set(card.Id, archived: true);
        var missing = await rig.Service().Handle(new ArchiveBoardCardRequest("crd_none"), Token);

        Assert.Equal(
            [SindriErrors.AuthRefused.Code, SindriErrors.CardConflict.Code, SindriErrors.CardNotFound.Code],
            [nobody.Error.Code, stale.Error.Code, missing.Error.Code]);
        Assert.Equal((true, false), (first.Changed, again.Changed));
        Assert.Equal(1, rig.H.Count(EventTypes.BoardCardArchiveSet));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_cleanup_already_took_off_is_not_turned_into_a_removed_one_a_restore_brings_it_back_and_a_rebuild_keeps_both()
    {
        var rig = await Rig.Start();
        using var human = rig.H.Boards.Human();
        var settled = await rig.Card("settled");
        _ = await rig.H.Cards(rig.Gate).Move(new BoardCardMoving(settled.Id, "Done", Automated: true) { Archive = true }, Token);
        var gone = await rig.Card("gone");
        _ = await rig.Set(gone.Id, archived: true);

        var refused = await rig.Service().Handle(new ArchiveBoardCardRequest(settled.Id.Value), Token);
        var restore = await rig.Service().Handle(new ArchiveBoardCardRequest(settled.Id.Value, Archived: false), Token);
        await rig.H.Rebuild();

        Assert.Equal(SindriErrors.InvalidInput.Code, refused.Error.Code);
        Assert.True(restore.Value.Changed);
        var stored = await rig.Stored(settled.Id);
        Assert.True(stored is { Archived: false, Removed: false } && string.Equals(stored.Column, "Done", StringComparison.Ordinal));
        Assert.True((await rig.Stored(gone.Id)) is { Archived: true, Removed: true });
    }
}
