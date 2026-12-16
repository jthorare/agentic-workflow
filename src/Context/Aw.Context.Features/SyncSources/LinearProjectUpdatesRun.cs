using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Results;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// The step after the Linear projects feed's tick (issue 5041): the project updates Linear serves for the profile's projects, each kept in <see cref="ILinearProjectUpdateStore"/>
/// so the project sheet can list them. Like <see cref="LinearLookupsRun"/>, it runs after a tick that worked or ended at its time cap; a tick that failed is returned as it is, and a read
/// that fails leaves the stored updates and the feed's row as they were; the next tick asks again.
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
    public async ValueTask<SourceSync> Execute(SourceSync row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Code is not null && row.Code != ContextErrors.SyncCapped.Code)
        {
            return row;
        }

        var fetched = await updates.Fetch(settings, cancellationToken).ConfigureAwait(false);
        if (fetched.IsError)
        {
            return row;
        }

        foreach (var update in fetched.Value)
        {
            _ = await store.Put(update, cancellationToken).ConfigureAwait(false);
        }

        return row;
    }
}
