using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Worktrees;

internal sealed partial class GitWorktrees
{
    private static readonly Action<ILogger, string, Exception?> _leftBehind = LoggerMessage.Define<string>(LogLevel.Warning, new EventId(1, "WorktreeLeftBehind"), "{Reason}");

    /// <summary>Runs the 'worktree add'. One that is cancelled part-way is cleared away first; the error says what could not be.</summary>
    private async Task<Result<GitRun>> Add(WorktreeRequest request, bool branchExists, CancellationToken cancellationToken)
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
            var run = await GitProcess.Run(request.RepoRoot, add, cancellationToken, budget: Timeout.InfiniteTimeSpan).ConfigureAwait(false);   // why: a checkout of a large repo takes long; it ends with the caller's cancellation
            await UnfinishedMark.Clear(request.RepoRoot, request.Path).ConfigureAwait(false);   // git ended by itself
            return run;
        }
        catch (OperationCanceledException)
        {
            if (await CutOffCheckout.Clear(request, branchIsNew: !branchExists).ConfigureAwait(false) is { } left)
            {
                if (log is not null)
                {
                    _leftBehind(log, left.Message, arg3: null);   // a caller that has left never reads the error
                }

                return left;
            }

            throw;
        }
    }
}
