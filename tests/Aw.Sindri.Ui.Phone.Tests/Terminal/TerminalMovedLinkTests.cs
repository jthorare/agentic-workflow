using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A new connection to the computer forwards another port: a terminal that is open asks for the address each time it dials.</summary>
[Trait("Lane", "unit")]
public sealed class TerminalMovedLinkTests
{
    private const string Ping = """{"t":"ping"}""";

    private readonly FakeTerminals _terminals = new();
    private int _port = 5000;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalMovedLinkTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    private PhoneTerminal Open() => new(_terminals, () => RemoteSindri.Address(_port), new WallTarget("claude-code", "s1"));

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, Token);
        }
    }

    private static Window Show(PhoneTerminal terminal)
    {
        var window = new Window { Width = 381, Height = 678, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsVisible).Select(static t => t.Text);

    private IEnumerable<int> Ports => _terminals.Opened.Select(static o => o.Api.Port);

    [Fact]
    public Task A_dial_after_the_link_moved_goes_to_the_new_port() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add();
        using var terminal = Open();
        link.Say(FakeTerminals.Frame);
        link.Say(Ping);
        await Until(() => _terminals.Sent.Count == 1);

        _port = 5001;
        link.Break();
        await Until(() => _terminals.Opened.Count == 2);

        Assert.Equal([5000, 5001], Ports);
    });

    [Fact]
    public Task A_port_that_moves_while_the_old_one_is_dialled_is_dialled_too() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _terminals.AddNothing();
        var next = _terminals.Add();
        _terminals.Dialled = _ => _port = _terminals.Opened.Count == 2 ? 5001 : _port;
        using var terminal = Open();
        var window = Show(terminal);
        link.Say(FakeTerminals.Frame);
        link.Say(Ping);
        await Until(() => _terminals.Sent.Count == 1);

        link.Break();
        next.Say(FakeTerminals.Frame);
        next.Say(Ping);
        await Until(() => _terminals.Sent.Count == 2 || terminal.Streaming.IsCompleted);

        Assert.Equal([5000, 5000, 5001], Ports);
        Assert.False(terminal.Streaming.IsCompleted);
        window.Close();
    });

    [Fact]
    public Task A_lost_connection_is_dialled_once_more_and_never_says_that_the_session_ended() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        link.Say(FakeTerminals.Frame);

        link.Break();
        await Until(() => terminal.Streaming.IsCompleted);

        Assert.Equal(2, _terminals.Opened.Count);
        Assert.Contains("The live view stopped.", Words(terminal), StringComparer.Ordinal);
        Assert.DoesNotContain("This session ended.", Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_session_that_ended_is_still_said_to_have_ended() => OnUi(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add(closeCode: 4016);
        using var terminal = Open();
        var window = Show(terminal);
        link.Say(FakeTerminals.Frame);

        _port = 5001;
        link.Break();
        await Until(() => terminal.Streaming.IsCompleted);

        Assert.Contains("This session ended.", Words(terminal), StringComparer.Ordinal);
        Assert.Equal(2, _terminals.Opened.Count);
        window.Close();
    });

    [Fact]
    public Task A_key_typed_before_the_move_goes_out_once() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        link.Say(FakeTerminals.Frame);
        var type = terminal.View.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(AutomationProperties.GetName(b), "Type", StringComparison.Ordinal));
        await Until(() => type.IsEffectivelyEnabled);
        type.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput("l");

        _port = 5001;
        link.Break();
        next.Say(FakeTerminals.Frame);
        next.Say(Ping);
        await Until(() => _terminals.Sent.Count == 2);

        Assert.Equal(["""{"t":"key","text":"l"}""", """{"t":"pong"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    // why: the app's own tabs and the app's own socket, so none of them may keep the address it first got
    [Theory]
    [InlineData("sheet")]
    [InlineData("Live Wall")]
    [InlineData("Mate")]
    public Task Every_place_with_a_terminal_dials_the_new_port(string place) => OnUi(async () =>
    {
        using var old = Listen(out var before);
        using var moved = Listen(out var after);
        var address = before;
        using var sindri = new CannedSindri();
        sindri.On("GET /sindri/mate", """{"state":"running","session":"snd-mate"}""");
        sindri.On("GET /sindri/sessions", """{"sessions":[{"ref":"codex/abc","provider":"codex","providerLabel":"Codex","id":"abc","idKnown":true,"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":null,"pid":null}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");
        using var http = new HttpClient(sindri);
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
        await secrets.Save(computer.Id, new StoredLink { Credential = new DeviceCredential("device-secret") }, Token);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var context = new PhoneTabContext(computer, RemoteSindri.Client(http, secrets, computer.Id, clock), () => address, new FakeAppLock(), secrets, clock, static _ => { });
        using var shown = await Make(place, context);
        using var first = await Accept(old);
        await Draw(first);

        address = after;
        await first.CloseOutputAsync(WebSocketCloseStatus.InternalServerError, statusDescription: null, Token);   // any code the computer has no meaning for is a break
        using var second = await Accept(moved);

        Assert.Equal(WebSocketState.Open, second.State);
    });

    private static async Task<IDisposable> Make(string place, PhoneTabContext context)
    {
        switch (place)
        {
            case "Live Wall":
                var wall = PhoneWallViewModel.For(context);
                wall.Show();
                await wall.Refresh(Token);
                return wall;
            case "Mate":
                var mate = PhoneMateViewModel.For(context);
                mate.Shown(on: true);
                await mate.Refresh(Token);
                return mate;
            default:
                return PhoneTerminal.For(context)(new WallTarget("claude-code", "s1"));
        }
    }

    private static HttpListener Listen(out Uri api)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var listener = new HttpListener();
        api = RemoteSindri.Address(port);
        listener.Prefixes.Add(api.AbsoluteUri);
        listener.Start();
        return listener;
    }

    // Takes the dial and its hello.
    private static async Task<WebSocket> Accept(HttpListener listener)
    {
        var context = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(5), Token);
        var socket = (await context.AcceptWebSocketAsync(subProtocol: null)).WebSocket;
        _ = await socket.ReceiveAsync(new byte[4096], Token);
        return socket;
    }

    // A picture, then a ping: the pong says that the phone has drawn.
    private static async Task Draw(WebSocket socket)
    {
        await socket.SendAsync(Encoding.UTF8.GetBytes(FakeTerminals.Frame), WebSocketMessageType.Text, endOfMessage: true, Token);
        await socket.SendAsync(Encoding.UTF8.GetBytes(Ping), WebSocketMessageType.Text, endOfMessage: true, Token);
        _ = await socket.ReceiveAsync(new byte[4096], Token).WaitAsync(TimeSpan.FromSeconds(5), Token);
    }
}
