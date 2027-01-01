using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The touch after the stopping one, and what else a stopping touch must not reach.</summary>
public sealed partial class StopRollTests
{
    // why: a flick begins on the words, and the finger that stops it lands there again at once: Avalonia counts a double tap
    [Fact]
    public Task Stopping_where_the_flick_began_is_no_double_tap() => OnUi(() =>
    {
        var (phone, words) = Page(new SelectableTextBlock { Text = "a long message", Height = 60, Background = Brushes.Gray });
        using var shown = phone;
        var (doubles, count) = (0, 0);
        words.DoubleTapped += (_, _) => doubles++;
        phone.View.AddHandler(InputElement.PointerPressedEvent, (_, e) => count = e.ClickCount, handledEventsToo: true);
        var spot = Fingers.Middle(phone.Window, words);
        phone.TouchAt(spot);

        using var coast = new Coast(words.FindAncestorOfType<ScrollContentPresenter>()!, step: -2);
        phone.TouchAt(spot);

        // the second count says that Avalonia took the two touches for a double tap
        Assert.Equal((2, 0, string.Empty), (count, doubles, words.SelectedText));
    });

    [Fact]
    public Task The_tap_right_after_the_stopping_one_is_a_tap() => OnUi(() =>
    {
        var (phone, words) = Page(new Border { Height = 60, Background = Brushes.Gray });
        using var shown = phone;
        var (taps, doubles) = (0, 0);
        words.Tapped += (_, _) => taps++;
        words.DoubleTapped += (_, _) => doubles++;

        using var coast = new Coast(words.FindAncestorOfType<ScrollContentPresenter>()!, step: -4);
        phone.Touch(words);
        phone.Touch(words);

        Assert.Equal((1, 0), (taps, doubles));
    });

    [Fact]
    public Task Two_taps_after_the_stopping_one_are_a_double_tap() => OnUi(() =>
    {
        var (phone, words) = Page(new Border { Height = 60, Background = Brushes.Gray });
        using var shown = phone;
        var (taps, doubles) = (0, 0);
        words.Tapped += (_, _) => taps++;
        words.DoubleTapped += (_, _) => doubles++;

        using var coast = new Coast(words.FindAncestorOfType<ScrollContentPresenter>()!, step: -4);
        phone.Touch(words);
        phone.Touch(words);
        phone.Touch(words);

        Assert.Equal((1, 1), (taps, doubles));
    });

    // why: a box hears its own taps and long presses before any handler of the app, so the touch must not be the box's at all
    [Fact]
    public Task A_stopping_touch_reaches_no_text_box() => OnUi(() =>
    {
        var (phone, box) = Page(new TextBox { Height = 60, Text = "a reply" });
        using var shown = phone;
        var taps = 0;
        box.AddHandler(InputElement.TappedEvent, (_, _) => taps++, handledEventsToo: true);

        using var coast = new Coast(box.FindAncestorOfType<ScrollContentPresenter>()!, step: -4);
        phone.Touch(box);

        Assert.Equal((0, false), (taps, box.IsFocused));
    });

    // why: the terminal raises its keyboard for a tap that reaches its scroller
    [Fact]
    public Task A_stopping_touch_is_no_tap_on_the_scroller() => OnUi(() =>
    {
        var (phone, words) = Page(new Border { Height = 60, Background = Brushes.Gray });
        using var shown = phone;
        var taps = 0;
        words.FindAncestorOfType<ScrollViewer>()!.Tapped += (_, _) => taps++;

        using var coast = new Coast(words.FindAncestorOfType<ScrollContentPresenter>()!, step: -4);
        phone.Touch(words);

        Assert.Equal(0, taps);
    });

    [Fact]
    public Task A_stopping_touch_follows_no_link_and_opens_no_menu() => OnUi(() =>
    {
        var link = new HyperlinkButton { Content = "a link", Height = 60 };
        var more = new Button { Content = "more", Height = 60, Flyout = new MenuFlyout { Items = { new MenuItem { Header = "Copy" } } } };
        using var phone = new Phone(new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 100 }, link, more, new Border { Height = 2000 } } } }, 381, 600);
        var list = link.FindAncestorOfType<ScrollContentPresenter>()!;

        using (var coast = new Coast(list, step: -4))
        {
            phone.Touch(link);
        }

        Fingers.Draw(phone.Window);
        using (var coast = new Coast(list, step: -4))
        {
            phone.Touch(more);
        }

        Assert.Equal((0, false), (phone.Clicks, more.Flyout!.IsOpen));
    });

    // why: the second finger is not the one that stopped the list, and the first one's lift stays nobody's
    [Fact]
    public Task A_second_finger_does_not_give_the_first_one_back() => OnUi(() =>
    {
        using var phone = Lists(866);
        var (first, second) = (phone.Button("left 2"), phone.Button("right 2"));
        using var coast = new Coast(Phone.Roller(first));
        var (at, beside) = (Fingers.Middle(phone.Window, first), Fingers.Middle(phone.Window, second));

        var one = phone.Window.TouchBegin(at);
        Dispatcher.UIThread.RunJobs();
        var two = phone.Window.TouchBegin(beside);
        Dispatcher.UIThread.RunJobs();
        phone.Window.TouchEnd(one, at);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, phone.Clicks);

        phone.Window.TouchEnd(two, beside);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, phone.Clicks);
    });

    // why: a terminal rolls both ways. At its end only the sideways speed is left, and there is no room sideways: nothing moves
    [Fact]
    public Task A_speed_that_has_nowhere_to_go_is_no_roll() => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        var scroller = button.FindAncestorOfType<ScrollViewer>()!;
        scroller.HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        ((Control)scroller.Content!).Width = 800;
        scroller.Offset = new Vector(0, scroller.Extent.Height);
        Fingers.Draw(phone.Window);

        // 1000 points a second down into the end, and 25 sideways where there is room
        using var coast = new Coast(Phone.Roller(button), step: -16, drift: -0.4);
        Assert.Equal(0, coast.Ended);
        phone.TouchAt(new Point(30, 290));

        Assert.Equal(1, phone.Clicks);
    });

    // why: a list at its end hands its coast to the scroller around it, which then moves under the finger
    [Fact]
    public Task A_coast_handed_to_the_outer_scroller_is_stopped_too() => OnUi(() =>
    {
        var card = new Button { Content = "card", Height = 60 };
        var inner = new ScrollViewer { Height = 200, Content = new StackPanel { Children = { new Border { Height = 300 }, card } } };
        using var phone = new Phone(new ScrollViewer { Content = new StackPanel { Children = { inner, new Border { Height = 2000 } } } }, 381, 600);
        inner.Offset = new Vector(0, inner.Extent.Height);
        Fingers.Draw(phone.Window);

        using var coast = new Coast(inner.FindDescendantOfType<ScrollContentPresenter>()!);
        phone.Touch(card);

        Assert.Equal(0, phone.Clicks);
    });

    // a page of one thing that can be touched, with room to scroll
    private static (Phone Phone, T Thing) Page<T>(T thing)
        where T : Control => (new Phone(new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 100 }, thing, new Border { Height = 2000 } } } }, 381, 600), thing);
}
