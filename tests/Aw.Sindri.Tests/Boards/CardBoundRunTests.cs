using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which card a run is bound to (boards spec REQ-9): the 'cardId' of its trigger's payload, as the board templates read it, and nothing else.</summary>
public sealed class CardBoundRunTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_trigger_names_the_card_of_its_payload()
    {
        Assert.Equal(BoardCardId.From("crd_0123"), CardBoundRun.CardOf("""{"kind":"manual","payload":{"cardId":"crd_0123","version":4},"by":"owner"}"""));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""["cardId"]""")]
    [InlineData("""{"kind":"manual"}""")]
    [InlineData("""{"kind":"manual","payload":null}""")]
    [InlineData("""{"kind":"manual","payload":{"repo":"api"}}""")]
    [InlineData("""{"kind":"manual","payload":{"cardId":7}}""")]
    [InlineData("""{"kind":"manual","payload":{"cardId":"not a card id"}}""")]
    [InlineData("""{"kind":"manual","cardId":"crd_0123"}""")]
    public void A_trigger_with_no_card_in_its_payload_names_none(string? trigger)
    {
        Assert.Null(CardBoundRun.CardOf(trigger));
    }
}
