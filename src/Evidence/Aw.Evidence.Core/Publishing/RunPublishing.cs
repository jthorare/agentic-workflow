using Aw.Evidence.Core.Guard;
using Aw.Evidence.Core.Runs;

namespace Aw.Evidence.Core.Publishing;

/// <summary>Plans publishing a run. Runs use seeded or scrubbed data, so uploads are never blocked on provenance.</summary>
public static class RunPublishing
{
    /// <summary>Builds the plan.</summary>
    /// <param name="summary">The run.</param>
    /// <param name="claimed">The provenance the caller claims for the local database.</param>
    /// <param name="hasLinearIssue">Whether a Linear issue was named.</param>
    /// <returns>The plan.</returns>
    public static RunPublishPlan Plan(RunSummary summary, DbProvenance claimed, bool hasLinearIssue)
    {
        var provenance = ProvenanceRules.Effective(summary.Host, claimed);
        var question = $"Publish UI evidence for run {summary.RunId.Value}: {Status(hasLinearIssue)}";
        var files = summary.Steps.Select(static s => s.Screenshot).ToList();
        return new RunPublishPlan(provenance, question, hasLinearIssue, files, Note: null, EvidenceComment.Render(summary, note: null, new Dictionary<string, string>(StringComparer.Ordinal)));
    }

    private static string Status(bool hasLinearIssue) =>
        hasLinearIssue ? "Linear upload allowed." : "no Linear issue was given (no Linear upload).";
}
