namespace Aw.Sindri.Core.Reviews;

/// <summary>Runs the shell script of a custom review action on this machine (#5525 R3). The script is already built: every value in it is quoted.</summary>
public interface IReviewActionRunner
{
    /// <summary>Runs the script with the shell and waits for it, killing it past <paramref name="timeout"/>.</summary>
    /// <param name="script">The script text.</param>
    /// <param name="timeout">How long it may run.</param>
    /// <param name="cancellationToken">Cancels the run: the script is killed.</param>
    /// <returns>How it ended, its exit code and what it printed on standard output.</returns>
    public ValueTask<ReviewActionRun> Run(string script, TimeSpan timeout, CancellationToken cancellationToken);
}
