using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The Agents page (continued): the terminal view beside the list (agents spec §15.1, §15.3, U7a). Enter opens it with focus in the list; Esc or Close closes it; j/k or a click switches it.</summary>
internal sealed partial class AgentsPageViewModel
{
    private bool _terminalWired;
    private TerminalSession? _session;
    private CancellationTokenSource? _sessionEnds;
    private (int Cols, int Rows)? _fit;
    private TerminalAttention? _attention;

    // What a socket opens with until the pane has fitted its own size.
    private const int DefaultCols = 120;
    private const int DefaultRows = 36;

    /// <summary>Draws a parsed frame into the pane, or clears it on null; the view sets it.</summary>
    internal Action<TerminalGrid?>? DrawFrame { get; set; }

    /// <summary>A key the person typed in the pane goes to the session's socket.</summary>
    /// <param name="name">The route name.</param>
    /// <param name="text">The characters it typed, or null.</param>
    /// <returns>What became of the key.</returns>
    internal Task<TerminalKeyFate> SendPaneKey(string name, string? text) => _session?.SendKey(name, text, CancellationToken.None) ?? Task.FromResult(TerminalKeyFate.Dropped);

    /// <summary>Text pasted into the pane goes to the session's socket as one paste; dropped when the target changed before the clipboard read finished (#5449).</summary>
    /// <param name="text">The clipboard's text.</param>
    /// <param name="targetKey">The session key open when the paste started, or null.</param>
    /// <returns>What became of the paste.</returns>
    internal async Task<TerminalKeyFate> SendPanePaste(string text, string? targetKey = null)
    {
        if (!IsPasteTarget(targetKey))
        {
            return TerminalKeyFate.Dropped;
        }

        if (_session is not { } session)
        {
            Terminal.NoteFate(TerminalKeyFate.Dropped);
            return TerminalKeyFate.Dropped;
        }

        var token = _sessionEnds?.Token ?? CancellationToken.None;
        TerminalKeyFate fate;
        try
        {
            fate = await session.SendPaste(text, token).ConfigureAwait(true);
        }
        catch (Exception ex) when (IsSessionClosed(ex))
        {
            return TerminalKeyFate.Dropped;
        }

        if (ReferenceEquals(_session, session) && IsPasteTarget(targetKey))
        {
            Terminal.NoteFate(fate);
        }

        return fate;
    }

    private bool IsPasteTarget(string? targetKey) =>
        targetKey is null || (IsTerminalOpen && string.Equals(TerminalKey, targetKey, StringComparison.Ordinal));

    private static bool IsSessionClosed(Exception ex) =>
        ex is OperationCanceledException or ObjectDisposedException or InvalidOperationException or IOException or System.Net.WebSockets.WebSocketException;

    /// <summary>Shift+PageUp or Shift+PageDown in the pane: one screen of tmux history further back or towards live, through the session's socket (#3730).</summary>
    /// <param name="pages">Screens to move: positive back, negative towards live.</param>
    /// <returns>True when a scroll message went out.</returns>
    internal Task<bool> ScrollPane(int pages) => _session?.ScrollPage(pages, CancellationToken.None) ?? Task.FromResult(false);

    /// <summary>Mouse wheel or trackpad scroll over the pane: scrolls history or forwards wheel events to an alternate-screen TUI.</summary>
    /// <param name="lines">Signed line delta: positive up / back, negative down / towards live.</param>
    /// <param name="col">1-based column under the pointer, or 0 when unknown.</param>
    /// <param name="row">1-based row under the pointer, or 0 when unknown.</param>
    /// <returns>True when a scroll or wheel message went out.</returns>
    internal Task<bool> ScrollPaneWheel(int lines, int col, int row) => _session?.ScrollWheel(lines, col, row, CancellationToken.None) ?? Task.FromResult(false);

    /// <summary>The pane fitted a new size (columns by rows): the open socket gets it as a `size` message, and a later socket opens with it (#3860).</summary>
    /// <param name="cols">Columns.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>True when a size message went out.</returns>
    internal Task<bool> FitPane(int cols, int rows) => TerminalSocketOps.Fit(cols, rows, ref _fit, _session);

