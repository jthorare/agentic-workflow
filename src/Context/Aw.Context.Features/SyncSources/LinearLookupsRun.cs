using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// The step after the Linear issue feed's tick (linear hub spec 2026-11-04 §4.2, issue 5257): what the pickers and filters offer. It reads the workspace's key, then three parts one after the other: the profile's teams with their states,
/// cycles, members and labels, the projects, and the initiatives. It runs once per tick, after the issues, and also when the tick ended at its time cap, so the pickers fill during a long re-read. A tick that failed is returned as it is
/// (the calls would fail too). A part that fails keeps its stored rows, with its code beside them, and doesn't stop the next part; the feed's row stays as it was, and the next tick asks again.
/// </summary>
/// <param name="lookups">Reads the lists from Linear.</param>
/// <param name="store">Keeps them.</param>
/// <param name="settings">The checked 'context.sources.linear' settings.</param>
/// <param name="clock">Stamps each part and team with the time it was replaced.</param>
internal sealed class LinearLookupsRun(ILinearLookups lookups, ILinearLookupStore store, LinearSettings settings, TimeProvider clock)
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

        if (await Workspace(cancellationToken).ConfigureAwait(false) is { } unknown)
        {
            foreach (var part in Enum.GetValues<LinearLookupPart>())
            {
                await Keep(part, unknown, cancellationToken).ConfigureAwait(false);
            }

            return row;
        }

        await Parts(cancellationToken).ConfigureAwait(false);
        return row;
    }

    // why: after a key that is unusable or refused, or a rate limit (which reads as a Linear that is down, SND-CONTEXT-010), the next part would be answered the same: it isn't asked and keeps that code
    private async ValueTask Parts(CancellationToken cancellationToken)
    {
        var teams = await Teams(cancellationToken).ConfigureAwait(false);
        await Keep(LinearLookupPart.Teams, teams, cancellationToken).ConfigureAwait(false);
        var projects = Stops(teams) ? teams : await Projects(cancellationToken).ConfigureAwait(false);
        await Keep(LinearLookupPart.Projects, projects, cancellationToken).ConfigureAwait(false);
        var initiatives = Stops(projects) ? projects : await Initiatives(cancellationToken).ConfigureAwait(false);
        await Keep(LinearLookupPart.Initiatives, initiatives, cancellationToken).ConfigureAwait(false);
    }

    private static bool Stops(Error? failure) => failure is not null
        && (failure.Code == ContextErrors.SourceNotConfigured.Code || failure.Code == ContextErrors.LinearKeyRefused.Code || failure.Code == ContextErrors.SourceUnavailable.Code);

    // why: the key comes first, because the store clears the old workspace's rows when it changes; without it the rows below could be another workspace's beside this one's, so nothing is written
    private async ValueTask<Error?> Workspace(CancellationToken cancellationToken)
    {
        var read = await lookups.FetchWorkspaceUrlKey(settings, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } key)
        {
            return read.IsError ? read.Error : null;   // Linear sent no key: the stored one stays
        }

        var kept = await store.ReplaceWorkspaceUrlKey(key, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : null;
    }

    private async ValueTask<Error?> Teams(CancellationToken cancellationToken)
    {
        var read = await lookups.Fetch(settings, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        foreach (var team in read.Value)
        {
            var replaced = await store.ReplaceTeam(team with { SyncedAt = clock.GetUtcNow() }, cancellationToken).ConfigureAwait(false);
            if (replaced.IsError)
            {
                return replaced.Error;
            }
        }

        var kept = await store.KeepTeams([.. read.Value.Select(static t => t.TeamId).OfType<ExternalId>()], clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : null;
    }

    private async ValueTask<Error?> Projects(CancellationToken cancellationToken)
    {
        var read = await lookups.FetchProjects(settings, cancellationToken).ConfigureAwait(false);
        var kept = read.IsError ? read.Error : await store.ReplaceProjects(read.Value, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : null;
    }

    private async ValueTask<Error?> Initiatives(CancellationToken cancellationToken)
    {
        var read = await lookups.FetchInitiatives(settings, cancellationToken).ConfigureAwait(false);
        var kept = read.IsError ? read.Error : await store.ReplaceInitiatives(read.Value, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : null;
    }

    private async ValueTask Keep(LinearLookupPart part, Error? failure, CancellationToken cancellationToken)
    {
        if (failure is not null)
        {
            _ = await store.KeepFailure(part, failure.Code, cancellationToken).ConfigureAwait(false);
        }
    }
}
