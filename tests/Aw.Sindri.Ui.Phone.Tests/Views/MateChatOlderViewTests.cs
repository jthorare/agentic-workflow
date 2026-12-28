using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The drawn chat of a long conversation (issue 6039): it builds the newest rows, gets older ones near the top, and the place being read stays.</summary>
[Trait("Lane", "integration")]
public sealed class MateChatOlderViewTests
{
    private const double Closed = 381;
    private const double Open = 866;

    [Fact]
    public Task Fifty_and_500_messages_build_the_same_30_rows() => OnUi(() =>
    {
        foreach (var count in (int[])[50, 500])
        {
            var (window, _) = Show(Closed, new Computer(count));

            Assert.Equal(30, Talk(window).GetRealizedContainers().Count());
            Assert.True(AtEnd(Scroll(window)));
            window.Close();
        }
    });

    [Fact]
    public Task Near_the_top_older_rows_come_and_the_one_at_the_edge_stays_put() => OnUi(() =>
    {
        var (window, _) = Show(Closed, new Computer(120));
        var scroll = Scroll(window);
        var rows = Talk(window).GetRealizedContainers().ToList().Count;
        var first = Row(window, "message 91 ");

        // why: the job that takes the offset also adds the rows, so where the row then belongs is computed from before
        var y = first.TranslatePoint(default, scroll)!.Value.Y + scroll.Offset.Y - 100;
        scroll.Offset = new Vector(0, 100);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Talk(window).GetRealizedContainers().Count() is var now && now > rows);
        Assert.InRange(first.TranslatePoint(default, scroll)!.Value.Y, y - 1, y + 1);
        window.Close();
    });

    [Fact]
    public Task Scrolling_up_again_and_again_reaches_the_first_message() => OnUi(() =>
    {
        var computer = new Computer(230);
        var (window, chat) = Show(Closed, computer);

        ToTop(window);

        Assert.Equal(230, Talk(window).GetRealizedContainers().Count());
        Assert.Equal(0, Scroll(window).Offset.Y);
        Assert.StartsWith("message 1 ", Assert.IsType<MateBubble>(chat.Lines[0]).Text, StringComparison.Ordinal);
        Assert.Equal([181L, 131, 81, 31], computer.Asked);
        Assert.False(chat.HasNew);
        Assert.Null(chat.Start);
        window.Close();
    });

    [Fact]
    public Task A_wide_screen_of_short_messages_fills_two_screens_without_a_scroll() => OnUi(() =>
    {
        var (window, _) = Show(Open, new Computer(500, words: 0));
        var scroll = Scroll(window);

        Assert.True(scroll.Extent.Height >= 2 * scroll.Viewport.Height);
        Assert.True(AtEnd(scroll));
        window.Close();
    });

    // why: at the top the first message is under the status line's place, and a page put above it must not pull it up to the edge
    [Fact]
    public Task A_page_that_comes_at_the_very_top_moves_nothing() => OnUi(() =>
    {
        var computer = new Computer(80) { Holds = true };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        var scroll = Scroll(window);
        var first = Row(window, "message 31 ");
        var y = first.TranslatePoint(default, scroll)!.Value.Y;

        computer.Release();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(80, chat.Lines.Count);
        Assert.InRange(first.TranslatePoint(default, scroll)!.Value.Y, y - 1, y + 1);
        Assert.False(chat.HasNew);
        window.Close();
    });

    [Theory]
    [InlineData(Closed, Open)]
    [InlineData(Open, Closed)]
    public Task A_fold_while_a_page_is_on_its_way_keeps_the_message(double before, double after) => OnUi(() =>
    {
        var computer = new Computer(100) { Holds = true };
        var (window, chat) = Show(before, computer);
        ToTop(window);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, 200);
        Dispatcher.UIThread.RunJobs();
        var top = AtTop(window);

        window.Width = after;
        Dispatcher.UIThread.RunJobs();
        computer.Release();
        Dispatcher.UIThread.RunJobs();

        Assert.Same(top, AtTop(window));
        Assert.Equal((1, 100), (computer.Asked.Count, chat.Lines.Count));
        window.Close();
    });

    [Fact]
    public Task A_new_message_and_a_selection_leave_the_read_place_after_older_ones_came() => OnUi(() =>
    {
        var (window, chat) = Show(Closed, new Computer(120));
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, 100);
        var text = Row(window, "message 91 ").GetVisualDescendants().OfType<SelectableTextBlock>().Single();
        (text.SelectionStart, text.SelectionEnd) = (0, 7);
        Dispatcher.UIThread.RunJobs();
        var (place, top) = (scroll.Offset.Y, AtTop(window));

        chat.Lines.Add(new MateBubble(new MateMessageView(121, "mate", DateTimeOffset.UnixEpoch, "One more."), new StillClock()));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((place, true), (scroll.Offset.Y, chat.HasNew));
        Assert.Same(top, AtTop(window));
        Assert.Equal("message", text.SelectedText);
        Assert.Same(text, Row(window, "message 91 ").GetVisualDescendants().OfType<SelectableTextBlock>().Single());
        window.Close();
    });

    // why: a page put in above must not end or turn a roll
    [Fact]
    public Task A_finger_that_drags_goes_on_when_the_page_comes() => OnUi(() =>
    {
        var computer = new Computer(80) { Holds = true };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        var scroll = Scroll(window);
        var from = Fingers.Middle(window, scroll);
        Fingers.Draw(window);
        var finger = window.TouchBegin(from);
        window.TouchMove(finger, from + new Point(0, -20));
        window.TouchMove(finger, from + new Point(0, -40));
        var place = scroll.Offset.Y;

        computer.Release();
        Dispatcher.UIThread.RunJobs();
        var moved = scroll.Offset.Y - place;
        window.TouchMove(finger, from + new Point(0, -60));

        Assert.True(moved > 0);
        Assert.InRange(scroll.Offset.Y, place + moved + 19, place + moved + 21);
        Assert.Equal(80, chat.Lines.Count);
        window.TouchEnd(finger, from + new Point(0, -60));
        window.Close();
    });

    [Fact]
    public Task A_failed_read_says_so_over_the_chat_and_the_next_drag_tries_again() => OnUi(() =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, chat) = Show(Closed, computer);
        ToTop(window);
        Assert.Equal((1, MateChatWords.OlderFailed), (computer.Asked.Count, chat.OlderNote));
        var scroll = Scroll(window);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, MateChatWords.OlderFailed, StringComparison.Ordinal));

        Fingers.Draw(window);   // why: a touch lands on the last frame drawn
        Fingers.Swipe(window, Fingers.Middle(window, scroll), new Vector(0, 120));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, computer.Asked.Count);
        Assert.Null(chat.OlderNote);
        Assert.Equal(80, chat.Lines.Count);
        window.Close();
    });

    // why: over a huge tool result the first read can hold no message, and then no row asks for the older ones
    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_first_answer_without_a_message_reads_the_older_ones_by_itself(double width) => OnUi(() =>
    {
        var computer = new Computer(80) { Silent = true };
        var (window, chat) = Show(width, computer);

        Assert.Equal(81, computer.Asked[0]);
        Assert.NotEmpty(chat.Lines);
        Assert.True(AtEnd(Scroll(window)));
        window.Close();
    });

    private static MateMessageView Said(int seq, int words) => new(
        seq, seq % 2 == 0 ? "you" : "mate", DateTimeOffset.UnixEpoch,
        "message " + seq.ToString(CultureInfo.InvariantCulture) + " " + string.Join(' ', Enumerable.Repeat("The checks pass.", seq % 4 * words)));

    private static (Window Window, MateChat Chat) Show(double width, Computer computer)
    {
        var chat = new MateChat(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(computer.Newest()),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            new StillClock())
        {
            ReadOlder = (before, _, _) => computer.Before(before),
        };
        chat.Shown(on: true);
        var window = new Window { Width = width, Height = 600, Content = new MateChatView { DataContext = chat } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, chat);
    }

    // Scrolls up until neither the offset nor the rows change.
    private static void ToTop(Window window)
    {
        var (scroll, rows) = (Scroll(window), 0);
        while (rows != Talk(window).GetRealizedContainers().ToList().Count || scroll.Offset.Y > 0)
        {
            rows = Talk(window).GetRealizedContainers().ToList().Count;
            scroll.Offset = default;
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static ScrollViewer Scroll(Window window) => window.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => string.Equals(s.Name, "Scroll", StringComparison.Ordinal));

    private static ItemsControl Talk(Window window) => window.GetVisualDescendants().OfType<ItemsControl>().Single(static c => string.Equals(c.Name, "Talk", StringComparison.Ordinal));

    private static Control Row(Window window, string start) =>
        Talk(window).GetRealizedContainers().Single(c => c.DataContext is MateBubble b && b.Text.StartsWith(start, StringComparison.Ordinal));

    private static object? AtTop(Window window) =>
        Talk(window).GetRealizedContainers().First(c => c.TranslatePoint(new Point(0, c.Bounds.Height), Scroll(window))!.Value.Y > 0).DataContext;

    private static bool AtEnd(ScrollViewer scroll) => scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 1 && scroll.Offset.Y > 0;

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateChatOlderViewTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    // A conversation of numbered messages that answers 50 at a time, as Sindri does.
    private sealed class Computer(int count, int words = 3)
    {
        private readonly List<(TaskCompletionSource<Result<MateMessagesView>> Answer, long Before)> _held = [];

        public List<long> Asked { get; } = [];

        public bool Holds { get; init; }

        public int Fails { get; set; }

        public bool Silent { get; init; }

        public MateMessagesView Newest() => Silent ? new("a", "idle", [], Earlier: true, Before: count + 1) : Part(count + 1);

        public Task<Result<MateMessagesView>> Before(long before)
        {
            Asked.Add(before);
            if (Fails-- > 0)
            {
                return Task.FromResult<Result<MateMessagesView>>(SindriUiErrors.Unreachable.With("the link dropped"));
            }

            if (!Holds)
            {
                return Task.FromResult<Result<MateMessagesView>>(Part((int)before));
            }

            var answer = new TaskCompletionSource<Result<MateMessagesView>>();
            _held.Add((answer, before));
            return answer.Task;
        }

        public void Release()
        {
            foreach (var (answer, before) in _held)
            {
                answer.SetResult(Part((int)before));
            }

            _held.Clear();
        }

        private MateMessagesView Part(int before)
        {
            var from = Math.Max(1, before - 50);
            return new MateMessagesView("a", "idle", [.. Enumerable.Range(from, before - from).Select(i => Said(i, words))], from > 1, Before: (Silent || before <= count) && from > 1 ? from : null);
        }
    }
}
