using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Testing.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>The keeper after its first connect: a drop, a sleep, a revoke, a stop, and the ssh a killed keeper left (tunnel design 7 and 8).</summary>
public sealed class KeeperReconnectTests
{
    private readonly KeeperFixture _f = new();

    [Fact, Trait("Lane", "unit")]
    public async Task A_killed_ssh_is_made_again_on_the_same_local_port_without_pairing_again()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        _f.Shell.Opened[0].Exit("client_loop: send disconnect: Broken pipe");
        await _f.UntilPhase(TunnelPhase.Connected, times: 2);

        Assert.Equal([TunnelPhase.Connecting, TunnelPhase.Connected, TunnelPhase.Reconnecting, TunnelPhase.Connected], _f.Watcher.Phases);
        Assert.Equal(SindriErrors.SshUnreachable.Code, _f.Watcher.Told[2].Code);
        Assert.Contains("Broken pipe", _f.Watcher.Told[2].Reason, StringComparison.Ordinal);
        Assert.Equal([50001, 50001], _f.Shell.Forwards.Select(static p => p.Local));
        Assert.Equal(1, _f.Shell.PairCalls);
        Assert.NotEqual(_f.Shell.Opened[0].Mark, _f.Entry().Ssh);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task While_the_tunnel_is_down_its_control_record_is_gone()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        _f.Shell.State = SindriErrors.SshUnreachable.With("ssh couldn't reach host-a");

        _f.Shell.Opened[0].Exit("Connection to host-a closed by remote host.");
        await _f.UntilPhase(TunnelPhase.Reconnecting, times: 3);

