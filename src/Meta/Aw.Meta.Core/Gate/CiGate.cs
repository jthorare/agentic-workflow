using Aw.Meta.Core.Config;
using Aw.Meta.Core.Github;

namespace Aw.Meta.Core.Gate;

/// <summary>Turns what GitHub says about a pull request into the steps of a CI gate record. A step's Log is the reason, not a file.</summary>
public static class CiGate
{
    /// <summary>The step name of the review decision.</summary>
    public const string ReviewStep = "review";

    /// <summary>The step name of the merge state.</summary>
    public const string MergeStateStep = "merge-state";

    /// <summary>The step name when no check on the head has passed (gate.checks "all").</summary>
    public const string ChecksStep = "checks";

    /// <summary>One step per check, then the review decision and the merge state.</summary>
    /// <param name="pull">The pull request's review decision and merge state.</param>
    /// <param name="checks">The checks that count.</param>
    /// <param name="rules">The team's gate settings; absent: required checks and an approval.</param>
    /// <returns>The steps; a check passes for bucket "pass" or "skipping" (GitHub's branch protection counts a skipped or neutral required check as passing), review for APPROVED and merge state for CLEAN.</returns>
    public static IReadOnlyList<GateStep> Steps(PrCiState pull, IReadOnlyList<RequiredCheck> checks, GateConfig? rules = null)
    {
        ArgumentNullException.ThrowIfNull(pull);
        ArgumentNullException.ThrowIfNull(checks);
        rules ??= GateConfig.Empty;
        var (allowed, detail) = Review(pull.ReviewDecision, pull.ChangesRequestedBy, rules.RequireApproval);
        return
        [
            .. CheckSteps(checks, rules.UsesAllChecks),
            new GateStep(ReviewStep, Verdict(allowed), detail),
            new GateStep(MergeStateStep, Verdict(pull.MergeState == "CLEAN"), pull.MergeState.Length == 0 ? "unknown" : pull.MergeState),
        ];
    }

    /// <summary>One step per check. With every check counted, one more failing step when none has passed: right after a push the workflows may not be registered yet, and skipped checks prove nothing.</summary>
    /// <param name="checks">The checks that count.</param>
    /// <param name="all">Whether every check on the head counts.</param>
    /// <returns>The steps.</returns>
    public static IReadOnlyList<GateStep> CheckSteps(IReadOnlyList<RequiredCheck> checks, bool all)
    {
        ArgumentNullException.ThrowIfNull(checks);
        checks = CiStanding.Current(checks);
        var steps = checks.Select(check => new GateStep(check.Name, Verdict(Passes(check)), Reason(check))).ToList();
        if (all && !checks.Any(check => string.Equals(check.Bucket, "pass", StringComparison.OrdinalIgnoreCase)))
        {
            steps.Add(new GateStep(ChecksStep, GateVerdict.Fail, "no check has passed on this head"));
        }

        return steps;
    }

    /// <summary>Whether the reviews allow a merge.</summary>
    /// <param name="decision">GitHub's review decision; empty when there is none.</param>
    /// <param name="changesRequestedBy">The reviewers asking for changes; null when the reviews were not read.</param>
    /// <param name="requireApproval">Whether the decision must be APPROVED; else only requested changes refuse.</param>
    /// <returns>The answer and the reason.</returns>
    public static (bool Ok, string Detail) Review(string decision, IReadOnlyList<string>? changesRequestedBy, bool requireApproval)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (requireApproval)
        {
            return (decision == "APPROVED", decision.Length == 0 ? "no review decision" : decision);
        }

        if (decision == "CHANGES_REQUESTED" || changesRequestedBy is null)
        {
            return (false, decision.Length == 0 ? "the reviews were not read" : decision);
        }

        return changesRequestedBy.Count == 0
            ? (true, "no changes requested (no approval needed)")
            : (false, "CHANGES_REQUESTED by " + string.Join(", ", changesRequestedBy));
    }

    /// <summary>The verdict of a set of steps.</summary>
    /// <param name="steps">The steps.</param>
    /// <returns>Pass when every step passed, else Fail.</returns>
    public static GateVerdict Overall(IReadOnlyList<GateStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        return steps.All(step => step.Verdict == GateVerdict.Pass) ? GateVerdict.Pass : GateVerdict.Fail;
    }

    /// <summary>Whether a gate record is a CI gate record: its one scope is <see cref="GateConfig.CiScope"/>.</summary>
    /// <param name="gate">The record.</param>
    /// <returns>True for a record gate-run wrote in ci mode.</returns>
    public static bool IsCiRecord(GateRecord gate)
    {
        ArgumentNullException.ThrowIfNull(gate);
        return gate.Scopes.Count == 1 && string.Equals(gate.Scopes[0], GateConfig.CiScope, StringComparison.Ordinal);
    }

    private static bool Passes(RequiredCheck check) =>
        !CiStanding.SkippedForDraft(check) && (string.Equals(check.Bucket, "pass", StringComparison.OrdinalIgnoreCase) || string.Equals(check.Bucket, "skipping", StringComparison.OrdinalIgnoreCase));

    private static GateVerdict Verdict(bool ok) => ok ? GateVerdict.Pass : GateVerdict.Fail;

    // The reason says which of pending, cancelled or failed a check is, whatever GitHub calls its state.
    private static string Reason(RequiredCheck check)
    {
        var word = check.Bucket.ToUpperInvariant() switch
        {
            "PENDING" => "pending",
            "CANCEL" => "cancelled",
            "FAIL" => "failed",
            "PASS" => check.State,
            _ => check.Bucket,
        };
        if (string.Equals(check.State, word, StringComparison.OrdinalIgnoreCase))
        {
            return check.State;
        }

        return string.Equals(check.State, check.Bucket, StringComparison.OrdinalIgnoreCase) ? word : $"{check.State} ({word})";
    }
}
