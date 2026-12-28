using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>Rows after a change of the text size (issue 7117): far ones keep the old sizes, and those that come near, are new or are older get the new ones.</content>
public sealed partial class MateChatOlderViewTests
{
    [Fact]
    public Task A_far_row_keeps_its_old_sizes_until_it_comes_near() => OnUi(() => WithTextSize(() =>
    {
        var (window, _) = Built(open: false, new Computer(150) { LongFirst = true });
        var far = Row(window, "message 1 ");
        var (caption, height) = (Caption(far).TextLayout, far.Bounds.Height);
        AssertSizes(far, words: 17, caption: 13.5, button: 16);

        TextSize(1.5);

        AssertSizes(far, words: 17, caption: 13.5, button: 16);
        Assert.Same(caption, Caption(far).TextLayout);

        // why: taller lines, and more of them in a long message only, so the guess grows by less than the square of the size: the size to the power 1.5
        var guess = height * Math.Pow(1.5, 1.5);
        Assert.InRange(far.Bounds.Height, guess - 1, guess + 1);

        ToTop(window);

        AssertSizes(far, words: 25.5, caption: 20.25, button: 24);
        window.Close();
    }));

    [Theory]
    [InlineData(false, 1.5)]
    [InlineData(true, 1.5)]
    [InlineData(true, Biggest)]
    public Task A_fold_with_a_change_of_the_text_size_keeps_the_read_row(bool fromOpen, double size) => OnUi(() => WithTextSize(() =>
    {
        TextSize(size);
        var truth = Heights(!fromOpen, 150);
        TextSize(1);
        var (window, _) = Built(fromOpen, 150);
        ScrollTo(window, Scroll(window).Extent.Height / 2);
        var (row, share) = Edge(window);
        var before = Layouts(window);

        PhoneTextScale.Apply(Application.Current!.Resources, size);
        Fold(window, !fromOpen);

        AssertKept(window, 0.5, row, share);
        AssertTrue(window, truth);
        Assert.InRange(Changed(before, Layouts(window)), 1, FewRows);
        window.Close();
    }));

    [Theory]
    [InlineData(0.5)]
    [InlineData(1)]
    public Task A_new_message_after_a_change_of_the_text_size_has_the_new_sizes(double place) => OnUi(() => WithTextSize(() =>
    {
        var (window, chat) = Built(open: false, 150);
        ScrollTo(window, place * (Scroll(window).Extent.Height - Scroll(window).Viewport.Height));
        TextSize(1.5);
        var (row, share) = Edge(window);

        chat.Lines.Add(new ChatBubble(new MateMessageView(151, "mate", DateTimeOffset.UnixEpoch, "One more."), new StillClock()));
        Dispatcher.UIThread.RunJobs();

        AssertKept(window, place, row, share);
        if (place >= 1)
        {
            var added = Talk(window).GetRealizedContainers().Single(static c => c.DataContext is ChatBubble { Text: "One more." });
            Assert.Equal(25.5, added.GetVisualDescendants().OfType<SelectableTextBlock>().Single().FontSize);
        }

        window.Close();
    }));

    [Fact]
    public Task Older_rows_after_a_change_of_the_text_size_have_true_heights() => OnUi(() => WithTextSize(() =>
    {
        TextSize(1.5);
        var truth = Heights(open: false, 120);
        TextSize(1);
        var (window, chat) = Show(Closed, new Computer(120));

        TextSize(1.5);
        ToTop(window);

        Assert.Equal(120, chat.Lines.Count);
        AssertTrue(window, truth);
        window.Close();
    }));

    [Theory]
    [InlineData(1, 1.5)]
    [InlineData(1.5, 1)]
    public Task The_first_frame_after_a_jump_at_another_text_size_shows_true_heights(double from, double to) => OnUi(() => WithTextSize(() =>
    {
        TextSize(to);
        var truth = Heights(open: false, 150);
        TextSize(from);
        var window = At(open: false, 150, 0.5);
        TextSize(to);

        var (talk, target) = (Talk(window), Scroll(window).Extent.Height / 6);
        Scroll(window).Offset = new Vector(0, target);
        var edge = target - talk.Bounds.Y;
        var row = talk.GetRealizedContainers().First(c => c.Bounds.Bottom > edge);
        var (line, share) = (row.DataContext, (edge - row.Bounds.Y) / row.Bounds.Height);
        Frame(window);

        AssertTrue(window, truth);
        AssertKept(window, 0.5, line, share);
        window.Close();
    }));

    private static void AssertSizes(Control row, double words, double caption, double button)
    {
        Assert.Equal(words, row.GetVisualDescendants().OfType<SelectableTextBlock>().Single().FontSize);
        Assert.Equal(caption, Caption(row).FontSize);
        Assert.Equal(button, row.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Content as string, "Show all", StringComparison.Ordinal)).FontSize);
    }
}
