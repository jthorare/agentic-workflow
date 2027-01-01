using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <summary>Appends <see cref="EventTypes.RexWallSynced"/> audit events with `(actor, target, code)` (boards spec PR 12).</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardWallAudit(ICallerContextAccessor callers, HeldLease held, ILedgerStore ledger, EventFactory events)
{
    internal async ValueTask<Result<Unit>> Record(WallAuditEntry audited, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var command = callers.Current is { } caller ? $"{caller.CommandId.Value}" : "none";
        var entry = events.Entry(EventTypes.RexWallSynced, new RexWallSynced(audited.Target, audited.Code, audited.TiledCount, audited.ExternalCount) { Moved = audited.Moved is { Count: > 0 } ? audited.Moved : null }, $"{EventTypes.RexWallSynced}:{command}:{audited.Code}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
