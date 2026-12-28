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
public sealed partial class SelectionBubbleTests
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
        Fingers.Draw(window);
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

    // why: with no selection the bubble has only "Paste", and one handle stands at the caret
    [Fact]
    public Task The_Paste_bubble_of_a_caret_goes_too() => OnUi(() =>
    {
        var (window, box) = Card(381, 678);
        Touch(window, box.TranslatePoint(new Point(30, box.Padding.Top + 8), window)!.Value);
        Fingers.Draw(window);
        Assert.Single(Handles(window)).RaiseEvent(new ContextRequestedEventArgs());
        Fingers.Draw(window);
        var cut = window.GetVisualDescendants().OfType<MenuItem>().Any(static m => m.IsEffectivelyVisible && Equals(m.Header, "Cut"));
        Assert.Equal(("", true, false, 1), (box.SelectedText, box.ContextFlyout!.IsOpen, cut, Handles(window).Count));

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Fingers.Draw(window);

        Assert.Equal((false, false, 0), (box.IsFocused, box.ContextFlyout!.IsOpen, Handles(window).Count));
        window.Close();
    });

    // why: all boxes share one bubble, and a long press opens it on a box while another still has the focus: losing that focus must not close it
    [Fact]
    public Task The_bubble_of_the_box_that_takes_the_focus_stays() => OnUi(() =>
    {
        var (window, _) = Open("2-add-computer", 381, 678);
        var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible).ToList();
        var (first, second) = (boxes[0], boxes[1]);
        var bubble = Assert.IsType<PopupFlyoutBase>(second.ContextFlyout, exactMatch: false);
        Assert.Same(first.ContextFlyout, bubble);
        var mode = bubble.ShowMode;
        // why: the phone's own mode; headless counts as a desktop, where the bubble would take the focus
        bubble.ShowMode = FlyoutShowMode.Transient;
        second.Text = Typed;
        second.SelectAll();
        _ = first.Focus();
        Fingers.Draw(window);

        second.RaiseEvent(new ContextRequestedEventArgs());
        _ = second.Focus();
        Fingers.Draw(window);
        Assert.Equal((true, true, second), (second.IsFocused, bubble.IsOpen, bubble.Target));

        var cut = window.GetVisualDescendants().OfType<MenuItem>().Single(static m => m.IsEffectivelyVisible && Equals(m.Header, "Cut"));
        Touch(window, Fingers.Middle(window, cut));
        Fingers.Draw(window);

        Assert.Equal(string.Empty, second.Text ?? string.Empty);
        bubble.ShowMode = mode;
        window.Close();
    });

    // The Duo closed and open (issue 6939): the tap goes to the other box too, with the caret where the finger is.
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_tap_on_another_box_moves_there_at_once(double width, double height) => OnUi(() =>
    {
        var (window, view) = Open("2-add-computer", width, height);
        var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible).ToList();
        var (first, second) = (boxes[0], boxes[1]);
        var bubble = Assert.IsType<PopupFlyoutBase>(first.ContextFlyout, exactMatch: false);
        var mode = bubble.ShowMode;
        // why: the phone's own mode; headless counts as a desktop, where the bubble would take the focus
        bubble.ShowMode = FlyoutShowMode.Transient;
        (first.Text, second.Text) = (Typed, "abcdef");
        _ = first.Focus();
        view.Fit(default, height * 0.4);
        Fingers.Draw(window);
        (first.SelectionStart, first.SelectionEnd) = (0, 6);
        first.RaiseEvent(new ContextRequestedEventArgs());
        Fingers.Draw(window);
        Assert.Equal((true, "please", true), (first.IsFocused, first.SelectedText, bubble.IsOpen));

        // why: left of the first letter
        Touch(window, second.TranslatePoint(new Point(3, second.Bounds.Height / 2), window)!.Value);
        Fingers.Draw(window);
        window.KeyTextInput("x");

        Assert.Equal((true, false, Typed, "xabcdef"), (second.IsFocused, bubble.IsOpen, first.Text, second.Text));
        bubble.ShowMode = mode;
        window.Close();
    });

    // why: only a box gets that tap. "Send" acts at once, so the tap that closes the bubble presses nothing, and one beside the controls
    // leaves the keyboard up
    [Theory]
    [InlineData(381, 678, true)]
    [InlineData(381, 678, false)]
    [InlineData(866, 669, true)]
    [InlineData(866, 669, false)]
    public Task A_tap_on_anything_else_only_closes_the_bubble(double width, double height, bool send) => OnUi(() =>
    {
        var (window, box) = Selected(width, height);
        var clicks = 0;
        window.AddHandler(Button.ClickEvent, (_, _) => clicks++);
        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && Equals(b.Content, "Send"));
        Assert.True(button.IsEffectivelyEnabled);

        Touch(window, send ? Fingers.Middle(window, button) : new Point(width / 2, 30));
        Fingers.Draw(window);

        Assert.Equal((0, true, false, "please"), (clicks, box.IsFocused, box.ContextFlyout!.IsOpen, box.SelectedText));
        window.Close();
    });

    // The card's reply box with the keyboard up and its first word taken by a double tap: two handles and the bubble.
    private static (Window Window, TextBox Box) Selected(double width, double height)
    {
        var (window, box) = Card(width, height);
        var word = box.TranslatePoint(new Point(30, box.Padding.Top + 8), window)!.Value;
        Touch(window, word);
        Touch(window, word);
        Fingers.Draw(window);

        Assert.Equal(("please", true, 2), (box.SelectedText, box.ContextFlyout!.IsOpen, Handles(window).Count));
        return (window, box);
    }

    private static (Window Window, TextBox Box) Card(double width, double height)
    {
        var (window, view) = Open("6c-card", width, height);
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Reply to the agent", StringComparison.Ordinal));
        box.Text = Typed;
        _ = box.Focus();
        view.Fit(default, height * 0.4);
        Fingers.Draw(window);
        return (window, box);
    }

    private static (Window Window, PhoneView View) Open(string fixture, double width, double height)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    // why: the handles' type is Avalonia's own, and not public
    private static List<Control> Handles(Window window) =>
        [.. window.GetVisualDescendants().OfType<TextSelectorLayer>().SelectMany(static l => l.GetVisualDescendants()).OfType<Control>().Where(static c => c.IsEffectivelyVisible && string.Equals(c.GetType().Name, "TextSelectionHandle", StringComparison.Ordinal))];

    private static void Touch(Window window, Point spot)
    {
        Fingers.Draw(window);
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SelectionBubbleTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
