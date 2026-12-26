using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Brings a pull request's head into the profile's checkout of its repository, so an agent with no network can read it.</summary>
public interface IPullCheckoutPort
{
    /// <summary>Reads the pull request and fetches its newest head.</summary>
    /// <param name="pull">The pull request's link, or null for the one pull request of the run's card.</param>
    /// <param name="run">The run that asks.</param>
    /// <param name="cancellationToken">Cancels the reads and the fetch.</param>
    /// <returns>Where it is, or why it can't be read: no pull request named and the card has none or several, no repository of the profile is this one's, or the fetch failed.</returns>
    public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken);

    /// <summary>Reads the pull request and fetches nothing, for a test run.</summary>
    /// <param name="pull">The pull request's link, or null for the one pull request of the run's card.</param>
    /// <param name="run">The run that asks.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The pull request with no files and no diff; or why it can't be read, as <see cref="Fetch"/> says it.</returns>
    public ValueTask<Result<PullCheckout>> Look(string? pull, WorkflowRunId run, CancellationToken cancellationToken);
}
