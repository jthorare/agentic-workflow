using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The wall drawn at the iPhone Duo's two usable sizes, with its real terminal views.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallViewTests
{
    private const string Frame = """{"t":"frame","seq":1,"rows":["$ dotnet test","  total: 42","  failed: 0","  succeeded: 42","","> Fix the login timeout","  Reading the retry code","  in the sample app"],"cursor":{"x":0,"y":7},"w":40,"h":8,"inMode":0,"alt":0,"dead":0}""";

    [Theory]
    [InlineData("closed", 381, 678, 1)]
    [InlineData("open", 866, 669, 2)]
    public Task The_wall_fits_the_phone(string name, int width, int height, int panes) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallViewTests).Assembly).Dispatch(
        async () =>
        {
            var terminals = new FakeTerminals();
            var links = new[] { terminals.Add(), terminals.Add(), terminals.Add() };
            SessionRowView[] sessions = [Session("sample-api", "running"), Session("sample-web", "asking"), Session("sample-docs", "idle")];
            using var wall = new PhoneWallViewModel(
                _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(sessions.Length, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                target => new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), target));
            var window = new Window { Width = width, Height = height, Content = new PhoneWallView { DataContext = wall } };
            window.Show();
            wall.Show();
            await wall.Refresh(TestContext.Current.CancellationToken);
            foreach (var link in links)
            {
                link.Say(Frame);
            }

            for (var i = 0; i < 100; i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(2, TestContext.Current.CancellationToken);
            }

            Assert.Equal(panes, window.GetVisualDescendants().OfType<TerminalPaneControl>().Count(static p => p.IsEffectivelyVisible));
            // every state has a dot somebody can see, the shown panes' pills stand out, and each pane says whose it is
            Assert.All(window.GetVisualDescendants().OfType<Ellipse>(), static dot => Assert.NotNull(dot.Fill));
            var pills = window.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("pill"))
                .Select(static b => ((ISolidColorBrush)b.GetVisualDescendants().OfType<ContentPresenter>().First().Background!).Color).ToList();
            Assert.Equal(sessions.Length, pills.Count);
            Assert.Equal(panes, pills.Count(c => c == pills[0]));
            Assert.NotEqual(pills[0], pills[^1]);
            var words = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text).ToList();
            Assert.Contains("Running", words, StringComparer.Ordinal);
            Assert.Equal(panes == 2, words.Contains("Asking", StringComparer.Ordinal));
            FrameFile.Save(window, "phone-wall-" + name);
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(381, 678, "sample-web, Asking")]
    [InlineData(866, 669, "sample-web, Asking, selected")]
    public Task Each_pill_is_named_with_its_state_and_whether_it_is_picked(int width, int height, string second) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallViewTests).Assembly).Dispatch(
        async () =>
        {
            var terminals = new FakeTerminals();
            _ = new[] { terminals.Add(), terminals.Add(), terminals.Add() };
            SessionRowView[] sessions = [Session("sample-api", "running"), Session("sample-web", "asking"), Session("sample-docs", "idle")];
            using var wall = new PhoneWallViewModel(
                _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(sessions.Length, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                target => new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), target));
            var window = new Window { Width = width, Height = height, Content = new PhoneWallView { DataContext = wall } };
            window.Show();
            wall.Show();
            await wall.Refresh(TestContext.Current.CancellationToken);
            await Settle();

            Assert.Equal(
                ["sample-api, Running, selected", second, "sample-docs, Idle"],
                window.GetVisualDescendants().OfType<Button>().Where(static b => b.Classes.Contains("pill")).Select(static b => AutomationProperties.GetName(b)),
                StringComparer.Ordinal);
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("closed", 381, 678)]
    [InlineData("open", 866, 669)]
    public Task While_the_computer_is_away_the_wall_keeps_its_picture_and_takes_no_key(string name, int width, int height) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallViewTests).Assembly).Dispatch(
        async () =>
        {
            var terminals = new FakeTerminals();
            var links = new[] { terminals.Add(), terminals.Add() };
            SessionRowView[] sessions = [Session("sample-api", "running"), Session("sample-web", "running")];
            using var wall = new PhoneWallViewModel(
                _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(sessions.Length, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                target => new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), target));
            var window = new Window { Width = width, Height = height, Content = new PhoneWallView { DataContext = wall } };
            window.Show();
            wall.Show();
            await wall.Refresh(TestContext.Current.CancellationToken);
            foreach (var link in links)
            {
                link.Say(Frame);
            }

            await Settle();
            var drawn = window.GetVisualDescendants().OfType<TerminalPaneControl>().ToList();
            await Type(window, "a");
            Assert.Contains(window.GetVisualDescendants().OfType<Ellipse>(), dot => ReferenceEquals(Green(window), dot.Fill));
            var sent = terminals.Sent.Count;
            Assert.True(sent > 0, "a live terminal takes the key");
            var places = drawn.Select(p => p.TranslatePoint(default, window)).ToList();

            wall.Keep(picture: true);
            wall.Shown(on: false);
            await Settle();
            Assert.Equal(places, drawn.Select(p => p.TranslatePoint(default, window)));
            await Type(window, "b");

            Assert.Equal(sent, terminals.Sent.Count);
            Assert.All(links.Take(drawn.Count), static link => Assert.True(link.Disposed));
            Assert.Equal(drawn, window.GetVisualDescendants().OfType<TerminalPaneControl>().Where(static p => p.IsEffectivelyVisible));
            Assert.All(window.GetVisualDescendants().OfType<Ellipse>(), dot => Assert.NotSame(Green(window), dot.Fill));
            FrameFile.Save(window, "phone-wall-away-" + name);
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    [Fact]
    public Task A_picture_offers_no_retry_of_its_own_and_nothing_moves() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallViewTests).Assembly).Dispatch(
        async () =>
        {
            var terminals = new FakeTerminals();
            _ = terminals.Add(closeCode: 4019);
            SessionRowView[] sessions = [Session("sample-api", "running")];
            using var wall = new PhoneWallViewModel(
                _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(1, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                target => new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), target));
            var window = new Window { Width = 381, Height = 678, Content = new PhoneWallView { DataContext = wall } };
            window.Show();
            wall.Show();
            await wall.Refresh(TestContext.Current.CancellationToken);
            await Settle();
            var retry = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => string.Equals(b.Content as string, "Try again", StringComparison.Ordinal) && b.IsEffectivelyVisible);
            var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
            var place = pane.TranslatePoint(default, window);

            wall.Keep(picture: true);
            wall.Shown(on: false);
            await Settle();

            Assert.Equal(0, retry.Opacity);
            Assert.Equal(place, pane.TranslatePoint(default, window));
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task In_the_frame_of_the_computer_the_picture_is_dimmed_and_the_keyboard_goes(int width, int height) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallViewTests).Assembly).Dispatch(
        async () =>
        {
            var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make("8-live-wall"));
            var window = new Window { Width = width, Height = height, Content = new HomeView { DataContext = home } };
            window.Show();
            await Settle();
            await Type(window, "a");
            _ = Assert.IsType<TextBox>(window.FocusManager?.GetFocusedElement());

            home.Follow(LinkState.Reconnecting(1));
            await Settle();

            var page = window.GetVisualDescendants().OfType<DockPanel>().Single(static d => d.Name == "TabPage");
            Assert.Equal((false, 0.4), (page.IsEffectivelyEnabled, page.Opacity));
            Assert.Contains(page.GetVisualDescendants().OfType<TerminalPaneControl>(), static p => p.IsEffectivelyVisible);
            Assert.Null(window.FocusManager?.GetFocusedElement());
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    private static object? Green(Window window) => Application.Current!.TryGetResource("Brush.Success", window.ActualThemeVariant, out var brush) ? brush : null;

    // the first terminal's box, which is what a tap on it would give the keyboard
    private static async Task Type(Window window, string key)
    {
        _ = window.GetVisualDescendants().OfType<TextBox>().First().Focus();
        window.KeyTextInput(key);
        await Settle();
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 100; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(0, "b")]     // already at the right end of the text: the drag turns the page
    [InlineData(300, "a")]   // text is left to pan to: the drag pans, the session stays
    public Task A_sideways_drag_changes_session_only_when_there_is_nothing_left_to_pan(int hidden, string shows) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallViewTests).Assembly).Dispatch(
        async () =>
        {
            SessionRowView[] sessions = [Session("a", "running"), Session("b", "running")];
            var opened = new List<string>();
            var panes = new List<ScrollViewer>();
            using var wall = new PhoneWallViewModel(
                _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                target =>
                {
                    opened.Add(target.Id);
                    var terminal = new WideTerminal(681);
                    panes.Add((ScrollViewer)terminal.View);
                    return terminal;
                });
            var window = new Window { Width = 381, Height = 678, Content = new PhoneWallView { DataContext = wall } };
            window.Show();
            wall.Show();
            await wall.Refresh(TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();

            // Set the remaining distance from the actual viewport, which excludes the pane margins.
            var pane = Assert.Single(panes);
            var end = pane.Extent.Width - pane.Viewport.Width;
            pane.Offset = new Vector(end - hidden, 0);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(hidden, end - pane.Offset.X);

            window.MouseDown(new Point(300, 400), MouseButton.Left);
            window.MouseUp(new Point(100, 400), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(shows, opened[^1]);
            window.Close();
            return true;
        },
        TestContext.Current.CancellationToken);

    private sealed class WideTerminal(double width) : IWallTerminal
    {
        public Control View { get; } = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new Border { Width = width, Height = 200 },
        };

        public void Dispose()
        {
        }
    }

    private static SessionRowView Session(string id, string state) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, state, Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: id, Pid: null);
}
