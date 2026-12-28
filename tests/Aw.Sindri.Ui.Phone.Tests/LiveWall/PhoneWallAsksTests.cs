using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>A pane of a session that waits says in which repo, and what for.</summary>
[Trait("Lane", "integration")]
public sealed class PhoneWallAsksTests
{
    private const double Largest = 53d / 17;   // iOS's body at its largest setting over its default

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // why: the line lies over the terminal's top. A line that took height would give the computer's window other rows at each question
    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, Largest)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, Largest)]
    public Task A_question_changes_no_rows_of_the_computer_s_window(int width, int height, double text) => WallScreen.OnUi(text, async () =>
    {
        using var wall = await WallScreen.Show(40, width, height);
        var quiet = wall.Sessions;
        Fit(wall);
        var size = Assert.Single(Sizes(wall));
        var room = Room(wall);

        wall.Sessions = [Waiting(quiet[0]), quiet[1]];
        await wall.Read();
        var line = Assert.Single(Lines(wall.Window));
        Assert.Equal(room, Room(wall));
        Assert.Equal([size], Sizes(wall), StringComparer.Ordinal);
        var covered = wall.Area(line).Bottom - wall.Area(wall.Panes()[0]).Top;
        Assert.True(covered <= room / 2, string.Create(CultureInfo.InvariantCulture, $"the line covers {covered} of {room}"));
        FrameFile.Save(wall.Window, string.Create(CultureInfo.InvariantCulture, $"phone-wall-asks-{width}-{text * 10:0}"));

        wall.Sessions = quiet;
        await wall.Read();
        Assert.Empty(Lines(wall.Window));
        Assert.Equal(room, Room(wall));
        Assert.Equal([size], Sizes(wall), StringComparer.Ordinal);
    });

    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, Largest)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, Largest)]
    public Task Fit_asks_for_the_same_rows_during_a_question(int width, int height, double text) => WallScreen.OnUi(text, async () =>
    {
        using var quiet = await WallScreen.Show(40, width, height);
        Fit(quiet);
        using var asking = await WallScreen.Show(40, width, height);
        asking.Sessions = [Waiting(asking.Sessions[0]), asking.Sessions[1]];
        await asking.Read();

        Fit(asking);

        Assert.Equal(Sizes(quiet), Sizes(asking), StringComparer.Ordinal);
    });

    // why: the line must not lie over what is being typed at
    [Fact]
    public Task While_the_terminal_is_typed_in_the_line_is_away() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        wall.Sessions = [Waiting(wall.Sessions[0]), wall.Sessions[1]];
        await wall.Read();

        _ = wall.Window.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible).Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Lines(wall.Window));
    });

    [Theory]
    [InlineData("approval", "Bash", "acme/shop", "shop · Approve Bash?", "In shop. Waits for your approval: Bash")]
    [InlineData("approval", null, null, "Needs your approval", "Waits for your approval")]
    [InlineData("input", null, "shop", "shop · Answer a question", "In shop. Waits for your answer")]
    [InlineData("auth", null, null, "Sign in", "Waits for a sign-in")]
    [InlineData("something-new", null, null, "Needs you", "Waits for you")]
    public Task The_line_and_what_a_screen_reader_says(string reason, string? tool, string? repo, string shown, string spoken) => WallScreen.OnUi(1, async () =>
    {
        using var screen = await Show(Session("asking", reason, tool, repo));

        var line = Assert.Single(Lines(screen.Window));
        Assert.Equal((shown, spoken), (line.Text, AutomationProperties.GetName(line)));
    });

    // why: an older Sindri says "asking" and nothing about it, and a session that runs waits for nothing
    [Theory]
    [InlineData("asking", null)]
    [InlineData("running", "approval")]
    [InlineData("idle", null)]
    public Task A_pane_with_nothing_to_wait_for_has_no_line(string state, string? reason) => WallScreen.OnUi(1, async () =>
    {
        using var screen = await Show(Session(state, reason, tool: null, "acme/shop"));

        Assert.Empty(Lines(screen.Window));
    });

    [Fact]
    public Task A_picture_of_a_wall_that_hears_nothing_claims_no_wait() => WallScreen.OnUi(1, async () =>
    {
        using var screen = await Show(Session("asking", "approval", "Bash", "acme/shop"));

        screen.Wall.Keep(picture: true);
        screen.Wall.Shown(on: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Lines(screen.Window));
    });

    private static async Task<Screen> Show(SessionRowView session)
    {
        var screen = new Screen(session);
        screen.Window.Show();
        screen.Wall.Show();
        await screen.Wall.Refresh(Cancel);
        Dispatcher.UIThread.RunJobs();
        return screen;
    }

    private static void Fit(WallScreen wall)
    {
        var button = Assert.IsType<ToggleButton>(wall.Buttons("Fit to phone")[0]);
        button.IsChecked = true;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static List<string> Sizes(WallScreen wall) => [.. wall.Computers["a"].Sent.Where(static m => m.StartsWith("""{"t":"size",""", StringComparison.Ordinal))];

    // the height the first pane's terminal has, which is what its rows are counted from
    private static double Room(WallScreen wall) => wall.Panes()[0].FindAncestorOfType<ScrollViewer>()!.Viewport.Height;

    private static SessionRowView Waiting(SessionRowView session) =>
        session with { State = "asking", Asking = new SessionAskingView("approval", "mcp__sample_server__export_the_orders_of_the_day", DateTimeOffset.UnixEpoch), Repo = "acme/shop" };

    private static List<TextBlock> Lines(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.Classes.Contains("asks"))];

    private static SessionRowView Session(string state, string? reason, string? tool, string? repo) => new(
        "claude-code/a", "claude-code", "Claude", "a", IdKnown: true, state, reason is null ? null : new SessionAskingView(reason, tool, DateTimeOffset.UnixEpoch), "hook", Estimated: false, repo, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: "the sample session", Pid: null);

    private sealed class Screen : IDisposable
    {
        internal Screen(SessionRowView session)
        {
            Wall = new PhoneWallViewModel(
                _ => Task.FromResult<Result<SessionList>>(new SessionList([session], [], [], new SessionListCounts(1, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                static _ => new NoTerminal());
            Window = new Window { Width = 381, Height = 678, Content = new PhoneWallView { DataContext = Wall } };
        }

        internal Window Window { get; }

        internal PhoneWallViewModel Wall { get; }

        public void Dispose()
        {
            Window.Close();
            Wall.Dispose();
        }
    }

    private sealed class NoTerminal : IWallTerminal
    {
        public Control View => null!;

        public void Dispose()
        {
            // nothing was opened
        }
    }
}
