using Avalonia;
using Avalonia.Controls;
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

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    public Task A_change_of_the_text_size_measures_as_few_rows_of_500_as_of_20(double place) => OnUi(() => WithTextSize(() =>
    {
        var few = Measured(20, place);
        var many = Measured(500, place);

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
        var before = Layouts(window);
        Assert.Equal(500, before.Count);

        TextSize(1.5);

        Assert.InRange(Changed(before, Layouts(window)), 1, NearRows);
        window.Close();
    }));

    [Theory]
    [InlineData(0, 1, 1.5)]
    [InlineData(0.5, 1, 1.5)]
    [InlineData(1, 1, 1.5)]
    [InlineData(0, 1.5, 1)]
    [InlineData(0.5, 1.5, 1)]
    [InlineData(1, 1.5, 1)]
    public Task A_change_of_the_text_size_keeps_the_read_row_with_true_heights(double place, double from, double to) => OnUi(() => WithTextSize(() =>
    {
        TextSize(to);
        var truth = Heights(open: false, 150);
        TextSize(from);
        var window = At(150, place);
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
        TextSize(1.3);
        var truth = Heights(open: false, 150);
        TextSize(1);
        var window = At(150, place);
        var (row, share) = Edge(window);

        TextSize(1.5);
        TextSize(1.3);

        AssertKept(window, place, row, share);
        AssertTrue(window, truth);

        // why: two in one job, with no layout between them
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, 1.5);
        PhoneTextScale.Apply(resources, 1.3);
        Dispatcher.UIThread.RunJobs();

        AssertKept(window, place, row, share);
        AssertTrue(window, truth);
        window.Close();
    }));

    [Theory]
    [InlineData(1, 1.5)]
    [InlineData(1.5, 1)]
    public Task Scrolling_after_a_change_of_the_text_size_shows_true_heights(double from, double to) => OnUi(() => WithTextSize(() =>
    {
        TextSize(to);
        var truth = Heights(open: false, 150);
        TextSize(from);
        var window = At(150, 0.5);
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
    private static Window At(int count, double place)
    {
        var (window, _) = Built(open: false, count);
        ScrollTo(window, place * (Scroll(window).Extent.Height - Scroll(window).Viewport.Height));
        return window;
    }

    // How many messages were laid out again when the text grew.
    private static int Measured(int count, double place)
    {
        TextSize(1);
        var window = At(count, place);
        var before = Layouts(window);
        Assert.Equal(count, before.Count);

        TextSize(1.5);

        var changed = Changed(before, Layouts(window));
        Assert.All(Visible(window), static row => Assert.All(
            row.GetVisualDescendants().OfType<SelectableTextBlock>(),
            static text => Assert.Equal(25.5, text.FontSize)));
        window.Close();
        return changed;
    }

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
