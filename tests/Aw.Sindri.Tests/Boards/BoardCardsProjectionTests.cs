using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The card fold (issue 5247): an event recorded before sources, links and reopens existed still folds and gets its history line; two cards recorded as linked to one PR fold
/// as one holder and one conflict; removing a card frees what it held.
/// </summary>
public sealed class BoardCardsProjectionTests
{
    private static readonly BoardId _board = BoardId.From("brd-1");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly BoardCardId _other = BoardCardId.From("crd-2");
    private const string Pr = "jthorare/agentic-workflow#4916";

    private readonly ViewsHarness _h = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Only_confirmed_replies_page_and_removal_discards_even_late_confirmations()
    {
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "First", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_other, _board, "Todo", "Second", IssueKey: null, PrimaryPr: null));
        var replies = new BoardReplyHistory(_h.Views);
        var ids = Enumerable.Range(0, 26).Select(static i => BoardReplyId.From(new Guid(i + 1, 0, 0, new byte[8]).ToString("D"))).ToArray();
        var reply = new BoardCardReplied(_card, ids[0], "human", "launch", "question", "session", 1, "hello");
        await _h.Fold(EventTypes.BoardCardReplied, reply with { Card = _other });
        for (var i = 0; i < 26; i++)
        {
            await _h.Fold(EventTypes.BoardCardReplied, reply with { ReplyId = ids[i] });
        }

        var first = (await replies.Read(_card, human: true, Token)).Value;
        Assert.Equal(25, first.Rows.Count);
        Assert.Equal(ids[25], first.Rows[0].ReplyId);
        Assert.Equal(first.Rows[^1].Sequence, first.Next);
        var last = (await replies.Read(_card, human: true, Token, first.Next)).Value;
        Assert.Equal(ids[0], Assert.Single(last.Rows).ReplyId);
        Assert.Null(last.Next);
        var hidden = (await replies.Read(_card, human: false, Token, first.Next)).Value;
        Assert.Empty(hidden.Rows);
        Assert.Null(hidden.Next);
        await _h.Fold(EventTypes.BoardCardRemoved, new BoardCardRemoved(_card));
        await _h.Fold(EventTypes.BoardCardReplied, reply);
        Assert.Empty((await replies.Read(_card, human: true, Token)).Value.Rows);
        _ = Assert.Single((await replies.Read(_other, human: true, Token)).Value.Rows);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Events_recorded_before_sources_and_history_still_fold()
    {
        var events = _h.Slice.Events;
        var added = Recorded.Of(events, EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "Old card", "ENG-1", PrimaryPr: null), sequence: 1);
        // the payload as the build before issue 5247 wrote it: no 'source' member
        var old = added with { Envelope = added.Envelope with { Payload = """{"card":"crd-1","board":"brd-1","column":"Todo","title":"Old card","issueKey":"ENG-1","primaryPr":null}""" } };

        await _h.Apply(
        [
            old,
            Recorded.Of(events, EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, Pr, Version: 2), sequence: 2),
            Recorded.Of(events, EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Done", Version: 3), sequence: 3),
            Recorded.Of(events, EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(_card, HandsOff: true, Version: 4), sequence: 4),
            Recorded.Of(events, EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, PrimaryPr: null, Version: 5), sequence: 5),
        ]);

        var card = (await Card(_card))!;
        var history = await History(_card);
        Assert.Equal(("Old card", "ENG-1", "Done", true, 5L), (card.Title, card.IssueKey, card.Column, card.HandsOff, card.Version));
        Assert.Null(card.Source);
        Assert.Null(card.PrimaryPr);
        Assert.Equal([BoardCardChange.Added, BoardCardChange.Primary, BoardCardChange.Moved, BoardCardChange.HandsOff, BoardCardChange.Primary], history.Select(static l => l.Change));
        Assert.Equal(("pr:" + Pr, null), (history[1].Target, history[1].Replaced));
        Assert.Equal((null, Pr), (history[4].Target, history[4].Replaced));   // the PR taken away stays in the history
        Assert.Equal(("pr", Pr, false), (Assert.Single(BoardCardDetail.Of(card, history).Links).Kind, BoardCardDetail.Of(card, history).Links[0].Reference, BoardCardDetail.Of(card, history).Links[0].Primary));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_cards_recorded_as_linked_to_one_pr_fold_as_one_holder_and_one_conflict()
    {
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "First", IssueKey: null, PrimaryPr: null, BoardCardIds.Local("a")));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_other, _board, "Todo", "Second", IssueKey: null, PrimaryPr: null, BoardCardIds.Local("b")));

        // two writers that both saw the PR free: both events are in the ledger
        await _h.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(_card, BoardCardLinkKind.Pr, Pr, From: null));
        await _h.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(_other, BoardCardLinkKind.Pr, Pr, "run:r2"));
        await _h.Fold(EventTypes.BoardCardPrBound, new BoardCardPrBound(_other, Pr, Version: 2));

        var holder = (await Card(_card))!;
        var asking = (await Card(_other))!;
        Assert.Null(holder.Conflicts);
        var conflict = Assert.Single(asking.Conflicts ?? []);
        Assert.Equal(("pr:" + Pr, _card), (conflict.Target, conflict.HeldBy));
        Assert.Equal((null, 2L), (asking.PrimaryPr, asking.Version));   // the version moved with its event; the PR did not
        Assert.Equal([_card], (await _h.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Target, "pr:" + Pr, Token)).Value.Where(static l => l.IsHold()).Select(static l => l.Card));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_replay_keeps_the_cards_agent_until_another_is_chosen()
    {
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "First", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.BoardCardDetailsSet, new BoardCardDetailsSet(_card, Notes: null, Priority: null, Due: null, Labels: null, Agent: "codex"));
        await _h.Fold(EventTypes.BoardCardDetailsSet, new BoardCardDetailsSet(_card, Notes: "later", Priority: null, Due: null, Labels: null));

        Assert.Equal("codex", (await Card(_card))!.Agent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_change_that_read_an_older_version_never_takes_the_card_back_to_it()
    {
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "First", IssueKey: null, PrimaryPr: null));
        await _h.Fold(EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, Pr, Version: 2));
        await _h.Fold(EventTypes.BoardCardUpdated, new BoardCardUpdated(_card, "Renamed", IssueKey: null, Version: 1));   // read before the PR was bound
        var renamed = (await Card(_card))!;
        await _h.Fold(EventTypes.BoardCardMoved, new BoardCardMoved(_card, "Done", Version: 3));
        await _h.Fold(EventTypes.BoardCardPrBound, new BoardCardPrBound(_card, PrimaryPr: null, Version: 2));   // read before the PR was bound and the card moved
        var unbound = (await Card(_card))!;

        Assert.Equal(("Renamed", 2L), (renamed.Title, renamed.Version));
        Assert.Equal(("Done", 3L, null), (unbound.Column, unbound.Version, unbound.PrimaryPr));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Removing_a_card_removes_its_history_and_frees_what_it_held()
    {
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, "Todo", "First", IssueKey: null, PrimaryPr: null, BoardCardIds.Local("a")));
        await _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(_other, _board, "Todo", "Second", IssueKey: null, PrimaryPr: null, BoardCardIds.Local("b")));
        await _h.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(_card, BoardCardLinkKind.Pr, Pr, From: null));
        await _h.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(_other, BoardCardLinkKind.Pr, Pr, From: null));

        await _h.Fold(EventTypes.BoardCardRemoved, new BoardCardRemoved(_card));
        await _h.Fold(EventTypes.BoardCardPrBound, new BoardCardPrBound(_other, Pr, Version: 2));

        var left = (await Card(_other))!;
        Assert.Null(await Card(_card));
        Assert.Empty(await History(_card));
        Assert.Equal(Pr, left.PrimaryPr);
        Assert.Null(left.Conflicts);   // getting the PR ends the conflict about it
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_link_event_for_a_card_the_view_does_not_hold_is_skipped()
    {
        await _h.Fold(EventTypes.BoardCardLinked, new BoardCardLinked(_card, BoardCardLinkKind.Run, "r1", From: null));
        await _h.Fold(EventTypes.BoardCardReopened, new BoardCardReopened(_card, "To Do", "again", RevertPr: null, Version: 2));

        Assert.Null(await Card(_card));
        Assert.Empty(await History(_card));
    }

    private async Task<BoardCardRow?> Card(BoardCardId card) => (await _h.Views.Get<BoardCardRow>(ViewNames.BoardCards, card.Value, Token)).Value;

    private async Task<IReadOnlyList<BoardCardHistoryRow>> History(BoardCardId card) =>
        [.. (await _h.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Value, Token)).Value.OrderBy(static l => l.Sequence)];
}
