using System.Diagnostics;
using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// The <see cref="ILinearProjectLiveReads"/> over the read client (issue 4980): one request per call with the read key (a team's list, up to four pages), never the store. 'Entity not found' (SND-CONTEXT-073) is a missing record, so null;
/// every other failure of the client passes through. A project none of whose teams is one of the profile's counts as missing, as an issue outside them does.
/// </summary>
/// <param name="linear">The factory of Linear's parts.</param>
internal sealed class LinearProjectLiveReads(LinearSources linear) : ILinearProjectLiveReads
{
    private const int Pages = 4;   // why: 200 projects in one answer is more than an agent reads; 'More' says there are others

    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectView?>> Project(LinearSettings settings, ExternalId projectId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var data = await linear.QueryById(settings, "LiveProject", projectId.Value, new LinearLiveProjectData(), cancellationToken).ConfigureAwait(false);
        if (data.IsError)
        {
            return data.Error;
        }

        if (data.Value.Project is not { } project)
        {
            return Results.Success<LinearProjectView?>(value: null);
        }

        return LinearProjectViews.Of(project) is { } view
            ? Results.Success(Listed(settings, view) ? view : null)
            : ContextErrors.LinearUnexpectedReply.With($"Linear answered project {projectId.Value} without a usable id; the live-read query may need updating.");
    }

    /// <inheritdoc />
    public async ValueTask<Result<LinearTeamProjects?>> TeamProjects(LinearSettings settings, string team, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(team);
        if (settings.Teams.Count > 0 && !settings.Teams.Contains(team, StringComparer.Ordinal))
        {
            return Results.Success<LinearTeamProjects?>(value: null);
        }

        var client = linear.CreateClient(settings);
        var deadline = linear.Deadline();
        var started = Stopwatch.GetTimestamp();
        var listed = new List<LinearTeamProject>();
        string? after = null;
        var more = false;
        for (var page = 0; page < Pages; page++)
        {
            var variables = LinearFilters.Variables(LinearFilters.OfTeams([], [team]), LinearProjectFeed.MaxPage, after);
            var data = await client.Query<LinearProjectsPullData>("ProjectsPull", variables, deadline - Stopwatch.GetElapsedTime(started), cancellationToken).ConfigureAwait(false);
            if (data.IsError)
            {
                return data.Error;
            }

            listed.AddRange(data.Value.Projects.Nodes.Select(Listed).OfType<LinearTeamProject>());
            more = data.Value.Projects.PageInfo is { HasNextPage: true };
            after = data.Value.Projects.PageInfo?.EndCursor;
            if (!more || after is null)
            {
                break;
            }
        }

        // why: a project changed between two pages is served on both
        return new LinearTeamProjects([.. listed.DistinctBy(static p => p.Id)], more);
    }

    /// <inheritdoc />
    public async ValueTask<Result<LinearProjectUpdateRow?>> ProjectUpdate(LinearSettings settings, ExternalId updateId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var data = await linear.QueryById(settings, "LiveProjectUpdate", updateId.Value, new LinearLiveProjectUpdateData(), cancellationToken).ConfigureAwait(false);
        if (data.IsError)
        {
            return data.Error;
        }

        return Results.Success(data.Value.ProjectUpdate is { } update ? LinearProjectViews.Row(update) : null);
    }

    // why: a node without a usable id names nothing a caller could use, so it is left out
    private static LinearTeamProject? Listed(LinearProjectNode project) =>
        ExternalId.TryFrom(project.Id, out var id) ? new LinearTeamProject(id, project.Name, project.Status?.Type ?? project.State, project.Url, project.Lead?.Name) : null;

    private static bool Listed(LinearSettings settings, LinearProjectView project) =>
        settings.Teams.Count == 0 || project.TeamKeys.Any(key => settings.Teams.Contains(key, StringComparer.Ordinal));
}
