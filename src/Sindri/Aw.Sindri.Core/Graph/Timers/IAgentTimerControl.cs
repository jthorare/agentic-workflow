using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Timers;

/// <summary>Starts a stored timer's own workflow and tells the run it is armed (issue 5555).</summary>
public interface IAgentTimerControl
{
    /// <summary>Idempotent: the same timer starts one workflow.</summary>
    /// <param name="timer">The stored, armed timer.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Done, or why the engine did not take it.</returns>
    public ValueTask<Result<Unit>> Start(WorkflowTimer timer, CancellationToken cancellationToken);
}
