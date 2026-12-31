using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Temporalio.Api.Enums.V1;
using Temporalio.Client;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows.DevServer;

/// <summary><see cref="IAgentTimerControl"/> over Temporal: one 'TimerWorkflow' per timer, then the 'agent-timer' signal that tells the run it is armed.</summary>
internal sealed class TemporalAgentTimers(Func<CancellationToken, ValueTask<Result<ITemporalClient>>> connect, TemporalSettings settings) : IAgentTimerControl
{
    public async ValueTask<Result<Unit>> Start(WorkflowTimer timer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timer);
        try
        {
            var client = await connect(cancellationToken).ConfigureAwait(false);
            if (client.IsError)
            {
                return SindriErrors.EngineUnavailable.With(client.Error.Message);
            }

            _ = await client.Value.StartWorkflowAsync((TimerWorkflow w) => w.RunAsync(timer.Id.Value, timer.FireAt), new WorkflowOptions("timer:" + timer.Id.Value, settings.TaskQueue)
            {
                IdConflictPolicy = WorkflowIdConflictPolicy.UseExisting,
                Rpc = new RpcOptions { CancellationToken = cancellationToken },
            }).ConfigureAwait(false);
            var signal = new AgentTimerSignal(timer.Node.Value, timer.ItemIndex, timer.Id.Value, Fired: false);
            await client.Value.GetWorkflowHandle(timer.Run.Value).SignalAsync("agent-timer", [signal], new WorkflowSignalOptions { Rpc = new RpcOptions { CancellationToken = cancellationToken } }).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (RpcException e) when (e.Code == RpcException.StatusCode.NotFound)   // boundary: the run ended between the check and the signal
        {
            return SindriErrors.GraphRunEnded.With($"the run '{timer.Run.Value}' has ended; the timer is only recorded");
        }
        catch (RpcException e)   // boundary: the server is down or refused
        {
            return SindriErrors.EngineUnavailable.With(e.Message);
        }
    }
}
