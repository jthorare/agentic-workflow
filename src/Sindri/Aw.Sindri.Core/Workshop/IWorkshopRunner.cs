using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: starts approved steps of a workshop file and ends them again.</summary>
public interface IWorkshopRunner
{
    /// <summary>Starts the steps and returns at once; the run goes on by itself.</summary>
    /// <param name="approved">The checkout and the steps a person approved.</param>
    /// <returns>The run; SND-WORKSHOP-006 when one is open for this worktree; SND-WORKSHOP-008 when it can't be written down or Sindri is stopping.</returns>
    public Result<WorkshopRun> Start(ApprovedWorkshop approved);

    /// <summary>For each worktree its newest run, also one that an earlier Sindri left behind when it crashed. The state is the one of the live processes.</summary>
    /// <returns>The runs, oldest first.</returns>
    public IReadOnlyList<WorkshopRun> List();

    /// <summary>Ends a run and everything it started. A run that has ended stays as it is.</summary>
    /// <param name="id">The run's id.</param>
    /// <param name="cancellationToken">Stops the waiting, not the ending.</param>
    /// <returns>The run when all of it has ended, or as still running when Sindri gave up ending it, or SND-WORKSHOP-007 for an unknown id.</returns>
    public ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken);

    /// <summary>Ends every run and refuses new ones: Sindri is stopping.</summary>
    /// <param name="cancellationToken">Stops the waiting.</param>
    /// <returns>When they have ended.</returns>
    public ValueTask StopAll(CancellationToken cancellationToken);

    /// <summary>Ends what the runs of an earlier Sindri left behind when it crashed.</summary>
    /// <param name="cancellationToken">Cancels the pass.</param>
    /// <returns>How many runs are still not ended.</returns>
    public ValueTask<int> Recover(CancellationToken cancellationToken);
}
