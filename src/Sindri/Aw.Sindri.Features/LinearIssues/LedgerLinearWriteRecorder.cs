using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// The ledger side of <see cref="ILinearWriteRecorder"/>. The key is the client id for a create or a comment (a retry with the same id is the same write, so the event is recorded once) and the issue or project plus the command id for a change.
/// </summary>
/// <param name="ledger">Appends the event.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry; its actor is the current caller's.</param>
/// <param name="callers">The caller: the command id.</param>
internal sealed class LedgerLinearWriteRecorder(ILedgerStore ledger, HeldLease held, EventFactory events, ICallerContextAccessor callers) : ILinearWriteRecorder
{
    public ValueTask<Error?> Record(LinearWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        return Append(write.Type, new LinearWriteRecorded(write.Team, write.Issue, write.Fields), write.ClientId ?? $"{write.Issue}:{callers.Current?.CommandId.Value}", cancellationToken);
    }

    public ValueTask<Error?> RecordProject(LinearProjectWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        return Append(write.Type, new LinearProjectWriteRecorded(write.Project, write.Fields), write.ClientId ?? $"{write.Project}:{callers.Current?.CommandId.Value}", cancellationToken);
    }

    private async ValueTask<Error?> Append<T>(string type, T payload, string key, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var appended = await ledger.Append(events.Entry(type, payload, $"{type}:{key}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : null;
    }
}
