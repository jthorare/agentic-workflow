using Aw.Kernel;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Whether a waiting run's column rule still wants it, asked when the run gets its turn (issue 6927).</summary>
public interface IColumnRuleState
{
    /// <summary>Refuses the run whose rule is paused, off, removed or now starts another workflow, and writes why on its card.</summary>
    /// <param name="run">The run whose turn it is.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when the run is not to start.</returns>
    public ValueTask<Result<bool>> Refuse(WorkflowRun run, CancellationToken cancellationToken);
}
