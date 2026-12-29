using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Views.Controls;
using static Aw.Sindri.Ui.Phone.Tests.Support.UiWait;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

// The app's view puts the keyboard away on a tap beside the controls; the terminal keeps its own.
public sealed partial class PhoneTerminalTypingTests
{
    [Theory]
    [InlineData("Paste the lines")]
    [InlineData("Cancel the paste")]
    public Task Answering_the_paste_question_keeps_the_keyboard(string answer) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var (window, box) = await Typing(terminal, link);
        window.KeyTextInput("cd /tmp\nls\n");
        Dispatcher.UIThread.RunJobs();
        var button = Named<Button>(terminal, answer);

        Touch(window, button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value);

        Assert.False(button.IsEffectivelyVisible);
        Assert.True(box.IsFocused);
        window.Close();
    });

    [Fact]
    public Task A_tap_on_the_output_keeps_the_keyboard() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var (window, box) = await Typing(terminal, link);
        var output = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);

        Touch(window, output.TranslatePoint(new Point(output.Bounds.Width / 2, output.Bounds.Height / 2), window)!.Value);

        Assert.True(box.IsFocused);
        window.Close();
    });

    [Fact]
    public Task A_tap_between_two_keys_keeps_the_keyboard() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var (window, box) = await Typing(terminal, link);
        var up = Named<Button>(terminal, "Up");

        Touch(window, up.TranslatePoint(new Point(-1, up.Bounds.Height / 2), window)!.Value);

        Assert.True(box.IsFocused);
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    // The terminal inside the app's view, its box focused and the keyboard up.
    private static async Task<(Window Window, TextBox Box)> Typing(PhoneTerminal terminal, FakeTerminals.FakeLink link)
    {
        var view = new PhoneView();
        view.Slot.Content = terminal.View;
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        link.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Tap(terminal, "Type");
        view.Fit(default, 270);
        Dispatcher.UIThread.RunJobs();
        var box = terminal.View.GetVisualDescendants().OfType<TextBox>().First();
        Assert.True(box.IsFocused);
        return (window, box);
    }

    private static void Touch(Window window, Point spot)
    {
        Fingers.Draw(window);
        var finger = window.TouchBegin(spot);
        Dispatcher.UIThread.RunJobs();
        window.TouchEnd(finger, spot);
        Dispatcher.UIThread.RunJobs();
    }
}
