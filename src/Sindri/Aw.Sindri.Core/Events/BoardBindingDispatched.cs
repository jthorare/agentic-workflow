using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>Payload of 'board.binding.dispatched' (issue 5248): durable ledger record deduplicating dispatch by transition + binding revision across restarts.</summary>
/// <param name="BindingId">The typed binding id that dispatched the run.</param>
/// <param name="BindingRevision">The binding revision at dispatch time.</param>
/// <param name="Board">The board id.</param>
/// <param name="Card">The card id.</param>
/// <param name="CardVersion">The card version at dispatch time.</param>
/// <param name="Event">The transition event ('enter', 'exit' or 'action').</param>
/// <param name="Column">The column that triggered the binding.</param>
/// <param name="Workflow">The workflow slug started.</param>
/// <param name="WorkflowRevision">The pinned workflow revision started.</param>
/// <param name="SpecHash">The pinned spec hash verified before dispatch.</param>
/// <param name="DedupeKey">The idempotency key for this transition + binding revision.</param>
/// <param name="RunId">The started run id when known, or null when recorded pre-start.</param>
public sealed record BoardBindingDispatched(
    BoardBindingId BindingId,
    long BindingRevision,
    BoardId Board,
    BoardCardId Card,
    long CardVersion,
    string Event,
    string Column,
    WorkflowSlug Workflow,
    int WorkflowRevision,
    string SpecHash,
    string DedupeKey,
    WorkflowRunId? RunId = null);
