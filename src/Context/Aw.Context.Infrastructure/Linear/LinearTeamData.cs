namespace Aw.Context.Infrastructure.Linear;

/// <summary>The data of the TeamStates, TeamCycles, TeamMembers and TeamLabels operations: one team with the next page of one of its lists.</summary>
/// <param name="Team">The Team Linear serves.</param>
internal sealed record LinearTeamData(LinearLookupsTeam Team);
