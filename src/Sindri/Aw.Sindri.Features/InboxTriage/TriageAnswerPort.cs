using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// The live <see cref="ITriageAnswerPort"/> (Boards PR 7): checks the run with <see cref="TriageAuthority"/>, reads the question's stored triage row, holds a high-risk question and delivers the answer of
/// a low-risk one through <see cref="QuestionDelivery"/>, as 'service:inbox-triage'. It sits beside the slices, not in one, because it joins the answer and the views (ARCH-SLICE-001).
/// </summary>
/// <param name="authority">Who may answer.</param>
/// <param name="views">Reads the triage row.</param>
/// <param name="delivery">Delivers the answer to the waiting run.</param>
internal sealed class TriageAnswerPort(TriageAuthority authority, IViewReader views, QuestionDelivery delivery) : ITriageAnswerPort
{
    /// <summary>The actor an answer by the triage carries.</summary>
    internal const string Actor = "service:inbox-triage";

    public async ValueTask<Result<TriageAnswered>> Answer(WorkflowRunId run, TriageAnswerAsk answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (await authority.Refusal(run, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var found = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, answer.Key, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } row)
        {
            return SindriErrors.TriageNotFound.With($"no question has the key '{answer.Key}' (fix: pass the key the trigger carries)");
        }

        if (row.State == TriageState.Settled)
        {
            return SindriErrors.TriageSettled.With($"the question '{answer.Key}' was answered already");
        }

        // why: a question the triage workflow asked itself is the owner's; the triage never answers its own
        if (TriageRules.IsTriageRun(row.Run))
        {
            return SindriErrors.AuthRefused.With("triage_answer: the 'inbox-triage' workflow does not answer its own questions");
        }

        // why: the stored risk decides, never the node's config; a held row, or a high-risk one the owner did not clear by reopening it, stays with the owner
        if (row.State == TriageState.Held || (row.Risk == TriageRisk.High && !row.OwnerCleared))
        {
            return new TriageAnswered(TriageOutcome.Held, row.Risk, Answer: null);
        }

        var delivered = await delivery.Deliver(new GraphAnswer(row.Run, row.Node, answer.Text, answer.Choice, Actor) { Item = row.Item }, expected: null, cancellationToken).ConfigureAwait(false);
        return delivered.IsError ? delivered.Error : new TriageAnswered(TriageOutcome.Answered, row.Risk, delivered.Value);
    }
}
