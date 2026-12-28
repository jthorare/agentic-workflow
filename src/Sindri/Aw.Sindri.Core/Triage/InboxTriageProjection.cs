using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Triage;

/// <summary>
/// Folds the question events into the 'inbox-triage' view (views.db 0021): a question is Open when it is low-risk and Held when it is high-risk, an answer settles it (whoever gave it), and the owner's
/// 'triage.reopened' puts a low-risk Held row back to Open and counts one more attempt. A high-risk row never reopens: the triage workflow never answers it. A reopen of a row that is not Held changes nothing, so a replay cannot undo a settle.
/// </summary>
/// <param name="events">Reads the payloads through the package's AwJson options.</param>
internal sealed class InboxTriageProjection(EventFactory events) : IProjection
{
    private static readonly HashSet<string> _types = [EventTypes.WorkflowQuestion, EventTypes.WorkflowAnswered, EventTypes.TriageReopened];

    public IReadOnlyList<string> Views => [ViewNames.InboxTriage];

    public bool Handles(string eventType) => _types.Contains(eventType);

    public async ValueTask<Result<Unit>> Apply(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(rows);
        return recorded.Envelope.Type switch
        {
            EventTypes.WorkflowQuestion => await Asked(recorded, rows, cancellationToken).ConfigureAwait(false),
            EventTypes.WorkflowAnswered => await Answered(recorded, rows, cancellationToken).ConfigureAwait(false),
            EventTypes.TriageReopened => await Reopened(recorded, rows, cancellationToken).ConfigureAwait(false),
            _ => Unit.Value,
        };
    }

    private async ValueTask<Result<Unit>> Asked(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var payload = events.Payload<WorkflowQuestionPayload>(recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var risk = TriageRules.RiskOf(p);
        var row = new InboxTriageRow(p.Run, p.Node, p.Item, risk == TriageRisk.High ? TriageState.Held : TriageState.Open, risk, p.Question, p.Choices, AnsweredBy: null, recorded.Envelope.OccurredAt);
        return await rows.Put(ViewNames.InboxTriage, TriageRules.KeyOf(p.Run, p.Node, p.Item), row, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Answered(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var payload = events.Payload<WorkflowAnsweredPayload>(recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        var p = payload.Value;
        var at = recorded.Envelope.OccurredAt;
        return await Edit(rows, TriageRules.KeyOf(p.Run, p.Node, p.Item), row => row with { State = TriageState.Settled, AnsweredBy = p.By, UpdatedAt = at }, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Reopened(LedgerEvent recorded, IViewRows rows, CancellationToken cancellationToken)
    {
        var payload = events.Payload<TriageReopened>(recorded);
        var at = recorded.Envelope.OccurredAt;
        return payload.IsError
            ? payload.Error
            : await Edit(rows, payload.Value.Key, row => row is { State: TriageState.Held, Risk: TriageRisk.Low } ? row with { State = TriageState.Open, Attempt = row.Attempt + 1, UpdatedAt = at } : row, cancellationToken).ConfigureAwait(false);
    }

    // a question the view doesn't hold (it predates the view, or the node is not an ask) is skipped
    private static async ValueTask<Result<Unit>> Edit(IViewRows rows, string key, Func<InboxTriageRow, InboxTriageRow> fold, CancellationToken cancellationToken)
    {
        var held = await rows.Get<InboxTriageRow>(ViewNames.InboxTriage, key, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        return held.Value is null ? Unit.Value : await rows.Put(ViewNames.InboxTriage, key, fold(held.Value), cancellationToken).ConfigureAwait(false);
    }
}
