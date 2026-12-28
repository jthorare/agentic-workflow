using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Features.WriteLinear;

/// <summary>
/// The Linear project writes (boards spec D5, issue 4980), in the order the issue writes go (<see cref="ContextLinearWrites"/>): the caller (a session is refused, SND-CONTEXT-020), the profile's Linear settings (SND-CONTEXT-002 when none), the local checks
/// (SND-LINEAR-015), one live read of the project for an edit or a status update (SND-LINEAR-005 when Linear has none in the profile's teams, 010 when it can't be reached), for an edit the comparison with what its caller read (<see cref="LinearProjectWriteConflict"/>), and the mutation. When the mutation was sent and got no answer (SND-LINEAR-011)
/// the project or the status update is read once more: found counts as applied, not found or unreadable is <see cref="LinearProjectWriteUnknown"/>. A repeated client id that Linear refuses goes through the same re-read, so a retry of a write that landed answers it and never makes a second one.
/// A status update Linear took is put into the store as Linear answered it, so a read shows it before the feed's next tick; a created or edited project waits for the projects feed.
/// </summary>
/// <param name="writes">The mutations, sent with the write key.</param>
/// <param name="reads">The live reads, sent with the read key.</param>
/// <param name="updates">The store of status updates.</param>
/// <param name="scrubbers">Builds the ingest clean <see cref="AsStored"/> uses, with the profile's extra patterns.</param>
internal sealed class ContextLinearProjectWrites(ILinearProjectWrites writes, ILinearProjectLiveReads reads, ILinearProjectUpdateStore updates, IScrubberFactory scrubbers) : IContextLinearProjectWrites
{
    /// <inheritdoc />
    public ValueTask<Result<LinearProjectView>> LiveProject(ExternalId projectId, ContextScope scope, CancellationToken cancellationToken) =>
        LinearWritePipeline.Live(scope, settings => reads.Project(settings, projectId, cancellationToken), Missing(projectId));

    /// <inheritdoc />
    public async ValueTask<Result<LinearTeamProjects>> TeamProjects(string team, ContextScope scope, CancellationToken cancellationToken)
    {
        var listed = await LinearWritePipeline.Live(scope, linear => reads.TeamProjects(linear, team, cancellationToken), $"{team} isn't one of your Linear teams.").ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var settings = LinearWritePipeline.Read(scope);
        var made = settings.IsError ? settings.Error : scrubbers.For(settings.Value.ExtraPatterns);
        if (made.IsError)
        {
            return made.Error;
        }

        return listed.Value with { Projects = [.. listed.Value.Projects.Select(p => Cleaned(p, made.Value))] };
    }

