using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The wall's swipe to the next session and the key row under its terminal: a drag on the keys is theirs.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallKeyRowTests
{
    private readonly FakeTerminals _terminals = new();

    // the second session for a drag to the right, so that there is one to go back to
    [Theory]
    [InlineData(1, false, false, -100)]
    [InlineData(1, true, false, 100)]
    [InlineData(1.5, true, false, 100)]
    [InlineData(1.5, false, true, -100)]
    public Task A_drag_that_starts_on_the_key_row_keeps_the_session(double text, bool second, bool atEnd, int by) => OnUi(text, async () =>
    {
        var (wall, window) = await Shown(second);
        using var shown = wall;
        var row = Row(window);
        row.Offset = new Vector(atEnd ? row.Extent.Width : 0, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(text > 1, row.Extent.Width > row.Viewport.Width + 0.5);

        Drag(window, row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value, by);

        Assert.Same(row, Row(window));
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task A_drag_on_the_terminal_still_changes_the_session(double text) => OnUi(text, async () =>
    {
        var (wall, window) = await Shown(second: false);
        using var shown = wall;
        var row = Row(window);

        var screen = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single().FindAncestorOfType<ScrollViewer>()!;
        screen.Offset = new Vector(screen.Extent.Width, 0);   // nothing left to pan to, so the drag is the wall's
        Dispatcher.UIThread.RunJobs();

        Drag(window, new Point(250, 300), -150);

        Assert.NotSame(row, Row(window));
        window.Close();
    });

    private static KeyRow Row(Window window) => Assert.Single(window.GetVisualDescendants().OfType<KeyRow>());

    private static void Drag(Window window, Point from, int by)
    {
        var finger = window.TouchBegin(from);
        for (var step = 1; step <= 20; step++)
        {
            window.TouchMove(finger, from + new Point(by * step / 20d, 0));
        }

        window.TouchEnd(finger, from + new Point(by, 0));
        Dispatcher.UIThread.RunJobs();
    }

    // The closed phone's wall over two sessions, its terminal's picture live.
    private async Task<(PhoneWallViewModel Wall, Window Window)> Shown(bool second)
    {
        for (var i = 0; i < 4; i++)
        {
            _terminals.Add().Say(FakeTerminals.Frame);
        }

        SessionRowView[] sessions = [Session("a"), Session("b")];
        var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList(sessions, [], [], new SessionListCounts(2, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            target => new PhoneTerminal(_terminals, static () => RemoteSindri.Address(5000), target));
        var window = new Window { Width = 381, Height = 678, Content = new PhoneWallView { DataContext = wall } };
        window.Show();
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        if (second)
        {
            wall.Step(1);
        }

        for (var i = 0; i < 500 && !Live(window); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(Live(window), "the picture never went live");
        return (wall, window);
    }

    private static bool Live(Window window) => window.GetVisualDescendants().OfType<KeyRow>().Any(static r => r.IsEffectivelyEnabled)
        && window.GetVisualDescendants().OfType<TerminalPaneControl>().Any(static p => p.Bounds.Width > 100);

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch, new SessionFocusView("none", Possible: false, Why: null),
        Title: id, Pid: null);

    private static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallKeyRowTests).Assembly).Dispatch(
        async () =>
        {
            PhoneTextScale.Apply(Application.Current!.Resources, text);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(Application.Current!.Resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
