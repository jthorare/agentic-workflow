namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Port driving candidate inspection and semantic action replay inside one Multiverse branch world.</summary>
public interface IMultiverseWorldDriver
{
    /// <summary>Inspects visible DOM candidates available in <paramref name="world"/>.</summary>
    /// <param name="world">Target branch world.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Observed DOM element candidates.</returns>
    public ValueTask<IReadOnlyList<DomElementCandidate>> InspectCandidatesAsync(
        MultiverseWorld world,
        CancellationToken cancellationToken);

    /// <summary>Executes <paramref name="action"/> against the semantically resolved <paramref name="matched"/> element.</summary>
    /// <param name="world">Target branch world.</param>
    /// <param name="action">Semantic action to replay.</param>
    /// <param name="matched">Resolved DOM candidate returned by <see cref="SemanticTargetMatcher"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated telemetry snapshot observed after replay.</returns>
    public ValueTask<WorldTelemetrySnapshot> ReplayActionAsync(
        MultiverseWorld world,
        MultiverseAction action,
        DomElementCandidate matched,
        CancellationToken cancellationToken);
}
