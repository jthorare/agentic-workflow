using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Tests.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views.Controls;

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
        using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
        var (phone, touched) = await Shown(terminal, link, width, height);
        using var shown = phone;
        var window = phone.Window;
        using var coast = new Coast(touched, step: 8);
        var spot = new Point(100, 200);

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
        using var terminal = new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
        var (phone, touched) = await Shown(terminal, link, 381, 678);
        using var shown = phone;
        using var coast = new Coast(touched, step: 8);
        var asked = terminals.Sent.Count;

        TerminalHistoryTests.Swipe(phone.Window, new Point(100, 200), right: 0, down: 200);

        Assert.True(terminals.Sent.Count > asked, "the drag asked for no older lines");
    });

    private static void Tap(Window window, Point spot)
    {
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }

    // a terminal with a picture of its newest lines and a hundred older ones, and the panel that takes its finger
    private static async Task<(Phone Phone, Panel Touched)> Shown(PhoneTerminal terminal, FakeTerminals.FakeLink link, double width, double height)
    {
        // why: inside the phone's view, which is what hears the press that stops a roll
        var phone = new Phone(terminal.View, width, height);
        Dispatcher.UIThread.RunJobs();
        link.Say(TerminalHistoryTests.Screen(20, back: 0, hist: 100));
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
