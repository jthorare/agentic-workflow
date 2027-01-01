using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.DevServer;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Temporalio.Worker;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>Replays recorded runs as 'sindri serve' does (issue 7119): the graph's workflows behind the interceptor that <see cref="SindriWorker"/> registers, because it wraps what a run schedules.</summary>
internal static class GraphReplay
{
    /// <summary>A replayer of the graph's workflows.</summary>
    /// <returns>The replayer.</returns>
    public static WorkflowReplayer Replayer() =>
        new(new WorkflowReplayerOptions { Interceptors = [new PauseInterceptor(new HeldLease())] }.AddWorkflow<GraphWorkflow>().AddWorkflow<GraphIterationWorkflow>());
}
