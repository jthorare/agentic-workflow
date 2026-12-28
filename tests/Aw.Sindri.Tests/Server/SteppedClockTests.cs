using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Server;

public sealed class SteppedClockTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_step_ends_without_advancing_when_the_loop_finishes_instead_of_waiting_again()
    {
        var clock = new SteppedClock(new FakeTimeProvider(KnownInstants.Epoch));
        var checks = 0;

        // Nothing is armed, and the condition turns true only after the step has started to wait.
        await clock.Step(TimeSpan.FromSeconds(1), () => ++checks > 1);

        Assert.Equal(KnownInstants.Epoch, clock.GetUtcNow());
    }
}
