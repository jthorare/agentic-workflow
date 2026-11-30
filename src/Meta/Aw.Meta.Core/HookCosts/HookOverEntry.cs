namespace Aw.Meta.Core.HookCosts;

/// <summary>One budget a hook is over in one session.</summary>
/// <param name="Session">The session.</param>
/// <param name="Hook">The hook.</param>
/// <param name="Key">The budget key (durationMs, outBytes or calls).</param>
/// <param name="Value">What was observed: the p95 in milliseconds, the stdout bytes or the calls.</param>
/// <param name="Limit">The budget.</param>
/// <param name="Flag">Whether an over flag file exists for it. Never for a hook that must always run: the safety group, a hook listed as mandatory, a hook seen to deny (exit 2).</param>
/// <param name="Since">When the check first saw it over.</param>
public sealed record HookOverEntry(string Session, string Hook, string Key, long Value, long Limit, bool Flag, DateTimeOffset Since);
