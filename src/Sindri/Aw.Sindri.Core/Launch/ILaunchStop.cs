using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Launch;

/// <summary>Ends an existing launch without granting permission to create or probe sessions.</summary>
public interface ILaunchStop
{
    /// <summary>Ends the launch's session and removes its per-launch files. Idempotent: a launch that is gone, or never started, is a success.</summary>
    /// <param name="launch">The launch (the engine's 'LCH-…' id).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or an error when the host could not be asked.</returns>
    public ValueTask<Result<Unit>> Stop(LaunchId launch, CancellationToken cancellationToken);
}
