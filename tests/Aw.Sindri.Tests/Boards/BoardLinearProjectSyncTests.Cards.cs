using Aw.Context.Core.Linear;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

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
        issues.Add(Issue(IssueA, "OPS-9", "Build checkout API", "completed"));
        _ = (await sync.SyncBoard(board, Token)).Value;

        var card = Assert.Single(await h.AllCards());
        Assert.Equal((made.Id, "OPS-9", "Done"), (card.Id, card.IssueKey, card.Column));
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
    public async Task Sync_uses_the_older_of_two_cards_with_the_key_and_joins_nothing()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        List<LinearIssueRow> issues = [];
        var (create, sync, cards) = Wiring(h, Engine(issues));
        var board = (await create.Handle(new CreateBoardRequest("Checkout rewrite", Repo: null, ProjectKey), Token)).Value.Board;
        var older = (await cards.Upsert(new BoardCardUpsert(board.Id, BoardCardIds.Local("first"), "My plan", "ENG-1"), Token)).Value.Card;
        var newer = (await cards.Upsert(new BoardCardUpsert(board.Id, BoardCardIds.Local("second"), "My tests", "ENG-1"), Token)).Value.Card;

        issues.Add(Issue(IssueA, "ENG-1", "Build checkout API", "unstarted"));
        _ = (await sync.SyncBoard(board, Token)).Value;

        var all = await h.AllCards();
        Assert.Equal(2, all.Count);
        Assert.Equal("Build checkout API", Assert.Single(all, c => c.Id == older.Id).Title);
        Assert.Equal("My tests", Assert.Single(all, c => c.Id == newer.Id).Title);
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

    private static async Task<BoardCardRow> Paste(BoardCards cards, BoardId board, string key, string column) =>
        (await cards.Upsert(new BoardCardUpsert(board, BoardCardIds.Local("issue:" + key), key, key, column), Token)).Value.Card;
}
