using System.Globalization;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features.Answers;
using Aw.RemoteLink.Infrastructure.Http;
using Aw.RemoteLink.Infrastructure.Ssh;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Http;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>The whole link over a real ssh connection: a scratch ssh server, a stub 'sindri' command and a canned remote port.</summary>
[Collection(RealSsh.Name), Lane(TestLane.Heavy)]
public sealed class LinkOverRealSshTests : IAsyncDisposable
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private readonly EnclaveKey _key = new();
    private readonly CannedServer _sindri = new();
    private readonly ForwardedHttp _http = new("sindri-remote", "/app/ready", "/app/pair", "/sindri/ping", TimeProvider.System);
    private readonly RecordingLinkObserver _observer = new(TimeProvider.System);
    private readonly InMemoryLinkSecrets _secrets = new(new FakeStepGate());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        _key.Dispose();
        await _sindri.DisposeAsync();
    }

    [Fact]
    public async Task Over_the_ssh_program_it_pairs_once_and_a_reconnect_never_pairs()
    {
        using var server = await ScratchSshd.Start(_key);
        using var own = new OwnSsh(server);
        await Sindri(server);
        await using var link = Link(server, own.Transport);

        Assert.Equal(LinkPhase.CheckingHostKey, (await link.Connect(Ct)).Value.Phase);
        var connected = (await link.TrustHostKey(Ct)).Value;
        Assert.True(connected.Phase == LinkPhase.Connected, $"{connected}\n{server.Log}");

        for (var drop = 1; drop <= 3; drop++)
        {
            server.Cut();
            await Until(() => _observer.Phases.Where(static p => p == LinkPhase.Connected).Skip(drop).Any());
        }

        _ = Assert.Single(_sindri.Asked, static a => a.StartsWith("POST /app/pair", StringComparison.Ordinal));

        // With the credential gone a reconnect has nothing to sign in with. It must stop and not pair.
        var stored = await _secrets.Load(link.Computer.Id, Ct);
        await _secrets.Save(link.Computer.Id, stored with { Credential = null }, Ct);
        server.Cut();
        await Until(() => link.State.Phase == LinkPhase.Failed);
        Assert.Equal(LinkFailure.AccessEnded, link.State.Failure);
        _ = Assert.Single(_sindri.Asked, static a => a.StartsWith("POST /app/pair", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Over_the_ssh_program_a_key_that_known_hosts_lost_ends_the_reconnect()
    {
        using var server = await ScratchSshd.Start(_key);
        using var own = new OwnSsh(server);
        await Sindri(server);
        await using var link = Link(server, own.Transport);
        _ = await link.Connect(Ct);
        Assert.Equal(LinkPhase.Connected, (await link.TrustHostKey(Ct)).Value.Phase);

        own.Know(own.PublicKey("stranger"));
        server.Cut();
        await Until(() => link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.KnownHostsRefused, link.State.Failure);
    }

    [Fact]
    public async Task It_asks_about_the_host_key_pairs_once_comes_back_after_a_drop_and_removes_its_key()
    {
        using var server = await ScratchSshd.Start(_key);
        await Sindri(server);
        await using var link = Link(server);

        Assert.Equal(LinkPhase.CheckingHostKey, (await link.Connect(Ct)).Value.Phase);
        var connected = (await link.TrustHostKey(Ct)).Value;
        Assert.True(connected.Phase == LinkPhase.Connected, $"{connected}\n{server.Log}");

        server.Cut();
        await Until(() => _observer.Phases.Where(static p => p == LinkPhase.Connected).Skip(1).Any());
        Assert.Contains(LinkPhase.Reconnecting, _observer.Phases);
        _ = Assert.Single(_sindri.Asked, static a => a.StartsWith("POST /app/pair", StringComparison.Ordinal));

        _ = link.Suspend();
        _ = link.Resume();   // why: nothing holds a real check, so what was shown is read from the observer and not from the call
        await Until(() => link.State.Phase == LinkPhase.Connected);
        Assert.Equal([LinkPhase.Connected, LinkPhase.CheckingLink, LinkPhase.Connected], _observer.Phases.TakeLast(3));

        // While another line holds the same key the phone would keep its access, so nothing changes and the phone says so.
        var mine = _key.Line("sindri-phone:" + link.Computer.Id);
        await File.AppendAllTextAsync(server.AuthorizedKeys, mine, Ct);
        var refused = (await link.RemoveKeyFromComputer(Ct)).Value;
        Assert.Contains("another line", refused.Detail, StringComparison.Ordinal);
        Assert.Equal(_key.Line("scratch") + mine, await File.ReadAllTextAsync(server.AuthorizedKeys, Ct));

        const string Other = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIDeskPhn desk\n";
        await File.WriteAllTextAsync(server.AuthorizedKeys, Other + mine, Ct);
        Assert.Equal(LinkPhase.Idle, (await link.RemoveKeyFromComputer(Ct)).Value.Phase);
        Assert.Equal(Other, await File.ReadAllTextAsync(server.AuthorizedKeys, Ct));
        Assert.Equal(LinkFailure.KeyRejected, (await link.Connect(Ct)).Value.Failure);
    }

    [Fact]
    public async Task A_stopped_Sindri_is_told_apart_from_a_missing_one()
    {
        using var server = await ScratchSshd.Start(_key);
        await using var link = Link(server);
        _ = await link.Connect(Ct);

        Assert.Equal(LinkFailure.SindriNotInstalled, (await link.TrustHostKey(Ct)).Value.Failure);

        server.Stub("sindri", "echo '{\"running\":false}'; exit 1");
        Assert.Equal(LinkFailure.SindriNotRunning, (await link.Connect(Ct)).Value.Failure);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var waited = 0; !done(); waited++)
        {
            Assert.True(waited < 300, "the link didn't get there in 30 s");
            await Task.Delay(100, Ct);
        }
    }

    private Task Sindri(ScratchSshd server)
    {
        var port = _sindri.Port.ToString(CultureInfo.InvariantCulture);
        var status = $$"""{"enabled":true,"running":true,"listening":true,"remotePort":{{port}},"installId":"{{Id}}"}""";
        server.Stub("sindri", $$"""if [ "$2" = status ]; then echo '{{status}}'; else echo '{"code":"ABCD-EFGH"}'; fi""");
        _ = _sindri
            .On("/app/ready", "200 OK", $$"""{"service":"sindri-remote","installId":"{{Id}}"}""")
            .On("/app/pair", "200 OK", """{"deviceId":"dev_1","name":"phone","token":"scratch-credential"}""")
            .On("/sindri/ping", "200 OK", """{"pid":42,"epoch":7}""");
        return Task.CompletedTask;
    }

    private ComputerLink Link(ScratchSshd server, ISshTransport? transport = null)
    {
        var typed = A.Computer().Build() with { Host = "127.0.0.1", Port = server.Port, User = Environment.UserName };
        var ports = new LinkPorts(transport ?? new SshNetTransport(TimeProvider.System), _http, _secrets, _key, new SindriAnswerParser());
        return new ComputerLink(typed, ports, new LinkEnvironment(_observer, TimeProvider.System, "phone"));
    }
}
