namespace Aw.Sindri.Core.Boards;

/// <summary>The Linear user a board follows, by stable ids, never the display name.</summary>
/// <param name="Workspace">The workspace's id.</param>
/// <param name="Viewer">The user's id.</param>
/// <param name="WorkspaceKey">The workspace's URL key, for display.</param>
public sealed record BoardAssignee(string Workspace, string Viewer, string WorkspaceKey)
{
    /// <summary>Whether <paramref name="caller"/> may read or sync an assigned-to-me board: the owner, their mate and Sindri's own services, never a plain agent session.</summary>
    /// <param name="caller">The caller, or null.</param>
    /// <returns>True when allowed.</returns>
    public static bool MayRead(Commands.CallerContext? caller) =>
        caller is { Class: Commands.CallerClass.Human or Commands.CallerClass.Service } or { Class: Commands.CallerClass.Session, IsMate: true };
}
