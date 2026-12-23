using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

/// <summary>The first connect to a host: what it records, what it refuses, and what the person reads.</summary>
public sealed class ConnectRemoteHostTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Connect_pairs_then_reports_connected_and_records_the_host()
    {
        var f = new HostConnectFixture();

        var run = await f.Connected();

        var up = f.Watcher.Told[^1];
        Assert.Equal([TunnelPhase.Connecting, TunnelPhase.Connected], f.Watcher.Phases);
        Assert.Equal((up.LocalPort, f.Processes.Me), (f.Entry.LocalPort, f.Entry.Keeper));
        Assert.Equal((FakeComputer.FirstInstall.Value, "joi@10.0.0.5"), (f.Entry.Install, f.Entry.Target));
        Assert.Equal($"{f.Machine.HostKey.Type} {f.Machine.HostKey.Sha256}", f.Entry.HostKey);
        Assert.True(f.Entry is { Device: not null, PairedAt: not null });
        Assert.NotNull(f.Token);
        Assert.Equal(up.LocalPort, f.Store.Published(HostConnectFixture.HostName)?.Url.Port);
        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_report_and_no_saved_entry_ever_holds_the_pair_code_or_the_credential()
    {
        var f = new HostConnectFixture();

        _ = await f.End(await f.Connected());

        var shown = string.Join('\n', f.Watcher.Told) + string.Join('\n', f.Store.Saves);
        Assert.DoesNotContain(Assert.Single(f.Http.CodesSeen), shown, StringComparison.Ordinal);
        Assert.DoesNotContain(f.Token!, shown, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_that_is_already_paired_connects_with_the_stored_credential_and_asks_for_no_code()
    {
        var f = new HostConnectFixture();
        await Paired(f);
        var pairedAt = f.Entry.PairedAt;

        var second = await Again(f, pair: true);

        Assert.Equal(TunnelPhase.Disconnected, second.Phase);
        _ = Assert.Single(f.Http.CodesSeen);
        Assert.Equal(pairedAt, f.Entry.PairedAt);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("-oProxyCommand=x")]
    [InlineData("box;touch x")]
    [InlineData("")]
    public async Task A_host_ssh_could_read_as_an_option_or_a_command_is_refused_before_ssh_runs(string host)
    {
        var f = new HostConnectFixture();

        var done = await f.Start(host);

        Assert.Equal(SindriErrors.InvalidInput.Code, done.Error.Code);
        Assert.Empty(f.Resolver.Asked);
        Assert.Equal(0, f.Ssh.Opens);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(SshOpenFailureKind.KnownHostsRefused, "SND-REMOTE-011", "ssh host-a")]
    [InlineData(SshOpenFailureKind.KeyRejected, "SND-REMOTE-012", "ssh-add")]
    [InlineData(SshOpenFailureKind.Unreachable, "SND-REMOTE-013", "ssh host-a")]
    [InlineData(SshOpenFailureKind.Refused, "SND-REMOTE-013", "ssh host-a")]
    public async Task An_ssh_that_does_not_sign_in_needs_the_person_and_stores_no_pairing(SshOpenFailureKind kind, string code, string fix)
    {
        var f = new HostConnectFixture();
        f.Ssh.FailNextOpen(new SshOpenFailure(kind, kind == SshOpenFailureKind.KnownHostsRefused ? "run 'ssh host-a' in a terminal; ssh's own words" : "ssh's own words"));

        var done = (await f.Ended(f.Start())).Value;

        Assert.Equal((TunnelPhase.NeedsYou, code), (done.Phase, done.Code));
        Assert.Contains("ssh's own words", done.Reason, StringComparison.Ordinal);
        Assert.Contains(fix, done.Reason, StringComparison.Ordinal);
        Assert.Equal((done.Code, done.Reason), (f.Entry.Code, f.Entry.Reason));
        Assert.Equal((null, null, null), (f.Token, f.Entry.Install, f.Entry.Keeper));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_host_without_sindri_a_stopped_sindri_and_remote_access_off_each_say_which_with_the_one_command()
    {
        Assert.Equal(("SND-REMOTE-014", true), await Reason(static m => m.SindriInstalled = false, "./setup.sh"));
        Assert.Equal(("SND-REMOTE-015", true), await Reason(static m => m.SindriRunning = false, "ssh host-a sindri --headless"));
        Assert.Equal(("SND-REMOTE-016", true), await Reason(static m => m.RemoteEnabled = false, "sindri remote on"));
        Assert.Equal(("SND-REMOTE-017", true), await Reason(static m => m.RefuseForward = true, "AllowTcpForwarding"));
        Assert.Equal(("SND-REMOTE-017", true), await Reason(static m => m.NamesInstall = false, "update Sindri"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_program_behind_the_tunnel_gets_no_code_and_no_credential()
    {
        var f = new HostConnectFixture();
        f.Machine.ServesSomethingElse = true;

        var done = (await f.Ended(f.Start())).Value;

        Assert.Equal(TunnelPhase.NeedsYou, done.Phase);
        Assert.Empty(f.Http.CodesSeen);
        Assert.Empty(f.Http.CredentialsSeen);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_second_connect_to_the_same_host_is_refused_while_the_first_keeps_it()
    {
        var f = new HostConnectFixture();
        var run = await f.Connected();

        var second = await f.Service().Handle(new(HostConnectFixture.HostName, "joi-laptop"), TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.HostBusy.Code, second.Error.Code);
        Assert.NotNull(f.Store.Published(HostConnectFixture.HostName));
        _ = await f.End(run);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hosts_folder_that_cannot_be_written_stops_the_connect_with_its_own_error()
    {
        var f = new HostConnectFixture();

        var done = (await f.Ended(f.Start(store: new ReadOnlyTokenStore(f.Store)))).Value;

        Assert.Equal((TunnelPhase.NeedsYou, SindriErrors.HostStoreUnavailable.Code), (done.Phase, done.Code));
        Assert.Equal(f.Ssh.SessionsOpened, f.Ssh.SessionsDisposed);
    }

    internal static async Task Paired(HostConnectFixture f)
    {
        var run = await f.Connected();
        _ = await f.End(run);
    }

    internal static async Task<Features.ConnectRemoteHost.ConnectRemoteHostResponse> Again(HostConnectFixture f, bool pair)
    {
        using var stop = new CancellationTokenSource();
        var before = f.Reports(TunnelPhase.Connected);
        var run = Task.Run(async () => await f.Service().Handle(new(HostConnectFixture.HostName, "joi-laptop", pair), stop.Token), TestContext.Current.CancellationToken);
        await f.Until(() => run.IsCompleted || f.Reports(TunnelPhase.Connected) > before);
        await stop.CancelAsync();
        return (await HostConnectFixture.Finished(run)).Value;
    }

    private static async Task<(string? Code, bool Fix)> Reason(Action<FakeComputer> broken, string fix)
    {
        var f = new HostConnectFixture();
        broken(f.Machine);
        var done = (await f.Ended(f.Start())).Value;
        Assert.Equal(TunnelPhase.NeedsYou, done.Phase);
        Assert.Empty(f.Http.CodesSeen);
        return (done.Code, done.Reason!.Contains(fix, StringComparison.Ordinal));
    }
}
