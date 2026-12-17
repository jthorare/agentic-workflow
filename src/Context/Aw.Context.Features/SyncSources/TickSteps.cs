using Aw.Context.Core.Engine;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sync;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// The steps the index tick adds to a feed beyond the decision pass: <see cref="LinearViewerRun"/> for the Linear projects feed, then <see cref="LinearProjectUpdatesRun"/>, for the Linear projects feed, and <see cref="LinearLookupsRun"/> for the Linear issue feed.
/// A host that registers no viewer, identity store, lookups, lookup store, project updates reader or project update store gets none of them. A feed with more than one step runs them in order on the same row.
/// </summary>
/// <param name="failures">Shows a step's first failure (and gives the steps their clock).</param>
/// <param name="viewers">The viewer of each source that has one; null: none.</param>
/// <param name="identities">The identity store; null: none.</param>
/// <param name="lookups">Reads the pickers' lists from Linear; null: none.</param>
/// <param name="lookupStore">Keeps the pickers' lists; null: none.</param>
/// <param name="projectUpdates">Reads the project updates from Linear; null: none.</param>
/// <param name="projectUpdateStore">Keeps the project updates; null: none.</param>
internal sealed class TickSteps(
    StepFailures failures,
    ISourceViewers? viewers = null,
    ISourceIdentityStore? identities = null,
    ILinearLookups? lookups = null,
    ILinearLookupStore? lookupStore = null,
    ILinearProjectUpdates? projectUpdates = null,
    ILinearProjectUpdateStore? projectUpdateStore = null)
{
    /// <summary>The step for <paramref name="feed"/>, or null for none. With several, one that runs them in order.</summary>
    /// <param name="feed">The feed that ticked.</param>
    /// <param name="settings">The checked settings (the steps exist only when Linear is configured).</param>
    /// <param name="cancellationToken">Cancels the step.</param>
    /// <returns>The step, or null.</returns>
    public Func<SourceSync, ValueTask<SourceSync>>? For(RecordFeed feed, ContextSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentNullException.ThrowIfNull(settings);
        var steps = Steps(feed, settings, cancellationToken);
        return steps.Count switch
        {
            0 => null,
            1 => steps[0],
            _ => Chain(steps),
        };
    }

    private static Func<SourceSync, ValueTask<SourceSync>> Chain(List<Func<SourceSync, ValueTask<SourceSync>>> steps) => async row =>
    {
        foreach (var step in steps)
        {
            row = await step(row).ConfigureAwait(false);
        }

        return row;
    };

    private List<Func<SourceSync, ValueTask<SourceSync>>> Steps(RecordFeed feed, ContextSettings settings, CancellationToken cancellationToken)
    {
        List<Func<SourceSync, ValueTask<SourceSync>>> steps = [];
        if (feed.Source == LinearSourceIds.Projects)
        {
            AddProjectSteps(steps, settings, cancellationToken);
        }

        if (lookups is not null && lookupStore is not null && feed.Source == LinearSourceIds.Issues && settings.Linear is { } linear)
        {
            var run = new LinearLookupsRun(lookups, lookupStore, linear, failures.Clock, failures);
            steps.Add(row => run.Execute(row, cancellationToken));
        }

        return steps;
    }

    private void AddProjectSteps(List<Func<SourceSync, ValueTask<SourceSync>>> steps, ContextSettings settings, CancellationToken cancellationToken)
    {
        if (identities is not null && viewers?.ForLinear(settings) is { } viewer)
        {
            var run = new LinearViewerRun(viewer, identities, failures.Clock);
            steps.Add(row => run.Execute(row, cancellationToken));
        }

        if (projectUpdates is not null && projectUpdateStore is not null && settings.Linear is { } linear)
        {
            var run = new LinearProjectUpdatesRun(projectUpdates, projectUpdateStore, linear, failures);
            steps.Add(row => run.Execute(row, cancellationToken));
        }
    }
}
