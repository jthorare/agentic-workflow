namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Whether a linked worktree must not be handed out. Either 'git worktree add' never finished it (issue 6016): git locks the tree with the reason 'initializing' while it checks out, and a git killed there leaves the lock,
/// with the tree on the right branch and commit and an empty or partial index. Or Sindri kept it after a checkout that was cut off or failed, and locked it with a reason that starts with <see cref="Kept"/>. Or it still has an <see cref="UnfinishedMark"/>.
/// </summary>
internal static class HalfMadeWorktree
{
    /// <summary>How the lock reason of a tree that Sindri kept starts; what follows says why.</summary>
    internal const string Kept = "sindri kept this tree: ";

    private const string Pointer = "gitdir: ";
    private const string Initializing = "initializing";

    /// <summary>Why the tree must not be handed out, or null when it may be (or it is not a linked worktree).</summary>
    /// <param name="worktree">The worktree's folder.</param>
    /// <returns>The reason with its fix, or null.</returns>
    internal static string? Why(string worktree)
    {
        if (Admin(worktree) is not { } admin)
        {
            return null;
        }

        var reason = Reason(Path.Combine(admin, "locked"));
        if (reason?.StartsWith(Kept, StringComparison.Ordinal) == true)
        {
            return $"{worktree} is not used: its checkout did not finish and Sindri kept this tree ({reason[Kept.Length..]}). Look into the folder and save what you need, then run git -C {RepoOf(admin)} worktree unlock {worktree} and git -C {RepoOf(admin)} worktree remove {worktree} (with --force once its files are not wanted). To use the tree as it is, only unlock it";
        }

        return string.Equals(reason, Initializing, StringComparison.Ordinal)
            ? $"{worktree} is half made, so it is not used. A git may still be making this tree, so try again in a minute. If it stays half made, first see that no git is still working on it: ps -axww -o pid,args | grep -E '[w]orktree add|[r]eset --hard' (then read its lines). While a line names this folder, or shows a reset you can't place, wait until it has ended: git removes whatever is at this path when it fails. Only then: look into the folder, unlock the tree (git -C {worktree} worktree unlock {worktree}), move the folder aside, then run git worktree prune in the repo"
            : Unseen(admin, worktree);
    }

    /// <summary>Whether git still has the tree locked for a 'worktree add' that writes its files, or that was killed while it did.</summary>
    /// <param name="worktree">The worktree's folder.</param>
    /// <returns>True for that lock only.</returns>
    internal static bool IsBeingWritten(string worktree) =>
        Admin(worktree) is { } admin && string.Equals(Reason(Path.Combine(admin, "locked")), Initializing, StringComparison.Ordinal);

    // the tree's folder under the common git folder's 'worktrees'; null when it is not a linked worktree
    private static string? Admin(string worktree)
    {
        var file = Path.Combine(worktree, ".git");
        var text = File.Exists(file) ? File.ReadAllText(file).Trim() : string.Empty;
        return text.StartsWith(Pointer, StringComparison.Ordinal) ? Path.GetFullPath(text[Pointer.Length..], worktree) : null;
    }

    /// <summary>What to do about a locked entry whose folder is gone.</summary>
    /// <param name="repoRoot">The repo that lists it.</param>
    /// <param name="path">The entry's folder.</param>
    /// <param name="why">What git says of the lock.</param>
    /// <returns>The message.</returns>
    internal static string Gone(string repoRoot, string path, string why) =>
        $"{path} is still a registered worktree and is locked, although its folder is gone ({why}). Unless the folder is on a disk that is away, run git -C {repoRoot} worktree unlock {path}, then start again";

    // the repo a tree's admin folder belongs to: a command run there works when the tree's folder is gone too
    private static string RepoOf(string admin)
    {
        var common = Path.GetFullPath(Path.Combine(admin, "..", ".."));
        return string.Equals(Path.GetFileName(common), ".git", StringComparison.Ordinal) ? Path.GetFullPath(Path.Combine(common, "..")) : common;
    }

    private static string? Unseen(string admin, string worktree)
    {
        if (UnfinishedMark.For(admin, worktree) is not { } mark)
        {
            return null;
        }

        // why: the note is there for the whole add, its hook too, so another start can meet a checkout that still runs
        var unfinished = $"{worktree} is not used: Sindri started a checkout there and did not see it finish. It may still be running, so try again in a minute. If it stays refused, first see that no git or hook is still working in the folder.";
        return Directory.Exists(admin)
            ? $"{unfinished} Then look into the folder and save what you need, run git -C {RepoOf(admin)} worktree remove {worktree} (after worktree unlock when git says it is locked; with --force once its files are not wanted), then delete {mark}. If the tree is complete, only delete {mark}"
            : $"{unfinished} git no longer knows this folder (a removal that failed part-way does that): save what you need, delete the folder and delete {mark}";
    }

    private static string? Reason(string locked)
    {
        try
        {
            return File.ReadAllText(locked).Trim();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;   // no lock, also when git finished a moment ago
        }
    }
}
