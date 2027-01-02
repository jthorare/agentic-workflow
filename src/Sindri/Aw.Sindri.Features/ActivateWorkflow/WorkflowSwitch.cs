using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.ActivateWorkflow;

/// <summary><see cref="IWorkflowSwitch"/> over the activate command.</summary>
/// <param name="activate">The command.</param>
internal sealed class WorkflowSwitch(IService<ActivateWorkflowRequest, ActivateWorkflowResponse> activate) : IWorkflowSwitch
{
    public async ValueTask<Result<Unit>> TurnOn(WorkflowSlug slug, string by, CancellationToken cancellationToken)
    {
        var turned = await activate.Handle(new ActivateWorkflowRequest(slug, Revision: null, by), cancellationToken).ConfigureAwait(false);
        return turned.IsError ? turned.Error : Unit.Value;
    }
}
