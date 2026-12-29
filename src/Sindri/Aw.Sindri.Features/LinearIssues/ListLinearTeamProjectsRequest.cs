using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>MCP linear_project_list (issue 6102; query): the projects of one picked Linear team, read live.</summary>
/// <param name="Team">The team's key, 'ENG'.</param>
internal sealed record ListLinearTeamProjectsRequest(string Team) : IQuery<ListLinearTeamProjectsResponse>;
