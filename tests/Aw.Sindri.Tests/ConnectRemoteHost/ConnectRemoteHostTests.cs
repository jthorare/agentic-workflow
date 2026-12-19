using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Testing.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>'sindri remote connect': the first connect, pairing over the ssh login, and what the person is told (REQ-23, tunnel design 3 to 6).</summary>
public sealed class ConnectRemoteHostTests
{
    private readonly KeeperFixture _f = new();

    [Fact, Trait("Lane", "unit")]
    public async Task Connect_pairs_over_ssh_then_reports_connected_with_the_local_port()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        Assert.Equal([TunnelPhase.Connecting, TunnelPhase.Connected], _f.Watcher.Phases);
        Assert.Equal(50001, _f.Watcher.Told[^1].LocalPort);
        Assert.Equal(new TunnelPorts(50001, 7411), Assert.Single(_f.Shell.Forwards));
        Assert.Equal(["ABCDE-FGHJK-MNPQR-STVWX-YZ0123"], _f.Link.Codes);
        Assert.Equal(["joi-laptop"], _f.Link.Names);
        Assert.Equal(FakeTunnelLink.Minted, _f.Store.Token(SshHost.Parse(KeeperFixture.Host).Value).Value?.Value);

        await _f.Stop.CancelAsync();
        Assert.Equal(TunnelPhase.Disconnected, (await run).Value.Phase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Connected_publishes_the_hosts_pid_and_epoch_at_the_local_url_and_records_who_keeps_it()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        var published = _f.Store.Published(KeeperFixture.Host);
        Assert.NotNull(published);
        Assert.Equal(new Uri("http://127.0.0.1:50001"), published.Url);
        Assert.Equal((900, 3L), (published.Pid, published.Epoch));
        var entry = _f.Entry();
        Assert.Equal(_f.Processes.Me, entry.Keeper);
        Assert.Equal(_f.Shell.Opened[0].Mark, entry.Ssh);
        Assert.Equal("joi@box.example", entry.Target);
        Assert.Equal("dev_1", entry.Device);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_report_and_no_saved_entry_ever_holds_the_pair_code_or_the_device_token()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        await _f.Stop.CancelAsync();
        _ = await run;

        var written = string.Join('\n', _f.Watcher.Told.Select(static t => t.ToString())) + string.Join('\n', _f.Store.Saves.Select(static e => e.ToString()));
        Assert.DoesNotContain("ABCDE", written, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeTunnelLink.Minted, written, StringComparison.Ordinal);
        Assert.DoesNotContain("ABCDE", _f.Shell.Code.Value.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(FakeTunnelLink.Minted, new DeviceToken(FakeTunnelLink.Minted).ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_that_is_already_paired_connects_with_the_stored_token_and_asks_for_no_code()
    {
        _ = _f.Store.SaveToken(SshHost.Parse(KeeperFixture.Host).Value, new DeviceToken(FakeTunnelLink.Minted));

        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        Assert.Equal(0, _f.Shell.PairCalls);
        Assert.Empty(_f.Link.Codes);
        await _f.Stop.CancelAsync();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_last_local_port_is_reused_when_it_is_free_and_replaced_when_it_is_taken()
    {
        _ = _f.Store.Save(new RemoteHostEntry(KeeperFixture.Host, TunnelPhase.Disconnected, default) { LocalPort = 41000 });
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);
        Assert.Equal(41000, _f.Shell.Forwards[0].Local);
        await _f.Stop.CancelAsync();

        var taken = new KeeperFixture();
        _ = taken.Store.Save(new RemoteHostEntry(KeeperFixture.Host, TunnelPhase.Disconnected, default) { LocalPort = 41000 });
        _ = taken.Ports.Taken.Add(41000);
        _ = taken.Start();
        await taken.UntilPhase(TunnelPhase.Connected);
        Assert.Equal(50001, taken.Shell.Forwards[0].Local);
        await taken.Stop.CancelAsync();
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("-oProxyCommand=evil")]
    [InlineData("host a")]
    [InlineData("a;b")]
    [InlineData("")]
    public async Task A_host_ssh_could_read_as_an_option_or_a_command_is_refused_before_ssh_runs(string host)
    {
        var ended = await _f.Start(host);

        Assert.Equal(SindriErrors.InvalidInput.Code, ended.Error.Code);
        Assert.Equal(0, _f.Shell.StatusCalls);
        Assert.Empty(_f.Shell.Opened);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_key_ssh_does_not_trust_needs_the_person_and_stores_nothing()
    {
        _f.Shell.State = TunnelRules.SshFailure(SshHost.Parse(KeeperFixture.Host).Value, "Host key verification failed.");

        var ended = await _f.Start();

        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.SshHostKey.Code), (ended.Value.Phase, ended.Value.Code));
        Assert.Contains("run 'ssh host-a' once in a terminal", ended.Value.Reason, StringComparison.Ordinal);
        Assert.Contains("Host key verification failed.", ended.Value.Reason, StringComparison.Ordinal);
        Assert.Empty(_f.Shell.Opened);
        Assert.Null(_f.Store.Token(SshHost.Parse(KeeperFixture.Host).Value).Value);
        Assert.Null(_f.Entry().Keeper);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_without_sindri_a_stopped_sindri_and_remote_access_off_each_say_which_with_the_one_command()
    {
        _f.Shell.State = SindriErrors.RemoteSindriMissing.With("host-a has no 'sindri' command");
        Assert.Equal(SindriErrors.RemoteSindriMissing.Code, (await _f.Start()).Value.Code);

        var stopped = new KeeperFixture();
        stopped.Shell.State = new HostRemoteState(Enabled: false, Running: false, Listening: false, RemotePort: null, Install: null);
        var down = (await stopped.Start()).Value;
        Assert.Equal(SindriErrors.RemoteSindriStopped.Code, down.Code);
        Assert.Contains("sindri --headless", down.Reason, StringComparison.Ordinal);

        var off = new KeeperFixture();
        off.Shell.State = new HostRemoteState(Enabled: false, Running: true, Listening: false, RemotePort: 7411, Install: FakeTunnelLink.Install);
        var refused = (await off.Start()).Value;
        Assert.Equal(SindriErrors.RemoteAccessOff.Code, refused.Code);
        Assert.Contains("sindri remote on", refused.Reason, StringComparison.Ordinal);
        Assert.Empty(off.Shell.Opened);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tunnel_whose_far_end_is_not_that_hosts_sindri_is_refused_before_any_code_or_token_is_sent()
    {
        _f.Link.Answering = "ffffffffffffffffffffffffffffffff";

        var ended = await _f.Start();

        Assert.Equal(SindriErrors.HostChanged.Code, ended.Value.Code);
        Assert.Contains("not that host's Sindri", ended.Value.Reason, StringComparison.Ordinal);
        Assert.Equal(0, _f.Shell.PairCalls);
        Assert.Equal(0, _f.Link.Checks);
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Ssh_exiting_before_the_tunnel_answers_shows_sshs_own_reason_and_leaves_no_ssh()
    {
        _f.Link.Up = false;
        _f.Shell.OnOpen = () => _f.Shell.Opened[^1].Exit("bind [127.0.0.1]:50001: Address already in use\nCould not request local forwarding.");

        var ended = await _f.Start();

        Assert.Equal(SindriErrors.TunnelFailed.Code, ended.Value.Code);
        Assert.Contains("Could not request local forwarding.", ended.Value.Reason, StringComparison.Ordinal);
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
        Assert.Null(_f.Store.Published(KeeperFixture.Host));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tunnel_that_never_answers_is_given_up_after_twenty_seconds_and_its_ssh_ended()
    {
        _f.Link.Up = false;

        var run = _f.Start();
        await _f.Until(() => run.IsCompleted);

        Assert.Equal(SindriErrors.TunnelFailed.Code, (await run).Value.Code);
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_forward_of_ours_that_did_not_open_shows_sshs_reason_after_twenty_seconds_though_ssh_stays_up()
    {
        _f.Link.Up = false;
        _f.Shell.OnOpen = () => _f.Shell.Opened[^1].Say("bind [127.0.0.1]:50001: Address already in use");

        var run = _f.Start();
        await _f.Until(() => run.IsCompleted);

        var ended = (await run).Value;
        Assert.Equal(SindriErrors.TunnelFailed.Code, ended.Code);
        Assert.Contains("Address already in use", ended.Reason, StringComparison.Ordinal);
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_forward_of_the_persons_own_config_does_not_stop_a_tunnel_that_answers()
    {
        _f.Shell.OnOpen = () => _f.Shell.Opened[^1].Say("bind [127.0.0.1]:8080: Address already in use\nCould not request local forwarding.");

        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        await _f.Stop.CancelAsync();
        Assert.Equal(TunnelPhase.Disconnected, (await run).Value.Phase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_connect_to_the_same_host_is_refused_while_the_first_keeps_it()
    {
        _ = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        var second = await _f.Service().Handle(new Features.ConnectRemoteHost.ConnectRemoteHostRequest(KeeperFixture.Host, "joi-laptop"), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.HostBusy.Code, second.Error.Code);
        Assert.Single(_f.Shell.Opened);
        await _f.Stop.CancelAsync();
    }
}
