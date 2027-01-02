using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The columns view and the sheets, drawn, while the phone folds.</summary>
[Trait("Lane", "integration")]
public sealed class BoardsParityTests : IDisposable
{
    private const double Closed = 381;
    private const double Upright = 585;
    private const double Open = 866;

    private readonly BusyBoardRig _rig = new();

    public void Dispose() => _rig.Dispose();

    [Fact]
    public Task Boards_virtualized_Kanban_collapses_cleanly_across_866_585_381_fold_transitions() => OnUi(async () =>
    {
        var window = await Show(Open);
        Tap(window, "Columns view");
        Assert.True(Kanban(window).IsEffectivelyVisible);

        Tap(Placed(window, "card_7"));
        Assert.False(Kanban(window).IsEffectivelyVisible);
        Assert.Equal("card_7", _rig.Tab.Panes.Picked?.Id);
        Tap(window, "Columns view");
        Assert.Contains("on", Placed(window, "card_7").Classes, StringComparer.Ordinal);

        foreach (var width in (double[])[Upright, Closed])
        {
            Resize(window, width);
            Assert.False(Kanban(window).IsEffectivelyVisible);
            var names = Shown<Button>(window).Select(AutomationProperties.GetName).ToList();
            Assert.DoesNotContain("Columns view", names, StringComparer.Ordinal);
            Assert.DoesNotContain("List view", names, StringComparer.Ordinal);
            Assert.Equal("card_7", _rig.Tab.Panes.Picked?.Id);
        }

        Resize(window, Open);
        Assert.True(Kanban(window).IsEffectivelyVisible);
        Assert.Contains("on", Placed(window, "card_7").Classes, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_long_column_draws_only_the_cards_in_view() => OnUi(async () =>
    {
        var more = string.Concat(Enumerable.Range(100, 300).Select(static n => $$$"""{"card":{"id":"card_{{{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}","column":"To Do","title":"One of many","version":1}},"""));
        _rig.Sindri.On(BusyBoardRig.Board, BusyBoardRig.Said("/sindri/boards/brd_1").Replace("\"cards\":[", "\"cards\":[" + more, StringComparison.Ordinal));
        var window = await Show(Open);

        Tap(window, "Columns view");

        Assert.Equal("302", _rig.Tab.Kanban[0].Count);
        Assert.InRange(Shown<Button>(window).Count(static b => b.DataContext is PhoneKanbanCard), 4, 40);
        window.Close();
    });

    [Fact]
    public Task The_columns_show_no_scroll_bar_and_their_last_card_ends_clear_of_the_fade() => OnUi(async () =>
    {
        var more = string.Concat(Enumerable.Range(100, 30).Select(static n => $$$"""{"card":{"id":"card_{{{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}","column":"To Do","title":"One of many","version":1}},"""));
        _rig.Sindri.On(BusyBoardRig.Board, BusyBoardRig.Said("/sindri/boards/brd_1").Replace("\"cards\":[", "\"cards\":[" + more, StringComparison.Ordinal));
        var window = await Show(Open);
        Tap(window, "Columns view");

        var column = Shown<ScrollViewer>(window).First(static s => s.Classes.Contains("down"));
        column.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();
        column.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();

        Assert.True(column.Offset.Y > 0);
        Assert.DoesNotContain(Shown<ScrollBar>(window), b => Kanban(window).IsVisualAncestorOf(b));
        var fade = Assert.Single(Kanban(window).GetVisualDescendants().OfType<Border>(), static b => b.Classes.Contains("list-fade"));
        var last = column.GetVisualDescendants().OfType<Button>().Where(static b => b.DataContext is PhoneKanbanCard).Max(b => b.TranslatePoint(new Point(0, b.Bounds.Height), window)!.Value.Y);
        Assert.InRange(last, 0, fade.TranslatePoint(default, window)!.Value.Y + 0.5);
        window.Close();
    });

    [Fact]
    public Task The_search_box_keeps_its_focus_and_its_words_when_the_phone_folds() => OnUi(async () =>
    {
        var window = await Show(Open);
        Tap(window, "Search");
        var box = Assert.Single(Shown<TextBox>(window), static b => string.Equals(b.Name, "Find", StringComparison.Ordinal));
        Assert.True(box.IsFocused);
        box.Text = "basket";

        Resize(window, Closed);

        Assert.Equal((true, "basket"), (box.IsFocused, box.Text));
        Assert.Equal("card_7", Assert.Single(_rig.Tab.Cards).Id);
        window.Close();
    });

    [Fact]
    public Task A_sheet_keeps_what_was_typed_over_a_fold_asks_before_it_goes_and_gives_the_focus_back() => OnUi(async () =>
    {
        var window = await Show(Closed);
        var more = Named(window, "More for this board");
        Assert.True(more.Focus());
        Tap(more);
        Tap(window, "Add card");
        var host = Assert.Single(window.GetVisualDescendants().OfType<ModalSheetHost>());
        Assert.True(host.IsVisible);
        Assert.DoesNotContain(Shown<Button>(window), b => !host.IsVisualAncestorOf(b));
        var box = Assert.Single(Shown<TextBox>(window));
        Assert.True(box.Focus());
        box.Text = "A new thing";

        Resize(window, Open);
        await _rig.Tab.Load();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((true, "A new thing"), (box.IsFocused, box.Text));

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.True(host.IsVisible);
        Tap(window, "Discard");

        Assert.False(host.IsVisible);
        Assert.True(Shown<Button>(window).Exists(static b => b.IsFocused));
        window.Close();
    });

    private async Task<Window> Show(double width)
    {
        await _rig.Tab.Load();
        var window = new Window { Width = width, Height = 669, Content = new BoardsView { DataContext = _rig.Tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static BoardKanbanView Kanban(Window window) => window.GetVisualDescendants().OfType<BoardKanbanView>().Single();

    private static Button Placed(Window window, string id) =>
        Shown<Button>(window).Single(b => b.DataContext is PhoneKanbanCard card && string.Equals(card.Card.Id, id, StringComparison.Ordinal));

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static Button Named(Window window, string words) => Shown<Button>(window)
        .Single(b => string.Equals(b.Content as string ?? AutomationProperties.GetName(b), words, StringComparison.Ordinal));

    private static void Tap(Window window, string words) => Tap(Named(window, words));

    // why: as a finger does it, so that the click is told before the command runs
    private static void Tap(Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        button.Command?.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Resize(Window window, double width)
    {
        window.Width = width;
        Dispatcher.UIThread.RunJobs();
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardsParityTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
