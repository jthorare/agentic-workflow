using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A list that builds its rows as it rolls (issue 7253): the finger that stops it opens nothing, also on a row just built.</summary>
public sealed partial class StopRollTests
{
    private const int GrowingCards = 300;

    // closed: Boards' column; open: Needs You's list beside a card
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_row_built_during_a_roll_takes_no_press_from_the_stopping_touch(double width, double height) => OnUi(() =>
    {
        var (phone, scroll, _, _) = Growing(width, height);
        using var shown = phone;
        using var coast = new Coast(scroll.FindDescendantOfType<Avalonia.Controls.Presenters.ScrollContentPresenter>()!);
        var first = BuiltRows(scroll);

        var row = RollOnto(phone, scroll, first);

        Assert.InRange(BuiltRows(scroll), first + 1, GrowingCards);
        Assert.Equal(0, coast.Ended);

        phone.Touch(row);

        Assert.Equal(0, phone.Clicks);

        phone.Touch(row);

        Assert.Equal(1, phone.Clicks);
    });

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_read_in_the_middle_of_a_roll_leaves_the_stopping_touch_nobodys(double width, double height) => OnUi(() =>
    {
        var (phone, scroll, cards, panes) = Growing(width, height);
        using var shown = phone;
        using var coast = new Coast(scroll.FindDescendantOfType<Avalonia.Controls.Presenters.ScrollContentPresenter>()!);
        var first = BuiltRows(scroll);
        _ = RollOnto(phone, scroll, first);

        cards.Insert(0, new GrowingCard("-1"));
        panes.Update();
        Fingers.Draw(phone.Window);

        Assert.Equal(0, coast.Ended);
        phone.Touch(Reachable(phone, scroll, first - 1));

        Assert.Equal(0, phone.Clicks);
    });

    private static (Phone Phone, ScrollViewer Scroll, List<IListed> Cards, ListDetail Panes) Growing(double width, double height)
    {
        List<IListed> cards = [.. Enumerable.Range(0, GrowingCards).Select(static i => new GrowingCard(i.ToString(CultureInfo.InvariantCulture)))];
        var wide = width >= 700;
        var panes = new ListDetail(cards, pages: true) { IsWide = wide };
        var scroll = new ScrollViewer { Content = new PickList { DataContext = panes } };
        var page = new Grid { ColumnDefinitions = new ColumnDefinitions(wide ? "*,*" : "*"), Children = { scroll } };
        if (wide)
        {
            var card = new ScrollViewer { Content = new Border { Height = 2000 } };
            Grid.SetColumn(card, 1);
            page.Children.Add(card);
        }

        var phone = new Phone(page, width, height);
        panes.Update();
        Fingers.Draw(phone.Window);
        return (phone, scroll, cards, panes);
    }

    private static int BuiltRows(ScrollViewer scroll) => ((PickList)scroll.Content!).RowList.GetRealizedContainers().Count();

    // to the end of what is built, which builds more, then on among the new rows
    private static Button RollOnto(Phone phone, ScrollViewer scroll, int first)
    {
        var end = scroll.Extent.Height - scroll.Viewport.Height;
        scroll.Offset = new Vector(0, end);
        Fingers.Draw(phone.Window);
        scroll.Offset = new Vector(0, end + (scroll.Viewport.Height / 2));
        Fingers.Draw(phone.Window);
        return Reachable(phone, scroll, first);
    }

    // a row from the one numbered `from` on that a finger can reach
    private static Button Reachable(Phone phone, ScrollViewer scroll, int from) => scroll.GetVisualDescendants().OfType<Button>()
        .First(b => b.DataContext is ListRow row && int.Parse(row.Id, CultureInfo.InvariantCulture) >= from
            && phone.Window.GetVisualAt(Fingers.Middle(phone.Window, b)) is { } hit && (ReferenceEquals(hit, b) || b.IsVisualAncestorOf(hit)));

    private sealed class GrowingCard(string id) : IListed
    {
        public string Id => id;

        public string Title => "Card " + id;

        public string Summary => "needs you";
    }
}
