using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// Decides review readiness once, from one set of inputs (issue 5222, PR 2). Any input that is unreadable, incomplete, stale or
/// missing is a hold; ready means no hold at all. Pure: the same inputs always give the same decision. The checks on each input
/// live in ReviewReadiness.Checks.cs.
/// </summary>
public static partial class ReviewReadiness
{
    /// <summary>Decides.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <returns>The decision with one hold per code, sorted by code.</returns>
    public static ReadinessDecision Decide(ReadinessInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var holds = new List<ReadinessHold>();
        var pull = inputs.Observation;
        holds.AddRange(Forge(pull));
        holds.AddRange(Checks(pull));
        var verdict = Verdict(inputs.Policy, pull, holds);
        holds.AddRange(Receipt(inputs.Receipt, pull.Target, inputs.DiffDigest));
        holds.AddRange(Proof(inputs.Proof));
        if (inputs.DiffDigest is null)
        {
            holds.Add(ReadinessHolds.For("DIFF-UNREADABLE", "the diff couldn't be read whole"));
        }

        var merged = holds.GroupBy(h => h.Code, StringComparer.Ordinal)
            .Select(g => g.First() with { Detail = string.Join("; ", g.Select(h => h.Detail).Distinct(StringComparer.Ordinal)) })
            .OrderBy(h => h.Code, StringComparer.Ordinal)
            .ToList();
        var t = pull.Target;
        var revision = inputs.Policy.IsSuccess ? inputs.Policy.Value.Revision : -1;
        return new ReadinessDecision(InputDigest(inputs), t.RepoId, t.Number, t.BaseTip, t.MergeBase, t.Head, inputs.DiffDigest, revision, merged.Count == 0, merged, pull.Digest, verdict, inputs.At);
    }

    private static BotVerdictEvidence? Verdict(Result<ReadinessPolicy> policy, ObservedPull pull, List<ReadinessHold> holds)
    {
        if (policy.IsError)
        {
            holds.Add(ReadinessHolds.For("POLICY-INVALID", policy.Error.Code));
            return null;
        }

        var (clean, hold) = BugbotVerdict.Evaluate(policy.Value, pull);
        if (hold is not null)
        {
            holds.Add(hold);
        }

        return clean;
    }

    // why: every input that can change the decision is in the digest, so the same digest always means the same decision
    private static string InputDigest(ReadinessInputs inputs)
    {
        var b = new StringBuilder();
        var t = inputs.Observation.Target;
        Line(b, $"target|{t.RepoId}|{t.Number}|{t.BaseTip}|{t.MergeBase}|{t.Head}");
        if (inputs.Policy.IsSuccess)
        {
            var policy = inputs.Policy.Value;
            Line(b, $"policy|{policy.Revision}|{string.Join(',', policy.BotAccountIds)}|{string.Join('\u001f', policy.CleanFormats)}");
        }
        else
        {
            Line(b, $"policy-error|{inputs.Policy.Error.Code}");
        }

        DigestObservation(b, inputs.Observation);
        Line(b, $"diff|{inputs.DiffDigest}");
        if (inputs.Receipt.IsSuccess)
        {
            Line(b, $"receipt|{inputs.Receipt.Value?.Digest}");
        }
        else
        {
            Line(b, $"receipt-error|{inputs.Receipt.Error.Code}");
        }

        DigestProof(b, inputs.Proof);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
    }

    // why: the forge's digest covers what was read, never what couldn't be, so the gaps go in too
    private static void DigestObservation(StringBuilder b, ObservedPull observation)
    {
        Line(b, $"observation|{observation.Digest}|{observation.Complete}");
        foreach (var gap in observation.Gaps)
        {
            Line(b, $"gap|{gap.Kind}|{gap.Source}|{gap.Detail}");
        }
    }

    private static void DigestProof(StringBuilder b, Result<ProjectProof> proof)
    {
        if (proof.IsError)
        {
            Line(b, $"proof-error|{proof.Error.Code}");
            return;
        }

        Line(b, $"proof|{proof.Value.ScopeDigest}|{proof.Value.AmendmentDigest}");
        foreach (var r in proof.Value.Requirements)
        {
            Line(b, $"requirement|{r.Requirement}|{r.State}|{r.ReasonCode}|{string.Join(',', r.ArtifactDigests)}");
        }
    }

    private static void Line(StringBuilder b, FormattableString text) =>
        b.Append(text.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
}
