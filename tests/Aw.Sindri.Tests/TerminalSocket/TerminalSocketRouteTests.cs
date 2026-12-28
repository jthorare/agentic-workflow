using System.Net;
using System.Net.WebSockets;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ApiGoldens;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>GET /sindri/sessions/{provider}/{id}/terminal on a real loopback host (agents spec §15.8): the answers before the upgrade and the close after a bad token. The pane is a fake.</summary>
public sealed class TerminalSocketRouteTests
{
    private const string Route = "/sindri/sessions/claude-code/live/terminal";

    private static Task<GoldenHost> Start(CancellationToken ct) => GoldenHost.Start(temporary: true, ct, extra: static services =>
    {
        _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneLocator>(new LivePane()));
        _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneSource>(FakeTerminalPaneSource.FromFixture()));
    });

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_plain_GET_without_an_upgrade_is_a_400()
    {
        await using var host = await Start(TestContext.Current.CancellationToken);

        var answer = await host.Http.Ask(Get(Route, Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.BadRequest, SindriErrors.InvalidInput.Code), (answer.Status, answer.Code));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_foreign_Origin_is_a_bare_403_from_the_loopback_guard()
    {
        await using var host = await Start(TestContext.Current.CancellationToken);
        using var request = Get(Route, [.. Human(host.Token.Value), ("Origin", "http://evil.example")]);

        var answer = await host.Http.Ask(request);

        Assert.Equal(HttpStatusCode.Forbidden, answer.Status);
        Assert.Null(answer.Code);   // a bare 403 from the loopback guard, not the route's SND-API-008
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_local_page_Origin_is_a_403_SND_API_008_before_the_upgrade()
    {
        await using var host = await Start(TestContext.Current.CancellationToken);
        using var request = Get(Route, [.. Human(host.Token.Value), ("Origin", "http://localhost:3000")]);

        var answer = await host.Http.Ask(request);

        Assert.Equal((HttpStatusCode.Forbidden, SindriErrors.OriginRefused.Code), (answer.Status, answer.Code));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_bad_token_in_the_first_message_closes_1008()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await Start(ct);
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(new UriBuilder(host.Http.BaseAddress!) { Scheme = "ws", Path = Route }.ToString()), ct);

        await socket.SendAsync(Encoding.UTF8.GetBytes("""{"t":"hello","v":1,"token":"wrong","cols":120,"rows":36}"""), WebSocketMessageType.Text, endOfMessage: true, ct);
        var buffer = new byte[4096];
        WebSocketReceiveResult received;
        do
        {
            received = await socket.ReceiveAsync(buffer, ct);
        }
        while (received.MessageType != WebSocketMessageType.Close);

        Assert.Equal((WebSocketCloseStatus.PolicyViolation, SindriErrors.AuthRefused.Code), (received.CloseStatus, received.CloseStatusDescription));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task Limiter_runs_after_hello_auth_and_closes_excess_authenticated_stream_with_4019()
    {
        var ct = TestContext.Current.CancellationToken;
        var limiter = new TerminalSocketLimiter(maxConcurrent: 1);
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneLocator>(new LivePane()));
            _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneSource>(FakeTerminalPaneSource.FromFixture()));
            _ = services.Replace(ServiceDescriptor.Singleton<IHumanTokenStore>(new FixedTokenStore()));
            _ = services.Replace(ServiceDescriptor.Singleton(limiter));
        });

        using var bad = new ClientWebSocket();
        await bad.ConnectAsync(new Uri(new UriBuilder(host.Http.BaseAddress!) { Scheme = "ws", Path = Route }.ToString()), ct);
        await bad.SendAsync(Encoding.UTF8.GetBytes("""{"t":"hello","v":1,"token":"wrong","cols":120,"rows":36}"""), WebSocketMessageType.Text, endOfMessage: true, ct);
        var buf = new byte[4096];
        WebSocketReceiveResult r;
        do { r = await bad.ReceiveAsync(buf, ct); } while (r.MessageType != WebSocketMessageType.Close);
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, r.CloseStatus);

        using var held = limiter.TryAcquire();
        Assert.NotNull(held);

        using var over = new ClientWebSocket();
        await over.ConnectAsync(new Uri(new UriBuilder(host.Http.BaseAddress!) { Scheme = "ws", Path = Route }.ToString()), ct);
        await over.SendAsync(Encoding.UTF8.GetBytes($$"""{"t":"hello","v":1,"token":"{{host.Token.Value}}","cols":120,"rows":36}"""), WebSocketMessageType.Text, endOfMessage: true, ct);
        do { r = await over.ReceiveAsync(buf, ct); } while (r.MessageType != WebSocketMessageType.Close);
        Assert.Equal(((WebSocketCloseStatus)4019, SindriErrors.AgentTerminalLimitReached.Code), (r.CloseStatus, r.CloseStatusDescription));
    }

    [Fact(Timeout = 30_000), Trait("Lane", "integration")]
    public async Task A_session_that_cannot_be_checked_yet_is_upgraded_and_closed_4017()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: static services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneLocator>(new UnknownPane()));
            _ = services.Replace(ServiceDescriptor.Singleton<IHumanTokenStore>(new FixedTokenStore()));
        });
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(new Uri(new UriBuilder(host.Http.BaseAddress!) { Scheme = "ws", Path = Route }.ToString()), ct);
        var hello = $$"""{"t":"hello","v":1,"token":"{{host.Token.Value}}","cols":120,"rows":36}""";
        await socket.SendAsync(Encoding.UTF8.GetBytes(hello), WebSocketMessageType.Text, endOfMessage: true, ct);

        var closed = await socket.ReceiveAsync(new byte[4096], ct);

        Assert.Equal((WebSocketMessageType.Close, 4017), (closed.MessageType, (int?)socket.CloseStatus));
        Assert.StartsWith("SND-AGENT-020: ", socket.CloseStatusDescription, StringComparison.Ordinal);   // what could not be asked, for the pane to say
    }

    // the app leaves a card without a close frame: it drops the connection
    [Theory(Timeout = 30_000), Trait("Lane", "integration")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_line_typed_before_the_view_closes_reaches_a_slow_pane_with_its_Enter(bool closes)
    {
        var ct = TestContext.Current.CancellationToken;
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = FakeTerminalPaneSource.FromFixture();
        source.TextHeld = held.Task;
        await using var host = await GoldenHost.Start(temporary: true, ct, extra: services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneLocator>(new LivePane()));
            _ = services.Replace(ServiceDescriptor.Singleton<ITerminalPaneSource>(source));
            _ = services.Replace(ServiceDescriptor.Singleton<IHumanTokenStore>(new FixedTokenStore()));
        });
        using (var socket = new ClientWebSocket())
        {
            await socket.ConnectAsync(new Uri(new UriBuilder(host.Http.BaseAddress!) { Scheme = "ws", Path = Route }.ToString()), ct);
            foreach (var message in (string[])[$$"""{"t":"hello","v":1,"token":"{{host.Token.Value}}","cols":120,"rows":36}""", """{"t":"key","text":"ls"}""", """{"t":"key","key":"Enter"}"""])
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, endOfMessage: true, ct);
            }

            await source.TextWaiting.WaitAsync(ct);
            if (closes)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, statusDescription: null, ct);
            }
            else
            {
                socket.Abort();
            }
        }

        await Task.Delay(TimeSpan.FromSeconds(1), ct);   // the server has seen the connection go
        held.SetResult();
        for (var i = 0; i < 100 && source.Detached == 0; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }

        Assert.Equal(["text:ls", "key:Enter"], source.Sent);
    }

    private sealed class UnknownPane : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<TerminalTarget>>(SindriErrors.AgentPaneUnknown.With("no scan yet"));
    }

    private sealed class LivePane : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<TerminalTarget>>(new TerminalTarget("sindri-launch", SocketIsPath: false, "live", "%0", Foreign: false));
    }

    private sealed class FixedTokenStore : IHumanTokenStore
    {
        public ValueTask<Result<HumanToken?>> Read(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<HumanToken?>>(new HumanToken("golden-human-token"));

        public ValueTask<Result<HumanToken>> Mint(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<HumanToken>>(new HumanToken("golden-human-token"));

        public ValueTask<Result<Unit>> Remove(HumanToken token, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }
}
