using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>
/// The chrome-free pane (boards spec PR 4): it reports its attention as it shows, takes the keys, hides and shows again; it draws the read-only strip with Open in Rex;
/// and the terminal view hosts it, so the view's pane, card and banner are the embedded pane's.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class EmbeddedTerminalPaneTests
{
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
                window.Show();
                Settle(window);
                var shown = pane.Attention;
                f.View.ClickPane();
                Settle(window);
                var typing = pane.Attention;
                host.IsVisible = false;
                Settle(window);
                var hidden = pane.Attention;
                host.IsVisible = true;
                Settle(window);
                var back = pane.Attention;
                f.View.ClickList();
                Settle(window);

                Assert.Equal(TerminalAttention.Hidden, before);   // not in a window yet
                Assert.Equal(
                    (TerminalAttention.Visible, TerminalAttention.Focused, TerminalAttention.Hidden, TerminalAttention.Focused),
                    (shown, typing, hidden, back));
                Assert.Equal(TerminalAttention.Visible, seen[^1]);
                Assert.DoesNotContain(seen.Zip(seen.Skip(1)), static pair => pair.First == pair.Second);   // only a change is reported
                Assert.Equal(TerminalAttention.Visible, pane.Attention);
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
                Assert.Empty(pane.GetVisualDescendants().OfType<Control>().Where(static c => c.Name is "HeaderName" or "Footer" or "ListFrame"));   // no chrome inside the pane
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
