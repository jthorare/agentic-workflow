using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6876: under Details, a card with no pull request shows why Sindri does not look for one.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardPullsSkippedViewTests
{
    [Theory]
    [InlineData("Sindri doesn't look for pull requests from web-app's branches: its server forge.test isn't listed. Add it to workflow.forge.hosts (profile.yaml).", true)]
    [InlineData(null, false)]
    public async Task The_line_is_visible_under_details_only_while_the_board_has_one(string? words, bool shown)
    {
        var ct = TestContext.Current.CancellationToken;
        var visible = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardPullsSkippedViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            var plain = BoardSamples.Card("crd_1", "To Do", "Login times out");
            server.SeedBoards(new ComposedBoardView(new BoardRowView("brd_1", "Board", ["To Do", "In Review"], "acme/api"), [plain], [], LeftBehind: 0, BoardSamples.Github) with { PullsSkipped = words });
            var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(new Uri("http://127.0.0.1:7410/"), ct);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1280, Height = 1000 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_1", StringComparison.Ordinal)));
                Assert.True(hub.ShowLinkPr);
                hub.ShowDetailPropertiesTab();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var line = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "DetailPrSkipped", StringComparison.Ordinal));
                line.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                FrameFile.Save(window, shown ? "skipped-after" : "skipped-before");
                return line.IsEffectivelyVisible;
            }
            finally
            {
                window.Close();
            }
        }, ct);

        Assert.Equal(shown, visible);
    }
}
