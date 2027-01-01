namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>The worktree "Try it" starts; both are null when there is none.</summary>
/// <param name="Repo">The repo's name.</param>
/// <param name="Path">The worktree's path.</param>
internal sealed record CardWorkplaceView(string? Repo = null, string? Path = null);
