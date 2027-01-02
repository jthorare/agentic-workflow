namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>The snapshots of one computer, for its tabs.</summary>
/// <param name="cache">Where they are.</param>
/// <param name="computer">The computer's id.</param>
internal sealed class ComputerSnapshots(SnapshotCache cache, string computer)
{
    private readonly SnapshotCache _cache = cache;

    /// <summary>Gets the one for tabs that keep nothing.</summary>
    internal static ComputerSnapshots None { get; } = new(new SnapshotCache(files: null), string.Empty);

    /// <summary>Gets what a read names when it starts, see <see cref="SnapshotCache.Turn"/>.</summary>
    internal int Turn => _cache.Turn;

    /// <summary>Reads what was kept.</summary>
    /// <typeparam name="T">Which snapshot.</typeparam>
    /// <returns>It, or null.</returns>
    internal T? Read<T>()
        where T : class, ISnapshot => _cache.Read<T>(computer);

    /// <summary>Keeps what a read gave.</summary>
    /// <typeparam name="T">Which snapshot.</typeparam>
    /// <param name="value">The snapshot.</param>
    /// <param name="turn">The <see cref="Turn"/> from before the read.</param>
    internal void Keep<T>(T value, int turn)
        where T : class, ISnapshot => _ = _cache.Keep(computer, value, turn);
}
