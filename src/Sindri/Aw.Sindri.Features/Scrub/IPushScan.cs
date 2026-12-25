using Aw.Kernel;

namespace Aw.Sindri.Features.Scrub;

/// <summary>The secret scan of one push that Sindri makes itself (issue 6266): the same scan 'sindri scrub --pushed' runs from a Step's pre-push hook, called in process because Sindri's own push runs no git hook.</summary>
internal interface IPushScan
{
    /// <summary>Scans the commits a push of <paramref name="sha"/> would send.</summary>
    /// <param name="checkout">A folder of the repository.</param>
    /// <param name="sha">The commit being pushed.</param>
    /// <param name="remoteSha">What the remote branch points at now, or null for a new branch.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>Success when no commit holds a likely secret; SND-SCRUB-007 with the places when one does; SND-SCRUB-008 when a commit can't be listed or read, which is never a pass.</returns>
    public ValueTask<Result<Unit>> Outgoing(string checkout, string sha, string? remoteSha, CancellationToken cancellationToken);
}
