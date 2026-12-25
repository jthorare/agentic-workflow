using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.FocusSession;

/// <summary>Focuses a live session's terminal for the owner (collector spec CA-4, CO-4a).</summary>
internal sealed class FocusSessionService(ISessionSnapshot snapshot, ISessionFocuser focuser, ICallerContextAccessor callers, HeldLease held, ILedgerStore ledger, EventFactory events) : IService<FocusSessionRequest, SessionFocusOutcome>
{
    public async ValueTask<Result<SessionFocusOutcome>> Handle(FocusSessionRequest request, CancellationToken cancellationToken)
    {
        var current = snapshot.Current;
        var found = OwnerCaller.RefusalUnlessOwner(callers, "Focusing a session") is { } refused ? refused : SessionFocusRules.FindLive(current, request.Ref, request.ExpectStartedAt);
        if (found.IsError)
        {
            return found.Error;
        }
        var session = found.Value;
        var overrideOn = current!.Problems.Any(static p => string.Equals(p.Code, SindriErrors.SessionsTestOverride.Code, StringComparison.Ordinal));   // why: FindLive rejects null current
        var outcome = overrideOn ? new SessionFocusOutcome("copy", "none", SessionFocusRules.CopyText(session, "test override is set"), SessionFocusRules.CopyArgv(session)) : await focuser.Focus(session, cancellationToken).ConfigureAwait(false);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }
        var payload = new AgentOpRecorded(AgentRowId.From("session:" + session.Ref), "focus", string.Empty, $"{outcome.Outcome}:{outcome.Method}");
        var appended = await ledger.Append(events.Entry(EventTypes.AgentOp, payload, $"{EventTypes.AgentOp}:focus:{(callers.Current is { } caller ? caller.CommandId.Value.ToString("D", CultureInfo.InvariantCulture) : "none")}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : outcome;
    }
}
