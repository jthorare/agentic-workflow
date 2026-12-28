using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Several cards in one call (issue 6102): what a repeat leaves alone, and what a call that failed on the way leaves behind.</summary>
public sealed class BoardCardsBatchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_repeat_with_notes_keeps_what_a_person_wrote_on_a_card_added_without_notes()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var id = (await Add(h.Cards(), new NewBoardCard("Fix"))).Value.Cards[0].Id;
        _ = (await h.Cards().SetDetails(new BoardCardDetailing(id, Notes: "mine"), Token)).Value;

        _ = (await Add(h.Cards(), new NewBoardCard("Fix", "x"))).Value;

        Assert.Equal("mine", (await h.Detail(id)).Card.Notes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_retry_after_the_notes_failed_keeps_what_a_person_wrote_since()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var failed = await Add(Failing(h, succeed: 1), new NewBoardCard("Fix", "x"));
        Assert.True(failed.IsError);
        var id = Assert.Single(await h.AllCards()).Id;
        _ = (await h.Cards().SetDetails(new BoardCardDetailing(id, Notes: "mine"), Token)).Value;

        _ = (await Add(h.Cards(), new NewBoardCard("Fix", "x"))).Value;

        Assert.Equal("mine", (await h.Detail(id)).Card.Notes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_landed_without_its_notes_is_counted_and_a_retry_writes_them()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var failed = await Add(Failing(h, succeed: 1), new NewBoardCard("One", "n"), new NewBoardCard("Two"));
        var again = (await Add(h.Cards(), new NewBoardCard("One", "n"), new NewBoardCard("Two"))).Value;

        Assert.Contains("1 of 2 cards", failed.Error.Message, StringComparison.Ordinal);
        Assert.False(again.Cards[0].Added);
        Assert.True(again.Cards[1].Added);
        Assert.Equal("n", (await h.Detail(again.Cards[0].Id)).Card.Notes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failure_midway_keeps_the_cards_before_it_and_the_same_call_adds_the_rest()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();

        var failed = await Add(Failing(h, succeed: 2), new NewBoardCard("One", "n"), new NewBoardCard("Two", "m"));
        var again = (await Add(h.Cards(), new NewBoardCard("One", "n"), new NewBoardCard("Two", "m"))).Value;

        Assert.Equal(AppendFailingLedger.Failure.Code, failed.Error.Code);
        Assert.Contains("1 of 2 cards", failed.Error.Message, StringComparison.Ordinal);
        Assert.False(again.Cards[0].Added);
        Assert.True(again.Cards[1].Added);
        Assert.Equal(2, h.Count(EventTypes.BoardCardAdded));
        Assert.Equal(2, h.Count(EventTypes.BoardCardDetailsSet));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_call_that_does_not_see_the_first_yet_adds_nothing()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        _ = (await Add(h.Cards(), new NewBoardCard("Fix", "x"))).Value;

        var second = (await Add(h.Lagging(waits: 2), new NewBoardCard("Fix", "x"))).Value;

        Assert.False(second.Cards[0].Added);
        Assert.Equal(1, h.Count(EventTypes.BoardCardAdded));
        Assert.Equal(1, h.Count(EventTypes.BoardCardDetailsSet));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_repeat_does_not_take_back_a_rename()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var id = (await Add(h.Cards(), new NewBoardCard("Fix"))).Value.Cards[0].Id;
        await h.Record(EventTypes.BoardCardUpdated, new BoardCardUpdated(id, "Renamed", IssueKey: null, Version: 1), "rename:" + id.Value);

        var again = (await Add(h.Cards(), new NewBoardCard("Fix"))).Value;

        Assert.Equal(id, again.Cards[0].Id);
        Assert.False(again.Cards[0].Added);
        Assert.Equal("Renamed", Assert.Single(await h.AllCards()).Title);
    }

    private static BoardCards Failing(BoardCardsHarness h, int succeed) =>
        new(h.Boards.Views.Views, new AppendFailingLedger(h.Boards.Slice.Store, succeed), h.Boards.Slice.Held, h.Boards.Slice.Events, h.Progress(), new PassThroughScrubber(), h.Gate());

    private static ValueTask<Aw.Kernel.Result<(long Sequence, IReadOnlyList<AddedBoardCard> Cards)>> Add(BoardCards writer, params NewBoardCard[] cards) =>
        writer.AddMany(BoardCardsHarness.Work, new AddBoardCardsRequest(BoardCardsHarness.Work.Value, "plan-1", cards), Token);
}
