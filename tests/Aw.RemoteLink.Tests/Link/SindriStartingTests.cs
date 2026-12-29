using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>Right after Sindri starts its remote port is still opening (issue 6055): the link waits 10 seconds and tries again by itself.</summary>
public sealed class SindriStartingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_to_an_opening_port_waits_ten_seconds_and_connects_without_a_tap()
    {
        var (f, connecting) = await Waiting(LinkFixture.Ct);
        Assert.Equal((LinkPhase.CheckingSindri, 0), (f.Link.State.Phase, f.Transport.ForwardsOpened));

        f.Clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(1, Reads(f));
        Open(f);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        await f.Until(() => connecting.IsCompleted);

        Assert.Equal((LinkPhase.Connected, 2), (LinkFixture.Unwrap(await connecting).Phase, Reads(f)));
        _ = await f.Link.Disconnect();
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_disconnect_or_a_cancel_ends_the_tries(bool disconnect)
    {
        using var cancel = new CancellationTokenSource();
        var (f, connecting) = await Waiting(cancel.Token);

        if (disconnect)
        {
            _ = await f.Link.Disconnect();
        }
        else
        {
            await cancel.CancelAsync();
        }

        Assert.Equal(LinkPhase.Idle, LinkFixture.Unwrap(await connecting).Phase);
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal((1, 0), (Reads(f), f.Clock.Waits));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_is_dialled_while_the_app_is_off_the_screen()
    {
        var (f, connecting) = await Waiting(LinkFixture.Ct);

        _ = f.Link.Suspend();
        await f.Clock.Step(LinkRules.StartingRetry);
        await f.Clock.Step(LinkRules.StartingRetry);
        await f.Clock.Armed();
        Assert.Equal(1, Reads(f));

        Open(f);
        _ = f.Link.Resume();
        await f.Until(() => connecting.IsCompleted);
        Assert.Equal(LinkPhase.Connected, (await connecting).Value.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_port_that_is_closed_for_a_reason_ends_at_once_and_is_not_called_starting()
    {
        var f = new LinkFixture();
        await f.Known();
        (f.Machine.Listening, f.Machine.ClosedReason) = (false, "port 7411 is taken");

        var state = await f.Connect();

        Assert.Equal((LinkFailure.PortClosed, false), (state.Failure, state.IsSindriStarting));
        Assert.Contains("port 7411 is taken", state.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain(LinkState.WaitingForSindri, f.Rig.Observer.States);
        Assert.Equal(1, Reads(f));
    }

    // why: 'sindri remote pair' says SND-REMOTE-004 for a port that is off and for one that is closed; only 'status' tells them apart
    [Fact, Trait("Lane", "unit")]
    public async Task A_pair_command_that_finds_the_port_closed_ends_with_PortClosed()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.PairFindsPortClosed = true;

        var state = await f.Connect();

        Assert.Equal(LinkFailure.PortClosed, state.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pair_refused_because_the_port_opens_is_tried_again_and_not_read_as_off()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Machine.PairFindsPortOpening = true;

        var connecting = f.Link.Connect(LinkFixture.Ct).AsTask();
        await LinkFixture.Eventually(() => f.Link.State.IsSindriStarting);
        f.Machine.PairFindsPortOpening = false;
        await f.Until(() => connecting.IsCompleted);

        Assert.Equal((LinkPhase.Connected, 1), ((await connecting).Value.Phase, f.Machine.PairsMinted));
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_port_that_stays_opening_ends_after_the_tries_as_still_starting()
    {
        var f = new LinkFixture(reconnectTries: 3);
        await f.Known();
        Closed(f);

        var connecting = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Until(() => connecting.IsCompleted);

        Assert.Equal((LinkFailure.SindriStarting, 3), ((await connecting).Value.Failure, Reads(f)));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lost_link_that_meets_an_opening_port_tries_again_after_ten_seconds()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        Closed(f);
        f.Transport.Drop();
        await f.Until(() => f.Link.State.LastTry == LinkFailure.SindriStarting);
        var reads = Reads(f);

        await f.Clock.Armed();
        f.Clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal((reads, LinkPhase.Reconnecting), (Reads(f), f.Link.State.Phase));
        Open(f);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(reads + 1, Reads(f));
        _ = await f.Link.Disconnect();
    }

    private static async Task<(LinkFixture Fixture, Task<Result<LinkState>> Connecting)> Waiting(CancellationToken cancellationToken)
    {
        var f = new LinkFixture();
        await f.Known();
        Closed(f);
        var connecting = f.Link.Connect(cancellationToken).AsTask();
        await f.Clock.Armed(() => connecting.IsCompleted);
        Assert.True(f.Link.State.IsSindriStarting, f.Link.State.ToString());
        return (f, connecting);
    }

    private static void Closed(LinkFixture f) => (f.Machine.Listening, f.Machine.PortOpening) = (false, true);

    private static void Open(LinkFixture f) => (f.Machine.Listening, f.Machine.PortOpening) = (true, false);

    private static int Reads(LinkFixture f) => f.Transport.Commands.Count(static c => string.Equals(c, SindriCommands.Status, StringComparison.Ordinal));
}
