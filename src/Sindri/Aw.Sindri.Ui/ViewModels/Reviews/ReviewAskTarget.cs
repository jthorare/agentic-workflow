namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A live agent on another board that the review chat can ask (#5525 R3).</summary>
/// <param name="Provider">The agent's provider (claude-code or codex).</param>
/// <param name="Id">The session id.</param>
/// <param name="Name">"Board / card title", as the pick shows it.</param>
internal sealed record ReviewAskTarget(string Provider, string Id, string Name);
