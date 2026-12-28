using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A check that is asked for at the moment the 15 s timer fires: one check answers both, and a check asked for while it runs still follows.</summary>
public sealed class CheckAtTheTickTests
{
    private const int Port = 50001;

    // why: which of the two the keeper sees first is up to the thread pool, so one link alone says little
    private const int Links = 40;

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_asked_for_as_the_timer_fires_is_one_check_and_one_miss()
    {
        for (var link = 0; link < Links; link++)
        {
            var f = new LinkFixture();
            _ = await f.Connected();
            await using var closing = f.Link;
            await f.Clock.Armed();
            var calls = f.Http.Calls.Count;
            var check = f.Http.Hang(Port);

            f.Link.CheckNow();
            f.Clock.Advance(LinkRules.ProbeEvery);
            await check.Asked;
            f.Http.Up = false;   // the computer doesn't answer for that moment
            check.Silent();

            // The keeper waits again: for the next 15 s, or for its first redial when it took the link for lost.
            await LinkFixture.Eventually(() => f.Http.Calls.Count > calls);
            await f.Clock.Armed(() => f.Link.State.Phase != LinkPhase.Connected);

            // One check was asked for, and its one miss keeps the link.
            Assert.Equal(1, f.Http.Calls.Count - calls);
            Assert.Equal(LinkState.Connected(Port), f.Link.State);
            Assert.DoesNotContain(LinkPhase.Reconnecting, f.Phases);
            Assert.Equal(1, f.Transport.Opens);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_asked_for_while_that_one_check_runs_gets_its_own()
    {
        for (var link = 0; link < Links; link++)
        {
            var f = new LinkFixture();
            _ = await f.Connected();
            await using var closing = f.Link;
            await f.Clock.Armed();
            var checks = f.Http.CredentialsSeen.Count;
            var first = f.Http.Hang(Port);

            f.Link.CheckNow();
            f.Clock.Advance(LinkRules.ProbeEvery);
            await first.Asked;
            var own = f.Http.Hang(Port);
            f.Link.CheckNow();
            first.Answers();

            await own.Asked;
            own.Answers();
            await LinkFixture.Eventually(() => f.Http.CredentialsSeen.Count >= checks + 2);
            await f.Clock.Armed();

            // Two checks were asked for: no third follows.
            Assert.Equal(2, f.Http.CredentialsSeen.Count - checks);
            Assert.Equal(LinkState.Connected(Port), f.Link.State);
            Assert.Equal(1, f.Transport.Opens);
        }
    }
}
