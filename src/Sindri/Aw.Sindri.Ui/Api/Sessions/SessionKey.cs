namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>Which session a call is about.</summary>
/// <param name="Provider">The agent.</param>
/// <param name="Id">The session's id.</param>
internal sealed record SessionKey(string Provider, string Id);
