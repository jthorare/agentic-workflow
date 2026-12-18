namespace Aw.Sindri.Core.Linear;

/// <summary>What <see cref="OnCallIntakeRules"/> decides for one polled Linear event (#5249).</summary>
public enum OnCallIntakeOutcome
{
    /// <summary>Ignore the event without starting a workflow or creating a decision.</summary>
    Skip = 0,

    /// <summary>Start the configured workflow (default 'bug-to-pr') with the fenced untrusted payload.</summary>
    Start = 1,

    /// <summary>Cannot decide safely (for example, ambiguous destination repo): ask the owner instead of guessing.</summary>
    Escalate = 2,
}
