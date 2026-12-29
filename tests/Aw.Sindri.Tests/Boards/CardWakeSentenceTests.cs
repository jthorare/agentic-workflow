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

        Assert.Equal([new CardReplyWaiting(BoardReplyId.From(Id), CardWakeSentences.Waiting, "go on", "") { At = DateTimeOffset.UnixEpoch }], state.Waiting);
        Assert.Equal("ready", state.Availability);
    }

    [Fact]
    public void A_message_written_for_another_agent_says_so()
    {
        var state = CardWakeSentences.Add(new CardReplyState("ready"), [new CardWake(_card, Id, "h", "go on", CardWakeState.Waiting)], stranded: new HashSet<string>(StringComparer.Ordinal) { Id });

        Assert.Equal("Another agent works on this card now, so this isn't sent to it. You can take it back.", Assert.Single(state.Waiting!).Note);
    }

    [Fact]
    public void A_long_message_shows_its_first_80_characters_and_never_half_a_character()
    {
        var text = new string('a', 79) + "\U0001F600 and more";

        var state = CardWakeSentences.Add(new CardReplyState("ready"), [new CardWake(_card, Id, "h", text, CardWakeState.Waiting) { Source = "phone" }]);

        var waiting = Assert.Single(state.Waiting!);
        Assert.Equal((new string('a', 79), "phone"), (waiting.Text, waiting.From));
    }

    [Theory]
    [InlineData(CardWake.MaxTries, false, true)]
    [InlineData(CardWake.MaxTries, true, true)]    // why: written for another agent as well, and still given up
    [InlineData(CardWake.MaxTries - 1, false, false)]
    [InlineData(0, false, false)]
    public void A_row_says_when_Sindri_has_stopped_trying(int tries, bool stranded, bool givenUp)
    {
        var other = new HashSet<string>(stranded ? [Id] : [], StringComparer.Ordinal);
        var state = CardWakeSentences.Add(new CardReplyState("ready"), [new CardWake(_card, Id, "h", "go on", CardWakeState.Waiting) { Tries = tries, Source = "workflow" }], stranded: other);

        Assert.Equal(givenUp, Assert.Single(state.Waiting!).GivenUp);
    }

    [Fact]
    public void A_message_on_its_last_try_is_not_given_up()
    {
        var state = CardWakeSentences.Add(new CardReplyState("ready"), [new CardWake(_card, Id, "h", "go on", CardWakeState.Dispatched) { Tries = CardWake.MaxTries }]);

        Assert.False(Assert.Single(state.Waiting!).GivenUp);
    }

    [Fact]
    public void An_uncertain_wake_is_the_pending_reply()
    {
        var state = CardWakeSentences.Add(new CardReplyState("unavailable", Reason: "no agent"), [new CardWake(_card, Id, "h", "go on", CardWakeState.Uncertain)]);

        Assert.Equal(("uncertain", BoardReplyId.From(Id)), (state.Availability, state.PendingReplyId));
        Assert.Null(state.Waiting);
    }

    // why: what the seat says of a missing folder is true only when nothing else stops the message; the card refuses more until these are gone
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "SND-WAKE-008")]
    [InlineData(false, "SND-BOARD-003")]
    public void A_message_on_a_card_that_refuses_more_does_not_promise_that_the_agent_comes_back(bool uncertain, string? refused)
    {
        const string earlier = "22222222-2222-4222-8222-222222222222";
        const string promise = "The folder /src/app is missing, so put it back and the agent comes back by itself. Your message waits.";
        var waits = new CardWake(_card, Id, "h", "go on", CardWakeState.Waiting);
        IReadOnlyList<CardWake> open = uncertain ? [new CardWake(_card, earlier, "e", "first", CardWakeState.Uncertain), waits] : [waits];
        var before = CardWakeSentences.Add(new CardReplyState("unavailable", Reason: "no agent"), open, agentRuns: false);
        var seat = new CardAgentSeat(Generation: 0, "none", "ended", "wake", Resumable: true, Queued: 1, [new CardWaitingMessage(Id, "go on", "owner", DateTimeOffset.UnixEpoch) { Note = promise }], refused is null ? null : new CardSeatRefusal(refused, "Refused.", "Do this."));

        var state = CardWakeSentences.WithReasons(before, seat);

        Assert.Equal("Waiting, no agent runs. You can take the message back.", Assert.Single(state.Waiting!).Note);   // why: one message waits
    }

    [Fact]
    public void An_empty_queue_changes_nothing()
    {
        var before = new CardReplyState("ready", "terminal", "token");

        Assert.Equal(before, CardWakeSentences.Add(before, []));
    }
}
