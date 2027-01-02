using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Mate;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Mate;

namespace Aw.Sindri.Ui.Tests.Mate;

/// <summary>The Mate drawer header shows the running Mate's agent and model and switches it through POST /sindri/mate/switch (issue 5696).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class MateDrawerModelPickerTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly MateStatusView _claude = new("running", "snd-mate", 4242, "sindri-launch", "tmux attach", Provider: "claude-code");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_wide_rex_row_can_scroll_to_its_last_column_in_the_drawer()
    {
        var line = new string('a', 119) + "Z";
        var frame = $$$"""{"t":"frame","seq":1,"rows":["{{{line}}}"],"cursor":{"x":0,"y":0},"w":60,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";
        var connector = new FakeTerminalConnector { Script = ["""{"t":"ready","v":1}""", frame], StaysOpen = true };
        return OnDrawer(_claude with { Provider = "antigravity", RexBlock = "block:mate" }, async (window, _, view) =>
        {
            Assert.Equal("antigravity", Shown(PickerOf(view)));
            var scroll = Named<ScrollViewer>(view, "MateColumns");
            var pane = Named<TerminalPaneControl>(view, "Pane");
            await Until(window, () => scroll.Extent.Width > scroll.Viewport.Width);
            Assert.Equal(560, Named<Border>(view, "MateCard").Bounds.Width);
            Assert.True(pane.Bounds.Width >= line.Length * pane.CellSize.Width);
            scroll.Offset = new Vector(scroll.Extent.Width - scroll.Viewport.Width, 0);
            Settle(window);
            Assert.True(scroll.Offset.X > 0);
        }, connector);
    }

    [Theory]
    [InlineData(null, "claude-code")]
    [InlineData("opus", "claude-code · opus")]
    public Task The_header_shows_the_running_mates_agent_and_model_with_room_beside_actions(string? model, string text) =>
        OnDrawer(_claude with { Model = model, RexBlock = "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0" }, (_, _, view) =>
        {
            var card = Named<Border>(view, "MateCard");
            var button = PickerOf(view);

            Assert.Equal((true, true, text), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled, Shown(button)));
            Assert.All<Control>([button, Named<Button>(view, "MateOpenInRex"), Named<Button>(view, "MateRestart"), Named<Button>(view, "MateClose")], c =>
            {
                Assert.True(c.IsEffectivelyVisible && c.Bounds.Width > 40, string.Create(CultureInfo.InvariantCulture, $"{c.Name} is {c.Bounds.Width} wide"));
                Assert.InRange(c.TranslatePoint(new(c.Bounds.Width, 0), card)!.Value.X, 0, card.Bounds.Width);
            });
            return Task.CompletedTask;
        });

    [Fact]
    public Task A_stopped_mate_has_no_picker_and_starting_brings_it_up() =>
        OnDrawer(new MateStatusView("stopped", "snd-mate", ForwarderPort: null, "sindri-launch", Attach: null), async (window, drawer, view) =>
        {
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Name, "PickerButton", StringComparison.Ordinal));

            _server.RestartMateStatus = _claude with { Model = "opus" };
            await drawer.Start();
            Settle(window);

            var button = PickerOf(view);
            Assert.Equal((true, true, "claude-code · opus"), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled, Shown(button)));
        });

    [Fact]
    public Task Picking_another_agent_posts_mate_switch_reattaches_the_terminal_and_updates_the_header()
    {
        var connector = new FakeTerminalConnector { StaysOpen = true };
        return OnDrawer(_claude with { Model = "opus" }, async (window, _, view) =>
        {
            var answer = new TaskCompletionSource<Result<MateStatusView>>();
            _server.OnSwitchMate = _ => answer.Task;
            await Open(window, view);

            Row(view, "Codex").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);

            var sent = Assert.Single(_server.MateSwitches);
            Assert.Equal(new SwitchMateBody("codex"), sent);
            Assert.Equal("codex", Shown(PickerOf(view)));
            Assert.False(Named<Button>(view, "MateRestart").IsEnabled);

            answer.SetResult(new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux attach", Note: "Codex answers now, because you asked for it.", Provider: "codex", Model: "astra"));
            await Until(window, () => string.Equals(Shown(PickerOf(view)), "codex · astra", StringComparison.Ordinal));

            Assert.Equal("Codex answers now, because you asked for it.", Named<TextBlock>(view, "MateNote").Text);
            Assert.False(Named<TextBlock>(view, "MateSwitchError").IsEffectivelyVisible);
            Assert.Equal(2, connector.Opens.Count);
            Assert.Equal("codex", connector.Opens[1].Provider);
        }, connector);
    }

    [Fact]
    public Task A_queued_switch_shows_the_waiting_note_and_updates_once_the_new_agent_reports() =>
        OnDrawer(_claude with { Model = "opus" }, async (window, drawer, view) =>
        {
            const string waiting = "Codex goes on as the Mate when the running answer ends.";
            _server.OnSwitchMate = _ => Task.FromResult<Result<MateStatusView>>(_claude with { Model = "opus", Note = waiting });
            await Open(window, view);

            Row(view, "Codex").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(window, () => string.Equals(Named<TextBlock>(view, "MateNote").Text, waiting, StringComparison.Ordinal));

            Assert.Equal("codex", Shown(PickerOf(view)));

            _server.MateStatus = new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux attach", Note: "Codex answers now, because you asked for it.", Provider: "codex", Model: "astra");
            await drawer.Refresh();
            Settle(window);
            Assert.Equal("codex · astra", Shown(PickerOf(view)));
        });

    [Fact]
    public Task A_failed_queued_switch_reverts_the_picker_when_refresh_reports_the_old_agent_restored() =>
        OnDrawer(_claude with { Model = "opus" }, async (window, drawer, view) =>
        {
            const string waiting = "Codex goes on as the Mate when the running answer ends.";
            const string restored = "Codex could not start: tmux refused. Claude Code goes on.";
            _server.OnSwitchMate = _ => Task.FromResult<Result<MateStatusView>>(_claude with { Model = "opus", Note = waiting });
            await Open(window, view);

            Row(view, "Codex").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(window, () => string.Equals(Named<TextBlock>(view, "MateNote").Text, waiting, StringComparison.Ordinal));
            Assert.Equal("codex", Shown(PickerOf(view)));

            _server.MateStatus = _claude with { Model = "opus", Note = restored };
            await drawer.Refresh();
            Settle(window);
            Assert.Equal("claude-code · opus", Shown(PickerOf(view)));
            Assert.Equal(restored, Named<TextBlock>(view, "MateNote").Text);
        });

    [Fact]
    public Task A_refused_switch_puts_the_old_agent_back_keeps_the_terminal_and_says_why() =>
        OnDrawer(_claude with { Model = "opus" }, async (window, drawer, view) =>
        {
            const string refused = "Codex is out of usage, so the Mate stays as it is";
            _server.SwitchMateError = new Error("SND-WAKE-010", ErrorKind.Conflict, refused);
            await Open(window, view);

            Row(view, "Codex").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(window, () => Named<TextBlock>(view, "MateSwitchError").IsEffectivelyVisible);

            var error = Named<TextBlock>(view, "MateSwitchError");
            Assert.True(drawer.IsRunning);
            Assert.Equal("claude-code · opus", Shown(PickerOf(view)));
            Assert.Contains("error", error.Classes, StringComparer.Ordinal);
            Assert.Equal(refused, error.Text);
        });

    [Fact]
    public Task Keyboard_navigation_in_the_picker_does_not_leak_keys_into_the_terminal()
    {
        var connector = new FakeTerminalConnector { Script = ["""{"t":"ready","v":1}"""], StaysOpen = true };
        return OnDrawer(_claude, async (window, _, view) =>
        {
            var button = PickerOf(view);
            Assert.True(button.Focus(NavigationMethod.Tab));
            Key(window, PhysicalKey.Enter);
            await Until(window, () => HasKeys(view, "Claude Code (default)"));

            Key(window, PhysicalKey.Escape);
            await Until(window, () => button.IsFocused);
            Assert.False(button.Flyout!.IsOpen);
            Assert.Empty(_server.MateSwitches);

            Key(window, PhysicalKey.Enter);
            await Until(window, () => HasKeys(view, "Claude Code (default)"));
            Key(window, PhysicalKey.ArrowDown);
            Assert.True(HasKeys(view, "Haiku"));
            Key(window, PhysicalKey.Enter);
            await Until(window, () => button.IsFocused);

            Assert.Equal(new SwitchMateBody("claude-code", "haiku"), Assert.Single(_server.MateSwitches));
            Assert.Equal("claude-code · haiku", Shown(button));
            Assert.DoesNotContain(connector.Sent, static msg => msg.Contains("\"t\":\"key\"", StringComparison.Ordinal));
        }, connector);
    }

    [Fact]
    public Task Closing_while_a_switch_is_in_flight_does_not_cancel_the_switch() =>
        OnDrawer(_claude, async (window, drawer, _) =>
        {
            var gate = new TaskCompletionSource();
            _server.HoldBoardCall("mate switch", gate.Task);
            await drawer.Agent.Load(Token);

            var switching = drawer.Agent.Choose("codex", Token);
            drawer.Close();

            Assert.False(_server.LastSwitchMateToken.IsCancellationRequested);
            gate.SetResult();
            await switching;
            Settle(window);
            Assert.False(drawer.IsOpen);
            Assert.Equal("codex", _server.MateStatus.Provider);
        });

    [Fact]
    public Task Closing_hides_an_open_flyout_and_reopening_mid_switch_reattaches_after_a_refusal()
    {
        var connector = new FakeTerminalConnector { StaysOpen = true };
        return OnDrawer(_claude with { Model = "opus" }, async (window, drawer, view) =>
        {
            await Open(window, view);
            var button = PickerOf(view);
            Assert.True(button.Flyout!.IsOpen);

            var gate = new TaskCompletionSource<Result<MateStatusView>>();
            _server.OnSwitchMate = _ => gate.Task;
            var switching = drawer.Agent.Choose("codex", Token);
            drawer.Close();
            Settle(window);
            Assert.False(button.Flyout!.IsOpen);

            drawer.Open();
            gate.SetResult(new Error("SND-MATE-002", ErrorKind.Unavailable, "Codex could not start. Claude Code goes on."));
            await switching;
            await Until(window, () => connector.Opens.Count == 2 && Named<TextBlock>(view, "MateSwitchError").IsEffectivelyVisible);

            Assert.Equal("claude-code · opus", Shown(PickerOf(view)));
        }, connector);
    }

    private static Button PickerOf(Control view) => Named<Button>(view, "PickerButton");

    private static string? Shown(Button button) => Named<TextBlock>(button, "PickerText").Text;

    private static IEnumerable<T> InList<T>(Control view)
        where T : Control => ((Control)((Flyout)PickerOf(view).Flyout!).Content!).GetVisualDescendants().OfType<T>();

    private static SelectableTile Row(Control view, string name) => InList<SelectableTile>(view).Single(t => string.Equals(AutomationProperties.GetName(t), name, StringComparison.Ordinal));

    private static bool HasKeys(Control view, string name) => InList<SelectableTile>(view).Any(t => t.IsFocused && string.Equals(AutomationProperties.GetName(t), name, StringComparison.Ordinal));

    private static T Named<T>(Control root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static async Task Open(Window window, Control view)
    {
        var flyout = (Flyout)PickerOf(view).Flyout!;
        flyout.ShowAt(PickerOf(view));
        await Until(window, () =>
        {
            TopLevel.GetTopLevel((Control)flyout.Content!)?.UpdateLayout();
            return InList<SelectableTile>(view).ToList() is { Count: > 0 } tiles
                && tiles.TrueForAll(static t => t.GetVisualDescendants().OfType<TextBlock>().Any(static b => b.Text is { Length: > 0 }));
        });
    }

    private static void Key(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static async Task Until(Window window, Func<bool> done)
    {
        for (var tries = 0; tries < 100 && !done(); tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.True(done());
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnDrawer(MateStatusView status, Func<Window, MateDrawerViewModel, MateDrawer, Task> body, FakeTerminalConnector? connector = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateDrawerModelPickerTests).Assembly).Dispatch(async () =>
        {
            _server.MateStatus = status;
            var drawer = new MateDrawerViewModel(_server, static () => _url, connector);
            var view = new MateDrawer { DataContext = drawer };
            var window = new Window { Content = view, Width = 560, Height = 720 };
            try
            {
                window.Show();
                drawer.Open();
                await Until(window, () => !drawer.IsBusy);
                Settle(window);
                await body(window, drawer, view);
            }
            finally
            {
                drawer.Close();
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
