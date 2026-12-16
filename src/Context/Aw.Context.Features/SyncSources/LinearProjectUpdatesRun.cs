using Aw.Context.Core.Linear;
using Aw.Context.Core.Results;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// The step after the Linear projects feed's tick (issue 5041): the project updates Linear serves for the profile's projects, each kept in <see cref="ILinearProjectUpdateStore"/>
/// so the project sheet can list them.
/// </summary>
/// <param name="updates">Reads the updates from Linear.</param>
/// <param name="store">Keeps them.</param>
/// <param name="settings">The checked 'context.sources.linear' settings.</param>
internal sealed class LinearProjectUpdatesRun(ILinearProjectUpdates updates, ILinearProjectUpdateStore store, LinearSettings settings)
{
    /// <summary>Runs the step on the tick's row.</summary>
    /// <param name="row">The feed's row.</param>
    /// <param name="cancellationToken">Cancels the step.</param>
    /// <returns>The same row.</returns>
    public ValueTask<SourceSync> Execute(SourceSync row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        _ = (updates, store, settings, cancellationToken);
        throw new NotSupportedException("The project updates step is not built yet (issue 5041).");
    }
}
