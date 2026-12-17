using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

/// <summary>
/// Reads the states, cycles, members and labels of the profile's teams (spec 2026-11-04 §4.2): the teams, each with the first page of its four lists, then the pages that are left of each.
/// The page sizes keep a query under the 10,000 points Linear allows one query, where a list costs its size times the cost of a node.
/// </summary>
/// <param name="client">The Linear client.</param>
/// <param name="deadline">How long each call gets.</param>
/// <param name="clock">The clock the current cycle is judged by.</param>
internal sealed class LinearLookupsReader(LinearClient client, TimeSpan deadline, TimeProvider clock)
{
    private const int TeamsPage = 10;

    /// <summary>Reads every team the settings name (every team the key sees when they name none).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One entry per team, or the source's error.</returns>
    public async ValueTask<Result<IReadOnlyList<LinearTeamLookups>>> Read(CancellationToken cancellationToken)
    {
        var teams = client.Settings.Teams;
        var list = new LinearList<LinearLookupsData, LinearLookupsTeam>("Lookups", teams.Count > 0 ? LinearFilters.TeamKeys(teams) : null, int.MaxValue, static d => d.Teams, TeamsPage);
        var read = new LinearWholeRead(client, deadline, clock);
        var nodes = await read.All(list, cancellationToken).ConfigureAwait(false);
        if (nodes.IsError)
        {
            return nodes.Error;
        }

        var now = clock.GetUtcNow();
        List<LinearTeamLookups> whole = [];
        foreach (var node in nodes.Value)
        {
            var team = await Whole(read, node, cancellationToken).ConfigureAwait(false);
            if (team.IsError)
            {
                return team.Error;
            }

            if (Team(team.Value, now) is { } lookups)
            {
                whole.Add(lookups);
            }
        }

        return whole;
    }

    /// <summary>Reads the workspace's URL key.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The key, or null when Linear sends none; the source's error.</returns>
    public async ValueTask<Result<string?>> ReadUrlKey(CancellationToken cancellationToken)
    {
        var data = await client.Query<LinearOrganizationData>("Organization", [], deadline, cancellationToken).ConfigureAwait(false);
        return data.IsError ? data.Error : Results.Success(string.IsNullOrWhiteSpace(data.Value.Organization.UrlKey) ? null : data.Value.Organization.UrlKey);
    }

    // The team with every page of its four lists
    private static async ValueTask<Result<LinearLookupsTeam>> Whole(LinearWholeRead read, LinearLookupsTeam team, CancellationToken cancellationToken)
    {
        var states = await read.Rest(new LinearNestedList<LinearTeamData, LinearLookupsState>("TeamStates", team.Id, team.States, static d => d.Team.States), cancellationToken).ConfigureAwait(false);
        var cycles = states.IsError ? states.Error : await read.Rest(new LinearNestedList<LinearTeamData, LinearLookupsCycle>("TeamCycles", team.Id, team.Cycles, static d => d.Team.Cycles), cancellationToken).ConfigureAwait(false);
        var members = cycles.IsError ? cycles.Error : await read.Rest(new LinearNestedList<LinearTeamData, LinearLookupsMember>("TeamMembers", team.Id, team.Members, static d => d.Team.Members), cancellationToken).ConfigureAwait(false);
        var labels = members.IsError ? members.Error : await read.Rest(new LinearNestedList<LinearTeamData, LinearLookupsLabel>("TeamLabels", team.Id, team.Labels, static d => d.Team.Labels), cancellationToken).ConfigureAwait(false);
        return labels.IsError ? labels.Error : team with { States = states.Value, Cycles = cycles.Value, Members = members.Value, Labels = labels.Value };
    }

    // A team whose id isn't usable is left out; so is any row that has none (Linear sends uuids, so neither happens against Linear itself)
    private static LinearTeamLookups? Team(LinearLookupsTeam team, DateTimeOffset now) => LinearExternalIds.Of(team.Id) is not { } id
        ? null
        : new LinearTeamLookups(id, team.Key, States(team), LinearCycles.Pick(Cycles(team), now), Members(team), Labels(team), team.Name, now);

    private static List<LinearLookupState> States(LinearLookupsTeam team) =>
        [.. (team.States?.Nodes ?? []).Select(static s => Row(s.Id, i => new LinearLookupState(i, s.Name, s.Type, s.Position))).OfType<LinearLookupState>().OrderBy(static s => s.Position)];

    private static IEnumerable<LinearLookupCycle> Cycles(LinearLookupsTeam team) =>
        (team.Cycles?.Nodes ?? []).Select(static c => Row(c.Id, i => new LinearLookupCycle(i, c.Number, c.Name, c.StartsAt, c.EndsAt))).OfType<LinearLookupCycle>();

    private static List<LinearLookupMember> Members(LinearLookupsTeam team) =>
        [.. (team.Members?.Nodes ?? []).Select(static m => Row(m.Id, i => new LinearLookupMember(i, m.Name, m.DisplayName, m.Active))).OfType<LinearLookupMember>()];

    private static List<LinearLookupLabel> Labels(LinearLookupsTeam team) =>
        [.. (team.Labels?.Nodes ?? []).Where(static l => !string.IsNullOrEmpty(l.Name)).Select(static l => Row(l.Id, i => new LinearLookupLabel(i, l.Name ?? string.Empty, l.Color ?? string.Empty))).OfType<LinearLookupLabel>()];

    private static T? Row<T>(string id, Func<ExternalId, T> make)
        where T : class => LinearExternalIds.Of(id) is { } typed ? make(typed) : null;
}