    /// <summary>The pane got or lost the keys, showed or hid: the open socket gets it as an `attention` message, and a later socket starts with it (boards spec PR 4).</summary>
    /// <param name="attention">Focused, visible or hidden.</param>
    /// <returns>True when an attention message went out.</returns>
    internal async Task<bool> AttendPane(TerminalAttention attention)
    {
        _attention = attention;
        if (_session is not { } session)
        {
            return false;
        }

        var token = _sessionEnds?.Token ?? CancellationToken.None;
        try
        {
            return await session.Attend(attention, token).ConfigureAwait(true);
        }
        catch (Exception ex) when (IsSessionClosed(ex))
        {
            return false;
        }
    }

    /// <summary>The terminal view's state.</summary>
    internal TerminalViewViewModel Terminal => field ??= NewTerminal();

    private (string Provider, string Id)? _dial;   // the session the pane shows, for a retry

    /// <summary>True while the terminal view is open beside the list.</summary>
    public bool IsTerminalOpen { get; private set => Set(ref field, value); }

    /// <summary>The key of the row the pane shows; null when closed.</summary>
    public string? TerminalKey { get; private set => Set(ref field, value); }

    /// <summary>Opens the terminal view on a row, or moves focus into the pane when it already shows that row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="intent">Look: focus starts in the list; Type: in the pane.</param>
    internal void OpenTerminal(SessionRowViewModel row, TerminalOpenIntent intent = TerminalOpenIntent.Look)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (IsTerminalOpen && string.Equals(TerminalKey, row.Ref, StringComparison.Ordinal))
        {
            Terminal.PressEnterOnShownRow();
            return;
        }

        var target = TargetOf(row);
        if (IsTerminalOpen)
        {
            Terminal.SwitchTo(target);
        }
        else
        {
            Terminal.Open(target, intent);
        }

