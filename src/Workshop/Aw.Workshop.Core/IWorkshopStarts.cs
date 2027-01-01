using Aw.Kernel;

namespace Aw.Workshop.Core;

/// <summary>Starts the approved plan of a checkout for a caller the host has authorized.</summary>
public interface IWorkshopStarts
{
    /// <summary>Checks the current plan and commit before starting any process.</summary>
    /// <param name="target">The checkout.</param>
    /// <param name="cancellationToken">Cancels the reads before the start.</param>
    /// <returns>The run, or the refusal.</returns>
    public ValueTask<Result<WorkshopRun>> Start(WorkshopTarget target, CancellationToken cancellationToken);
}
