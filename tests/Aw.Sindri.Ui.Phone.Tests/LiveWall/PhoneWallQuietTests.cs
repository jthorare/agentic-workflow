using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <summary>The wall with no picture to show: it says that it reads, and a failed read can be asked again.</summary>
[Trait("Lane", "unit")]
public sealed class PhoneWallQuietTests
{
    private readonly FakeTimeProvider _clock = new();
    private Error? _refused;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private PhoneWallViewModel Wall() => new(
        _ => Task.FromResult<Result<SessionList>>(_refused is { } no ? no : new SessionList([], [], [], new SessionListCounts(0, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
        static _ => throw new InvalidOperationException("no session, so no terminal"),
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

        Assert.Equal(string.Empty, wall.Message);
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

    private static List<Button> TryAgain(Window window) => [.. window.GetVisualDescendants().OfType<Button>()
        .Where(static b => b.IsEffectivelyVisible && Equals(b.Content, "Try again"))];
}
