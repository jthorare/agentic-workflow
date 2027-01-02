namespace Aw.Sindri.Contracts.Quota;

/// <summary>GET /sindri/quota/extra-usage: the open launches at the daily cap, the oldest ask first.</summary>
/// <param name="Asks">Asks, as served.</param>
public sealed record ExtraUsageListView(IReadOnlyList<ExtraUsageView> Asks);
