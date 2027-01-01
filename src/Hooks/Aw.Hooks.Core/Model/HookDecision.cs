namespace Aw.Hooks.Core.Model;

/// <summary>Normalized decision produced by a hook handler or bridged script.</summary>
public sealed record HookDecision
{
    /// <summary>The permission verdict.</summary>
    public required HookVerdict Verdict { get; init; }

    /// <summary>Human- and agent-readable explanation for a deny or ask verdict.</summary>
    public string? Reason { get; init; }

    /// <summary>Context text injected into the agent turn.</summary>
    public string? AdditionalContext { get; init; }

    /// <summary>Optional system message displayed to the user.</summary>
    public string? SystemMessage { get; init; }

    /// <summary>Rewritten shell command when a rewriter modifies 'updatedInput.command'.</summary>
    public string? UpdatedCommand { get; init; }

    /// <summary>Serialized JSON object for 'hookSpecificOutput.updatedInput', when present.</summary>
    public string? UpdatedInputJson { get; init; }

    /// <summary>Plain-text stdout emitted by a script (e.g. git-context on SessionStart).</summary>
    public string? PlainTextOutput { get; init; }

    /// <summary>Non-blocking stderr captured from a script.</summary>
    public string? StderrText { get; init; }

    /// <summary>Raw JSON object emitted by a bridged script on stdout, when valid JSON.</summary>
    public string? RawJsonOutput { get; init; }

    /// <summary>True when the decision was synthesized by a fail-open fallback.</summary>
    public bool IsFailOpen { get; init; }

    /// <summary>Allowlisted fail-open cause when <see cref="IsFailOpen"/> is true.</summary>
    public string? FailOpenCause { get; init; }

    /// <summary>True when a bridged script exited with status 2.</summary>
    public bool ExitedTwo { get; init; }

    /// <summary>Creates a neutral allow decision with no side output.</summary>
    /// <returns>A neutral allow decision.</returns>
    public static HookDecision NeutralAllow() => new() { Verdict = HookVerdict.Allow };

    /// <summary>Creates a deny decision with <paramref name="reason"/>.</summary>
    /// <param name="reason">The deny explanation.</param>
    /// <returns>A deny decision.</returns>
    public static HookDecision Deny(string reason) => new() { Verdict = HookVerdict.Deny, Reason = reason, ExitedTwo = true };

    /// <summary>Creates an isolated fail-open allow decision with an allowlisted cause.</summary>
    /// <param name="cause">The allowlisted fail-open cause word.</param>
    /// <returns>A fail-open allow decision.</returns>
    public static HookDecision FailOpen(string cause) => new()
    {
        Verdict = HookVerdict.Allow,
        IsFailOpen = true,
        FailOpenCause = FailOpenCauses.Sanitize(cause),
    };
}
