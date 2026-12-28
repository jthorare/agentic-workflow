namespace Aw.Sindri.Features.LinearIssues;

/// <summary>The projects of one team, newest change first.</summary>
/// <param name="Team">The team's key, as Linear spells it.</param>
/// <param name="Projects">The projects.</param>
/// <param name="More">Linear has more of them than are listed.</param>
internal sealed record ListLinearTeamProjectsResponse(string Team, IReadOnlyList<LinearTeamProjectRow> Projects, bool More);
