using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Views.Controls;
using static Aw.Sindri.Ui.Phone.Tests.Support.UiWait;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>Putting the keyboard away. Every tap here goes down and up on the window as mouse events, so it takes the focus where a finger does.</summary>
public sealed partial class PhoneTerminalTypingTests
{
    private static readonly int[] _closedWidths = [381, 361];   // the phone, and a closed Wall pane

    private static void Finger(Window window, Control target)
    {
        var middle = Fingers.Middle(window, target);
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
        Assert.Equal((words, words), Words(button));
        return up;
    }

    // What a person reads on the button, and what the phone reads out.
    private static (string? Seen, string? Read) Words(Button button) =>
        (button.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.Opacity > 0).Text, AutomationProperties.GetName(button));

    private static async Task<Window> Unopened(PhoneTerminal terminal, FakeTerminals.FakeLink link, double width = 381)
    {
        var window = Show(terminal, width);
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

    [Fact]
    public Task A_finger_aims_at_where_a_button_is_now_and_not_at_where_the_last_layout_had_it() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        var button = Opener(terminal);
        var now = Fingers.Middle(window, button);
        terminal.View.Margin = new Thickness(0, 30, 0, 0);
        Dispatcher.UIThread.RunJobs();
        // what a loaded machine leaves behind: the button has to move up, as when the line above it goes, and no layout has run since
        terminal.View.Margin = default;

        Assert.Equal(now, Fingers.Middle(window, button));
        window.Close();
    });

    // why: the button holds the wider of its two words, and what the terminal says stands beside it
    [Fact]
    public Task What_is_said_beside_the_open_keyboards_button_stays_readable_on_the_closed_phone() => OnUi(async () =>
    {
        foreach (var width in _closedWidths)
        {
            var link = _terminals.Add();
            using var terminal = Open();
            var window = await Unopened(terminal, link, width);
            Finger(window, Opener(terminal));
            Assert.True(KeyboardUp(terminal), string.Create(CultureInfo.InvariantCulture, $"at {width} the finger left the keyboard down; the button is now at {Fingers.Middle(window, Opener(terminal))}"));

            window.KeyTextInput(new string('a', 300_000));

            // why: the sentence is on the screen, and has its size, one layout pass after the paste
            TextBlock[] Said() => [.. terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && string.Equals(t.Text, "That is too long to paste.", StringComparison.Ordinal))];
            await Until(() => Said().Any(static t => t.Bounds is { Width: > 0, Height: > 0 }));
            var said = Said().Single();
            Assert.True(said.Bounds.Width >= 90 && said.Bounds.Height <= 100, string.Create(CultureInfo.InvariantCulture, $"at {width}: {said.Bounds}"));
            window.Close();
        }
    });

    [Theory]
    [InlineData(false, null, false)]
    [InlineData(false, InputPaneState.Open, false)]
    [InlineData(true, null, true)]                      // on its way up, or there is no pane to ask
    [InlineData(true, InputPaneState.Open, true)]
    [InlineData(true, InputPaneState.Closed, false)]    // the phone put it away and left the box its focus
    public void The_keyboard_is_up_for_a_focused_box_unless_the_phone_says_it_is_closed(bool focused, InputPaneState? pane, bool up) =>
        Assert.Equal(up, TerminalKeyboard.IsUp(focused, pane));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task After_the_phone_puts_the_keyboard_away_one_tap_brings_it_back(bool onTheButton) => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        var focused = 0;
        Named<TextBox>(terminal, "Terminal input").GotFocus += (_, _) => focused++;
        Finger(window, Opener(terminal));

        terminal.Keyboard.PaneChanged(InputPaneState.Closed);
        Assert.Equal(("Type", "Type"), Words(Opener(terminal)));
        Assert.True(Named<TextBox>(terminal, "Terminal input").IsFocused);   // a hardware keyboard goes on typing
        Finger(window, onTheButton ? Opener(terminal) : terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null));

        Assert.Equal(2, focused);   // a fresh focus is what brings the keyboard
        Assert.True(KeyboardUp(terminal));
        window.Close();
    });

    [Fact]
    public Task The_word_stays_while_the_keyboard_comes_up_and_a_tap_then_closes_it() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Unopened(terminal, link);
        Finger(window, Opener(terminal));
        Assert.True(KeyboardUp(terminal));

        terminal.Keyboard.PaneChanged(InputPaneState.Open);
        Assert.True(KeyboardUp(terminal));
        Finger(window, Opener(terminal));

        Assert.False(KeyboardUp(terminal));
        window.Close();
    });

    [Fact]
    public Task A_view_only_terminal_has_no_keyboard_button() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        link.Say("""{"t":"ready","readOnly":true}""");
        link.Say(Screen(40));

        await Until(() => terminal.View.GetVisualDescendants().OfType<TextBlock>().Any(static t => t.IsVisible && string.Equals(t.Text, "View only. Type into this one on the computer.", StringComparison.Ordinal)));
        Dispatcher.UIThread.RunJobs();

        Assert.False(Opener(terminal).IsVisible);
        window.Close();
    });
}
