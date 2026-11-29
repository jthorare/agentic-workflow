using Aw.Judge.Core.Ids;

namespace Aw.Judge.Host.Commands;

/// <summary>The hook call that ran the judge (AW_HOOK_CALL, exported by the hook wrapper; issue 4256), read once by Compose.</summary>
/// <param name="Call">The hook call, or null when the variable is unset or isn't '&lt;session id&gt;:&lt;pid&gt;:&lt;t0&gt;'.</param>
internal sealed record CallingHook(HookCall? Call)
{
    /// <summary>The environment variable.</summary>
    internal const string Variable = "AW_HOOK_CALL";

    /// <summary>Reads AW_HOOK_CALL's value; a malformed one is dropped, never an error (the judge fails open).</summary>
    internal static CallingHook From(string? value) =>
        new(value is not null && HookCall.TryFrom(value, out var call) ? call : null);
}
