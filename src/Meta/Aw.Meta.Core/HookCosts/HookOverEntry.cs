namespace Aw.Meta.Core.HookCosts;

/// <summary>One budget a hook is over in one session.</summary>
/// <param name="Session">The session.</param>
/// <param name="Hook">The hook.</param>
/// <param name="Key">The budget key (durationMs, outBytes, calls or watchdogKills).</param>
/// <param name="Value">What was observed: the p95 in milliseconds, the stdout bytes, the calls or the calls the watchdog ended.</param>
/// <param name="Limit">The budget.</param>
/// <param name="Flag">Whether an over flag file exists for it. Never for a hook that must always run: the safety group, a hook listed as mandatory, a hook seen to deny (exit 2); nor when another hook's flag already has the file name (&lt;session&gt;.&lt;hook&gt;).</param>
/// <param name="Since">When the check first saw it over.</param>
public sealed record HookOverEntry(string Session, string Hook, string Key, long Value, long Limit, bool Flag, DateTimeOffset Since)
{
    /// <summary>Whether the hooks' wrapper skips the hook in this session: its flag's first line is "enforce skip". True on every entry of a skipped hook.</summary>
    public bool Skipped { get; init; }

    /// <summary>Who holds the flag file name (&lt;session&gt;.&lt;hook&gt;) when it belongs to another hook of another session, as "hook H of session S"; null otherwise. The entry has no flag then.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? FlagHeldBy { get; init; }
}
