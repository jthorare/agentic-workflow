using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>How much of each provider was left.</summary>
/// <param name="At">When it was read.</param>
/// <param name="Limits">The figures.</param>
internal sealed record UsageSnapshot(DateTimeOffset At, UsageLimitsView Limits) : ISnapshot;
