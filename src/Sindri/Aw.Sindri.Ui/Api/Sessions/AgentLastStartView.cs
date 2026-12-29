namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>GET /sindri/sessions/last-start (agents spec §15.4): the repo and agent of the last 2xx start; both null when none.</summary>
/// <param name="Repo">The last repo's name.</param>
/// <param name="Agent">The last agent's wire id.</param>
internal sealed record AgentLastStartView(string? Repo, string? Agent)
{
    /// <summary>The ids of the agents this computer may use, the one a start without a named agent takes first; null from a Sindri that does not say.</summary>
    public IReadOnlyList<AgentLastStartAgent>? Agents { get; init; }
}
