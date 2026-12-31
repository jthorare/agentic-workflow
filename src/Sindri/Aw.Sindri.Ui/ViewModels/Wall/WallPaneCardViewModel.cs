using System.Globalization;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>
/// One live pane card in the Multi-Pane Live Wall (boards spec PR 12): wraps a live Rex or tmux session,
/// its pinned slot number (1..N), ANSI/bidi-sanitized header, non-collapsible quota alert chip, `Open in Rex`,
/// `TakenOver`/`Gone`/`Reconnecting` states, and its <see cref="TerminalViewViewModel"/> + <see cref="TerminalSession"/>.
/// </summary>
internal sealed partial class WallPaneCardViewModel : ObservableObject, IDisposable
{
    private const int DefaultCols = 100;
    private const int DefaultRows = 28;

    private readonly ITerminalConnector? _connector;
    private readonly Func<string, CancellationToken, Task<string?>> _focusRex;
    private readonly Func<string, CancellationToken, Task<string?>>? _focusRexSession;
    private TerminalSession? _socket;
    private CancellationTokenSource? _socketEnds;
    private (int Cols, int Rows)? _fit;
    private string _noOutput = string.Empty;
    private TerminalAttention _attention = TerminalAttention.Hidden;
    private Uri? _apiUrl;

    internal WallPaneCardViewModel(
        SessionRowView row,
        int slotNumber,
        TimeProvider clock,
        bool isMac,
        ITerminalConnector? connector,
        Func<string, CancellationToken, Task<string?>> focusRex,
        Func<string, CancellationToken, Task<string?>>? focusRexSession = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        (_connector, _focusRex, _focusRexSession) = (connector, focusRex, focusRexSession);
        SessionRef = row.Ref;
        Provider = row.Provider;
        Id = row.Id;
        SlotNumber = slotNumber;
        Terminal = new TerminalViewViewModel(clock, isMac);
        Terminal.PropertyChanged += (_, e) => OnTerminalChanged(e.PropertyName);
        Terminal.SocketRequested += (_, _) => Reconnect();
        Terminal.OpenInRexRequested += (_, _) => _ = OpenInRex(CancellationToken.None);
        // not OpenInRex: that says nothing for a pane with no tmux and no block, and a button that says nothing does nothing
        Terminal.Acts = new TerminalCardActs((target, cancellationToken) =>
            target.RexBlock.Length > 0 ? _focusRex(target.RexBlock, cancellationToken) : (_focusRexSession ?? _focusRex)(SessionRef, cancellationToken));
        Apply(row);
        OpenTerminalTarget();
    }

    private readonly List<Action<TerminalGrid>> _frameSinks = [];

    /// <summary>Registers a frame sink so Grid, Columns, and Zoom cards never overwrite each other's draw hook.</summary>
    internal void AddFrameSink(Action<TerminalGrid> sink)
    {
        if (!_frameSinks.Contains(sink))
        {
            _frameSinks.Add(sink);
        }
    }

    /// <summary>Unregisters a previously registered frame sink.</summary>
    internal void RemoveFrameSink(Action<TerminalGrid> sink) => _ = _frameSinks.Remove(sink);

    /// <summary>Most recently drawn terminal frame, replayed immediately when zoom/unzoom or layout switches re-show a card.</summary>
    internal TerminalGrid? LastGrid { get; private set; }

    private void RaiseFrameDrawn(TerminalGrid grid)
    {
        LastGrid = grid;
        foreach (var sink in _frameSinks)
        {
            sink(grid);
        }
    }

    /// <summary>Unique session ref ("provider/id").</summary>
    public string SessionRef { get; }

    /// <summary>Provider slug ("claude-code", "antigravity", "codex", "cursor", etc.).</summary>
    public string Provider { get; }

    /// <summary>Session id.</summary>
    public string Id { get; }

