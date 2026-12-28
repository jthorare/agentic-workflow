using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Tests.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The terminal rolls with a recognizer of its own, on the panel under its picture, into older lines.</summary>
public sealed partial class StopRollTests
{
    [Theory]
    [InlineData(381, 678)]
    [InlineData(866, 669)]
    public Task A_stopping_touch_leaves_the_keyboard_down_and_the_next_tap_raises_it(double width, double height) => OnUiAsync(async () =>
    {
        var terminals = new FakeTerminals();
        var link = terminals.Add();
        using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), new FakeTimeProvider());
        var (phone, touched) = await Shown(terminal, link, width, height);
        using var shown = phone;
        var window = phone.Window;
        using var clock = new Frozen();
        Flick(phone.Window, touched);
        // why: away from where the flick began: a tap there at once is the second of a double tap, which raises no keyboard, stop or no stop
        var spot = new Point(250, 260);

        Tap(window, spot);

        Assert.IsNotType<TextBox>(window.FocusManager!.GetFocusedElement());

        Tap(window, spot);

        _ = Assert.IsType<TextBox>(window.FocusManager!.GetFocusedElement());
    });

    [Fact]
    public Task A_stopping_finger_that_drags_on_reads_further_back() => OnUiAsync(async () =>
    {
        var terminals = new FakeTerminals();
        var link = terminals.Add();
        using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), new FakeTimeProvider());
        var (phone, touched) = await Shown(terminal, link, 381, 678);
        using var shown = phone;
        using var clock = new Frozen();
        Flick(phone.Window, touched);
        var from = new Point(100, 200);

        var finger = phone.Window.TouchBegin(from);
        Dispatcher.UIThread.RunJobs();
        // why: read once the press has stopped the roll: a terminal that still rolls asks for older lines by itself
        var asked = terminals.Sent.Count;
        for (var step = 1; step <= 20; step++)
        {
            phone.Window.TouchMove(finger, from + new Vector(0, 10 * step));
        }

        // why: held still before the lift, so that nothing coasts
        RealTime.Sleep(TimeSpan.FromMilliseconds(50));
        phone.Window.TouchEnd(finger, from + new Vector(0, 200));
        Dispatcher.UIThread.RunJobs();

        Assert.True(terminals.Sent.Count > asked, "the drag asked for no older lines");
    });

    // why: a flick at 1000 points a second towards where the terminal has no line, with a thumb's 25 sideways on a picture wider than the
    // phone: the gesture stays alive and only creeps, so the terminal looks still. Newest line, oldest line, a full-screen program
    [Theory]
    [InlineData(100, false, -16)]
    [InlineData(1, false, 16)]
    [InlineData(0, true, 16)]
    public Task A_terminal_that_looks_still_takes_the_tap(int older, bool full, double step) => OnUiAsync(async () =>
    {
        var terminals = new FakeTerminals();
        var link = terminals.Add();
        using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), new FakeTimeProvider());
        var (phone, touched) = await Shown(terminal, link, 381, 678, TerminalHistoryTests.Screen(20, back: 0, hist: older, width: 200, alt: full));
        using var shown = phone;
        using var coast = new Coast(touched, step, drift: -0.4);

        Assert.Equal(0, coast.Ended);

        Tap(phone.Window, new Point(250, 260));

        _ = Assert.IsType<TextBox>(phone.Window.FocusManager!.GetFocusedElement());
    });

    // why: a real finger, on the terminal's own recognizer: it lifts while it moves down, towards older lines, and the coast is left running.
    // It drifts sideways as a thumb does: a recognizer that scrolls both ways ends a dead straight coast at its first frame (Avalonia 12.1.6),
    // and every input of a headless finger draws a frame
    private static void Flick(Window window, Panel touched)
    {
        var (coasting, ended) = (false, false);
        touched.AddHandler(InputElement.ScrollGestureInertiaStartingEvent, (_, _) => coasting = true, handledEventsToo: true);
        touched.AddHandler(InputElement.ScrollGestureEndedEvent, (_, _) => ended = true, handledEventsToo: true);
        var from = new Point(100, 200);

        // why: Avalonia gives no coast when 40 ms of real time pass between the last move and the lift: such a flick is made again
        for (var attempt = 0; !coasting && attempt < 50; attempt++)
        {
            var finger = window.TouchBegin(from);
            for (var step = 1; step <= 10; step++)
            {
                // why: headless stamps each move with the real clock, and moves of the same millisecond have no speed
                RealTime.Sleep(TimeSpan.FromMilliseconds(4));
                window.TouchMove(finger, from + new Vector(2 * step, 10 * step));
            }

            ended = false;
            window.TouchEnd(finger, from + new Vector(20, 100));
            Dispatcher.UIThread.RunJobs();
        }

        Assert.True(coasting && !ended, "the terminal was not left rolling");
    }

    private static void Tap(Window window, Point spot)
    {
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }

    // a terminal with a picture of its newest lines and a hundred older ones, and the panel that takes its finger
    private static async Task<(Phone Phone, Panel Touched)> Shown(PhoneTerminal terminal, FakeTerminals.FakeLink link, double width, double height, string? screen = null)
    {
        // why: inside the phone's view, which is what hears the press that stops a roll
        var phone = new Phone(terminal.View, width, height);
        Dispatcher.UIThread.RunJobs();
        link.Say(screen ?? TerminalHistoryTests.Screen(20, back: 0, hist: 100));
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        for (var i = 0; pane.Height is not > 100; i++)
        {
            Assert.True(i < 1000, "the picture never came");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Fingers.Draw(phone.Window);
        return (phone, (Panel)pane.Parent!);
    }
}
