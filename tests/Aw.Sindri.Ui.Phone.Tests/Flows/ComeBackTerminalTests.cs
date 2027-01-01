using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.SessionPage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The tabs come back in a new view: a terminal that the old one showed moves to it.</summary>
[Trait("Lane", "integration")]
public sealed class ComeBackTerminalTests
{
    private const string LostLink = "a lost link, the computers list, the computer";
    private const string Lock = "the lock after its time";
    private const string Look = "a short look at the computers list";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));
    private readonly List<DrawnTerminal> _dials = [];

    [Theory]
    [InlineData(LostLink)]
    [InlineData(Lock)]
    [InlineData(Look)]
    public Task The_Mates_terminal_comes_back(string way) => OnUi(async () =>
    {
        using var mate = Mate();
        var (window, home) = await Connected(new PhoneTabKind("Mate", _ => mate, static () => new PhoneMateView()) { Beside = static () => new MateRowView() });
        await mate.Reload.Run();
        await _rig.Until(() => mate.OffersTerminal, clock: true);
        await mate.OpenTerminal.Run();
        await Shows(window, () => [mate.Mate.Pane]);

        await AwayAndBack(home, way);

        await Shows(window, () => [mate.Mate.Pane]);
        window.Close();
    });

    [Theory]
    [InlineData(LostLink)]
    [InlineData(Lock)]
    [InlineData(Look)]
    public Task A_sessions_terminal_comes_back(string way) => OnUi(async () =>
    {
        var computer = new FakeSession();
        using var page = new SessionTab(new WallTarget("claude-code", "s1"), computer, Dial, computer, _rig.Clock);
        var (window, home) = await OnPage(new PhonePage("Session", page, static () => new SessionPageView()));
        await Shows(window, () => [page.Screen]);

        await AwayAndBack(home, way);

        Assert.Same(page, home.Sheet?.Model);
        await Shows(window, () => [page.Screen]);
        window.Close();
    });

    [Theory]
    [InlineData(LostLink)]
    [InlineData(Lock)]
    [InlineData(Look)]
    public Task A_terminal_over_the_tabs_comes_back(string way) => OnUi(async () =>
    {
        using var sheet = new TerminalSheet(Dial);
        var (window, home) = await OnPage(new PhonePage("Terminal", sheet, static () => new TerminalSheetView()));
        await Shows(window, () => [sheet.View]);

        await AwayAndBack(home, way);

        await Shows(window, () => [sheet.View]);
        window.Close();
    });

    [Theory]
    [InlineData(LostLink)]
    [InlineData(Lock)]
    [InlineData(Look)]
    public Task The_Walls_terminals_and_their_buttons_come_back(string way) => OnUi(async () =>
    {
        using var wall = Wall();
        var (window, home) = await Connected(new PhoneTabKind("Wall", _ => wall, static () => new PhoneWallView()));
        await Shows(window, () => Drawn(wall));

        await AwayAndBack(home, way);

        await Shows(window, () => Drawn(wall));
        window.Close();
    });

    // why: nothing tries by itself any more, so the button says Retry. It starts the link again, and the last pictures stay meanwhile
    [Fact]
    public Task Retry_keeps_the_Walls_last_pictures() => OnUi(async () =>
    {
        _rig.KeepTrying = false;
        using var wall = Wall();
        var (window, home) = await Connected(new PhoneTabKind("Wall", _ => wall, static () => new PhoneWallView()));
        await Shows(window, () => Drawn(wall));
        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => home.CanRetry, clock: true);
        await Shows(window, () => Drawn(wall));

        var tapped = home.Retry.Run();
        await _rig.Until(() => tapped.IsCompleted, clock: true);
        await tapped;

        Assert.Same(home, _rig.App.Screen);
        await Shows(window, () => Drawn(wall));
        window.Close();
    });

    private static Control?[] Drawn(PhoneWallViewModel wall) =>
        wall.Panes.Count == 2 ? [.. wall.Panes.SelectMany(static p => new[] { p.View, p.Tools })] : [null];

    // every one of them is there, and stands in this window
    private async Task Shows(Window window, Func<Control?[]> controls)
    {
        await _rig.Until(
            () =>
            {
                Dispatcher.UIThread.RunJobs();
                return controls().All(c => c is not null && window.GetVisualDescendants().Contains(c));
            },
            clock: true);
    }

    private async Task AwayAndBack(HomeViewModel home, string way)
    {
        if (string.Equals(way, Lock, StringComparison.Ordinal))
        {
            await _rig.App.Leave();
            _rig.Clock.Advance(TimeSpan.FromMinutes(6));
            await _rig.App.Return();
            Dispatcher.UIThread.RunJobs();
            await _rig.On<LockViewModel>().Unlock.Run();
        }
        else
        {
            if (string.Equals(way, LostLink, StringComparison.Ordinal))
            {
                _rig.Machine.Reachable = false;
                _rig.Transport.Drop();
                await _rig.Until(() => home.OffersRetry, clock: true);
            }

            await home.OpenComputers.Run();
            Dispatcher.UIThread.RunJobs();
            _rig.Machine.Reachable = true;
            await _rig.Tap();
        }

        await _rig.Until(() => home.IsLive, clock: true);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(home, _rig.App.Screen);
    }

    private MateTab Mate()
    {
        static Task<Result<MateStatusView>> Status(CancellationToken _) => Task.FromResult<Result<MateStatusView>>(new MateStatusView("running", "snd-mate"));
        return new MateTab(
            new PhoneMateViewModel(Status, Status, Status, _ => Dial(), _rig.Clock),
            new ChatTalk(
                static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [])),
                static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
                _rig.Clock, MateChatWords.Subject), SampleMatePorts.Of(_rig.Clock));
    }

    private PhoneWallViewModel Wall()
    {
        SessionRowView[] sessions = [Session("a"), Session("b")];
        return new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            _ => Dial(),
            _rig.Clock);   // why: nothing but the wall's own timer reads here, and five real seconds are longer than Until waits on a fast computer
    }

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: "session " + id, Pid: null);

    private DrawnTerminal Dial()
    {
        var terminal = new DrawnTerminal();
        _dials.Add(terminal);
        return terminal;
    }

    // the open phone with its real screens, connected, on the given tab
    private async Task<(Window Window, HomeViewModel Home)> Connected(PhoneTabKind tab)
    {
        _rig.Tabs = [tab];
        await _rig.Known(PhoneRig.Studio);
        var window = new Window { Width = 866, Height = 669, Content = new PhoneView { DataContext = _rig.App } };
        window.Show();
        if (_rig.App.Screen is LockViewModel locked)
        {
            await locked.Unlock.Run();
        }

        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive, clock: true);
        Dispatcher.UIThread.RunJobs();
        return (window, home);
    }

    // as above, with a page over the tabs
    private async Task<(Window Window, HomeViewModel Home)> OnPage(PhonePage page)
    {
        Action<PhonePage>? show = null;
        var connected = await Connected(new PhoneTabKind(
            "First",
            context =>
            {
                show = context.Show;
                return new Blank();
            },
            static () => new Panel()));
        show!(page);
        return connected;
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ComeBackTerminalTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);

    private sealed class DrawnTerminal : IWallTerminal
    {
        private readonly Button _tools = new();

        public Control View { get; } = new Border();

        public Control? TakeTools() => _tools;

        public void Dispose()
        {
        }
    }

    private sealed class Blank : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