        Assert.Null(_f.Store.Published(KeeperFixture.Host));
        Assert.Single(_f.Shell.Opened);
        Assert.Equal(TunnelPhase.Reconnecting, _f.Entry().Phase);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_wait_between_tries_grows_from_one_second_to_fifteen_and_starts_over_after_a_connect()
    {
        Assert.Equal([1, 2, 4, 8, 15, 15], Enumerable.Range(1, 6).Select(static n => (int)TunnelRules.Backoff(n).TotalSeconds));

        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        _f.Shell.State = SindriErrors.SshUnreachable.With("ssh couldn't reach host-a");
        _f.Shell.Opened[0].Exit();
        await _f.UntilPhase(TunnelPhase.Reconnecting, times: 3);
        var triesWhileDown = _f.Shell.StatusCalls;

        _f.Shell.State = new HostRemoteState(Enabled: true, Running: true, Listening: true, RemotePort: 7411, Install: FakeTunnelLink.Install);
        await _f.UntilPhase(TunnelPhase.Connected, times: 2);
        _f.Shell.Opened[^1].Exit();
        await _f.UntilPhase(TunnelPhase.Connected, times: 3);

        Assert.True(triesWhileDown >= 3);
        Assert.Equal(3, _f.Shell.Opened.Count);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tunnel_that_stops_answering_twice_in_a_row_has_its_ssh_ended_and_is_made_again()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        _f.Link.Up = false;   // the laptop slept: ssh is still there, nothing comes back
        await _f.UntilPhase(TunnelPhase.Reconnecting);
        Assert.True(_f.Shell.Opened[0].Disposed);
        Assert.Equal(SindriErrors.TunnelFailed.Code, _f.Watcher.Told[^1].Code);

        _f.Link.Up = true;
        await _f.UntilPhase(TunnelPhase.Connected, times: 2);
        Assert.Equal(2, _f.Shell.Opened.Count);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_missed_probe_does_not_drop_a_working_tunnel()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        var before = _f.Link.Reaches;

        _f.Link.Up = false;
        await _f.Until(() => _f.Link.Reaches > before);
        _f.Link.Up = true;
        await _f.Until(() => _f.Link.Reaches > before + 2);

        Assert.Equal([TunnelPhase.Connecting, TunnelPhase.Connected], _f.Watcher.Phases);
        Assert.False(_f.Shell.Opened[0].Disposed);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_revoked_device_says_so_ends_its_ssh_and_never_starts_another()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        _f.Link.Revoked = true;
        await _f.Until(() => run.IsCompleted);

        var ended = (await run).Value;
        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.DeviceRevoked.Code), (ended.Phase, ended.Code));
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
        Assert.Equal(1, _f.Shell.PairCalls);
        Assert.Null(_f.Store.Published(KeeperFixture.Host));
        Assert.Equal((TunnelPhase.NeedsYou, (ProcessMark?)null, (ProcessMark?)null), (_f.Entry().Phase, _f.Entry().Keeper, _f.Entry().Ssh));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_whose_sindri_restarted_behind_the_tunnel_gets_its_new_pid_and_epoch_published()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        _f.Link.Host = new Ping(Pid: 901, Epoch: 4);
        await _f.Until(() => _f.Store.Published(KeeperFixture.Host)?.Pid == 901);

        Assert.Equal(4, _f.Store.Published(KeeperFixture.Host)?.Epoch);
        Assert.Single(_f.Shell.Opened);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_while_connected_ends_the_ssh_before_the_entry_says_disconnected()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        await _f.Stop.CancelAsync();
        var ended = (await run).Value;

        Assert.Equal(TunnelPhase.Disconnected, ended.Phase);
        Assert.True(_f.Shell.Opened[0].Disposed);
        Assert.Null(_f.Store.Published(KeeperFixture.Host));
        Assert.Equal((TunnelPhase.Disconnected, (ProcessMark?)null, (ProcessMark?)null), (_f.Entry().Phase, _f.Entry().Keeper, _f.Entry().Ssh));
        Assert.Equal(TunnelPhase.Disconnected, _f.Watcher.Phases[^1]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_that_lands_right_after_ssh_started_still_ends_that_ssh()
    {
        _f.Shell.OnOpen = _f.Stop.Cancel;

        var ended = (await _f.Start()).Value;

        Assert.Equal(TunnelPhase.Disconnected, ended.Phase);
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
        Assert.Null(_f.Entry().Ssh);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stop_during_the_wait_between_tries_starts_no_new_ssh()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        _f.Shell.State = SindriErrors.SshUnreachable.With("ssh couldn't reach host-a");
        _f.Shell.Opened[0].Exit();
        await _f.UntilPhase(TunnelPhase.Reconnecting);

        await _f.Stop.CancelAsync();
        _ = await run;

        Assert.Single(_f.Shell.Opened);
        Assert.Equal(TunnelPhase.Disconnected, _f.Entry().Phase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_ssh_a_killed_keeper_left_is_ended_by_its_recorded_mark_before_a_new_one_starts()
    {
        var orphan = new ProcessMark(3999, KnownMark.Started);
        _ = _f.Processes.Running.Add(orphan);
        _ = _f.Store.Save(new RemoteHostEntry(KeeperFixture.Host, TunnelPhase.Connected, default) { Keeper = new ProcessMark(77, KnownMark.Started), Ssh = orphan, LocalPort = 41000 });

        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        Assert.Equal([orphan], _f.Processes.Stopped);
        Assert.Equal(_f.Processes.Me, _f.Entry().Keeper);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_recorded_ssh_whose_pid_now_belongs_to_another_program_is_left_alone()
    {
        _ = _f.Store.Save(new RemoteHostEntry(KeeperFixture.Host, TunnelPhase.Connected, default) { Ssh = new ProcessMark(3999, KnownMark.Started) });
        _ = _f.Processes.Running.Add(new ProcessMark(3999, KnownMark.Started.AddHours(1)));

        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        Assert.Empty(_f.Processes.Stopped);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_far_end_that_changes_while_connected_ends_the_watch_before_the_credential_is_sent()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        var sent = _f.Link.Checks;

        _f.Link.Answering = "ffffffffffffffffffffffffffffffff";
        await _f.Until(() => run.IsCompleted);

        var ended = (await run).Value;
        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.HostChanged.Code), (ended.Phase, ended.Code));
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
        Assert.Equal(sent, _f.Link.Checks);
        Assert.Null(_f.Store.Published(KeeperFixture.Host));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tunnel_that_connects_and_drops_before_its_first_probe_waits_longer_each_time()
    {
        _ = _f.Start();
        var waits = new List<int>();
        for (var round = 1; round <= 3; round++)
        {
            await _f.UntilPhase(TunnelPhase.Connected, round);
            _f.Shell.Opened[^1].Exit("Connection reset");
            var down = _f.Clock.GetUtcNow();
            await _f.UntilPhase(TunnelPhase.Connected, round + 1);
            waits.Add((int)(_f.Clock.GetUtcNow() - down).TotalSeconds);
        }

        Assert.Equal([1, 2, 4], waits);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_install_id_is_kept_in_the_entry_once_connected()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        Assert.Equal(FakeTunnelLink.Install, _f.Entry().Install);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_a_lost_tunnel_an_unreachable_host_and_a_stopped_sindri_are_tried_again_and_only_after_a_first_connect()
    {
        var retried = new[] { SindriErrors.SshUnreachable, SindriErrors.RemoteSindriStopped, SindriErrors.TunnelFailed };
        var needsYou = new[] { SindriErrors.SshHostKey, SindriErrors.SshLogin, SindriErrors.RemoteSindriMissing, SindriErrors.RemoteAccessOff, SindriErrors.DeviceRevoked, SindriErrors.RemoteAnswerUnreadable, SindriErrors.SshMissing, SindriErrors.HostChanged, SindriErrors.ForwardConflict };

        Assert.All(retried, e => Assert.True(TunnelRules.Retries(e.With("x"), everConnected: true)));
        Assert.All(retried, e => Assert.False(TunnelRules.Retries(e.With("x"), everConnected: false)));
        Assert.All(needsYou, e => Assert.False(TunnelRules.Retries(e.With("x"), everConnected: true)));
    }
}
