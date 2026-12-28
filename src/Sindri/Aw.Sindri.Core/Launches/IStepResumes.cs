using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>Builds the launch that brings a workflow step's agent back with the settings the step started it with.</summary>
public interface IStepResumes
{
    /// <summary>The step's launch, rebuilt from what the run recorded and the live profile, as a resume a person asked for.</summary>
    /// <param name="step">The row of the step's own launch.</param>
    /// <param name="launch">The new launch's id.</param>
    /// <param name="session">The conversation to resume.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The launch, or why the agent can't come back and what to do instead.</returns>
    public ValueTask<Result<LaunchRequest>> Rebuild(LaunchRow step, LaunchId launch, SessionId session, CancellationToken cancellationToken);
}
