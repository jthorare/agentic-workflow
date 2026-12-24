using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Issue 5999: a board lists the finished cards cleanup archived, newest first, and a restore brings one back.</summary>
public sealed class FinishedBoardCardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Archived_cards_are_listed_newest_first_after_a_rebuild_and_a_removed_one_is_not()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var older = await Finish(h, "older");
        h.Boards.Slice.Clock.Advance(TimeSpan.FromDays(2));
        var newer = await Finish(h, "newer");
        var removed = await Add(h, "gone");
        _ = (await h.Cards().SetRemoved(new BoardCardArchiving(removed.Id, Archived: true, removed.Version), Token)).Value;

        await h.Rebuild();
        var board = await Read(h, finished: null);

        Assert.Equal([newer, older], board.Finished!.Select(static c => c.Id));
        Assert.Equal((2, 0), (board.FinishedCount, board.Cards.Count));
        Assert.Equal(removed.Id, Assert.Single(board.Removed!).Id);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_sends_fifty_unless_it_asks_for_more_and_counts_them_all()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        for (var i = 0; i < 51; i++)
        {
            _ = await Finish(h, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"card {i}"));
        }

        var first = await Read(h, finished: null);
        var all = await Read(h, finished: 100);

        Assert.Equal((50, 51, 51), (first.Finished!.Count, first.FinishedCount, all.Finished!.Count));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_restored_card_leaves_the_list_and_is_back_in_its_column()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = await Finish(h, "older");
        await h.Boards.CatchUp();

        _ = (await h.Cards().SetRemoved(new BoardCardArchiving(card, Archived: false, Version: null), Token)).Value;
        var board = await Read(h, finished: null);

        Assert.Null(board.Finished);
        var back = Assert.Single(board.Cards).Card;
        Assert.Equal((card, "Done"), (back.Id, back.Column));
    }

    private static async Task<BoardCardRow> Add(BoardCardsHarness h, string title) =>
        (await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Local(title), title), Token)).Value.Card;

    private static async Task<BoardCardId> Finish(BoardCardsHarness h, string title)
    {
        var card = await Add(h, title);
        _ = (await h.Cards().Move(new BoardCardMoving(card.Id, "Done", card.Version, Automated: true) { Archive = true }, Token)).Value;
        return card.Id;
    }

    private static async Task<ComposedBoard> Read(BoardCardsHarness h, int? finished)
    {
        await h.Boards.CatchUp();
        return (await h.Boards.Reads().Handle(new GetBoardsRequest(BoardCardsHarness.Work.Value, finished), Token)).Value.Board!;
    }
}
