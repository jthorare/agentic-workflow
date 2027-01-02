using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The "Assigned to me" source: open assigned issues across projects, by stable ids, published as a whole or not at all.</summary>
[Trait("Lane", "unit")]
public sealed class BoardAssigneeSyncTests
{
    private const string A = "22222222-2222-4222-8222-222222222221";
    private const string B = "22222222-2222-4222-8222-222222222222";
    private const string C = "22222222-2222-4222-8222-222222222223";
    private const string D = "22222222-2222-4222-8222-222222222224";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_board_holds_the_open_assignments_in_their_columns_and_only_them()
    {
        var w = await World.Start(
            Issue(A, "ENG-1", "Triage me", "Triage", "triage"), Issue(B, "OPS-2", "Plan me", "Todo", "unstarted"),
            Issue(C, "ENG-3", "Build me", "In Progress", "started"), Issue(D, "WEB-4", "Review me", "In Review", "started"));
        using var human = w.H.Boards.Human();

        var made = await w.Create.Handle(new CreateBoardRequest("Mine", AssignedToMe: true), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : "");
        var cards = await w.Shown(made.Value.Board.Id);
        Assert.Equal(["ENG-1:Backlog", "ENG-3:In Progress", "OPS-2:To Do", "WEB-4:In Review"], cards);
    }

    [Fact]
    public async Task No_assignments_is_an_empty_board()
    {
        var w = await World.Start();
        using var human = w.H.Boards.Human();

        var board = (await w.Create.Handle(new CreateBoardRequest("Mine", AssignedToMe: true), Token)).Value.Board;

        Assert.Empty(await w.Shown(board.Id));
        _ = Assert.NotNull((await w.Row(board.Id)).SyncedAt);
    }

    [Fact]
    public async Task An_unassigned_or_closed_issue_leaves_the_board_and_returns_as_the_same_card()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Keep", "Todo", "unstarted"), Issue(B, "ENG-2", "Comes and goes", "Todo", "unstarted"));
        using var human = w.H.Boards.Human();
        var board = (await w.Create.Handle(new CreateBoardRequest("Mine", AssignedToMe: true), Token)).Value.Board;
        var before = (await w.H.AllCards()).Single(c => c.IssueKey == "ENG-2");
        _ = (await w.Cards.Link(new BoardCardLinking(before.Id, BoardCardLinkKind.Pr, "acme/web#7", Primary: true, From: "pr"), Token)).Value;

        w.Linear.Issues = [Issue(A, "ENG-1", "Keep", "Todo", "unstarted")];
        var gone = (await w.Sync(board.Id)).Value;

        Assert.Equal(1, gone.Removed);
        Assert.Equal(["ENG-1:To Do"], await w.Shown(board.Id));

        // back, moved to another team: a new key, the same card and its link
        w.Linear.Issues = [Issue(A, "ENG-1", "Keep", "Todo", "unstarted"), Issue(B, "OPS-9", "Comes and goes", "In Progress", "started")];
        _ = (await w.Sync(board.Id)).Value;

