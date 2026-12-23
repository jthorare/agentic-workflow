using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Answers;

/// <summary>
/// Delivers a caller's answer to a workflow's question, after it checked that the caller may give it. The answer routes go through here, so <see cref="OwnerApproval"/> is one
/// switch for all of them. Two callers use <see cref="QuestionDelivery"/> directly: triage, which answers as a service only what it judged low risk itself, and a card reply,
/// whose callers (a person, a paired device, a session) may all approve.
/// </summary>
/// <param name="delivery">Delivers the answer.</param>
/// <param name="callers">The caller's class.</param>
/// <param name="views">Reads the triage row, which holds the question's risk.</param>
public sealed class CallerAnswers(QuestionDelivery delivery, ICallerContextAccessor callers, IViewReader views)
{
    /// <summary>Delivers the answer, or refuses a high-risk one ('SND-TRIAGE-001') before anything is stored when the caller may not approve.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="expected">The ledger sequence the question was asked at, or null for whichever is open.</param>
    /// <param name="cancellationToken">Stops the delivery.</param>
    /// <returns>The answer as it was recorded, or the refusal.</returns>
    public async ValueTask<Result<string>> Deliver(GraphAnswer answer, long? expected, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (OwnerApproval.Refusal(callers, "answering a high-risk question") is not null && await HighRisk(answer, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        return await delivery.Deliver(answer, expected, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>For a caller that may not approve: null when the stored triage row says low risk, else 'SND-TRIAGE-001' (or the read's error).</summary>
    private async ValueTask<Error?> HighRisk(GraphAnswer answer, CancellationToken cancellationToken)
    {
        var row = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, TriageRules.KeyOf(answer.Run, answer.Node, answer.Item), cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        return row.Value is { Risk: TriageRisk.Low }
            ? null
            : SindriErrors.TriageHighRisk.With(row.Value is null
                ? "the question's risk isn't known yet, so it is held for the person at the keyboard (fix: wait a moment and answer again, or answer from your own terminal, the app or a paired device)"
                : "a high-risk question is for the person at the keyboard (fix: answer it from your own terminal, the app or a paired device)");
    }
}
