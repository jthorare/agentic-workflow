using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetStepMessage;

/// <summary>What an agent step of a run said last (issue 6762). Not built yet.</summary>
internal sealed class GetStepMessageService(IWorkflowRunStore runs, IWorkflowStore workflows, IViewReader views, IAgentLastMessage said, ICallerContextAccessor callers) : IService<GetStepMessageRequest, GetStepMessageResponse>
{
    public ValueTask<Result<GetStepMessageResponse>> Handle(GetStepMessageRequest request, CancellationToken cancellationToken)
    {
        _ = (runs, workflows, views, said, callers);
        throw new NotSupportedException();
    }
}
