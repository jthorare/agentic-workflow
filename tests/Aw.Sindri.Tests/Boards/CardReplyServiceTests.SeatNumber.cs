using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The seat's number (issue 6030, seams 1 and 2): 0 for a card that never had an agent, one more with each new session, and a wake that says which number
/// its sender saw reaches no other agent.
/// </summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task A_phones_wake_with_the_seat_it_saw_reaches_the_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        _ = w.Files.Reporting.Add(_launch);
        w.EndTurn();
        var seen = (await Seat(w)).Value.Generation;

        var sent = await Waker(w).Handle(Wake(First) with { ExpectSeat = seen }, Token);

        Assert.True(seen > 0, "a card with an agent has a number above 0");
        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.ToString() : null);
        Assert.Equal(("delivered", seen), (sent.Value.Outcome, sent.Value.Generation));
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_wake_that_saw_the_card_before_its_newest_agent_is_refused_with_the_new_number()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        _ = w.Views.Unborn.Add(_runLaunch);
        var seen = (await Seat(w)).Value.Generation;
        w.Views.Unborn.Clear();

        var refused = await Waker(w).Handle(Wake(First) with { ExpectSeat = seen }, Token);

        Assert.Equal((1L, "SND-WAKE-004"), (seen, refused.Error.Code));
        var members = refused.Error.Extensions?.ToDictionary(static m => m.Key, static m => m.Value.ToString(), StringComparer.Ordinal);
        Assert.Equal(("2", "False"), (members?.GetValueOrDefault("generation"), members?.GetValueOrDefault("kept")));
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_waiting_wake_is_not_typed_into_the_agent_that_replaced_the_one_its_sender_saw()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        _ = w.Files.Reporting.Add(_launch);
        var seen = (await Seat(w)).Value.Generation;
        var queued = await Waker(w).Handle(Wake(First) with { ExpectSeat = seen }, Token);
        _ = w.Views.Ended.Add(_launch);

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", queued.Value.Outcome);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_waiting_wake_reaches_the_resumed_conversation_of_the_agent_its_sender_saw()
    {
        var w = await World.Start(_home.Path, session: "claude-code/talk-1");
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        w.Views.Session = SessionId.From("talk-1");
        _ = w.Views.Unborn.Add(_runLaunch);
        _ = w.Files.Reporting.Add(_launch);
        var seen = (await Seat(w, session: "claude-code/talk-1")).Value.Generation;
        var queued = await Waker(w, session: "claude-code/talk-1").Handle(Wake(First) with { ExpectSeat = seen }, Token);
        _ = w.Views.Ended.Add(_launch);
        w.Views.Unborn.Clear();

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", queued.Value.Outcome);
        Assert.Equal([Line], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_resumed_conversation_raises_the_number_and_it_is_the_same_when_read_again()
    {
        var w = await World.Start(_home.Path, session: "claude-code/talk-1");
        w.Views.Session = SessionId.From("talk-1");
        _ = w.Views.Unborn.Add(_runLaunch);
        var first = (await Seat(w, session: "claude-code/talk-1")).Value.Generation;
        w.Views.Unborn.Clear();
        _ = w.Views.Ended.Add(_launch);

        var resumed = (await Seat(w, session: "claude-code/talk-1")).Value.Generation;
        var again = (await Seat(w, session: "claude-code/talk-1")).Value.Generation;

        Assert.Equal((1L, 2L, 2L), (first, resumed, again));
    }

    [Fact]
    public async Task A_seat_number_from_a_sender_that_is_no_person_is_not_built_yet()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("mate"));

        var refused = await Waker(w).Handle(Wake(First, "mate") with { ExpectSeat = 2 }, Token);

        Assert.Equal("SND-WAKE-099", refused.Error.Code);
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
    }
}
