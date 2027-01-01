using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>How much of each provider was left.</summary>
/// <param name="At">When it was read.</param>
/// <param name="Limits">The figures.</param>
#pragma warning disable MA0182 // why: only the tests use it until the tabs do, in the next commit
internal sealed record UsageSnapshot(DateTimeOffset At, UsageLimitsView Limits) : ISnapshot;
#pragma warning restore MA0182
