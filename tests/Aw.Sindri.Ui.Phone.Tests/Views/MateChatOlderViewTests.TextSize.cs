using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>A change of the text size with many rows built (issue 7117): only the rows near the visible part are measured, and the read row stays.</content>
public sealed partial class MateChatOlderViewTests
{
    // under three screens of rows at either size
    private const int NearRows = 40;

    // iOS's largest: body text at 53 points where the default is 17
    private const double Biggest = 53d / 17;

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 0.5)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 0.5)]
    [InlineData(true, 1)]
    public Task A_change_of_the_text_size_measures_as_few_rows_of_500_as_of_20(bool open, double place) => OnUi(() => WithTextSize(() =>
    {
        var few = Measured(open, 20, place);
        var many = Measured(open, 500, place);

        Assert.InRange(few, 1, 20);
        Assert.InRange(many, 1, Math.Min(NearRows, few + 5));
    }));

    [Fact]
    public Task An_agents_chat_with_500_rows_measures_only_those_near_the_screen() => OnUi(() => WithTextSize(() =>
    {
        var computer = new Computer(500);
        var chat = new ChatTalk(
            (_, _, _) => computer.Read(),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            new StillClock(), SessionWords.Subject)
        {
            ReadOlder = (before, _, _) => computer.Before(before),
        };
        chat.Shown(on: true);
        var window = Opened(Closed, chat);
        ToTop(window);
        var (before, captions) = (Layouts(window), Captions(window));
        Assert.Equal(500, before.Count);

        TextSize(1.5);

        Assert.InRange(Changed(before, Layouts(window)), 1, NearRows);
        Assert.InRange(Changed(captions, Captions(window)), 1, NearRows);
        window.Close();
    }));

    [Theory]
    [InlineData(false, 0, 1, 1.5)]
    [InlineData(false, 0.5, 1, 1.5)]
    [InlineData(false, 1, 1, 1.5)]
    [InlineData(false, 0, 1.5, 1)]
    [InlineData(false, 0.5, 1.5, 1)]
    [InlineData(false, 1, 1.5, 1)]
    [InlineData(true, 0, 1, 1.5)]
    [InlineData(true, 0.5, 1, 1.5)]
    [InlineData(true, 1, 1, 1.5)]
    [InlineData(true, 0.5, 1.5, 1)]
    [InlineData(false, 0.5, 1, Biggest)]
    [InlineData(false, 1, 1, Biggest)]
    [InlineData(true, 0.5, 1, Biggest)]
    [InlineData(false, 0.5, Biggest, 1)]
    [InlineData(true, 0.5, Biggest, 1)]
    public Task A_change_of_the_text_size_keeps_the_read_row_with_true_heights(bool open, double place, double from, double to) => OnUi(() => WithTextSize(() =>
    {
        TextSize(to);
        var truth = Heights(open, 150);
        TextSize(from);
        var window = At(open, 150, place);
        var (row, share) = Edge(window);

        TextSize(to);

        AssertKept(window, place, row, share);
        AssertTrue(window, truth);
        window.Close();
    }));

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    public Task Two_changes_of_the_text_size_in_a_row_keep_the_read_row(double place) => OnUi(() => WithTextSize(() =>
    {
        var atOne = Heights(open: false, 150);
        TextSize(1.3);
        var atMore = Heights(open: false, 150);
        TextSize(1);
        var window = At(open: false, 150, place);
        var (row, share) = Edge(window);

        TextSize(1.5);
        TextSize(1.3);

        AssertKept(window, place, row, share);
        AssertTrue(window, atMore);

        // why: two in one job, with no layout between them
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, 1.5);
        PhoneTextScale.Apply(resources, 1);
        Dispatcher.UIThread.RunJobs();

        AssertKept(window, place, row, share);
        AssertTrue(window, atOne);
        window.Close();
    }));

    [Theory]
    [InlineData(false, 1, 1.5)]
    [InlineData(false, 1.5, 1)]
    [InlineData(false, 1, Biggest)]
    [InlineData(false, Biggest, 1)]
    [InlineData(true, 1, Biggest)]
    [InlineData(true, Biggest, 1)]
    public Task Scrolling_after_a_change_of_the_text_size_shows_true_heights(bool open, double from, double to) => OnUi(() => WithTextSize(() =>
    {
        TextSize(to);
        var truth = Heights(open, 150);
        TextSize(from);
        var window = At(open, 150, 0.5);
        TextSize(to);
        var scroll = Scroll(window);

        foreach (var step in (double[])[-250, 250])
        {
            for (var i = 0; i < 100 && (step < 0 ? scroll.Offset.Y > -step : scroll.Offset.Y + scroll.Viewport.Height + step < scroll.Extent.Height); i++)
            {
                var row = Visible(window)[step < 0 ? 0 : ^1];
                var y = row.TranslatePoint(default, scroll)!.Value.Y;

                ScrollTo(window, scroll.Offset.Y + step);

                Assert.InRange(row.TranslatePoint(default, scroll)!.Value.Y, y - step - 1, y - step + 1);
                AssertTrue(window, truth);
            }
        }

        window.Close();
    }));

    [Theory]
    [InlineData(false, 0.5)]
    [InlineData(false, 1)]
    [InlineData(true, 0.5)]
    [InlineData(true, 1)]
    public Task The_largest_text_size_and_back_lay_out_only_the_rows_near_the_screen_of_500(bool open, double place) => OnUi(() => WithTextSize(() =>
    {
        var window = At(open, 500, place);
        var before = Layouts(window);
        Assert.Equal(500, before.Count);

        TextSize(Biggest);
        var there = Layouts(window);
        TextSize(1);

        Assert.InRange(Changed(before, there), 1, NearRows);
        Assert.InRange(Changed(there, Layouts(window)), 1, NearRows);
        window.Close();
    }));

    // why: the sizes are the app's, and every test after this one reads them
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

    private static void TextSize(double scale)
    {
        PhoneTextScale.Apply(Application.Current!.Resources, scale);
        Dispatcher.UIThread.RunJobs();
    }

    // A view with every row built, read at a share of the way down: 0 is the top, 1 the end.
    private static Window At(bool open, int count, double place)
    {
        var (window, _) = Built(open, count);
        ScrollTo(window, place * (Scroll(window).Extent.Height - Scroll(window).Viewport.Height));
        return window;
    }

    // How many messages were laid out again when the text grew.
    private static int Measured(bool open, int count, double place)
    {
        TextSize(1);
        var window = At(open, count, place);
        var (before, captions) = (Layouts(window), Captions(window));
        Assert.Equal(count, before.Count);

        TextSize(1.5);

        var changed = Math.Max(Changed(before, Layouts(window)), Changed(captions, Captions(window)));
        Assert.All(Visible(window), static row => Assert.All(
            row.GetVisualDescendants().OfType<SelectableTextBlock>(),
            static text => Assert.Equal(25.5, text.FontSize)));
        window.Close();
        return changed;
    }

    // The small line under each message, which a change must reach as rarely as its words.
    private static Dictionary<object, TextLayout> Captions(Window window) => Talk(window).GetRealizedContainers()
        .Where(static c => c.DataContext is ChatBubble)
        .ToDictionary(static c => c.DataContext!, static c => Caption(c).TextLayout);

    private static TextBlock Caption(Control row) => row.GetVisualDescendants().OfType<TextBlock>()
        .Single(static t => t.Classes.Contains("phone-caption") && t.Parent is StackPanel message && message.Classes.Contains("message"));

    private static void AssertKept(Window window, double place, object? row, double share)
    {
        if (place >= 1)
        {
            Assert.True(AtEnd(Scroll(window)));
            return;
        }

        var (after, shareAfter) = Edge(window);
        Assert.Same(row, after);
        Assert.InRange(shareAfter, share - 0.02, share + 0.02);
    }
}
