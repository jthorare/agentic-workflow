using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A long press in another box that turns into a scroll, so the finger never lifts on that box (issue 7052).</summary>
public sealed partial class SelectionBubbleTests
{
    // The Duo closed and open. The drag is upwards, as the page is at its top and can't be scrolled further that way, and short, so that the
    // first box stays on the screen.
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_long_press_that_scrolls_leaves_the_first_box_its_selection_alone(double width, double height) => OnUi(() =>
    {
        var (window, first, second, bubble, mode) = Picked(width, height, "Host");

        HoldAndScroll(window, width, second);

        Assert.Equal((true, "please", true), (first.IsFocused, first.SelectedText, second.SelectionStart == second.SelectionEnd));
        Assert.Equal((false, 2), (bubble.IsOpen, Handles(window).Count));
        bubble.ShowMode = mode;
        window.Close();
    });

    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task Done_after_a_long_press_that_scrolled_leaves_no_selection(double width, double height) => OnUi(() =>
    {
        var (window, first, second, bubble, mode) = Picked(width, height, "Host");
        HoldAndScroll(window, width, second);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Fingers.Draw(window);

        Assert.Equal((false, true, true), (first.IsFocused, first.SelectionStart == first.SelectionEnd, second.SelectionStart == second.SelectionEnd));
        Assert.Equal((false, 0), (bubble.IsOpen, Handles(window).Count));
        bubble.ShowMode = mode;
        window.Close();
    });

    // why: the bubble can be open on the second box while the first has the focus, before the finger lifts or after a touch the phone took
    [Fact]
    public Task Done_clears_the_box_with_the_focus_while_the_bubble_is_on_another() => OnUi(() =>
    {
        var (window, first, second, bubble, mode) = Picked(381, 678, "Host");
        second.SelectAll();
        second.RaiseEvent(new ContextRequestedEventArgs());
        Fingers.Draw(window);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Fingers.Draw(window);

        Assert.Equal((false, true), (first.IsFocused, first.SelectionStart == first.SelectionEnd));
        bubble.Hide();
        bubble.ShowMode = mode;
        window.Close();
    });

    // why: a list in the other pane of the open Duo can still coast, and its scroll says nothing about the finger that holds a box
    [Fact]
    public Task A_scroll_somewhere_else_leaves_the_held_box_its_selection() => OnUi(() =>
    {
        var (window, _, second, bubble, mode) = Picked(866, 669, "Host");
        Touch(window, new Point(866 / 2, 30));
        Fingers.Draw(window);
        var elsewhere = window.GetVisualDescendants().OfType<Button>().First(static b => b.IsEffectivelyVisible);

        Hold(window, Word(window, second), whileDown: () => elsewhere.RaiseEvent(new ScrollGestureEventArgs(1, new Vector(0, 5))));

        Assert.Equal((true, "please"), (second.IsFocused, second.SelectedText));
        bubble.Hide();
        bubble.ShowMode = mode;
        window.Close();
    });

    private static void HoldAndScroll(Window window, double width, TextBox box)
    {
        // why: beside the controls, so the tap only closes the first box's bubble
        Touch(window, new Point(width / 2, 30));
        box.Text = "please wait for me";
        Fingers.Draw(window);
        Hold(window, Word(window, box), new Vector(0, -20));
    }
}
