namespace Aw.Sindri.Ui.Api.Worktrees;

/// <summary>The paths of the worktree calls.</summary>
internal static class WorktreeRoutes
{
    /// <summary>The list.</summary>
    internal const string Root = "/sindri/worktrees";

    /// <summary>The sweep.</summary>
    internal const string Sweep = Root + "/sweep";

    /// <summary>The list of only these worktrees, for a second try at what a list couldn't check.</summary>
    /// <param name="ids">The tracked worktrees to read.</param>
    /// <param name="untrackedOf">The repos whose untracked worktrees to read.</param>
    /// <returns>The path with its query.</returns>
    internal static string Again(IEnumerable<string> ids, IEnumerable<string> untrackedOf) =>
        Root + "?" + string.Join('&', ids.Select(static id => "id=" + Uri.EscapeDataString(id)).Concat(untrackedOf.Select(static repo => "untracked=" + Uri.EscapeDataString(repo))));

    internal static string One(string worktreeId) => Root + "/" + Uri.EscapeDataString(worktreeId);
}
