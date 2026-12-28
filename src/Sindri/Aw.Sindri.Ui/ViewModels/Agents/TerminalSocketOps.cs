using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>
/// Shared client-side terminal socket operations used by both the Agents single-pane view
/// and the Live Wall multi-pane cards (boards spec PR 12): bounded fit sizing, paste dispatch
/// with fate notification, and fault-tolerant socket pump with exit cleanup.
/// </summary>
internal static class TerminalSocketOps
{
    /// <summary>Bounds and records a fitted terminal size, forwarding it to the live socket when open.</summary>
    internal static Task<bool> Fit(int cols, int rows, ref (int Cols, int Rows)? fit, TerminalSession? socket)
    {
        if (TerminalSession.Bounded(cols, rows) is not { } size)
        {
            return Task.FromResult(false);
        }

        fit = size;
        return socket?.FitSize(size.Cols, size.Rows, CancellationToken.None) ?? Task.FromResult(false);
    }

    /// <summary>
    /// Gives a new socket what the pane already said: its size and its attention. The pane says each only when it changes, and Serve doesn't resize to the
    /// size a socket opens with, so a host that leaves this out shows a terminal of another width than its pane (#7056).
    /// </summary>
    internal static void Prime(TerminalSession session, (int Cols, int Rows)? fit, TerminalAttention? attention)
    {
        if (fit is { } size)
        {
            _ = session.FitSize(size.Cols, size.Rows, CancellationToken.None);
        }

        if (attention is { } now)
        {
            _ = session.Attend(now, CancellationToken.None);
        }
    }

    /// <summary>Sends pasted text into the open terminal socket and notifies the caller of its fate.</summary>
    internal static async Task<TerminalKeyFate> SendPaste(string text, TerminalSession? socket, Action<TerminalKeyFate> noteFate)
    {
        var fate = socket is null ? TerminalKeyFate.Dropped : await socket.SendPaste(text, CancellationToken.None).ConfigureAwait(true);
        noteFate(fate);
        return fate;
    }

    /// <summary>Runs a terminal session pump until exit or network drop, invoking <paramref name="onExit"/> in finally.</summary>
    internal static async Task Pump(TerminalSession session, TerminalOpen open, CancellationToken token, Action? onExit = null)
    {
        try
        {
            await session.Run(open, token).ConfigureAwait(true);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.Net.WebSockets.WebSocketException or HttpRequestException or OperationCanceledException)
        {
            // socket drop (or a cancel by the owner that left) is already surfaced via TerminalViewViewModel state
        }
        finally
        {
            onExit?.Invoke();
        }
    }
}
