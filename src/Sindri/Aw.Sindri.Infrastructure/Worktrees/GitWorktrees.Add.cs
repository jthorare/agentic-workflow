using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Worktrees;

internal sealed partial class GitWorktrees
{
    private static readonly Action<ILogger, string, Exception?> _leftBehind = LoggerMessage.Define<string>(LogLevel.Warning, new EventId(1, "WorktreeLeftBehind"), "{Reason}");

    /// <summary>One look at the repo and, when nothing answers the request yet, one 'git worktree add': the answer, or why the add failed (empty with an answer), and whether the branch is one this Create makes (<paramref name="branchIsNew"/>: an add before this one began it).</summary>
    private async Task<(Result<WorktreeCheckout>? Answer, string Failure, bool BranchIsNew)> PlanAndAdd(WorktreeRequest request, bool branchIsNew, CancellationToken cancellationToken)
    {
        var plan = await Plan(request, cancellationToken).ConfigureAwait(false);
        if (plan.Answer is { } answer)
        {
            return (answer, string.Empty, branchIsNew);
        }

        branchIsNew |= !plan.BranchExists;
        var added = await Add(request, plan.BranchExists, branchIsNew, cancellationToken).ConfigureAwait(false);
        if (added.IsError)
        {
            return (added.Error, string.Empty, branchIsNew);
        }

        if (added.Value.Exit != 0)
        {
            return (null, Reason(added.Value), branchIsNew);
        }

        _repos[Normal(request.Path)] = request.RepoRoot;
        return (new WorktreeCheckout(request.Path, request.BaseCommit, request.Branch), string.Empty, branchIsNew);
    }

    /// <summary>Runs the 'worktree add'. One that is cancelled part-way, or that a signal from outside ended, is cleared away first; the error says what could not be.</summary>
    private async Task<Result<GitRun>> Add(WorktreeRequest request, bool branchExists, bool branchIsNew, CancellationToken cancellationToken)
    {
        string[] add = branchExists
            ? ["worktree", "add", "--quiet", request.Path, request.Branch]
            : ["worktree", "add", "--quiet", "-b", request.Branch, request.Path, request.BaseCommit];   // why --quiet: a git that goes on after Sindri stopped has no reader, and writing its last line would fail it
        if (await UnfinishedMark.Set(request.RepoRoot, request.Path, cancellationToken).ConfigureAwait(false) is { } unmarked)
        {
            return unmarked;
        }

        request.Adding?.Invoke();
        try
        {
            var run = await GitProcess.RunUnbounded(git, request.RepoRoot, add, cancellationToken, wholeTree: true).ConfigureAwait(false);   // why: a checkout of a large repo takes long; it ends with the caller's cancellation
            if (WasKilled(run, request.Path))
            {
                return await ClearCutOff(request, branchIsNew).ConfigureAwait(false) is { } stays ? stays : run;   // why: git removes its half-made tree when it fails, but not when it is killed, as a box without memory does
            }

            await UnfinishedMark.Clear(request.RepoRoot, request.Path).ConfigureAwait(false);   // git ended by itself
            return run;
        }
        catch (OperationCanceledException)
        {
            if (await ClearCutOff(request, branchIsNew).ConfigureAwait(false) is { } left)
            {
                return left;
            }

            throw;
        }
    }

    // why: a signal gives 128 and its number, but a post-checkout hook's own exit becomes git's too, and git says 255 for a branch that exists. So only a tree that git still has locked, or none at all, is one it was killed in
    private static bool WasKilled(GitRun run, string path) =>
        run.Exit is > 128 and < 255 && (!Directory.Exists(path) || HalfMadeWorktree.IsBeingWritten(path));

    /// <summary>Clears what a cut-off add made, and logs what stays: a caller that has left never reads the error.</summary>
    private async Task<Error?> ClearCutOff(WorktreeRequest request, bool branchIsNew)
    {
        var left = await CutOffCheckout.Clear(request, branchIsNew).ConfigureAwait(false);
        if (left is not null && log is not null)
        {
            _leftBehind(log, left.Message, arg3: null);
        }

        return left;
    }
}
