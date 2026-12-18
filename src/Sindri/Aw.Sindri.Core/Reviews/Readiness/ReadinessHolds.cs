namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Who acts on each hold, and what they do. A code not listed gets its family's default.</summary>
public static class ReadinessHolds
{
    private static readonly Dictionary<string, (string Owner, string Next)> _known = new(StringComparer.Ordinal)
    {
        ["POLICY-INVALID"] = ("owner", "fix the readiness policy file"),
        ["BOT-POLICY-UNCONFIGURED"] = ("owner", "add the bot's account id and clean format to the readiness policy"),
        ["BOT-VERDICT-MISSING"] = ("author", "get an explicit clean bot review on this head"),
        ["BOT-VERDICT-OLD-COMMIT"] = ("author", "get the bot to review the current head"),
        ["BOT-VERDICT-CONTRADICTED"] = ("author", "address the bot's later findings"),
        ["PR-NOT-OPEN"] = ("author", "reopen the pull request"),
        ["PR-CONFLICTS"] = ("author", "resolve the merge conflicts"),
        ["PR-MERGEABILITY-UNKNOWN"] = ("forge", "read again once the forge computes mergeability"),
        ["THREADS-UNRESOLVED"] = ("author", "resolve every open review thread"),
        ["CHECK-REQUIRED-MISSING"] = ("author", "run the required check from its required App"),
        ["CHECK-REQUIRED-FAILING"] = ("author", "fix the failing required check"),
        ["CHECK-REQUIRED-PENDING"] = ("forge", "read again when the required check finishes"),
        ["CHECK-FAILING"] = ("author", "fix the failing check"),
        ["CHECK-POLICY-UNKNOWN"] = ("forge", "read the base branch's required checks again"),
        ["MERGE-BASE-UNREADABLE"] = ("forge", "read the pull request again"),
        ["PROOF-NOT-READ"] = ("forge", "read the merge base and the diff again, then the proof"),
        ["REVIEW-RECEIPT-UNAVAILABLE"] = ("lane", "wait for the review receipt store (position 03)"),
        ["REVIEW-RECEIPT-MISSING"] = ("reviewer", "run an independent review of this diff"),
        ["REVIEW-RECEIPT-STALE"] = ("reviewer", "review the current diff again"),
        ["REVIEW-AUTHORS-UNVERIFIED"] = ("owner", "decide how commits name their session (owner question q8)"),
        ["PROOF-READER-UNAVAILABLE"] = ("lane", "wait for the project proof reader (position 08)"),
        ["PROOF-SIBLING-ONLY"] = ("lane", "wait for the combined sibling audit (position 15)"),
        ["DIFF-UNREADABLE"] = ("forge", "read the diff again"),
        ["DECISION-UNRECORDED"] = ("owner", "free the Sindri home's disk or fix its permissions, then decide again"),
    };

    /// <summary>The hold for a code, with its owner and next action.</summary>
    /// <param name="code">The code.</param>
    /// <param name="detail">What was seen.</param>
    /// <returns>The hold.</returns>
    public static ReadinessHold For(string code, string detail)
    {
        ArgumentNullException.ThrowIfNull(code);
        var (owner, next) = _known.TryGetValue(code, out var known) ? known
            : code.StartsWith("FORGE-", StringComparison.Ordinal) ? ("forge", "read the pull request again")
            : code.StartsWith("PROOF-", StringComparison.Ordinal) ? ("author", "prove the requirement on this head")
            : ("owner", "look at the reason");
        return new ReadinessHold(code, owner, next, detail);
    }
}
