namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>The Linear user a board follows, by stable ids, never the display name.</summary>
/// <param name="Workspace">The workspace's id.</param>
/// <param name="Viewer">The user's id.</param>
/// <param name="WorkspaceKey">The workspace's URL key, for display.</param>
public sealed record BoardAssignee(string Workspace, string Viewer, string WorkspaceKey)
{
    /// <inheritdoc />
    public override string ToString() => "BoardAssignee(hidden)";
}
