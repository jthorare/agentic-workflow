using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Taps, double taps, long presses and the keyboard under a stopping touch.</summary>
public sealed partial class StopRollTests
{
    [Fact]
    public Task The_stopping_touch_is_no_tap_no_long_press_and_no_double_tap_before_the_next_one() => OnUi(() =>
    {
        var words = new Border { Height = 60, Background = Avalonia.Media.Brushes.Gray };
        var (taps, doubles, holds) = (0, 0, 0);
        words.Tapped += (_, _) => taps++;
        words.DoubleTapped += (_, _) => doubles++;
        words.Holding += (_, _) => holds++;
        using var phone = new Phone(new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 100 }, words, new Border { Height = 2000 } } } }, 381, 600);
        using (var coast = new Coast(words.FindAncestorOfType<Avalonia.Controls.Presenters.ScrollContentPresenter>()!, step: -4))
        {
            var spot = Fingers.Middle(phone.Window, words);
            var finger = phone.Window.TouchBegin(spot);
            Dispatcher.UIThread.RunJobs();
            words.RaiseEvent(LongPress());
            phone.Window.TouchEnd(finger, spot);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal((0, 0, 0), (taps, doubles, holds));

            // at once, in the same place
            phone.Touch(words);

            Assert.Equal(0, doubles);
        }

        words.RaiseEvent(LongPress());

        // the control: the same long press counts after a touch that stopped nothing
        Assert.Equal(1, holds);
    });

    // why: a real long press takes real time, and Avalonia keeps the event's constructor to itself
    private static HoldingRoutedEventArgs LongPress() => (HoldingRoutedEventArgs)Activator.CreateInstance(
        typeof(HoldingRoutedEventArgs),
        BindingFlags.Instance | BindingFlags.NonPublic,
        binder: null,
        [HoldingState.Started, default(Point), PointerType.Touch, null],
        CultureInfo.InvariantCulture)!;

    [Theory]
    [InlineData(381)]
    [InlineData(866)]
    public Task The_stopping_touch_puts_the_keyboard_neither_up_nor_away(double width) => OnUi(() =>
    {
        var typed = new TextBox { Height = 60 };
        var other = new TextBox { Height = 60 };
        var beside = new Border { Height = 60, Background = Avalonia.Media.Brushes.Gray };
        using var phone = new Phone(new ScrollViewer { Content = new StackPanel { Children = { typed, beside, other, new Border { Height = 2000 } } } }, width, 600);
        _ = typed.Focus();
        phone.View.Fit(default, 200);
        Fingers.Draw(phone.Window);
        var roller = beside.FindAncestorOfType<Avalonia.Controls.Presenters.ScrollContentPresenter>()!;

        using (var coast = new Coast(roller, step: -4))
        {
            phone.Touch(beside);
        }

        Assert.True(typed.IsFocused, "the stopping touch beside the box put the keyboard away");

        Fingers.Draw(phone.Window);
        using (var coast = new Coast(roller, step: -4))
        {
            phone.Touch(other);
        }

        Assert.True(typed.IsFocused, "the stopping touch on a box took the focus");

        phone.Touch(other);

        Assert.True(other.IsFocused);
    });
}
