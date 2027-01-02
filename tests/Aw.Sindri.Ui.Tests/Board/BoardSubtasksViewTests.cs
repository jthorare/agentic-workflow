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

/// <summary>The panel lists a card's subtasks in the part that scrolls, and a trimmed title can be read from its tip (#6090).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardSubtasksViewTests
{
    private const string LongTitle = "Export refunds as CSV for the finance team";
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_list_scrolls_with_the_details_and_a_title_has_its_tip() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardSubtasksViewTests).Assembly).Dispatch(async () =>
        {
            var card = BoardSamples.Card("crd_1", "To Do", "Refunds") with { Subtasks = new BoardSubtasksView(0, 1, [new BoardSubtaskView("ENG-2", LongTitle, "started", "In Progress")]) };
            _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1000, Height = 600 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static column => column.Cards).Single());
                hub.ShowDetailPropertiesTab();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();

                var list = window.GetVisualDescendants().OfType<BoardCardSubtasks>().Single();
                Assert.Contains(list.GetVisualAncestors().OfType<ScrollViewer>(), static scroll => string.Equals(scroll.Name, "DetailPropertiesSection", StringComparison.Ordinal));
                var title = list.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Text?.Contains(LongTitle, StringComparison.Ordinal) == true);
                Assert.Equal(LongTitle, ToolTip.GetTip(title) as string);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
