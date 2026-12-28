using Aw.Sindri.Core.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

// A text that stands in the agent's box because Sindri pressed no Enter (issue 7127): the person reads it plainly, and the card goes on.
public sealed partial class CardReplyServiceTests
{
    private const string Stands = "Your text stands in the agent's input box. Sindri did not press Enter, because it can't tell the box from a question. Open the agent's terminal and press Enter yourself.";

    [Fact]
    public async Task A_reply_without_enter_says_where_it_stands_and_the_next_one_goes()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        w.Terminal.Next = CardReplySend.NotEntered;

        var left = await w.Reply(First);
        var again = await w.Reply(First);
        w.Terminal.Next = CardReplySend.Draft;   // the text still stands there
        var early = await w.Reply(Second);
        w.Terminal.Next = CardReplySend.Sent;
        var next = await w.Reply(Third);

        Assert.Equal((Stands, Stands), (left.Error.Message, again.Error.Message));
        Assert.Contains("A draft stands in the agent's input box", early.Error.Message, StringComparison.Ordinal);
        Assert.Equal("delivered", next.Value.Outcome);
        Assert.Equal(3, w.Terminal.Sent.Count);   // the repeat typed nothing
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_message_without_enter_holds_no_card_and_the_next_one_waits_for_an_empty_box(bool reports)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        if (reports)
        {
            _ = w.Files.Reporting.Add(_launch);
            w.EndTurn();
        }

        var waker = Waker(w);
        (w.Terminal.Next, w.Terminal.EmptyBox) = (CardReplySend.NotEntered, false);

        var left = await waker.Handle(Wake(First), Token);
        var again = await waker.Handle(Wake(First), Token);
        w.Terminal.Next = CardReplySend.Sent;
        var second = await waker.Handle(Wake(Second, text: "and then this"), Token);
        for (var pass = 0; pass < CardWake.MaxTries + 2; pass++)
        {
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
            Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        }

        var before = w.Terminal.Sent.Count;
        w.Terminal.EmptyBox = true;
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal((Stands, Stands), (left.Error.Message, again.Error.Message));
        Assert.Equal(("queued", 1), (second.Value.Outcome, before));
        Assert.Equal([Line, "and then this"], w.Terminal.Sent);
        Assert.Equal(CardWakeState.Delivered, (await w.Wakes.Find(Second, Token)).Value!.State);
    }

    // why: nobody waits for the answer of a message that went in later, so the card's history says it
    [Fact]
    public async Task A_kept_message_without_enter_is_told_in_the_cards_history()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Files.Reporting.Add(_launch);
        var kept = await w.Reply(First, Line, ["queued"]);
        w.Terminal.Next = CardReplySend.NotEntered;

        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);
        var asked = await w.Reply(First, Line, ["queued"]);
        var takenBack = await w.Wakes.Cancel(First, Token);

        Assert.Equal("queued", kept.Value.Outcome);
        Assert.Equal([$"Not sent: {Line}. {Stands}"], await Said(w));
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
        Assert.True((await w.Wakes.Find(First, Token)).Value!.NotEntered);
        Assert.Equal((Stands, Stands), (asked.Error.Message, takenBack.Error.Message));
    }

    // why: a direct reply and a kept message go to one box
    [Fact]
    public async Task A_message_behind_a_reply_without_enter_uses_up_no_try()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Files.Reporting.Add(_launch);
        w.EndTurn();
        (w.Terminal.Next, w.Terminal.EmptyBox) = (CardReplySend.NotEntered, false);

        _ = await w.Reply(First);
        var waits = await Waker(w).Handle(Wake(Second, text: "and then this"), Token);

        Assert.Equal("queued", waits.Value.Outcome);
        Assert.Equal(0, (await w.Wakes.Find(Second, Token)).Value!.Tries);
        Assert.Equal([Line], w.Terminal.Sent);
    }
}
