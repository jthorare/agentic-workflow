using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>A fold with many rows built (issue 6039): only the rows near the visible part are measured, and none shows with the other screen's height.</content>
public sealed partial class MateChatOlderViewTests
{
    private const double ClosedTall = 678;
    private const double OpenTall = 669;

    // about three screens of the shortest rows; far under the 500 that are built
    private const int FewRows = 100;

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task A_fold_with_500_rows_measures_only_those_near_the_screen(bool fromOpen, bool readsFurtherUp) => OnUi(() =>
    {
        var (window, chat) = Built(fromOpen, 500);
        if (readsFurtherUp)
        {
            ScrollTo(window, Scroll(window).Extent.Height / 2);
        }

        var before = Layouts(window);
        Assert.Equal(500, before.Count);

        Fold(window, !fromOpen);
        var there = Layouts(window);
        Fold(window, fromOpen);
        var back = Layouts(window);

        Assert.InRange(Changed(before, there), 1, FewRows);
        Assert.InRange(Changed(there, back), 1, FewRows);
        Assert.Equal(500, chat.Lines.Count);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_fold_keeps_the_read_row_where_it_was_with_true_heights(bool fromOpen) => OnUi(() =>
    {
        var truth = Heights(!fromOpen, 150);
        var (window, _) = Built(fromOpen, 150);
        ScrollTo(window, Scroll(window).Extent.Height / 2);
        var (row, share) = Edge(window);

        Fold(window, !fromOpen);

        var (after, shareAfter) = Edge(window);
        Assert.Same(row, after);
        Assert.InRange(shareAfter, share - 0.02, share + 0.02);
        AssertTrue(window, truth);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Scrolling_after_a_fold_moves_by_the_scroll_only_and_shows_true_heights(bool fromOpen) => OnUi(() =>
    {
        var truth = Heights(!fromOpen, 150);
        var (window, _) = Built(fromOpen, 150);
        ScrollTo(window, Scroll(window).Extent.Height / 2);
        Fold(window, !fromOpen);
        var scroll = Scroll(window);

        foreach (var step in (double[])[-250, 250])
        {
            for (var i = 0; i < 40 && (step < 0 ? scroll.Offset.Y > -step : scroll.Offset.Y + scroll.Viewport.Height + step < scroll.Extent.Height); i++)
            {
                var row = Visible(window)[step < 0 ? 0 : ^1];
                var y = row.TranslatePoint(default, scroll)!.Value.Y;

                ScrollTo(window, scroll.Offset.Y + step);

                Assert.InRange(row.TranslatePoint(default, scroll)!.Value.Y, y - step - 1, y - step + 1);
                AssertTrue(window, truth);
            }
        }

        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_fold_at_the_end_stays_at_the_end_with_true_heights(bool fromOpen) => OnUi(() =>
    {
        var truth = Heights(!fromOpen, 150);
        var (window, chat) = Built(fromOpen, 150);
        ScrollTo(window, Scroll(window).Extent.Height);

        Fold(window, !fromOpen);

        Assert.True(AtEnd(Scroll(window)));
        AssertTrue(window, truth);
        chat.Lines.Add(new ChatBubble(new MateMessageView(151, "mate", DateTimeOffset.UnixEpoch, "One more."), new StillClock()));
        Dispatcher.UIThread.RunJobs();
        Assert.True(AtEnd(Scroll(window)));
        window.Close();
    });

    // why: RunJobs would also run a posted job, so only the layout runs here, as before a frame. When it cancels, a row under the rows gives up what they take.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task The_first_frame_after_a_jump_shows_true_heights_at_the_same_row(bool fromOpen, bool cancels) => OnUi(() =>
    {
        var truth = Heights(!fromOpen, 150);
        var (window, _) = Built(fromOpen, 150);
        ScrollTo(window, Scroll(window).Extent.Height / 2);
        Fold(window, !fromOpen);
        if (cancels)
        {
            KeepExtent(window);
        }

        var (talk, target) = (Talk(window), Scroll(window).Extent.Height / 6);
        Scroll(window).Offset = new Vector(0, target);
        var edge = target - talk.Bounds.Y;
        var row = talk.GetRealizedContainers().First(c => c.Bounds.Bottom > edge);
        var (line, share) = (row.DataContext, (edge - row.Bounds.Y) / row.Bounds.Height);
        Frame(window);

        AssertTrue(window, truth);
        var (after, shareAfter) = Edge(window);
        Assert.Same(line, after);
        Assert.InRange(shareAfter, share - 0.02, share + 0.02);
        window.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_first_frame_after_a_tap_on_new_messages_shows_true_heights(bool fromOpen) => OnUi(() =>
    {
        var truth = Heights(!fromOpen, 150);
        var (window, chat) = Built(fromOpen, 150);
        ScrollTo(window, Scroll(window).Extent.Height / 6);
        Fold(window, !fromOpen);
        chat.Lines.Add(new ChatBubble(new MateMessageView(151, "mate", DateTimeOffset.UnixEpoch, "One more."), new StillClock()));
        Dispatcher.UIThread.RunJobs();

        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Content as string, "New messages", StringComparison.Ordinal));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Frame(window);

        Assert.True(AtEnd(Scroll(window)));
        AssertTrue(window, truth);
        window.Close();
    });

    [Fact]
    public Task A_room_of_no_width_after_a_measure_is_measured() => OnUi(() =>
    {
        var rows = new ChatRows { Children = { new Border { Height = 10 }, new Border { Height = 10 } } };
        rows.Measure(new Size(300, double.PositiveInfinity));

        rows.Measure(new Size(0, double.PositiveInfinity));

        Assert.Equal(20, rows.DesiredSize.Height);
    });

    // why: a layout may move the page, which asks for one more; a frame is drawn after that one, and no posted job runs before it
    private static void Frame(Window window)
    {
        window.UpdateLayout();
        window.UpdateLayout();
    }

    // Keeps the page as high as it is while the rows change their heights: what they gain, the room under them loses.
    private static void KeepExtent(Window window)
    {
        const double Spare = 5000;
        var talk = Talk(window);
        talk.Margin = new Thickness(0, 0, 0, Spare);
        Dispatcher.UIThread.RunJobs();
        var height = talk.Bounds.Height;
        talk.SizeChanged += (_, _) => talk.Margin = new Thickness(0, 0, 0, Spare - (talk.Bounds.Height - height));
    }

    // A view with every row built.
    private static (Window Window, ChatTalk Chat) Built(bool open, int count) => Built(open, new Computer(count));

    private static (Window Window, ChatTalk Chat) Built(bool open, Computer computer)
    {
        var (window, chat) = Show(open ? Open : Closed, computer);
        Fold(window, open);
        ToTop(window);
        ScrollTo(window, Scroll(window).Extent.Height);
        return (window, chat);
    }

    // The height of each message's row on a screen that never had another size.
    private static Dictionary<string, double> Heights(bool open, int count)
    {
        var (window, _) = Built(open, count);
        var heights = Talk(window).GetRealizedContainers().Where(static c => c.DataContext is ChatBubble)
            .ToDictionary(static c => ((ChatBubble)c.DataContext!).Text, static c => c.Bounds.Height, StringComparer.Ordinal);
        window.Close();
        return heights;
    }

    private static void Fold(Window window, bool open)
    {
        (window.Width, window.Height) = open ? (Open, OpenTall) : (Closed, ClosedTall);
        Dispatcher.UIThread.RunJobs();
    }

    private static void ScrollTo(Window window, double y)
    {
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, Math.Clamp(y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        Dispatcher.UIThread.RunJobs();
    }

    private static List<Control> Visible(Window window)
    {
        var scroll = Scroll(window);
        return [.. Talk(window).GetRealizedContainers()
            .Where(c => c.TranslatePoint(default, scroll)!.Value.Y is var y && y < scroll.Viewport.Height && y + c.Bounds.Height > 0)];
    }

    // The row at the top edge, and how much of it is above the edge.
    private static (object? Row, double Share) Edge(Window window)
    {
        var row = Visible(window)[0];
        return (row.DataContext, -row.TranslatePoint(default, Scroll(window))!.Value.Y / row.Bounds.Height);
    }

    // No visible row is cut or leaves a gap: each has the height it has on a screen of this size, and the next one starts where it ends.
    private static void AssertTrue(Window window, Dictionary<string, double> heights)
    {
        var rows = Visible(window);
        Assert.NotEmpty(rows);
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].DataContext is ChatBubble bubble && heights.TryGetValue(bubble.Text, out var height))
            {
                Assert.InRange(rows[i].Bounds.Height, height - 0.5, height + 0.5);
                Assert.InRange(rows[i].Bounds.Width, Talk(window).Bounds.Width - 0.5, Talk(window).Bounds.Width + 0.5);
            }

            if (i > 0)
            {
                Assert.InRange(rows[i].Bounds.Y, rows[i - 1].Bounds.Bottom - 0.5, rows[i - 1].Bounds.Bottom + 0.5);
            }
        }
    }

    // A text that is laid out again has a new layout.
    private static Dictionary<object, TextLayout> Layouts(Window window) => Talk(window).GetRealizedContainers()
        .Where(static c => c.DataContext is ChatBubble)
        .ToDictionary(static c => c.DataContext!, static c => c.GetVisualDescendants().OfType<SelectableTextBlock>().Single().TextLayout);

    private static int Changed(Dictionary<object, TextLayout> before, Dictionary<object, TextLayout> after) =>
        before.Count(pair => !ReferenceEquals(pair.Value, after[pair.Key]));
}
