using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A read that changes many rows goes through the list once, and leaves it as going through it after each row did.</summary>
public sealed partial class PickListNearTests
{
    [Fact]
    public Task Another_column_of_100_cards_takes_one_pass() => OnUi(() =>
    {
        var (window, items, panes) = Show(count: 100);
        var list = List(window);
        list.AllRows = true;
        Dispatcher.UIThread.RunJobs();
        var before = list.Passes;

        Replace(items, panes, 100, 100);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, list.Passes - before);
        Assert.Equal(Ids(100, 100), Built(window).Select(static r => ((ListRow)r.DataContext!).Id), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task The_rows_that_stay_keep_what_was_built_for_them() => OnUi(() =>
    {
        var (window, items, panes) = Show(count: 10);
        var before = Built(window);

        items.RemoveAt(3);
        items.Add(new Card("10"));
        panes.Update();
        Dispatcher.UIThread.RunJobs();

        var after = Built(window);
        Assert.Equal(before.Where(static (_, i) => i != 3), after.Take(9));
        Assert.Equal(["0", "1", "2", "4", "5", "6", "7", "8", "9", "10"], after.Select(static r => ((ListRow)r.DataContext!).Id), StringComparer.Ordinal);
        window.Close();
    });

    // why: the row that comes back is another object, with its own tap and its own mark
    [Fact]
    public Task Rows_that_left_and_came_back_in_one_turn_are_the_new_ones() => OnUi(() =>
    {
        var (window, items, panes) = Show(count: 10);
        List<IListed> cards = [.. items];

        items.Clear();
        panes.Update();
        items.AddRange(cards);
        panes.Update();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(List(window).Source!, Built(window).Select(static r => r.DataContext!), ReferenceEqualityComparer.Instance);
        window.Close();
    });

    [Fact]
    public Task Another_column_starts_with_a_few_rows_also_after_all_were_built() => OnUi(() =>
    {
        var (window, items, panes) = Show(count: 100);
        for (var i = 0; i < 20 && Built(window).Count < 100; i++)
        {
            ScrollTo(window, Scroll(window).Extent.Height);
        }

        ScrollTo(window, 0);

        Replace(items, panes, 100, 100);
        Dispatcher.UIThread.RunJobs();

        Assert.InRange(Built(window).Count, 10, Few);
        window.Close();
    });

    private static NearItems List(Window window) => ((PickList)Scroll(window).Content!).RowList;

    private static IEnumerable<string> Ids(int from, int count) => Enumerable.Range(from, count).Select(static i => i.ToString(CultureInfo.InvariantCulture));

    private static void Replace(List<IListed> items, ListDetail panes, int from, int count)
    {
        items.Clear();
        items.AddRange(Ids(from, count).Select(static id => new Card(id)));
        panes.Update();
    }
}
