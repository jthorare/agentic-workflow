using System.Globalization;
using System.Text.Json.Serialization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>
/// Coordinates 2 to 3 scaled branch worlds with click-to-switch Master Driver, ranked semantic target replay,
/// safe missing-target pause state, and live <see cref="WorldDivergence"/> comparison across worlds.
/// </summary>
public sealed class MultiverseSession
{
    /// <summary>Minimum participating branch worlds.</summary>
    public const int MinWorlds = 2;

    /// <summary>Maximum participating branch worlds.</summary>
    public const int MaxWorlds = 3;

    /// <summary>Default desktop logical width preserved by zoom scaling.</summary>
    public const double DefaultLogicalWidth = 1200.0;

    private const double MinLogicalWidth = 1024.0;
    private const double MaxLogicalWidth = 1440.0;
    private const double MinPageZoom = 0.25;
    private const double MaxPageZoom = 1.0;

    private readonly List<MultiverseWorld> _worlds;
    private readonly double _logicalWidth;
    private int _masterIndex;

    private MultiverseSession(List<MultiverseWorld> worlds, double logicalWidth)
    {
        _worlds = worlds;
        _logicalWidth = logicalWidth;
        PauseState = MultiversePauseState.None;
        Divergences = ComputeDivergences();
    }

    /// <summary>Gets the current Master Driver world identifier.</summary>
    // why: ARCH-ID-002 (TypedIdGuard) requires [JsonRequired] on every non-nullable public typed-id property whose class has no public constructor.
    [JsonRequired]
    public MultiverseWorldId MasterWorldId => _worlds[_masterIndex].Id;

    /// <summary>Gets the current Master Driver world.</summary>
    public MultiverseWorld MasterWorld => _worlds[_masterIndex];

    /// <summary>Gets whether replay is currently paused for a missing target.</summary>
    public MultiversePauseState PauseState { get; private set; }

    /// <summary>Gets the participating 2–3 branch worlds in slot order.</summary>
    public IReadOnlyList<MultiverseWorld> Worlds => _worlds;

    /// <summary>Gets the latest divergence summaries comparing each non-master world against the Master Driver.</summary>
    public IReadOnlyList<WorldDivergence> Divergences { get; private set; }

    /// <summary>Creates a validated 2–3 branch Multiverse session.</summary>
    /// <param name="specs">2 or 3 branch world specifications.</param>
    /// <param name="logicalWidth">Desktop logical width in points (clamped to [1024, 1440]).</param>
    /// <returns>The created session, or an expected error.</returns>
    public static Result<MultiverseSession> Create(
        IReadOnlyList<MultiverseWorldSpec> specs,
        double logicalWidth = DefaultLogicalWidth)
    {
        ArgumentNullException.ThrowIfNull(specs);
        if (specs.Count is < MinWorlds or > MaxWorlds)
        {
            return MultiverseErrors.InvalidWorldCount.With(
                string.Create(CultureInfo.InvariantCulture, $"Multiverse requires {MinWorlds} to {MaxWorlds} branch worlds; received {specs.Count}."));
        }

        var safeLogical = double.IsFinite(logicalWidth) ? logicalWidth : DefaultLogicalWidth;
        var clampedLogical = Math.Clamp(safeLogical, MinLogicalWidth, MaxLogicalWidth);
        List<MultiverseWorld> worlds = [];
        HashSet<MultiverseWorldId> seen = [];

        foreach (var spec in specs)
        {
            var specError = ValidateWorldSpec(spec, seen);
            if (specError is not null)
            {
                return specError;
            }

            var label = string.IsNullOrWhiteSpace(spec.Label) ? spec.Branch.Trim() : spec.Label.Trim();
            worlds.Add(new MultiverseWorld(spec.Id, spec.Branch.Trim(), label, spec.Url, 0.5, WorldTelemetrySnapshot.Empty));
        }

        return new MultiverseSession(worlds, clampedLogical);
    }

    /// <summary>Computes desktop-preserving page zoom so each pane avoids collapsing to a mobile viewport.</summary>
    /// <param name="totalWidth">Total available horizontal width in points.</param>
    /// <returns>Zoom factor applied to every participating world.</returns>
    public double ConfigureViewport(double totalWidth)
    {
        var zoom = double.IsFinite(totalWidth) && totalWidth > 0.0
            ? Math.Round(
                Math.Clamp(
                    Math.Max(240.0, (totalWidth - ((_worlds.Count - 1) * 8.0)) / _worlds.Count) / _logicalWidth,
                    MinPageZoom,
                    MaxPageZoom),
                2,
                MidpointRounding.AwayFromZero)
            : 0.5;
        for (var i = 0; i < _worlds.Count; i++)
        {
            _worlds[i] = _worlds[i] with { PageZoom = zoom };
        }

        return zoom;
    }

    /// <summary>Click-to-switch Master Driver to another participating world and recompute divergences immediately.</summary>
    /// <param name="worldId">World identifier to promote to Master Driver.</param>
    /// <returns>The promoted Master world, or an error if unknown.</returns>
    public Result<MultiverseWorld> SwitchMaster(MultiverseWorldId worldId)
    {
        var index = _worlds.FindIndex(w => w.Id == worldId);
        if (index < 0)
        {
            return MultiverseErrors.UnknownWorld.With($"World '{worldId.Value}' is not in this Multiverse session.");
        }

        _masterIndex = index;
        Divergences = ComputeDivergences();
        return _worlds[index];
    }

    /// <summary>Clears a safe missing-target pause state so replay can resume.</summary>
    public void Resume()
    {
        PauseState = MultiversePauseState.None;
        for (var i = 0; i < _worlds.Count; i++)
        {
            if (_worlds[i].MissingAnchor is not null)
            {
                _worlds[i] = _worlds[i] with { MissingAnchor = null };
            }
        }
    }

