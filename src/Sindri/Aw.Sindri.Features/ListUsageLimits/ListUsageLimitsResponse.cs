using Aw.Sindri.Core.Usage;

namespace Aw.Sindri.Features.ListUsageLimits;

/// <summary>How much of each provider Sindri can read is left.</summary>
/// <param name="Providers">One entry per provider; a provider Sindri has no reader for is not listed.</param>
public sealed record ListUsageLimitsResponse(IReadOnlyList<ProviderUsageLimit> Providers);
