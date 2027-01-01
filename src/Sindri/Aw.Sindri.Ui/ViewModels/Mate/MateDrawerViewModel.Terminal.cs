using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Mate;

/// <summary>The Mate's terminal: its socket, and what goes through it.</summary>
internal sealed partial class MateDrawerViewModel
{
    private void Attach(Uri url)
    {
        StopStream();
        if (_connector is null)
        {
            return;
        }

        Terminal.Open(new TerminalTarget { Key = ActiveProvider + "/" + SessionId, Name = Title, Kind = TerminalKind.Listed, SocketKind = string.IsNullOrWhiteSpace(_rexBlock) ? "tmux" : "rex", CanAttach = true }, TerminalOpenIntent.Type);
        StartStream(url, _connector);
    }

    // why: a retry takes a new socket and leaves the terminal as it is, so what it counts across retries goes on (#6394)
    private void Reconnect()
    {
        if (IsOpen && IsRunning && _connector is not null && _apiUrl() is { } url)
        {
            StopStream();
            StartStream(url, _connector);
        }
    }

    private void StartStream(Uri url, ITerminalConnector connector)
    {
        var ends = Fresh(ref _stream);
        var session = new TerminalSession(connector, Terminal, grid => DrawFrame?.Invoke(grid)) { PreserveColumns = CanOpenInRex };
        _session = session;
        TerminalSocketOps.Prime(session, _fit, attention: null);   // the drawer sends no attention
        var (cols, rows) = _fit ?? (DefaultCols, DefaultRows);
        _ = TerminalSocketOps.Pump(session, new TerminalOpen(url, ActiveProvider, SessionId, cols, rows), ends);
    }

    /// <summary>A key typed in the terminal goes to the Mate's session.</summary>
    /// <param name="name">The route name.</param>
    /// <param name="text">The characters it typed, or null.</param>
    /// <returns>What became of the key.</returns>
    internal Task<TerminalKeyFate> SendKey(string name, string? text) =>
        _session?.SendKey(name, text, CancellationToken.None) ?? Task.FromResult(TerminalKeyFate.Dropped);

    /// <summary>Text pasted into the terminal goes to the Mate's session as one paste.</summary>
    /// <param name="text">The clipboard's text.</param>
    /// <returns>What became of the paste.</returns>
    internal Task<TerminalKeyFate> SendPaste(string text) => TerminalSocketOps.SendPaste(text, _session, Terminal.NoteFate);

    /// <summary>The pane fits a new size: the session gets it, and the next attach opens at it.</summary>
    /// <param name="cols">The columns.</param>
    /// <param name="rows">The rows.</param>
    /// <returns>When the size was sent.</returns>
    internal Task Fit(int cols, int rows) => TerminalSocketOps.Fit(cols, rows, ref _fit, _session);

    /// <summary>Scrolls the Mate terminal by whole screens.</summary>
    /// <param name="pages">Screens to move: positive back, negative towards live.</param>
    /// <returns>True when a scroll or key message went out.</returns>
    internal Task<bool> ScrollPage(int pages) => _session?.ScrollPage(pages, CancellationToken.None) ?? Task.FromResult(false);

    /// <summary>Scrolls the Mate terminal by a mouse wheel or trackpad line delta.</summary>
    /// <param name="lines">Signed line delta: positive up / back, negative down / towards live.</param>
    /// <param name="col">1-based column under the pointer, or 0 when unknown.</param>
    /// <param name="row">1-based row under the pointer, or 0 when unknown.</param>
    /// <returns>True when a scroll or wheel message went out.</returns>
    internal Task<bool> ScrollWheel(int lines, int col, int row) => _session?.ScrollWheel(lines, col, row, CancellationToken.None) ?? Task.FromResult(false);

    private void StopStream()
    {
        _session = null;
        Cancel(ref _stream);
    }
}
