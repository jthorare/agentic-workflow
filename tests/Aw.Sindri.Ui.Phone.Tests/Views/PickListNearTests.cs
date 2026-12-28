using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A list of 300 rows, as a full column of a board, builds and measures only what is near the screen.</summary>
[Trait("Lane", "integration")]
public sealed partial class PickListNearTests
{
    private const int Cards = 300;

    // two screens of rows and one step
    private const int Few = 60;

    [Fact]
    public Task It_opens_with_a_few_of_300_rows_built() => OnUi(() =>
    {
        var (window, _, _) = Show();

        Assert.InRange(Built(window).Count, 10, Few);
        window.Close();
    });

    [Fact]
    public Task One_changed_card_lays_out_one_title_and_builds_nothing() => OnUi(() =>
    {
        var (window, items, panes) = Show();
        var (rows, titles) = (Built(window), Titles(window));

        ((Card)items[3]).Title = "A new name";
        panes.Update();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(rows, Built(window));
        Assert.Equal(1, Changed(titles, Titles(window)));
        window.Close();
    });

    [Fact]
    public Task A_fling_builds_the_rows_it_comes_to_and_no_more() => OnUi(() =>
    {
        var (window, _, _) = Show();
        var first = Built(window).Count;

        ScrollTo(window, Scroll(window).Extent.Height);

        Assert.InRange(Built(window).Count, first + 1, first + Few);

        ToEnd(window);

        Assert.Equal(Cards, Built(window).Count);
        window.Close();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1500)]
    public Task A_text_size_change_lays_out_few_rows_and_keeps_the_top_one(double at) => OnUi(() => WithTextSize(() =>
    {
        var (window, _, _) = Show();
        ToEnd(window);
        ScrollTo(window, at);
        var (row, share) = Top(window);
        var titles = Titles(window);

        PhoneTextScale.Apply(Application.Current!.Resources, 1.5);
        Dispatcher.UIThread.RunJobs();

        Assert.InRange(Changed(titles, Titles(window)), 1, Few);
        AssertTop(window, row, share);
        window.Close();
    }));

    [Theory]
    [InlineData(381, 866)]
    [InlineData(866, 381)]
    public Task A_fold_keeps_the_top_row(double before, double after) => OnUi(() =>
    {
        var (window, _, panes) = Show(before);
        ToEnd(window);
        ScrollTo(window, 1500);
        var (row, share) = Top(window);

        window.Width = after;
        panes.IsWide = after >= 700;
        Dispatcher.UIThread.RunJobs();

        AssertTop(window, row, share);
        window.Close();
    });

    [Fact]
    public Task A_read_that_puts_cards_above_keeps_the_top_row() => OnUi(() =>
    {
        var (window, items, panes) = Show();
        ToEnd(window);
        ScrollTo(window, 1500);
        var (row, share) = Top(window);

        items.Insert(0, new Card("new"));
        panes.Update();
        Dispatcher.UIThread.RunJobs();

        AssertTop(window, row, share);
        window.Close();
    });

    // why: every row is as high as the next, so a row added or taken above changes nothing about the list's height
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_read_that_adds_or_takes_one_row_above_keeps_the_top_row(bool adds) => OnUi(() =>
    {
        var (window, items, panes) = Show();
        ScrollTo(window, 500);
        var (row, share) = Top(window);

        if (adds)
        {
            items.Insert(0, new Card("new"));
        }
        else
        {
            items.RemoveAt(0);
        }

        panes.Update();
        Dispatcher.UIThread.RunJobs();

        AssertTop(window, row, share);
        window.Close();
    });

    [Fact]
    public Task A_row_that_arrives_at_the_end_of_20_is_built_without_a_scroll() => OnUi(() =>
    {
        var (window, items, panes) = Show(count: 20);
        ScrollTo(window, Scroll(window).Extent.Height);

        items.Add(new Card("20"));
        panes.Update();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(21, Built(window).Count);
        window.Close();
    });

