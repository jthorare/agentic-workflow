using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Agents.Page;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>The Agents page draws the terminal view after Enter, takes it away on Esc, clears stale frames on switch, guards async paste and wires attention (agents spec §15.3, #5449, #5460, #5452).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsPageTerminalViewTests
{
    private const string ReadyJson = "{\"t\":\"ready\",\"v\":1,\"host\":{\"socket\":\"s\",\"session\":\"x\",\"pane\":\"%3\"}}";
    private const string FrameAJson = "{\"t\":\"frame\",\"seq\":1,\"rows\":[\"SECRET FROM SESSION A\"],\"cursor\":{\"x\":0,\"y\":0},\"w\":40,\"h\":1,\"alt\":0,\"inMode\":0,\"dead\":0}";
    private const string FrameBJson = "{\"t\":\"frame\",\"seq\":1,\"rows\":[\"SCREEN OF SESSION B\"],\"cursor\":{\"x\":0,\"y\":0},\"w\":40,\"h\":1,\"alt\":0,\"inMode\":0,\"dead\":0}";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task Until(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
            Settle(window);
        }

        Assert.True(condition());
    }

    // Two attachable tmux sessions plus a Warp session without a pane, wired to a live FakeTerminalConnector.
    private static async Task<(AgentsPageViewModel Page, FakeTerminalConnector Socket)> ConnectedPage(params string[] script)
    {
        var f = new AgentsPageFixture();
        var list = AgentsPageFixture.Edited(obj =>
        {
            var sessions = obj["sessions"]!.AsArray();
            var second = AgentsPageFixture.Row(obj, "claude-code/").DeepClone().AsObject();
            second["ref"] = "claude-code/second";
            second["id"] = "second";
            second["title"] = "Second tmux pane";
            second["host"]!["pane"] = "%4";
            sessions.Add(second);
        });
        f.Serve(list);
        var socket = new FakeTerminalConnector { Script = script, StaysOpen = true };
        var page = new AgentsPageViewModel(f.Server, f.Clipboard, f.Clock, f.Catalog, connector: socket);
        page.SetShown(shown: true);
        await page.Refresh(AgentsPageFixture.Url, Token);
        return (page, socket);
    }

    private static Task<bool> RunInWindow(AgentsPageViewModel page, Func<Window, Task> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AgentsPageTerminalViewTests).Assembly).Dispatch(async () =>
        {
            var window = new Window { Content = new AgentsPage { DataContext = page }, Width = 1440, Height = 900 };
            try
            {
                window.Show();
                Settle(window);
                await body(window);
            }
            finally
            {
                page.CloseTerminal();
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    [Fact]
    public async Task Enter_puts_a_terminal_view_with_its_pane_in_the_page_and_Esc_takes_it_away()
    {
        var page = await new AgentsPageFixture().Shown(Token);
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(AgentsPageTerminalViewTests).Assembly).Dispatch(() =>
        {
            var window = new Window { Content = new AgentsPage { DataContext = page }, Width = 1440, Height = 900 };
            try
            {
                window.Show();
                Settle(window);
                var before = window.GetVisualDescendants().OfType<TerminalView>().Single().IsEffectivelyVisible;

                _ = page.Press("J");
                _ = page.Press("Enter");
                Settle(window);
                var view = window.GetVisualDescendants().OfType<TerminalView>().Single();
                var hasPane = view.GetVisualDescendants().OfType<Control>().Any(c => string.Equals(c.Name, "Pane", StringComparison.Ordinal));
                var open = view.IsEffectivelyVisible;

                _ = page.Press("Esc");
                Settle(window);

                Assert.False(before);
                Assert.True(open);
                Assert.True(hasPane);
                Assert.False(view.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
    }

    // #5460: switching to a no-pane or uncached session clears the drawn grid, and switching back restores the cached screen dimmed.
    [Fact]
    public async Task Switching_to_a_session_with_no_pane_clears_the_previous_screen_and_switching_back_restores_cached()
    {
        var (page, socket) = await ConnectedPage(ReadyJson, FrameAJson);
        _ = await RunInWindow(page, async window =>
        {
            var drawn = page.DrawFrame ?? throw new InvalidOperationException("AgentsPage did not wire DrawFrame");
            TerminalGrid? lastGrid = null;
            page.DrawFrame = grid =>
            {
                lastGrid = grid;
                drawn(grid);
            };
            var rows = page.Groups.SelectMany(g => g.Rows).ToList();
            var tmuxRows = rows.Where(r => r.Row.Host.Pane is { Length: > 0 }).ToList();
            var warpRow = rows.First(r => r.Row.Host.Pane is not { Length: > 0 });

            Assert.True(page.OpenTerminalByKey(tmuxRows[0].Ref));
            Settle(window);
            await Until(window, () => lastGrid is { } g && g.RowText(0).Contains("SECRET FROM SESSION A", StringComparison.Ordinal));

            Assert.True(page.Select(warpRow.Ref));
            Settle(window);
            Assert.Equal(TerminalState.CantAttach, page.Terminal.State);
            Assert.Null(lastGrid);

            socket.Script = [ReadyJson];
            Assert.True(page.Select(tmuxRows[0].Ref));
            Settle(window);
            Assert.True(page.Terminal.IsDimmed);
            Assert.Contains("SECRET FROM SESSION A", lastGrid!.RowText(0), StringComparison.Ordinal);

            Assert.True(page.Select(tmuxRows[1].Ref));
            Settle(window);
            Assert.Null(lastGrid);
        });
    }

    // #5449: pasting on session A and switching to session B before clipboard read finishes sends nothing to session B.
    [Fact]
    public async Task Switching_rows_before_clipboard_read_completes_never_pastes_into_the_new_session()
    {
        var (page, socket) = await ConnectedPage(ReadyJson, FrameBJson);
        _ = await RunInWindow(page, async window =>
        {
            var staleClipboard = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reads = 0;
            var terminalView = window.GetVisualDescendants().OfType<TerminalView>().Single();
            terminalView.ReadClipboard = () => ++reads == 1 ? staleClipboard.Task : Task.FromResult<string?>("valid-second-session-payload");
            var tmuxRows = page.Groups.SelectMany(g => g.Rows).Where(r => r.Row.Host.Pane is { Length: > 0 }).ToList();
            Assert.True(tmuxRows.Count >= 2);

            Assert.True(page.OpenTerminalByKey(tmuxRows[0].Ref));
            await Until(window, () => page.Terminal.State == TerminalState.Attached);
            _ = terminalView.Focus();
            Settle(window);

            window.KeyPress(Key.V, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.V, keySymbol: null);
            Assert.Equal(1, reads);
            Assert.True(page.Select(tmuxRows[1].Ref));
            await Until(window, () => socket.Connected.Count == 2 && page.Terminal.State == TerminalState.Attached);

            staleClipboard.SetResult("wrong-session-payload");
            Settle(window);
            page.Terminal.ClickPane();
            _ = terminalView.Focus();
            Settle(window);
            window.KeyPress(Key.V, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.V, keySymbol: null);
            await Until(window, () => socket.Sent.Contains(TerminalSocketMessages.Paste("valid-second-session-payload"), StringComparer.Ordinal));
            Assert.Equal(2, reads);
            Assert.DoesNotContain(socket.Sent, static m => m.Contains("wrong-session-payload", StringComparison.Ordinal));
        });
    }

    // #5452: page-level wiring from AgentsPage -> EmbeddedTerminalPane.AttentionChanged -> FakeTerminalConnector, including Prime on switch.
    [Fact]
    public async Task AgentsPage_wires_pane_attention_to_the_socket_and_primes_a_switched_socket()
    {
        var (page, socket) = await ConnectedPage(ReadyJson);
        _ = await RunInWindow(page, async window =>
        {
            var tmuxRows = page.Groups.SelectMany(g => g.Rows).Where(r => r.Row.Host.Pane is { Length: > 0 }).ToList();
            Assert.True(tmuxRows.Count >= 2);

            page.OpenTerminal(tmuxRows[0], TerminalOpenIntent.Look);
            await Until(window, () => socket.Sent.Contains(TerminalSocketMessages.Attention(TerminalAttention.Visible), StringComparer.Ordinal));

            page.Terminal.ClickPane();
            Settle(window);
            await Until(window, () => socket.Sent.Contains(TerminalSocketMessages.Attention(TerminalAttention.Focused), StringComparer.Ordinal));

            var countBeforeSwitch = socket.Sent.Count;
            Assert.True(page.Select(tmuxRows[1].Ref));
            Settle(window);
            await Until(window, () => socket.Connected.Count == 2 && socket.Sent.Skip(countBeforeSwitch).Contains(TerminalSocketMessages.Attention(TerminalAttention.Visible), StringComparer.Ordinal));
        });
    }
}
