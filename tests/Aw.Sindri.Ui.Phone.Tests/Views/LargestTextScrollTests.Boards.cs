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
}
