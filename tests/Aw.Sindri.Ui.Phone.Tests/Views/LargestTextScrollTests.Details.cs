using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card's priority, due date and labels at the largest text (issue 6105).</summary>
public sealed partial class LargestTextScrollTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_cards_saved_details_are_whole_and_inside_the_page(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("6e-boards-details", open);
        var row = view.GetVisualDescendants().OfType<Button>().First(static b => b.IsEffectivelyVisible && b.DataContext is ListRow);
        row.Command!.Execute(row.CommandParameter);
        Settle();
        FrameFile.Save(window, $"phone-card-details-largest{(open ? "-open" : string.Empty)}");

        var chips = view.GetVisualDescendants().OfType<Border>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("chip")).ToList();

        Assert.Contains(chips, static c => (c.Child as TextBlock)?.Text?.StartsWith("Overdue", StringComparison.Ordinal) == true);
        foreach (var chip in chips)
        {
            var words = (TextBlock)chip.Child!;
            var area = Area(chip, window);
            Assert.True(words.TextLayout.TextLines.Sum(static line => line.Length) >= words.Text!.Length, $"words are left out of '{words.Text}'");
            Assert.True(area.Left >= -Edge && area.Right <= window.ClientSize.Width + Edge, $"'{words.Text}' is at {area}");
        }

        window.Close();
    });

    [Fact]
    public Task The_closed_phone_shows_the_whole_subtask_line_of_an_opened_card() => OnUi(Largest, () =>
    {
        var (window, view) = Open("6d-boards-family", open: false);
        var row = view.GetVisualDescendants().OfType<Button>().First(static b => b.IsEffectivelyVisible && b.DataContext is ListRow);
        row.Command!.Execute(row.CommandParameter);
        Settle();

        var words = First(view, "2 of 5 done \u00B7 Part of AW-400");
        words.BringIntoView();
        Settle();
        FrameFile.Save(window, "phone-card-family-largest");

        var area = Area(words, window);
        Assert.True(words.TextLayout.TextLines.Sum(static line => line.Length) >= words.Text!.Length, $"words are left out of '{words.Text}'");
        Assert.True(area.Left >= -Edge && area.Right <= window.ClientSize.Width + Edge, $"'{words.Text}' is at {area}");
        Assert.True(Seen(words, window).Height >= words.Bounds.Height - Edge, $"'{words.Text}' shows {Seen(words, window)}");
        window.Close();
    });
}
