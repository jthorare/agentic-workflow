using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A long press in another box, and folding the phone, with a selection on the screen (issue 7052).</summary>
public sealed partial class SelectionBubbleTests
{
    // The Duo closed and open, to a plain box and to the password box, with the first box's bubble closed or still open.
    [Theory]
    [InlineData(381, 678, "Host", true)]
    [InlineData(381, 678, "Host", false)]
    [InlineData(381, 678, "The computer's password", true)]
    [InlineData(866, 669, "Host", true)]
    [InlineData(866, 669, "Host", false)]
    [InlineData(866, 669, "The computer's password", true)]
    public Task A_long_press_in_another_box_leaves_only_its_selection(double width, double height, string other, bool closeFirst) => OnUi(() =>
    {
        var (window, first, second, bubble, mode) = Picked(width, height, other);
        if (closeFirst)
        {
            // why: beside the controls, so the tap only closes the bubble
            Touch(window, new Point(width / 2, 30));
            Fingers.Draw(window);
        }

        second.BringIntoView();
        Fingers.Draw(window);
        Hold(window, Word(window, second));

        Assert.Same(bubble, second.ContextFlyout);
        Assert.Equal((true, "please", true, 2), (second.IsFocused, second.SelectedText, first.SelectionStart == first.SelectionEnd, Handles(window).Count));
        Assert.Equal((true, second), (bubble.IsOpen, bubble.Target));
        bubble.Hide();
        bubble.ShowMode = mode;
        window.Close();
    });

    // why: a guard, not a proof of the repair: copy and paste from the bubble must stay with the box that was pressed
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task Guard_the_bubble_after_a_long_press_still_cuts_and_pastes_in_its_own_box(double width, double height) => OnUi(() =>
    {
        var (window, first, second, bubble, mode) = Picked(width, height, "Host");
        var third = Named(window, "User");
        third.Text = string.Empty;
        Touch(window, new Point(width / 2, 30));
        Fingers.Draw(window);

        Hold(window, Word(window, second));
        Press(window, "Cut");
        Assert.Equal((Typed, string.Empty), (first.Text, second.Text ?? string.Empty));

        third.BringIntoView();
        Fingers.Draw(window);
        Hold(window, Word(window, third));
        Press(window, "Paste");

        Assert.Equal((Typed, string.Empty, "please"), (first.Text, second.Text ?? string.Empty, third.Text));
        bubble.ShowMode = mode;
        window.Close();
    });

    // why: the bubble is placed once, so after a fold or an unfold it stood away from its word
    [Theory]
    [InlineData(381, 678, 866, 669)]
    [InlineData(866, 669, 381, 678)]
    public Task Folding_closes_the_bubble_and_keeps_the_selection(double width, double height, double newWidth, double newHeight) => OnUi(() =>
    {
        var (window, box) = Selected(width, height);

        (window.Width, window.Height) = (newWidth, newHeight);
        Fingers.Draw(window);

        Assert.Equal((false, true, "please"), (box.ContextFlyout!.IsOpen, box.IsFocused, box.SelectedText));
        window.Close();
    });

    // The add-computer form with the keyboard up and the first word of "Name" taken by a double tap.
    private static (Window Window, TextBox First, TextBox Second, PopupFlyoutBase Bubble, FlyoutShowMode Mode) Picked(double width, double height, string other)
    {
        var (window, view) = Open("2-add-computer", width, height);
        var (first, second) = (Named(window, "Name"), Named(window, other));
        (first.Text, second.Text) = (Typed, "please");
        view.Fit(default, height * 0.4);
        Fingers.Draw(window);

        // why: a box takes the phone's bubble at its first touch, and that one is the one to set up
        Tap(window, first);
        Tap(window, second);
        var bubble = Assert.IsType<PopupFlyoutBase>(first.ContextFlyout, exactMatch: false);
        Assert.Same(bubble, second.ContextFlyout);
        var mode = bubble.ShowMode;
        // why: the phone's own mode; headless counts as a desktop, where the bubble would take the focus
        bubble.ShowMode = FlyoutShowMode.Transient;
        first.BringIntoView();
        Fingers.Draw(window);
        var word = Word(window, first);
        Touch(window, word);
        Touch(window, word);
        Fingers.Draw(window);
        Assert.Equal(("please", 2), (first.SelectedText, Handles(window).Count));
        return (window, first, second, bubble, mode);
    }

    private static void Tap(Window window, TextBox box)
    {
        box.BringIntoView();
        Fingers.Draw(window);
        Touch(window, Word(window, box));
        Fingers.Draw(window);
    }

    private static TextBox Named(Window window, string name) =>
        window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));

    // why: on the first word of the box
    private static Point Word(Window window, TextBox box) => box.TranslatePoint(new Point(30, box.Bounds.Height / 2), window)!.Value;

    // Holds a finger on the spot until the long press is timed, drags it by "drag", does "whileDown" and lifts it.
    private static void Hold(Window window, Point spot, Vector drag = default, Action? whileDown = null)
    {
        var (held, scrolled) = (false, false);
        void Held(object? sender, HoldingRoutedEventArgs e) => held |= e.HoldingState == HoldingState.Started;
        void Scrolled(object? sender, ScrollGestureEventArgs e) => scrolled = true;
        window.AddHandler(InputElement.HoldingEvent, Held, handledEventsToo: true);
        window.AddHandler(InputElement.ScrollGestureEvent, Scrolled, handledEventsToo: true);
        var finger = window.TouchBegin(spot);

        // why: Avalonia times a long press with a dispatcher timer of its own, on the real clock: there is no clock to hand it
        for (var turn = 0; !held && turn < 500; turn++)
        {
            RealTime.Sleep(TimeSpan.FromMilliseconds(10));
            // why: a due timer is picked up after a job has run, and nothing else is queued here
            Dispatcher.UIThread.Post(static () => { });
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(held, "no long press in 5 s");
        if (drag != default)
        {
            for (var step = 1; step <= 10; step++)
            {
                window.TouchMove(finger, spot + (drag * (step / 10d)));
            }

            // why: a finger that holds still before it lifts leaves nothing coasting
            RealTime.Sleep(TimeSpan.FromMilliseconds(50));
        }

        var dragScrolled = scrolled;
        whileDown?.Invoke();
        window.TouchEnd(finger, spot + drag);
        window.RemoveHandler(InputElement.HoldingEvent, Held);
        window.RemoveHandler(InputElement.ScrollGestureEvent, Scrolled);
        Assert.Equal(drag != default, dragScrolled);
        Fingers.Draw(window);
    }
}
