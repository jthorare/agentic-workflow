using System.Collections.Concurrent;

using Aw.Kernel.Registration;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Which pull requests were read as closed without a merge, and when (issue 6811). In memory only: a close isn't final, so after an hour, after it was seen open, or after a restart it is
/// read again.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class ClosedPullMemory
{
    private static readonly TimeSpan _lasts = TimeSpan.FromHours(1);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _closed = new(StringComparer.Ordinal);

    internal bool Holds(string pr, DateTimeOffset now) => _closed.TryGetValue(pr, out var at) && now - at < _lasts;

    internal void Closed(string pr, DateTimeOffset now) => _closed[pr] = now;

    internal void Open(string pr) => _ = _closed.TryRemove(pr, out _);
}
