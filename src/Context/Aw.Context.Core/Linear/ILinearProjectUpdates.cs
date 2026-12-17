using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>Reads the project updates posted on the profile's projects from Linear ('projectUpdates'), with the read key, for <see cref="ILinearProjectUpdateStore"/> (issue 5041).</summary>
public interface ILinearProjectUpdates
{
    /// <summary>Reads the latest updates on the projects of the teams the settings name (every team the key sees when they name none).</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One row per update, or the source's error (down, refused key).</returns>
    public ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> Fetch(LinearSettings settings, CancellationToken cancellationToken);
}
