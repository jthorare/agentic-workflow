using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>When a connect may pair, and when the name leads to another machine than before.</summary>
public sealed class HostPairingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_a_person_ran_pairs_again_over_a_pairing_the_host_ended()
    {
        var f = new HostConnectFixture();
        await ConnectRemoteHostTests.Paired(f);
        f.Http.RevokeAll();

        var second = await ConnectRemoteHostTests.Again(f, pair: true);

        Assert.Equal(TunnelPhase.Disconnected, second.Phase);
        Assert.Equal(2, f.Http.CodesSeen.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_revoked_host_stops_the_reconnect_loop_and_never_pairs()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();
        f.Http.RevokeAll();
        f.Ssh.Drop();

        var done = (await f.Ended(run)).Value;

        Assert.Equal((TunnelPhase.NeedsYou, "SND-REMOTE-018"), (done.Phase, done.Code));
        Assert.Contains("sindri remote connect host-a", done.Reason, StringComparison.Ordinal);
        _ = Assert.Single(f.Http.CodesSeen);
        Assert.Null(f.Store.Published(HostConnectFixture.HostName));
        Assert.Equal(f.Ssh.SessionsOpened, f.Ssh.SessionsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_nobody_asked_for_to_an_unpaired_host_starts_no_ssh()
    {
        var f = new HostConnectFixture();

        var done = (await f.Ended(f.Start(pair: false))).Value;

        Assert.Equal((TunnelPhase.NeedsYou, "SND-REMOTE-018"), (done.Phase, done.Code));
        Assert.Equal(0, f.Ssh.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_nobody_asked_for_uses_the_pairing_and_never_replaces_one_the_host_ended()
    {
        var f = new HostConnectFixture();
        await ConnectRemoteHostTests.Paired(f);
        Assert.Equal(TunnelPhase.Disconnected, (await ConnectRemoteHostTests.Again(f, pair: false)).Phase);
        f.Http.RevokeAll();

        var done = await ConnectRemoteHostTests.Again(f, pair: false);

        Assert.Equal((TunnelPhase.NeedsYou, "SND-REMOTE-018"), (done.Phase, done.Code));
        _ = Assert.Single(f.Http.CodesSeen);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_name_that_now_reaches_another_install_gets_no_credential_and_no_pairing(bool pair)
    {
        var f = new HostConnectFixture();
        await ConnectRemoteHostTests.Paired(f);
        var (sent, token) = (f.Http.CredentialsSeen.Count, f.Token);
        f.Machine.Install = FakeComputer.OtherInstall;

        var done = await ConnectRemoteHostTests.Again(f, pair);

        Assert.Equal((TunnelPhase.NeedsYou, "SND-REMOTE-023"), (done.Phase, done.Code));
        Assert.Contains("sindri remote disconnect host-a --forget", done.Reason, StringComparison.Ordinal);
        Assert.Equal(sent, f.Http.CredentialsSeen.Count);
        _ = Assert.Single(f.Http.CodesSeen);
        Assert.Equal((token, FakeComputer.FirstInstall.Value), (f.Token, f.Entry.Install));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_name_that_now_shows_another_host_key_stops_before_anything_runs_there(bool pair)
    {
        var f = new HostConnectFixture();
        await ConnectRemoteHostTests.Paired(f);
        var (ran, pin) = (f.Ssh.Commands.Count, f.Entry.HostKey);
        f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256another", 256);

        var done = await ConnectRemoteHostTests.Again(f, pair);

        Assert.Equal((TunnelPhase.NeedsYou, "SND-REMOTE-011"), (done.Phase, done.Code));
        Assert.Contains("--forget", done.Reason, StringComparison.Ordinal);
        Assert.Equal((ran, pin), (f.Ssh.Commands.Count, f.Entry.HostKey));
    }
}
