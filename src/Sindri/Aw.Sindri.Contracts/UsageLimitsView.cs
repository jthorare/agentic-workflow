namespace Aw.Sindri.Contracts;

/// <summary>GET /sindri/usage-limits.</summary>
/// <param name="Providers">One entry per provider Sindri can read.</param>
public sealed record UsageLimitsView(IReadOnlyList<UsageProviderView> Providers);
