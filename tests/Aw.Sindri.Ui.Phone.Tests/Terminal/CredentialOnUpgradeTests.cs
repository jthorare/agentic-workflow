using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>The real socket against a loopback listener: the remote port reads the credential from the upgrade's header.</summary>
[Trait("Lane", "unit")]
public sealed class CredentialOnUpgradeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static (HttpListener Listener, Uri Api) Listen()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var listener = new HttpListener();
        var api = new Uri($"http://127.0.0.1:{port}/");
        listener.Prefixes.Add(api.AbsoluteUri);
        listener.Start();
        return (listener, api);
    }

    private static async Task<ITerminalConnector> Paired()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        await secrets.Save(computer, new StoredLink { Credential = new DeviceCredential("device-secret") }, Token);
        return RemoteSindri.Terminals(secrets, computer);
    }

    [Fact]
    public async Task The_device_credential_goes_on_the_upgrade_and_not_in_a_message()
    {
        var (listener, api) = Listen();
        using var closing = listener;
        var connector = await Paired();

        var connecting = connector.Connect(new TerminalOpen(api, "claude-code", "s1", 80, 24), Token);
        var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10), Token);
        var header = context.Request.Headers["X-Sindri-Token"];
        using var server = (await context.AcceptWebSocketAsync(subProtocol: null)).WebSocket;
        await using var link = await connecting;
        var buffer = new byte[4096];
        var hello = await server.ReceiveAsync(buffer, Token);

        Assert.Equal("device-secret", header);
        Assert.Equal("/sindri/sessions/claude-code/s1/terminal", context.Request.Url!.AbsolutePath);
        Assert.DoesNotContain("device-secret", Encoding.UTF8.GetString(buffer, 0, hello.Count), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_credential_reads_as_access_ended()
    {
        var (listener, api) = Listen();
        using var closing = listener;
        var connector = await Paired();

        var connecting = connector.Connect(new TerminalOpen(api, "claude-code", "s1", 80, 24), Token);
        var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10), Token);
        context.Response.StatusCode = 401;
        context.Response.Close();
        await using var link = await connecting;

        Assert.Equal(4401, link!.CloseCode);
    }
}
