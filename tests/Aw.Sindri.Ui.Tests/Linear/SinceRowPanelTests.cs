using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Views.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// The layout of one since-you-looked row (#5228): key, title and facts on one line while the title keeps its minimum width, the title column capped so the
/// facts stay near it, and the facts under the title when there is no room. The key is 100 wide and the facts 300, the title at least 200 and at most 560.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class SinceRowPanelTests
{
    private const double Key = 100;
    private const double Facts = 300;
    private const double Line = 20;
    private const double Gap = 4;

    private static Task<T> OnUi<T>(Func<T> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SinceRowPanelTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    // The row in a window of the given width; what the layout did, read before the window closes.
    private static Task<(bool Wrapped, Avalonia.Rect Key, Avalonia.Rect Title, Avalonia.Rect Facts, double Height)> Laid(double width) => OnUi(() =>
    {
        var key = new Border { Width = Key, Height = Line };
        var title = new Border { Height = Line };
        var facts = new Border { Width = Facts, Height = Line, HorizontalAlignment = HorizontalAlignment.Left };
        var row = new SinceRowPanel { TitleMinWidth = 200, TitleMaxWidth = 560, LineSpacing = Gap, VerticalAlignment = VerticalAlignment.Top, Children = { key, title, facts } };
        var window = new Window { Content = row, Width = width, Height = 200 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            return (row.IsWrapped, key.Bounds, title.Bounds, facts.Bounds, row.Bounds.Height);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public async Task With_room_the_row_is_one_line_and_the_facts_start_where_the_title_column_ends()
    {
        var row = await Laid(width: 700);

        Assert.False(row.Wrapped);
        Assert.Equal((0.0, Key, 300.0, Key + 300), (row.Key.X, row.Title.X, row.Title.Width, row.Facts.X));
        Assert.Equal((0.0, 0.0, Line), (row.Title.Y, row.Facts.Y, row.Height));
    }

    [Fact]
    public async Task On_a_wide_window_the_title_column_stops_at_its_cap_so_the_facts_stay_near_the_title()
    {
        var row = await Laid(width: 1700);

        Assert.False(row.Wrapped);
        Assert.Equal((560.0, Key + 560), (row.Title.Width, row.Facts.X));
    }

    [Fact]
    public async Task A_title_at_exactly_its_minimum_still_shares_the_line()
    {
        var row = await Laid(width: Key + 200 + Facts);

        Assert.False(row.Wrapped);
        Assert.Equal(200.0, row.Title.Width);
    }

    [Fact]
    public async Task Without_room_the_facts_go_under_the_title_and_start_where_the_title_starts()
    {
        var row = await Laid(width: 500);

        Assert.True(row.Wrapped);
        Assert.Equal((Key, 0.0, 400.0), (row.Title.X, row.Title.Y, row.Title.Width));
        Assert.Equal((Key, Line + Gap, Facts), (row.Facts.X, row.Facts.Y, row.Facts.Width));
        Assert.Equal(Line + Gap + Line, row.Height);
        Assert.True(row.Facts.Right <= 500, "the facts end inside the row");
    }

    [Fact]
    public async Task Two_rows_of_one_width_put_their_facts_at_the_same_place_whatever_their_titles()
    {
        var first = await Laid(width: 900);
        var second = await Laid(width: 900);

        Assert.Equal(first.Facts.X, second.Facts.X);
    }
}
