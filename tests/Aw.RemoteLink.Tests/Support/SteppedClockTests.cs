using Aw.Kernel.Testing;

namespace Aw.RemoteLink.Tests.Support;

public sealed class SteppedClockTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_step_ends_without_advancing_when_the_loop_finishes_instead_of_waiting_again()
    {
        var f = new LinkFixture();
        var checks = 0;

        // Nothing is armed, and the condition turns true only after the step has started to wait.
        await f.Clock.Step(TimeSpan.FromSeconds(1), () => ++checks > 1);

        Assert.Equal(KnownInstants.Epoch, f.Clock.GetUtcNow());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Until_ends_when_the_link_finishes_between_its_look_and_its_step()
    {
        var f = new LinkFixture();
        var checks = 0;

        // The third look ends the wait and the fourth still says "not yet", so Until steps; by then the loop is over (the sixth look on).
        await f.Until(() => ++checks is 3 or >= 6);

        Assert.Equal(KnownInstants.Epoch, f.Clock.GetUtcNow());
    }
}
