using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>A tunnel that drops comes back by itself, and a stop leaves nothing running.</summary>
public sealed class HostReconnectTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_dropped_ssh_is_made_again_without_pairing_and_the_report_says_why()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();

        f.Ssh.Drop("connection reset by peer");
        await f.Until(() => f.Reports(TunnelPhase.Connected) == 2 && f.Store.Published(HostConnectFixture.HostName) is not null);

        var lost = f.Watcher.Told.First(static t => t.Phase == TunnelPhase.Reconnecting);
        Assert.Equal((null, "SND-REMOTE-017"), (lost.LocalPort, lost.Code));
        Assert.Contains("connection reset by peer", lost.Reason, StringComparison.Ordinal);
        Assert.Equal(f.Watcher.Told[^1].LocalPort, f.Store.Published(HostConnectFixture.HostName)!.Url.Port);
        _ = Assert.Single(f.Http.CodesSeen);
        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_missed_answer_keeps_the_tunnel()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();
        var asked = f.Http.Calls.Count;

        f.Http.Up = false;
        await f.Until(() => f.Http.Calls.Count > asked);
        f.Http.Up = true;
        var checks = f.Http.CredentialsSeen.Count;
        await f.Until(() => f.Http.CredentialsSeen.Count > checks + 1);

        Assert.Equal((1, 0), (f.Ssh.SessionsOpened, f.Reports(TunnelPhase.Reconnecting)));
        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_missed_answers_in_a_row_end_that_ssh_and_start_another()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();

        f.Http.Up = false;
        await f.Until(() => f.Reports(TunnelPhase.Reconnecting) > 0);
        f.Http.Up = true;
        await f.Until(() => f.Reports(TunnelPhase.Connected) == 2);

        Assert.True(f.Ssh.SessionsDisposed > 0);
        _ = await f.End(run);
        Assert.Equal(f.Ssh.SessionsOpened, f.Ssh.SessionsDisposed);
    }

    // Only a good probe starts the wait over. A host that takes the login and drops it at once must not be dialed every second.
    [Fact, Trait("Lane", "unit")]
    public async Task A_tunnel_that_drops_before_its_first_probe_waits_longer_each_time()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();

        foreach (var wait in new[] { 1, 2, 4, 8 })
        {
            var (drops, connects, dials) = (f.Reports(TunnelPhase.Reconnecting), f.Reports(TunnelPhase.Connected), f.Ssh.SessionsOpened);
            f.Ssh.Drop();
            await HostConnectFixture.Seen(() => f.Reports(TunnelPhase.Reconnecting) > drops);
            await f.Clock.Step(TimeSpan.FromSeconds(wait - 0.5));
            await Task.Delay(50, TestContext.Current.CancellationToken);
            Assert.Equal(dials, f.Ssh.SessionsOpened);

            await f.Clock.Step(TimeSpan.FromSeconds(0.5));
            await HostConnectFixture.Seen(() => f.Reports(TunnelPhase.Connected) > connects);
        }

        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task While_the_tunnel_is_down_its_control_record_is_gone()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();
        f.Machine.Reachable = false;

        f.Ssh.Drop();
        await f.Until(() => f.Reports(TunnelPhase.Reconnecting) > 0);

        Assert.Null(f.Store.Published(HostConnectFixture.HostName));
        _ = await f.End(run);
    }

    // The library gives a phone 20 tries. A laptop that slept through a weekend must still come back.
    [Fact, Trait("Lane", "unit")]
    public async Task An_unreachable_host_is_tried_for_as_long_as_the_person_lets_it()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();
        f.Machine.Reachable = false;
        f.Ssh.Drop();

        await f.Until(() => f.Ssh.Opens > 30);
        Assert.False(run.IsCompleted);
        f.Machine.Reachable = true;
        await f.Until(() => f.Reports(TunnelPhase.Connected) == 2);

        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sindri_that_restarted_behind_the_tunnel_gets_its_new_pid_and_epoch_published()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();
        var first = f.Store.Published(HostConnectFixture.HostName)!;

        f.Http.Epoch = first.Epoch + 1;
        f.Http.Pid = first.Pid + 7;
        await f.Until(() => f.Store.Published(HostConnectFixture.HostName)?.Epoch == first.Epoch + 1);

        Assert.Equal(first with { Pid = first.Pid + 7, Epoch = first.Epoch + 1 }, f.Store.Published(HostConnectFixture.HostName));
        Assert.Equal(1, f.Reports(TunnelPhase.Connected));
        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_while_connected_closes_the_ssh_and_takes_the_record_away()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();

        var done = await f.End(run);

        Assert.Equal((TunnelPhase.Disconnected, null), (done.Phase, done.Code));
        Assert.Equal((f.Ssh.SessionsOpened, f.Ssh.ForwardsOpened), (f.Ssh.SessionsDisposed, f.Ssh.ForwardsDisposed));
        Assert.Null(f.Store.Published(HostConnectFixture.HostName));
        Assert.Equal((TunnelPhase.Disconnected, null), (f.Entry.Phase, f.Entry.Keeper));
        Assert.Equal(TunnelPhase.Disconnected, f.Watcher.Phases[^1]);
        using var free = f.Store.Hold(HostConnectFixture.Parsed(HostConnectFixture.HostName)).Value;
        Assert.NotNull(free);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_between_two_tries_starts_no_new_ssh()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();
        f.Machine.Reachable = false;
        f.Ssh.Drop();
        await f.Until(() => f.Ssh.Opens > 3);

        var done = await f.End(run);
        var opens = f.Ssh.Opens;
        f.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(TunnelPhase.Disconnected, done.Phase);
        Assert.Equal(opens, f.Ssh.Opens);
    }
}
