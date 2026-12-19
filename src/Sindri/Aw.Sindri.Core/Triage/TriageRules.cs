using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.Triage;

/// <summary>
/// The pure triage rules (Boards PR 7, REQ-11). The risk is read from what the question says, never from a flag the asker sets: a question about a push, a merge, a deploy, a delete or extra usage is
/// <see cref="TriageRisk.High"/>, and so is one with a choice that names them. The match is on the word stems, so it holds a question it should not before it lets one through.
/// </summary>
public static class TriageRules
{
    private static readonly string[] _highRisk = ["push", "merg", "deploy", "delet", "extra usage", "extra-usage", "extra_usage", "forc", "releas", "publish", "drop", "reset", "rebas", "overwrit", "destroy", "wipe", "rm -", "revert", "spend", "prod"];

    /// <summary>Gets the risk of a question.</summary>
    /// <param name="texts">The question, its choices and anything else the asker wrote.</param>
    /// <returns>High when any text names a risky action; else low.</returns>
    public static TriageRisk RiskOf(IEnumerable<string?> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return texts.Any(static t => t is { Length: > 0 } && _highRisk.Any(word => t.Contains(word, StringComparison.OrdinalIgnoreCase))) ? TriageRisk.High : TriageRisk.Low;
    }

    /// <summary>Gets the risk of an 'ask_owner' question from everything its asker wrote; the view's fold and the dispatcher both call it, so they never disagree.</summary>
    /// <param name="question">The question's payload, as 'workflow.question' records it.</param>
    /// <returns>High when any of its texts names a risky action; else low.</returns>
    public static TriageRisk RiskOf(Events.WorkflowQuestionPayload question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return RiskOf([question.Question, question.Observed, question.Recommended, question.Tradeoff, .. question.Choices]);
    }

    /// <summary>The view key of a question's triage row: the id of its needs-you row, so the two join.</summary>
    /// <param name="run">The run that asks.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item, or null.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(WorkflowRunId run, NodeId node, int? item) => NeedsYouRowIds.WorkflowQuestion(run, node, item).Value;

    /// <summary>Whether the owner may take a row back for triage: only a held row. A settled row is answered, so there is nothing to reopen.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Null when it may reopen; else SND-TRIAGE-002 for a settled row and SND-TRIAGE-003 for an open one.</returns>
    public static Error? ReopenRefusal(InboxTriageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.State == TriageState.Held)
        {
            return null;
        }

        return row.State == TriageState.Settled
            ? SindriErrors.TriageSettled.With("the question was answered; rerun the workflow from a step to ask again")
            : SindriErrors.TriageNotHeld.With("the question is open for triage already");
    }
}
