using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>A fold made while the Wall is off the screen: it dials only what the new width shows, and closes none of what it dialled.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallTabFoldTests
{
    private const double Closed = 381;
    private const double Open = 866;

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]   // the terminal still waits in the pool
    public Task Coming_to_the_wall_after_closing_the_phone_on_another_tab_dials_one_terminal(bool waits, int dialled) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dials = new List<SilentTerminal>();
            using var wall = Wall(dials);
            var (window, home) = Show(wall);
            home.Tab = "Wall";
            await wall.Refresh(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, wall.Panes.Count);
            home.Tab = "First";
            Dispatcher.UIThread.RunJobs();
            Forget(wall, waits);
            (window.Width, window.Height) = (Closed, 678);
            Dispatcher.UIThread.RunJobs();
            var before = dials.Count;

            home.Tab = "Wall";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((dialled, 0, 1), Since(dials, before, wall));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    // why: the fold and the tap on the tab, with no layout between them
    [Fact]
    public Task A_fold_in_the_same_turn_as_the_tab_switch_dials_one_terminal() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dials = new List<SilentTerminal>();
            using var wall = Wall(dials);
            var (window, home) = Show(wall);
            home.Tab = "Wall";
            await wall.Refresh(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            home.Tab = "First";
            Dispatcher.UIThread.RunJobs();
            Forget(wall);
            var before = dials.Count;

            ((PhoneView)window.Content!).Width = Closed;
            home.Tab = "Wall";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((1, 0, 1), Since(dials, before, wall));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(new[] { Closed, Open }, 2)]
    [InlineData(new[] { Closed, Open, Closed }, 1)]
    public Task Folds_quickly_after_each_other_dial_what_the_last_width_shows(double[] widths, int panes) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dials = new List<SilentTerminal>();
            using var wall = Wall(dials);
            var (window, home) = Show(wall);
            home.Tab = "Wall";
            await wall.Refresh(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            home.Tab = "First";
            Dispatcher.UIThread.RunJobs();
            Forget(wall);
            var before = dials.Count;

            foreach (var width in widths)
            {
                ((PhoneView)window.Content!).Width = width;
            }

            home.Tab = "Wall";
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((panes, 0, panes), Since(dials, before, wall));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("Wall", false)]
    [InlineData("First", false)]
    [InlineData("Wall", true)]
    [InlineData("First", true)]
    public Task A_fold_under_the_cover_or_the_lock_dials_one_terminal(string tab, bool locks) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dials = new List<SilentTerminal>();
            using var wall = Wall(dials);
            var (rig, window, home) = await Connected(wall);
            Assert.Equal(2, wall.Panes.Count);
            home.Tab = tab;
            Dispatcher.UIThread.RunJobs();

            await rig.App.Leave();
            var before = dials.Count;
            window.Width = Closed;
            Dispatcher.UIThread.RunJobs();
            if (locks)
            {
                rig.Clock.Advance(TimeSpan.FromMinutes(6));
            }

            await rig.App.Return();
            if (locks)
            {
                await rig.On<LockViewModel>().Unlock.Run();
            }

            await rig.Until(() => home.IsLive, clock: true);
            Dispatcher.UIThread.RunJobs();
            home.Tab = "Wall";
            Dispatcher.UIThread.RunJobs();

            Assert.Same(home, rig.App.Screen);
            Assert.Equal((1, 0, 1), Since(dials, before, wall));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    // why: the tabs come back in a new view, after the kept pictures of the lost link were on the old one
    [Fact]
    public Task A_fold_on_the_computers_list_after_a_lost_link_dials_one_terminal() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dials = new List<SilentTerminal>();
            using var wall = Wall(dials);
            var (rig, window, home) = await Connected(wall);
            rig.Machine.Reachable = false;
            rig.Transport.Drop();
            await rig.Until(() => home.OffersRetry, clock: true);
            await home.OpenComputers.Run();
            Dispatcher.UIThread.RunJobs();
            window.Width = Closed;
            Dispatcher.UIThread.RunJobs();
            var before = dials.Count;

            rig.Machine.Reachable = true;
            var tap = rig.Tap();
            Dispatcher.UIThread.RunJobs();
            await tap;
            await rig.Until(() => home.IsLive, clock: true);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(home, rig.App.Screen);
            Assert.Equal((1, 0, 1), Since(dials, before, wall));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    // why: the link came back by itself under the computers list, where no view says how wide the phone is now
    [Fact]
    public Task A_link_that_comes_back_under_the_computers_list_dials_after_the_fold() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallTabFoldTests).Assembly).Dispatch(
        async () =>
        {
            var dials = new List<SilentTerminal>();
            using var wall = Wall(dials);
            var (rig, window, home) = await Connected(wall);
            rig.Machine.Reachable = false;
            rig.Transport.Drop();
            await rig.Until(() => !home.IsLive, clock: true);
            await home.OpenComputers.Run();
            Dispatcher.UIThread.RunJobs();
            window.Width = Closed;
            Dispatcher.UIThread.RunJobs();
            var before = dials.Count;

            rig.Machine.Reachable = true;
            await rig.Until(() => home.IsLive, clock: true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, dials.Count);
            await rig.Tap();
            Dispatcher.UIThread.RunJobs();

            Assert.Same(home, rig.App.Screen);
            Assert.Equal((1, 0, 1), Since(dials, before, wall));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    // the open phone with its real screens, connected, on the wall
    private static async Task<(PhoneRig Rig, Window Window, HomeViewModel Home)> Connected(PhoneWallViewModel wall)
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true))
        {
            Tabs = [new PhoneTabKind("First", static _ => new Blank(), static () => new Panel()), new PhoneTabKind("Wall", _ => wall, static () => new PhoneWallView())],
        };
        await rig.Known(PhoneRig.Studio);
        var window = new Window { Width = Open, Height = 669, Content = new PhoneView { DataContext = rig.App } };
        window.Show();
        if (rig.App.Screen is LockViewModel locked)
        {
            await locked.Unlock.Run();
        }

        await rig.Tap();
        var home = await rig.Until<HomeViewModel>();
        await rig.Until(() => home.IsLive, clock: true);
        Dispatcher.UIThread.RunJobs();
        home.Tab = "Wall";
        Dispatcher.UIThread.RunJobs();
        return (rig, window, home);
    }

    // the warm terminals end, unless they wait, so that what comes next has to dial
    private static void Forget(PhoneWallViewModel wall, bool waits = false)
    {
        wall.Reachable(waits);
        wall.Reachable(on: true);
    }

    // the terminals dialled since, how many of those are closed again, and the panes that show
    private static (int Dialled, int Closed, int Panes) Since(List<SilentTerminal> dials, int before, PhoneWallViewModel wall) =>
        (dials.Count - before, dials.Skip(before).Count(static t => t.IsClosed), wall.Panes.Count);

    private static PhoneWallViewModel Wall(List<SilentTerminal> dials)
    {
        SessionRowView[] sessions = [Session("a"), Session("b")];
        return new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            _ =>
            {
                var terminal = new SilentTerminal();
                dials.Add(terminal);
                return terminal;
            });
    }

    // the open phone, on a connected computer with the wall as its second tab
    private static (Window Window, HomeViewModel Home) Show(PhoneWallViewModel wall)
    {
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            _ => [new PhonePage("First", new Blank(), static () => new Panel()), new PhonePage("Wall", wall, static () => new PhoneWallView())]);
        home.Follow(LinkState.Connected(7415));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = new Window { Width = Open, Height = 669, Content = view };
        window.Show();
        return (window, home);
    }

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: "session " + id, Pid: null);

    private sealed class SilentTerminal : IWallTerminal
    {
        public Control View { get; } = new Border();

        public bool IsClosed { get; private set; }

        public void Dispose() => IsClosed = true;
    }

    private sealed class Blank : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public void Shown(bool on)
        {
        }
    }
}
