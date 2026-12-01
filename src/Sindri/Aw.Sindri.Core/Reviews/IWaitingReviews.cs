namespace Aw.Sindri.Core.Reviews;

/// <summary>The PRs in the Reviews list's Waiting on you group, for a reader outside the Reviews slices (the 'home-reviews' collector, home spec §3.3).</summary>
public interface IWaitingReviews
{
    /// <summary>Reads the Waiting on you rows, so the login rule stays in the Reviews list.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rows with a waiting reason, or null when the list is unavailable: it could not be read, there is no usable GitHub connection or no login.</returns>
    public ValueTask<IReadOnlyList<ReviewRow>?> Read(CancellationToken cancellationToken);
}
