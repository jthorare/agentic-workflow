using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.Triage;

/// <summary>
/// The pure triage rules (Boards PR 7, REQ-11). The risk comes from two facts, and either can make a question <see cref="TriageRisk.High"/>. First, the verb the asking node declares it will take once
/// answered (<see cref="Events.WorkflowQuestionPayload.Action"/>): a verb not in the short harmless list is high-risk, so an unknown verb fails closed. Second, what the question says: a push, a merge, a deploy,
/// a delete or extra usage in any of its texts. There is no flag the asker can set to say "low". The text match is on word stems, so it holds a question it should not before it lets one through.
/// </summary>
public static class TriageRules
{
    /// <summary>The slug of the workflow the owner activates to let triage answer.</summary>
    public const string TriageWorkflowSlug = "inbox-triage";

    // why: a closed list of verbs known to leave nothing outside the box and destroy nothing; every other verb, spelled any way, is the owner's
    private static readonly HashSet<string> _harmlessActions = new(["comment", "label", "note", "record", "report", "read", "review", "answer", "triage", "retry", "rerun", "continue", "skip"], StringComparer.Ordinal);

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
        if (question.Action is { Length: > 0 } action && (string.IsNullOrWhiteSpace(action) || !_harmlessActions.Contains(action.Trim().ToLowerInvariant())))
        {
            return TriageRisk.High;
        }

        return RiskOf([question.Question, question.Observed, question.Recommended, question.Tradeoff, .. question.Choices]);
    }

    /// <summary>Whether a run is a run of the 'inbox-triage' workflow itself, whose questions are the owner's: triage must never answer its own.</summary>
    /// <param name="run">The run that asks.</param>
    /// <returns>True for a run of 'inbox-triage' at any revision.</returns>
    public static bool IsTriageRun(WorkflowRunId run) => run.Value.StartsWith(TriageWorkflowSlug + "@", StringComparison.Ordinal);

    /// <summary>The view key of a question's triage row: the id of its needs-you row, so the two join.</summary>
    /// <param name="run">The run that asks.</param>
    /// <param name="node">The 'ask_owner' node.</param>
    /// <param name="item">The loop item, or null.</param>
    /// <returns>The key.</returns>
    public static string KeyOf(WorkflowRunId run, NodeId node, int? item) => NeedsYouRowIds.WorkflowQuestion(run, node, item).Value;

    /// <summary>Whether a row may be taken back for triage: only a held row that is not high-risk. A high-risk question stays in NeedsYou, where a person or an agent session answers it. A settled row is answered, so there is nothing to reopen.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Null when it may reopen; else SND-TRIAGE-001 for a high-risk row, SND-TRIAGE-002 for a settled row and SND-TRIAGE-003 for an open one.</returns>
    public static Error? ReopenRefusal(InboxTriageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.State == TriageState.Held)
        {
            // why: triage never answers a high-risk question, so reopening it would hand it to automation; it stays in the NeedsYou queue
            return row.Risk == TriageRisk.High
                ? SindriErrors.TriageHighRisk.With("a high-risk question stays with the owner and triage never answers it (fix: answer it from your NeedsYou queue)")
                : null;
        }

        return row.State == TriageState.Settled
            ? SindriErrors.TriageSettled.With("the question was answered; rerun the workflow from a step to ask again")
            : SindriErrors.TriageNotHeld.With("the question is open for triage already");
    }
}
