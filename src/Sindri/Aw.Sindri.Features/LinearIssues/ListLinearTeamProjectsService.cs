using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Projects.Cards;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Lists a team's Linear projects (issue 6102), in this order: the caller (SND-AUTH-002 unless a person or an agent session); the team under the caller's own scope (SND-LINEAR-003 for a team that isn't picked,
/// or that a session's repo doesn't map to); then Linear's live list, read under the owner's scope as <see cref="GetLiveLinearProjectService"/> reads one project.
/// </summary>
/// <param name="callers">The current caller.</param>
/// <param name="facts">The stored Linear data, which says whether the caller sees the team.</param>
/// <param name="scopes">The owner's scope.</param>
/// <param name="engine">Context's Linear project reads and writes.</param>
internal sealed class ListLinearTeamProjectsService(ICallerContextAccessor callers, ILinearSideFacts facts, LinearScopes scopes, IContextLinearProjectWrites engine) : IService<ListLinearTeamProjectsRequest, ListLinearTeamProjectsResponse>
{
    public async ValueTask<Result<ListLinearTeamProjectsResponse>> Handle(ListLinearTeamProjectsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Listing a team's Linear projects") is { } refused)
        {
            return refused;
        }

        var seen = await facts.Lookups(request.Team, cancellationToken).ConfigureAwait(false);
        if (seen.IsError)
        {
            return LinearWriteFailures.Of(seen.Error);
        }

        if (seen.Value?.Team.Key is not { } team)
        {
            return SindriErrors.LinearTeamNotPicked.With($"Sindri only reads the Linear teams you picked; {request.Team} isn't one (fix: linear_team_list names them)");
        }

        var scope = await scopes.Write(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var listed = await engine.TeamProjects(team, scope.Value, cancellationToken).ConfigureAwait(false);
        return listed.IsError
            ? LinearWriteFailures.Of(listed.Error)
            : new ListLinearTeamProjectsResponse(team, [.. listed.Value.Projects.Select(Row)], listed.Value.More);
    }

    private static LinearTeamProjectRow Row(LinearTeamProject project) =>
        new("linear:project/" + project.Id.Value, project.Name, ProjectCards.StateOf(project.State), project.LeadName, Link(project.Url));

    private static string? Link(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) ? Permalinks.Allowed(parsed)?.AbsoluteUri : null;
}
