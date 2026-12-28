using Aw.Kernel.Testing;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>One ended turn takes one message, unless that message began no turn (issue 7089).</summary>
[Lane(TestLane.Unit)]
public sealed class CardWakeTurnsTests
{
    [Fact]
    public void A_message_that_began_no_turn_does_not_hold_the_next_one_for_ever()
    {
        var clock = new FakeTimeProvider();
        var turns = new CardWakeTurns(clock);
        var launch = A.FirstLaunchId;
        var ended = clock.GetUtcNow();
        turns.Sent(launch, ended, clock.GetUtcNow());

        clock.Advance(TimeSpan.FromSeconds(29));
        var soon = turns.Due(launch, ended, clock.GetUtcNow());
        clock.Advance(TimeSpan.FromSeconds(1));

        Assert.False(soon);
        Assert.True(turns.Due(launch, ended, clock.GetUtcNow()));
    }
}
