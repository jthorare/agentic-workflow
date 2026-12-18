using System.Collections.ObjectModel;
using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>
/// Work -&gt; Wall view model (boards spec PR 12, D9/D12):
/// - Dual layout modes: responsive `Grid (2x4)` (default: 2 cols narrow, 3x2 wide, 4x2 ultrawide) and `Columns` (horizontal full-height strip), persisted via <see cref="WallLayoutStore"/>.
/// - Up to <see cref="MaxLiveStreams"/> (12) simultaneous live terminal WebSockets across Rex and tmux panes.
/// - Pinned slots 1..9 (`Cmd+1..9` / `Ctrl+1..9`) NEVER reorder live while typing; `Waiting first` runs ONLY on initial load or explicit `SortNow()`.
/// - Collision-free prev/next pane stepping, zoom/unzoom with focus restoration, filter + filter-empty + Clear, and `Sync to Rex` (with partial-sync `SND-BOARD-006`).
/// </summary>
internal sealed partial class LiveWallViewModel : ObservableObject, IDisposable
{
    /// <summary>Maximum simultaneous live terminal WebSocket streams opened by the Wall (matches server cap).</summary>
    internal const int MaxLiveStreams = 12;

    private readonly ISindriApi _api;
    private readonly WallLayoutStore _layout;
    private readonly TimeProvider _clock;
    private readonly ITerminalConnector? _connector;
    private readonly bool _isMac;
    private readonly Func<string?> _activeBoardId;
    private Uri? _apiUrl;
    private bool _initialSorted;
    private string? _preZoomActiveRef;

    internal LiveWallViewModel(
        ISindriApi api,
        WallLayoutStore layout,
        TimeProvider clock,
        ITerminalConnector? connector = null,
        Func<string?>? activeBoardId = null,
        bool? isMac = null)
    {
        (_api, _layout, _clock, _connector) = (api, layout, clock, connector);
        _activeBoardId = activeBoardId ?? (() => null);
        _isMac = isMac ?? OperatingSystem.IsMacOS();
    }

    /// <summary>Raised when a slot jump or pane step asks the view to scroll the active pane into view (`BringIntoView()`).</summary>
    internal event EventHandler<WallPaneEventArgs>? BringIntoViewRequested;

    /// <summary>Raised when `Cmd+Shift+L` or `F6`/`Shift+F6` escapes terminal PTY focus to the header/toolbar.</summary>
    internal event EventHandler? EscapeFocusRequested;

    /// <summary>Raised when unzooming should restore focus to the previously active pane.</summary>
    internal event EventHandler<WallPaneEventArgs>? RestoreFocusRequested;

    /// <summary>All panes in their pinned slot order.</summary>
    public ObservableCollection<WallPaneCardViewModel> Panes { get; } = [];

    /// <summary>Panes currently visible under the active filter.</summary>
    public ObservableCollection<WallPaneCardViewModel> VisiblePanes { get; } = [];

    /// <summary>True when `WallViewEnabled` is on.</summary>
    public bool IsEnabled { get; private set => Set(ref field, value); } = true;

    /// <summary>True while Work -&gt; Wall is shown.</summary>
    public bool IsShown { get; private set => Set(ref field, value); }

    /// <summary>True when tiled `Grid (2x4)` layout mode is active (default).</summary>
    public bool IsGridMode { get; private set => Set(ref field, value); } = true;

    /// <summary>True when full-height horizontal `Columns` layout mode is active.</summary>
    public bool IsColumnsMode => !IsGridMode;

    /// <summary>Responsive column count for `Grid (2x4)` mode (1..4 based on viewport width).</summary>
    public int GridColumns { get; private set => Set(ref field, value); } = 4;

    /// <summary>True when Grid view should render (not zoomed, has visible panes, Grid mode).</summary>
    public bool ShowsGrid => !IsZoomed && IsGridMode && VisiblePanes.Count > 0;

    /// <summary>True when Columns view should render (not zoomed, has visible panes, Columns mode).</summary>
    public bool ShowsColumns => !IsZoomed && IsColumnsMode && VisiblePanes.Count > 0;