    [Fact]
    public Task Another_column_starts_with_a_few_rows_built_again() => OnUi(() =>
    {
        var (window, items, panes) = Show();
        ToEnd(window);

        items.Clear();
        items.AddRange(Enumerable.Range(Cards, Cards).Select(static i => new Card(i.ToString(CultureInfo.InvariantCulture))));
        panes.Update();
        Dispatcher.UIThread.RunJobs();

        Assert.InRange(Built(window).Count, 10, Few);
        window.Close();
    });

    [Fact]
    public Task The_picked_row_far_down_is_built_and_brought_into_view() => OnUi(() =>
    {
        var (window, _, panes) = Show(866);
        var scroll = Scroll(window);

        // why: as a tab's view does, which is what brings a picked row into view
        PickList.Follow(scroll, new ItemsControl(), new ScrollViewer(), new ItemsControl(), () => panes);
        scroll.DataContext = panes;

        panes.Seek("250");
        Dispatcher.UIThread.RunJobs();

        var picked = Assert.Single(Built(window), static r => r.DataContext is ListRow { IsOn: true });
        var y = picked.TranslatePoint(default, Scroll(window))!.Value.Y;
        Assert.InRange(y, -1, Scroll(window).Viewport.Height);
        window.Close();
    });

    // why: VoiceOver moves only to what is built, and nothing tells it that there is more
    [Fact]
    public Task While_the_screen_is_read_aloud_every_row_is_built() => OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        var (window, _, _) = Show();
        try
        {
            resources["Phone.ReadsAloud"] = true;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Enumerable.Range(0, Cards).Select(static i => i.ToString(CultureInfo.InvariantCulture)), Built(window).Select(static r => ((ListRow)r.DataContext!).Id), StringComparer.Ordinal);
        }
        finally
        {
            resources["Phone.ReadsAloud"] = false;
        }

        window.Close();
    });

    private static (Window Window, List<IListed> Items, ListDetail Panes) Show(double width = 381, int count = Cards)
    {
        List<IListed> items = [.. Enumerable.Range(0, count).Select(static i => new Card(i.ToString(CultureInfo.InvariantCulture)))];
        var panes = new ListDetail(items, pages: true) { IsWide = width >= 700 };
        var window = new Window { Width = width, Height = 600, Content = new ScrollViewer { Content = new PickList { DataContext = panes } } };
        window.Show();
        panes.Update();
        Dispatcher.UIThread.RunJobs();
        return (window, items, panes);
    }

    private static ScrollViewer Scroll(Window window) => (ScrollViewer)window.Content!;

    private static List<Control> Built(Window window) => [.. ((PickList)Scroll(window).Content!).RowList.GetRealizedContainers()];

    private static void ScrollTo(Window window, double y)
    {
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, Math.Clamp(y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        Dispatcher.UIThread.RunJobs();
    }

    private static void ToEnd(Window window)
    {
        for (var i = 0; i < 100 && Built(window).Count < Cards; i++)
        {
            ScrollTo(window, Scroll(window).Extent.Height);
        }
    }

    // The row at the top edge, and how much of it is above the edge.
    private static (object? Row, double Share) Top(Window window)
    {
        foreach (var row in Built(window))
        {
            var y = row.TranslatePoint(default, Scroll(window))!.Value.Y;
            if (y + row.Bounds.Height > 0)
            {
                return (row.DataContext, -y / row.Bounds.Height);
            }
        }

        return default;
    }

    private static void AssertTop(Window window, object? row, double share)
    {
        var (after, shareAfter) = Top(window);
        Assert.Same(row, after);
        Assert.InRange(shareAfter, share - 0.05, share + 0.05);
    }

    private static Dictionary<object, TextLayout> Titles(Window window) => Built(window)
        .ToDictionary(static c => c.DataContext!, static c => c.GetVisualDescendants().OfType<TextBlock>().First().TextLayout);

    private static int Changed(Dictionary<object, TextLayout> before, Dictionary<object, TextLayout> after) =>
        before.Count(pair => !ReferenceEquals(pair.Value, after[pair.Key]));

    private static void WithTextSize(Action body)
    {
        try
        {
            body();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PickListNearTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    private sealed class Card(string id) : IListed
    {
        public string Id => id;

        public string Title { get; set; } = "Card " + id;

        public string Summary => "needs you";
    }
}
