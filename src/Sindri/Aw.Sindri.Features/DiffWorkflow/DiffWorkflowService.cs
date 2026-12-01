using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Diff;

namespace Aw.Sindri.Features.DiffWorkflow;

internal sealed class DiffWorkflowService(IWorkflowStore workflows, IGraphBlockCatalog catalog) : IService<DiffWorkflowRequest, DiffWorkflowResponse>
{
    public async ValueTask<Result<DiffWorkflowResponse>> Handle(DiffWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var listed = await workflows.List(includeArchived: true, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var record = listed.Value.FirstOrDefault(r => r.Slug == request.Slug);
        if (record is null)
        {
            return SindriErrors.GraphNotFound.With($"no workflow '{request.Slug.Value}'; list the workflows to see what exists");
        }

        foreach (var asked in (int[])[request.From, request.To])
        {
            if (asked < 1 || asked > record.LatestRevision)
            {
                return SindriErrors.GraphNotFound.With(string.Create(CultureInfo.InvariantCulture, $"workflow '{request.Slug.Value}' has no revision {asked} (its newest is {record.LatestRevision})"));
            }
        }

        var older = await workflows.GetRevision(record.Id, request.From, cancellationToken).ConfigureAwait(false);
        if (older.IsError)
        {
            return older.Error;
        }

        var newer = await workflows.GetRevision(record.Id, request.To, cancellationToken).ConfigureAwait(false);
        return newer.IsError
            ? newer.Error
            : new DiffWorkflowResponse(request.Slug, request.From, request.To, WorkflowRevisionDiff.Between(older.Value.Spec, newer.Value.Spec, catalog));
    }
}
