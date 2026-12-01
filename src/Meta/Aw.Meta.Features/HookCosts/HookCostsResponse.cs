using Aw.Meta.Core.HookCosts;

namespace Aw.Meta.Features.HookCosts;

/// <summary>What the hooks cost: time and bytes per provider and hook, and where they stand against the budgets.</summary>
/// <param name="Sessions">How many session files were read.</param>
/// <param name="Records">How many records the rows sum.</param>
/// <param name="Skipped">The lines left out of the files read.</param>
/// <param name="Rows">One row per provider and hook, the most wall time first.</param>
/// <param name="Over">Every budget a hook is over now, in any session.</param>
/// <param name="Notices">The budget changes this run saw: each is reported once.</param>
public sealed record HookCostsResponse(int Sessions, int Records, HookCostSkips Skipped, IReadOnlyList<HookCostRow> Rows, IReadOnlyList<HookOverEntry> Over, IReadOnlyList<HookBudgetNotice> Notices);
