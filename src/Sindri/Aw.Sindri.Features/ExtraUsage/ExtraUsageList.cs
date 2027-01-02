namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>The launches at the daily cap.</summary>
/// <param name="Asks">One row per launch, the oldest ask first.</param>
public sealed record ExtraUsageList(IReadOnlyList<ExtraUsageRow> Asks);
