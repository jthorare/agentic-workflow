using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>A fold while the keyboard takes the room (issue 6039): closing it shows more rows than were near before, and each has its own height.</content>
public sealed partial class MateChatOlderViewTests
{
    // what an open keyboard leaves of the page
    private const double UnderKeyboard = 220;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_fold_with_the_keyboard_open_then_closed_keeps_the_read_row(bool fromOpen) => OnUi(() =>
    {
        var truth = Heights(!fromOpen, 150);
        var (window, _) = Built(fromOpen, 150);
        window.Height = UnderKeyboard;
        Dispatcher.UIThread.RunJobs();
        ScrollTo(window, Scroll(window).Extent.Height / 2);
        window.Width = fromOpen ? Closed : Open;
        Dispatcher.UIThread.RunJobs();
        var (row, share) = Edge(window);

        window.Height = fromOpen ? ClosedTall : OpenTall;
        Frame(window);

        AssertTrue(window, truth);
        var (after, shareAfter) = Edge(window);
        Assert.Same(row, after);
        Assert.InRange(shareAfter, share - 0.02, share + 0.02);
        window.Close();
    });
}
