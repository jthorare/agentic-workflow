namespace Aw.Sindri.Contracts.Setup;

/// <summary>
/// GET /sindri/setup (setup-once spec §7, API #458): the steps of setting Sindri up, in their fixed order (serve, sources, repo, profile, agent, mcp, map, first-workflow). The answer's
/// asOf is not read: the status carries the freshness the app shows.
/// </summary>
/// <param name="Steps">The steps, in the order the API serves them.</param>
public sealed record SetupView(IReadOnlyList<SetupStepView> Steps);