    /// <summary>Pinned 1-based slot number (1..9 for Cmd+1..9; never reorders live while typing).</summary>
    public int SlotNumber
    {
        get;
        internal set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            Changed(nameof(SlotBadgeText), nameof(AccessibleGroupName));
        }
    }

    /// <summary>Pinned slot badge text ("#1", "#2", ...).</summary>
    public string SlotBadgeText => string.Create(CultureInfo.InvariantCulture, $"#{SlotNumber}");

    /// <summary>ANSI- and bidi-sanitized header title (issue/lane/session title).</summary>
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Short provider badge ("Claude", "Antigravity", "Codex", "Cursor").</summary>
    public string ProviderBadge { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Terminal source badge: "Rex", "tmux", or for a session outside both the host it runs in.</summary>
    public string SourceBadge { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Session state ("running", "asking", "idle", "unknown").</summary>
    public string SessionState { get; private set => Set(ref field, value); } = "running";

    /// <summary>True while the session waits on the owner (asking).</summary>
    public bool IsWaiting => string.Equals(SessionState, "asking", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this pane is backed by tmux.</summary>
    public bool IsTmuxBacked { get; private set; }

    /// <summary>Validated Rex block id when running in Rex, or null.</summary>
    public string? RexBlock { get; private set => Set(ref field, value); }

    /// <summary>True when `Open in Rex` is available for this pane (either a native Rex block or a tmux-backed session).</summary>
    public bool CanOpenInRex => !string.IsNullOrWhiteSpace(RexBlock) || IsTmuxBacked;

    /// <summary>True when the pane can stream live output via tmux or Rex.</summary>
    public bool CanStream { get; private set; }

    /// <summary>Non-collapsible quota alert text (e.g. "▲ Extra-usage" or "✕ SND-QUOTA-001"), or empty.</summary>
    public string QuotaAlertText
    {
        get;
        internal set
        {
            var cleaned = WallSanitizer.Clean(value);
            if (string.Equals(field, cleaned, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, cleaned);
            Changed(nameof(HasQuotaAlert), nameof(IsQuotaError));
        }
    } = string.Empty;

    /// <summary>True when a non-collapsible quota alert pill must be shown at 340 px @ 1.3x.</summary>
    public bool HasQuotaAlert => QuotaAlertText.Length > 0;

    /// <summary>True when the quota alert is an error (e.g. SND-QUOTA-001).</summary>
    public bool IsQuotaError => QuotaAlertText.Contains("SND-QUOTA", StringComparison.OrdinalIgnoreCase) || QuotaAlertText.StartsWith('✕');

    /// <summary>True when this pane is the active Wall pane.</summary>
    public bool IsActive { get; internal set => Set(ref field, value); }

    /// <summary>True when this pane is currently zoomed full-bleed.</summary>
    public bool IsZoomed
    {
        get;
        internal set
        {
            if (field == value)
            {
                return;
            }

            Set(ref field, value);
            OnChanged(nameof(ZoomButtonText));
        }
    }

    /// <summary>Label for the pane header's zoom toggle button.</summary>
    public string ZoomButtonText => IsZoomed ? "Unzoom" : "Zoom";

    /// <summary>True when the pane's terminal is taken over by another viewer.</summary>
    public bool IsTakenOver => Terminal.State == TerminalState.TakenOver;

    /// <summary>True when the pane's process/block is gone.</summary>
    public bool IsGone => Terminal.State is TerminalState.Gone or TerminalState.Ended;

    /// <summary>True while the WebSocket is reconnecting.</summary>
    public bool IsReconnecting => Terminal.State is TerminalState.Reconnecting or TerminalState.CantTell;

    /// <summary>Status word for screen readers and header dot.</summary>
    public string StateLabel =>
        IsTakenOver ? "Taken over"
        : IsGone ? Labels.TerminalEnded
        : IsReconnecting ? "Reconnecting"
        : IsWaiting ? "Waiting"
        : string.Equals(SessionState, "running", StringComparison.OrdinalIgnoreCase) ? "Running"
        : "Idle";

    /// <summary>Accessible name for this pane's WCAG Group landmark.</summary>
    public string AccessibleGroupName => $"{SlotBadgeText} {Title}, {ProviderBadge}, {StateLabel}";

    /// <summary>Last Open in Rex feedback message (empty when ok).</summary>
    public string RexNote { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when there is a Rex feedback line to display.</summary>
    public bool HasRexNote => RexNote.Length > 0;

    /// <summary>The embedded terminal view model driving <c lang="text">EmbeddedTerminalPane</c>.</summary>
    public TerminalViewViewModel Terminal { get; }

    /// <summary>Latest repo name for filtering and header display.</summary>
    public string? Repo { get; private set; }

    /// <summary>True when this session is associated with a repo/project.</summary>
    public bool HasRepo => !string.IsNullOrWhiteSpace(Repo);

    /// <summary>Short sanitized repo badge shown in the pane header (e.g. "web-app").</summary>
    public string RepoBadge => Repo is { Length: > 0 } r ? WallSanitizer.Clean(r.Contains('/', StringComparison.Ordinal) ? r[(r.LastIndexOf('/') + 1)..] : r) : string.Empty;

    /// <summary>True when a live WebSocket stream is currently attached.</summary>
    internal bool IsConnected => _socket is not null;

    /// <summary>Updates metadata from a refreshed session row without moving its pinned slot.</summary>
    internal void Apply(SessionRowView row)
    {
        ArgumentNullException.ThrowIfNull(row);
        Repo = row.Repo;
        SessionState = row.State;
        IsTmuxBacked = !string.IsNullOrWhiteSpace(row.Host.Pane);
        RexBlock = row.Host.RexBlock;
        var hasRex = !string.IsNullOrWhiteSpace(RexBlock);
        // why: a tmux row without a pane is one the scan did not read, so the server is asked (#6438)
        CanStream = IsTmuxBacked || hasRex || string.Equals(row.Host.Kind, "tmux", StringComparison.Ordinal);
        SourceBadge = hasRex && !IsTmuxBacked ? "Rex" : IsTmuxBacked && hasRex ? "Rex · tmux" : "tmux";
        ProviderBadge = FormatProvider(row.Provider, row.ProviderLabel);
        Title = ComputeTitle(row);
        var host = HostName(row.Host);
        _noOutput = Labels.WallNoOutput(row.Host.Kind, host);
        SourceBadge = CanStream ? SourceBadge : host;
        Changed(nameof(Repo), nameof(HasRepo), nameof(RepoBadge), nameof(IsWaiting), nameof(CanOpenInRex), nameof(StateLabel), nameof(AccessibleGroupName));
    }

    /// <inheritdoc/>
    public void Dispose() => Disconnect();

    private void OnTerminalChanged(string? propertyName)
    {
        if (string.Equals(propertyName, nameof(TerminalViewViewModel.State), StringComparison.Ordinal))
        {
            Changed(nameof(IsTakenOver), nameof(IsGone), nameof(IsReconnecting), nameof(StateLabel), nameof(AccessibleGroupName));
        }
    }

    private static string ComputeTitle(SessionRowView row)
    {
        var raw = row.Lane is { } lane && !string.IsNullOrWhiteSpace(lane.Lane)
            ? $"{lane.Team}/{lane.Lane}"
            : !string.IsNullOrWhiteSpace(row.Title)
                ? row.Title
                : !string.IsNullOrWhiteSpace(row.Worktree)
                    ? row.Worktree
                    : row.Ref;
        var cleaned = WallSanitizer.Clean(raw);
        return cleaned.Length > 0 ? cleaned : row.Ref;
    }

    private static string FormatProvider(string provider, string? label)
    {
        if (string.Equals(provider, "claude-code", StringComparison.OrdinalIgnoreCase))
        {
            return "Claude";
        }

        if (string.Equals(provider, "antigravity", StringComparison.OrdinalIgnoreCase) || string.Equals(provider, "agy", StringComparison.OrdinalIgnoreCase))
        {
            return "Antigravity";
        }

        if (string.Equals(provider, "codex", StringComparison.OrdinalIgnoreCase))
        {
            return "Codex";
        }

        if (string.Equals(provider, "cursor", StringComparison.OrdinalIgnoreCase))
        {
            return "Cursor";
        }

        var cleaned = WallSanitizer.Clean(label);
        return cleaned.Length > 0 ? cleaned : provider;
    }

    private void Changed(params string[] names)
    {
        foreach (var name in names)
        {
            OnChanged(name);
        }
    }
}
