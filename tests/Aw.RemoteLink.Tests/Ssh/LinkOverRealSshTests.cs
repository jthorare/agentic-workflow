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
    private readonly ForwardedHttp _http = new(TimeProvider.System);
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
        Assert.Equal(LinkPhase.CheckingLink, link.Resume().Phase);
        await Until(() => link.State.Phase == LinkPhase.Connected);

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

    private ComputerLink Link(ScratchSshd server)
    {
        var typed = A.Computer().Build() with { Host = "127.0.0.1", Port = server.Port, User = Environment.UserName };
        var ports = new LinkPorts(new SshNetTransport(TimeProvider.System), _http, _secrets, _key, new SindriAnswerParser());
        return new ComputerLink(typed, ports, new LinkEnvironment(_observer, TimeProvider.System, "phone"));
    }
}
