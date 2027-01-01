using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;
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

    // why: a program on the computer redraws on every size. Two panes keep the line's place free; a lone one lends it points, and the computer isn't told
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
        var line = wall.Area(Assert.Single(Lines(wall.Window)));
        Assert.Equal(wall.Panes().Count == 1 ? room - line.Height : room, Room(wall), 0.5);
        Assert.Equal([size], Sizes(wall));
        FrameFile.Save(wall.Window, string.Create(CultureInfo.InvariantCulture, $"phone-wall-asks-{width}-{text * 10:0}"));

        wall.Sessions = quiet;
        await wall.Read();
        Assert.Empty(Lines(wall.Window));
        Assert.Equal(room, Room(wall));
        Assert.Equal([size], Sizes(wall));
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

        _ = Assert.Single(Sizes(quiet));
        Assert.Equal(Sizes(quiet), Sizes(asking));
    });

    // why: a lone pane that opens under a question counts its rows without the line's place, and must not keep the smaller window
    [Fact]
    public Task A_lone_pane_opened_during_a_question_gets_its_rows_when_it_is_answered() => WallScreen.OnUi(1, async () =>
    {
        using var wall = await WallScreen.Show(40, 381);
        var whole = Assert.Single(Sizes(wall));
        var quiet = wall.Sessions;
        wall.Sessions = [quiet[0], Waiting(quiet[1])];
        await wall.Read();
        wall.Window.GetVisualDescendants().OfType<Button>().Single(static b => b.Classes.Contains("pill") && AutomationProperties.GetName(b)!.Contains("session b", StringComparison.Ordinal)).Command!.Execute(parameter: null);
        await wall.Settle();
        Assert.True(Assert.Single(wall.Computers["b"].Sizes).Rows < whole.Rows, "the line takes no rows");

        wall.Sessions = quiet;
        await wall.Read();

        Assert.Equal(whole, wall.Computers["b"].Sizes[^1]);
    });

    // why: what the terminal says about itself, and its "Retry", stand at its top
    [Theory]
    [InlineData(381, 1, null, null)]
    [InlineData(866, Largest, null, null)]
    [InlineData(381, 1, """{"t":"ready","readOnly":true}""", "View only. Type into this one on the computer.")]
    [InlineData(381, Largest, """{"t":"ready","readOnly":true}""", "View only. Type into this one on the computer.")]
    [InlineData(381, 1, null, "Retry")]
    [InlineData(381, Largest, null, "Retry")]
    public Task The_line_never_lies_over_the_terminal(int width, double text, string? says, string? shows) => WallScreen.OnUi(text, async () =>
    {
        using var wall = await WallScreen.Show(40, width);
        wall.Sessions = [Waiting(wall.Sessions[0]), wall.Sessions[1]];
        await wall.Read();
        if (says is not null)
        {
            wall.Links["a"].Say(says);
            wall.Links["a"].Say(FakeTerminals.Frame);   // the words come with the next picture
        }
        else if (shows is not null)
        {
            wall.Links["a"].Close(4016);   // the session is gone: the words and "Retry" come
        }

        for (var i = 0; i < 500 && shows is not null && !Says(wall.Window, shows); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, Cancel);
        }

        Assert.True(shows is null || Says(wall.Window, shows), "the terminal never said it");
        var line = wall.Area(Assert.Single(Lines(wall.Window)));
        var screen = wall.Area(wall.Window.GetVisualDescendants().OfType<ContentControl>().First(static c => c.IsEffectivelyVisible && c.Classes.Contains("screen")));
        Assert.True(line.Height > 0 && line.Bottom <= screen.Top + 0.5, $"the line stands at {line}, the terminal at {screen}");
    });

    // why: the question may be answered while the computer can't be read
    [Fact]
    public Task A_failed_read_drops_the_line() => WallScreen.OnUi(1, async () =>
    {
        using var screen = await Show(Session("asking", "approval", "Bash", "acme/shop"));

        screen.Failing = true;
        await screen.Wall.Refresh(Cancel);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Lines(screen.Window));
    });

    [Theory]
    [InlineData("approval", "Bash", "acme/shop", "Approve Bash? · shop", "In shop. Waits for your approval: Bash")]
    [InlineData("approval", "AskUserQuestion", null, "Answer a question", "Waits for your answer")]
    [InlineData("approval", null, null, "Needs your approval", "Waits for your approval")]
    [InlineData("input", null, "shop", "Answer a question · shop", "In shop. Waits for your answer")]
    [InlineData("auth", null, null, "Sign in", "Waits for a sign-in")]
    [InlineData("something-new", null, null, "Needs you", "Waits for you")]
    public Task The_line_and_what_a_screen_reader_says(string reason, string? tool, string? repo, string shown, string spoken) => WallScreen.OnUi(1, async () =>
    {
        using var screen = await Show(Session("asking", reason, tool, repo));

        var line = Assert.Single(Lines(screen.Window));
        Assert.Equal((shown, spoken), (line.Text, AutomationProperties.GetName(line)));
        Assert.Equal((TextWrapping.NoWrap, TextTrimming.CharacterEllipsis), (line.TextWrapping, line.TextTrimming));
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

    private static List<(int Cols, int Rows)> Sizes(WallScreen wall) => wall.Computers["a"].Sizes;

    // the height the first pane's terminal has, which is what its rows are counted from
    private static double Room(WallScreen wall) => wall.Panes()[0].FindAncestorOfType<ScrollViewer>()!.Viewport.Height;

    private static SessionRowView Waiting(SessionRowView session) =>
        session with { State = "asking", Asking = new SessionAskingView("approval", "mcp__sample_server__export_the_orders_of_the_day", DateTimeOffset.UnixEpoch), Repo = "acme/shop" };

    private static bool Says(Window window, string words) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal))
        || window.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, words, StringComparison.Ordinal));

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
                _ => Task.FromResult<Result<SessionList>>(Failing
                    ? new Error("SND-CLI-001", ErrorKind.Unavailable, "not running")
                    : new SessionList([session], [], [], new SessionListCounts(1, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
                static _ => new NoTerminal());
            Window = new Window { Width = 381, Height = 678, Content = new PhoneWallView { DataContext = Wall } };
        }

        internal bool Failing { get; set; }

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
