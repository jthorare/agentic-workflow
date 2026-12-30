namespace Aw.Sindri.Core.FixProofs;

/// <summary>Port: runs a check against an app that is up. Whatever goes wrong is an answer that says nothing, never an error.</summary>
public interface IProofChecks
{
    /// <summary>Runs the check once.</summary>
    /// <param name="script">The frozen script.</param>
    /// <param name="address">Where the app answers, on this computer.</param>
    /// <param name="commit">The commit the app was started from.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>What the run says.</returns>
    public ValueTask<ProofCheckRun> Run(string script, Uri address, string commit, CancellationToken cancellationToken);
}
