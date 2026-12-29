using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A person renames a card (issue 6102); a title that Linear owns stays.</summary>
public sealed class BoardCardRenameTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_takes_a_new_title_at_the_same_version()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = await Added(h, new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LocalKey: "route"));

        var renamed = await h.Cards().SetDetails(new BoardCardDetailing(card, Notes: "bring a map", Title: "  Plan the long route  "), Token);
        await h.Boards.CatchUp();
        var after = (await h.Cards().Get(card, Token)).Value!.Card;

        Assert.True(renamed.Value.Changed);
        Assert.Equal(("Plan the long route", "bring a map", 1L), (after.Title, after.Notes, after.Version));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    public async Task A_title_that_is_not_one_line_writes_nothing(string title)
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = await Added(h, new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LocalKey: "route"));

        var refused = await h.Cards().SetDetails(new BoardCardDetailing(card, Notes: "bring a map", Title: title), Token);
        await h.Boards.CatchUp();
        var after = (await h.Cards().Get(card, Token)).Value!.Card;

        Assert.Equal("SND-CLI-003", refused.Error.Code);
        Assert.Equal(("Plan the route", null), (after.Title, after.Notes));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_card_from_Linear_keeps_the_title_of_its_issue()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var card = await Added(h, new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LinearIssue: BoardCardsHarness.Issue));

        var refused = await h.Cards().SetDetails(new BoardCardDetailing(card, Title: "Another name"), Token);
        await h.Boards.CatchUp();

        Assert.Equal("SND-CLI-003", refused.Error.Code);
        Assert.Contains("Linear", refused.Error.Message, StringComparison.Ordinal);
        Assert.Equal("Plan the route", (await h.Cards().Get(card, Token)).Value!.Card.Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resend_of_the_card_keeps_the_title_a_rename_gave_it()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var sent = new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LocalKey: "route");
        var card = await Added(h, sent);
        _ = await h.Cards().SetDetails(new BoardCardDetailing(card, Title: "Plan the long route"), Token);
        await h.Boards.CatchUp();

        _ = await Added(h, sent);
        _ = await Added(h, sent with { Title = "Plan another route" });

        Assert.Equal("Plan the long route", (await h.Cards().Get(card, Token)).Value!.Card.Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resend_retitles_a_card_nobody_renamed()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var sent = new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LocalKey: "route");
        var card = await Added(h, sent);

        _ = await Added(h, sent with { Title = "Plan another route" });

        Assert.Equal("Plan another route", (await h.Cards().Get(card, Token)).Value!.Card.Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_Linear_sync_retitles_a_renamed_card_it_claims()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var byKey = await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.OfIssueKey("AW-12"), "AW-12", "AW-12"), Token);
        var card = byKey.Value.Card.Id;
        await h.Boards.CatchUp();
        _ = await h.Cards().SetDetails(new BoardCardDetailing(card, Title: "Login bug"), Token);
        await h.Boards.CatchUp();

        _ = await h.Cards().Upsert(new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.Issue)!, "Login times out", "AW-12", Synced: true), Token);
        await h.Boards.CatchUp();

        Assert.Equal("Login times out", (await h.Cards().Get(card, Token)).Value!.Card.Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rename_still_holds_after_the_views_are_folded_again()
    {
        var h = await BoardCardsHarness.Start();
        using var human = h.Boards.Human();
        var sent = new UpsertBoardCardRequest(BoardCardsHarness.Work.Value, "Plan the route", LocalKey: "route");
        var card = await Added(h, sent);
        _ = await h.Cards().SetDetails(new BoardCardDetailing(card, Title: "Plan the long route"), Token);
        await h.Boards.CatchUp();

        await h.Rebuild();
        _ = await Added(h, sent);

        Assert.Equal("Plan the long route", (await h.Cards().Get(card, Token)).Value!.Card.Title);
    }

    private static async Task<BoardCardId> Added(BoardCardsHarness h, UpsertBoardCardRequest request)
    {
        var added = await new UpsertBoardCardService(h.Cards(), h.Boards.Slice.Callers).Handle(request, Token);
        await h.Boards.CatchUp();
        return added.Value.Card.Id;
    }
}
