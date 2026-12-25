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

namespace Aw.Sindri.Features.StopSession;

/// <summary>
/// Ends the one process of a session with SIGTERM, for the owner. The pid and start time must be the ones the person saw, and right before the signal
/// the process table and the session's own records are read again; anything else is refused (#3023). Never a pattern or a process group.
/// </summary>
internal sealed class StopSessionService(
    ISessionSnapshot snapshot, IProcessTable processes, IClaudeSessionRecords records, IFleetStates hooks, ISessionSignaller signaller,
    ICallerContextAccessor callers, HeldLease held, ILedgerStore ledger, EventFactory events) : IService<StopSessionRequest, CommandAccepted>
{
    public async ValueTask<Result<CommandAccepted>> Handle(StopSessionRequest request, CancellationToken cancellationToken)
    {
        var seen = Seen(request);
        if (seen.IsError)
        {
            return seen.Error;
        }
        if (callers.Current is not { } caller || held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }
        var session = seen.Value;
        if (StillThere(session, cancellationToken) is { } changed)
        {
            return changed;
        }
        if (!signaller.Terminate(session.Pid))
        {
            return SindriErrors.SessionNotFound.With("the recorded session process is no longer running");
        }
        var payload = new AgentOpRecorded(AgentRowId.From("session:" + session.Ref), "stop", string.Empty, string.Create(CultureInfo.InvariantCulture, $"pid:{session.Pid}"));
        var entry = events.Entry(EventTypes.AgentOp, payload, $"{EventTypes.AgentOp}:stop:{caller.CommandId.Value.ToString("D", CultureInfo.InvariantCulture)}");
        var appended = await ledger.Append(entry, grant, CancellationToken.None).ConfigureAwait(false);   // why: the signal is sent, so a cancelled request still records it
        return appended.IsError ? appended.Error : new CommandAccepted(caller.CommandId, appended.Value.Sequence);
    }

    // The session of the request, only when its process is the one the caller names.
    private Result<ObservedSession> Seen(StopSessionRequest request)
    {
        var current = snapshot.Current;
        var found = OwnerCaller.RefusalUnlessOwner(callers, "Stopping a session") is { } refused ? refused : SessionFocusRules.FindLive(current, request.Ref, expectStartedAt: null);
        return found.IsError ? found
            : current!.Problems.Any(static p => string.Equals(p.Code, SindriErrors.SessionsTestOverride.Code, StringComparison.Ordinal))   // why: FindLive rejects null current
                ? SindriErrors.SessionsTestOverride.With("the session list is from a test override, so no process is signalled")
            : found.Value.Pid != request.Pid || found.Value.StartTicks != request.StartTicks
                ? SindriErrors.SessionConflict.With("the session at that ref is a different process than the one you saw")
            : found;
    }

    private Error? StillThere(ObservedSession session, CancellationToken cancellationToken)
    {
        var table = processes.Read(cancellationToken);
        if (table.IsError)
        {
            return table.Error;
        }
        if (table.Value.FirstOrDefault(p => p.Pid == session.Pid) is not { } live)
        {
            return SindriErrors.SessionNotFound.With("the recorded session process is no longer running");
        }
        if (live.StartTicks != session.StartTicks)
        {
            return SindriErrors.SessionConflict.With("the recorded pid now belongs to a different process");
        }
        var claude = records.Read(cancellationToken);
        var fleet = hooks.Read(cancellationToken);
        return claude.IsError ? claude.Error
            : fleet.IsError ? fleet.Error
            : SessionStopRules.StillRuns(session.Ref, live, claude.Value, fleet.Value) ? null
            : SindriErrors.SessionConflict.With("that process runs another session now");
    }
}
