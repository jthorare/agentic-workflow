using Aw.Kernel;
using Aw.Sindri.Core.Workflow;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary>The run diff through git (engine P8 D10): HEAD from 'rev-parse', "nothing changed" from HEAD equal to the start and an empty 'status --porcelain' (staged, unstaged and untracked all count).</summary>
internal sealed class GitRunDiff : IRunDiff
{
    public async ValueTask<Result<string>> Head(string worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var run = await GitProcess.Run(worktree, ["rev-parse", "--verify", "HEAD"], cancellationToken).ConfigureAwait(false);
        return run.Exit == 0 ? run.Output : WorkflowErrors.EffectFailed.With($"git rev-parse HEAD failed in {worktree}: {run.Error.Trim()}");
    }

    public async ValueTask<Result<bool>> IsEmpty(string worktree, string startHead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startHead);
        var head = await Head(worktree, cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        if (!string.Equals(head.Value, startHead, StringComparison.Ordinal))
        {
            return false;
        }

        var status = await GitProcess.Run(worktree, ["status", "--porcelain", "--untracked-files=all"], cancellationToken, hardened: true, keepSystemConfig: true).ConfigureAwait(false);
        return status.Exit == 0 ? status.Output.Length == 0 : WorkflowErrors.EffectFailed.With($"git status failed in {worktree}: {status.Error.Trim()}");
    }

    public async ValueTask<Result<bool>> IsUnpublished(string worktree, string? startHead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var status = await GitProcess.Run(worktree, ["status", "--porcelain", "--untracked-files=all"], cancellationToken, hardened: true, keepSystemConfig: true).ConfigureAwait(false);
        if (status.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git status failed in {worktree}: {status.Error.Trim()}");
        }

        if (status.Output.Length > 0)
        {
            return true;
        }

        return await HasOwnCommits(worktree, startHead, cancellationToken).ConfigureAwait(false);
    }

    // why: the branch's own commits are those no remote and no OTHER local branch holds, so a step continued on earlier commits still counts them
    private static async ValueTask<Result<bool>> HasOwnCommits(string worktree, string? startHead, CancellationToken cancellationToken)
    {
        var current = await GitProcess.Run(worktree, ["symbolic-ref", "--quiet", "HEAD"], cancellationToken).ConfigureAwait(false);
        var branch = current.Exit == 0 ? current.Output.Trim() : null;
        var refs = await GitProcess.Run(worktree, ["for-each-ref", "--format=%(refname)", "refs/heads", "refs/remotes"], cancellationToken).ConfigureAwait(false);
        if (refs.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git for-each-ref failed in {worktree}: {refs.Error.Trim()}");
        }

        var others = refs.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(r => !string.Equals(r, branch, StringComparison.Ordinal)).ToArray();

        // why: a repo with no other ref has nothing to compare with but where the session started
        var held = others.Length > 0 || startHead is null ? others : [startHead];
        var ahead = await GitProcess.Run(worktree, ["rev-list", "--max-count=1", "HEAD", "--not", .. held], cancellationToken).ConfigureAwait(false);
        return ahead.Exit == 0 ? ahead.Output.Trim().Length > 0 : WorkflowErrors.EffectFailed.With($"git rev-list failed in {worktree}: {ahead.Error.Trim()}");
    }

    public async ValueTask<Result<IReadOnlyList<string>>> ChangedPaths(string worktree, string baseCommit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseCommit);
        var tracked = await GitProcess.Run(worktree, ["diff", "--name-only", "-z", baseCommit, "--"], cancellationToken, hardened: true, keepSystemConfig: true).ConfigureAwait(false);
        if (tracked.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git diff {baseCommit} failed in {worktree}: {tracked.Error.Trim()}");
        }

        var untracked = await GitProcess.Run(worktree, ["ls-files", "--others", "--exclude-standard", "-z"], cancellationToken, hardened: true, keepSystemConfig: true).ConfigureAwait(false);
        if (untracked.Exit != 0)
        {
            return WorkflowErrors.EffectFailed.With($"git ls-files failed in {worktree}: {untracked.Error.Trim()}");
        }

        IReadOnlyList<string> paths = [.. tracked.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Concat(untracked.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return Results.Success(paths);
    }
}
