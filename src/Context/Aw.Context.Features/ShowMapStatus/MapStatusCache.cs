using System.Runtime.CompilerServices;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Kernel;

namespace Aw.Context.Features.ShowMapStatus;

// Setup and the desktop poll the same graph. Keep only the derived counts and paths,
// never a second applied graph. A replacement graph takes its own cache with it.
internal sealed class MapStatusCache
{
    private readonly ConditionalWeakTable<GraphSnapshot, Dictionary<ContextCallerKind, Entry>> _graphs = [];

    internal Result<StatusSummary> Read(MapSnapshot map, ContextScope scope, Func<Result<StatusSummary>> build)
    {
        var entries = _graphs.GetOrCreateValue(map.Graph);
        var key = string.Join('\n', MapViewCache.Caller(scope), MapViewCache.Overrides(map.Overrides), map.Version.Repo.Value, string.Join(',', scope.LeftOut));
        var kind = scope.Caller.Kind;
        lock (entries)
        {
            if (entries.TryGetValue(kind, out var entry) && entry.Key == key)
            {
                return entry.Summary;
            }

            var result = build();
            if (result.IsSuccess)
            {
                entries[kind] = new Entry(key, result.Value);
            }

            return result;
        }
    }

    private sealed record Entry(string Key, StatusSummary Summary);
}