        (TerminalKey, IsTerminalOpen) = (row.Ref, true);
        SyncPane();
        StartSession(row);
    }

    /// <summary>Opens the pane on the row with this key and puts focus in the pane (the cursor in the agent's prompt): the shell's AgentPaneRequested (New agent form, #3384) calls it after the new row is drawn.</summary>
    /// <param name="key">The row's key (a ref, or "sindri-&lt;actId&gt;" for a one-off).</param>
    /// <returns>True when such a row is drawn.</returns>
    internal bool OpenTerminalByKey(string key)
    {
        if (Walk().Find(w => string.Equals(w.Key, key, StringComparison.Ordinal)).Live is not { } row || !Select(key))
        {
            return false;
        }

        OpenTerminal(row, TerminalOpenIntent.Type);
        return true;
    }

    /// <summary>Closes the view: the list returns to full width on the same row and the session keeps running.</summary>
    internal void CloseTerminal()
    {
        if (!IsTerminalOpen)
        {
            return;
        }

        (TerminalKey, IsTerminalOpen) = (null, false);
        StopSession();
        SyncPane();
        if (SelectedKey is { } key)
        {
            RequestFocus(new AgentFocusEventArgs(key, toFocusLine: false, onlyIfLost: false));
        }
    }

    /// <summary>The Transcript button: opens the §6.3 sheet on the row the pane shows.</summary>
    internal void OpenTranscript()
    {
        if (TerminalKey is { } key && Walk().Find(w => string.Equals(w.Key, key, StringComparison.Ordinal)).Live is { } row)
        {
            RequestOpen(new SessionOpenRequestedEventArgs(row.Link));
        }
    }

    // The selection moved while the view is open: the pane follows, and focus stays in the list.
    private void FollowSelection()
    {
        if (IsTerminalOpen && SelectedLive is { } row && !string.Equals(TerminalKey, row.Ref, StringComparison.Ordinal))
        {
            Terminal.SwitchTo(TargetOf(row));
            TerminalKey = row.Ref;
            SyncPane();
            StartSession(row);
        }
    }

    private TerminalViewViewModel NewTerminal()
    {
        var paneControl = control ?? (stopper is null ? null : new PaneControl(stopper, () => Url, token => _session?.Interrupt(token) ?? Task.FromResult(false)));
        var view = new TerminalViewViewModel(_clock, OperatingSystem.IsMacOS(), paneControl)
        {
            Acts = new TerminalCardActs(TerminalCardActs.Rex(Api, () => Url), Clipboard, ResumeOf),
        };
        if (!_terminalWired)
        {
            _terminalWired = true;
            view.CloseRequested += (_, _) => CloseTerminal();
            view.SocketRequested += (_, _) => Reconnect();
        }

        return view;
    }

    private static TerminalTarget TargetOf(SessionRowViewModel row)
    {
        var host = row.Row.Host;
        var canAttach = Attaches(host);
        return new TerminalTarget
        {
            Key = row.Ref,
            Name = row.LaneText.Length > 0 ? row.LaneText : row.TitleText,
            Kind = row.Row.Lane is null ? TerminalKind.Listed : TerminalKind.Lane,
            StartedBySindri = row.IsLaunched,
            SocketKind = host.SocketKind ?? string.Empty,
            CanAttach = canAttach,
            Process = ProcessOf(row),
            CantAttachReason = canAttach ? string.Empty : host.Label + ": " + Labels.TerminalNoPane,
        };
    }

    private static SessionProcess? ProcessOf(SessionRowViewModel row) =>
        row.Row is { Pid: { } pid, StartTicks: { } ticks } ? new SessionProcess(pid, ticks) : null;

    // why: a tmux row without a pane is one the scan did not read, so the server is asked (#6438)
    private static bool Attaches(SessionHostView host) => host.Pane is { Length: > 0 } || string.Equals(host.Kind, "tmux", StringComparison.Ordinal);

    // Replaces the drawn screen on open, switch or close: a cached attachable session paints dimmed at once, and a no-pane or uncached session clears the old screen (#5460).
    private void SyncPane() =>
        DrawFrame?.Invoke(
            IsTerminalOpen && Terminal.Rows.Count > 0
                ? TerminalFrameParser.Parse(Terminal.Rows, new TerminalStatus { Dead = true })
                : null);

    // Opens the row's terminal socket (and drops the last one): frames draw into the pane, keys go out through it.
    private void StartSession(SessionRowViewModel row)
    {
        _dial = Attaches(row.Row.Host) ? (row.Row.Provider, row.Row.Id) : null;
        Dial();
    }

    private void Dial()
    {
        StopSession();
        if (connector is null || Url is not { } api || _dial is not { } dial)
        {
            return;
        }

#pragma warning disable CA2000 // the field keeps it, and StopSession cancels and disposes it when the pane closes or switches
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        var session = new TerminalSession(connector, Terminal, grid => DrawFrame?.Invoke(grid));
        (_sessionEnds, _session) = (ends, session);
        Prime(session);

        _ = TerminalSocketOps.Pump(session, new TerminalOpen(api, dial.Provider, dial.Id, _fit?.Cols ?? DefaultCols, _fit?.Rows ?? DefaultRows), ends.Token);
    }

    // What the pane already knew before this socket opened goes out after ready: its attention, and its fit (Serve ignores the hello's size).
    private void Prime(TerminalSession session)
    {
        if (_attention is { } attention)
        {
            _ = session.Attend(attention, CancellationToken.None);
        }

        if (_fit is { } fit)
        {
            _ = session.FitSize(fit.Cols, fit.Rows, CancellationToken.None);
        }
    }

    private void StopSession()
    {
        _sessionEnds?.Cancel();
        _sessionEnds?.Dispose();
        (_sessionEnds, _session) = (null, null);
    }

    // The retry came due (or Retry now / Take it back): ask the server again about the session the pane shows. The list may have lost
    // its row or its pane meanwhile; the answer says which it is (#6438).
    private void Reconnect()
    {
        if (IsTerminalOpen)
        {
            Dial();
        }
    }
}
