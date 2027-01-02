using Aw.Kernel;
using Aw.Scrub;
using Aw.Sindri.Core.Checks;

namespace Aw.Sindri.Host.Scrub;

/// <summary><see cref="IPushScan"/> over Aw.Scrub: the scan 'sindri scrub --pushed' runs, called in process.</summary>
/// <param name="scrub">The scan.</param>
internal sealed class ScrubPushScan(ScrubEngine scrub) : IPushScan
{
    public ValueTask<Result<Unit>> Outgoing(string checkout, string sha, string? remoteSha, CancellationToken cancellationToken) =>
        scrub.ScanPush(checkout, sha, remoteSha, cancellationToken);
}
