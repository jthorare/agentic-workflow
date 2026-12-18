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
    internal Task<bool> Fit(int cols, int rows)
    {
        if (TerminalSession.Bounded(cols, rows) is not { } size)
        {
            return Task.FromResult(false);
        }

        _fit = size;
        return _socket?.FitSize(size.Cols, size.Rows, CancellationToken.None) ?? Task.FromResult(false);
    }

    /// <summary>Sends one key press into this pane's socket.</summary>
    internal Task<TerminalKeyFate> SendKey(string name, string? text) =>
        _socket?.SendKey(name, text, CancellationToken.None) ?? Task.FromResult(TerminalKeyFate.Dropped);

    /// <summary>Sends pasted text into this pane's socket.</summary>
    internal async Task<TerminalKeyFate> SendPaste(string text)
    {
        var fate = _socket is null ? TerminalKeyFate.Dropped : await _socket.SendPaste(text, CancellationToken.None).ConfigureAwait(true);
        Terminal.NoteFate(fate);
        return fate;
    }

    /// <summary>Scrolls tmux history for this pane.</summary>
    internal Task<bool> Scroll(int pages) =>
        _socket?.ScrollPage(pages, CancellationToken.None) ?? Task.FromResult(false);

    /// <summary>Asks Rex to focus this pane's Rex block.</summary>
    internal async Task<bool> OpenInRex(CancellationToken cancellationToken)
    {
        if (RexBlock is not { Length: > 0 } block)
        {
            return false;
        }

        var ok = await _focusRex(block, cancellationToken).ConfigureAwait(true);
        RexNote = ok ? string.Empty : "Rex unavailable (SND-BOARD-005); use embedded pane.";
        OnChanged(nameof(HasRexNote));
        return ok;
    }

    private void StartPump(ITerminalConnector connector, Uri apiUrl)
    {
#pragma warning disable CA2000 // Dispose() and Disconnect() cancel and dispose _socketEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        var session = new TerminalSession(connector, Terminal, grid => DrawFrame?.Invoke(grid));
        (_socketEnds, _socket) = (ends, session);
        _ = session.Attend(_attention, CancellationToken.None);
        var (cols, rows) = _fit ?? (DefaultCols, DefaultRows);
        if (_fit.HasValue)
        {
            _ = session.FitSize(cols, rows, CancellationToken.None);
        }

        _ = Pump(session, new TerminalOpen(apiUrl, Provider, Id, cols, rows), ends.Token);
    }

    private void OpenTerminalTarget()
    {
        var target = new TerminalTarget
        {
            Key = SessionRef,
            Name = Title,
            Kind = TerminalKind.Listed,
            CanAttach = CanStream,
            CantAttachReason = CanStream ? string.Empty : "No tmux pane or Rex block attached.",
            RexBlock = RexBlock ?? string.Empty,
        };
        Terminal.Open(target, TerminalOpenIntent.Look);
    }

    private void Reconnect()
    {
        Disconnect();
        Connect(_apiUrl);
    }

    private static async Task Pump(TerminalSession session, TerminalOpen open, CancellationToken token)
    {
        try
        {
            await session.Run(open, token).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Net.WebSockets.WebSocketException or HttpRequestException)
        {
            // socket drop is already surfaced via TerminalViewViewModel state
        }
    }
}
