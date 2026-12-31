using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Issue 5983: a sync uses the card a person made from the issue's key, so one issue has one card on a board.</summary>
public sealed partial class BoardLinearProjectSyncTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Sync_uses_the_card_made_from_the_issue_key_and_keeps_its_column_and_notes()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var made = await Paste(cards, board.Id, "ENG-1", "In Progress");
        _ = (await cards.SetDetails(new BoardCardDetailing(made.Id, Notes: "ask about refunds"), Token)).Value;

        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        var first = (await sync.SyncBoard(board, Token)).Value;
        var second = (await sync.SyncBoard(board, Token)).Value;

        var card = Assert.Single(await h.AllCards());
        Assert.Equal((made.Id, "Build checkout API", "In Progress", "ask about refunds"), (card.Id, card.Title, card.Column, card.Notes));
        Assert.Equal((0, 0, 0), (first.Added, second.Added, second.Updated));
        var detail = await h.Detail(card.Id);
        Assert.Empty(detail.Links);
        Assert.Contains(detail.History, static l => l.Target == "source:" + IssueA);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Sync_keeps_to_the_card_by_the_linear_id_after_the_issue_key_changes()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var made = await Paste(cards, board.Id, "ENG-1", "To Do");
        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        _ = (await sync.SyncBoard(board, Token)).Value;
        await h.Rebuild();

        issues.Clear();
        issues.Add(Issue(IssueA, "WEB-9", "Build checkout API", "completed"));
        _ = (await sync.SyncBoard(board, Token)).Value;

        var card = Assert.Single(await h.AllCards());
        Assert.Equal((made.Id, "WEB-9", "Done"), (card.Id, card.IssueKey, card.Column));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_key_pasted_after_the_sync_lands_on_the_synced_card_and_keeps_its_title()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var (create, _, cards) = Wiring(h, Engine([Issue(IssueA, "ENG-1", "Build checkout API", "started")]));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var synced = Assert.Single(await h.AllCards());

        var pasted = await Paste(cards, board.Id, "ENG-1", "To Do");

        var card = Assert.Single(await h.AllCards());
        Assert.Equal((synced.Id, "Build checkout API"), (pasted.Id, card.Title));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Each_board_uses_its_own_card_of_the_issue()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var one = (await create.Handle(new CreateBoardRequest("One", Repo: null, ProjectKey), Token)).Value.Board;
        var two = (await create.Handle(new CreateBoardRequest("Two", Repo: null, ProjectKey), Token)).Value.Board;
        var first = await Paste(cards, one.Id, "ENG-1", "To Do");
        var other = await Paste(cards, two.Id, "ENG-1", "To Do");

        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        _ = (await sync.SyncBoard(one, Token)).Value;
        _ = (await sync.SyncBoard(two, Token)).Value;

        var all = await h.AllCards();
        Assert.Equal(2, all.Count);
        Assert.Contains(all, c => c.Id == first.Id && c.Board == one.Id);
        Assert.Contains(all, c => c.Id == other.Id && c.Board == two.Id);
        Assert.All(all, static c => Assert.Null(c.Conflicts));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_only_shows_the_key_is_its_own_work()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var review = (await cards.Upsert(new BoardCardUpsert(board.Id, BoardCardIds.Local("review:ENG-1"), "Review the plan", "ENG-1", "In Progress"), Token)).Value.Card;

        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        var synced = (await sync.SyncBoard(board, Token)).Value;

        var all = await h.AllCards();
        Assert.Equal((1, 2), (synced.Added, all.Count));
        var kept = Assert.Single(all, c => c.Id == review.Id);
        Assert.Equal(("Review the plan", "In Progress"), (kept.Title, kept.Column));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hands_off_card_changes_in_nothing_and_is_still_found_after_the_key_changes()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var made = await Paste(cards, board.Id, "ENG-1", "In Progress");
        _ = (await cards.SetHandsOff(new BoardCardFlagging(made.Id, HandsOff: true), Token)).Value;
        await h.Boards.CatchUp();   // the sync reads which cards are hands-off from the views

        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        _ = (await sync.SyncBoard(board, Token)).Value;
        await h.Boards.CatchUp();   // the card is left as it is, so no write of this sync waits for the views, and the next one reads them
        issues.Clear();
        issues.Add(Issue(IssueA, "ENG-9", "Build checkout API", "unstarted"));
        _ = (await sync.SyncBoard(board, Token)).Value;

        var card = Assert.Single(await h.AllCards());
        Assert.Equal((made.Id, "ENG-1", "ENG-1", "In Progress"), (card.Id, card.Title, card.IssueKey, card.Column));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sync_adds_no_card_while_the_issue_keys_lock_is_held()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var gate = h.Gate();
        var (create, sync, _) = Wiring(h, Engine(issues), gate);
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        var release = new TaskCompletionSource();
        var holder = gate.Owner(
            BoardCardIds.For(board.Id, BoardCardIds.OfIssueKey("ENG-1")),
            async _ =>
            {
                await release.Task;
                return Results.Success(value: true);
            },
            Token).AsTask();

        var syncing = sync.SyncBoard(board, Token).AsTask();
        Assert.Empty(await h.AllCards());
        release.SetResult();
        _ = await holder;
        _ = (await syncing).Value;

        _ = Assert.Single(await h.AllCards());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Only_a_sync_records_the_issue_a_card_stands_for()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = await Paste(h.Cards(), BoardCardsHarness.Work, "ENG-1", "To Do");

        var linked = await h.Cards().Link(new BoardCardLinking(card.Id, BoardCardLinkKind.Source, IssueA), Token);

        Assert.True(linked.IsError);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_removed_card_stays_removed_after_its_issue_changes_teams()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var made = await Paste(cards, board.Id, "ENG-1", "To Do");

        var removed = await Remover(h, cards, "ENG-1").Handle(new ArchiveBoardCardRequest(made.Id.Value, Archived: true), Token);
        Assert.True(removed.IsSuccess, removed.IsError ? removed.Error.ToString() : null);
        await h.Boards.CatchUp();
        issues.Add(Issue(IssueA, "WEB-9", "Build checkout API", "unstarted"));
        var synced = (await sync.SyncBoard(board, Token)).Value;

        var card = Assert.Single(await h.AllCards());
        Assert.Equal((made.Id, true, "ENG-1", 0), (card.Id, card.Removed, card.Title, synced.Added));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_removal_that_records_the_issue_still_restores_at_the_version_it_answered()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var (create, _, cards) = Wiring(h, Engine([]));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var made = await Paste(cards, board.Id, "ENG-1", "To Do");
        var remover = Remover(h, cards, "ENG-1");

        var removed = (await remover.Handle(new ArchiveBoardCardRequest(made.Id.Value, Archived: true), Token)).Value;
        var restored = await remover.Handle(new ArchiveBoardCardRequest(made.Id.Value, Archived: false, removed.Card.Version), Token);

        Assert.True(restored.IsSuccess, restored.IsError ? restored.Error.ToString() : null);
        Assert.Contains((await h.Detail(made.Id)).History, static l => l.Target == "source:" + IssueA);
    }

    private static ArchiveBoardCardService Remover(BoardCardsHarness h, BoardCards cards, string key) =>
        new(cards, h.Gate(), new FakeCardRuns(), h.Boards.Views.Views, new NoIssueClosed(), h.Boards.Slice.Callers, new KnownIssue(key, IssueA));

    private sealed class NoIssueClosed : IClosedIssueIndex
    {
        public ValueTask<Result<IReadOnlySet<string>>> Closed(IReadOnlyList<BoardIssueRef> issues, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal)));
    }

    // the Linear facts Sindri holds: this one issue under this one key
    private sealed class KnownIssue(string key, string issue) : IIssueTitleLookup
    {
        public ValueTask<IssueTitleMatch?> Find(string issueKey, CancellationToken cancellationToken) =>
            ValueTask.FromResult(string.Equals(issueKey, key, StringComparison.OrdinalIgnoreCase)
                ? new IssueTitleMatch("Build checkout API", BoardCardIds.Linear("linear:issue/" + issue)!)
                : null);
    }

    private static async Task<BoardCardRow> Paste(BoardCards cards, BoardId board, string key, string column) =>
        (await cards.Upsert(new BoardCardUpsert(board, BoardCardIds.OfIssueKey(key), key, key, column), Token)).Value.Card;
}
