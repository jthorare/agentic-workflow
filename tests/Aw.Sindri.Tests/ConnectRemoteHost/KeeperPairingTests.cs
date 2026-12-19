using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Testing.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>
/// When 'sindri remote connect' may pair (issue 5561): pairing over ssh needs nobody, so a device the host revoked must never pair itself again.
/// Only the first dial of a connect a person asked for pairs, and only after the tunnel's far end showed the install id ssh named.
/// </summary>
public sealed class KeeperPairingTests
{
    private const string Old = "credential-the-host-no-longer-takes";
    private static readonly SshHost _host = SshHost.Parse(KeeperFixture.Host).Value;
    private readonly KeeperFixture _f = new();

    private string? Stored => _f.Store.Token(_host).Value?.Value;

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_a_person_ran_pairs_again_over_a_lost_credential()
    {
        _ = _f.Store.SaveToken(_host, new DeviceToken(Old));

        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        Assert.Equal(1, _f.Shell.PairCalls);
        Assert.Equal(FakeTunnelLink.Minted, Stored);
        await _f.Stop.CancelAsync();
        _ = await run;
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_reconnect_loop_never_pairs_over_a_credential_lost_while_connected()
    {
        var run = _f.Start();
        await _f.UntilPhase(TunnelPhase.Connected);

        _f.Link.Revoked = true;
        await _f.Until(() => run.IsCompleted);

        var ended = (await run).Value;
        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.DeviceRevoked.Code), (ended.Phase, ended.Code));
        Assert.Contains("revoked there, or unused for 30 days", ended.Reason, StringComparison.Ordinal);
        Assert.Equal(1, _f.Shell.PairCalls);
        Assert.Equal(FakeTunnelLink.Minted, Stored);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_connect_nobody_asked_for_never_pairs(bool hasLostCredential)
    {
        if (hasLostCredential)
        {
            _ = _f.Store.SaveToken(_host, new DeviceToken(Old));
        }

        var run = _f.Start(pair: false);
        await _f.Until(() => run.IsCompleted);

        var ended = (await run).Value;
        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.DeviceRevoked.Code), (ended.Phase, ended.Code));
        Assert.Equal(0, _f.Shell.PairCalls);
        Assert.Empty(_f.Link.Codes);
        Assert.Equal(hasLostCredential ? Old : null, Stored);
        Assert.True(Assert.Single(_f.Shell.Opened).Disposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_program_on_the_port_cant_make_connect_drop_the_credential_or_send_a_code()
    {
        _ = _f.Store.SaveToken(_host, new DeviceToken(Old));
        _f.Link.Answering = "ffffffffffffffffffffffffffffffff";

        var run = _f.Start();
        await _f.Until(() => run.IsCompleted);

        Assert.Equal(SindriErrors.TunnelFailed.Code, (await run).Value.Code);
        Assert.Equal((0, 0, Old), (_f.Shell.PairCalls, _f.Link.Checks, Stored));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_that_names_no_install_id_gets_no_pair_code()
    {
        _f.Shell.State = new HostRemoteState(Enabled: true, Running: true, Listening: true, RemotePort: 7411, Install: null);

        var run = _f.Start();
        await _f.Until(() => run.IsCompleted);

        var ended = (await run).Value;
        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.DeviceRevoked.Code), (ended.Phase, ended.Code));
        Assert.Contains("named no install id", ended.Reason, StringComparison.Ordinal);
        Assert.Equal(0, _f.Shell.PairCalls);
    }
}
