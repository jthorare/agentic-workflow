using Avalonia.Input;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>
/// Live Wall keybinds, non-collision, pinned slots, responsive 2x4 Grid/Columns persistence, and rollback flag (boards spec PR 12, TP-32):
/// proves `G L`, `Cmd+1..9` + `BringIntoView()`, `Cmd+Shift+[/]` / `Ctrl+Alt+PageUp/Down`, `Cmd+Shift+Enter` + unzoom focus return,
/// `Cmd+Shift+L` / `F6` PTY escape, zero collision with `G U`, `Cmd+Opt+Left/Right` (`RegionStep`), or `Cmd+Shift+Z`, and pinned slots never reorder live.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LiveWallKeybindNonCollisionAndSlotTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(5, Token);
        }

        return shell;
    }

    private static SessionRowView Session(string provider, string id, string state = "running", string? title = null, string? pane = "%1", string? rexBlock = null) =>
        new(
            $"{provider}/{id}",
            provider,
            provider,
            id,
            IdKnown: true,
            state,
            Asking: null,
            StateSource: "hook",
            Estimated: false,
            Repo: "agentic-workflow",
            Worktree: null,
            new SessionHostView(pane is not null ? "tmux" : "rex", pane is not null ? "tmux" : "Rex", pane is not null ? "sindri" : null, 1, Terminal: null, pane is not null ? id : null, pane, Socket: null, rexBlock),
            Lane: null,
            LaunchId: null,
            StartedAt: A.Noon,
            Since: A.Noon,
            new SessionFocusView("none", Possible: false, Why: null),
            Title: title ?? $"Task {id}",
            Pid: 1000);

    [Fact]
    public Task G_L_opens_Work_Wall_while_G_U_stays_Setup_and_rollback_hides_Wall() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        _ = shell.PressKey("G");
        var wallTaken = shell.PressKey("L");
        var onWall = (shell.CurrentPage, shell.Board.IsWall, shell.IsWallShown, shell.IsFixedPage);

        _ = shell.PressKey("G");
        var setupTaken = shell.PressKey("U");

        Assert.Equal((true, (PageId.Work, true, true, true), true, PageId.Settings), (wallTaken, onWall, setupTaken, shell.CurrentPage));

        await new Preferences(_store).Update(p => p with { WallViewEnabled = false, WorkLayout = UiPreferences.WallLayout });
        var rolledBack = await Shell();
        _ = rolledBack.PressKey("G");
        var blocked = rolledBack.PressKey("L");

        Assert.Equal((false, false, false, true), (blocked, rolledBack.Board.IsWallEnabled, rolledBack.Board.IsWall, rolledBack.Board.IsList));
    }, Token);

    [Fact]
    public void Wall_chords_do_not_collide_with_RegionStep_or_Redo_on_macOS_and_Linux()
    {
        Assert.Equal(WallKeyKind.StepPrev, WallKeyRouter.Route("Cmd+Shift+OemOpenBrackets", isMac: true).Kind);
        Assert.Equal(WallKeyKind.StepNext, WallKeyRouter.Route("Cmd+Shift+OemCloseBrackets", isMac: true).Kind);
        Assert.Equal(WallKeyKind.ToggleZoom, WallKeyRouter.Route("Cmd+Shift+Enter", isMac: true).Kind);
        Assert.Equal(WallKeyKind.EscapePaneFocus, WallKeyRouter.Route("Cmd+Shift+L", isMac: true).Kind);
        Assert.Equal(WallKeyKind.EscapePaneFocus, WallKeyRouter.Route("F6", isMac: true).Kind);
        Assert.Equal(WallKeyKind.EscapePaneFocus, WallKeyRouter.Route("Shift+F6", isMac: true).Kind);
        Assert.Equal((WallKeyKind.JumpSlot, 4), (WallKeyRouter.Route("Cmd+D4", isMac: true).Kind, WallKeyRouter.Route("Cmd+D4", isMac: true).Slot));

        Assert.Equal(WallKeyKind.StepPrev, WallKeyRouter.Route("Ctrl+Alt+PageUp", isMac: false).Kind);
        Assert.Equal(WallKeyKind.StepNext, WallKeyRouter.Route("Ctrl+Alt+PageDown", isMac: false).Kind);
        Assert.Equal(WallKeyKind.ToggleZoom, WallKeyRouter.Route("Ctrl+Shift+Enter", isMac: false).Kind);
        Assert.Equal(WallKeyKind.EscapePaneFocus, WallKeyRouter.Route("Ctrl+Shift+L", isMac: false).Kind);
        Assert.Equal((WallKeyKind.JumpSlot, 7), (WallKeyRouter.Route("Ctrl+D7", isMac: false).Kind, WallKeyRouter.Route("Ctrl+D7", isMac: false).Slot));

        // Non-collision guarantees:
        Assert.Equal(WallKeyKind.None, WallKeyRouter.Route("Cmd+Alt+Left", isMac: true).Kind);
        Assert.Equal(WallKeyKind.None, WallKeyRouter.Route("Cmd+Alt+Right", isMac: true).Kind);
        Assert.Equal(WallKeyKind.None, WallKeyRouter.Route("Cmd+Shift+Z", isMac: true).Kind);
        Assert.Equal(WallKeyKind.None, WallKeyRouter.Route("Ctrl+Shift+Z", isMac: false).Kind);
        Assert.Equal(1, ShellWindow.RegionStep(Key.Right, KeyModifiers.Meta | KeyModifiers.Alt, macOS: true));
        Assert.Equal(-1, ShellWindow.RegionStep(Key.Left, KeyModifiers.Meta | KeyModifiers.Alt, macOS: true));
    }

    [Fact]
    public void Backtick_chords_route_to_next_and_prev_pane_per_platform()
    {
        Assert.Equal(WallKeyKind.StepNext, WallKeyRouter.Route("Cmd+OemTilde", isMac: true).Kind);
        Assert.Equal(WallKeyKind.StepPrev, WallKeyRouter.Route("Cmd+Shift+OemTilde", isMac: true).Kind);
        Assert.Equal(WallKeyKind.StepNext, WallKeyRouter.Route("Ctrl+OemTilde", isMac: false).Kind);
        Assert.Equal(WallKeyKind.StepPrev, WallKeyRouter.Route("Ctrl+Shift+OemTilde", isMac: false).Kind);
        Assert.Equal(WallKeyKind.None, WallKeyRouter.Route("Ctrl+OemTilde", isMac: true).Kind);
        Assert.Equal(WallKeyKind.None, WallKeyRouter.Route("Cmd+OemTilde", isMac: false).Kind);
        Assert.Equal("Cmd+Shift+OemTilde", Ui.Views.Agents.TerminalKeyNames.From(Key.OemTilde, KeyModifiers.Meta | KeyModifiers.Shift));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cmd_backtick_cycles_panes_forward_and_back_and_wraps_also_while_zoomed(bool zoomed)
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        wall.SyncSessions([Session("claude-code", "s1"), Session("antigravity", "s2"), Session("codex", "s3")], _url);
        Assert.True(wall.HandleChord("Cmd+D1"));
        if (zoomed)
        {
            Assert.True(wall.HandleChord("Cmd+Shift+Enter"));
        }

        Assert.True(wall.HandleChord("Cmd+OemTilde"));
        Assert.Equal("antigravity/s2", wall.ActivePane?.SessionRef);
        Assert.Equal(zoomed ? "antigravity/s2" : null, wall.ZoomedPane?.SessionRef);

        Assert.True(wall.HandleChord("Cmd+Shift+OemTilde"));
        Assert.True(wall.HandleChord("Cmd+Shift+OemTilde"));
        Assert.Equal("codex/s3", wall.ActivePane?.SessionRef);
        Assert.Equal(zoomed ? "codex/s3" : null, wall.ZoomedPane?.SessionRef);
        Assert.Equal(zoomed, wall.IsZoomed);
    }

    [Fact]
    public void Grid_rows_split_the_viewport_height_and_scroll_only_below_the_minimum_pane_height()
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        wall.SyncSessions([Session("claude-code", "s1"), Session("antigravity", "s2"), Session("codex", "s3"), Session("claude-code", "s4"), Session("codex", "s5")], _url);
        wall.UpdateViewportWidth(800);   // 2 columns, 5 panes: 3 rows

        wall.UpdateViewportHeight(1200);
        Assert.Equal(400, wall.PaneHeight);

        wall.UpdateViewportHeight(2400);   // an ultrawide, tall window: the rows grow, no dead space under them
        Assert.Equal(800, wall.PaneHeight);

        wall.UpdateViewportHeight(500);   // too short for 3 rows at the floor: the floor holds and the grid scrolls
        Assert.Equal(LiveWallViewModel.MinPaneHeight, wall.PaneHeight);

        wall.UpdateViewportWidth(1728);   // 4 columns: 2 rows
        wall.UpdateViewportHeight(1000);
        Assert.Equal(500, wall.PaneHeight);
    }

    [Fact]
    public void Jump_to_it_on_a_wall_pane_asks_Rex_for_the_session()
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        wall.SyncSessions([Session("claude-code", "s1")], _url);

        wall.Panes[0].Terminal.Press(Aw.Sindri.Ui.ViewModels.Agents.TerminalCardButton.Jump);

        Assert.Contains("focus-session claude-code/s1", _server.BoardCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public void Grid_button_label_shows_the_real_columns_and_rows()
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        wall.SyncSessions([Session("claude-code", "s1"), Session("antigravity", "s2"), Session("codex", "s3"), Session("claude-code", "s4"), Session("codex", "s5"), Session("codex", "s6"), Session("codex", "s7")], _url);
        var seen = new List<string?>();
        wall.PropertyChanged += (_, e) => seen.Add(e.PropertyName);

        wall.UpdateViewportWidth(800);
        Assert.Equal(("Grid (2x4)", "Grid (2x4) layout"), (wall.GridLabel, wall.GridLayoutName));

        wall.UpdateViewportWidth(1728);
        Assert.Equal("Grid (4x2)", wall.GridLabel);
        Assert.Contains(nameof(LiveWallViewModel.GridLabel), seen, StringComparer.Ordinal);

        wall.FilterText = "s1";
        Assert.Equal("Grid (4x1)", wall.GridLabel);
    }

    [Fact]
    public void Pinned_slots_sort_waiting_first_on_load_only_and_never_reorder_live_while_typing()
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        wall.SyncSessions([Session("claude-code", "a", "running"), Session("antigravity", "b", "asking"), Session("codex", "c", "running")], _url);

        // Initial load puts waiting session "b" in slot #1.
        Assert.Equal(["antigravity/b", "claude-code/a", "codex/c"], wall.Panes.Select(static p => p.SessionRef), StringComparer.Ordinal);
        Assert.Equal([1, 2, 3], wall.Panes.Select(static p => p.SlotNumber));

        // Session "c" turns waiting live: pinned slots MUST NOT reorder while typing.
        wall.SyncSessions([Session("claude-code", "a", "running"), Session("antigravity", "b", "running"), Session("codex", "c", "asking")], _url);
        Assert.Equal(["antigravity/b", "claude-code/a", "codex/c"], wall.Panes.Select(static p => p.SessionRef), StringComparer.Ordinal);

        // Explicit Sort now re-pins waiting session "c" to slot #1.
        wall.SortNow();
        Assert.Equal("codex/c", wall.Panes[0].SessionRef);
        Assert.Equal(1, wall.Panes[0].SlotNumber);
    }

    [Fact]
    public void Slot_jump_fires_BringIntoView_and_zoom_unzoom_restores_focus_and_escape_leaves_PTY()
    {
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        wall.SyncSessions([Session("claude-code", "s1"), Session("antigravity", "s2"), Session("codex", "s3")], _url);

        WallPaneCardViewModel? scrolled = null;
        WallPaneCardViewModel? restored = null;
        var escaped = 0;
        wall.BringIntoViewRequested += (_, e) => scrolled = e.Pane;
        wall.RestoreFocusRequested += (_, e) => restored = e.Pane;
        wall.EscapeFocusRequested += (_, _) => escaped++;

        Assert.True(wall.HandleChord("Cmd+D3"));
        Assert.Equal("codex/s3", scrolled?.SessionRef);
        Assert.Equal("codex/s3", wall.ActivePane?.SessionRef);

        Assert.True(wall.HandleChord("Cmd+Shift+Enter"));
        Assert.True(wall.IsZoomed);
        Assert.Equal("codex/s3", wall.ZoomedPane?.SessionRef);

        Assert.True(wall.HandleChord("Cmd+Shift+Enter"));
        Assert.False(wall.IsZoomed);
        Assert.Equal("codex/s3", restored?.SessionRef);

        wall.ActivePane!.Terminal.ClickPane();
        Assert.True(wall.HandleChord("Cmd+Shift+L"));
        Assert.Equal(1, escaped);
        Assert.Equal(TerminalSide.List, wall.ActivePane.Terminal.Side);
    }

    [Fact]
    public async Task Grid_2x4_and_Columns_layout_mode_persists_and_adapts_columns_to_viewport_width()
    {
        var prefs = new Preferences(_store);
        using var wall = new LiveWallViewModel(_server, new WallLayoutStore(prefs), new FakeTimeProvider(A.Noon), isMac: true);
        await wall.Restore(Token);
        Assert.True(wall.IsGridMode);

        wall.UpdateViewportWidth(1728);
        Assert.Equal(4, wall.GridColumns);
        wall.UpdateViewportWidth(1200);
        Assert.Equal(3, wall.GridColumns);
        wall.UpdateViewportWidth(800);
        Assert.Equal(2, wall.GridColumns);

        wall.SetLayoutMode(grid: false);
        await prefs.Flush();

        using var reloaded = new LiveWallViewModel(_server, new WallLayoutStore(new Preferences(_store)), new FakeTimeProvider(A.Noon), isMac: true);
        await reloaded.Restore(Token);
        Assert.True(reloaded.IsColumnsMode);
        Assert.Equal(UiPreferences.WallModeColumns, (await new Preferences(_store).Load(Token)).WallDisplayMode);
    }
}
