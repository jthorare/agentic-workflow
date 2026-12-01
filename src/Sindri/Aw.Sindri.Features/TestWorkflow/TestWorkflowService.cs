using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Validation;

namespace Aw.Sindri.Features.TestWorkflow;

/// <summary>Starting a test run. A red stub: it refuses with SND-GRAPH-119 until the fix builds it.</summary>
/// <param name="workflows">The workflows and their revisions.</param>
/// <param name="runs">The runs; the next test number comes from their test rows.</param>
/// <param name="starter">Starts the run.</param>
/// <param name="checker">The activation checks the revision must pass.</param>
/// <param name="callers">The caller.</param>
/// <param name="clock">The start time a schedule trigger's fields are read from.</param>
internal sealed class TestWorkflowService(IWorkflowStore workflows, IWorkflowRunStore runs, IGraphRunStarter starter, IWorkflowChecker checker, ICallerContextAccessor callers, TimeProvider clock) : IService<TestWorkflowRequest, TestWorkflowResponse>
{
    public ValueTask<Result<TestWorkflowResponse>> Handle(TestWorkflowRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = (workflows, runs, starter, checker, callers, clock);
        return ValueTask.FromResult<Result<TestWorkflowResponse>>(SindriErrors.GraphNotBuilt.With("Starting a test run is not built yet; the contract is in place"));
    }
}
