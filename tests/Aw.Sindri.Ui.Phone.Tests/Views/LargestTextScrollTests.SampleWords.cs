using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// Every wording of a card's priority and due date is in the sample board and is drawn whole, closed and open, at normal and the largest text
/// (issue 6105). The sample's clock stands at 2026-01-01.
/// </summary>
public sealed partial class LargestTextScrollTests
{
    private static readonly SampleCard[] _samples =
    [
        new("card_1", "Hands-off:Warning|urgent priority:Error|Overdue: 2025-12-31:Error", "Hands-off \u00B7 urgent priority \u00B7 Overdue: 2025-12-31"),
        new("card_2", "high priority:Warning|Due 2026-01-01:Neutral", "high priority"),
        new("card_3", "medium priority:Neutral|Due 2027-01-15:Neutral", "medium priority"),
        new("card_4", "low priority:Neutral", "low priority"),
        new("card_5", "high priority:Warning|Overdue: yesterday:Error", "high priority \u00B7 Overdue: yesterday"),
        new("card_6", "priority: high:Warning|due today:Neutral", "priority: high"),
        new("card_7", "high-priority:Warning", "high-priority"),
        new("card_8", string.Empty, string.Empty),
    ];

    // why: a done card asks for nothing, so its row has no mark and no date, and its page has no colour
    private static readonly SampleCard _done = new("card_9", "Hands-off:Neutral|urgent priority:Neutral|Due 2025-12-31:Neutral", "urgent priority");

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, Largest)]
    [InlineData(true, 1)]
    [InlineData(true, Largest)]
    public Task Every_wording_of_the_sample_cards_is_drawn_whole(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("6e-boards-details", open);
        var tab = (BoardsViewModel)view.GetVisualDescendants().OfType<BoardsView>().Single(static v => v.IsEffectivelyVisible).DataContext!;
        var name = $"phone-card-words{(open ? "-open" : string.Empty)}{(text > 1 ? "-largest" : string.Empty)}";

        Check(window, view, tab, _samples, name);
        tab.Columns.Single(static c => c.Label.StartsWith("Done ", StringComparison.Ordinal)).Open.Execute(parameter: null);
        Settle();
        Check(window, view, tab, [_done], name);

        window.Close();
    });

    // why: the rows come first, because on the closed phone a card's page takes their place
    private static void Check(Window window, PhoneView view, BoardsViewModel tab, SampleCard[] samples, string name)
    {
        foreach (var sample in samples)
        {
            CheckRow(window, view, sample);
        }

        foreach (var sample in samples)
        {
            tab.Panes.Pick(sample.Id);
            Settle();
            FrameFile.Save(window, $"{name}-{sample.Id}");
            CheckPage(window, view, sample);
        }
    }

    private static void CheckRow(Window window, PhoneView view, SampleCard sample)
    {
        var row = view.GetVisualDescendants().OfType<Button>()
            .Single(b => b.IsEffectivelyVisible && b.DataContext is ListRow list && string.Equals(list.Id, sample.Id, StringComparison.Ordinal));
        var lines = row.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
        var summary = ((ListRow)row.DataContext!).Summary;

        Assert.Equal(sample.Row.Contains("Hands-off", StringComparison.Ordinal), summary.Contains("Hands-off", StringComparison.Ordinal));
        if (sample.Row.Length == 0)
        {
            Assert.DoesNotContain("priority", summary, StringComparison.Ordinal);
            Assert.DoesNotContain("ue ", summary, StringComparison.Ordinal);
        }
        else
        {
            Assert.EndsWith(sample.Row, summary, StringComparison.Ordinal);
        }

        foreach (var words in lines)
        {
            Whole(window, words);
        }
    }

    private static void CheckPage(Window window, PhoneView view, SampleCard sample)
    {
        var chips = view.GetVisualDescendants().OfType<Border>()
            .Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("chip") && b.DataContext is PhoneChip chip && IsSaved(chip.Text))
            .ToList();

        Assert.Equal(sample.Page, string.Join('|', chips.Select(static c => (PhoneChip)c.DataContext!).Select(static c => $"{c.Text}:{c.Tone}")));
        foreach (var chip in chips)
        {
            Whole(window, (TextBlock)chip.Child!);
        }
    }

    // a chip of the hands-off mark, the priority or the due date
    private static bool IsSaved(string words) =>
        string.Equals(words, "Hands-off", StringComparison.Ordinal) || words.Contains("priority", StringComparison.Ordinal)
        || words.StartsWith("Due ", StringComparison.Ordinal) || words.StartsWith("due ", StringComparison.Ordinal) || words.StartsWith("Overdue", StringComparison.Ordinal);

    // all of its characters are laid out, it is inside the page's width, and scrolling to it shows it
    private static void Whole(Window window, TextBlock words)
    {
        words.BringIntoView();
        Settle();
        var area = Area(words, window);
        Assert.True(words.TextLayout.TextLines.Sum(static line => line.Length) >= words.Text!.Length, $"words are left out of '{words.Text}'");
        Assert.True(area.Left >= -Edge && area.Right <= window.ClientSize.Width + Edge, $"'{words.Text}' is at {area}");
        Assert.True(Seen(words, window).Height >= Math.Min(Reach, words.Bounds.Height) - Edge, $"'{words.Text}' shows {Seen(words, window)}");
    }

    private sealed record SampleCard(string Id, string Page, string Row);
}
