using Aw.Kernel;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

internal sealed class CardResumeGate(IViewReader views, IApprovedProfile profiles, IWorkflowRunStore runs, IWorkflowStore workflows)
{
    internal ValueTask<Result<CardResumeHold?>> Blocks(LaunchRow last, CancellationToken cancellationToken)
    {
        _ = (views, profiles, runs, workflows, last, cancellationToken);
        return ValueTask.FromResult(Results.Success<CardResumeHold?>(value: null));
    }
}
