using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The digest of one decision as people see it (issue 5222, PR 14): the canonical target, the sorted reasons, the proof
/// references (requirement, state, owner, pull request, reason, artifacts) and the verdict. Fields are length-prefixed. Poll times, reading digests and each hold's free-text detail are left out, so re-reading an
/// unchanged pull request gives the same digest and emits nothing.
/// </summary>
public static class RecheckDigest
{
    /// <summary>The digest.</summary>
    /// <param name="decision">The readiness decision.</param>
    /// <param name="proof">The project proof the decision read, or null when it couldn't be read.</param>
    /// <returns>Lowercase hex sha256.</returns>
    public static string Of(ReadinessDecision decision, ProjectProof? proof)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var b = new StringBuilder();
        Line(b, "target", Inv(decision.RepoId), Inv(decision.Number), decision.BaseTip, decision.MergeBase, decision.Head, decision.DiffDigest, Inv(decision.PolicyRevision));
        Line(b, "ready", decision.Ready ? "1" : "0");
        // why: a hold's detail is plain text for people (counts, names); the code, owner and next action are the reason
        foreach (var hold in decision.Holds.OrderBy(h => h.Code, StringComparer.Ordinal).ThenBy(h => h.Owner, StringComparer.Ordinal).ThenBy(h => h.NextAction, StringComparer.Ordinal))
        {
            Line(b, "hold", hold.Code, hold.Owner, hold.NextAction);
        }

        var bot = decision.BotVerdict;
        Line(b, "verdict", bot is null ? null : Inv(bot.ReviewKey), bot?.Commit, bot?.BodyDigest);
        if (proof is null)
        {
            Line(b, "proof-unread");
        }
        else
        {
            Line(b, "proof", proof.ScopeDigest, proof.AmendmentDigest);
            foreach (var r in proof.Requirements.OrderBy(r => r.Requirement, StringComparer.Ordinal))
            {
                Line(b, "requirement", [r.Requirement, r.State.ToString(), r.Owner, r.PullLink, r.ReasonCode, .. r.ArtifactDigests.Order(StringComparer.Ordinal)]);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
    }

    // why: every field is length-prefixed ("-" for null), so no separator inside a field can make two inputs hash alike
    private static void Line(StringBuilder b, string kind, params string?[] fields)
    {
        _ = b.Append(kind).Append(':').Append(Inv(fields.Length));
        foreach (var field in fields)
        {
            _ = field is null ? b.Append("|-") : b.Append('|').Append(Inv(field.Length)).Append(':').Append(field);
        }

        _ = b.Append('\n');
    }

    private static string Inv(long value) => value.ToString(CultureInfo.InvariantCulture);
}
