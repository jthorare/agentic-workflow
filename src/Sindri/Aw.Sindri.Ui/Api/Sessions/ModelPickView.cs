namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>An agent and its model: what POST /sindri/sessions/{provider}/{id}/model-pick sends, and what waits for the turn's end.</summary>
/// <param name="Agent">The agent's id.</param>
/// <param name="Model">The model's id, or null for the agent's default.</param>
internal sealed record ModelPickView(string Agent, string? Model = null);
