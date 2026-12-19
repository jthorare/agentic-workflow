using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class ConcurrencyTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_second_connect_while_the_first_runs_is_refused_as_busy()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Gate.PauseAt(FakeStep.Open);
        var first = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Rig.Gate.Reached(FakeStep.Open);

        var second = await f.Link.Connect(LinkFixture.Ct);

        Assert.True(second.IsError);
        Assert.Equal(RemoteLinkErrors.Busy.Code, second.Error.Code);
        f.Rig.Gate.Release(FakeStep.Open);
        _ = await first;
        _ = await f.Link.Disconnect(LinkFixture.Ct);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_while_connected_returns_the_current_state_and_opens_nothing()
    {
        var f = new LinkFixture();
        var connected = await f.Connected();

        var again = await f.Connect();

        Assert.Equal(connected, again);
        Assert.Equal(1, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect(LinkFixture.Ct);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(FakeStep.Open)]
    [InlineData(FakeStep.Run)]
    [InlineData(FakeStep.Forward)]
    [InlineData(FakeStep.HttpReached)]
    [InlineData(FakeStep.HttpPair)]
    public async Task Disconnect_at_any_wait_of_a_connect_ends_idle_with_nothing_left_undisposed(FakeStep step)
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Gate.PauseAt(step);
        var connecting = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Rig.Gate.Reached(step);

        var closed = LinkFixture.Unwrap(await f.Link.Disconnect(LinkFixture.Ct));
        var ended = await connecting;

        Assert.Equal(LinkPhase.Idle, closed.Phase);
        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.True(ended.IsSuccess);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
        Assert.Equal(f.Transport.ForwardsOpened, f.Transport.ForwardsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Disconnect_during_the_credential_check_ends_idle_with_nothing_left_undisposed()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect(LinkFixture.Ct);
        f.Rig.Gate.PauseAt(FakeStep.HttpCheck);
        var connecting = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Rig.Gate.Reached(FakeStep.HttpCheck);

        _ = await f.Link.Disconnect(LinkFixture.Ct);
        _ = await connecting;

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
        Assert.Equal(f.Transport.ForwardsOpened, f.Transport.ForwardsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Disconnect_while_reconnecting_ends_idle_and_stops_trying()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting);

        _ = await f.Link.Disconnect(LinkFixture.Ct);
        var opens = f.Transport.Opens;
        await f.Clock.Step(TimeSpan.FromMinutes(1));

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(opens, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Cancelling_the_callers_token_during_a_connect_ends_idle_and_disposes_everything()
    {
        var f = new LinkFixture();
        await f.Known();
        using var cts = new CancellationTokenSource();
        f.Rig.Gate.PauseAt(FakeStep.Forward);
        var connecting = f.Link.Connect(cts.Token).AsTask();
        await f.Rig.Gate.Reached(FakeStep.Forward);

        await cts.CancelAsync();
        _ = await connecting;

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_link_of_one_computer_does_not_disturb_the_link_of_another()
    {
        var f = new LinkFixture();
        var other = f.Rig.Links.For(A.Computer().WithId("desk").WithHost("desk.local").Build()).Value;
        await f.Known();

        _ = await f.Connect();
        var state = await other.Connect(LinkFixture.Ct);

        Assert.Equal(LinkPhase.Connected, f.Link.State.Phase);
        Assert.NotEqual(LinkPhase.Connected, state.Value.Phase);
        _ = await f.Link.Disconnect(LinkFixture.Ct);
        _ = await other.Disconnect(LinkFixture.Ct);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Disconnect_with_a_cancelled_token_still_ends_the_link_before_it_says_idle()
    {
        var f = new LinkFixture();
        _ = await f.Connected();

        _ = await f.Link.Disconnect(new CancellationToken(canceled: true));

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
        Assert.Equal(f.Transport.ForwardsOpened, f.Transport.ForwardsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_link_that_drops_before_the_connect_returns_is_told_as_connected_then_reconnecting()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Gate.PauseAt(FakeStep.HttpCheck);
        var connecting = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Rig.Gate.Reached(FakeStep.HttpCheck);
        f.Transport.Drop();
        f.Machine.Reachable = false;

        f.Rig.Gate.Release(FakeStep.HttpCheck);
        _ = await connecting;
        await f.UntilPhase(LinkPhase.Reconnecting);

        var connected = f.Phases.ToList().LastIndexOf(LinkPhase.Connected);
        Assert.True(connected < f.Phases.ToList().IndexOf(LinkPhase.Reconnecting), string.Join(", ", f.Phases));
        _ = await f.Link.Disconnect(LinkFixture.Ct);
    }
}
