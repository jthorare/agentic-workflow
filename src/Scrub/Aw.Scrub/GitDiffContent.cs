using Aw.Kernel;

namespace Aw.Scrub;

/// <summary>The lines a commit adds, through git: the committed change from one commit to another, without rename detection so a moved file's lines count as added, and without replace refs, so the added lines are those of the commit a push sends.</summary>
internal sealed class GitDiffContent(ScrubGitRunner git)
{
    public async ValueTask<Result<IReadOnlyList<(string Path, int Line, string Text)>>> AddedLines(
        string worktree, string baseCommit, string head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseCommit);
        ArgumentNullException.ThrowIfNull(head);
        var run = await git(
            worktree, ["--no-replace-objects", .. DiffAddedLines.GitArgs("--end-of-options", baseCommit, head, "--")], cancellationToken).ConfigureAwait(false);
        return run.Exit == 0
            ? DiffAddedLines.Parse(run.Output, ScrubErrors.PushUnreadable)
            : ScrubErrors.PushUnreadable.With($"git diff {baseCommit} {head} failed in {worktree}: {run.Error.Trim()}");
    }

    public async ValueTask<Result<IReadOnlySet<string>>> BinaryPaths(string worktree, string baseCommit, string head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseCommit);
        ArgumentNullException.ThrowIfNull(head);
        var run = await git(
            worktree, ["--no-replace-objects", .. DiffAddedLines.BinaryArgs("--end-of-options", baseCommit, head, "--")],
            cancellationToken).ConfigureAwait(false);
        return run.Exit == 0
            ? Results.Success<IReadOnlySet<string>>(DiffAddedLines.BinaryPaths(run.Output))
            : ScrubErrors.PushUnreadable.With($"git diff --numstat {baseCommit} {head} failed in {worktree}: {run.Error.Trim()}");
    }
}
