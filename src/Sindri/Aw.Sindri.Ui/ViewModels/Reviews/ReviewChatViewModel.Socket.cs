using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The chat's terminal socket (<see cref="ReviewChatViewModel"/>, continued): it starts and stops here, and the pane's size, attention and wheel go through it.</summary>
internal sealed partial class ReviewChatViewModel
{
    private CancellationTokenSource? _socketEnds;
    private TerminalSession? _socket;
    private (int Cols, int Rows)? _fit;
    private TerminalAttention? _attention;

    private void StartSocket(Uri api, (string Provider, string Id) session)
    {
        if (_connector is null)
        {
            return;
        }

        StopSocket();
#pragma warning disable CA2000 // StopSocket cancels and disposes _socketEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        _socketEnds = ends;
        var socket = new TerminalSession(_connector, Terminal, grid => DrawFrame?.Invoke(grid));
        _socket = socket;
        TerminalSocketOps.Prime(socket, _fit, _attention);   // the pane is laid out while the agent starts, before this socket is there
        var (cols, rows) = _fit ?? (DefaultCols, DefaultRows);
        _ = TerminalSocketOps.Pump(socket, new TerminalOpen(api, session.Provider, session.Id, cols, rows), ends.Token);
    }

    /// <summary>The pane fitted a new size: it goes to the socket, and to each later one.</summary>
    /// <param name="cols">Columns.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>When it was sent.</returns>
    internal Task Fit(int cols, int rows) => TerminalSocketOps.Fit(cols, rows, ref _fit, _socket);

    /// <summary>The pane got or lost the keys, showed or hid: Serve captures at the matching rate.</summary>
    /// <param name="attention">The new attention.</param>
    /// <returns>When it was sent.</returns>
    internal Task Attend(TerminalAttention attention)
    {
        _attention = attention;
        return _socket?.Attend(attention, CancellationToken.None) ?? Task.CompletedTask;
    }

    /// <summary>Scrolls the review chat terminal by a mouse wheel or trackpad line delta.</summary>
    /// <param name="lines">Signed line delta: positive up / back, negative down / towards live.</param>
    /// <param name="col">1-based column under the pointer, or 0 when unknown.</param>
    /// <param name="row">1-based row under the pointer, or 0 when unknown.</param>
    /// <returns>True when a scroll or wheel message went out.</returns>
    internal Task<bool> ScrollWheel(int lines, int col, int row) => _socket?.ScrollWheel(lines, col, row, CancellationToken.None) ?? Task.FromResult(false);

    private void StopSocket()
    {
        _socketEnds?.Cancel();
        _socketEnds?.Dispose();
        (_socketEnds, _socket) = (null, null);
    }
}
