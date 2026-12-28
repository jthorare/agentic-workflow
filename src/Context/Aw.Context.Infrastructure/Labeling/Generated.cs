using Aw.Context.Core.Extract;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Labeling;

/// <summary>What the generate step produced.</summary>
/// <param name="Named">The clusters the model named, each with its candidate labels, best first.</param>
/// <param name="Complete">False when a call failed, or the token cap was reached, after some had been answered.</param>
/// <param name="Unavailable">Why no model answered at all, with the fix; null when one did.</param>
/// <param name="Spent">The tokens the calls cost.</param>
internal sealed record Generated(IReadOnlyList<(FileCluster Cluster, List<string> Labels)> Named, bool Complete, string? Unavailable, int Spent)
{
    /// <summary>True when the pass stopped at its token cap; what it named still goes to the pick.</summary>
    internal bool Capped { get; init; }

    /// <summary>SND-CONTEXT-042 when the cap was reached before any cluster was named: the pass's error, unless an earlier pass left names in it.</summary>
    internal Error? CapError { get; init; }
}
