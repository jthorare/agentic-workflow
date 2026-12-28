using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>The checks on each input: the forge reading, the checks, the receipt and the proof.</summary>
public static partial class ReviewReadiness
{
    private static readonly string[] _bad = ["failure", "timed_out", "cancelled", "action_required", "startup_failure", "error"];

    private static IEnumerable<ReadinessHold> Forge(ObservedPull pull)
    {
        foreach (var gap in pull.Gaps)
        {
            yield return ReadinessHolds.For("FORGE-" + Kebab(gap.Kind), gap.Source + ": " + gap.Detail);
        }

        if (!pull.Complete && pull.Gaps.Count == 0)
        {
            yield return ReadinessHolds.For("FORGE-INCOMPLETE", "the reading says it is incomplete");
        }

        // why: core never relies on an adapter remembering to add a gap for these
        if (!pull.Required.Known)
        {
            yield return ReadinessHolds.For("CHECK-POLICY-UNKNOWN", "the base branch's required checks weren't read");
        }

        if (pull.Target.MergeBase is null)
        {
            yield return ReadinessHolds.For("MERGE-BASE-UNREADABLE", "the merge base wasn't read");
        }

        if (!pull.Target.Open)
        {
            yield return ReadinessHolds.For("PR-NOT-OPEN", "the pull request is closed or merged");
        }

        if (pull.Target.Mergeable is not { } mergeable)
        {
            yield return ReadinessHolds.For("PR-MERGEABILITY-UNKNOWN", "the forge hasn't computed mergeability");
        }
        else if (!mergeable)
        {
            yield return ReadinessHolds.For("PR-CONFLICTS", "the pull request has merge conflicts");
        }

        if (pull.UnresolvedThreads.Count > 0)
        {
            yield return ReadinessHolds.For("THREADS-UNRESOLVED", pull.UnresolvedThreads.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " open review threads");
        }
    }

    private const int PlainCap = 60;

    private static IEnumerable<ReadinessHold> Checks(ObservedPull pull)
    {
        var matched = new HashSet<ObservedPullCheck>();
        foreach (var required in pull.Required.Contexts)
        {
            var runs = pull.Checks.Where(c => string.Equals(c.Name, required.Context, StringComparison.Ordinal) && (required.AppId is null || c.AppId == required.AppId)).ToList();
            matched.UnionWith(runs);
            if (Required(required, runs) is { } hold)
            {
                yield return hold;
            }
        }

        foreach (var check in pull.Checks.Where(c => !matched.Contains(c) && IsBad(c.Conclusion)))
        {
            yield return ReadinessHolds.For("CHECK-FAILING", "'" + Plain(check.Name) + "' is " + Plain(check.Conclusion));
        }
    }

    private static ReadinessHold? Required(ObservedPullRequirement required, List<ObservedPullCheck> runs) =>
        runs.Count == 0 ? ReadinessHolds.For("CHECK-REQUIRED-MISSING", "no '" + Plain(required.Context) + "' from its required source")
        : runs.Exists(r => IsBad(r.Conclusion)) ? ReadinessHolds.For("CHECK-REQUIRED-FAILING", "'" + Plain(required.Context) + "' failed")
        : runs.Exists(r => string.Equals(r.Conclusion, "pending", StringComparison.Ordinal)) ? ReadinessHolds.For("CHECK-REQUIRED-PENDING", "'" + Plain(required.Context) + "' hasn't finished")
        : null;

    private static bool IsBad(string conclusion) => _bad.Contains(conclusion, StringComparer.Ordinal);

    /// <summary>Whether a receipt stands for the pull request as it is now: the decision would hold nothing against it.</summary>
    /// <param name="receipt">The newest receipt, or why it couldn't be read.</param>
    /// <param name="target">The pull request as the forge read it.</param>
    /// <param name="diff">The digest of its diff now.</param>
    /// <returns>True when the head counts as reviewed.</returns>
    public static bool Reviewed(Result<ReviewReceipt?> receipt, ObservedPullTarget target, string? diff)
    {
        ArgumentNullException.ThrowIfNull(target);
        return !Receipt(receipt, target, diff).Any();
    }

    private static IEnumerable<ReadinessHold> Receipt(Result<ReviewReceipt?> receipt, ObservedPullTarget target, string? diff)
    {
        if (receipt.IsError)
        {
            yield return ReadinessHolds.For("REVIEW-RECEIPT-UNAVAILABLE", receipt.Error.Code);
        }
        else if (receipt.Value is not { } r)
        {
            yield return ReadinessHolds.For("REVIEW-RECEIPT-MISSING", "no independent review receipt for this pull request");
        }
        else if (r.RepoId != target.RepoId || r.Number != target.Number || !Same(r.Head, target.Head) || !Same(r.MergeBase, target.MergeBase) || !Same(r.BaseTip, target.BaseTip) || !Same(r.DiffDigest, diff))
        {
            yield return ReadinessHolds.For("REVIEW-RECEIPT-STALE", "the receipt reviewed another head, base or diff");
        }
        else if (!r.AuthorsVerified)
        {
            yield return ReadinessHolds.For("REVIEW-AUTHORS-UNVERIFIED", "nothing yet proves the reviewer session authored no commit in the diff");
        }
    }

    private static bool Same(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.Ordinal);

    private static IEnumerable<ReadinessHold> Proof(Result<ProjectProof> proof)
    {
        if (proof.IsError)
        {
            yield return ReadinessHolds.For(proof.Error.Code == SindriErrors.ReadyProofNotRead.Code ? "PROOF-NOT-READ" : "PROOF-READER-UNAVAILABLE", proof.Error.Code);
            yield break;
        }

        foreach (var r in proof.Value.Requirements.Where(r => r.State != RequirementState.Verified))
        {
            yield return ReadinessHolds.For(ProofCode(r), r.Requirement + ": " + (r.Reason ?? r.State.ToString()));
        }
    }

    private static string ProofCode(RequirementProof r)
    {
        if (r.State == RequirementState.AssignedElsewhere)
        {
            return "PROOF-SIBLING-ONLY";
        }

        if (r.ReasonCode is { } code && Regex.IsMatch(code, "^[A-Z][A-Z-]*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)))
        {
            return code;
        }

        return r.State == RequirementState.Stale ? "PROOF-STALE" : r.State == RequirementState.Deferred ? "PROOF-DEFERRED" : "PROOF-MISSING";
    }

    // Forge text (a check's name or conclusion) without control or format characters, capped, so a hold never carries terminal escapes or bidi overrides.
    private static string Plain(string text)
    {
        var kept = new string([.. text.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)]);
        return kept.Length <= PlainCap ? kept : kept[..(PlainCap - 3)] + "...";
    }

    // PageLimit -> PAGE-LIMIT
    private static string Kebab(string kind) =>
        Regex.Replace(kind, "(?<=[a-z0-9])(?=[A-Z])", "-", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)).ToUpperInvariant();
}
