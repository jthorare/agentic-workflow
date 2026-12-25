using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Results;
using Aw.Kernel;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// The step after the Linear projects feed's tick (issue 5041): the project updates Linear serves for the profile's projects, each kept in <see cref="ILinearProjectUpdateStore"/>
/// so the project sheet can list them. Like <see cref="LinearLookupsRun"/>, it runs after a tick that worked or ended at its time cap; a tick that failed is returned as it is, and a read
/// that fails leaves the stored updates as they were and the next tick asks again; its first error is logged and shown as the source's last outcome (<see cref="StepFailures"/>).
/// The store only adds and rewrites rows, so an update Linear deleted stays in it (limits: see the reader, <see cref="ILinearProjectUpdates"/>).
/// </summary>
/// <param name="updates">Reads the updates from Linear.</param>
/// <param name="store">Keeps them.</param>
/// <param name="settings">The checked 'context.sources.linear' settings.</param>
/// <param name="failures">Shows a failed read or write.</param>
internal sealed class LinearProjectUpdatesRun(ILinearProjectUpdates updates, ILinearProjectUpdateStore store, LinearSettings settings, StepFailures failures)
{
    /// <summary>Runs the step on the tick's row.</summary>
    /// <param name="row">The feed's row.</param>
    /// <param name="cancellationToken">Cancels the step.</param>
    /// <returns>The same row, or with the step's first error code when the row had none.</returns>
    public async ValueTask<SourceSync> Execute(SourceSync row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Code is not null && !string.Equals(row.Code, ContextErrors.SyncCapped.Code, StringComparison.Ordinal))
        {
            return row;
        }

        var purges = failures.Feeds.Purges(LinearSourceIds.Projects);
        var fetched = await updates.Fetch(settings, cancellationToken).ConfigureAwait(false);
        return await failures.Feeds.UnlessPurged(LinearSourceIds.Projects, purges, row, () => Keep(row, fetched, cancellationToken)).ConfigureAwait(false);
    }

    private async ValueTask<SourceSync> Keep(SourceSync row, Result<IReadOnlyList<LinearProjectUpdateRow>> fetched, CancellationToken cancellationToken)
    {
        if (fetched.IsError)
        {
            return await failures.Show(row, LinearSourceIds.Projects, "project updates read", fetched.Error, cancellationToken).ConfigureAwait(false);
        }

        foreach (var update in fetched.Value)
        {
            var put = await store.Put(update, cancellationToken).ConfigureAwait(false);
            if (put.IsError)
            {
                // why: a store that fails once fails for the rest; the first error is the one shown
                return await failures.Show(row, LinearSourceIds.Projects, "project updates write", put.Error, cancellationToken).ConfigureAwait(false);
            }
        }

        return row;
    }
}
