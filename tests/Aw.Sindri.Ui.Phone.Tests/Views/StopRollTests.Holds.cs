using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Long presses, and a box whose own text rolls.</summary>
public sealed partial class StopRollTests
{
    // why: Avalonia times a long press on the real clock and keeps the event's constructor to itself, so these two wait as long as a finger does
    [Fact]
    public Task A_finger_that_stays_down_after_stopping_a_list_is_no_long_press_and_the_next_one_is() => OnUiAsync(async () =>
    {
        var (phone, words) = Page(new SelectableTextBlock { Text = "a long message", Height = 60, Background = Brushes.Gray });
        using var shown = phone;
        var (holds, menus) = (0, 0);
        words.Holding += (_, e) => holds += e.HoldingState == HoldingState.Started ? 1 : 0;
        words.ContextRequested += (_, _) => menus++;
        using var coast = new Coast(words.FindAncestorOfType<ScrollContentPresenter>()!, step: -2);
        var spot = Fingers.Middle(phone.Window, words);

        await Hold(phone.Window, spot);

        Assert.Equal((0, 0, string.Empty), (holds, menus, words.SelectedText));

        // lifted, and at once down again in the same place
        await Hold(phone.Window, spot);

        Assert.Equal(1, holds);
    });

    [Fact]
    public Task A_box_whose_own_text_rolls_does_not_take_the_focus() => OnUi(() =>
    {
        var lines = string.Join('\n', Enumerable.Repeat("a line of the reply", 40));
        var (phone, box) = Page(new TextBox { Height = 100, AcceptsReturn = true, Text = lines });
        using var shown = phone;
        var roller = box.FindDescendantOfType<ScrollContentPresenter>()!;

        using var coast = new Coast(roller, step: -4);
        phone.Touch(box);

        Assert.False(box.IsFocused);
    });

    private static async Task Hold(Window window, Avalonia.Point spot)
    {
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(800, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }
}
