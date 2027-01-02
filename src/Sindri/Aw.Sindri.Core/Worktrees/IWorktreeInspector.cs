namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: reads worktrees without changing one (git status, git branch, the process table, the folder). Every git call ends its options with '--' where it takes a name.</summary>
public interface IWorktreeInspector
{
    /// <summary>Whether the repo accepts <paramref name="branch"/> as a branch name ('git check-ref-format --branch').</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="branch">The name.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>True when git accepts it.</returns>
    public ValueTask<bool> IsBranchName(string repoRoot, string branch, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="path"/> sits strictly inside <paramref name="root"/> once symbolic links of the folders that exist are resolved.</summary>
    /// <param name="root">The repo's worktree root.</param>
    /// <param name="path">The path to check.</param>
    /// <returns>True when it is inside.</returns>
    public bool IsContained(string root, string path);

    /// <summary>Whether the folder of a tracked worktree is still there. One look at the disk and no git call, so a create can ask it for every record.</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <returns>True when the folder exists; false when it is gone or can't be seen.</returns>
    public bool FolderExists(string path);

    /// <summary>Whether the folder is what a 'git worktree remove' that was cut off part-way leaves (issue 5497): it is there, it holds files and its '.git' is gone. Nothing can check what is in such a folder.</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <returns>True for such a leftover; false for a worktree, an empty folder and a folder that is gone.</returns>
    public bool IsLeftover(string path) => false;

    /// <summary>Whether the folder is there and has its own '.git', so git commands run in it answer for it and not for a checkout above it.</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <returns>True when it has; false for a folder that is gone, is empty or lost its '.git'.</returns>
    public bool HasGit(string path) => FolderExists(path);

    /// <summary>Why the folder is a tree 'git worktree add' has not finished, or never will (issue 6016): such a tree is not handed out.</summary>
    /// <param name="path">The worktree's absolute path.</param>
    /// <returns>The reason with what to do, or null for a finished tree and for a folder that is no linked worktree.</returns>
    public string? HalfMade(string path) => null;

    /// <summary>What the worktree is like now.</summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The state.</returns>
    public ValueTask<WorktreeState> Inspect(ManagedWorktree worktree, CancellationToken cancellationToken);

    /// <summary>
    /// Why a remove would drop commits nobody else holds: the commits of the tree's HEAD that its upstream branch lacks or, with no upstream, that are in no remote branch and in none of main and master.
    /// A clove clone answers null: clove's own remove counts them.
    /// </summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="cancellationToken">Cancels the git calls.</param>
    /// <returns>The reason for the SND-WT-004 message, or null when nothing is unpushed. Commits that can't be counted are a reason; so is a folder that lost its '.git' (a remove that was cut off part-way), which nothing can check.</returns>
    public ValueTask<string?> Unpushed(ManagedWorktree worktree, CancellationToken cancellationToken);

    /// <summary>A process whose working folder is inside the worktree, for the release refusal.</summary>
    /// <param name="path">The worktree.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>A short description of the first one, or null when none is found (and always null where <see cref="SeesHolders"/> is false). A look that failed on macOS is a holder too: nobody knows who works there.</returns>
    public ValueTask<string?> HeldBy(string path, CancellationToken cancellationToken);

    /// <summary>The worktrees git lists for the repo, and the folders under '.claude/worktrees', that are not in <paramref name="tracked"/>. The main checkout is left out.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="tracked">The absolute paths the registry tracks, each as registered and as its real path.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>Each orphan's path and branch (empty for a detached or plain folder).</returns>
    public ValueTask<IReadOnlyList<UntrackedWorktree>> Untracked(string repoRoot, IReadOnlySet<string> tracked, CancellationToken cancellationToken);

    /// <summary>What git ignores in the worktree and a remove would delete without a word: neither <see cref="Inspect"/> nor 'git worktree remove' counts these files.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>Paths relative to the worktree, a wholly ignored folder as one path that ends with '/'. Links and folders that hold no file are left out: nothing is lost with them. Empty when the folder is gone. Null when git can't list them, or this inspector can't tell.</returns>
    public ValueTask<IReadOnlyList<string>?> Ignored(string path, CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<string>?>(null);

    /// <summary>The status lines of a dirty tree, for the SND-WT-004 message.</summary>
    /// <param name="path">The worktree.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>At most 10 lines.</returns>
    public ValueTask<string> StatusSummary(string path, CancellationToken cancellationToken);

    /// <summary>The commit the worktree's HEAD sits on (40 hex digits), or null when the folder is gone or git cannot read it.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The 40-char commit sha, or null.</returns>
    public ValueTask<string?> HeadCommit(string path, CancellationToken cancellationToken);

    /// <summary>The branch the worktree has checked out, or null when the folder is gone, HEAD is detached or this inspector can't tell.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The short branch name, or null.</returns>
    public ValueTask<string?> CurrentBranch(string path, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(null);

    /// <summary>The branches of 'origin' whose last known tip is the worktree's HEAD: work is often published under another name than the local branch has, and a detached HEAD has none.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the git call.</param>
    /// <returns>The branch names without 'origin/'; null when git can't say, or this inspector can't tell.</returns>
    public ValueTask<IReadOnlyList<string>?> PublishedAs(string path, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<string>?>(null);

    /// <summary>Whether <see cref="HeldBy"/> can see the processes here. When it can't, its null does not mean that nobody works in a folder.</summary>
    public bool SeesHolders => true;
}
