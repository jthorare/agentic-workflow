using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The wall with no picture to show: it says that it reads, and a failed read can be asked again.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneWallQuietTests
{
    private readonly FakeTimeProvider _clock = new();
    private readonly List<SessionRowView> _sessions = [];
    private Error? _refused;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static SessionRowView Sample => new SessionRowView(
            "claude-code/a", "claude-code", "Claude", "a", IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
            new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
            new SessionFocusView("none", Possible: false, Why: null), Title: "the sample session", Pid: null);

    private PhoneWallViewModel Wall() => new(
        _ => Task.FromResult<Result<SessionList>>(_refused is { } no ? no : new SessionList([.. _sessions], [], [], new SessionListCounts(_sessions.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
        static _ => new NoTerminal(),
        _clock);

    [Fact]
    public void A_wall_that_has_read_nothing_says_that_it_reads()
    {
        using var wall = Wall();

        Assert.Equal((PhoneWallViewModel.Loading, false), (wall.Message, wall.CanRetry));
    }

    [Fact]
    public async Task A_failed_read_offers_another_try_until_one_works()
    {
        using var wall = Wall();
        wall.Show();
        _refused = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
        await wall.Refresh(Cancel);

        Assert.True(wall.CanRetry);
        Assert.Contains("not running", wall.Message, StringComparison.Ordinal);

        _refused = null;
        await wall.Reload.Run();

        Assert.Equal((PhoneWallViewModel.NoSessions, false), (wall.Message, wall.CanRetry));
    }

    [Fact]
    public async Task Nobody_is_said_to_run_no_session_until_a_read_after_a_lost_link_has_answered()
    {
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        // what the frame does when the link drops while the wall is seen
        wall.LinkLost();
        wall.Keep(picture: true);
        wall.Hide();
        Assert.Equal(PhoneWallViewModel.Loading, wall.Message);
        wall.Show();
        Assert.Equal(PhoneWallViewModel.Loading, wall.Message);

        await wall.Refresh(Cancel);
        Assert.Equal(PhoneWallViewModel.NoSessions, wall.Message);
    }

    [Fact]
    public async Task An_empty_wall_stops_saying_that_it_loads_once_the_link_gave_up()
    {
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);

        wall.LinkLost();
        Assert.Equal(PhoneWallViewModel.Loading, wall.Message);
        wall.LinkGaveUp();
        wall.LinkGaveUp();   // said again at each second of the banner's countdown

        Assert.Equal("Waiting for the connection", wall.Message);
    }

    [Fact]
    public Task The_page_has_a_Try_again_button_only_after_a_failed_read() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneWallQuietTests).Assembly).Dispatch(
        async () =>
        {
            using var wall = Wall();
            var window = new Window { Width = 381, Height = 678, Content = new PhoneWallView { DataContext = wall } };
            window.Show();
            wall.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Empty(TryAgain(window));

            _refused = new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");
            await wall.Refresh(Cancel);
            Dispatcher.UIThread.RunJobs();

            var button = Assert.Single(TryAgain(window));
            Assert.Same(wall.Reload, button.Command);
            window.Close();
            return true;
        },
        Cancel);

    // why: the ended row goes with the tab, and until the next read there is neither a pane nor a line
    [Fact]
    public async Task Coming_back_after_the_only_session_ended_says_that_it_reads()
    {
        _sessions.Add(Sample);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.Clear();
        await wall.Refresh(Cancel);

        wall.Hide();
        wall.Show();

        Assert.Equal((0, PhoneWallViewModel.Loading), (wall.Panes.Count, wall.Message));
    }

    // why: the sentence of a failed read has no fixed length, and "Try again" must not be pushed off the closed phone. 296 x 500 is what its status column and tab bar leave,
    // and about 250 of those are left with the keyboard up
    [Theory]
    [InlineData(1, 500)]
    [InlineData(53d / 17, 500)]
    [InlineData(53d / 17, 250)]
    public Task A_long_error_leaves_Try_again_on_the_closed_phone(double text, int height) => WallScreen.OnUi(text, async () =>
    {
        using var wall = Wall();
        var window = new Window { Width = 296, Height = height, Content = new PhoneWallView { DataContext = wall } };
        window.Show();
        wall.Show();
        _sessions.Add(Sample);
        await wall.Refresh(Cancel);
        _refused = new Error("SND-CLI-001", ErrorKind.Unavailable, string.Join(' ', Enumerable.Repeat("the computer did not answer", 20)));
        await wall.Refresh(Cancel);
        Dispatcher.UIThread.RunJobs();

        var line = window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Couldn't read", StringComparison.Ordinal) == true);
        Assert.Equal<object?>(window.FindResource("Phone.Size.Text"), line.FontSize);
        // the session's pill stays over the failure, and takes its share of the height
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Classes.Contains("pill"));
        var button = Assert.Single(TryAgain(window));
        var top = button.TranslatePoint(default, window)!.Value.Y;
        Assert.True(button.Bounds.Height >= 44 && top >= 0 && top + button.Bounds.Height <= height, string.Create(CultureInfo.InvariantCulture, $"\"Try again\" stands at {top}, {button.Bounds.Height} high"));
        window.Close();
    });

    private sealed class NoTerminal : IWallTerminal
    {
        public Control View => null!;

        public void Dispose()
        {
            // nothing was opened
        }
    }

    private static List<Button> TryAgain(Window window) => [.. window.GetVisualDescendants().OfType<Button>()
        .Where(static b => b.IsEffectivelyVisible && Equals(b.Content, "Try again"))];
}
