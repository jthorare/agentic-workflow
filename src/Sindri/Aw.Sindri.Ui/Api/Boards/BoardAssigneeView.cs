namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>The Linear user an assigned-to-me board follows, as the API serves it.</summary>
/// <param name="WorkspaceKey">The workspace's URL key.</param>
internal sealed record BoardAssigneeView(string WorkspaceKey);