        Assert.Equal(["ENG-1:To Do", "OPS-9:In Progress"], await w.Shown(board.Id));
        var after = (await w.H.AllCards()).Single(c => c.IssueKey == "OPS-9");
        Assert.Equal((before.Id, "acme/web#7"), (after.Id, after.PrimaryPr));
        Assert.Equal(2, (await w.H.AllCards()).Count);
    }

    [Fact]
    public async Task A_failed_read_keeps_the_last_board_and_another_account_is_refused()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Keep", "Todo", "unstarted"));
        using var human = w.H.Boards.Human();
        var board = (await w.Create.Handle(new CreateBoardRequest("Mine", AssignedToMe: true), Token)).Value.Board;

        w.Linear.Fails = true;
        var failed = await w.Sync(board.Id);
        w.Linear.Fails = false;
        w.Linear.Viewer = "someone-else";
        w.Linear.Issues = [];
        var refused = await w.Sync(board.Id);

        Assert.True(failed.IsError);
        Assert.True(refused.IsError);
        Assert.Equal(["ENG-1:To Do"], await w.Shown(board.Id));
    }

    [Fact]
    public async Task A_manual_board_opts_in_keeping_its_cards_links_and_saved_work()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Already here", "In Progress", "started"));
        using var human = w.H.Boards.Human();
        var kept = (await w.Cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(A, "acme")!, "Already here", "ENG-1", "Backlog"), Token)).Value.Card;
        var local = (await w.Cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("note"), "My own note"), Token)).Value.Card;
        _ = (await w.Cards.Link(new BoardCardLinking(kept.Id, BoardCardLinkKind.Pr, "acme/web#3", Primary: true, From: "pr"), Token)).Value;

        var opted = await w.OptIn.Handle(new SetBoardAssigneeRequest(BoardCardsHarness.Work.Value), Token);

        Assert.True(opted.IsSuccess, opted.IsError ? opted.Error.Message : "");
        Assert.Equal(["ENG-1:In Progress"], await w.Shown(BoardCardsHarness.Work));
        var composed = await w.Composed(BoardCardsHarness.Work);
        Assert.Equal("acme/web#3", composed.Cards.Single().Card.PrimaryPr);
        Assert.Equal(local.Id, Assert.Single(composed.Saved!).Id);
    }

    [Fact]
    public async Task The_finished_list_holds_only_cards_a_restore_brings_back()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Mine", "Todo", "unstarted"));
        using var human = w.H.Boards.Human();
        var old = (await w.Cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("note"), "My own note"), Token)).Value.Card;
        _ = (await w.Cards.Move(new BoardCardMoving(old.Id, "Done", old.Version, Automated: true) { Archive = true }, Token)).Value;
        Assert.Equal(old.Id, Assert.Single((await w.Composed(BoardCardsHarness.Work)).Finished!).Id);

        _ = (await w.OptIn.Handle(new SetBoardAssigneeRequest(BoardCardsHarness.Work.Value), Token)).Value;

        var composed = await w.Composed(BoardCardsHarness.Work);
        Assert.Null(composed.Finished);
        Assert.Equal(0, composed.FinishedCount);
    }

    [Fact]
    public async Task Hands_off_is_left_alone_and_a_manual_add_is_refused()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Mine", "Todo", "unstarted"));
        using var human = w.H.Boards.Human();
        var board = (await w.Create.Handle(new CreateBoardRequest("Mine", AssignedToMe: true), Token)).Value.Board;
        var card = Assert.Single(await w.H.AllCards());
        _ = (await w.Cards.SetHandsOff(new BoardCardFlagging(card.Id, HandsOff: true), Token)).Value;

        w.Linear.Issues = [Issue(A, "ENG-1", "Renamed", "In Progress", "started")];
        _ = (await w.Sync(board.Id)).Value;
        var added = await w.Cards.Upsert(new BoardCardUpsert(board.Id, BoardCardIds.Local("x"), "Loose"), Token);

        Assert.Equal(["ENG-1:To Do"], await w.Shown(board.Id));
        Assert.True(added.IsError);
    }

    [Fact]
    public async Task A_plain_session_can_make_and_sync_an_assigned_board()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Mine", "Todo", "unstarted"));
        using var session = w.H.Boards.Session();

        var made = await w.Create.Handle(new CreateBoardRequest("Theirs", AssignedToMe: true), Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : "");
        Assert.True((await new SyncBoardLinearService(w.H.Boards.Views.Views, w.Source, w.H.Boards.Slice.Callers).Handle(new SyncBoardLinearRequest(made.Value.Board.Id.Value), Token)).IsSuccess);
    }

    [Fact]
    public async Task A_launched_sessions_opt_in_is_recorded_under_that_session()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Mine", "Todo", "unstarted"));
        var session = Testing.A.Caller().Launched().Build();
        var before = (await w.H.Boards.Slice.Store.ReadAfter(0, 1000, Token)).Value.Count;
        using var caller = w.H.Boards.Slice.Callers.Enter(session);

        var opted = await w.OptIn.Handle(new SetBoardAssigneeRequest(BoardCardsHarness.Work.Value), Token);

        Assert.True(opted.IsSuccess, opted.IsError ? opted.Error.Message : "");
        var events = (await w.H.Boards.Slice.Store.ReadAfter(0, 1000, Token)).Value.Skip(before).ToList();
        Assert.Contains(events, static e => e.Envelope.Type == EventTypes.BoardAssigneeSet);
        Assert.All(events, e => Assert.Equal(session.Actor, e.Envelope.Actor));
        Assert.StartsWith("session:launch:", session.Actor, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_manual_card_with_the_same_issue_key_is_reused_with_its_links()
    {
        var w = await World.Start(Issue(A, "ENG-1", "Mine", "Todo", "unstarted"));
        using var human = w.H.Boards.Human();
        var kept = (await w.Cards.Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local("note"), "By hand", "ENG-1", "Backlog"), Token)).Value.Card;
        _ = (await w.Cards.Link(new BoardCardLinking(kept.Id, BoardCardLinkKind.Pr, "acme/web#3", Primary: true, From: "pr"), Token)).Value;

        var opted = await w.OptIn.Handle(new SetBoardAssigneeRequest(BoardCardsHarness.Work.Value), Token);

        Assert.True(opted.IsSuccess, opted.IsError ? opted.Error.Message : "");
        var card = Assert.Single(await w.H.AllCards());
        Assert.Equal((kept.Id, "acme/web#3"), (card.Id, card.PrimaryPr));
        Assert.Equal(["ENG-1:Backlog"], await w.Shown(BoardCardsHarness.Work));
    }

    [Fact]
    public async Task Triage_keeps_receiving_intake()
    {
        var w = await World.Start();
        using var human = w.H.Boards.Human();

        var made = await w.Create.Handle(new CreateBoardRequest("triage", AssignedToMe: true), Token);

        Assert.True(made.IsError);
    }

    private static LinearAssignedIssue Issue(string id, string key, string title, string state, string type) => new(ExternalId.From(id), key, title, state, type);

    private sealed class FakeAssignments : ILinearAssignments
    {
        public IReadOnlyList<LinearAssignedIssue> Issues { get; set; } = [];

        public string Viewer { get; set; } = "viewer-1";

        public bool Fails { get; set; }

        public int Reads { get; private set; }

        public ValueTask<Result<LinearAssignmentSet>> Open(LinearSettings settings, CancellationToken cancellationToken)
        {
            Reads++;
            return ValueTask.FromResult(Fails
                ? Results.Failure<LinearAssignmentSet>(SindriErrors.InvalidInput.With("page two failed"))
                : Results.Success(new LinearAssignmentSet(ExternalId.From("workspace-1"), ExternalId.From(Viewer), "acme", Issues)));
        }
    }

    private sealed record World(BoardCardsHarness H, FakeAssignments Linear, BoardCards Cards, BoardLinearProjectSync Source, CreateBoardService Create, SetBoardAssigneeService OptIn)
    {
        internal static async Task<World> Start(params LinearAssignedIssue[] issues)
        {
            var h = await BoardCardsHarness.Start();
            var profile = new SindriProfile(1, "thor", Context: JsonDocument.Parse("""{"sources":{"linear":{"token":"env:LINEAR_KEY","teams":["ENG"]}}}""").RootElement);
            h.Boards.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
            var linear = new FakeAssignments { Issues = issues };
            var cards = h.Cards();
            var writer = new BoardWriter(h.Boards.Slice.Store, h.Boards.Slice.Held, h.Boards.Slice.Events);
            var source = new BoardLinearProjectSync(h.Boards.Views.Views, h.Boards.Slice.Profiles, FakeContextEngine.WithLinearIssues((_, _) => Results.Success(new LinearIssuePage([], Next: null)), workspace: "acme"),
                cards, h.Gate(), h.Boards.Slice.Callers, new AssignedSources(linear, writer, h.Progress(), h.Boards.Slice.Store));
            var repos = new BoardRepos(h.Boards.Slice.Profiles, h.Boards.Tree, h.Boards.Slice.Clock, h.Boards.Seen);
            var create = new CreateBoardService(h.Boards.Views.Views, repos, writer, new PassThroughScrubber(), h.Boards.Slice.Callers, h.Boards.Slice.Ids, source);
            var optIn = new SetBoardAssigneeService(h.Boards.Views.Views, source, writer);
            return new World(h, linear, cards, source, create, optIn);
        }

        internal async Task<BoardRow> Row(BoardId board)
        {
            await H.Boards.CatchUp();
            return (await H.Boards.Views.Views.Get<BoardRow>(Core.Views.ViewNames.Boards, board.Value, Token)).Value!;
        }

        internal async Task<Result<SyncBoardLinearResponse>> Sync(BoardId board) => await Source.SyncBoard(await Row(board), Token);

        internal async Task<ComposedBoard> Composed(BoardId board) => await H.Boards.Compose(await Row(board));

        internal async Task<IReadOnlyList<string>> Shown(BoardId board) =>
            [.. (await Composed(board)).Cards.Select(static c => $"{c.Card.IssueKey}:{c.Card.Column}").Order(StringComparer.Ordinal)];
    }
}
