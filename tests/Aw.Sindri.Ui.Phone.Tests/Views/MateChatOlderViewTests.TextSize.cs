using Avalonia;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>A change of the text size with many rows built (issue 7117): as after a fold, only the rows near the visible part are laid out, and none shows at the old size.</content>
public sealed partial class MateChatOlderViewTests
{
    // one step up, and iOS's largest: body text at 53 points where the default is 17
    private const double Bigger = 1.5;
    private const double Biggest = 53d / 17;

    [Theory]
    [InlineData(false, false, Bigger)]
    [InlineData(false, true, Bigger)]
    [InlineData(true, false, Bigger)]
    [InlineData(true, true, Biggest)]
    public Task A_new_text_size_with_500_rows_lays_out_only_those_near_the_screen(bool open, bool readsFurtherUp, double size) => OnUi(() =>
    {
        try
        {
            var (window, chat) = Built(open, 500);
            if (readsFurtherUp)
            {
                ScrollTo(window, Scroll(window).Extent.Height / 2);
            }

            var before = Layouts(window);
            Assert.Equal(500, before.Count);

            TextSize(size);
            var there = Layouts(window);
            TextSize(1);
            var back = Layouts(window);

            Assert.InRange(Changed(before, there), 1, FewRows);
            Assert.InRange(Changed(there, back), 1, FewRows);
            Assert.Equal(500, chat.Lines.Count);
            window.Close();
        }
        finally
        {
            TextSize(1);
        }
    });

    [Theory]
    [InlineData(false, 1, Bigger)]
    [InlineData(true, 1, Bigger)]
    [InlineData(false, 1, Biggest)]
    [InlineData(true, 1, Biggest)]
    [InlineData(false, Biggest, 1)]
    [InlineData(true, Biggest, 1)]
    public Task A_new_text_size_keeps_the_read_row_with_true_heights(bool open, double from, double size) => OnUi(() =>
    {
        try
        {
            TextSize(size);
            var truth = Heights(open, 150);
            TextSize(from);
            var (window, _) = Built(open, 150);
            ScrollTo(window, Scroll(window).Extent.Height / 2);
            var (row, share) = Edge(window);

            TextSize(size);

            var (after, shareAfter) = Edge(window);
            Assert.Same(row, after);
            Assert.InRange(shareAfter, share - 0.02, share + 0.02);
            AssertTrue(window, truth);

            // rows that kept the old size get the new one before they are seen
            for (var i = 0; i < 6; i++)
            {
                ScrollTo(window, Scroll(window).Offset.Y - 250);
                AssertTrue(window, truth);
            }

            window.Close();
        }
        finally
        {
            TextSize(1);
        }
    });

    [Theory]
    [InlineData(false, Biggest)]
    [InlineData(true, Bigger)]
    public Task A_new_text_size_at_the_end_stays_at_the_end_with_true_heights(bool open, double size) => OnUi(() =>
    {
        try
        {
            TextSize(size);
            var truth = Heights(open, 150);
            TextSize(1);
            var (window, _) = Built(open, 150);

            TextSize(size);

            Assert.True(AtEnd(Scroll(window)));
            AssertTrue(window, truth);
            window.Close();
        }
        finally
        {
            TextSize(1);
        }
    });

    // the phone can be folded before the app has drawn the new size
    [Theory]
    [InlineData(false, Bigger)]
    [InlineData(true, Biggest)]
    public Task A_new_text_size_together_with_a_fold_keeps_the_read_row_with_true_heights(bool open, double size) => OnUi(() =>
    {
        try
        {
            TextSize(size);
            var truth = Heights(!open, 150);
            TextSize(1);
            var (window, _) = Built(open, 150);
            ScrollTo(window, Scroll(window).Extent.Height / 2);
            var (row, share) = Edge(window);

            PhoneTextScale.Apply(Application.Current!.Resources, size);
            Fold(window, !open);

            var (after, shareAfter) = Edge(window);
            Assert.Same(row, after);
            Assert.InRange(shareAfter, share - 0.02, share + 0.02);
            AssertTrue(window, truth);
            window.Close();
        }
        finally
        {
            TextSize(1);
        }
    });

    // as the phone does when the person changes the size in its Settings
    private static void TextSize(double scale)
    {
        PhoneTextScale.Apply(Application.Current!.Resources, scale);
        Dispatcher.UIThread.RunJobs();
    }
}
