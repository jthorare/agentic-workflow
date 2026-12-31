using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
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

/// <summary>A quota decision may constrain a pick or leave the ordinary picker in charge.</summary>
internal sealed record NodeUsage(double? Used, string? Current, long CacheRead)
{
    internal Result<string?> Choose(IReadOnlyList<RankedModel> allowed, ModelTier floor, string? preference)
    {
        var current = Position(allowed, Current);
        var named = Position(allowed, preference);
        var stage = QuotaStages.Choose(Used, cheaperTierAvailable: allowed.Count > 1, secondary: null);
        if (stage.IsError)
        {
            return stage.Error;
        }

        if (Used >= 1)
        {
            return SindriErrors.QuotaCapReached.With(floor == ModelTier.Strong
                ? "Strong model quota is exhausted. Wait for a reset or stop the step."
                : "The provider has no included usage left.");
        }

        var downgrade = stage.Value == QuotaStage.CheaperOrSecondary;
        var candidate = downgrade ? 0 : named;
        if (candidate >= 0 && PromptCacheSwitchGuard.Holds(CacheRead, current, candidate))
        {
            return Current;
        }

        return downgrade ? allowed[0].Model.Slug : preference;
    }

    private static int Position(IReadOnlyList<RankedModel> models, string? slug)
    {
        for (var i = 0; i < models.Count; i++)
        {
            if (string.Equals(models[i].Model.Slug, slug, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
