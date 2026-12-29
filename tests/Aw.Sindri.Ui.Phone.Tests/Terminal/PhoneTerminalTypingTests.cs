using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

[Trait("Lane", "unit")]
public sealed partial class PhoneTerminalTypingTests
{
    private static readonly string[] _actions = ["Hide keyboard", "Fit to phone", "Esc", "Tab", "Ctrl", "Left", "Up", "Down", "Right", "Paste"];
    private const string NotSent = "Your last key or paste didn't go out.";
    private readonly FakeTerminals _terminals = new();

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PhoneTerminalTypingTests).Assembly)
        .Dispatch(
            async () =>
            {
                await body();
                return true;
            },
            TestContext.Current.CancellationToken);

    private PhoneTerminal Open() => new(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));

    private static string Screen(int rows) => """{"t":"frame","seq":1,"rows":[""" + string.Join(',', Enumerable.Range(1, rows).Select(static i => $"\"line {i.ToString(CultureInfo.InvariantCulture)}\""))
        + """],"cursor":{"x":0,"y":""" + (rows - 1).ToString(CultureInfo.InvariantCulture) + """},"w":80,"h":""" + rows.ToString(CultureInfo.InvariantCulture) + ""","inMode":0,"alt":0,"dead":0}""";

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "never got there");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    private static Window Show(PhoneTerminal terminal, double width = 381, double height = 678)
    {
        var window = new Window { Width = width, Height = height, Content = terminal.View };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Named<T>(PhoneTerminal terminal, string name)
        where T : Control =>
        terminal.View.GetVisualDescendants().OfType<T>().Single(c => SpokenNames.Says(c, name));

    private static void Tap(PhoneTerminal terminal, string name)
    {
        var button = Named<Button>(terminal, name);
        if (button is ToggleButton toggle)
        {
            toggle.IsChecked = toggle.IsChecked != true;
        }

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<Window> Live(PhoneTerminal terminal, FakeTerminals.FakeLink link)
    {
        var window = Show(terminal);
        link.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Tap(terminal, "Type");
        return window;
    }

    private static void Press(Window window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None) => window.KeyPress(key, modifiers, physical, keySymbol: null);

    [Fact]
    public Task Typing_is_off_until_the_live_picture_is_there() => OnUi(async () =>
    {
        _ = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);

        Assert.False(Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.False(Named<TextBox>(terminal, "Terminal input").IsEffectivelyEnabled);
        await Task.CompletedTask;
        window.Close();
    });

    [Fact]
    public Task Each_key_goes_out_as_it_is_pressed() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        window.KeyTextInput("l");
        Assert.Equal(["""{"t":"key","text":"l"}"""], _terminals.Sent, StringComparer.Ordinal);   // nothing waited for a timer or a second key
        window.KeyTextInput("s");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Press(window, Key.Back, PhysicalKey.Backspace);
        Tap(terminal, "Esc");
        Tap(terminal, "Tab");
        Tap(terminal, "Left");
        Tap(terminal, "Up");
        Tap(terminal, "Down");
        Tap(terminal, "Right");

        Assert.Equal(
            ["""{"t":"key","text":"s"}""", """{"t":"key","key":"Enter"}""", """{"t":"key","key":"BSpace"}""", """{"t":"key","key":"Escape"}""", """{"t":"key","key":"Tab"}""",
                """{"t":"key","key":"Left"}""", """{"t":"key","key":"Up"}""", """{"t":"key","key":"Down"}""", """{"t":"key","key":"Right"}"""],
            _terminals.Sent.Skip(1),
            StringComparer.Ordinal);
        Assert.Empty(Named<TextBox>(terminal, "Terminal input").Text ?? string.Empty);
        window.Close();
    });

    [Fact]
    public Task Ctrl_applies_to_the_next_letter_only() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        Tap(terminal, "Ctrl");
        window.KeyTextInput("c");
        window.KeyTextInput("c");

        Assert.Equal(["""{"t":"key","key":"C-c"}""", """{"t":"key","text":"c"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Nothing_typed_around_a_drop_reaches_the_next_connection() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        link.Break();
        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        window.KeyTextInput("x");
        Tap(terminal, "Esc");
        next.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);

        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    // why: "Connecting…" takes the words away at once, so they come back with the next picture. The text is not repeated or sent again
    [Fact]
    public Task A_key_that_did_not_go_out_is_said_at_the_next_picture_and_not_sent_again() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        link.Refuses = true;

        window.KeyTextInput("q");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(NotSent, Words(terminal), StringComparer.Ordinal);
        link.Break();
        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.DoesNotContain(NotSent, Words(terminal), StringComparer.Ordinal);
        next.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);

        Assert.Contains(NotSent, Words(terminal), StringComparer.Ordinal);
        Assert.Empty(_terminals.Sent);
        Tap(terminal, "Esc");
        Assert.DoesNotContain(NotSent, Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    // why: a send in flight when the socket is aborted is canceled, and the view is still open
    [Fact]
    public Task A_key_whose_send_is_canceled_while_the_view_is_open_is_said() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        link.Aborts = true;

        window.KeyTextInput("q");
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(NotSent, Words(terminal), StringComparer.Ordinal);
        Assert.Empty(_terminals.Sent);
        window.Close();
    });

    [Fact]
    public Task A_tap_on_the_terminal_takes_the_words_of_a_lost_key_away() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        link.Refuses = true;
        window.KeyTextInput("q");
        Dispatcher.UIThread.RunJobs();
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);
        var middle = scroll.TranslatePoint(new Point(scroll.Bounds.Width / 2, scroll.Bounds.Height / 2), window)!.Value;

        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(NotSent, Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    // why: a size is not something the person typed
    [Fact]
    public Task A_size_that_did_not_go_out_says_nothing() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        link.Refuses = true;

        Tap(terminal, "Fit to phone");

        Assert.DoesNotContain(NotSent, Words(terminal), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_view_only_terminal_says_so_and_takes_no_keys() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = Show(terminal);
        link.Say("""{"t":"ready","readOnly":true}""");
        link.Say(Screen(40));

        await Until(() => terminal.View.GetVisualDescendants().OfType<TextBlock>().Any(static t => t.IsVisible && string.Equals(t.Text, "View only. Type into this one on the computer.", StringComparison.Ordinal)));

        Assert.False(Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        window.Close();
    });

    [Fact]
    public Task The_computers_terminal_is_resized_only_by_a_tap_on_Fit_to_phone() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        Assert.DoesNotContain(_terminals.Sent, static m => m.Contains("size", StringComparison.Ordinal));

        Tap(terminal, "Fit to phone");
        var size = Assert.Single(_terminals.Sent);
        Assert.StartsWith("""{"t":"size",""", size, StringComparison.Ordinal);

        (window.Width, window.Height) = (866, 669);
        await Until(() => _terminals.Sent.Count == 2);
        Assert.NotEqual(size, _terminals.Sent[1], StringComparer.Ordinal);

        // why: no message takes a size back. The computer lets go of the window's size when the socket closes, so a new one is opened
        Tap(terminal, "Fit to phone");
        await Until(() => link.Disposed && _terminals.Opened.Count == 2);
        next.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.Equal(2, _terminals.Sent.Count);
        window.Close();
    });

    // why: the computer lets the size go with the socket, and the person asked for the phone's size
    [Fact]
    public Task Fit_to_phone_stays_on_over_a_drop_and_asks_again_at_the_first_picture() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        Tap(terminal, "Fit to phone");
        var size = Assert.Single(_terminals.Sent);

        link.Break();
        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        _ = Assert.Single(_terminals.Sent);
        next.Say(Screen(40));
        await Until(() => _terminals.Sent.Count == 2);

        Assert.Equal(size, _terminals.Sent[1], StringComparer.Ordinal);
        Assert.True(Named<ToggleButton>(terminal, "Fit to phone").IsChecked);
        window.Close();
    });

    // why: a size worked out while no link takes it must not count as asked
    [Fact]
    public Task A_phone_that_opens_during_a_drop_asks_for_its_new_size() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var next = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        Tap(terminal, "Fit to phone");
        var size = Assert.Single(_terminals.Sent);

        link.Break();
        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        (window.Width, window.Height) = (866, 669);
        Dispatcher.UIThread.RunJobs();
        next.Say(Screen(40));
        await Until(() => _terminals.Sent.Count == 2);

        Assert.NotEqual(size, _terminals.Sent[1], StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Fit_to_phone_turned_off_stays_off_over_a_drop() => OnUi(async () =>
    {
        var link = _terminals.Add();
        var second = _terminals.Add();
        var third = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        Tap(terminal, "Fit to phone");
        Tap(terminal, "Fit to phone");
        await Until(() => _terminals.Opened.Count == 2);
        second.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);

        second.Break();
        await Until(() => _terminals.Opened.Count == 3);
        third.Say(Screen(40));
        await Until(() => Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Dispatcher.UIThread.RunJobs();

        Assert.False(Named<ToggleButton>(terminal, "Fit to phone").IsChecked);
        _ = Assert.Single(_terminals.Sent);
        window.Close();
    });

    [Theory]
    [InlineData("closed", 381, 678, 1.0)]
    [InlineData("open", 866, 669, 1.0)]
    [InlineData("closed-large", 381, 678, 1.5)]
    [InlineData("open-large", 866, 669, 1.5)]
    public Task With_the_keyboard_up_the_key_bar_and_the_cursor_line_stay_on_screen(string name, int width, int height, double text) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        PhoneTextScale.Apply(Application.Current!.Resources, text);
        try
        {
            var link = _terminals.Add();
            using var terminal = Open();
            var window = await Live(terminal, link);
            var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);

            (window.Width, window.Height) = (width, height * 0.6);   // the keyboard takes about 40% and PhoneView lifts the page by it
            Dispatcher.UIThread.RunJobs();   // the wait below can already be true on the old layout
            await Until(() => Math.Abs(scroll.Offset.Y + scroll.Viewport.Height - scroll.Extent.Height) < 1);

            AssertOnScreen(terminal, window, scroll);
            FrameFile.Save(window, "phone-terminal-keyboard-" + name);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(Application.Current!.Resources, 1);
        }
    });

    private static void AssertOnScreen(PhoneTerminal terminal, Window window, ScrollViewer scroll)
    {
        var box = Named<TextBox>(terminal, "Terminal input");
        Assert.InRange(box.TranslatePoint(default, window)!.Value.Y + box.Bounds.Height, 0, window.Height);   // what PhoneView keeps above the keyboard
        var bar = Named<Button>(terminal, "Esc");
        var at = bar.TranslatePoint(default, window)!.Value;
        Assert.InRange(at.Y + bar.Bounds.Height, 0, window.Height);
        Assert.True(scroll.Viewport.Height > 150, scroll.Viewport.Height.ToString(CultureInfo.InvariantCulture));
        foreach (var action in _actions)
        {
            var button = Named<Button>(terminal, action);
            Assert.True(button.IsEffectivelyVisible);
            button.BringIntoView();   // a key may be a swipe away at large text
            Dispatcher.UIThread.RunJobs();
            var corner = button.TranslatePoint(default, window)!.Value;
            foreach (var face in button.GetVisualDescendants().OfType<TextBlock>())
            {
                Assert.True(face.TextLayout.Width <= face.Bounds.Width + 0.5, $"'{face.Text}' is cut");
            }

            Assert.True(corner.X >= 0 && corner.X + button.Bounds.Width <= window.Width + 0.5 && button.Bounds.Height >= 44, $"{AutomationProperties.GetName(button)} {corner} {button.Bounds}");
        }
    }

    // why: the box that brings up the keyboard lies across the whole terminal, so it must not take the finger's taps or drags
    [Fact]
    public Task A_tap_on_the_terminal_brings_up_the_keyboard_and_it_still_scrolls() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        var scroll = terminal.View.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.FindDescendantOfType<TerminalPaneControl>() is not null);
        var box = Named<TextBox>(terminal, "Terminal input");
        _ = Named<Button>(terminal, "Esc").Focus();
        link.Say(Screen(80));
        await Until(() => scroll.Offset.Y > 100);
        var middle = scroll.TranslatePoint(new Point(scroll.Bounds.Width / 2, scroll.Bounds.Height / 2), window)!.Value;
        _ = window.FocusManager!.Focus(element: null);

        // why: the same as in the Mate chat (issue 6137): after Done the box would keep its focus and no tap would open the keyboard
        Assert.Equal(TextInputReturnKeyType.Return, TextInputOptions.FromStyledElement(box).ReturnKeyType);

        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsFocused);

        var before = scroll.Offset.Y;
        window.MouseWheel(middle, new Vector(0, 3));
        Dispatcher.UIThread.RunJobs();
        Assert.True(scroll.Offset.Y < before, string.Create(CultureInfo.InvariantCulture, $"{scroll.Offset.Y} of {before}"));
        window.Close();
    });

    [Fact]
    public Task With_two_terminals_the_one_with_the_keyboard_shows_it_and_a_key_bar_tap_moves_it() => OnUi(async () =>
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

        Tap(left, "Type");
        Assert.Equal((true, false), (Marked(left), Marked(right)));
        Tap(right, "Esc");
        Assert.Equal((false, true), (Marked(left), Marked(right)));
        Assert.True(Named<TextBox>(right, "Terminal input").IsFocused);
        window.Close();
    });

    private static bool Marked(PhoneTerminal terminal)
    {
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        Assert.Equal(pane.HasPaneFocus, Opener(terminal).Classes.Contains("primary"));
        return pane.HasPaneFocus;
    }

    private static IEnumerable<string?> Words(PhoneTerminal terminal) => terminal.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text);

    [Fact]
    public Task Ctrl_with_a_key_that_has_no_chord_sends_nothing() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);

        Tap(terminal, "Ctrl");
        window.KeyTextInput("[");
        Tap(terminal, "Ctrl");
        Tap(terminal, "Left");
        window.KeyTextInput("a");

        Assert.Equal(["""{"t":"key","text":"a"}"""], _terminals.Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_link_that_says_nothing_for_20_seconds_counts_as_dropped() => OnUi(async () =>
    {
        var clock = new FakeTimeProvider();
        var link = _terminals.Add();
        _ = _terminals.Add();
        using var terminal = new PhoneTerminal(_terminals, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"), clock);
        var window = await Live(terminal, link);

        clock.Advance(TimeSpan.FromSeconds(15));
        link.Say("""{"t":"ping"}""");
        await Until(() => _terminals.Sent.Count == 1);
        clock.Advance(TimeSpan.FromSeconds(15));
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        clock.Advance(TimeSpan.FromSeconds(6));

        await Until(() => !Named<Button>(terminal, "Esc").IsEffectivelyEnabled);
        Assert.Equal(2, _terminals.Opened.Count);
        window.Close();
    });

    // Not a limit: it prints what the phone itself adds between a key and the echo on screen. The network and the computer come on top.
    [Fact]
    public Task Key_to_screen_with_the_fake() => OnUi(async () =>
    {
        var link = _terminals.Add();
        using var terminal = Open();
        var window = await Live(terminal, link);
        var pane = terminal.View.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        var times = new List<double>();
        for (var i = 0; i < 100; i++)
        {
            var (before, rows) = (pane.Bounds.Height, 41 + (i % 2));
            var watch = Stopwatch.StartNew();
            window.KeyTextInput("a");
            link.Say(Screen(rows));
            while (pane.Bounds.Height == before)
            {
                Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "no echo on screen");
                Dispatcher.UIThread.RunJobs();
                await Task.Yield();
            }

            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        TestContext.Current.TestOutputHelper!.WriteLine(string.Create(CultureInfo.InvariantCulture, $"key to screen, fake: p50 {times[50]:0.00} ms, p95 {times[95]:0.00} ms"));
        window.Close();
    });
}
