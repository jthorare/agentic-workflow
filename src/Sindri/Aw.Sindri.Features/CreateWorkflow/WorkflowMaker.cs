using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.CreateWorkflow;

/// <summary><see cref="IWorkflowMaker"/> over the create command.</summary>
/// <param name="create">The command.</param>
internal sealed class WorkflowMaker(IService<CreateWorkflowRequest, CreateWorkflowResponse> create) : IWorkflowMaker
{
    public async ValueTask<Result<Unit>> Make(WorkflowSlug slug, GraphSpec spec, string by, CancellationToken cancellationToken)
    {
        var made = await create.Handle(new CreateWorkflowRequest(slug, Template: null, GraphJson.Write(spec), by), cancellationToken).ConfigureAwait(false);
        return made.IsError ? made.Error : Unit.Value;
    }
}
