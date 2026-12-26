using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>The other ways to an opening port (issue 6055): a return to the app, a lost link whose tries run out, and Start Sindri.</summary>
public sealed class SindriStartingPathsTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_return_that_dials_a_computer_not_yet_connected_to_waits_and_connects()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        Closed(f);

        // the app started anew: it has the credential and no link was up
        var link = new ComputerLinks(f.Rig.Ports, new LinkEnvironment(f.Rig.Observer, f.Clock, "joi-phone")).For(f.Rig.Typed).Value;
        _ = link.Resume();
        await f.Until(() => link.State.IsSindriStarting);
        (f.Machine.Listening, f.Machine.PortOpening) = (true, false);
        await f.Until(() => link.State.Phase == LinkPhase.Connected);

        _ = await link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lost_link_gives_up_on_a_port_that_stays_opening_after_its_tries()
    {
        var f = new LinkFixture(reconnectTries: 3);
        _ = await f.Connected();
        Closed(f);
        f.Transport.Drop();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal((LinkFailure.ConnectionLost, LinkFailure.SindriStarting), (f.Link.State.Failure, f.Link.State.LastTry));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Starting_sindri_on_a_port_that_opens_after_the_start_limit_still_connects()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.SindriRunning = false;
        _ = await f.Connect();
        Closed(f);

        var start = f.Link.StartSindri(LinkFixture.Ct).AsTask();
        f.Machine.SindriRunning = true;
        await f.Until(() => f.Link.State.IsSindriStarting);
        (f.Machine.Listening, f.Machine.PortOpening) = (true, false);
        await f.Until(() => start.IsCompleted);

        Assert.Equal(LinkPhase.Connected, LinkFixture.Unwrap(await start).Phase);
        _ = await f.Link.Disconnect();
    }

    private static void Closed(LinkFixture f) => (f.Machine.Listening, f.Machine.PortOpening) = (false, true);
}
