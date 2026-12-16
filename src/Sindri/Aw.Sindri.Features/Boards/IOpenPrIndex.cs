using Aw.Kernel;

namespace Aw.Sindri.Features.Boards;

/// <summary>The open PRs of the synced repos, for the closed-PR sweep (D14).</summary>
internal interface IOpenPrIndex
{
    /// <summary>Reads the open PRs.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The open PRs and the synced repos; null when the GitHub source can't be trusted to say a PR closed (none, not usable, or no full read yet).</returns>
    public ValueTask<Result<OpenPrSnapshot?>> Read(CancellationToken cancellationToken);
}
