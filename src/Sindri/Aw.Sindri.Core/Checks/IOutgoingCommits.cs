using Aw.Kernel;

namespace Aw.Sindri.Core.Checks;

/// <summary>Lists the commits a push would send, for the secret scan of 'sindri scrub --pushed' (issue 5377).</summary>
public interface IOutgoingCommits
{
    /// <summary>The commits reachable from <paramref name="sha"/> that no remote-tracking branch of <paramref name="remote"/> holds and <paramref name="remoteSha"/> does not reach.</summary>
    /// <param name="repo">A folder of the repository.</param>
    /// <param name="sha">The commit being pushed, a full hex id.</param>
    /// <param name="remoteSha">What the remote branch points at now, a full hex id, or null for a new branch. One this repository does not have is left out, so more commits are listed, never fewer.</param>
    /// <param name="remote">The remote the push goes to, by its name in the repository; null counts the branches of every remote. With a name, a commit that only another remote has is listed too.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The commits, empty when the remote has them all; SND-SCRUB-008 when the list can't be read.</returns>
    public ValueTask<Result<IReadOnlyList<OutgoingCommit>>> NotOnRemote(string repo, string sha, string? remoteSha, string? remote, CancellationToken cancellationToken);

    /// <summary>The message of a commit, as a push sends it.</summary>
    /// <param name="repo">A folder of the repository.</param>
    /// <param name="sha">The commit, a full hex id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The message; SND-SCRUB-008 when it can't be read.</returns>
    public ValueTask<Result<string>> Message(string repo, string sha, CancellationToken cancellationToken);
}
