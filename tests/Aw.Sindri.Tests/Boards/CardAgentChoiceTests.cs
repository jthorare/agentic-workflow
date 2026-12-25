using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A person who links an agent the card holds already has chosen it for the replies (issue 6393).</summary>
[Lane(TestLane.Unit)]
public sealed class CardAgentChoiceTests
{
    private const string First = "claude-code/sindri-first";
    private const string Second = "claude-code/sindri-second";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_who_links_a_runs_agent_has_each_new_choice_recorded_once()
    {
        var (h, card) = await TwoRunAgents();

        using var person = h.Boards.Slice.Callers.Enter(A.Caller().Human().Build());
        var chosen = (await h.Cards().Link(Session(card, First, from: null), Token)).Value;
        await h.Boards.CatchUp();
        var again = (await h.Cards().Link(Session(card, First, from: null), Token)).Value;

        Assert.True(chosen.Changed);
        Assert.False(again.Changed);
        Assert.Equal(3, h.Count(EventTypes.BoardCardLinked));
        await h.Boards.CatchUp();
        var other = (await h.Cards().Link(Session(card, Second, from: null), Token)).Value;
        await h.Boards.CatchUp();
        var back = (await h.Cards().Link(Session(card, First, from: null), Token)).Value;

        Assert.True(other.Changed);
        Assert.True(back.Changed);
    }

    private static BoardCardLinking Session(BoardCardId card, string agent, string? from) => new(card, BoardCardLinkKind.Session, agent, From: from);

    private static async Task<(BoardCardsHarness H, BoardCardId Card)> TwoRunAgents()
    {
        var h = await BoardCardsHarness.Start();
        using var run = h.Boards.Slice.Callers.EnterService("workflow");
        var upsert = new BoardCardUpsert(BoardCardsHarness.Work, BoardCardIds.Linear(BoardCardsHarness.Issue, "acme")!, "Login times out", "AW-12");
        var card = (await h.Cards().Upsert(upsert, Token)).Value.Card.Id;
        await h.Boards.CatchUp();
        _ = (await h.Cards().Link(Session(card, First, "run nightly@1:1"), Token)).Value;
        _ = (await h.Cards().Link(Session(card, Second, "run nightly@1:1"), Token)).Value;
        await h.Boards.CatchUp();
        return (h, card);
    }

    [Fact]
    public async Task A_workflow_that_links_an_agent_again_picks_nothing()
    {
        var (h, card) = await TwoRunAgents();

        using var run = h.Boards.Slice.Callers.EnterService("workflow");
        var again = (await h.Cards().Link(Session(card, First, "run nightly@2:1"), Token)).Value;

        Assert.False(again.Changed);
        Assert.Equal(2, h.Count(EventTypes.BoardCardLinked));
    }
}
