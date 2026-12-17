using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>Reads the projects and the initiatives the Linear filters offer (issue 5257), each whole. The page sizes keep a query under the 10,000 points Linear allows one query, where a list costs its size times the cost of a node.</summary>
/// <param name="client">The Linear client.</param>
/// <param name="deadline">How long each call gets.</param>
/// <param name="clock">The clock a read is timed by.</param>
internal sealed class LinearChoicesReader(LinearClient client, TimeSpan deadline, TimeProvider clock)
{
    private const int ProjectsPage = 100;
    private const int InitiativesPage = 50;

    /// <summary>Reads every project the settings' teams can see (every project the key sees when they name none).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The projects, or the source's error.</returns>
    public async ValueTask<Result<IReadOnlyList<LinearLookupProject>>> ReadProjects(CancellationToken cancellationToken)
    {
        var teams = client.Settings.Teams;
        var read = new LinearWholeRead(client, deadline, clock);
        var list = new LinearList<LinearLookupProjectsData, LinearLookupsProject>("LookupProjects", teams.Count > 0 ? LinearFilters.OfTeams([], teams) : null, int.MaxValue, static d => d.Projects, ProjectsPage);
        var nodes = await read.All(list, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        List<LinearLookupProject> projects = [];
        foreach (var node in nodes.Value)
        {
            var shared = await read.Rest(new LinearNestedList<LinearLookupProjectData, LinearNamed>("ProjectTeams", node.Id, node.Teams, static d => d.Project.Teams), cancellationToken).ConfigureAwait(false);
            if (shared.IsError)
            {
                return shared.Error;
            }

            if (LinearExternalIds.Of(node.Id) is { } id)
            {
                projects.Add(new LinearLookupProject(id, node.Name, node.Status?.Type ?? string.Empty, LinearExternalIds.Of(node.Lead), Ids(shared.Value)));
            }
        }

        return projects;
    }

    /// <summary>Reads every initiative the key sees. Linear has no team on an initiative, so the settings' teams don't narrow it.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The initiatives, or the source's error.</returns>
    public async ValueTask<Result<IReadOnlyList<LinearLookupInitiative>>> ReadInitiatives(CancellationToken cancellationToken)
    {
        var read = new LinearWholeRead(client, deadline, clock);
        var list = new LinearList<LinearLookupInitiativesData, LinearLookupsInitiative>("LookupInitiatives", Filter: null, int.MaxValue, static d => d.Initiatives, InitiativesPage);
        var nodes = await read.All(list, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        List<LinearLookupInitiative> initiatives = [];
        foreach (var node in nodes.Value)
        {
            var own = await read.Rest(new LinearNestedList<LinearLookupInitiativeData, LinearNamed>("InitiativeProjects", node.Id, node.Projects, static d => d.Initiative.Projects), cancellationToken).ConfigureAwait(false);
            if (own.IsError)
            {
                return own.Error;
            }

            if (LinearExternalIds.Of(node.Id) is { } id)
            {
                initiatives.Add(new LinearLookupInitiative(id, node.Name, node.Status ?? string.Empty, LinearExternalIds.Of(node.Owner), LinearExternalIds.Of(node.ParentInitiative), Ids(own.Value)));
            }
        }

        return initiatives;
    }

    private static List<ExternalId> Ids(LinearConnection<LinearNamed> connection) => [.. connection.Nodes.Select(static n => LinearExternalIds.Of(n)).OfType<ExternalId>()];
}
