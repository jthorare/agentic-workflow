namespace Aw.Meta.Core.HookCosts;

/// <summary>What the budget check keeps between runs (meta/hook-costs/state.json).</summary>
/// <param name="CheckedAt">When the last check began; null before the first.</param>
/// <param name="Over">Every budget a hook was over then.</param>
internal sealed record HookBudgetState(DateTimeOffset? CheckedAt, IReadOnlyList<HookOverEntry> Over)
{
    internal static HookBudgetState Empty { get; } = new(CheckedAt: null, []);

    /// <summary>The file each session with a budget over was judged from. A session whose file still looks the same is not read again.</summary>
    internal IReadOnlyList<HookSessionMark> Sessions { get; init; } = [];

    /// <summary>A fingerprint of the budget settings of the hooks in <see cref="Sessions"/>; null when none were kept.</summary>
    internal string? Budgets { get; init; }
}
