using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class BoardBindings
{
    /// <inheritdoc />
    public async ValueTask<Result<int>> RefreshForWorkflow(WorkflowSlug slug, int workflowRevision, string specHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(specHash);
        if (Held.Current is not { } grant)
        {
            return NotRunning();
        }

        var listed = await Views.List<BoardBindingRow>(ViewNames.BoardBindings, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var updated = 0;
        foreach (var binding in listed.Value
            .Where(b => b.Workflow == slug && !b.Disabled && (b.WorkflowRevision != workflowRevision || !string.Equals(b.SpecHash, specHash, StringComparison.Ordinal)))
            .OrderBy(static b => b.Id.Value, StringComparer.Ordinal))
        {
            var appended = await AppendRefreshed(binding, workflowRevision, specHash, grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }

            updated++;
        }

        return updated;
    }

    private async ValueTask<Result<Unit>> AppendRefreshed(BoardBindingRow binding, int workflowRevision, string specHash, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var nextRev = binding.Revision + 1;
        var saved = new BoardBindingSaved(
            binding.Id, binding.Board, binding.Column, binding.Event, binding.ActionName, binding.Filter,
            binding.Workflow, workflowRevision, specHash, binding.Repo, binding.InputMap, binding.OutcomeDestination, nextRev)
        {
            // why: a new revision of the workflow leaves the rest of the rule as it was
            MaxAutoEntries = binding.MaxAutoEntries,
            Skills = binding.Skills,
            OutcomeRoutes = binding.OutcomeRoutes,
            Guidance = binding.Guidance,
            Workflows = binding.Workflows,
            MemoryNames = binding.MemoryNames,
            MemoryLimit = binding.MemoryLimit,
            WorkflowOrder = binding.WorkflowOrder,
        };
        var entry = Events.Entry(SavedType(saved), saved, RevisionKey(binding.Id, nextRev));
        var appended = await Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
