using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Brings a pull request's head into the profile's checkout of its repository, so an agent with no network can read it.</summary>
public interface IPullCheckoutPort
{
    /// <summary>Reads the pull request and fetches its newest head.</summary>
    /// <param name="pull">The pull request's link.</param>
    /// <param name="cancellationToken">Cancels the reads and the fetch.</param>
    /// <returns>Where it is, or why it can't be read: no repository of the profile is this one's, or the fetch failed.</returns>
    public ValueTask<Result<PullCheckout>> Fetch(string pull, CancellationToken cancellationToken);
}
