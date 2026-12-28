using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6975: the board's head shows why Sindri does not look for pull requests of the board's repo, without opening a card.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardHeadPullsSkippedViewTests
{
    [Theory]
    [InlineData("Sindri doesn't look for pull requests from web-app's branches: its server forge.test isn't listed. Add it to workflow.forge.hosts (profile.yaml).", true)]
    [InlineData(null, false)]
    public async Task The_head_shows_the_line_only_while_the_board_has_one(string? words, bool shown)
    {
        var ct = TestContext.Current.CancellationToken;
        var (waiting, shownLine) = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardHeadPullsSkippedViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            server.SeedBoards(BoardTopLineSamples.Board(BoardTopLineSamples.Waiting("crd_a", "Export totals", 30), BoardTopLineSamples.Quiet("crd_b", "Round fees")) with { PullsSkipped = words });
            var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(new Uri("http://127.0.0.1:7410/"), ct);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var line = window.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(t => string.Equals(t.Name, "BoardPrSkipped", StringComparison.Ordinal));
                FrameFile.Save(window, shown ? "head-skipped-after" : "head-skipped-before");
                return (Waiting: hub.HasWaiting, Line: line is { IsEffectivelyVisible: true } ? line.Text : null);
            }
            finally
            {
                window.Close();
            }
        }, ct);

        Assert.True(waiting);
        Assert.Equal(shown ? words : null, shownLine);
    }

    [Fact]
    public async Task A_read_that_finds_no_board_takes_the_line_off_the_head()
    {
        var ct = TestContext.Current.CancellationToken;
        var left = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardHeadPullsSkippedViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            server.SeedBoards(BoardTopLineSamples.Board(BoardTopLineSamples.Quiet("crd_b", "Round fees")) with { PullsSkipped = "Sindri doesn't look for pull requests from web-app's branches." });
            var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(new Uri("http://127.0.0.1:7410/"), ct);
            Assert.True(hub.HasPullsSkipped);

            server.SeedBoards();
            await hub.Refresh(new Uri("http://127.0.0.1:7410/"), ct);
            return hub.PullsSkipped;
        }, ct);

        Assert.Empty(left);
    }

    // why the held read: while the picked board loads, the head must not speak for the board that was left
    [Theory]
    [InlineData("Sindri doesn't look for pull requests from web-app's branches.", null)]
    [InlineData(null, "Sindri doesn't look for pull requests from web-app's branches.")]
    public async Task A_switch_to_another_board_shows_that_boards_line_only(string? left, string? picked)
    {
        var ct = TestContext.Current.CancellationToken;
        var (loading, loaded) = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardHeadPullsSkippedViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            var first = BoardTopLineSamples.Board(BoardTopLineSamples.Quiet("crd_a", "Export totals"));
            var second = BoardTopLineSamples.Board(BoardTopLineSamples.Quiet("crd_b", "Round fees"));
            server.SeedBoards(first with { PullsSkipped = left }, second with { Board = second.Board with { Id = "brd_2" }, PullsSkipped = picked });
            var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(new Uri("http://127.0.0.1:7410/"), ct);
            var held = new TaskCompletionSource();
            server.HoldBoardCall("get brd_2", held.Task);

            var pick = hub.Pick("brd_2", ct);
            var during = hub.PullsSkipped;
            held.SetResult();
            await pick;
            return (during, hub.PullsSkipped);
        }, ct);

        Assert.Equal((string.Empty, picked ?? string.Empty), (loading, loaded));
    }
}
