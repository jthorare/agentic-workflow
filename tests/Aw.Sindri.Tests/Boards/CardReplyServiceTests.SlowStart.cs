using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A first start that ran out of time: its message goes into the next start, which Sindri asks for itself, a few times at most.</summary>
public sealed partial class CardReplyServiceTests
{
    [Theory]
    [InlineData("SND-LAUNCH-007", "The launch did not start within 120 s")]
    [InlineData("SND-LAUNCH-009", "the launcher did not answer within its limit")]
    public async Task A_message_whose_start_ran_out_of_time_starts_the_agent_again(string code, string message)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, "mate", Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Late(asked, code, message));

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        var requests = await Requests(w);
        Assert.Equal(2, requests.Count);
        Assert.NotEqual(asked.Launch, requests[1].Launch);
        Assert.Equal([First], requests[1].Carries);
        Assert.Equal((asked.Target, asked.Item, asked.Model, asked.Effort), (requests[1].Target, requests[1].Item, requests[1].Model, requests[1].Effort));
        Assert.Equal("starting", (await first.Seat()).Value.State);

        first.Views.Launches.Add(Running(requests[1]));
        w.Files.Start(requests[1].Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal(2, (await Requests(w)).Count);
    }

    [Fact]
    public async Task After_three_starts_that_ran_out_of_time_the_card_says_so_and_waits_for_a_person()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, "mate", Typed), Token);

        for (var pass = 1; pass <= 5; pass++)
        {
            var newest = (await Requests(w))[^1];
            if (first.Views.Launches.TrueForAll(l => l.Id != newest.Launch))
            {
                first.Views.Launches.Add(Late(newest, SindriErrors.LaunchTimedOut.Code, "the launcher did not answer within its limit") with { RequestedAt = w.Slice.Clock.GetUtcNow() });
            }

            w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        }

        Assert.Equal(3, (await Requests(w)).Count);
        var seat = (await first.Seat()).Value;
        Assert.Equal(("none", "The agent didn't start in time.", "Your message is kept. Press Start to try again."), (seat.State, seat.LastFailure?.Detail, seat.LastFailure?.Fix));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    // why: the next start would end the same way
    [Theory]
    [InlineData("SND-LAUNCH-003", "claude is not installed")]
    [InlineData("SND-LAUNCH-009", "tmux is not installed")]
    public async Task A_start_that_failed_for_a_cause_that_stays_is_not_asked_again(string code, string message)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, "mate", Typed), Token);
        first.Views.Launches.Add(Late(Assert.Single(await Requests(w)), code, message));

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        _ = Assert.Single(await Requests(w));
    }

    [Theory]
    [InlineData("The launch did not start within 120 s (fix: open the item again)", "The agent didn't start in time.")]
    [InlineData("The launch waited 5 min while other agents started (fix: open the item again)", "Too many other agents were starting.")]
    public async Task A_start_that_ran_out_of_time_is_not_called_a_stop_of_Sindri(string message, string detail)
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var (first, asked) = await OneStart(w);
        first.Views.Launches.Add(Late(asked, SindriErrors.LaunchInterrupted.Code, message));

        Assert.Equal(detail, (await first.Seat()).Value.LastFailure?.Detail);
    }

    private static LaunchRow Late(ItemOpenRequested asked, string code, string message) => Failed(asked) with { Code = code, Message = message, Sequence = 5 };
}
