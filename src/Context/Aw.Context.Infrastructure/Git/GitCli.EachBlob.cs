using Aw.Kernel;

namespace Aw.Context.Infrastructure.Git;

internal sealed partial class GitCli
{
    /// <summary>Hands over the start of many blobs' texts from one 'git cat-file --batch' process, one at a time in the order asked: the next blob is read only after <paramref name="take"/> returns.</summary>
    /// <param name="repo">The repo's checkout.</param>
    /// <param name="blobIds">Full blob shas, as 'ls-tree' gives them.</param>
    /// <param name="maxChars">The most characters of a blob to hand over.</param>
    /// <param name="take">Gets each blob's place in <paramref name="blobIds"/> and its text, null when the repo has no such blob. Never called after this call has ended.</param>
    /// <param name="cancellationToken">Cancels the call; the blobs already handed over stay so.</param>
    /// <returns>Success when every blob was handed over, or SND-CONTEXT-010; blobs may have been handed over before a failure.</returns>
    public async ValueTask<Result<Unit>> EachBlob(string repo, IReadOnlyList<string> blobIds, int maxChars, Action<int, string?> take, CancellationToken cancellationToken)
    {
        if (blobIds.Count == 0)
        {
            return Unit.Value;
        }

        var handover = new BlobHandover(blobIds.Count, maxChars, take);
        var start = CleanGit(["-C", repo, "-c", "core.quotepath=off", "cat-file", "--batch"]);
        start.RedirectStandardInput = true;
        try
        {
            var run = await Execute(start, "cat-file", handover.Read, cancellationToken, async (stdin, token) =>
            {
                foreach (var id in blobIds)
                {
                    await stdin.WriteAsync((id + "\n").AsMemory(), token).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
            return run.IsError ? run.Error : run.Value is { Exit: 0, Stdout: true } ? Unit.Value : Failed("cat-file", run.Value.Exit);
        }
        finally
        {
            handover.End();
        }
    }
}
