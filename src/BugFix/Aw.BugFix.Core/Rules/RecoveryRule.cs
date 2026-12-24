using Aw.BugFix.Core.Errors;
using Aw.BugFix.Core.Ports;
using Aw.Kernel;

namespace Aw.BugFix.Core.Rules;

/// <summary>A recovered bug fix goes on in its new directory only.</summary>
public static class RecoveryRule
{
    /// <summary>Refuses a step that would add to a state directory that was recovered.</summary>
    /// <param name="ledger">The run ledger.</param>
    /// <param name="directory">The state directory.</param>
    /// <returns>Success, or AW-BUGFIX-026 naming the new directory.</returns>
    public static Result<Unit> NotRecovered(this IRunLedger ledger, string directory) =>
        ledger.RecoveredTo(directory) is { } target
            ? BugFixErrors.RecoveryRefused.With($"this bug fix was recovered into {target}; use --state {target}")
            : Results.Ok();
}
