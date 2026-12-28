using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>The engine's and the host's singleton <see cref="IAnswerReruns"/>: <see cref="AnswerReruns"/> is scoped like the re-run service, so the registration lambda opens a scope per call (ARCH-DI-001).</summary>
/// <param name="start">Starts one run's re-runs through a scoped <see cref="AnswerReruns"/>.</param>
/// <param name="startEnded">Runs the pass through a scoped <see cref="AnswerReruns"/>.</param>
internal sealed class ScopedAnswerReruns(
    Func<WorkflowRunId, CancellationToken, ValueTask<Result<bool>>> start,
    Func<CancellationToken, ValueTask<Result<int>>> startEnded) : IAnswerReruns
{
    public ValueTask<Result<bool>> Start(WorkflowRunId run, CancellationToken cancellationToken) => start(run, cancellationToken);

    public ValueTask<Result<int>> StartEnded(CancellationToken cancellationToken) => startEnded(cancellationToken);
}
