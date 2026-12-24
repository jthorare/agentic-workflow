namespace Aw.Sindri.Ui.Api.Worktrees;

/// <summary>The paths of the worktree calls.</summary>
internal static class WorktreeRoutes
{
    /// <summary>The list.</summary>
    internal const string Root = "/sindri/worktrees";

    /// <summary>The sweep.</summary>
    internal const string Sweep = Root + "/sweep";

    internal static string One(string worktreeId) => Root + "/" + Uri.EscapeDataString(worktreeId);
}
