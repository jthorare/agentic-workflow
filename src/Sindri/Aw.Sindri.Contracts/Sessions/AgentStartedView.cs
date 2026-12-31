namespace Aw.Sindri.Contracts.Sessions;

/// <summary>The 2xx answer of POST /sindri/sessions (agents spec §15.8): the new session in its Starting state.</summary>
/// <param name="Id">The row id: sindri-&lt;actId&gt; until the agent writes its fleet file.</param>
/// <param name="ActId">The key the form sent.</param>
/// <param name="State">Always starting.</param>
/// <param name="Host">Where the tmux session runs; null in the answer to a paired phone, whose session is named sindri-&lt;actId&gt;.</param>
public sealed record AgentStartedView(string Id, string ActId, string State, AgentStartedHost? Host = null);
