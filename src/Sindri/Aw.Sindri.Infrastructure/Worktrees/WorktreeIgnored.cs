using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>Lists what git ignores in a worktree, for <see cref="GitWorktreeInspector.Ignored"/>.</summary>
internal static class WorktreeIgnored
{
    /// <summary>Lists the ignored files and folders.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>Paths relative to the worktree, a folder with a '/' at its end; null when git fails.</returns>
    internal static async ValueTask<IReadOnlyList<string>?> List(string path, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(path))
        {
            return [];   // a tree whose folder is gone holds nothing, and its record must still be droppable
        }

        // why 'matching': git then names the folder an ignore rule names (node_modules/), not every file in it
        var status = await GitProcess.RunKeepingSystemConfig(path, ["--no-optional-locks", "status", "--porcelain", "-z", "--ignored=matching", "--untracked-files=all"], cancellationToken).ConfigureAwait(false);
        return status.Exit == 0
            ? [.. status.Output.Split('\0').Where(static line => line.StartsWith("!! ", StringComparison.Ordinal)).Select(static line => line[3..]).Where(name => HoldsFile(Path.Combine(path, name.TrimEnd('/'))))]
            : null;
    }

    // why: git names an empty ignored folder too, and Serena makes four of them in every tree
    private static bool HoldsFile(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is null && (!Directory.Exists(path) || Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;   // boundary: a folder that can't be read may hold anything
        }
    }
}
