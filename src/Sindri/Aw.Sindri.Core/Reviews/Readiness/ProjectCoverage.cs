namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Joins the frozen brief's requirements to their proof for one exact target (issue 5222, position 08). Pure. Each active
/// requirement gets one row, in the brief's order; proof for an id the brief doesn't hold is ignored. Only Verified
/// satisfies: a sibling assignment is AssignedElsewhere until the sibling merges with its own proof, and a deferral counts
/// only when a person approved it.
/// </summary>
public static class ProjectCoverage
{
    /// <summary>Computes the project proof.</summary>
    /// <param name="request">The exact target.</param>
    /// <param name="brief">The frozen brief.</param>
    /// <param name="entries">The proof entries.</param>
    /// <returns>One row per brief requirement, in the brief's order.</returns>
    public static ProjectProof Compute(ProjectProofRequest request, ProjectBrief brief, IReadOnlyList<ProofEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(entries);
        var drifted = !string.Equals(brief.ScopeDigest, brief.ApprovedSourceDigest, StringComparison.Ordinal);
        var rows = brief.Requirements.Select(r => drifted
            ? Row(r, Verdict.Hold(RequirementState.Stale, "SCOPE-DRIFT", $"The frozen brief {brief.ScopeDigest} is behind the approved source {brief.ApprovedSourceDigest}; freeze the amendment first."))
            : Judge(request, brief, r, [.. entries.Where(e => string.Equals(e.Requirement, r.Requirement, StringComparison.Ordinal))]));
        return new ProjectProof(brief.ScopeDigest, brief.AmendmentDigest, [.. rows]);
    }

    private static RequirementProof Judge(ProjectProofRequest request, ProjectBrief brief, BriefRequirement requirement, List<ProofEntry> entries)
    {
        if (requirement.Deferral is { } deferral)
        {
            return IsPerson(deferral.ApprovedBy)
                ? Row(requirement, Verdict.Hold(RequirementState.Deferred, "PROOF-DEFERRED", deferral.Reason))
                : Row(requirement, Verdict.Hold(RequirementState.Missing, "PROOF-DEFERRAL-UNAPPROVED", "Only a person can approve a deferral; this one has no human approver."));
        }

        var judged = entries.Where(static e => e.Origin != ProofOrigin.AssignedSibling).Select(e => Proof(request, brief, requirement, e)).ToList();

        // Any failing proof at this head (or a merged sibling's) holds, even beside a passing one: no "latest wins", since a
        // proof entry carries no time to order by. A failure at another head is only stale and doesn't hold.
        if (judged.FirstOrDefault(static p => string.Equals(p.ReasonCode, "PROOF-FAILED", StringComparison.Ordinal)) is { } failed)
        {
            return failed;
        }

        if (judged.FirstOrDefault(static p => p.State == RequirementState.Verified) is { } verified)
        {
            return verified;
        }

        if (judged.Count > 0)
        {
            return judged.OrderBy(static p => Severity(p.ReasonCode)).First();
        }

        return entries.FirstOrDefault(static e => e.Origin == ProofOrigin.AssignedSibling) is { } assigned
            ? Row(requirement, new Verdict(RequirementState.AssignedElsewhere, assigned.PullLink, Artifacts: [], "PROOF-SIBLING-ONLY", $"Assigned to {assigned.PullLink}, which hasn't merged with its own proof."))
            : Row(requirement, Verdict.Hold(RequirementState.Missing, "PROOF-MISSING", "No proof names this requirement."));
    }

    private static RequirementProof Proof(ProjectProofRequest request, ProjectBrief brief, BriefRequirement requirement, ProofEntry entry)
    {
        var (state, code, reason) = Problem(request, brief, entry);
        return Row(requirement, new Verdict(state, entry.PullLink, state == RequirementState.Verified ? entry.ArtifactDigests : [], code, reason));
    }

    private static (RequirementState State, string? Code, string? Reason) Problem(ProjectProofRequest request, ProjectBrief brief, ProofEntry entry)
    {
        if (!string.Equals(entry.ScopeDigest, brief.ScopeDigest, StringComparison.Ordinal))
        {
            return (RequirementState.Stale, "SCOPE-DRIFT", $"The proof was taken under {entry.ScopeDigest}, not the frozen brief {brief.ScopeDigest}.");
        }

        if (entry.Origin == ProofOrigin.ThisPull && !string.Equals(entry.Head, request.Head, StringComparison.Ordinal))
        {
            return (RequirementState.Stale, "PROOF-STALE-HEAD", $"The proof ran on {entry.Head}, not the head {request.Head}.");
        }

        if (entry.Origin == ProofOrigin.ThisPull && !string.Equals(entry.MergeBase, request.MergeBase, StringComparison.Ordinal))
        {
            return (RequirementState.Stale, "PROOF-STALE-BASE", $"The proof ran against {entry.MergeBase}, not the merge base {request.MergeBase}.");
        }

        if (!entry.Passed)
        {
            return (RequirementState.Missing, "PROOF-FAILED", "The check that produced this proof did not pass.");
        }

        if (!entry.Readable)
        {
            return (RequirementState.Missing, "PROOF-UNREADABLE", "A reviewer can't read the proof's artifacts.");
        }

        return entry.ArtifactDigests.Count == 0
            ? (RequirementState.Missing, "PROOF-MISSING", "The proof lists no artifacts.")
            : (RequirementState.Verified, null, null);
    }

    // With several proofs and none verified, the worst one is reported: failed, then stale, then unreadable, then missing.
    private static int Severity(string? code) => code switch
    {
        "PROOF-FAILED" => 0,
        "SCOPE-DRIFT" or "PROOF-STALE-HEAD" or "PROOF-STALE-BASE" => 1,
        "PROOF-UNREADABLE" => 2,
        _ => 3,
    };

    private static bool IsPerson(string actor) =>
        actor.StartsWith("human:", StringComparison.Ordinal) && actor.Length > "human:".Length && !string.IsNullOrWhiteSpace(actor["human:".Length..]);

    private static RequirementProof Row(BriefRequirement requirement, Verdict verdict) =>
        new(requirement.Requirement, verdict.State, requirement.Owner, verdict.Pull, verdict.Artifacts, verdict.Code, verdict.Reason);

    private readonly record struct Verdict(RequirementState State, string? Pull, IReadOnlyList<string> Artifacts, string? Code, string? Reason)
    {
        public static Verdict Hold(RequirementState state, string code, string reason) => new(state, Pull: null, Artifacts: [], code, reason);
    }
}
