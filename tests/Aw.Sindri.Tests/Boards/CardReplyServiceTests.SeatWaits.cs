using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What the card is told while a step waits for its agent (issue 6886).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task A_step_that_waits_is_said_and_the_reason_follows_the_real_one()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        var since = w.Slice.Clock.GetUtcNow();

        _ = await seat.Claim();
        var before = first.Taken.WaitOf(seat.Run);
        Rest(w, first, asked.Launch);
        w.Files.MarkOwnerWaiting(asked.Launch, waiting: true);
        _ = await seat.Claim();

        Assert.Equal(new BoardCardSeatWait(CardWaits.Unknown, since), before);
        Assert.Equal(CardWaits.Asking, first.Taken.WaitOf(seat.Run)?.Reason);
    }

    [Theory]
    [InlineData("passed")]
    [InlineData("released")]
    [InlineData("handsoff")]
    public async Task The_reason_goes_with_the_wait(string how)
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        _ = await seat.Claim();
        Assert.NotNull(first.Taken.WaitOf(seat.Run));

        switch (how)
        {
            case "passed": Rest(w, first, asked.Launch); Assert.Null(await seat.Claim()); break;
            case "released": seat.Seat.Release(_step); break;
            default: first.HandOff(); _ = await seat.Claim(); break;
        }

        Assert.Null(first.Taken.WaitOf(seat.Run));
    }

    [Theory]
    [InlineData(90, true)]
    [InlineData(91, false)]
    public async Task A_wait_that_nobody_asks_about_again_is_dropped(int seconds, bool said)
    {
        var (w, first, _) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        _ = await seat.Claim();

        w.Slice.Clock.Advance(TimeSpan.FromSeconds(seconds));

        Assert.Equal(said, first.Taken.WaitOf(seat.Run) is not null);
    }

    [Fact]
    public async Task Of_two_steps_the_one_that_waits_longest_is_said()
    {
        var (w, first, _) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        var other = LaunchId.From("LCH-" + new string('6', 32));
        var since = w.Slice.Clock.GetUtcNow();
        _ = await seat.Claim();
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(30));
        _ = await seat.Claim(other);
        _ = await seat.Claim();

        Assert.Equal(since, first.Taken.WaitOf(seat.Run)?.Since);
    }
}
