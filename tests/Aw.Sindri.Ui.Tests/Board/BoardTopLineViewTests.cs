using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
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
public sealed partial class BoardTopLineViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly string[] _topLineParts = ["BoardName", "BoardUrgentText", "BoardUrgentButton", "BoardMoreButton", "BoardFacts", "BoardFilterBox", "BoardSettingsButton", "BoardMenuButton"];

    private static readonly string[] _narrowParts = ["BoardUrgentButton", "BoardMoreButton", "BoardSettingsButton", "BoardMenuButton"];

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, double width, ComposedBoardView board, ComposedBoardView? other = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardTopLineViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(other is null ? [board] : [board, other]);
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
            Rect[] parts = [.. _topLineParts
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
    public Task With_a_card_open_the_button_the_count_and_the_menu_stay_on_the_line() => OnBoard((window, hub) =>
    {
        hub.SelectCard(hub.Columns.SelectMany(static column => column.Cards).First());
        Settle(window);
        var strip = Named<Border>(window, "BoardStrip");

        Assert.All(_narrowParts, name => AssertInside(Named<Control>(window, name), strip));
        return Task.CompletedTask;
    }, width: 1000, BoardTopLineSamples.Three);

    [Theory]
    [InlineData(1000)]
    [InlineData(1280)]
    [InlineData(1728)]
    public Task A_quiet_board_without_github_says_so_on_one_row(double width) => OnBoard((window, _) =>
    {
        var resources = Application.Current!.Resources;
        TextScale.Apply(resources, 1.3);
        try
        {
            Settle(window);
            var strip = Named<Border>(window, "BoardStrip");
            var nothing = Named<TextBlock>(window, "BoardNothingWaits");

            Assert.True(nothing.IsEffectivelyVisible);
            Assert.All(new Control[] { nothing, Named<Button>(window, "BoardConnect"), Named<Button>(window, "BoardMenuButton") }, part => AssertInside(part, strip));
            Assert.True(
                Named<Button>(window, "BoardConnect").TranslatePoint(new Point(Named<Button>(window, "BoardConnect").Bounds.Width, 0), strip)!.Value.X
                    <= Named<Border>(window, "BoardFacts").TranslatePoint(default, strip)!.Value.X + 0.5,
                "the call to connect stops before the counts");
        }
        finally
        {
            TextScale.Apply(resources, 1.0);
        }

        return Task.CompletedTask;
    }, width, BoardSamples.Board([BoardTopLineSamples.Quiet("crd_d", "Old notes")], [], leftBehind: 0, github: null));

    private static void AssertInside(Control part, Border strip)
    {
        var left = part.TranslatePoint(default, strip)!.Value.X;

        Assert.True(part.IsEffectivelyVisible && part.Bounds.Width > 0 && left >= 0 && left + part.Bounds.Width <= strip.Bounds.Width + 0.5, $"{part.Name} is on the line");
    }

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
    public Task A_press_released_off_the_button_is_forgotten() => OnBoard(async (window, hub) =>
    {
        var button = Named<Button>(window, "BoardUrgentButton");
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseMove(new Point(1, 1), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(1, 1), MouseButton.Left);

        _server.SeedBoards(BoardTopLineSamples.Board(BoardTopLineSamples.Waiting("crd_a", "Export totals", 30), BoardTopLineSamples.Quiet("crd_b", "Round fees")));
        await hub.Refresh(_url, Token);
        Settle(window);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // a press with no pointer and no key, as a screen reader sends it

        Assert.Equal(("crd_a", "crd_a"), (hub.FirstWaiting?.Id, hub.SelectedCard?.Id));
    }, width: 1400, BoardTopLineSamples.Three);

    [Fact]
    public Task The_Settings_button_opens_and_closes_the_board_settings() => OnBoard((window, hub) =>
    {
        var button = Named<Button>(window, "BoardSettingsButton");
        Assert.Equal(("Settings", "Board workflows and settings"), (button.Content as string, AutomationProperties.GetName(button)));

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var opened = hub.IsSettingsOpen;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal((true, false), (opened, hub.IsSettingsOpen));
        return Task.CompletedTask;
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
