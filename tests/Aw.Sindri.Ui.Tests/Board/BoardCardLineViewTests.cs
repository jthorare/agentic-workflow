using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The status line is one control on the card and in the panel, and pointing at it says the status word.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardLineViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_line_says_its_word_on_the_card_and_in_the_panel() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardLineViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            var status = new CardStatusView("Running", "active", "Build · step 3 of 6", BoardSamples.Noon);
            server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Build flow") with { Status = status }], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            hub.SelectCard(hub.Columns.SelectMany(static c => c.All).Single());
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();

                var tips = window.GetVisualDescendants().OfType<Border>()
                    .Where(static b => b.Classes.Contains("board-card-line"))
                    .Select(static b => ToolTip.GetTip(b) as string);
                Assert.Equal(["Running", "Running"], tips, StringComparer.Ordinal);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
