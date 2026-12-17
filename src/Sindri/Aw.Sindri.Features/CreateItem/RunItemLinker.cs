using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.CreateItem;

/// <summary>
/// One run's part of the repair pass of issue 2588: reads the 'itemId' of each succeeded node run and writes what a 'create_item' node could not. Per item it appends the run's
/// 'item.linked' row under the key the node uses, so a repeat is a no-op and a link that is there is never written twice. Per run, when the run has no item, it sets the item made first
/// (the lowest 'item.created' ledger sequence), the one the node's own first-wins write would have set. A run that has an item keeps it: it was shown already.
/// A crash after the item was made and before the node output was recorded leaves an item this pass cannot see (it reads node outputs only).
/// An 'itemId' is only a claim (issue 5259): a test run's fenced 'create_item' hands on a made-up id, a live re-run restores that output, and any node may name one. So a test run
/// is left alone, and of a live run's ids only those the ledger has an 'item.created' for are linked or set; the others are passed over without an error. A link about an item that
/// was never created can't be folded into the items view.
/// </summary>
/// <param name="runs">The runs and their node outputs.</param>
/// <param name="ledger">Appends the link rows and says which items were made, and in which order.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="callers">Enters 'service:workflow', the actor of the live path.</param>
/// <param name="ids">The command id of a link row.</param>
internal sealed class RunItemLinker(IWorkflowRunStore runs, ILedgerStore ledger, HeldLease held, EventFactory events, ICallerContextAccessor callers, IIdGenerator ids)
{
    /// <summary>One run's pass.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>How many writes landed and the first failure, if any (the writes that landed stay).</returns>
    internal async ValueTask<(int Writes, Error? Failure)> Repair(WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return (0, SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)"));
        }

        var created = await Made(run, cancellationToken).ConfigureAwait(false);
        if (created.IsError)
        {
            return (0, created.Error);
        }

        if (created.Value.Count == 0)
        {
            return (0, null);
        }

        var made = created.Value;
        using var entered = callers.EnterService("workflow");
        var (writes, failure) = await LinkAll(run, made, grant, cancellationToken).ConfigureAwait(false);
        var set = await SetRunItem(run, made[0], cancellationToken).ConfigureAwait(false);
        return set.IsError ? (writes, failure ?? set.Error) : (writes + set.Value, failure);
    }

    /// <summary>The items the run made, the one made first at the head: what its succeeded nodes name in 'itemId', less what the ledger never created. None for a test run.</summary>
    private async ValueTask<Result<List<ItemId>>> Made(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var current = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (current.IsError)
        {
            return current.Error;
        }

        if (string.Equals(current.Value.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
        {
            return new List<ItemId>();   // why: a test run writes nothing (spec 2026-11-12 §5.1), and the item its 'create_item' names was never created
        }

        var rows = await runs.NodeRuns(run, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var named = rows.Value.Where(static r => r.Status == NodeRunStatus.Succeeded).Select(ItemOf).OfType<ItemId>().Distinct().ToList();
        return named.Count == 0 ? named : await Created(named, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Appends the run's link row for each item; a row already there counts as no write. The first failure is kept and the others still run.</summary>
    private async ValueTask<(int Writes, Error? Failure)> LinkAll(WorkflowRunId run, List<ItemId> made, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var record = RecordKey.From("sindri:run/" + run.Value);
        var writes = 0;
        Error? failure = null;
        foreach (var item in made)
        {
            var link = new ItemLinked(ids.New<CommandId>(), item, record, Alias: null);
            var appended = await ledger.Append(events.Entry(EventTypes.ItemLinked, link, $"{EventTypes.ItemLinked}:{item.Value}:{record.Value}", item.Value), grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                failure ??= appended.Error;
            }
            else if (!appended.Value.AlreadyRecorded)
            {
                writes++;
            }
        }

        return (writes, failure);
    }

    /// <summary>Sets the run's item to <paramref name="first"/>, the item made first, when the run has none; 1 when it wrote, 0 when the run has an item.</summary>
    private async ValueTask<Result<int>> SetRunItem(WorkflowRunId run, ItemId first, CancellationToken cancellationToken)
    {
        var current = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (current.IsError)
        {
            return current.Error;
        }

        if (current.Value.ItemId is not null)
        {
            return 0;
        }

        var set = await runs.SetItem(run, first, cancellationToken).ConfigureAwait(false);
        return set.IsError ? set.Error : 1;
    }

    /// <summary>The items of <paramref name="named"/> the ledger created, the one made first (the lowest 'item.created' sequence) at the head; an item with no 'item.created' is left out.</summary>
    private async ValueTask<Result<List<ItemId>>> Created(List<ItemId> named, CancellationToken cancellationToken)
    {
        var created = new List<(ItemId Item, long Sequence)>(named.Count);
        foreach (var item in named)
        {
            var recorded = await ledger.ByKey($"{EventTypes.ItemCreated}:{item.Value}", cancellationToken).ConfigureAwait(false);
            if (recorded.IsError)
            {
                return recorded.Error;
            }

            if (recorded.Value is { } made)
            {
                created.Add((item, made.Sequence));
            }
        }

        return created.OrderBy(static c => c.Sequence).Select(static c => c.Item).ToList();
    }

    /// <summary>The item id a node run's output holds in 'itemId', or null for a node that makes none.</summary>
    private static ItemId? ItemOf(NodeRun row)
    {
        if (row.Output is not { } output || row.Truncated)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(output) is JsonObject { } obj && obj["itemId"] is JsonValue value && value.TryGetValue<string>(out var text) && ItemId.TryFrom(text, out var item) ? item : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
