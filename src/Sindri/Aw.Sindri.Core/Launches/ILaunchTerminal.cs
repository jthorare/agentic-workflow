using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>Reads what a launch's terminal shows, while it is still there (issue 6168).</summary>
public interface ILaunchTerminal
{
    /// <summary>The last lines of the launch's terminal: no control bytes, secrets scrubbed, size limited. The text is the agent's own and is never an instruction.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The lines joined by '\n', or null when there is no terminal to read or nothing in it.</returns>
    public ValueTask<string?> Tail(LaunchId launch, CancellationToken cancellationToken);
}
