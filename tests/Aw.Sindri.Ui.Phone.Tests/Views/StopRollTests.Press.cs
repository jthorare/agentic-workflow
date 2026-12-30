using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The press after the stopping one, which the app makes again as a first press: one press, one click, and none left open.</summary>
public sealed partial class StopRollTests
{
    [Theory]
    [InlineData("6b-boards-left-behind", "row")]
    [InlineData("7b-needs-you-choices", "small")]
    public Task The_press_after_the_stop_is_one_press_and_one_click(string fixture, string kind) => OnUi(() =>
    {
        using var phone = new Phone(PhoneFixtures.Make(fixture), 381, 678);
        List<Button> Found() => [.. phone.Window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Classes.Contains(kind))];

        var roller = Found()[0].FindAncestorOfType<ScrollContentPresenter>()!;
        roller.Child!.Margin += new Thickness(0, 0, 0, 2000);
        Fingers.Draw(phone.Window);
        using var coast = new Coast(roller, moves: 3);
        var button = Found().First(b => phone.Window.GetVisualAt(Fingers.Middle(phone.Window, b)) is { } hit && b.IsVisualAncestorOf(hit));
        var seen = new Presses(phone, button);

        phone.Touch(button);
        phone.Touch(button);

        // the second count of 2 says that this press was one the app had to make again
        Assert.Equal((2, 1, 1, false), (seen.LastCount, seen.Made, phone.Clicks, button.Classes.Contains(":pressed")));
    });

    [Fact]
    public Task The_press_after_the_stop_gives_a_text_box_one_press_and_one_tap() => OnUi(() =>
    {
        var (phone, box) = Page(new TextBox { Height = 60, Text = "a reply" });
        using var shown = phone;
        var seen = new Presses(phone, box);
        using var coast = new Coast(box.FindAncestorOfType<ScrollContentPresenter>()!, step: -2);

        phone.Touch(box);
        phone.Touch(box);

        Assert.Equal((2, 1, 1, true), (seen.LastCount, seen.Made, seen.Taps, box.IsFocused));
    });

    [Fact]
    public Task A_finger_that_moves_off_after_the_stop_leaves_no_press_open() => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        using var coast = new Coast(Phone.Roller(button), step: -2);
        var spot = Fingers.Middle(phone.Window, button);
        phone.TouchAt(spot);

        var finger = phone.Window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        Assert.True(button.IsPressed);
        var away = spot + new Vector(200, 0);
        phone.Window.TouchMove(finger, away);
        phone.Window.TouchEnd(finger, away);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((0, false), (phone.Clicks, button.IsPressed));
    });

    [Fact]
    public Task A_second_finger_on_the_press_after_the_stop_leaves_none_open() => OnUi(() =>
    {
        using var phone = Lists(866);
        var (first, second) = (phone.Button("left 2"), phone.Button("right 2"));
        using var coast = new Coast(Phone.Roller(first), step: -2);
        var (at, beside) = (Fingers.Middle(phone.Window, first), Fingers.Middle(phone.Window, second));
        phone.TouchAt(at);

        var one = phone.Window.TouchBegin(at);
        Dispatcher.UIThread.RunJobs();
        var two = phone.Window.TouchBegin(beside);
        Dispatcher.UIThread.RunJobs();
        phone.Window.TouchEnd(one, at);
        phone.Window.TouchEnd(two, beside);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((2, false, false), (phone.Clicks, first.IsPressed, second.IsPressed));
    });

    [Fact]
    public Task A_page_that_closes_under_the_finger_after_the_stop_leaves_no_press_open() => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        using var coast = new Coast(Phone.Roller(button), step: -2);
        var spot = Fingers.Middle(phone.Window, button);
        phone.TouchAt(spot);

        var finger = phone.Window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        phone.View.Slot.Content = new TextBlock { Text = "next page" };
        Fingers.Draw(phone.Window);
        phone.Window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((0, false), (phone.Clicks, button.IsPressed));
    });

    // why: the app makes the press again a moment later, and by then the page or the finger may be gone
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_press_is_not_made_again_for_a_page_or_a_finger_that_is_gone(bool page) => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        using var coast = new Coast(Phone.Roller(button), step: -2);
        var spot = Fingers.Middle(phone.Window, button);
        phone.TouchAt(spot);
        // why: on the button, so that the phone's view has heard the press first
        button.AddHandler(
            InputElement.PointerPressedEvent,
            (_, e) =>
            {
                if (e.ClickCount != 2)
                {
                    return;
                }

                if (page)
                {
                    // taken out of the tree at once, as with a page that is closed
                    _ = ((Panel)button.Parent!).Children.Remove(button);
                }
                else
                {
                    e.Pointer.Capture(control: null);
                }
            },
            RoutingStrategies.Tunnel,
            handledEventsToo: true);

        var finger = phone.Window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();

        Assert.False(button.IsPressed);
        phone.Window.TouchEnd(finger, spot);
    });

    // why: on a busy phone the lift can be heard before the turn in which the press is made again. Here that turn is held back until after it
    [Fact]
    public Task A_lift_that_comes_before_the_press_is_made_again_is_still_a_click() => OnUi(() =>
    {
        using var phone = Lists(381);
        var button = phone.Button("left 2");
        using var coast = new Coast(Phone.Roller(button), step: -2);
        var spot = Fingers.Middle(phone.Window, button);
        phone.TouchAt(spot);
        var (real, held) = (CoastGuard.Later, new List<Action>());
        CoastGuard.Later = held.Add;
        try
        {
            phone.TouchAt(spot);
            held.ForEach(static late => late());
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            CoastGuard.Later = real;
        }

        Assert.Equal((1, 1, false), (held.Count, phone.Clicks, button.IsPressed));
    });

    // what a finger's presses come to at one thing: the presses that nothing has taken on the way, and the taps
    private sealed class Presses
    {
        internal Presses(Phone phone, Interactive thing)
        {
            thing.AddHandler(InputElement.PointerPressedEvent, (_, _) => Made++, RoutingStrategies.Tunnel);
            thing.AddHandler(InputElement.TappedEvent, (_, _) => Taps++, handledEventsToo: true);
            phone.View.AddHandler(InputElement.PointerPressedEvent, (_, e) => LastCount = Math.Max(LastCount, e.ClickCount), RoutingStrategies.Tunnel, handledEventsToo: true);
        }

        internal int Made { get; private set; }

        internal int Taps { get; private set; }

        internal int LastCount { get; private set; }
    }
}
