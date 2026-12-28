using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.ListWorkflows;

/// <summary>A workflow store that counts the revision reads, can't read <see cref="Broken"/>, doesn't have <see cref="Gone"/>, and passes everything to <paramref name="inner"/>.</summary>
/// <param name="inner">The store behind it.</param>
internal sealed class RevisionCountingWorkflowStore(IWorkflowStore inner) : IWorkflowStore
{
    /// <summary>The revision that can't be read, or null.</summary>
    public int? Broken { get; set; }

    /// <summary>The revision that no longer exists, or null.</summary>
    public int? Gone { get; set; }

    /// <summary>How many revision reads it got.</summary>
    public int RevisionReads { get; private set; }

    public ValueTask<Result<WorkflowRevision>> GetRevision(WorkflowId id, int? revision, CancellationToken cancellationToken)
    {
        RevisionReads++;
        if (Gone is { } gone && revision == gone)
        {
            return ValueTask.FromResult<Result<WorkflowRevision>>(SindriErrors.GraphNotFound.With("no workflow"));
        }

        return Broken is { } broken && revision == broken
            ? ValueTask.FromResult<Result<WorkflowRevision>>(SindriErrors.LedgerUnavailable.With("ledger.db: database is locked"))
            : inner.GetRevision(id, revision, cancellationToken);
    }

    public ValueTask<Result<WorkflowRevision>> Create(WorkflowId id, WorkflowSlug slug, GraphSpec spec, string createdBy, CancellationToken cancellationToken) => inner.Create(id, slug, spec, createdBy, cancellationToken);

    public ValueTask<Result<WorkflowRevision>> Save(WorkflowId id, int baseRevision, GraphSpec spec, string createdBy, CancellationToken cancellationToken) => inner.Save(id, baseRevision, spec, createdBy, cancellationToken);

    public ValueTask<Result<WorkflowRecord>> Get(WorkflowId id, CancellationToken cancellationToken) => inner.Get(id, cancellationToken);

    public ValueTask<Result<IReadOnlyList<WorkflowRecord>>> List(bool includeArchived, CancellationToken cancellationToken) => inner.List(includeArchived, cancellationToken);

    public ValueTask<Result<WorkflowRecord>> Activate(WorkflowId id, int revision, CancellationToken cancellationToken) => inner.Activate(id, revision, cancellationToken);

    public ValueTask<Result<WorkflowRecord>> Pause(WorkflowId id, CancellationToken cancellationToken) => inner.Pause(id, cancellationToken);

    public ValueTask<Result<WorkflowRecord>> Archive(WorkflowId id, CancellationToken cancellationToken) => inner.Archive(id, cancellationToken);
}
