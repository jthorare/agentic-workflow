namespace Aw.Sindri.Core.Workshop.Learn;

/// <summary>Verifies routes against the ready server of a checkout.</summary>
public interface IWorkshopRouteProber
{
    /// <summary>Checks discovered paths and replaces the previous run's observations.</summary>
    /// <param name="worktree">The checkout.</param>
    /// <param name="origin">The loopback origin of the open server.</param>
    /// <param name="directory">Its folder relative to the checkout, or null for the root.</param>
    /// <param name="cancellationToken">Stops probing when the run ends.</param>
    /// <returns>When the pass ends.</returns>
    public Task Probe(string worktree, Uri origin, string? directory, CancellationToken cancellationToken);

    /// <summary>Compares the last observations with the files on disk. Sends no requests.</summary>
    /// <param name="worktree">The checkout.</param>
    /// <returns>Its routes with their current state.</returns>
    public IReadOnlyList<LearnedRouteFact> Read(string worktree);
}
