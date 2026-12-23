using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The size of one tmux window that views resize: the size it had before the first of them, and the size each one gave it. It belongs to the window, not to a
/// view, because a view that died silently is noticed only after the same phone has come back as another view (<see cref="TmuxWindowSizes"/>).
/// </summary>
internal sealed class TmuxWindowSize : IDisposable
{
    private readonly List<(object View, HostSize Size)> _given = [];   // the last one is in force
    private HostSize? _before;

    /// <summary>Gets the turn a view takes to read or change the window's size, one at a time.</summary>
    public SemaphoreSlim Turn { get; } = new(1, 1);

    /// <summary>A view gave the window a size.</summary>
    /// <param name="view">The view.</param>
    /// <param name="found">The size the window had just before, or null when tmux didn't say.</param>
    /// <param name="size">The size it has now.</param>
    public void Gave(object view, HostSize? found, HostSize size)
    {
        if (_given.Count == 0 || (found is not null && found != _given[^1].Size))
        {
            _given.Clear();   // someone else resized the window since: that is the size to go back to, and what views gave before it is over
            _before = found;
        }

        _ = _given.RemoveAll(g => ReferenceEquals(g.View, view));
        _given.Add((view, size));
    }

    /// <summary>A view leaves.</summary>
    /// <param name="view">The view.</param>
    /// <param name="found">The size the window has, or null when tmux didn't say.</param>
    /// <returns>The size to give the window, or null to leave it as it is; and whether tmux may choose the size again, because the last view that set one is gone.</returns>
    public (HostSize? Back, bool Free) Left(object view, HostSize? found)
    {
        var at = _given.FindIndex(g => ReferenceEquals(g.View, view));
        if (at < 0)
        {
            return (null, false);
        }

        if (found is not null && found != _given[^1].Size)
        {
            _given.Clear();   // someone else resized the window: their size stays, whichever views leave after this one
            return (null, false);
        }

        var inForce = at == _given.Count - 1;
        _given.RemoveAt(at);
        if (!inForce)
        {
            return (null, false);
        }

        return (found is null ? null : _given.Count > 0 ? _given[^1].Size : _before, _given.Count == 0);
    }

    /// <inheritdoc/>
    public void Dispose() => Turn.Dispose();
}
