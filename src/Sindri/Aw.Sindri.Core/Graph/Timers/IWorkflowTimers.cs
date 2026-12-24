using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Timers;

/// <summary>The stored agent timers (issue 5555).</summary>
public interface IWorkflowTimers
{
    /// <summary>Stores a timer, or gives the one already stored under its id.</summary>
    /// <param name="timer">The timer.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The stored timer.</returns>
    public ValueTask<Result<WorkflowTimer>> Add(WorkflowTimer timer, CancellationToken cancellationToken);

    /// <summary>Reads one timer.</summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The timer, or null.</returns>
    public ValueTask<Result<WorkflowTimer?>> Get(WorkflowTimerId id, CancellationToken cancellationToken);

    /// <summary>The timers of one run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The timers.</returns>
    public ValueTask<Result<IReadOnlyList<WorkflowTimer>>> OfRun(WorkflowRunId run, CancellationToken cancellationToken);

    /// <summary>Moves a timer to a new state.</summary>
    /// <param name="id">The id.</param>
    /// <param name="state">One of the <see cref="WorkflowTimer"/> states.</param>
    /// <param name="detail">Why, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Done.</returns>
    public ValueTask<Result<Unit>> SetState(WorkflowTimerId id, string state, string? detail, CancellationToken cancellationToken);

    /// <summary>Whether a timer that has not fired keeps this launch's session open.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>True when one does.</returns>
    public ValueTask<Result<bool>> IsArmedFor(LaunchId launch, CancellationToken cancellationToken);
}
