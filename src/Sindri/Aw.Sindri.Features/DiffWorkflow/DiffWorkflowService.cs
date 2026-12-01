using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.DiffWorkflow;

internal sealed class DiffWorkflowService(IWorkflowStore workflows, IGraphBlockCatalog catalog) : IService<DiffWorkflowRequest, DiffWorkflowResponse>
{
    public ValueTask<Result<DiffWorkflowResponse>> Handle(DiffWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = (workflows, catalog);
        throw new NotSupportedException("red: the stub");
    }
}
