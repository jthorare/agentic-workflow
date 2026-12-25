using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// The re-run an answer asks for: an 'ask_owner' node with 'rerunOn' and 'rerunFrom' that was answered with that choice re-runs its run from that step, once the run succeeded (#6370).
/// At most one such start happens: none when the run already has a re-run from the step, by hand or by this. A refused start posts one note on the ended run and is not tried again.
/// </summary>
public interface IAnswerReruns
{
    /// <summary>Starts what one ended run's answers ask for.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Stops the wait.</param>
    /// <returns>True when this call started a re-run.</returns>
    public ValueTask<Result<bool>> Start(WorkflowRunId run, CancellationToken cancellationToken);

    /// <summary>The same for every run that succeeded in the last seven days and that this instance has not dealt with: the pass at start and the retry of a failed call.</summary>
    /// <param name="cancellationToken">Stops the pass.</param>
    /// <returns>How many runs this pass started a re-run of.</returns>
    public ValueTask<Result<int>> StartEnded(CancellationToken cancellationToken);
}
