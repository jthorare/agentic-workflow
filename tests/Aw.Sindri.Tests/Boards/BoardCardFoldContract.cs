using Aw.Kernel.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// What every views store gives the card fold (issue 5247), run over the in-memory store and over SQLite (views.db 0019): a card's ledger (an add, links, a replaced PR, a
/// reopen, and a second card refused the same PR) folds to one card with its whole history; emptying the views and folding the ledger again gives the same rows; the history
/// reads by card and by target.
/// </summary>
public abstract class BoardCardFoldContract
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _other = BoardCardId.From("crd-other");
    private const string Pr1 = "jthorare/agentic-workflow#101";
    private const string Pr2 = "jthorare/agentic-workflow#102";

    private readonly SliceHarness _slice = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A store and its reader over a new, empty file or memory.</summary>
    /// <returns>The store and the reader.</returns>
    protected abstract (IViewStore Store, IViewReader Reader) Create();

    /// <summary>The fold and its rebuild give the same card, links and history in this store.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_replay_and_a_rebuild_give_one_card_with_the_same_links_and_history()
    {
        var (store, reader) = Create();
        // why: the constant is a uuid
        var source = BoardCardIds.Linear("6f1c2a34-0b5d-4c8e-9a71-2d3e4f5a6b7c")!;
        var card = BoardCardIds.For(_board, source);
        var ledger = Replay(card, source);
        IProjection[] projections = [new BoardsProjection(_slice.Events), new BoardCardsProjection(_slice.Events)];
        string[] views = [ViewNames.Boards, ViewNames.BoardCards, ViewNames.BoardCardHistory, ViewNames.BoardCardReplies];
        _ = (await store.Open(ViewSchema.Version, Token)).Value;

        var applied = (await store.Apply(ledger, projections, _slice.Clock.GetUtcNow(), Token)).Value;
        var before = await Snapshot(reader, card);
        _ = (await store.Reset(views, ViewSchema.Version, _slice.Clock.GetUtcNow(), 0, Token)).Value;
        var emptied = (await reader.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, Token)).Value.Count;
        _ = (await store.Apply(ledger, projections, _slice.Clock.GetUtcNow(), Token)).Value;

        Assert.Null(applied.Stall);
        Assert.Equal(0, emptied);
        Assert.Equal(before, await Snapshot(reader, card));
        var row = (await reader.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, Token)).Value!;
        var history = (await reader.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Value, Token)).Value;
        Assert.Equal((Pr2, "In Progress", 5L, source.Identity), (row.PrimaryPr, row.Column, row.Version, row.Source?.Identity));
        Assert.Equal([2L, 3L, 4L, 5L, 6L, 7L, 8L], history.Select(static l => l.Sequence));   // keyed '<card>/<sequence:D19>', so they read in order
        Assert.Equal([Pr1, "r1", Pr2], BoardCardDetail.Of(row, history).Links.Select(static l => l.Reference), StringComparer.Ordinal);
        var holders = (await reader.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, "pr:" + Pr2, Token)).Value;
        Assert.Equal([card], holders.Where(static l => l.IsHold()).Select(static l => l.Card).Distinct());
        Assert.Equal(card, Assert.Single((await reader.Get<BoardCardRow>(ViewNames.BoardCards, _other.Value, Token)).Value!.Conflicts ?? []).HeldBy);
    }

    private LedgerEvent[] Replay(BoardCardId card, BoardCardSource source)
    {
        var events = _slice.Events;
        var reply = BoardReplyId.From("11111111-1111-4111-8111-111111111111");
        return
        [
            Recorded.Of(events, EventTypes.BoardCreated, new BoardCreated(_board, "Work", DefaultBoard.Columns, Repo: null), sequence: 1),
            Recorded.Of(events, EventTypes.BoardCardAdded, new BoardCardAdded(card, _board, "To Do", "Login times out", "AW-12", PrimaryPr: null, source), sequence: 2),
            Recorded.Of(events, EventTypes.BoardCardLinked, new BoardCardLinked(card, BoardCardLinkKind.Pr, Pr1, "run:r1"), sequence: 3),
            Recorded.Of(events, EventTypes.BoardCardPrBound, new BoardCardPrBound(card, Pr1, Version: 2), sequence: 4),
            Recorded.Of(events, EventTypes.BoardCardLinked, new BoardCardLinked(card, BoardCardLinkKind.Run, "r1", From: null), sequence: 5),
            Recorded.Of(events, EventTypes.BoardCardLinked, new BoardCardLinked(card, BoardCardLinkKind.Pr, Pr2, "run:r2"), sequence: 6),
            Recorded.Of(events, EventTypes.BoardCardPrBound, new BoardCardPrBound(card, Pr2, Version: 3), sequence: 7),
            Recorded.Of(events, EventTypes.BoardCardReopened, new BoardCardReopened(card, "In Progress", "Reverted by " + Pr2, Pr2, Version: 5), sequence: 8),
            Recorded.Of(events, EventTypes.BoardCardAdded, new BoardCardAdded(_other, _board, "To Do", "Other work", IssueKey: null, PrimaryPr: null, BoardCardIds.Local("other")), sequence: 9),
            Recorded.Of(events, EventTypes.BoardCardLinked, new BoardCardLinked(_other, BoardCardLinkKind.Pr, Pr2, From: null), sequence: 10),
            Recorded.Of(events, EventTypes.BoardCardReplyRequested, new BoardCardReplyRequested(card, reply, "human", "launch", "question", "session", "hash", 5, "opaque"), sequence: 11),
            Recorded.Of(events, EventTypes.BoardCardReplied, new BoardCardReplied(card, reply, "human", "launch", "question", "session", 11, "hello"), sequence: 12),
        ];
    }

    private static async Task<string> Snapshot(IViewReader reader, BoardCardId card)
    {
        var cards = (await reader.List<BoardCardRow>(ViewNames.BoardCards, Token)).Value;
        var history = (await reader.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, Token)).Value;
        var page = (await new BoardReplyHistory(reader).Read(card, human: true, Token)).Value;
        Assert.Equal("hello", Assert.Single(page.Rows).Text);
        Assert.Equal(2, cards.Count);
        Assert.Contains(cards, c => c.Id == card);
        return string.Join('\n', cards.Select(static c => Json(c)).Concat(history.Select(static l => Json(l))).Concat(page.Rows.Select(static r => Json(r))));
    }

    private static string Json<T>(T value) => System.Text.Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));
}
