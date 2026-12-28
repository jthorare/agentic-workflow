using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// The ledger side of <see cref="ILinearWriteRecorder"/>. The key is the client id for a create or a comment (a retry with the same id is the same write, so the event is recorded once) and the issue or project plus the command id for a change.
/// </summary>
/// <param name="ledger">Appends the event.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry; its actor is the current caller's.</param>
/// <param name="callers">The caller: the command id, and the actor a lost record is logged with.</param>
/// <param name="logger">Gets the one trace of a write whose event could not be appended.</param>
internal sealed partial class LedgerLinearWriteRecorder(ILedgerStore ledger, HeldLease held, EventFactory events, ICallerContextAccessor callers, ILogger<LedgerLinearWriteRecorder> logger) : ILinearWriteRecorder
{
    public ValueTask<Error?> Record(LinearWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        return Append(write.Type, write.Issue ?? write.Team, new LinearWriteRecorded(write.Team, write.Issue, write.Fields), write.ClientId ?? $"{write.Issue}:{callers.Current?.CommandId.Value}", cancellationToken);
    }

    public ValueTask<Error?> RecordProject(LinearProjectWrite write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);
        return Append(write.Type, write.Project, new LinearProjectWriteRecorded(write.Project, write.Fields), write.ClientId ?? $"{write.Project}:{callers.Current?.CommandId.Value}", cancellationToken);
    }

    // why: every caller answers a write Linear took as applied when this fails (#5485), and nothing appends the event later (a sync fills the Linear store, not the ledger): this line is then the only trace of who sent the write
    private async ValueTask<Error?> Append<T>(string type, string target, T payload, string key, CancellationToken cancellationToken)
    {
        var failed = await TryAppend(type, payload, key, cancellationToken).ConfigureAwait(false);
        if (failed is not null)
        {
            LogNotRecorded(logger, type, target, callers.Current?.Actor ?? events.Scope.Actor, failed.Code, failed.Message);
        }

        return failed;
    }

    private async ValueTask<Error?> TryAppend<T>(string type, T payload, string key, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var appended = await ledger.Append(events.Entry(type, payload, $"{type}:{key}"), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Linear has the write but its event was not recorded: {Type} on {Target} by {Actor} failed with {Code}: {Detail}")]
    private static partial void LogNotRecorded(ILogger logger, string type, string target, string actor, string code, string detail);
}
