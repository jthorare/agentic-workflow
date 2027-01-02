using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Runs a board's proof command on a clean checkout of one commit.</summary>
public interface IProofCommands
{
    /// <summary>Checks the commit out in a folder of its own, runs the command there without a shell, and removes the folder.</summary>
    /// <param name="ask">What to run.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>How it ended, or SND-PROOF-009 when it could not run or took too long.</returns>
    public ValueTask<Result<ProofCommandRun>> Run(ProofCommandAsk ask, CancellationToken cancellationToken);
}
