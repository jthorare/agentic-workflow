using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The windows that open views have resized, each kept from the first view that resizes it until the last of them leaves.</summary>
internal sealed class TmuxWindowSizes
{
    private readonly Lock _gate = new();
    private readonly Dictionary<(string Socket, bool IsPath, string Session, int Server), (TmuxWindowSize Window, int Views)> _windows = [];

    /// <summary>Takes a view's share of its window. The view gives it back once, with <see cref="Leave"/>.</summary>
    /// <param name="target">The view's pane.</param>
    /// <param name="server">The pid of the tmux server: one that was started again has other windows.</param>
    /// <returns>The window.</returns>
    public TmuxWindowSize Enter(TerminalTarget target, int server)
    {
        lock (_gate)
        {
            var key = Key(target, server);
            var (window, views) = _windows.TryGetValue(key, out var held) ? held : (new TmuxWindowSize(), 0);
            _windows[key] = (window, views + 1);
            return window;
        }
    }

    /// <summary>Gives a share back; the last one forgets the window.</summary>
    /// <param name="target">The view's pane.</param>
    /// <param name="server">The pid given to <see cref="Enter"/>.</param>
    public void Leave(TerminalTarget target, int server)
    {
        lock (_gate)
        {
            var key = Key(target, server);
            if (!_windows.TryGetValue(key, out var held))
            {
                return;
            }

            if (held.Views > 1)
            {
                _windows[key] = (held.Window, held.Views - 1);
                return;
            }

            _ = _windows.Remove(key);
            held.Window.Turn.Dispose();
        }
    }

    // why: one server can be named by its socket's name and by its path (issue 6908), so its pid names it; the socket stands in only while the pid is unknown
    private static (string Socket, bool IsPath, string Session, int Server) Key(TerminalTarget target, int server) =>
        server == 0 ? (target.Socket, target.SocketIsPath, target.Session, 0) : (string.Empty, false, target.Session, server);
}
