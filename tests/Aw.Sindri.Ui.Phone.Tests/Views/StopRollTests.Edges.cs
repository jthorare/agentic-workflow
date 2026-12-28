using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A roll that is over, at the list's end or because its page was left, swallows no touch.</summary>
public sealed partial class StopRollTests
{
    [Theory]
    [InlineData(381, true)]
    [InlineData(381, false)]
    [InlineData(866, true)]
    [InlineData(866, false)]
    public Task A_flick_into_the_end_of_a_list_leaves_the_next_tap_alone(double width, bool bottom) => OnUi(() =>
    {
        using var clock = new Frozen();
        using var phone = Lists(width);
        var scroller = phone.Button("left 0").FindAncestorOfType<ScrollViewer>()!;
        var end = bottom ? scroller.Extent.Height - scroller.Viewport.Height : 0;
        // why: the coast runs on the real clock, and frames that follow each other at once can move it too little to show: then flick again
        for (var attempt = 0; scroller.Offset.Y != end && attempt < 20; attempt++)
        {
            Flick(phone.Window, scroller, bottom ? end - 110 : 110, bottom ? -100 : 100);
            for (var frame = 0; scroller.Offset.Y != end && frame < 500; frame++)
            {
                Tick();
            }
        }

        // the frame that reaches the end, and the one that finds the list there
        Assert.Equal(end, scroller.Offset.Y);
        Tick();
        Tick();
        Fingers.Draw(phone.Window);
        phone.Touch(phone.Button(bottom ? "left 39" : "left 0"));

        Assert.Equal(1, phone.Clicks);
    });

    [Fact]
    public Task A_flick_on_a_list_too_short_to_scroll_leaves_the_next_tap_alone() => OnUi(() =>
    {
        var button = new Button { Content = "only", Height = 60 };
        using var phone = new Phone(new ScrollViewer { Content = new StackPanel { Children = { button } } }, 381, 600);
        var spot = Fingers.Middle(phone.Window, button);
        var finger = phone.Window.TouchBegin(spot);
        for (var step = 1; step <= 10; step++)
        {
            phone.Window.TouchMove(finger, spot + new Vector(0, -12 * step));
        }

        phone.Window.TouchEnd(finger, spot + new Vector(0, -120));
        Tick();
        Fingers.Draw(phone.Window);
        var before = phone.Clicks;

        phone.Touch(button);

        Assert.Equal(before + 1, phone.Clicks);
    });

    // why: the tabs stay built, so a page that is left is hidden, and a page that is replaced is taken off
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_coast_in_a_page_that_was_left_swallows_no_tap_on_return(bool hidden) => OnUi(() =>
    {
        using var phone = Lists(381);
        var page = (Control)phone.View.Slot.Content!;
        var button = phone.Button("left 2");
        using var coast = new Coast(Phone.Roller(button));

        if (hidden)
        {
            page.IsVisible = false;
        }
        else
        {
            phone.View.Slot.Content = new Border();
        }

        Fingers.Draw(phone.Window);
        Tick();
        Assert.Equal(1, coast.Ended);
        page.IsVisible = true;
        phone.View.Slot.Content = page;
        Fingers.Draw(phone.Window);
        var shown = phone.Window.GetVisualDescendants().OfType<Button>().First(b => Fingers.Middle(phone.Window, b).Y > 100);
        phone.Touch(shown);

        Assert.Equal(1, phone.Clicks);
    });

    private static void Tick()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    // a real finger that lifts while it moves, from the middle of the list, after the list was put at an offset
    private static void Flick(Window window, ScrollViewer list, double from, double by)
    {
        var coasting = false;
        void Coasting(object? sender, RoutedEventArgs e) => coasting = true;
        list.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, Coasting, handledEventsToo: true);

        // why: Avalonia gives no coast when 40 ms of real time pass between the last move and the lift: such a flick is made again
        for (var attempt = 0; !coasting && attempt < 50; attempt++)
        {
            list.Offset = new Vector(0, from);
            Fingers.Draw(window);
            var at = new Point(list.TranslatePoint(default, window)!.Value.X + 50, 300);
            var finger = window.TouchBegin(at);
            for (var step = 1; step <= 10; step++)
            {
                window.TouchMove(finger, at + new Vector(0, by * step / 10));
            }

            window.TouchEnd(finger, at + new Vector(0, by));
        }

        list.RemoveHandler(InputElement.ScrollGestureInertiaStartingEvent, Coasting);
        Assert.True(coasting, "no flick of 50 coasted");
    }
}
