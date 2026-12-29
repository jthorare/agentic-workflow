using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>Reads the effort level recorded for a launch on 'launch.started' or 'item.open-requested' (issue 5696).</summary>
public interface ILaunchEfforts
{
    /// <summary>The effort recorded for <paramref name="launch"/>, or null when none was chosen.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The effort level, or null.</returns>
    public ValueTask<Result<string?>> Of(LaunchId launch, CancellationToken cancellationToken);
}
