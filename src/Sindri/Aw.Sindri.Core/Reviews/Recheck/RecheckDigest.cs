using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Core.Reviews.Recheck;

/// <summary>
/// The digest of one decision as people see it (issue 5222, PR 14): the canonical target, the sorted reasons, the proof
/// references and the verdict. Poll times, reading digests and each hold's free-text detail are left out, so re-reading an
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
        Line(b, $"target|{decision.RepoId}|{decision.Number}|{decision.BaseTip}|{decision.MergeBase}|{decision.Head}|{decision.DiffDigest}|{decision.PolicyRevision}");
        Line(b, $"ready|{decision.Ready}");
        // why: a hold's detail is plain text for people (counts, names); the code, owner and next action are the reason
        foreach (var hold in decision.Holds.OrderBy(h => h.Code, StringComparer.Ordinal).ThenBy(h => h.Owner, StringComparer.Ordinal))
        {
            Line(b, $"hold|{hold.Code}|{hold.Owner}|{hold.NextAction}");
        }

        Line(b, $"verdict|{decision.BotVerdict?.ReviewKey}|{decision.BotVerdict?.Commit}|{decision.BotVerdict?.BodyDigest}");
        if (proof is null)
        {
            Line(b, $"proof-unread");
        }
        else
        {
            Line(b, $"proof|{proof.ScopeDigest}|{proof.AmendmentDigest}");
            foreach (var r in proof.Requirements.OrderBy(r => r.Requirement, StringComparer.Ordinal))
            {
                Line(b, $"requirement|{r.Requirement}|{r.State}|{r.ReasonCode}|{string.Join(',', r.ArtifactDigests.Order(StringComparer.Ordinal))}");
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
    }

    private static void Line(StringBuilder b, FormattableString text) => b.Append(text.ToString(CultureInfo.InvariantCulture)).Append('\n');
}
