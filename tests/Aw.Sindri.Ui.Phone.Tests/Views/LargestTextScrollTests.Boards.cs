using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The pills that pick a board, at the largest text, when two boards of one long name show their repos (issue 6105).</summary>
public sealed partial class LargestTextScrollTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_board_pill_with_a_long_repo_is_whole_and_inside_the_page(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("6c-boards-icons", open);
        var tab = (BoardsViewModel)view.GetVisualDescendants().OfType<BoardsView>().Single(static v => v.IsEffectivelyVisible).DataContext!;
        FrameFile.Save(window, $"phone-boards-icons-largest{(open ? "-open" : string.Empty)}");

        var pills = view.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.DataContext is PhoneChoice choice && tab.Boards.Contains(choice))
            .ToList();

        Assert.Equal(tab.Boards.Count, pills.Count);
        Assert.Contains(pills, static p => (p.Content as string)?.Contains("/payments-and-billing-service", StringComparison.Ordinal) == true);
        foreach (var pill in pills)
        {
            pill.BringIntoView();
            Settle();
            var words = pill.GetVisualDescendants().OfType<TextBlock>().Single();
            var area = Area(pill, window);
            Assert.True(words.TextLayout.TextLines.Sum(static line => line.Length) >= words.Text!.Length, $"words are left out of '{words.Text}'");
            Assert.True(area.Left >= -Edge && area.Right <= window.ClientSize.Width + Edge, $"'{words.Text}' is at {area}");
            Assert.True(words.Bounds.Width <= pill.Bounds.Width + Edge && words.Bounds.Height <= pill.Bounds.Height + Edge, $"'{words.Text}' is {words.Bounds.Size} in a pill of {pill.Bounds.Size}");
            Assert.True(Seen(pill, window).Height >= Math.Min(Reach, pill.Bounds.Height), $"'{words.Text}' shows {Seen(pill, window)}");
        }

        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_first_and_last_line_of_a_tall_board_pill_stay_inside_its_round_corners(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("6c-boards-icons", open);
        var pill = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && (b.Content as string)?.Contains("/payments-and-billing-service", StringComparison.Ordinal) == true);
        var words = pill.GetVisualDescendants().OfType<TextBlock>().Single();
        var origin = words.TranslatePoint(default, pill)!.Value;
        var lines = words.TextLayout.TextLines;
        Assert.True(lines.Count > 1, "the pill has one line");

        var first = new Rect(origin.X + lines[0].Start, origin.Y, lines[0].Width, lines[0].Height);
        var last = new Rect(origin.X + lines[^1].Start, origin.Y + lines.Take(lines.Count - 1).Sum(static l => l.Height), lines[^1].Width, lines[^1].Height);
        Point[] corners = [first.TopLeft, first.TopRight, last.BottomLeft, last.BottomRight];

        Assert.All(corners, corner => Assert.True(Within(corner, pill), $"'{words.Text}' crosses the border at {corner} of a pill of {pill.Bounds.Size}"));
        window.Close();
    });

    [Fact]
    public Task A_board_pill_of_one_line_is_as_high_as_before() => OnUi(1, () =>
    {
        var (window, view) = Open("6c-boards-icons", open: false);
        var pill = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && (b.Content as string)?.EndsWith("Sprint", StringComparison.Ordinal) == true);

        Assert.Equal(44, pill.Bounds.Height, Edge);
        window.Close();
    });

    [Fact]
    public Task The_open_phone_keeps_room_for_the_list_under_tall_pills_and_shows_the_picked_column() => OnUi(Largest, () =>
    {
        var (window, view) = Open("6c-boards-icons", open: true);
        Settle();
        FrameFile.Save(window, "phone-boards-pills-open");

        var list = Seen(List(view, "6c-boards-icons"), window);
        var picked = view.GetVisualDescendants().OfType<Button>()
            .Single(static b => b.IsEffectivelyVisible && b.DataContext is PhoneChoice { IsOn: true } choice && choice.Label.StartsWith("In Progress", StringComparison.Ordinal));

        Assert.True(list.Height >= 2 * Reach, $"the list shows {list}");
        Assert.True(Seen(picked, window).Height >= picked.Bounds.Height - Edge, $"the picked column shows {Seen(picked, window)} of {Area(picked, window)}");
        window.Close();
    });

    [Fact]
    public Task With_a_refusal_note_and_the_keyboard_up_the_open_phones_pills_keep_a_buttons_height() => OnUi(Largest, () =>
    {
        var (window, view) = Open("6c-boards-icons", open: true);
        var tab = (BoardsViewModel)view.GetVisualDescendants().OfType<BoardsView>().Single(static v => v.IsEffectivelyVisible).DataContext!;
        tab.Refused.Text = "This card changed since the board was read. Look at it again, then move it.";
        Settle();

        // why: the pills lose their height only while the note leaves 132 to 176 points, just too much for the page to scroll
        const double Left = 150;
        const double Low = 100;
        var sides = view.GetVisualDescendants().OfType<Grid>().Single(static g => g.IsEffectivelyVisible && string.Equals(g.Name, "Sides", StringComparison.Ordinal));
        view.Fit(default, Low);
        Settle();
        view.Fit(default, Low + sides.Bounds.Height - Left);
        Settle();
        Settle();
        Assert.Equal(Left, sides.Bounds.Height, 1.0);

        var pills = view.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => string.Equals(s.Name, "PillScroll", StringComparison.Ordinal));
        Assert.True(pills.Bounds.Height >= Reach - Edge, $"the pills have {pills.Bounds.Height} points");
        window.Close();
    });

    // whether a point of the pill lies inside its rounded border; a radius larger than half a side is drawn as half that side
    private static bool Within(Point at, Button pill)
    {
        var (width, height) = (pill.Bounds.Width, pill.Bounds.Height);
        var round = Math.Min(pill.CornerRadius.TopLeft, Math.Min(width, height) / 2);
        var across = Math.Max(0, Math.Max(round - at.X, at.X - (width - round)));
        var down = Math.Max(0, Math.Max(round - at.Y, at.Y - (height - round)));
        return (across * across) + (down * down) <= round * round;
    }
}
