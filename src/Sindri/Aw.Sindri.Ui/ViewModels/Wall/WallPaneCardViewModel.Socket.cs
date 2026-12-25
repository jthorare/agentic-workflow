using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Wall;

/// <summary>Live terminal WebSocket streaming and Rex focus for <see cref="WallPaneCardViewModel"/> (boards spec PR 12).</summary>
internal sealed partial class WallPaneCardViewModel
{
    /// <summary>Starts or refreshes the live terminal WebSocket stream for this pane.</summary>
    internal void Connect(Uri? apiUrl)
    {
        _apiUrl = apiUrl;
        if (_connector is not { } connector || apiUrl is null || !CanStream || _socket is not null)
        {
            return;
        }

        StartPump(connector, apiUrl);
    }

    /// <summary>Stops the live WebSocket stream (e.g. when over the 12-pane cap or leaving Wall).</summary>
    internal void Disconnect()
    {
        _socketEnds?.Cancel();
        _socketEnds?.Dispose();
        (_socketEnds, _socket) = (null, null);
    }

    /// <summary>Forwards adaptive attention (15 Hz focused / 5 Hz visible / 0 Hz off-screen) to Serve.</summary>
    internal Task<bool> Attend(TerminalAttention attention)
    {
        _attention = attention;
        return _socket?.Attend(attention, CancellationToken.None) ?? Task.FromResult(false);
    }

    /// <summary>Forwards fitted terminal size to Serve.</summary>
    internal Task<bool> Fit(int cols, int rows) => TerminalSocketOps.Fit(cols, rows, ref _fit, _socket);

    /// <summary>Sends one key press into this pane's socket.</summary>
    internal Task<TerminalKeyFate> SendKey(string name, string? text) =>
        _socket?.SendKey(name, text, CancellationToken.None) ?? Task.FromResult(TerminalKeyFate.Dropped);

    /// <summary>Sends pasted text into this pane's socket.</summary>
    internal Task<TerminalKeyFate> SendPaste(string text) => TerminalSocketOps.SendPaste(text, _socket, Terminal.NoteFate);

    /// <summary>Scrolls tmux history for this pane.</summary>
    internal Task<bool> Scroll(int pages) =>
        _socket?.ScrollPage(pages, CancellationToken.None) ?? Task.FromResult(false);

    /// <summary>Scrolls this pane by a mouse wheel or trackpad line delta.</summary>
    internal Task<bool> ScrollWheel(int lines, int col, int row) =>
        _socket?.ScrollWheel(lines, col, row, CancellationToken.None) ?? Task.FromResult(false);

    private bool _openingInRex;

    /// <summary>Asks Rex to focus this pane's Rex block, or open its tmux session in Rex; a second call before the answer does nothing.</summary>
    internal async Task<bool> OpenInRex(CancellationToken cancellationToken)
    {
        var block = RexBlock is { Length: > 0 } linked ? linked : null;
        if (_openingInRex || (block is null && !IsTmuxBacked))
        {
            return false;
        }

        _openingInRex = true;
        try
        {
            NoteRex(Labels.RexOpening);
            var failed = block is not null
                ? await _focusRex(block, cancellationToken).ConfigureAwait(true)
                : await (_focusRexSession ?? _focusRex)(SessionRef, cancellationToken).ConfigureAwait(true);
            NoteRex(failed ?? string.Empty);
            return failed is null;
        }
        finally
        {
            _openingInRex = false;
        }
    }

    private void NoteRex(string note)
    {
        RexNote = note;
        OnChanged(nameof(HasRexNote));
    }

    private void StartPump(ITerminalConnector connector, Uri apiUrl)
    {
#pragma warning disable CA2000 // Dispose() and Disconnect() cancel and dispose _socketEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        var session = new TerminalSession(connector, Terminal, RaiseFrameDrawn);
        (_socketEnds, _socket) = (ends, session);
        _ = session.Attend(_attention, CancellationToken.None);
        var (cols, rows) = _fit ?? (DefaultCols, DefaultRows);
        if (_fit.HasValue)
        {
            _ = session.FitSize(cols, rows, CancellationToken.None);
        }

        _ = TerminalSocketOps.Pump(
            session,
            new TerminalOpen(apiUrl, Provider, Id, cols, rows),
            ends.Token,
            onExit: () =>
            {
                if (ReferenceEquals(_socket, session))
                {
                    _socket = null;
                }
            });
    }

    // the server's "unknown" is a kind, not a name to show
    private static string HostName(SessionHostView host)
    {
        var label = string.Equals(host.Kind, "unknown", StringComparison.Ordinal) ? string.Empty : WallSanitizer.Clean(host.Label);
        return label.Length > 0 ? label : Labels.WallUnknownHost;
    }

    private void OpenTerminalTarget()
    {
        var target = new TerminalTarget
        {
            Key = SessionRef,
            Name = Title,
            Kind = TerminalKind.Listed,
            CanAttach = CanStream,
            CantAttachReason = CanStream ? string.Empty : _noOutput,
            RexBlock = RexBlock ?? string.Empty,
        };
        Terminal.Open(target, TerminalOpenIntent.Look);
    }

    private void Reconnect()
    {
        Disconnect();
        Connect(_apiUrl);
    }
}
