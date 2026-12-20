using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Features.ListRemoteHosts;
using Aw.Sindri.Testing.Tunnel;

namespace Aw.Sindri.Tests.ListRemoteHosts;

/// <summary>'sindri remote list': each host's phase as the machine really is, never a stale 'connected', and never a secret (tunnel design 6).</summary>
public sealed class ListRemoteHostsTests
{
    private static readonly ProcessMark _keeper = new(200, KnownMark.Started);

    private readonly InMemoryRemoteHostStore _store = new();
    private readonly FakeTunnelProcesses _processes = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_hosts_the_list_is_empty_and_every_ssh_alias_is_a_suggestion()
    {
        var listed = (await Service("a", "b").Handle(new ListRemoteHostsRequest(), Token)).Value;

        Assert.Empty(listed.Hosts);
        Assert.Equal(["a", "b"], listed.Suggestions);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_with_a_live_keeper_shows_its_phase_and_only_a_connected_one_shows_its_port()
    {
        _ = _store.Save(Entry("up", TunnelPhase.Connected) with { Keeper = _keeper, LocalPort = 50001 });
        _ = _store.Save(Entry("retry", TunnelPhase.Reconnecting) with { Keeper = _keeper, LocalPort = 50002, Code = "SND-REMOTE-013", Reason = "ssh couldn't reach retry" });
        _ = _processes.Running.Add(_keeper);

        var hosts = (await Service().Handle(new ListRemoteHostsRequest(), Token)).Value.Hosts;

        var up = Assert.Single(hosts, static h => h.Host == "up");
        Assert.Equal(TunnelPhase.Connected, up.Phase);
        Assert.Equal(50001, up.LocalPort);
        var retry = Assert.Single(hosts, static h => h.Host == "retry");
        Assert.Equal(TunnelPhase.Reconnecting, retry.Phase);
        Assert.Null(retry.LocalPort);
        Assert.Equal("SND-REMOTE-013", retry.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_whose_recorded_keeper_is_gone_shows_disconnected_and_no_port()
    {
        _ = _store.Save(Entry("dead", TunnelPhase.Connected) with { Keeper = _keeper, LocalPort = 50001 });
        _ = _store.Save(Entry("never", TunnelPhase.Connecting) with { LocalPort = 50002 });

        var hosts = (await Service().Handle(new ListRemoteHostsRequest(), Token)).Value.Hosts;

        Assert.All(hosts, static h => Assert.Equal((TunnelPhase.Disconnected, default(int?)), (h.Phase, h.LocalPort)));
        Assert.Equal(2, hosts.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Needs_you_keeps_its_code_and_reason_even_with_no_keeper()
    {
        _ = _store.Save(Entry("stuck", TunnelPhase.NeedsYou) with { Code = "SND-REMOTE-011", Reason = "ssh doesn't trust stuck's key" });

        var stuck = Assert.Single((await Service().Handle(new ListRemoteHostsRequest(), Token)).Value.Hosts);

        Assert.Equal(TunnelPhase.NeedsYou, stuck.Phase);
        Assert.Equal("SND-REMOTE-011", stuck.Code);
        Assert.Equal("ssh doesn't trust stuck's key", stuck.Reason);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Paired_is_true_only_for_a_host_with_a_stored_token()
    {
        _ = _store.Save(Entry("paired", TunnelPhase.Disconnected));
        _ = _store.Save(Entry("fresh", TunnelPhase.Disconnected));
        _ = _store.SaveToken(SshHost.Parse("paired").Value, new DeviceToken("tok-secret-value"));

        var hosts = (await Service().Handle(new ListRemoteHostsRequest(), Token)).Value.Hosts;

        Assert.True(Assert.Single(hosts, static h => h.Host == "paired").Paired);
        Assert.False(Assert.Single(hosts, static h => h.Host == "fresh").Paired);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Hosts_already_added_are_left_out_of_the_suggestions()
    {
        _ = _store.Save(Entry("b", TunnelPhase.Disconnected));

        var listed = (await Service("a", "b", "c").Handle(new ListRemoteHostsRequest(), Token)).Value;

        Assert.Equal(["a", "c"], listed.Suggestions);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_view_carries_the_stored_token()
    {
        _ = _store.Save(Entry("paired", TunnelPhase.Connected) with { Keeper = _keeper, LocalPort = 50001 });
        _ = _store.SaveToken(SshHost.Parse("paired").Value, new DeviceToken("tok-secret-value"));
        _ = _processes.Running.Add(_keeper);

        var listed = (await Service().Handle(new ListRemoteHostsRequest(), Token)).Value;

        var shown = string.Join('\n', listed.Hosts.Select(static h => h.ToString()));
        Assert.DoesNotContain("tok-secret-value", shown, StringComparison.Ordinal);
        Assert.DoesNotContain(typeof(RemoteHostView).GetProperties(), static p => p.PropertyType == typeof(DeviceToken));
    }

    private static RemoteHostEntry Entry(string host, TunnelPhase phase) => new(host, phase, default) { Target = "joi@box.example" };

    private ListRemoteHostsService Service(params string[] aliases) => new(_store, new FakeSshConfig(aliases), _processes);
}
