using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>
/// The chrome-free pane (boards spec PR 4): it reports its attention as it shows, takes the keys, hides and shows again; it draws the read-only strip with Open in Rex;
/// and the terminal view hosts it, so the view's pane, card and banner are the embedded pane's.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class EmbeddedTerminalPaneTests
{
    private static readonly string[] _chrome = ["HeaderName", "Footer", "ListFrame"];

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public async Task The_pane_reports_visible_then_focused_then_hidden_and_visible_again()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var seen = new List<TerminalAttention>();
            pane.AttentionChanged += (_, e) => seen.Add(e.Attention);
            var host = new Border { Child = pane };
            var window = new Window { Content = host, Width = 900, Height = 600 };
            var before = pane.Attention;
            try
            {
                TerminalAttention After(Action step)
                {
                    step();
                    Settle(window);
                    return pane.Attention;
                }

                var (shown, typing) = (After(window.Show), After(f.View.ClickPane));
                var (hidden, back) = (After(() => host.IsVisible = false), After(() => host.IsVisible = true));
                _ = After(f.View.ClickList);
                // Hidden before it is in a window; then each state as the pane shows, takes the keys, hides and shows again; only a change is reported.
                Assert.Equal(
                    (TerminalAttention.Hidden, TerminalAttention.Visible, TerminalAttention.Focused, TerminalAttention.Hidden, TerminalAttention.Focused),
                    (before, shown, typing, hidden, back));
                Assert.Equal((TerminalAttention.Visible, TerminalAttention.Visible), (seen[^1], pane.Attention));
                Assert.DoesNotContain(seen.Zip(seen.Skip(1)), static pair => pair.First == pair.Second);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    // A pane left open with the keys is not captured 15 times a second while its window is in the background, and not at all while the window is minimized.
    [Fact]
    public async Task A_pane_with_the_keys_is_only_visible_in_a_window_that_is_not_active_and_hidden_in_a_minimized_one()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var window = new Window { Content = pane, Width = 900, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                f.View.ClickPane();
                Settle(window);
                pane.WindowChanged(active: true, minimized: false);
                var typing = pane.Attention;
                pane.WindowChanged(active: false, minimized: false);
                var background = pane.Attention;
                pane.WindowChanged(active: false, minimized: true);
                var minimized = pane.Attention;
                pane.WindowChanged(active: true, minimized: false);

                Assert.Equal((TerminalAttention.Focused, TerminalAttention.Visible, TerminalAttention.Hidden, TerminalAttention.Focused), (typing, background, minimized, pane.Attention));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Hidden_wins_over_the_keys_and_a_pane_out_of_its_viewport_is_hidden()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            Assert.Equal(TerminalAttention.Focused, EmbeddedTerminalPane.AttentionOf(shown: true, inViewport: true, hasKeys: true));
            Assert.Equal(TerminalAttention.Visible, EmbeddedTerminalPane.AttentionOf(shown: true, inViewport: true, hasKeys: false));
            Assert.Equal(TerminalAttention.Hidden, EmbeddedTerminalPane.AttentionOf(shown: false, inViewport: true, hasKeys: true));
            Assert.Equal(TerminalAttention.Hidden, EmbeddedTerminalPane.AttentionOf(shown: true, inViewport: false, hasKeys: true));
            Assert.Equal(TerminalAttention.Hidden, EmbeddedTerminalPane.AttentionOf(shown: false, inViewport: false, hasKeys: false));
            return true;
        }, TestContext.Current.CancellationToken);
    }

    // The viewport is in the pane's own coordinates, so a pane that is scrolled away still gets one with a size: only where it lies says the pane is out of sight.
    [Fact]
    public async Task A_pane_scrolled_out_of_sight_is_hidden_and_a_partly_visible_one_is_not()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View, Height = 300 };
            var scroller = new ScrollViewer { Content = new StackPanel { Children = { pane, new Border { Height = 2000 } } } };
            var window = new Window { Content = scroller, Width = 900, Height = 600 };
            try
            {
                TerminalAttention At(double offset)
                {
                    scroller.Offset = new Vector(0, offset);
                    Settle(window);
                    return pane.Attention;
                }

                window.Show();
                Settle(window);
                var (top, partly, away, back) = (At(0), At(150), At(1000), At(0));
                Assert.Equal(
                    (TerminalAttention.Visible, TerminalAttention.Visible, TerminalAttention.Hidden, TerminalAttention.Visible),
                    (top, partly, away, back));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_read_only_pane_shows_the_strip_and_its_button_asks_for_the_Rex_block()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane() with { RexBlock = "blk_1" });
            var asked = new List<string>();
            f.View.OpenInRexRequested += (_, e) => asked.Add(e.Block);
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var window = new Window { Content = pane, Width = 900, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                var strip = pane.FindControl<Border>("ReadOnlyStrip") ?? throw new InvalidOperationException("no ReadOnlyStrip");
                var button = pane.FindControl<Button>("OpenInRexButton") ?? throw new InvalidOperationException("no OpenInRexButton");
                var text = pane.FindControl<TextBlock>("ReadOnlyText") ?? throw new InvalidOperationException("no ReadOnlyText");
                var attached = strip.IsVisible;

                f.View.ReadOnlyPreview(readOnly: true);
                Settle(window);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                Assert.Equal((false, true, true, "Open in Rex"), (attached, strip.IsVisible, button.IsVisible, button.Content as string));
                Assert.Equal("Read-only preview. Sindri can't type into this Rex block.", text.Text);
                Assert.Equal(["blk_1"], asked);

                // #5452: ReadOnlyStrip sits in its own row above Pane so it never covers the top rows of a Rex preview, and the footer drops typing hints.
                var screen = pane.FindControl<TerminalPaneControl>("Pane") ?? throw new InvalidOperationException("no Pane");
                var stripBottom = strip.TranslatePoint(new Point(0, strip.Bounds.Height), pane)!.Value.Y;
                var screenTop = screen.TranslatePoint(new Point(0, 0), pane)!.Value.Y;
                Assert.True(screenTop >= stripBottom, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Pane top {screenTop} overlaps ReadOnlyStrip bottom {stripBottom}"));
                Assert.Equal("Esc close · n new", f.View.FooterText);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    // The headless platform has no window manager, so window activation/deactivation fires through the platform callback.
    private static void RaiseWindow(Window window, string callback)
    {
        var impl = window.PlatformImpl ?? throw new InvalidOperationException("no PlatformImpl");
        var prop = impl.GetType().GetProperty(callback, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("no platform callback " + callback);
        var action = prop.GetValue(impl) as Action ?? throw new InvalidOperationException("platform callback is null: " + callback);
        action();
    }

    // #5452: Window.Activated, Window.Deactivated, Window.WindowState and initial Window.IsActive on attach drive Attention directly.
    [Fact]
    public async Task Window_deactivation_minimization_and_attaching_inactive_drive_attention()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane(), TerminalOpenIntent.Type);
            var host = new Border();
            var window = new Window { Content = host, Width = 900, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                RaiseWindow(window, "Deactivated");
                Settle(window);
                Assert.False(window.IsActive);

                var pane = new EmbeddedTerminalPane { DataContext = f.View };
                TerminalAttention Step(Action action)
                {
                    action();
                    Settle(window);
                    return pane.Attention;
                }

                var attachedInactive = Step(() => host.Child = pane);
                var activated = Step(() => RaiseWindow(window, "Activated"));
                var minimized = Step(() => window.WindowState = WindowState.Minimized);
                var restored = Step(() => window.WindowState = WindowState.Normal);
                var deactivated = Step(() => RaiseWindow(window, "Deactivated"));
                Assert.Equal(
                    (TerminalAttention.Visible, TerminalAttention.Focused, TerminalAttention.Hidden, TerminalAttention.Focused, TerminalAttention.Visible),
                    (attachedInactive, activated, minimized, restored, deactivated));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_terminal_view_hosts_the_embedded_pane_with_its_card_and_passes_its_attention_on()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(() =>
        {
            var f = new TerminalFixture();
            f.View.Open(TerminalFixture.Warp(), TerminalOpenIntent.Look);   // a can't-attach card
            var view = new TerminalView { DataContext = f.View };
            var seen = new List<TerminalAttention>();
            view.PaneAttentionChanged += (_, e) => seen.Add(e.Attention);
            var window = new Window { Content = view, Width = 1440, Height = 900 };
            try
            {
                window.Show();
                Settle(window);
                var pane = view.GetVisualDescendants().OfType<EmbeddedTerminalPane>().Single();
                var card = pane.FindControl<Border>("Card") ?? throw new InvalidOperationException("no Card");
                var title = pane.FindControl<TextBlock>("CardTitle") ?? throw new InvalidOperationException("no CardTitle");

                Assert.Same(pane.PaneDrawing, view.PaneDrawing);
                Assert.Equal((true, "Can't attach"), (card.IsVisible, title.Text));
                Assert.Equal((TerminalAttention.Visible, TerminalAttention.Visible), (pane.Attention, seen[^1]));
                Assert.DoesNotContain(pane.GetVisualDescendants().OfType<Control>(), static c => c.Name is { } name && _chrome.Contains(name, StringComparer.Ordinal));   // no chrome inside the pane
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Pointer_wheel_accumulates_trackpad_deltas_and_ignores_horizontal_swipes_and_cards()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(async () =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var scrolled = new List<int>();
            pane.WheelScrolled += (_, e) => scrolled.Add(e.Lines);
            var window = new Window { Content = pane, Width = 900, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                var center = new Point(450, 300);

                window.MouseWheel(center, new Vector(0, 0.2));
                Assert.Empty(scrolled);
                window.MouseWheel(center, new Vector(0, 0.2));
                window.MouseWheel(center, new Vector(0, -1.0));
                window.MouseWheel(center, new Vector(1.0, 0));
                for (var i = 0; i < 200 && scrolled.Count < 2; i++)
                {
                    await Task.Delay(10, TestContext.Current.CancellationToken);
                }

                f.View.Open(TerminalFixture.Warp(), TerminalOpenIntent.Look);
                Settle(window);
                window.MouseWheel(center, new Vector(0, 1.0));

                Assert.Equal([1, -3], scrolled);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    // A trackpad flick is many ticks within a few milliseconds: one message for each floods the socket and the picture trails the finger (#5742).
    [Fact]
    public async Task A_flick_of_wheel_ticks_goes_out_in_fewer_scrolls_and_loses_no_line()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(async () =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var scrolled = new List<int>();
            pane.WheelScrolled += (_, e) => scrolled.Add(e.Lines);
            var window = new Window { Content = pane, Width = 900, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                for (var i = 0; i < 20; i++)
                {
                    window.MouseWheel(new Point(450, 300), new Vector(0, 1.0));
                }

                var atOnce = scrolled.Count;
                for (var i = 0; i < 200 && scrolled.Sum() < 60; i++)
                {
                    await Task.Delay(10, TestContext.Current.CancellationToken);
                }

                Assert.True(atOnce >= 1, "the first tick waited");
                Assert.Equal(60, scrolled.Sum());
                Assert.True(scrolled.Count < 20, "every tick went out on its own");
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Wheel_lines_that_wait_do_not_reach_the_session_the_pane_switched_to()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(async () =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var scrolled = new List<int>();
            pane.WheelScrolled += (_, e) => scrolled.Add(e.Lines);
            var window = new Window { Content = pane, Width = 900, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                for (var i = 0; i < 5; i++)
                {
                    window.MouseWheel(new Point(450, 300), new Vector(0, 1.0));
                }

                _ = f.Attached(TerminalFixture.Listed());
                var before = scrolled.Count;
                await Task.Delay(100, TestContext.Current.CancellationToken);

                Assert.True(before >= 1);
                Assert.Equal(before, scrolled.Count);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    // why: the line must not lie over the screen: a question the agent asks at the top would be hidden until Done takes the path away (issue 6817)
    [Fact]
    public async Task The_line_with_a_held_path_has_its_own_row_and_the_terminal_gets_shorter()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(EmbeddedTerminalPaneTests).Assembly).Dispatch(async () =>
        {
            var f = new TerminalFixture().Attached(TerminalFixture.Lane());
            var pane = new EmbeddedTerminalPane { DataContext = f.View };
            var window = new Window { Content = pane, Width = 520, Height = 600 };
            try
            {
                window.Show();
                Settle(window);
                var screen = pane.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
                var whole = screen.Bounds.Height;
                f.View.Uploads = new TerminalUploads(
                    static (_, _, _) => Task.FromResult(new TerminalAttached("/kept/att_1.png", Held: true, Refusal: null)),
                    static (_, _) => Task.FromResult(TerminalKeyFate.Sent));

                await f.View.Attach([new TerminalFile("a.png", 1, static _ => Task.FromResult(new byte[] { 1 }))], TestContext.Current.CancellationToken);
                Settle(window);

                var line = pane.GetVisualDescendants().OfType<Border>().Single(static b => string.Equals(b.Name, "HeldStrip", StringComparison.Ordinal));
                var lineBottom = line.TranslatePoint(new Point(0, line.Bounds.Height), pane)!.Value.Y;
                var screenTop = screen.TranslatePoint(new Point(0, 0), pane)!.Value.Y;
                Assert.True(screenTop >= lineBottom, "the line lies over the screen");
                Assert.True(screen.Bounds.Height < whole, "the screen kept its height");

                f.View.ForgetHeld();
                Settle(window);

                Assert.Equal(whole, screen.Bounds.Height);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }
}
