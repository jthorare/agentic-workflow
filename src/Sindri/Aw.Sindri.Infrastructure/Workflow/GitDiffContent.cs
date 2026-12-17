using Aw.Kernel;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary><see cref="IDiffContent"/> through git: the committed change from one commit to another, without rename detection so a moved file's lines count as added, and without replace refs, so the added lines are those of the commit a push sends.</summary>
internal sealed class GitDiffContent : IDiffContent
{
    public async ValueTask<Result<IReadOnlyList<(string Path, int Line, string Text)>>> AddedLines(string worktree, string baseCommit, string head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseCommit);
        ArgumentNullException.ThrowIfNull(head);
        var run = await GitProcess.Run(worktree, ["--no-replace-objects", .. DiffAddedLines.GitArgs("--end-of-options", baseCommit, head, "--")], cancellationToken).ConfigureAwait(false);
        return run.Exit == 0
            ? DiffAddedLines.Parse(run.Output, WorkflowErrors.EffectFailed)
            : WorkflowErrors.EffectFailed.With($"git diff {baseCommit} {head} failed in {worktree}: {run.Error.Trim()}");
    }

    public async ValueTask<Result<IReadOnlySet<string>>> BinaryPaths(string worktree, string baseCommit, string head, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseCommit);
        ArgumentNullException.ThrowIfNull(head);
        var run = await GitProcess.Run(worktree, ["--no-replace-objects", .. DiffAddedLines.BinaryArgs("--end-of-options", baseCommit, head, "--")], cancellationToken).ConfigureAwait(false);
        return run.Exit == 0
            ? Results.Success<IReadOnlySet<string>>(DiffAddedLines.BinaryPaths(run.Output))
            : WorkflowErrors.EffectFailed.With($"git diff --numstat {baseCommit} {head} failed in {worktree}: {run.Error.Trim()}");
    }

    public async ValueTask<Result<IReadOnlyList<string>>> DeletedPaths(string worktree, string baseCommit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(baseCommit);
        var run = await GitProcess.Run(worktree, ["diff", "--name-only", "-z", "--no-renames", "--no-relative", "--diff-filter=D", "--end-of-options", baseCommit, "HEAD", "--"], cancellationToken).ConfigureAwait(false);
        if (run.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git diff {baseCommit} HEAD failed in {worktree}: {run.Error.Trim()}");
        }

        IReadOnlyList<string> paths = [.. run.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return Results.Success(paths);
    }
}
