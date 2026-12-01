namespace Aw.Meta.Core.HookCosts;

/// <summary>What one session file holds.</summary>
/// <param name="Records">The records, in file order.</param>
/// <param name="Skips">The lines left out.</param>
public sealed record HookCostBatch(IReadOnlyList<HookCostRecord> Records, HookCostSkips Skips);
