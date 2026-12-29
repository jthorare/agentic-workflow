namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The work a session was started on from the New agent form.</summary>
/// <param name="Refs">What its ticket or prompt names.</param>
/// <param name="Repo">The profile repo it was started in.</param>
/// <param name="Tmux">The name of its tmux session, which stays when the agent reports its own session id.</param>
internal sealed record StartedWork(IReadOnlyList<TicketRef> Refs, string Repo, string Tmux);
