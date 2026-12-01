namespace Aw.Meta.Core.HookCosts;

/// <summary>What one hook shows for one budget key in one session.</summary>
/// <param name="Hook">The hook.</param>
/// <param name="Key">The budget key.</param>
/// <param name="Value">What was observed.</param>
/// <param name="Limit">The budget; null when the hook has none for this key.</param>
/// <param name="Mandatory">Whether the hook must always run, so it never gets an over flag.</param>
internal sealed record HookMeasure(string Hook, string Key, long Value, long? Limit, bool Mandatory)
{
    internal bool IsOver => Limit is { } limit && Value > limit;
}
