namespace Aw.Sindri.Core.Home;

/// <summary>What one decision source gave in one pass (issue 5250).</summary>
/// <param name="Read">How the read went.</param>
/// <param name="Sightings">The decisions the source shows now; empty for a failed read.</param>
public sealed record HomeSourceResult(HomeSourceRead Read, IReadOnlyList<HomeSighting> Sightings)
{
    /// <summary>A read that failed: the source's decisions stay as they were.</summary>
    /// <param name="name">The source's name.</param>
    /// <param name="reason">Why, in one line.</param>
    /// <returns>The result, with no sightings.</returns>
    public static HomeSourceResult Failed(string name, string reason) => new(new HomeSourceRead(name, Ok: false, reason), []);

    /// <summary>The source is not set up on this box: nothing to read and nothing failed. Its decisions stay as they were.</summary>
    /// <param name="name">The source's name.</param>
    /// <param name="reason">What is missing, in one line.</param>
    /// <returns>The result, with no sightings.</returns>
    public static HomeSourceResult NotSetUp(string name, string reason) => new(new HomeSourceRead(name, Ok: false, reason) { NotSetUp = true }, []);

    /// <summary>A good read.</summary>
    /// <param name="name">The source's name.</param>
    /// <param name="sightings">The decisions it shows now.</param>
    /// <returns>The result.</returns>
    public static HomeSourceResult Good(string name, IReadOnlyList<HomeSighting> sightings) => new(new HomeSourceRead(name, Ok: true), sightings);
}
