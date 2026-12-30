using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>Touches near Send as the keyboard closes and the button moves.</content>
public sealed partial class KeyboardAwayTests
{
    // why: the first tap closes the keyboard and the page moves down, so the second tap of a double tap can find Send under the finger
    [Fact]
    public Task A_double_tap_never_presses_the_button_that_moved_under_the_finger() => OnUi(1, () =>
    {
        var (window, view, box) = Typing("6c-card", open: false);
        var (send, spot) = SendAfterTheKeyboard(window, view);
        var pressed = 0;
        send.Click += (_, _) => pressed++;
        Assert.DoesNotContain(window.GetVisualsAt(spot), static hit => hit.GetSelfAndVisualAncestors().Any(static v => v is Button or TextBox));

        Touch(window, spot);
        view.Fit(default, 0);
        ToTheEnd(window, send);
        Touch(window, spot);

        Assert.Equal((0, false, Typed), (pressed, box.IsFocused, box.Text));
        window.Close();
    });

    [Fact]
    public Task A_quick_single_tap_on_Send_after_the_keyboard_closed_still_sends() => OnUi(1, () =>
    {
        var (window, view, _) = Typing("6c-card", open: false);
        var (send, spot) = SendAfterTheKeyboard(window, view);
        var pressed = 0;
        send.Click += (_, _) => pressed++;

        // beside the controls, far from Send
        Touch(window, new Point(4, spot.Y));
        view.Fit(default, 0);
        ToTheEnd(window, send);
        Touch(window, spot);

        Assert.Equal(1, pressed);
        window.Close();
    });

    // why: the finger that stops a roll is no tap, so the second touch is the one that puts the keyboard away, and the third finds Send
    [Fact]
    public Task A_double_tap_after_stopping_a_roll_does_not_press_Send() => OnUi(1, () =>
    {
        var (window, view, box) = Typing("6c-card", open: false);
        var (send, spot) = SendAfterTheKeyboard(window, view);
        var pressed = 0;
        send.Click += (_, _) => pressed++;
        var (real, roller) = (CoastGuard.Clock, send.FindAncestorOfType<ScrollContentPresenter>()!);
        CoastGuard.Clock = new FakeTimeProvider();
        try
        {
            var flick = new TimedFinger();
            roller.GestureRecognizers.Add(flick);
            flick.Drag(roller, Enumerable.Range(1, 10).Select(static i => new Point(0, i * 2)));
            Fingers.Draw(window);
            Assert.DoesNotContain(window.GetVisualsAt(spot), static hit => hit.GetSelfAndVisualAncestors().Any(static v => v is Button or TextBox));

            Touch(window, spot);

            // the list took that one
            Assert.True(box.IsFocused);

            Touch(window, spot);
            view.Fit(default, 0);
            ToTheEnd(window, send);
            Touch(window, spot);

            Assert.Equal((0, false, Typed), (pressed, box.IsFocused, box.Text));
        }
        finally
        {
            CoastGuard.Clock = real;
        }

        window.Close();
    });

    // The card's Send, and where it is once the keyboard has gone; leaves the keyboard up and the card scrolled to its end.
    private static (Button Send, Point Spot) SendAfterTheKeyboard(Window window, PhoneView view)
    {
        var send = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && Equals(b.Content, "Send"));
        view.Fit(default, 0);
        ToTheEnd(window, send);
        var spot = send.TranslatePoint(new Point(send.Bounds.Width / 2, send.Bounds.Height / 2), window)!.Value;
        view.Fit(default, window.Height * 0.4);
        ToTheEnd(window, send);
        Assert.True(spot.Y < window.Height * 0.6, "Send's place is under the keyboard");
        return (send, spot);
    }

    private static void ToTheEnd(Window window, Button send)
    {
        Dispatcher.UIThread.RunJobs();
        send.FindAncestorOfType<ScrollViewer>()!.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        // Hit testing reads the last rendered frame, which may still show Send at its old position.
        Fingers.Draw(window);
    }
}
