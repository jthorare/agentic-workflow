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

/// <summary>The card's details draw the verdict with a picture of both commits (issue 7049).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardProofViewTests
{
    private const string OnePixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNoaGgAAAMEAYFL09IQAAAAAElFTkSuQmCC";
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_verdict_shows_with_both_pictures() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardProofViewTests).Assembly).Dispatch(async () =>
        {
            _server.CardProof = new CardProofView("d", BoardProofSamples.Proof("fixed"), "current") { Status = "proven" };
            (_server.ProofPictures["old"], _server.ProofPictures["new"]) = (OnePixel, OnePixel);
            _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Refunds")], [], leftBehind: 0, BoardSamples.Github));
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

                var section = window.GetVisualDescendants().OfType<BoardCardProofSection>().Single();
                Assert.True(section.IsEffectivelyVisible);
                Assert.Equal("Fixed", section.GetVisualDescendants().OfType<TextBlock>().Single(static t => string.Equals(t.Name, "ProofVerdict", StringComparison.Ordinal)).Text);
                Assert.Contains(section.GetVisualDescendants().OfType<TextBlock>(), static t => t.Text?.StartsWith("2. Click the button", StringComparison.Ordinal) == true);
                var pictures = section.GetVisualDescendants().OfType<Image>().ToDictionary(static i => i.Name!, static i => i.Source, StringComparer.Ordinal);
                Assert.NotNull(pictures["ProofBefore"]);
                Assert.NotNull(pictures["ProofAfter"]);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
