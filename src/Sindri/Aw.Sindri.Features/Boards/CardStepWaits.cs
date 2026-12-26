using System.Collections.Concurrent;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>When each step first found the card's agent in the middle of a turn. One per process: after a restart the time counts again.</summary>
internal sealed class CardStepWaits
{
    private readonly ConcurrentDictionary<LaunchId, DateTimeOffset> _since = new();

    internal DateTimeOffset Since(LaunchId step, DateTimeOffset now) => _since.GetOrAdd(step, now);

    internal void Over(LaunchId step) => _ = _since.TryRemove(step, out _);
}
