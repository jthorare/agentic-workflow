using System.Net.WebSockets;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// A paired device types while the pane is slow (issue 6669). Once its access is withdrawn, or Serve stops, nothing more reaches the pane, also not
/// what was already read and not after the device closed its view.
/// </summary>
public sealed class RemoteTerminalTypingTests
{
    private const string Route = "/sindri/sessions/claude-code/live/terminal";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("revoke", false)]
    [InlineData("off", false)]
    [InlineData("stop", false)]
    [InlineData("revoke", true)]
    [InlineData("off", true)]
    [InlineData("stop", true)]
    public async Task Nothing_heard_is_typed_after_access_ends(string how, bool viewClosedFirst)
    {
        var ct = TestContext.Current.CancellationToken;
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = FakeTerminalPaneSource.FromFixture();
        source.TextHeld = held.Task;
        var host = new RemoteHost
        {
            More = services =>
            {
                _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneLocator>(new LivePane()));
                _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneSource>(source));
            },
        };
        await host.InitializeAsync();
        try
        {
            _ = await host.On();
            var (device, credential) = await host.Device();
            using var socket = await Type(host, credential);
            await source.TextWaiting.WaitAsync(ct);
            if (viewClosedFirst)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, ct);
                await Task.Delay(TimeSpan.FromSeconds(1), TimeProvider.System, ct);   // Serve has read the close
            }

            await End(host, how, device);
            await Ended(source);
            held.SetResult();
            await Task.Delay(TimeSpan.FromMilliseconds(500), TimeProvider.System, ct);

            Assert.Empty(source.Sent);
        }
        finally
        {
            _ = held.TrySetResult();
            await host.DisposeAsync();
        }
    }

    // hello, then two lines as the app sends them: each text and its Enter
    private static async Task<ClientWebSocket> Type(RemoteHost host, string credential)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + credential);
        await socket.ConnectAsync(new Uri(new UriBuilder(host.RemoteOrigin) { Scheme = "ws", Path = Route }.ToString()), Ct);
        string[] messages =
        [
            """{"t":"hello","v":1,"token":"","cols":120,"rows":36}""",
            """{"t":"key","text":"one"}""", """{"t":"key","key":"Enter"}""", """{"t":"key","text":"two"}""", """{"t":"key","key":"Enter"}""",
        ];
        foreach (var message in messages)
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, endOfMessage: true, Ct);
        }

        return socket;
    }

    private static async Task End(RemoteHost host, string how, Core.Remote.DeviceId device)
    {
        switch (how)
        {
            case "revoke":
                _ = await host.Revoke(device);
                break;
            case "off":
                _ = await host.Off();
                break;
            default:
                host.App.Lifetime.StopApplication();
                break;
        }
    }

    // the socket lets its pane go at once: not after the 15 s that typing may take after the device's own end
    private static async Task Ended(FakeTerminalPaneSource source)
    {
        for (var i = 0; i < 100 && source.Detached == 0; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Ct);
        }

        Assert.Equal(1, source.Detached);
    }

    private sealed class LivePane : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<TerminalTarget>>(new TerminalTarget("sindri-launch", SocketIsPath: false, "live", "%0", Foreign: false));
    }
}
