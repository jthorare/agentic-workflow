using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The board of a computer with nineteen of them, drawn in the whole app's page.</summary>
[Trait("Lane", "integration")]
public sealed class NineteenBoardsTests
{
    private const double Closed = 381;
    private const double Open = 866;

    [Fact]
    public Task The_first_card_starts_at_130_and_five_show_whole_on_the_closed_phone() => OnUi(Closed, window =>
    {
        var rows = Rows(window);
        var foot = Top(window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("tab-bar")), window);

        Assert.InRange(Top(rows[0], window), 44, 130);
        Assert.InRange(rows.Count(r => Top(r, window) + r.Bounds.Height <= foot), 5, 20);
    });

    [Fact]
    public Task Failing_checks_have_another_colour_than_passing_ones_in_the_list() => OnUi(Closed, window =>
    {
        Assert.NotEqual(Ink(window, "checks pass"), Ink(window, "checks fail"), StringComparer.Ordinal);
        Assert.NotEqual(Ink(window, "AW-398"), Ink(window, "checks fail"), StringComparer.Ordinal);
    });

    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_working_agent_has_a_button_beside_its_row_that_a_finger_can_hit(double width) => OnUi(width, window =>
    {
        var agent = Assert.Single(
            Shown<Button>(window),
            static b => string.Equals(AutomationProperties.GetName(b), "Open the agent of Fewer queries on the basket page", StringComparison.Ordinal));

        Assert.True(agent.Bounds is { Width: >= 44, Height: >= 44 });
    });

    [Fact]
    public Task A_title_takes_two_lines_at_most_in_the_list() => OnUi(Closed, window =>
    {
        var titles = Rows(window).Select(static r => r.GetVisualDescendants().OfType<TextBlock>().First()).ToList();

        Assert.InRange(titles.Max(static t => t.TextLayout.TextLines.Count), 2, 2);
    }, "6-home");

    [Fact]
    public Task The_open_phone_keeps_every_button_over_an_empty_column() => OnUi(Open, window =>
    {
        var names = Shown<Button>(window).Select(AutomationProperties.GetName).ToList();

        Assert.All((string[])["Columns view", "Search", "Add card", "More for this board"], name => Assert.Contains(name, names, StringComparer.Ordinal));
    }, "E1-boards-empty");

    // The Duo keeps 85 points on the right for the clock.
    [Fact]
    public Task A_sheet_keeps_clear_of_the_clock_once() => OnUi(466, window =>
    {
        window.GetVisualDescendants().OfType<PhoneView>().Single().Fit(new Thickness(0, 0, 85, 34), keyboard: 0);
        Dispatcher.UIThread.RunJobs();

        var box = Assert.Single(Shown<TextBox>(window));
        Assert.Equal(466 - 85 - 16, box.TranslatePoint(new Point(box.Bounds.Width, 0), window)!.Value.X, tolerance: 0.5);
    }, "6c-boards-picker");

    [Fact]
    public Task The_picked_column_is_rolled_into_view() => OnUi(Closed, async window =>
    {
        var boards = Shown<BoardsView>(window).Single();
        var tab = (BoardsViewModel)boards.DataContext!;
        AssertPickedIsWhole(window);

        await tab.Columns[^1].Open.Run();
        Dispatcher.UIThread.RunJobs();

        AssertPickedIsWhole(window);
    }, "6l-boards-stats-urgent");

    private static void AssertPickedIsWhole(Window window)
    {
        var strip = Shown<ScrollViewer>(window).First(static s => s.Classes.Contains("strip"));
        var pill = Assert.Single(strip.GetVisualDescendants().OfType<Button>(), static b => b.Classes.Contains("on"));
        var left = pill.TranslatePoint(default, strip)!.Value.X;
        Assert.InRange(left, -0.5, strip.Bounds.Width - pill.Bounds.Width + 0.5);
    }

    private static string Ink(Window window, string words) =>
        Assert.IsType<ISolidColorBrush>(
            Shown<TextBlock>(window).First(t => string.Equals(t.Text, words, StringComparison.Ordinal)).Foreground, exactMatch: false).Color.ToString();

    private static double Top(Visual control, Window window) => control.TranslatePoint(default, window)!.Value.Y;

    private static List<Button> Rows(Window window) => [.. Shown<Button>(window).Where(static b => b.DataContext is ListRow && b.Classes.Contains("row"))];

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private static Task<bool> OnUi(double width, Action<Window> body, string fixture = "6c-boards-nineteen") => OnUi(
        width,
        window =>
        {
            body(window);
            return Task.CompletedTask;
        },
        fixture);

    private static Task<bool> OnUi(double width, Func<Window, Task> body, string fixture) => HeadlessUnitTestSession
        .GetOrStartForAssembly(typeof(NineteenBoardsTests).Assembly).Dispatch(
        async () =>
        {
            var view = new PhoneView();
            view.Slot.Content = PhoneFixtures.Make(fixture);
            var window = new Window { Width = width, Height = 678, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                await body(window);
            }
            finally
            {
                window.Close();
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
