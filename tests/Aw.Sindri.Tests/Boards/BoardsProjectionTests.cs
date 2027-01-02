using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The views.db 0018 fold (boards spec, D13, D14): boards, cards, session links and worktrees from their events, the same after a rebuild.</summary>
public sealed class BoardsProjectionTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly WorktreeId _tree = A.Worktree("wt-1");
    private static readonly SessionId _session = SessionId.From("claude-code.ab12");
    private const string Pr = "jthorare/agentic-workflow#4916";

    private readonly ViewsHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Json<T>(T value) => Encoding.UTF8.GetString(AwJson.Serialize(value, SliceHarness.Json));

    [Fact, Trait("Lane", "unit")]
    public async Task Created_and_added_fill_the_board_and_its_card()
    {
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "In Progress", "In Review", "Done"], Repo: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Boards views", "ENG-1", PrimaryPr: null));

        var board = (await _h.Views.Get<BoardRow>(ViewNames.Boards, _board.Value, Token)).Value!;
        var card = (await Card())!;
        Assert.Equal(("Work", 4), (board.Name, board.Columns.Count));
        Assert.Equal((_board, "Todo", 1L, false), (card.Board, card.Column, card.Version, card.HandsOff));
        _ = Assert.Single((await _h.Views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, _board.Value, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Moved_bound_and_flagged_change_the_card_and_hands_off_filters_as_one()
    {
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Boards views", IssueKey: null, PrimaryPr: null));

        await _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "In Review", Version: 2));
        await _h.Fold(EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, Pr, Version: 3));
        await _h.Fold(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 4));

        var card = (await Card())!;
        Assert.Equal(("In Review", Pr, true, 4L), (card.Column, card.PrimaryPr, card.HandsOff, card.Version));
        _ = Assert.Single((await _h.Views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.HandsOff, "1", Token)).Value);   // a JSON true reads as 1, as SQLite's generated column holds it
        Assert.Empty((await _h.Views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.HandsOff, "0", Token)).Value);
        _ = Assert.Single((await _h.Views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.PrimaryPr, Pr, Token)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_event_for_a_card_the_view_does_not_hold_is_skipped_and_removed_deletes()
    {
        await _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Done", Version: 2));
        Assert.Null(await Card());

        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "t", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.BoardCardRemoved, new BoardCardRemoved(_card));

        Assert.Null(await Card());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_closed_pr_makes_its_named_worktrees_reclaimable_and_a_new_binding_takes_it_back()
    {
        await _h.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(_tree, "jthorare/agentic-workflow", "/w/boards", "boards/radar", _session, _card, Pr));

        await _h.Fold(EventTypes.BoardPrClosed, new BoardPrClosed(Pr, Merged: null, BoardPrCloseReason.Binding, [_tree, A.Worktree("wt-gone")]));
        var closed = (await Tree())!;
        await _h.Fold(EventTypes.WorktreePrBound, new WorktreePrBound(_tree, "jthorare/agentic-workflow#4917"));
        var rebound = (await Tree())!;

        Assert.True(closed.Reclaimable);
        _ = Assert.Single((await _h.Views.Where<WorktreeRow>(ViewNames.Worktrees, ViewColumn.Reclaimable, "0", Token)).Value);
        Assert.Equal(("jthorare/agentic-workflow#4917", false), (rebound.PrimaryPr, rebound.Reclaimable));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Session_links_and_worktrees_come_and_go()
    {
        await _h.Fold(EventTypes.SessionLinked, new SessionLinked(_session, ProjectId: null, "ENG-1", Pr, _card));
        await _h.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(_tree, "jthorare/agentic-workflow", "/w/boards", "boards/radar", Session: null, Card: null, PrimaryPr: null));
        _ = Assert.Single((await _h.Views.Where<SessionLinkRow>(ViewNames.SessionLinks, ViewColumn.IssueKey, "ENG-1", Token)).Value);
        _ = Assert.Single((await _h.Views.Where<WorktreeRow>(ViewNames.Worktrees, ViewColumn.Repo, "jthorare/agentic-workflow", Token)).Value);

        await _h.Fold(EventTypes.SessionUnlinked, new SessionUnlinked(_session));
        await _h.Fold(EventTypes.WorktreeReleased, new WorktreeReleased(_tree));

        Assert.Empty((await _h.Views.List<SessionLinkRow>(ViewNames.SessionLinks, Token)).Value);
        Assert.Null(await Tree());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Rebuild_replays_to_the_same_rows()
    {
        var events = _h.Slice.Events;
        LedgerEvent[] ledger =
        [
            Recorded.Of(events, EventTypes.BoardCreated, new BoardCreated(_board, "Work", ["Todo", "Done"], "jthorare/agentic-workflow"), sequence: 1),
            Recorded.Of(events, EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "t", "ENG-1", Pr), sequence: 2),
            Recorded.Of(events, EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 2), sequence: 3),
            Recorded.Of(events, EventTypes.SessionLinked, new SessionLinked(_session, ProjectId: null, IssueKey: null, Pr, _card), sequence: 4),
            Recorded.Of(events, EventTypes.WorktreeTracked, new WorktreeTracked(_tree, "jthorare/agentic-workflow", "/w/boards", "boards/radar", _session, _card, Pr), sequence: 5),
            Recorded.Of(events, EventTypes.BoardPrClosed, new BoardPrClosed(Pr, Merged: true, BoardPrCloseReason.Binding, [_tree]), sequence: 6),
        ];
        string[] views = [ViewNames.Boards, ViewNames.BoardCards, ViewNames.SessionLinks, ViewNames.Worktrees];
        await _h.Apply(ledger);
        var before = await Snapshot(views);

        _ = (await _h.Views.Reset(views, ViewSchema.Version, _h.Slice.Clock.GetUtcNow(), 0, Token)).Value;
        Assert.Null(await Card());
        await _h.Apply(ledger);

        Assert.Equal(before, await Snapshot(views));
    }

    private async Task<string> Snapshot(IEnumerable<string> views)
    {
        var parts = new List<string>();
        foreach (var view in views)
        {
            parts.Add(view switch
            {
                ViewNames.Boards => string.Join('|', (await _h.Views.List<BoardRow>(view, Token)).Value.Select(static r => Json(r))),
                ViewNames.BoardCards => string.Join('|', (await _h.Views.List<BoardCardRow>(view, Token)).Value.Select(static r => Json(r))),
                ViewNames.SessionLinks => string.Join('|', (await _h.Views.List<SessionLinkRow>(view, Token)).Value.Select(static r => Json(r))),
                _ => string.Join('|', (await _h.Views.List<WorktreeRow>(view, Token)).Value.Select(static r => Json(r))),
            });
        }

        return string.Join('\n', parts);
    }

    private async Task<BoardCardRow?> Card() => (await _h.Views.Get<BoardCardRow>(ViewNames.BoardCards, _card.Value, Token)).Value;

    private async Task<WorktreeRow?> Tree() => (await _h.Views.Get<WorktreeRow>(ViewNames.Worktrees, _tree.Value, Token)).Value;
}
