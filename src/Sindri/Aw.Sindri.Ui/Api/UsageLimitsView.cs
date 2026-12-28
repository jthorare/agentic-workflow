namespace Aw.Sindri.Ui.Api;

/// <summary>GET /sindri/usage-limits.</summary>
/// <param name="Providers">One entry per provider Sindri can read.</param>
internal sealed record UsageLimitsView(IReadOnlyList<UsageProviderView> Providers);
