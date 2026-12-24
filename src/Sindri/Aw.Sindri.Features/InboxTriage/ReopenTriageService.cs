using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// A person or an agent session puts a held question back for triage (Boards PR 7) and queues a new triage attempt for it. A high-risk question doesn't reopen (SND-TRIAGE-001): SND-AUTH-002 for a caller that is neither a person nor an agent session, SND-TRIAGE-004 for an unknown key, SND-TRIAGE-002 for a question answered already and
/// SND-TRIAGE-003 for one that is open for triage. Only a held row reopens. The reopen is 'triage.reopened' in the ledger; the view folds it, and the next attempt's dispatch waits for that fold.
/// </summary>
/// <param name="callers">The caller.</param>
/// <param name="views">Reads the row.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the event.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="scheduler">Queues the new triage attempt.</param>
internal sealed class ReopenTriageService(ICallerContextAccessor callers, IViewReader views, HeldLease held, ILedgerStore ledger, EventFactory events, IInboxTriageScheduler scheduler) : IService<ReopenTriageRequest, ReopenTriageResponse>
{
    public async ValueTask<Result<ReopenTriageResponse>> Handle(ReopenTriageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Reopening a question for triage") is { } refused)
        {
            return refused;
        }

        var found = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, request.Key, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } row)
        {
            return SindriErrors.TriageNotFound.With($"no question has the key '{request.Key}'");
        }

        if (TriageRules.ReopenRefusal(row) is { } refusal)
        {
            return refusal;
        }

        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var appended = await ledger.Append(events.Entry(EventTypes.TriageReopened, new TriageReopened(request.Key), string.Create(CultureInfo.InvariantCulture, $"{EventTypes.TriageReopened}:{request.Key}:{row.Attempt}")), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        // why: the dispatcher waits for the view to reach this attempt, so queuing before the projector folds the reopen is safe
        scheduler.Schedule(new WorkflowQuestionPayload(row.Run, row.Node, row.Question, row.Choices, Default: null, TimeoutAt: null, By: "service:triage") { Item = row.Item }, row.Attempt + 1);
        return new ReopenTriageResponse(request.Key, TriageState.Open);
    }
}
