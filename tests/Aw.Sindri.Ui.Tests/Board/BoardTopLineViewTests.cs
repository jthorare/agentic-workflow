using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6076: the top line is one row at every width, its button keeps the focus, and the rare actions are in its menu.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardTopLineViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, double width, ComposedBoardView board) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardTopLineViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(board);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = width, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1728)]
    public Task The_line_is_one_row_at_the_largest_text(double width) => OnBoard((window, _) =>
    {
        var resources = Application.Current!.Resources;
        TextScale.Apply(resources, 1.3);
        try
        {
            Settle(window);
            var strip = Named<Border>(window, "BoardStrip");
            Rect[] parts = [.. new[] { "BoardName", "BoardUrgentText", "BoardUrgentButton", "BoardMoreButton", "BoardFacts", "BoardFilterBox", "BoardMenuButton" }
                .Select(name => Named<Control>(window, name))
                .Select(part => new Rect(part.TranslatePoint(default, strip)!.Value, part.Bounds.Size))];

            Assert.All(parts.Zip(parts.Skip(1)), pair => Assert.True(pair.First.Right <= pair.Second.Left + 0.5, "parts stand side by side in order"));
            Assert.All(parts, part => Assert.True(part.Width > 0 && part.Top < strip.Bounds.Height / 2 && part.Bottom > strip.Bounds.Height / 2, "every part crosses the middle of the row"));
            Assert.True(parts[^1].Right <= strip.Bounds.Width, "the menu button is not cut");
        }
        finally
        {
            TextScale.Apply(resources, 1.0);
        }

        return Task.CompletedTask;
    }, width, BoardTopLineSamples.Three);

    [Fact]
    public Task A_new_first_card_leaves_the_focus_on_the_button_and_the_held_press_on_the_old_card() => OnBoard(async (window, hub) =>
    {
        var button = Named<Button>(window, "BoardUrgentButton");
        Assert.True(button.Focus(NavigationMethod.Tab));
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, keySymbol: " ");

        _server.SeedBoards(BoardTopLineSamples.Board(BoardTopLineSamples.Waiting("crd_a", "Export totals", 30), BoardTopLineSamples.Quiet("crd_b", "Round fees")));
        await hub.Refresh(_url, Token);
        Settle(window);
        Assert.Same(button, window.FocusManager?.GetFocusedElement());
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, keySymbol: " ");
        Settle(window);

        Assert.Equal(("crd_a", "crd_b"), (hub.FirstWaiting?.Id, hub.SelectedCard?.Id));
    }, width: 1400, BoardTopLineSamples.Three);

    [Fact]
    public Task Every_action_that_left_the_line_is_in_its_menu() => OnBoard((window, _) =>
    {
        var button = Named<Button>(window, "BoardMenuButton");
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        menu.ShowAt(button);
        Settle(window);

        string?[] names = [.. menu.Items.OfType<MenuItem>().Select(static item => item.Name)];
        menu.Hide();

        Assert.Equal(
            ["BoardMenuConnect", "BoardMenuRadar", "BoardMenuWorkflows", "BoardMenuMakeRexWall", "BoardMenuRestoreRexWall", "BoardMenuSyncLinear", "BoardMenuRemoved"],
            names,
            StringComparer.Ordinal);
        return Task.CompletedTask;
    }, width: 1400, BoardTopLineSamples.Three);
}
