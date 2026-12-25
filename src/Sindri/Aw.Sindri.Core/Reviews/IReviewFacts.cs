using Aw.Kernel;

namespace Aw.Sindri.Core.Reviews;

/// <summary>Context's stored PR records and the library's state, read for the current caller (PR review page spec §6.1). Reads stored data only; nothing calls GitHub.</summary>
public interface IReviewFacts
{
    /// <summary>Reads the open PR records and the sources' state.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The facts, or the error.</returns>
    public ValueTask<Result<ReviewFactsSnapshot>> Read(CancellationToken cancellationToken);

    /// <summary>Reads the open PR records and the GitHub source's state without reading design-doc claims or library counts.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The open PRs and GitHub freshness (with empty claims and empty library counts), or the error.</returns>
    public ValueTask<Result<ReviewFactsSnapshot>> ReadPulls(CancellationToken cancellationToken);

    /// <summary>Reads the open PR records alone: no source's state, so it builds no feed and looks up no sign-in.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The open PRs the current caller may read, without claims, or the error.</returns>
    public ValueTask<Result<IReadOnlyList<ReviewPull>>> OpenPulls(CancellationToken cancellationToken);
}
