namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>One agent of the last-start answer; the form needs only its id.</summary>
/// <param name="Id">The agent's wire id.</param>
internal sealed record AgentLastStartAgent(string Id);
