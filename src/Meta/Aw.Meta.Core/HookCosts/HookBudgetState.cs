namespace Aw.Meta.Core.HookCosts;

/// <summary>What the budget check keeps between runs (meta/hook-costs/state.json).</summary>
/// <param name="CheckedAt">When the last check began; null before the first.</param>
/// <param name="Over">Every budget a hook was over then.</param>
internal sealed record HookBudgetState(DateTimeOffset? CheckedAt, IReadOnlyList<HookOverEntry> Over)
{
    internal static HookBudgetState Empty { get; } = new(CheckedAt: null, []);
}
