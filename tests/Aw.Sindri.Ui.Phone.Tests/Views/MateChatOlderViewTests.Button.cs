using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>The note of a failed read is a button (issue 7023): VoiceOver sends no scroll or finger, only a press.</content>
public sealed partial class MateChatOlderViewTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;

    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Closed, 1.5)]
    [InlineData(Open, 1)]
    [InlineData(Open, 1.5)]
    public Task A_failed_read_is_tried_again_by_a_press_on_its_note(double width, double text) => AtText(text, () =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, chat) = Show(width, computer);
        ToTop(window);
        var note = Note(window);
        AssertInReach(window, note);
        // why: a failed read that nobody pressed for is not spoken, and the chat speaks a pressed one itself
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(note));
        List<string> said = [];
        chat.Announce = said.Add;

        Press(note);

        Assert.Equal(["30 older messages loaded"], said);

        Assert.Equal((2, 80), (computer.Asked.Count, chat.Lines.Count));
        Assert.False(note.IsEffectivelyVisible);
        window.Close();
    });

    // why: the read began at the top and failed after the person had scrolled on, where a scroll would read nothing
    [Theory]
    [InlineData(Closed)]
    [InlineData(Open)]
    public Task A_press_reads_again_after_the_person_scrolled_away_from_the_top(double width) => OnUi(() =>
    {
        var computer = new Computer(100) { Holds = true };
        var (window, chat) = Show(width, computer);
        ToTop(window);
        var scroll = Scroll(window);
        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Offset.Y >= scroll.Viewport.Height);
        computer.Drop();
        Dispatcher.UIThread.RunJobs();

        Press(Note(window));
        computer.Release();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((2, 100), (computer.Asked.Count, chat.Lines.Count));
        window.Close();
    });

    [Fact]
    public Task A_drag_that_starts_on_the_button_scrolls_the_chat_and_is_no_press() => OnUi(() =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, _) = Show(Closed, computer);
        ToTop(window);
        var note = Note(window);
        var scroll = Scroll(window);
        Fingers.Draw(window);

        Fingers.Swipe(window, Fingers.Middle(window, note), new Vector(0, -120));
        Dispatcher.UIThread.RunJobs();

        Assert.True(scroll.Offset.Y > 0);
        Assert.Single(computer.Asked);
        window.Close();
    });

    // why: a finger on the chat would not stop a coast that the button's own gesture runs
    [Fact]
    public Task A_quick_lift_on_the_button_starts_no_coast() => OnUi(() =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, _) = Show(Closed, computer);
        ToTop(window);
        var note = Note(window);
        var scroll = Scroll(window);
        var coasted = false;
        window.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => coasted = true, handledEventsToo: true);
        Fingers.Draw(window);
        var from = Fingers.Middle(window, note);

        var finger = window.TouchBegin(from);
        for (var step = 1; step <= 6; step++)
        {
            window.TouchMove(finger, from + new Point(0, -20 * step));
        }

        window.TouchEnd(finger, from + new Point(0, -120));
        Dispatcher.UIThread.RunJobs();
        var lifted = scroll.Offset.Y;
        // why: a coast runs on the real clock
        RealTime.Sleep(TimeSpan.FromMilliseconds(100));
        Fingers.Draw(window);

        Assert.True(lifted > 0);
        Assert.False(coasted);
        Assert.Equal(lifted, scroll.Offset.Y);
        window.Close();
    });

    [Fact]
    public Task A_press_leaves_the_focus_and_so_the_keyboard_on_the_box() => OnUi(() =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, _) = Show(Closed, computer);
        ToTop(window);
        var box = window.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.True(box.Focus());
        var note = Note(window);
        Fingers.Draw(window);
        var at = Fingers.Middle(window, note);

        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, computer.Asked.Count);
        Assert.True(box.IsFocused);
        window.Close();
    });

    [Theory]
    [InlineData(Closed, ClosedTall, 1)]
    [InlineData(Closed, ClosedTall, Largest)]
    [InlineData(Open, OpenTall, 1)]
    [InlineData(Open, OpenTall, Largest)]
    public Task The_button_and_new_messages_stand_apart(double width, double height, double text) => AtText(text, () =>
    {
        var computer = new Computer(80) { Fails = 1 };
        var (window, chat) = Show(width, computer);
        window.Height = height;
        ToTop(window);
        chat.Lines.Add(new ChatBubble(new MateMessageView(81, "mate", DateTimeOffset.UnixEpoch, "One more."), new StillClock()));
        Dispatcher.UIThread.RunJobs();

        var note = Note(window);
        var newer = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Content as string, "New messages", StringComparison.Ordinal));
        Assert.True(newer.IsEffectivelyVisible);
        AssertInReach(window, note);
        AssertInReach(window, newer);
        Assert.True(Area(note, window).Bottom <= Area(newer, window).Top, $"the note is at {Area(note, window)}, new messages at {Area(newer, window)}");
        window.Close();
    });

    private static Button Note(Window window) => window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(AutomationProperties.GetName(b), ChatWords.OlderFailed, StringComparison.Ordinal));

    // what a double tap with VoiceOver does
    private static void Press(Button button)
    {
        ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(button)).Invoke();
        Dispatcher.UIThread.RunJobs();
    }

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static void AssertInReach(Window window, Button button)
    {
        Fingers.Draw(window);
        var area = Area(button, window);
        Assert.True(button.IsEffectivelyVisible && area.Height >= 44 && area.X >= 0 && area.Y >= 0 && area.Right <= window.Width && area.Bottom <= window.Height, $"the button is at {area}");
        var hit = window.InputHitTest(area.Center) as Visual;
        Assert.True(hit is not null && (hit == button || button.IsVisualAncestorOf(hit)), $"a finger at {area} finds {hit}");
    }

    private static Task AtText(double text, Action body) => OnUi(() =>
    {
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            body();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });
}
