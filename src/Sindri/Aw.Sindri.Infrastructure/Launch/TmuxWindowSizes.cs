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
            var key = (target.Socket, target.SocketIsPath, target.Session, server);
#pragma warning disable CA2000 // The registry owns the shared window until Leave disposes it after the last view.
            var (window, views) = _windows.TryGetValue(key, out var held) ? held : (new TmuxWindowSize(), 0);
#pragma warning restore CA2000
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
            var key = (target.Socket, target.SocketIsPath, target.Session, server);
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
            held.Window.Dispose();
        }
    }
}
