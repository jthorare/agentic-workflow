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
        Assert.Contains(chips, static c => string.Equals((c.Child as TextBlock)?.Text, "Hands-off", StringComparison.Ordinal));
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
    public Task The_closed_phone_shows_the_whole_list_row_of_a_hands_off_urgent_and_overdue_card() => OnUi(Largest, () =>
    {
        var (window, view) = Open("6e-boards-details", open: false);
        var words = view.GetVisualDescendants().OfType<TextBlock>()
            .Single(static t => t.IsEffectivelyVisible && t.Text?.Contains("Hands-off", StringComparison.Ordinal) == true);
        words.BringIntoView();
        Settle();
        FrameFile.Save(window, "phone-card-row-largest");

        Assert.Contains("urgent priority", words.Text, StringComparison.Ordinal);
        Assert.Contains("Overdue: 2020-01-31", words.Text, StringComparison.Ordinal);
        var area = Area(words, window);
        Assert.True(words.TextLayout.TextLines.Sum(static line => line.Length) >= words.Text!.Length, $"words are left out of '{words.Text}'");
        Assert.True(area.Left >= -Edge && area.Right <= window.ClientSize.Width + Edge, $"'{words.Text}' is at {area}");
        Assert.True(Seen(words, window).Height >= words.Bounds.Height - Edge, $"'{words.Text}' shows {Seen(words, window)}");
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_reply_box_and_Send_are_reached_under_a_cards_saved_details(bool open) => OnUi(Largest, () =>
    {
        var (window, view) = Open("6e-boards-details", open);
        var row = view.GetVisualDescendants().OfType<Button>().First(static b => b.IsEffectivelyVisible && b.DataContext is ListRow);
        row.Command!.Execute(row.CommandParameter);
        Settle();

        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        var send = view.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Send", StringComparison.Ordinal));
        foreach (var control in new Control[] { box, send })
        {
            control.BringIntoView();
            Settle();
            var seen = Seen(control, window);
            Assert.True(seen.Height >= Math.Min(Reach, control.Bounds.Height) && seen.Width >= control.Bounds.Width - Edge, $"{control.GetType().Name} shows {seen} of {Area(control, window)}");
        }

        window.Close();
    });
}
