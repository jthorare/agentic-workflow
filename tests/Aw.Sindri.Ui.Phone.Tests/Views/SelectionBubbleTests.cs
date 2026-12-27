using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A box's handles and its Cut/Copy/Paste bubble (issue 6924): they go with the box's focus, and work while the box has it.</summary>
[Trait("Lane", "integration")]
public sealed class SelectionBubbleTests
{
    private const string Typed = "please check the nightly importer";

    // The Duo closed and open; the keyboard's Done key (Return), and a focus taken with no touch.
    [Theory]
    [InlineData(381, 678, true)]
    [InlineData(381, 678, false)]
    [InlineData(866, 669, true)]
    [InlineData(866, 669, false)]
    public Task Handles_and_bubble_go_when_the_box_loses_its_focus(double width, double height, bool done) => OnUi(() =>
    {
        var (window, box) = Selected(width, height);

        if (done)
        {
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }
        else
        {
            _ = window.FocusManager!.Focus(element: null);
        }

        Fingers.Draw(window);

        Assert.Equal((false, false, 0, Typed), (box.IsFocused, box.ContextFlyout!.IsOpen, Handles(window).Count, box.Text));
        window.Close();
    });

    // why: the touch on the bubble's button takes the focus for a moment
    [Fact]
    public Task The_bubbles_button_still_does_its_work() => OnUi(() =>
    {
        var (window, box) = Selected(381, 678);
        var cut = window.GetVisualDescendants().OfType<MenuItem>().Single(static m => m.IsEffectivelyVisible && Equals(m.Header, "Cut"));

        Touch(window, Fingers.Middle(window, cut));
        Fingers.Draw(window);

        Assert.Equal(Typed.Replace("please", string.Empty, StringComparison.Ordinal), box.Text);
        window.Close();
    });

    [Fact]
    public Task A_handle_still_moves_the_selection() => OnUi(() =>
    {
        var (window, box) = Selected(381, 678);
        var end = Handles(window).MaxBy(h => Fingers.Middle(window, h).X)!;
        var from = Fingers.Middle(window, end);
        var before = box.SelectedText.Length;

        var finger = window.TouchBegin(from);
        for (var step = 1; step <= 10; step++)
        {
            window.TouchMove(finger, from + new Vector(8 * step, 0));
        }

        window.TouchEnd(finger, from + new Vector(80, 0));
        Fingers.Draw(window);

        Assert.True(box.IsFocused);
        Assert.True(box.SelectedText.Length > before, $"'{box.SelectedText}' is no longer than it was");
        window.Close();
    });

    // The card's reply box with the keyboard up and its first word taken by a double tap: two handles and the bubble.
    private static (Window Window, TextBox Box) Selected(double width, double height)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("6c-card");
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Reply to the agent", StringComparison.Ordinal));
        box.Text = Typed;
        _ = box.Focus();
        view.Fit(default, height * 0.4);
        Fingers.Draw(window);

        var word = box.TranslatePoint(new Point(30, box.Padding.Top + 8), window)!.Value;
        Touch(window, word);
        Touch(window, word);
        Fingers.Draw(window);

        Assert.Equal(("please", true, 2), (box.SelectedText, box.ContextFlyout!.IsOpen, Handles(window).Count));
        return (window, box);
    }

    // why: the handles' type is Avalonia's own, and not public
    private static List<Control> Handles(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextSelectorLayer>().SelectMany(static l => l.GetVisualDescendants()).OfType<Control>().Where(static c => c.IsEffectivelyVisible && string.Equals(c.GetType().Name, "TextSelectionHandle", StringComparison.Ordinal))];

    private static void Touch(Window window, Point spot)
    {
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SelectionBubbleTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