    /// <summary>Updates one world's observed telemetry and recomputes divergences against the Master Driver.</summary>
    /// <param name="worldId">World identifier.</param>
    /// <param name="telemetry">New telemetry snapshot.</param>
    /// <returns>Updated divergences, or an error if unknown.</returns>
    public Result<IReadOnlyList<WorldDivergence>> RecordTelemetry(MultiverseWorldId worldId, WorldTelemetrySnapshot telemetry)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        var index = _worlds.FindIndex(w => w.Id == worldId);
        if (index < 0)
        {
            return MultiverseErrors.UnknownWorld.With($"World '{worldId.Value}' is not in this Multiverse session.");
        }

        _worlds[index] = _worlds[index] with { Telemetry = telemetry };
        Divergences = ComputeDivergences();
        return Results.Success(Divergences);
    }

    /// <summary>
    /// Resolves <paramref name="action"/> semantically across every world before dispatching. If any world misses the
    /// target, transitions into safe <see cref="MultiversePauseState"/> without dispatching blind clicks.
    /// </summary>
    /// <param name="action">Semantic action to replay.</param>
    /// <param name="driver">Port used to inspect candidates and execute replay per world.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Replay outcome or an expected error.</returns>
    public async ValueTask<Result<MultiverseReplayOutcome>> ReplayAsync(
        MultiverseAction action,
        IMultiverseWorldDriver driver,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(driver);

        if (PauseState.IsPaused)
        {
            return MultiverseErrors.SessionPaused.With(PauseState.Reason);
        }

        if (action.Target.IsEmpty)
        {
            return MultiverseErrors.EmptyTarget.With("Cannot replay an empty semantic target.");
        }

        var matches = await ResolveAcrossWorldsAsync(action.Target, driver, cancellationToken).ConfigureAwait(false);
        var firstMissing = FindMissingWorld(matches);
        if (firstMissing is not null)
        {
            return PauseForMissing(firstMissing, action.Target.RankedLabel(), matches);
        }

        await DispatchMatchedAsync(action, driver, matches, cancellationToken).ConfigureAwait(false);
        Divergences = ComputeDivergences();
        return new MultiverseReplayOutcome(Dispatched: true, PausedForMissingTarget: false, PauseState, matches, Divergences);
    }

    private async ValueTask<Dictionary<MultiverseWorldId, SemanticMatchResult>> ResolveAcrossWorldsAsync(
        SemanticTarget target,
        IMultiverseWorldDriver driver,
        CancellationToken cancellationToken)
    {
        Dictionary<MultiverseWorldId, SemanticMatchResult> matches = [];
        foreach (var world in _worlds)
        {
            var candidates = await driver.InspectCandidatesAsync(world, cancellationToken).ConfigureAwait(false);
            matches[world.Id] = SemanticTargetMatcher.Match(target, candidates);
        }

        return matches;
    }

    private MultiverseWorld? FindMissingWorld(Dictionary<MultiverseWorldId, SemanticMatchResult> matches) =>
        _worlds.FirstOrDefault(w => !matches[w.Id].Matched);

    private MultiverseReplayOutcome PauseForMissing(
        MultiverseWorld missingWorld,
        string anchorLabel,
        Dictionary<MultiverseWorldId, SemanticMatchResult> matches)
    {
        var idx = _worlds.FindIndex(w => w.Id == missingWorld.Id);
        _worlds[idx] = _worlds[idx] with { MissingAnchor = anchorLabel };
        PauseState = MultiversePauseState.MissingTarget(missingWorld.Id, missingWorld.Branch, anchorLabel);
        return new MultiverseReplayOutcome(Dispatched: false, PausedForMissingTarget: true, PauseState, matches, Divergences);
    }

    private async ValueTask DispatchMatchedAsync(
        MultiverseAction action,
        IMultiverseWorldDriver driver,
        Dictionary<MultiverseWorldId, SemanticMatchResult> matches,
        CancellationToken cancellationToken)
    {
        for (var i = 0; i < _worlds.Count; i++)
        {
            var world = _worlds[i];
            var candidate = matches[world.Id].Candidate!; // why: FindMissingWorld verified every world matched with a non-null Candidate.
            var telemetry = await driver.ReplayActionAsync(world, action, candidate, cancellationToken).ConfigureAwait(false);
            _worlds[i] = world with { Telemetry = telemetry, MissingAnchor = null };
        }
    }

    private List<WorldDivergence> ComputeDivergences()
    {
        var master = MasterWorld;
        List<WorldDivergence> list = [];
        foreach (var world in _worlds)
        {
            if (world.Id != master.Id)
            {
                list.Add(WorldDivergenceComparer.Compare(master, world));
            }
        }

        return list;
    }

    private static Error? ValidateWorldSpec(MultiverseWorldSpec spec, HashSet<MultiverseWorldId> seen)
    {
        if (!spec.Id.IsInitialized())
        {
            return MultiverseErrors.InvalidWorldCount.With("Each Multiverse world requires an initialized id.");
        }

        if (!seen.Add(spec.Id))
        {
            return MultiverseErrors.DuplicateWorld.With($"World '{spec.Id.Value}' was listed more than once.");
        }

        if (string.IsNullOrWhiteSpace(spec.Branch))
        {
            return MultiverseErrors.InvalidWorldCount.With($"World '{spec.Id.Value}' requires a non-empty branch name.");
        }

        if (spec.Url is not { IsAbsoluteUri: true }
            || (!string.Equals(spec.Url.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(spec.Url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return MultiverseErrors.InvalidWorldCount.With($"World '{spec.Id.Value}' requires an absolute http:// or https:// URL.");
        }

        return null;
    }
}
