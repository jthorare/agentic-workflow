using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Digests;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Host.Models;

/// <summary>Posts a 'notify' node's note as a 'workflow.notify' event, which the needs-you view shows until the owner opens the run or dismisses it, or the run is cancelled. The key is the run, the node and, inside a 'for_each', the item, so posting the same note again adds nothing and every item has its own. A note the owner opted in to quiet is recorded as such and raises no row (issue 5255).</summary>
/// <param name="ledger">Appends the event.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="callers">The caller, when there is one.</param>
/// <param name="profiles">The live profile, for the notes the owner opted in to quiet.</param>
internal sealed class LedgerNotifyPort(ILedgerStore ledger, HeldLease held, EventFactory events, ICallerContextAccessor callers, IApprovedProfile profiles) : INotifyPort
{
    public async ValueTask<Result<Unit>> Post(NotifySource source, string title, string? body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(title);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var (runId, node, item) = source;
        var by = callers.Current?.Actor ?? "service:workflow";
        var entry = events.Entry(EventTypes.WorkflowNotify, new WorkflowNotifyPayload(runId, node, title, body, by, await IsQuiet(runId, node, cancellationToken).ConfigureAwait(false)) { Item = item ?? 0 }, $"{EventTypes.WorkflowNotify}:{runId.Value}:{node.Value}{(item is null ? string.Empty : ":" + item.Value.ToString(CultureInfo.InvariantCulture))}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    // why: a profile that can't be read shows the note; only a profile that says so makes one quiet
    private async ValueTask<bool> IsQuiet(WorkflowRunId runId, NodeId node, CancellationToken cancellationToken)
    {
        var live = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        return live.IsSuccess && live.Value?.Profile.Digest is { } digest && DigestSettings.IsOn(digest) && QuietNotices.Holds(digest.Quiet, runId, node);
    }
}
