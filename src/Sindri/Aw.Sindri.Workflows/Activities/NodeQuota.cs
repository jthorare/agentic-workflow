using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>Reads provider windows only in the launch activity. The proxy owns the stream reservation.</summary>
internal sealed class NodeQuota(IEnumerable<IUsageLimitReader> readers, ILaunchUsage usage, TimeProvider clock)
{
    internal ProviderUsageLimit? Read(AgentId agent) =>
        readers.Select(static reader => reader.Read()).FirstOrDefault(row => string.Equals(row.Provider, agent.Value, StringComparison.Ordinal));

    internal async ValueTask<NodeUsage> Sample(LaunchRequest request, ProviderUsageLimit limit, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var fraction = limit.State == UsageLimitState.Ok
            ? limit.Windows.Where(window => window.ResetsAt is null || window.ResetsAt > now).Max(static window => window.UsedPct) / 100
            : null;
        var previous = request.Resume is { } session
            ? await usage.OfSession(request.Agent, session, cancellationToken).ConfigureAwait(false)
            : null;
        var current = previous is null ? null : request.Step?.Model ?? ModelTokens.Dominant(previous);
        var cached = previous?.FirstOrDefault(row => string.Equals(row.Model, current, StringComparison.Ordinal))?.CacheRead ?? 0;
        return new NodeUsage(fraction, current, cached);
    }
}
