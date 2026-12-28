using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>Tab and Shift+Tab into the rows from the rest of the window, where the row that had the focus last may be gone (<see cref="WorktreesKeyboardTests"/>, continued).</summary>
public sealed partial class WorktreesKeyboardTests
{
    private const string Sweep = "WorktreesSweep";
    private const string Before = "BeforeThePage";
    private const string After = "AfterThePage";

    private static ScrollViewer Scroll(Window window) => window.GetVisualDescendants().OfType<ScrollViewer>().First();

    private static (int Row, string? Control) At(Window window, WorktreesPageViewModel page) => (FocusedRow(window, page), Focused(window)?.Name);

    private static void ScrollTo(Window window, double offset)
    {
        Scroll(window).Offset = new Vector(0, offset);
        Settle(window);
    }

    private static void FocusSweep(Window window)
    {
        Assert.True(Named<Button>(window, Sweep).Focus(NavigationMethod.Tab));
        Settle(window);
    }

    // A press in a lower row, then back up to Sweep: the row that had the focus last is far out of view.
    private static void LeaveFromRow(Window window, int row)
    {
        Assert.True(InRow(window, row, RemoveButton).Focus(NavigationMethod.Pointer));
        Settle(window);
        ScrollTo(window, 0);
        FocusSweep(window);
    }

    // The page between two controls, as the shell has it between its own.
    private static DockPanel BetweenControls(ScrollViewer page)
    {
        var before = new Button { Name = Before, Content = Before };
        var after = new Button { Name = After, Content = After };
        DockPanel.SetDock(before, Dock.Top);
        DockPanel.SetDock(after, Dock.Bottom);
        return new DockPanel { Children = { before, page, after } };
    }

    [Theory]
    [InlineData(40, false)]
    [InlineData(120, false)]
    [InlineData(410, false)]
    [InlineData(40, true)]
    [InlineData(120, true)]
    [InlineData(410, true)]
    public Task Tab_goes_past_the_last_row_to_Sweep_and_into_the_rows_again(int trees, bool back) => OnPage(1200, 900, trees, static page => page, (window, page) =>
    {
        _ = InRow(window, trees - 1, RemoveButton).Focus(NavigationMethod.Tab);
        Tab(window, back: false);
        Assert.Equal((-1, Sweep), At(window, page));

        Tab(window, back);

        Assert.Equal(back ? (trees - 1, RemoveButton) : (0, RowFrame), At(window, page));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(40, 39, false)]
    [InlineData(120, 100, false)]
    [InlineData(410, 300, false)]
    [InlineData(40, 39, true)]
    [InlineData(120, 100, true)]
    [InlineData(410, 300, true)]
    public Task Tab_goes_from_Sweep_into_the_rows_after_a_press_in_a_row_that_is_out_of_view(int trees, int pressed, bool back) => OnPage(1200, 900, trees, static page => page, (window, page) =>
    {
        LeaveFromRow(window, pressed);

        Tab(window, back);

        Assert.Equal(back ? (trees - 1, RemoveButton) : (0, RowFrame), At(window, page));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Tab_goes_from_Sweep_to_the_first_row_in_view_when_the_page_was_scrolled() => OnPage(1200, 900, (window, page) =>
    {
        FocusSweep(window);
        ScrollTo(window, Scroll(window).Extent.Height / 2);
        var rows = Named<ItemsControl>(window, "WorktreeRows");
        var first = rows.GetRealizedContainers().Where(c => c.TranslatePoint(new Point(0, c.Bounds.Height), window)?.Y > 0).Min(rows.IndexFromContainer);
        Assert.InRange(first, 10, Trees - 10);

        Tab(window, back: false);

        Assert.Equal((first, RowFrame), At(window, page));
        return Task.CompletedTask;
    });

    // The page has no filter; a read that brings fewer trees is what takes rows away, the one that had the focus last among them.
    [Theory]
    [InlineData("untouched")]
    [InlineData("scrolled")]
    [InlineData("fewer trees")]
    public Task Tab_and_Shift_Tab_go_round_the_whole_page_and_no_stop_holds_them(string state) => OnPage(1200, 900, 60, BetweenControls, async (window, page) =>
    {
        var trees = 60;
        if (!string.Equals(state, "untouched", StringComparison.Ordinal))
        {
            LeaveFromRow(window, 50);
        }

        if (string.Equals(state, "fewer trees", StringComparison.Ordinal))
        {
            trees = 45;
            Seed(0, trees);
            await page.Refresh(_url, Token);
            Settle(window);
        }

        _ = Named<Button>(window, Before).Focus(NavigationMethod.Tab);
        List<string> round = [Before, Sweep, .. Enumerable.Range(0, trees).Select(Text), After, Before];

        Assert.Equal(round, Round(window, page, back: false));
        round.Reverse();
        Assert.Equal(round, Round(window, page, back: true));
    });

    // Every stop from the one before the page until that one again; a press that moves nothing fails at once.
    private static List<string> Round(Window window, WorktreesPageViewModel page, bool back)
    {
        List<string> stops = [Before];
        do
        {
            var from = Focused(window);
            Tab(window, back);
            Assert.False(Focused(window) is null || ReferenceEquals(from, Focused(window)), "Tab does nothing at " + stops[^1]);
            var (row, control) = At(window, page);
            var stop = row < 0 ? control ?? "a control without a name" : Text(row);
            if (!string.Equals(stop, stops[^1], StringComparison.Ordinal))
            {
                stops.Add(stop);
            }
        }
        while (!string.Equals(stops[^1], Before, StringComparison.Ordinal) && stops.Count < Trees * 4);

        return stops;
    }
}