    /// <inheritdoc />
    public Result<LinearProjectView> AsStored(LinearProjectView live, ContextScope scope)
    {
        ArgumentNullException.ThrowIfNull(live);
        var settings = LinearWritePipeline.Read(scope);
        var made = settings.IsError ? settings.Error : scrubbers.For(settings.Value.ExtraPatterns);
        if (made.IsError)
        {
            return made.Error;
        }

        var (name, description) = RecordBatches.Stored(live.Name, live.Description, LinearRecordKeys.Project(live.Id)?.Value ?? live.Id.Value, made.Value);
        return live with { Name = name, Description = description };
    }

    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectWriteOutcome>> CreateProject(LinearProjectDraft draft, LinearClientId clientId, ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(clientId);
        var settings = LinearWritePipeline.Settings(scope);
        if ((settings.IsError ? settings.Error : LinearWriteLimits.ProjectDraft(draft)) is { } refused)
        {
            return refused;
        }

        var sent = await writes.CreateProject(settings.Value, draft, clientId, cancellationToken).ConfigureAwait(false);
        var landed = await LinearWritePipeline.Landed(sent, byClientId: true, () => ReadProject(settings.Value, ExternalId.From(clientId.Value), cancellationToken)).ConfigureAwait(false);
        return Applied(landed);
    }

    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectWriteOutcome>> ChangeProject(ExternalId projectId, LinearProjectChange change, ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var prepared = await Prepare(scope, LinearWriteLimits.ProjectChange(change), projectId, cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        var (settings, project) = prepared.Value;
        if (change.Overwrites(project))
        {
            return new LinearProjectWriteConflict(project);
        }

        var sent = await writes.UpdateProject(settings, project.Id, change, cancellationToken).ConfigureAwait(false);
        var landed = await LinearWritePipeline.Landed(
            sent, byClientId: false, async () => await ReadProject(settings, project.Id, cancellationToken).ConfigureAwait(false) is { } now && LinearProjectChangeApplied.In(change, now) ? now : null).ConfigureAwait(false);
        return Applied(landed);
    }

    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectWriteOutcome>> PostProjectUpdate(ExternalId projectId, LinearProjectUpdateDraft update, ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        var prepared = await Prepare(scope, LinearWriteLimits.ProjectUpdate(update), projectId, cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        var (settings, project) = prepared.Value;
        var sent = await writes.CreateProjectUpdate(settings, project.Id, update, cancellationToken).ConfigureAwait(false);
        var landed = await LinearWritePipeline.Landed(sent, byClientId: true, async () =>
        {
            var read = await reads.ProjectUpdate(settings, ExternalId.From(update.ClientId.Value), cancellationToken).ConfigureAwait(false);
            return read.IsSuccess && read.Value is { } found && found.ProjectId == project.Id ? found : null;
        }).ConfigureAwait(false);
        if (landed.IsError)
        {
            return landed.Error;
        }

        if (landed.Value.Record is not { } row)
        {
            return new LinearProjectWriteUnknown();
        }

        // why: Linear has the update now, so a caller that went away doesn't keep it out of the store
        var stored = await updates.Put(row, CancellationToken.None).ConfigureAwait(false);
        return new LinearProjectUpdatePosted(row, stored.IsSuccess) { FoundOnReread = landed.Value.FoundOnReread };
    }

    private static Result<LinearProjectWriteOutcome> Applied(Result<LinearWriteLanding<LinearProjectView>> landed)
    {
        if (landed.IsError)
        {
            return landed.Error;
        }

        return landed.Value.Record is { } project ? new LinearProjectWriteApplied(project) { FoundOnReread = landed.Value.FoundOnReread } : new LinearProjectWriteUnknown();
    }

    // why: the caller, then the settings, then the local checks, then the live read: a refusal further down never costs a request
    private async ValueTask<Result<(LinearSettings Settings, LinearProjectView Project)>> Prepare(ContextScope scope, Error? local, ExternalId projectId, CancellationToken cancellationToken)
    {
        var settings = LinearWritePipeline.Settings(scope);
        if ((settings.IsError ? settings.Error : local) is { } refused)
        {
            return refused;
        }

        var project = LinearWritePipeline.Resolve(await reads.Project(settings.Value, projectId, cancellationToken).ConfigureAwait(false), Missing(projectId));
        return project.IsError ? project.Error : (settings.Value, project.Value);
    }

    private static LinearTeamProject Cleaned(LinearTeamProject project, Scrubbers clean)
    {
        var key = LinearRecordKeys.Project(project.Id)?.Value ?? project.Id.Value;
        var lead = project.LeadName is { } name ? RecordBatches.Stored(name, description: null, key, clean).Name : null;
        return project with { Name = RecordBatches.Stored(project.Name, description: null, key, clean).Name, LeadName = lead };
    }

    private static string Missing(ExternalId projectId) => $"No Linear project {projectId.Value} in your teams (deleted, or moved).";

    // why: a re-read that fails is no answer either, so the caller hears Unknown, never an error for a write that may have landed
    private async ValueTask<LinearProjectView?> ReadProject(LinearSettings settings, ExternalId projectId, CancellationToken cancellationToken)
    {
        var read = await reads.Project(settings, projectId, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess ? read.Value : null;
    }
}
