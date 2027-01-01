using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The keyboard under a stopping touch.</summary>
public sealed partial class StopRollTests
{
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
