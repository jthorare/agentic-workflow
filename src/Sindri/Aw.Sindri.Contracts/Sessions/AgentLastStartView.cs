namespace Aw.Sindri.Contracts.Sessions;

/// <summary>GET /sindri/sessions/last-start (agents spec §15.4): the repo and agent of the last 2xx start, both null when none, and what can be started.</summary>
/// <param name="Repo">The last repo's name.</param>
/// <param name="Agent">The last agent's wire id.</param>
/// <param name="Repos">The repos an agent can start in; null from a Sindri that doesn't send them.</param>
/// <param name="Agents">The agents and whether each is ready; null from a Sindri that doesn't send them.</param>
public sealed record AgentLastStartView(string? Repo, string? Agent, IReadOnlyList<StartRepoView>? Repos = null, IReadOnlyList<StartAgentView>? Agents = null);
