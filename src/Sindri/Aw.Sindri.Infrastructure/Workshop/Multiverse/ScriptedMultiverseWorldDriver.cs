using Aw.Sindri.Core.Workshop.Multiverse;

namespace Aw.Sindri.Infrastructure.Workshop.Multiverse;

/// <summary>
/// Deterministic in-memory <see cref="IMultiverseWorldDriver"/> adapter that serves registered per-world DOM
/// candidates and telemetry responses without requiring a native webview process.
/// </summary>
internal sealed class ScriptedMultiverseWorldDriver : IMultiverseWorldDriver
{
    private readonly Dictionary<MultiverseWorldId, IReadOnlyList<DomElementCandidate>> _candidates = [];
    private readonly Dictionary<MultiverseWorldId, Func<MultiverseAction, DomElementCandidate, WorldTelemetrySnapshot>> _handlers = [];
    private readonly List<(MultiverseWorldId WorldId, string ElementKey, string Kind)> _dispatched = [];

    /// <summary>Gets every action actually dispatched to a world (never populated when paused for missing target).</summary>
    internal IReadOnlyList<(MultiverseWorldId WorldId, string ElementKey, string Kind)> Dispatched => _dispatched;

    /// <summary>Registers the visible/hidden DOM candidates exposed by <paramref name="worldId"/>.</summary>
    /// <param name="worldId">World identifier.</param>
    /// <param name="candidates">DOM candidates.</param>
    internal void SetCandidates(MultiverseWorldId worldId, IReadOnlyList<DomElementCandidate> candidates) =>
        _candidates[worldId] = candidates;

    /// <summary>Registers the telemetry handler invoked when <paramref name="worldId"/> executes a replayed action.</summary>
    /// <param name="worldId">World identifier.</param>
    /// <param name="handler">Telemetry callback.</param>
    internal void SetReplayHandler(
        MultiverseWorldId worldId,
        Func<MultiverseAction, DomElementCandidate, WorldTelemetrySnapshot> handler) =>
        _handlers[worldId] = handler;

    /// <inheritdoc />
    public ValueTask<IReadOnlyList<DomElementCandidate>> InspectCandidatesAsync(
        MultiverseWorld world,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var list = _candidates.TryGetValue(world.Id, out var found) ? found : [];
        return ValueTask.FromResult(list);
    }

    /// <inheritdoc />
    public ValueTask<WorldTelemetrySnapshot> ReplayActionAsync(
        MultiverseWorld world,
        MultiverseAction action,
        DomElementCandidate matched,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _dispatched.Add((world.Id, matched.ElementKey, action.Kind));
        var telemetry = _handlers.TryGetValue(world.Id, out var handler)
            ? handler(action, matched)
            : world.Telemetry;
        return ValueTask.FromResult(telemetry);
    }
}
