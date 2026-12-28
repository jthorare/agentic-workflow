using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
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

    [Theory]
    [InlineData(381, 1)]
    [InlineData(381, 1.5)]
    [InlineData(381, Largest)]
    [InlineData(866, 1)]
    [InlineData(866, 1.5)]
    [InlineData(866, Largest)]
    public Task A_waiting_pane_says_the_repo_and_what_it_waits_for(int width, double text) => WallScreen.OnUi(text, async () =>
    {
        var (window, wall) = await Show(width, Session("asking", "approval", "mcp__sample_server__export_the_orders_of_the_day", "acme/shop"));

        var line = Assert.Single(Lines(window));
        Assert.Equal("shop · Waits for your approval: mcp__sample_server__export_the_orders_of_the_day", line.Text);
        Assert.Equal((TextWrapping.Wrap, TextTrimming.None), (line.TextWrapping, line.TextTrimming));
        var area = new Rect(line.TranslatePoint(default, window)!.Value, line.Bounds.Size);
        Assert.True(area.X >= 0 && area.Right <= width + 0.5 && area.Height > 0, $"the line stands at {area}");
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"phone-wall-asks-{width}-{text * 10:0}"));
        Close(window, wall);
    });

    [Theory]
    [InlineData("approval", "Bash", "acme/shop", "shop · Waits for your approval: Bash", "In shop. Waits for your approval: Bash")]
    [InlineData("input", null, "shop", "shop · Waits for your answer", "In shop. Waits for your answer")]
    [InlineData("auth", null, null, "Waits for a sign-in", "Waits for a sign-in")]
    [InlineData("something-new", null, null, "Waits for you", "Waits for you")]
    public Task The_line_and_what_a_screen_reader_says(string reason, string? tool, string? repo, string shown, string spoken) => WallScreen.OnUi(1, async () =>
    {
        var (window, wall) = await Show(381, Session("asking", reason, tool, repo));

        var line = Assert.Single(Lines(window));
        Assert.Equal((shown, spoken), (line.Text, AutomationProperties.GetName(line)));
        Close(window, wall);
    });

    // why: an older Sindri says "asking" and nothing about it, and a session that runs waits for nothing
    [Theory]
    [InlineData("asking", null)]
    [InlineData("running", "approval")]
    [InlineData("idle", null)]
    public Task A_pane_with_nothing_to_wait_for_has_no_line(string state, string? reason) => WallScreen.OnUi(1, async () =>
    {
        var (window, wall) = await Show(381, Session(state, reason, tool: null, "acme/shop"));

        Assert.Empty(Lines(window));
        Close(window, wall);
    });

    [Fact]
    public Task A_picture_of_a_wall_that_hears_nothing_claims_no_wait() => WallScreen.OnUi(1, async () =>
    {
        var (window, wall) = await Show(381, Session("asking", "approval", "Bash", "acme/shop"));

        wall.Keep(picture: true);
        wall.Shown(on: false);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Lines(window));
        Close(window, wall);
    });

    private static async Task<(Window Window, PhoneWallViewModel Wall)> Show(int width, SessionRowView session)
    {
        var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(new SessionList([session], [], [], new SessionListCounts(1, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            static _ => new NoTerminal());
        var window = new Window { Width = width, Height = 678, Content = new PhoneWallView { DataContext = wall } };
        window.Show();
        wall.Show();
        await wall.Refresh(Cancel);
        Dispatcher.UIThread.RunJobs();
        return (window, wall);
    }

    private static void Close(Window window, PhoneWallViewModel wall)
    {
        window.Close();
        wall.Dispose();
    }

    private static List<TextBlock> Lines(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.Classes.Contains("asks"))];

    private static SessionRowView Session(string state, string? reason, string? tool, string? repo) => new(
        "claude-code/a", "claude-code", "Claude", "a", IdKnown: true, state, reason is null ? null : new SessionAskingView(reason, tool, DateTimeOffset.UnixEpoch), "hook", Estimated: false, repo, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: "the sample session", Pid: null);

    private sealed class NoTerminal : IWallTerminal
    {
        public Control View => null!;

        public void Dispose()
        {
            // nothing was opened
        }
    }
}
