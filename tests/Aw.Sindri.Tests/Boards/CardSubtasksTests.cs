using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A parent card counts its subtasks (#6090, design 17): the count comes from Linear's parent, canceled ones don't count, and no card moves.</summary>
public sealed class CardSubtasksTests
{
    private static readonly BoardId _work = BoardId.From("brd-1");
    private static readonly BoardId _site = BoardId.From("brd-2");

    private readonly ViewsHarness _h = new();
    private readonly FakeBoardSubtaskReader _linear = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Parent_counts_its_children_without_the_canceled()
    {
        _ = _linear.With(Child("ENG-2", "completed"), Child("ENG-3", "started"), Child("ENG-4", "canceled"));

        var card = Assert.Single(await Joined("ENG-1"));

        var subtasks = Assert.IsType<BoardSubtasks>(card.Subtasks);
        Assert.Equal((1, 2), (subtasks.Done, subtasks.Total));
        Assert.Equal(["ENG-2", "ENG-3", "ENG-4"], subtasks.Children.Select(static c => c.IssueKey), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Child_on_another_board_counts()
    {
        _ = _linear.With(Child("ENG-2", "completed"));
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_site, "Website", ["Todo", "Done"], Repo: null));
        await Add("crd-9", _site, "ENG-2");

        var card = Assert.Single(await Joined("ENG-1"));

        var child = Assert.Single(Assert.IsType<BoardSubtasks>(card.Subtasks).Children);
        Assert.Equal("Website", child.Board);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Parent_outside_this_board_shows_its_key()
    {
        _ = _linear.With(Child("ENG-2", "started"));

        var card = Assert.Single(await Joined("ENG-2"));

        Assert.Equal("ENG-1", card.PartOf);
        Assert.Null(card.Subtasks);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task All_done_does_not_move_the_parent()
    {
        _ = _linear.With(Child("ENG-2", "completed"), Child("ENG-3", "completed"));

        var card = Assert.Single(await Joined("ENG-1"));

        var subtasks = Assert.IsType<BoardSubtasks>(card.Subtasks);
        Assert.Equal((2, 2, "Todo"), (subtasks.Done, subtasks.Total, card.Card.Column));
    }

    private static IssueSubtask Child(string key, string state) => new("ENG-1", key, "Part " + key, state, State: null);

    private Task Add(string card, BoardId board, string issue) =>
        _h.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From(card), board, "Todo", "Card " + issue, IssueKey: issue, PrimaryPr: null));

    [Fact, Trait("Lane", "unit")]
    public async Task A_duplicate_is_listed_last_and_not_counted()
    {
        _ = _linear.With(Child("ENG-2", "duplicate"), Child("ENG-3", "completed"));

        var card = Assert.Single(await Joined("ENG-1"));

        var subtasks = Assert.IsType<BoardSubtasks>(card.Subtasks);
        Assert.Equal((1, 1), (subtasks.Done, subtasks.Total));
        Assert.Equal(["ENG-3", "ENG-2"], subtasks.Children.Select(static c => c.IssueKey), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_store_that_cant_be_read_leaves_the_board_as_it_was()
    {
        _ = _linear.With(Child("ENG-2", "completed")).Failing(new Error("SND-CONTEXT-004", ErrorKind.Unavailable, "the store can't be read"));

        var card = Assert.Single(await Joined("ENG-1"));

        Assert.Null(card.Subtasks);
    }

    // a board with one card, for the issue, as the views hold it
    private async Task<IReadOnlyList<BoardCardView>> Joined(string issue)
    {
        await _h.Fold(EventTypes.BoardCreated, new BoardCreated(_work, "Work", ["Todo", "Done"], Repo: null));
        await Add("crd-1", _work, issue);
        var row = new BoardCardRow(BoardCardId.From("crd-1"), _work, "Todo", "Card " + issue, issue, PrimaryPr: null, HandsOff: false, Version: 1, DateTimeOffset.UnixEpoch);
        var board = (await _h.Views.Get<BoardRow>(ViewNames.Boards, _work.Value, Token)).Value!;
        var composed = new ComposedBoard(board, [new BoardCardView(row, Pr: null, [], [])], [], LeftBehind: 0, Github: null);
        return (await new CardSubtasks(_h.Views, _linear).Join(composed, Token)).Cards;
    }
}
