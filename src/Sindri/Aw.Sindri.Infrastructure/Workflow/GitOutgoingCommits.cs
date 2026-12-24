using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Checks;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary><see cref="IOutgoingCommits"/> through 'git rev-list --parents'. Replace refs are off: a push sends the real commit, not what refs/replace shows in its place.</summary>
internal sealed class GitOutgoingCommits : IOutgoingCommits
{
    public async ValueTask<Result<IReadOnlyList<OutgoingCommit>>> NotOnRemote(string repo, string sha, string? remoteSha, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(sha);
        string[] known = remoteSha is not null && await Has(repo, remoteSha, cancellationToken).ConfigureAwait(false) ? ["^" + remoteSha] : [];
        var run = await GitProcess.Run(repo, ["--no-replace-objects", "rev-list", "--parents", "--not", "--remotes", "--not", "--end-of-options", sha, .. known, "--"], cancellationToken).ConfigureAwait(false);
        if (run.Exit != 0)
        {
            return SindriErrors.ScrubPushUnreadable.With($"git rev-list {sha} failed in {Path.GetFullPath(repo)}: {run.Error.Trim()}");
        }

        IReadOnlyList<OutgoingCommit> commits = [.. run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Split(' ')).Select(static ids => new OutgoingCommit(ids[0], ids[1..]))];
        return Results.Success(commits);
    }

    // why: git names the remote's commit even when it was never fetched, and rev-list fails on an id it doesn't know. Left out, more commits are scanned.
    private static async ValueTask<bool> Has(string repo, string sha, CancellationToken cancellationToken) =>
        (await GitProcess.Run(repo, ["--no-replace-objects", "cat-file", "-e", "--end-of-options", sha + "^{commit}"], cancellationToken).ConfigureAwait(false)).Exit == 0;
}
