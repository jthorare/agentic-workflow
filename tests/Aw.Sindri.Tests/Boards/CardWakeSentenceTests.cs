using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What a card's read says about its queue (issue 6030, #6386).</summary>
[Lane(TestLane.Unit)]
public sealed class CardWakeSentenceTests
{
    private const string Id = "11111111-1111-4111-8111-111111111111";

    private static readonly BoardCardId _card = BoardCardId.From("crd-1");

    [Fact]
    public void A_waiting_message_is_named_with_its_sentence()
    {
        var state = CardWakeSentences.Add(new CardReplyState("ready"), [new CardWake(_card, Id, "h", "go on", CardWakeState.Waiting)]);

        Assert.Equal([new CardReplyWaiting(BoardReplyId.From(Id), CardWakeSentences.Waiting)], state.Waiting);
        Assert.Equal("ready", state.Availability);
    }

    [Fact]
    public void An_uncertain_wake_is_the_pending_reply()
    {
        var state = CardWakeSentences.Add(new CardReplyState("unavailable", Reason: "no agent"), [new CardWake(_card, Id, "h", "go on", CardWakeState.Uncertain)]);

        Assert.Equal(("uncertain", BoardReplyId.From(Id)), (state.Availability, state.PendingReplyId));
        Assert.Null(state.Waiting);
    }

    [Fact]
    public void An_empty_queue_changes_nothing()
    {
        var before = new CardReplyState("ready", "terminal", "token");

        Assert.Equal(before, CardWakeSentences.Add(before, []));
    }
}
