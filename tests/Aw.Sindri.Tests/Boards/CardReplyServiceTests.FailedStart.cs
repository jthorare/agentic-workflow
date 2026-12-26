using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A start that failed: the card's seat says why, and a press still works.</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("", "Press Start to try again.")]
    [InlineData(Typed, "Your message is kept. Press Start to try again.")]
    public async Task A_failed_start_is_said_on_a_seat_that_still_takes_a_wake(string text, string fix)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: text), Token);
        first.Views.Launches.Add(TimedOut(Assert.Single(await Requests(w))));

        var seat = (await first.Seat()).Value!;

        Assert.Equal(("none", "wake"), (seat.State, seat.Route));
        Assert.Equal((SindriErrors.LaunchTimedOut.Code, "The agent didn't start in time.", fix), (seat.Refusal?.Code, seat.Refusal?.Detail, seat.Refusal?.Fix));
    }

    [Fact]
    public async Task A_start_that_failed_for_another_cause_says_only_that_it_did_not_start()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        first.Views.Launches.Add(TimedOut(Assert.Single(await Requests(w))) with { Message = "tmux is not installed" });

        var seat = (await first.Seat()).Value!;

        Assert.Equal("The agent didn't start.", seat.Refusal?.Detail);
    }

    [Fact]
    public async Task The_reason_goes_with_the_next_start_that_works()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: string.Empty), Token);
        first.Views.Launches.Add(TimedOut(Assert.Single(await Requests(w))));
        _ = await first.Waker().Handle(Wake(Second, text: string.Empty), Token);
        var asked = (await Requests(w))[1];
        first.Views.Launches.Add(Running(asked) with { Sequence = 9 });

        var seat = (await first.Seat()).Value!;

        Assert.Null(seat.Refusal);
    }

    [Fact]
    public async Task A_second_press_near_the_end_of_a_long_start_starts_no_second_agent()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = (await Never.Start(w)).Waker();
        var one = await waker.Handle(Wake(First, text: string.Empty), Token);
        w.Slice.Clock.Advance(LaunchRules.Deadline - TimeSpan.FromSeconds(1));

        var two = await waker.Handle(Wake(Second, text: string.Empty), Token);

        _ = Assert.Single(await Requests(w));
        Assert.Equal(one.Value.Launch, two.Value.Launch);
    }

    private static LaunchRow TimedOut(ItemOpenRequested asked) =>
        Failed(asked) with { Code = SindriErrors.LaunchTimedOut.Code, Message = "tmux did not start the session within 15 s", Sequence = 5 };
}
