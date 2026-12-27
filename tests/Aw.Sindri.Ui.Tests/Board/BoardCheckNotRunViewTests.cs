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
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A cancelled check read off the drawn board, beside a failed one (#6883).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCheckNotRunViewTests
{
    // why: AW_UI_FRAMES=1 keeps the board as a PNG, the before and after evidence
    [Fact]
    public Task The_drawn_card_names_the_cancelled_check_and_only_the_failed_one_says_CI_failing() =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCheckNotRunViewTests).Assembly).Dispatch(async () =>
        {
            var server = new FakeSindriApi();
            server.SeedBoards(BoardSamples.Board(
                [
                    BoardSamples.Card("crd_failed", "In Progress", "Search filters", BoardSamples.Pr(41, "Search filters", ci: "fail")),
                    BoardSamples.Card("crd_cancelled", "In Progress", "Login timeout", BoardSamples.Pr(42, "Login timeout", ci: "cancelled") with { NotRun = "Bash tests" }),
                ], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(new Uri("http://127.0.0.1:7410/"), TestContext.Current.CancellationToken);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                FrameFile.Save(window, "check-not-run");

                Assert.Contains(Texts(window, "crd_failed"), static t => t.Contains("CI failing", StringComparison.Ordinal));
                Assert.Contains(Texts(window, "crd_cancelled"), static t => t.Contains("Bash tests didn't run", StringComparison.Ordinal));
                Assert.DoesNotContain(Texts(window, "crd_cancelled"), static t => t.Contains("CI failing", StringComparison.Ordinal));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);

    private static List<string> Texts(Window window, string card) =>
        [.. window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel vm && string.Equals(vm.Id, card, StringComparison.Ordinal))
            .GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty)];

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