    /// <summary>Text filter over pane title, provider, repo, or ref.</summary>
    public string FilterText
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, next);
            RebuildVisible();
        }
    } = string.Empty;

    /// <summary>When true, shows only panes in the `asking` (waiting) state.</summary>
    public bool WaitingOnly
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            RebuildVisible();
        }
    }

    /// <summary>True when any filter is active.</summary>
    public bool HasFilter => FilterText.Length > 0 || WaitingOnly;

    /// <summary>True when there are no live panes at all.</summary>
    public bool ShowsEmpty => Panes.Count == 0;

    /// <summary>True when panes exist but the filter hides all of them (shows Clear button).</summary>
    public bool ShowsFilterEmpty => Panes.Count > 0 && VisiblePanes.Count == 0;

    /// <summary>Currently active pane.</summary>
    public WallPaneCardViewModel? ActivePane { get; private set => Set(ref field, value); }

    /// <summary>Currently zoomed pane, or null when not zoomed.</summary>
    public WallPaneCardViewModel? ZoomedPane { get; private set => Set(ref field, value); }

    /// <summary>True while a pane is zoomed full-bleed.</summary>
    public bool IsZoomed => ZoomedPane is not null;

    /// <summary>True when at least one pane can be synced to Rex (tmux-backed or Rex-bound); false disables `Sync to Rex`.</summary>
    public bool CanSyncToRex => Panes.Any(static p => p.IsTmuxBacked || p.CanOpenInRex);

    /// <summary>Tooltip for `Sync to Rex` (explains why disabled when 0 Rex/tmux panes).</summary>
    public string SyncToRexTip => CanSyncToRex
        ? "Build or update the horizontal Rex Wall session from live panes"
        : "No Rex-bound or tmux-backed panes are running to sync.";

    /// <summary>Status / partial-sync (`SND-BOARD-006`) notice from the last `Sync to Rex` run.</summary>
    public string SyncNotice { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when a sync notice/toast banner is visible.</summary>
    public bool HasSyncNotice => SyncNotice.Length > 0;

    /// <summary>Summary line in the toolbar ("8 panes · 8 live").</summary>
    public string SummaryText => string.Create(CultureInfo.InvariantCulture, $"{VisiblePanes.Count} {(VisiblePanes.Count == 1 ? "pane" : "panes")} · {Math.Min(Panes.Count(static p => p.CanStream && !p.IsGone), MaxLiveStreams)} live");

    /// <summary>Advances reconnect timers on every pane terminal (called once per second while Wall is visible).</summary>
    internal void TickTerminals()
    {
        foreach (var pane in Panes)
        {
            pane.Terminal.Tick();
        }
    }

    /// <summary>Loads persisted layout mode and rollback flag from <see cref="WallLayoutStore"/>.</summary>
    internal async Task Restore(CancellationToken cancellationToken)
    {
        var (enabled, mode) = await _layout.Load(cancellationToken).ConfigureAwait(true);
        IsEnabled = enabled;
        ApplyMode(string.Equals(mode, UiPreferences.WallModeColumns, StringComparison.Ordinal) ? UiPreferences.WallModeColumns : UiPreferences.WallModeGrid, persist: false);
    }

    /// <summary>Switches between `Grid (2x4)` and `Columns` mode and persists the pick.</summary>
    internal void SetLayoutMode(bool grid) =>
        ApplyMode(grid ? UiPreferences.WallModeGrid : UiPreferences.WallModeColumns, persist: true);

    /// <summary>Updates responsive column count from the view's viewport width.</summary>
    internal void UpdateViewportWidth(double width)
    {
        var cols = WallLayoutStore.GridColumnsForWidth(width);
        if (cols != GridColumns)
        {
            GridColumns = cols;
        }
    }

    /// <summary>Updates whether Work -&gt; Wall is shown; connects or disconnects live WebSockets.</summary>
    internal void SetShown(bool shown)
    {
        if (IsShown == shown)
        {
            return;
        }

        IsShown = shown;
        if (shown)
        {
            ConnectUpToCap();
        }
        else
        {
            DisconnectAll();
        }
    }

    /// <summary>Explicit `Sort now` button: puts Waiting (`asking`) panes first and re-pins slot numbers.</summary>
    internal void SortNow()
    {
        var ordered = Panes.OrderByDescending(static p => p.IsWaiting).ThenBy(static p => p.SlotNumber).ToList();
        Panes.Clear();
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].SlotNumber = i + 1;
            Panes.Add(ordered[i]);
        }

        _initialSorted = true;
        RebuildVisible();
    }

    /// <summary>Clears active text and waiting-only filters.</summary>
    internal void ClearFilters()
    {
        FilterText = string.Empty;
        WaitingOnly = false;
    }

    /// <summary>Triggers direct horizontal Rex Wall sync via `POST /sindri/boards/{board}/wall`.</summary>
    internal async Task<bool> SyncToRex(bool rebuild = false, CancellationToken cancellationToken = default)
    {
        if (!CanSyncToRex || _apiUrl is not { } url)
        {
            return false;
        }

        var board = _activeBoardId();
        if (string.IsNullOrWhiteSpace(board))
        {
            var list = await _api.ListBoards(url, cancellationToken).ConfigureAwait(true);
            if (!list.IsError && list.Value.Boards is { Count: > 0 } boards)
            {
                board = boards[0].Id;
            }
        }

        board ??= "default";
        var result = await _api.SyncRexWall(url, board, rebuild, cancellationToken).ConfigureAwait(true);
        if (result.IsError)
        {
            SyncNotice = $"Sync to Rex failed ({result.Error.Code}): {result.Error.Message}";
            OnChanged(nameof(HasSyncNotice));
            return false;
        }

        SyncNotice = FormatSyncResult(result.Value);
        OnChanged(nameof(HasSyncNotice));
        return true;
    }

    /// <inheritdoc/>
    public void Dispose() => DisconnectAll();

    private void ApplyMode(string mode, bool persist)
    {
        var grid = !string.Equals(mode, UiPreferences.WallModeColumns, StringComparison.Ordinal);
        IsGridMode = grid;
        Changed(nameof(IsColumnsMode), nameof(ShowsGrid), nameof(ShowsColumns));
        if (persist)
        {
            _ = _layout.SaveMode(mode);
        }
    }

    private void SetZoomed(WallPaneCardViewModel? pane)
    {
        foreach (var item in Panes)
        {
            item.IsZoomed = ReferenceEquals(item, pane);
        }

        ZoomedPane = pane;
        Changed(nameof(IsZoomed), nameof(ShowsGrid), nameof(ShowsColumns));
    }

    private static string FormatSyncResult(SyncRexWallResult res)
    {
        var tiled = res.TiledTargets?.Count ?? 0;
        if (!string.IsNullOrWhiteSpace(res.WarningCode))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{res.WarningCode}: synced {tiled} tiled pane(s) to {res.SessionName}; {res.WarningDetail}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"Synced {tiled} pane(s) to Rex wall session {res.SessionName}.");
    }

    private void Changed(params string[] names)
    {
        foreach (var name in names)
        {
            OnChanged(name);
        }
    }
}
