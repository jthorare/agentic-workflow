using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where a 'meta_gate_run' node reaches aw-meta (D12): the team that gates the repo, then one of merge-check, gate-run or merge-run with '--json'.</summary>
public interface IMetaGatePort
{
    /// <summary>Runs the verb for the pull request, or answers no team when none gates the repo.</summary>
    /// <param name="ask">The repo, the pull request and the verb.</param>
    /// <param name="cancellationToken">Cancels the run: aw-meta is killed.</param>
    /// <returns>The verdict, or why aw-meta could not answer (a missing repo, several teams, an aw-meta error or JSON this build can't read).</returns>
    public ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken);
}
