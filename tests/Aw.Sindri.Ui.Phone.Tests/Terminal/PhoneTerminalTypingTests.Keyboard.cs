using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>Putting the keyboard away. Every tap here is a finger's: it goes down and up on the window, so it takes the focus where the real one does.</summary>
public sealed partial class PhoneTerminalTypingTests
{
    private static void Finger(Window window, Control target)
    {
        var middle = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Button Opener(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<Button>()
        .Single(static b => string.Equals(AutomationProperties.GetName(b), "Type", StringComparison.Ordinal) || string.Equals(AutomationProperties.GetName(b), "Hide keyboard", StringComparison.Ordinal));

    private static bool KeyboardUp(PhoneTerminal terminal)
    {
        var up = Named<TextBox>(terminal, "Terminal input").IsFocused;
        var words = up ? "Hide keyboard" : "Type";
        var button = Opener(terminal);
        var seen = button.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Opacity > 0).Text;
        Assert.Equal((words, words), (seen, AutomationProperties.GetName(button)));
        return up;
    }

    private static async Task<Window> Unopened(PhoneTerminal terminal, FakeTerminals.FakeLink link)
    {
        var window = Show(terminal);
        link.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        return window;
    }

    [Fact]
    public Task One_tap_on_the_button_opens_the_keyboard_and_the_next_one_closes_it() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        Assert.False(KeyboardUp(terminal));
        var closed = Opener(terminal).Bounds.Width;

        Finger(window, Opener(terminal));
        Assert.True(KeyboardUp(terminal));
        Assert.Equal(closed, Opener(terminal).Bounds.Width);   // why: a button that changes its width moves what stands beside it
        Finger(window, Opener(terminal));
        Assert.False(KeyboardUp(terminal));
        Finger(window, Opener(terminal));
        Assert.True(KeyboardUp(terminal));
        window.Close();
    });

    [Fact]
    public Task A_tap_on_the_terminal_opens_a_hidden_keyboard_again() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        Finger(window, Opener(terminal));
        Finger(window, Opener(terminal));

        Finger(window, terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null));

        Assert.True(KeyboardUp(terminal));
        window.Close();
    });

    [Fact]
    public Task Return_and_the_key_bar_keep_the_keyboard() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        Finger(window, Opener(terminal));

        window.KeyTextInput("ls\n");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Finger(window, Named<Button>(terminal, "Esc"));
        Finger(window, Named<ToggleButton>(terminal, "Ctrl"));

        Assert.True(KeyboardUp(terminal));
        window.Close();
    });

    [Fact]
    public Task A_dropped_stream_leaves_the_button_saying_Type_and_it_opens_the_keyboard_again() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        Finger(window, Opener(terminal));

        link.Break();
        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.False(KeyboardUp(terminal));
        next.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.False(KeyboardUp(terminal));

        Finger(window, Opener(terminal));
        Assert.True(KeyboardUp(terminal));
        window.Close();
    });

    [Fact]
    public Task With_two_terminals_each_button_speaks_for_its_own() => OnUi(async () =>
    {
        var one = _terminals.Add();
        using var left = Open();
        var two = _terminals.Add();
        using var right = Open();
        var window = new Window { Width = 866, Height = 669, Content = new UniformGrid { Rows = 1, Children = { left.View, right.View } } };
        window.Show();
        one.Say(Screen(10));
        two.Say(Screen(10));
        await Until(() => Named<Button>(left, "Esc").IsEffectivelyEnabled && Named<Button>(right, "Esc").IsEffectivelyEnabled);

        Finger(window, Opener(left));
        Assert.Equal((true, false), (KeyboardUp(left), KeyboardUp(right)));
        Finger(window, Opener(right));
        Assert.Equal((false, true), (KeyboardUp(left), KeyboardUp(right)));
        Finger(window, Opener(right));
        Assert.Equal((false, false), (KeyboardUp(left), KeyboardUp(right)));
        window.Close();
    });

    // why: "Hide keyboard" is wider than "Type", and what the terminal says stands beside it on the closed phone
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    public Task What_is_said_beside_the_open_keyboards_button_stays_readable_on_the_closed_phone(double text) => OnUi(async () =>
    {
        PhoneTextScale.Apply(Application.Current!.Resources, text);
        try
        {
            var link = _terminals.Add();
            using var terminal = Open();
            var window = await Unopened(terminal, link);
            Finger(window, Opener(terminal));

            window.KeyTextInput(new string('a', 300_000));

            var said = terminal.View.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && string.Equals(t.Text, "That is too long to paste.", StringComparison.Ordinal));
            Assert.True(said.Bounds.Width >= 100 && said.Bounds.Height <= 100, said.Bounds.ToString());
            Assert.True(KeyboardUp(terminal));
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });
}
