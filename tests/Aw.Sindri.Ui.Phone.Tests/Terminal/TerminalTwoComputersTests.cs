using System.Net;
using System.Net.WebSockets;
using System.Text;
using Avalonia.Headless;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A terminal of one computer asks where its own computer's link is, also after the person picked another one.</summary>
[Trait("Lane", "unit")]
public sealed class TerminalTwoComputersTests
{
    private const string Ping = """{"t":"ping"}""";

    private static readonly WallTarget _session = new("claude-code", "s1");

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));
    private readonly FakeTerminals _terminals = new();
    private PhoneTabContext? _studio;
    private readonly List<PhoneTabContext> _made = [];

    // why: in the constructor, since the rig's own run already asks for the app
    public TerminalTwoComputersTests()
    {
        _rig.Tabs = [.. PhoneTabs.All.Select((kind, i) => i > 0 ? kind : kind with
        {
            Make = context =>
            {
                _made.Add(context);
                _studio ??= context;
                return kind.Make(context);
            },
        })];
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalTwoComputersTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    // The app with the first computer's tabs up, and what those tabs were made from.
    private async Task<HomeViewModel> AtStudio()
    {
        await _rig.Known(PhoneRig.Studio);
        if (_rig.App.Screen is LockViewModel locked)
        {
            await locked.Unlock.Run();
        }

        await _rig.Tap();
        return await _rig.Until<HomeViewModel>();
    }

    // A session's terminal over the tabs, as a card opens it, with its first picture drawn.
    private async Task<FakeTerminals.FakeLink> Sheet()
    {
        var link = _terminals.Add();
        _ = _terminals.Add();
        _studio!.Show(new PhonePage("s1", new TerminalSheet(() => new PhoneTerminal(_terminals, _studio.Address, _session, _rig.Clock)), static () => new object()));
        link.Say(FakeTerminals.Frame);
        link.Say(Ping);
        await _rig.Until(() => _terminals.Sent.Count == 1);
        return link;
    }

    private bool AtWork() => _rig.App.Screen is HomeViewModel home && string.Equals(home.Name, "work laptop", StringComparison.Ordinal);

    private IEnumerable<int> Ports => _terminals.Opened.Select(static o => o.Api.Port);

    // why: no view here. The tabs' own drop would close a real terminal at a moment that a test can't choose, and the dial is what matters
    [Fact]
    public void A_break_as_the_other_computer_connects_never_dials_its_port() => _rig.Run(async () =>
    {
        var home = await AtStudio();
        await _rig.Known(PhoneRig.Work);
        var link = _terminals.Add();
        _ = _terminals.Add();
        using var closed = new CancellationTokenSource();
        var run = LiveStream.Run(
            _terminals,
            () => new TerminalOpen(_studio!.Address(), _session.Provider, _session.Id, Cols: 200, Rows: 200),
            new LiveEvents(static (_, _) => { }, static (_, _) => { }, static () => { }, static _ => { }, _rig.Clock),
            drawnBefore: false,
            closed.Token);
        link.Say(FakeTerminals.Frame);
        link.Say(Ping);
        await _rig.Until(() => _terminals.Sent.Count == 1);
        await home.OpenComputers.Run();
        _rig.Gate.PauseAt(FakeStep.Open);
        var second = _rig.Tap(row: 1);
        await _rig.Gate.Reached(FakeStep.Open);

        // why: the UI thread is held until the other link is up, so the break is told before the app hears of that link
        link.Break();
        _ = SpinWait.SpinUntil(static () => false, TimeSpan.FromMilliseconds(200));   // the break reaches the UI thread's queue
        _rig.Gate.Release(FakeStep.Open);
        Assert.True(SpinWait.SpinUntil(() => _rig.App.Session.StateOf(PhoneRig.Work.Id).Phase == LinkPhase.Connected, TimeSpan.FromSeconds(10)));
        await _rig.Until(() => _terminals.Opened.Count > 1);
        var ports = Ports.ToList();
        var others = _rig.App.Session.StateOf(PhoneRig.Work.Id).LocalPort!.Value;
        await closed.CancelAsync();
        await second;
        await ((Task)run).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);   // it ends by the cancel, or by the empty queue

        // the first computer's link is closed by now, so there is no port of its own to ask for: what counts is that the other's is never one
        Assert.DoesNotContain(others, ports);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_break_while_the_other_computer_is_not_up_dials_the_same_computer_again(bool asksFingerprint) => OnUi(async () =>
    {
        var home = await AtStudio();
        var link = await Sheet();
        var mine = _terminals.Opened[0].Api.Port;
        await home.OpenComputers.Run();
        Task second;
        if (asksFingerprint)
        {
            second = _rig.Tap(row: 1);
            _ = await _rig.Until<FingerprintViewModel>();
        }
        else
        {
            await _rig.Known(PhoneRig.Work);
            _rig.Gate.PauseAt(FakeStep.Open);
            second = _rig.Tap(row: 1);
            await _rig.Gate.Reached(FakeStep.Open);
        }

        link.Break();
        await _rig.Until(() => _terminals.Opened.Count > 1);

        Assert.Equal([mine, mine], Ports);
        Assert.Equal(mine, _studio!.Address().Port);   // every other read of the tabs asks the same function
        if (!asksFingerprint)
        {
            _rig.Gate.Release(FakeStep.Open);
        }

        await second;
    });

    // why: a computer's tabs are made anew each time it is opened, and "Fit to phone" must outlive them
    [Fact]
    public Task A_computer_opened_again_keeps_the_choices_for_Fit_to_phone() => OnUi(async () =>
    {
        var home = await AtStudio();
        await _rig.Known(PhoneRig.Work);
        await home.OpenComputers.Run();

        await _rig.Tap(row: 1);
        await _rig.Until(() => AtWork());

        Assert.True(_made.Count > 1);
        Assert.All(_made, c => Assert.Same(_made[0].Fits, c.Fits));
    });

    [Fact]
    public Task After_the_switch_the_first_computers_terminal_does_not_dial() => OnUi(async () =>
    {
        var home = await AtStudio();
        await _rig.Known(PhoneRig.Work);
        var link = await Sheet();
        await home.OpenComputers.Run();

        await _rig.Tap(row: 1);
        await _rig.Until(() => AtWork());
        await _rig.Until(() => link.Disposed);
        link.Break();
        await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Token);

        _ = Assert.Single(_terminals.Opened);
    });

    // why: the terminal is held by the test, so it outlives the tabs: the longest that a dial of it can come after the switch.
    // The first computer's link closes on the side, so both orders are held: its port is still the address at the break, or is gone.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Nothing_of_one_computer_reaches_the_other(bool stillClosing) => OnUi(async () =>
    {
        var (mineListener, mine) = Loopback.Listen();
        var (otherListener, other) = Loopback.Listen();
        using var first = mineListener;
        using var second = otherListener;
        _rig.Transport.PortOfNextForward = mine.Port;
        var home = await AtStudio();
        await _rig.Known(PhoneRig.Work);
        using var closing = HoldTheClose(stillClosing);
        using var terminal = (PhoneTerminal)PhoneTerminal.For(_studio!)(_session);
        using var socket = await Drawn(first);
        await home.OpenComputers.Run();
        _rig.Transport.PortOfNextForward = other.Port;
        await _rig.Tap(row: 1);
        await _rig.Until(() => AtWork() && (stillClosing || _studio!.Address().Port == 0));
        Assert.Equal(stillClosing ? mine.Port : 0, _studio!.Address().Port);
        var reached = second.GetContextAsync();
        var again = first.GetContextAsync();

        await socket.CloseOutputAsync(WebSocketCloseStatus.InternalServerError, statusDescription: null, Token);
        await UntilTheStreamEnds(terminal, again, reached);

        var got = string.Empty;
        if (reached.IsCompletedSuccessfully)
        {
            var request = (await reached).Request;
            got = $"{request.Url} with '{request.Headers["X-Sindri-Token"]}'";
        }

        Assert.False(reached.IsCompleted, "the other computer was dialled: " + got);
        Assert.Equal(stillClosing, again.IsCompletedSuccessfully);
        closing.Set();
    });

    // The connected computer's link stops half way through its close until the test sets this. Its wait is bounded, so a failed test ends too.
    private ManualResetEventSlim HoldTheClose(bool held)
    {
        var closing = new ManualResetEventSlim(initialState: !held);
        _rig.Transport.Sessions.Single(static s => !s.Disposed).OnDispose = () => closing.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
        return closing;
    }

    // Takes the dial and its hello, draws a picture, and waits for the pong that says the phone has drawn it.
    private static async Task<WebSocket> Drawn(HttpListener listener)
    {
        var dial = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
        var socket = (await dial.AcceptWebSocketAsync(subProtocol: null)).WebSocket;
        _ = await socket.ReceiveAsync(new byte[4096], Token);
        await socket.SendAsync(Encoding.UTF8.GetBytes(FakeTerminals.Frame), WebSocketMessageType.Text, endOfMessage: true, Token);
        await socket.SendAsync(Encoding.UTF8.GetBytes(Ping), WebSocketMessageType.Text, endOfMessage: true, Token);
        _ = await socket.ReceiveAsync(new byte[4096], Token).WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);
        return socket;
    }

    // A dial that comes back to the first computer is told that the session is gone: unanswered, it would wait for the connect's own limit of 15 s.
    private static async Task UntilTheStreamEnds(PhoneTerminal terminal, Task<HttpListenerContext> again, Task reached)
    {
        if (await Task.WhenAny(again, reached, terminal.Streaming).WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token) == again)
        {
            var response = (await again).Response;
            response.StatusCode = (int)HttpStatusCode.NotFound;
            response.Close();
        }

        _ = await Task.WhenAny(reached, terminal.Streaming).WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, Token);
    }
}
