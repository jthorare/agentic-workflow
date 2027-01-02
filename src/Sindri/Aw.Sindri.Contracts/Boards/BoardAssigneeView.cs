namespace Aw.Sindri.Contracts.Boards;

/// <summary>The Linear user an assigned-to-me board follows, as the API serves it.</summary>
/// <param name="WorkspaceKey">The workspace's URL key.</param>
public sealed record BoardAssigneeView(string WorkspaceKey)
{
    /// <inheritdoc />
    public override string ToString() => "BoardAssigneeView(hidden)";
}
