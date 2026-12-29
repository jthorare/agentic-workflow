using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The seat's number (issue 6030, seams 1 and 2): 0 for a card that never had an agent, higher after each change of who can sit there, and a wake that says
/// which number its sender saw reaches no other agent.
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

        Assert.Equal("SND-WAKE-004", refused.Error.Code);
        var members = refused.Error.Extensions?.ToDictionary(static m => m.Key, static m => m.Value.ToString(), StringComparer.Ordinal);
        Assert.True(long.Parse(members!["generation"], System.Globalization.CultureInfo.InvariantCulture) > seen, "the refusal holds the new number");
        Assert.Equal("False", members["kept"]);
        Assert.Null((await w.Wakes.Find(First, Token)).Value);
        Assert.Empty(w.Terminal.Sent);
    }

    [Fact]
    public async Task A_waiting_wake_goes_to_the_cards_next_agent_once_the_one_its_sender_saw_is_over()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        _ = w.Files.Reporting.Add(_launch);
        var seen = (await Seat(w)).Value.Generation;
        var queued = await Waker(w).Handle(Wake(First) with { ExpectSeat = seen }, Token);
        _ = w.Views.Ended.Add(_launch);

        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", queued.Value.Outcome);
        Assert.Equal([Line], w.Terminal.Sent);   // the number guards the call; a kept message follows the card's next agent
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

        Assert.True(resumed > first, "a resumed conversation is a change of the seat");
        Assert.Equal(resumed, again);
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

    // one agent ends and the next one is there, between any two reads of the launches: the number must never be newer than the agent beside it
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task A_seat_read_while_the_agent_is_replaced_never_gives_the_old_agent_the_new_number(int after)
    {
        var w = await World.Start(_home.Path);
        _ = w.Views.Unborn.Add(_runLaunch);
        var before = (await Seat(w)).Value.Generation;
        ReplacedAfter(w, after);

        var seat = (await Seat(w)).Value;

        Assert.True(seat.Generation == before || (seat.Launch is not null && !string.Equals(seat.Launch, _launch.Value, StringComparison.Ordinal)), "the old agent has the new number: " + seat.Launch);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    [InlineData(true, 4)]
    [InlineData(true, 5)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(false, 3)]
    [InlineData(false, 4)]
    [InlineData(false, 5)]
    public async Task A_wake_while_the_agent_is_replaced_is_never_kept_for_the_agent_its_sender_did_not_see(bool takesALine, int after)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        _ = w.Files.Reporting.Add(_launch);
        _ = w.Files.Reporting.Add(_runLaunch);   // it stays in its turn, so the delivery moves no kept message on to it
        _ = w.Views.Unborn.Add(_runLaunch);
        var seen = (await Seat(w)).Value.Generation;
        ReplacedAfter(w, after);
        var waker = takesALine ? Waker(w) : DeafWaker(w);

        _ = await waker.Handle(Wake(First) with { ExpectSeat = seen }, Token);

        var kept = (await w.Wakes.Find(First, Token)).Value;
        Assert.True(kept is null || string.Equals(kept.Launch, _launch.Value, StringComparison.Ordinal), "the message is kept for " + kept?.Launch);
    }

    // both agents run; the one in the seat ends, the other takes it, and no session is new
    [Fact]
    public async Task A_seat_that_passes_to_an_older_running_agent_gets_a_new_number_and_refuses_the_old_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));
        var first = (await Seat(w)).Value;

        _ = w.Views.Ended.Add(LaunchId.From(first.Launch!));
        var then = (await Seat(w)).Value;
        var refused = await Waker(w).Handle(Wake(First) with { ExpectSeat = first.Generation }, Token);

        Assert.NotEqual(first.Launch, then.Launch, StringComparer.Ordinal);
        Assert.True(then.Generation > first.Generation, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"the number stayed at {then.Generation}"));
        Assert.Equal("SND-WAKE-004", refused.Error.Code);
        Assert.Empty(w.Terminal.Sent);
    }

    // the card has one agent; after that many reads of the launches it has ended and a second one runs
    private static void ReplacedAfter(World w, int reads)
    {
        void Replace()
        {
            _ = w.Views.Ended.Add(_launch);
            w.Views.Unborn.Clear();
        }

        w.Views.Change = (reads, Replace);
    }
}
