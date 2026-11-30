namespace Aw.Meta.Core.HookCosts;

/// <summary>One change of a hook's standing against a budget in one session. A notice is made once, by the check that sees the change.</summary>
/// <param name="Session">The session.</param>
/// <param name="Hook">The hook.</param>
/// <param name="Key">The budget key.</param>
/// <param name="Over">True when the hook went over the budget, false when it came back under it.</param>
/// <param name="Value">What was observed.</param>
/// <param name="Limit">The budget.</param>
/// <param name="Text">The notice: the hook, the observed value against the budget and the setting to change.</param>
public sealed record HookBudgetNotice(string Session, string Hook, string Key, bool Over, long Value, long Limit, string Text);
