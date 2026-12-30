using Aw.Kernel;
using Aw.Sindri.Core.Workshop.Chaos;
using Aw.Sindri.Core.Workshop.Multiverse;

namespace Aw.Sindri.Infrastructure.Workshop.Multiverse;

/// <summary>
/// Infrastructure coordinator pairing a 2–3 branch <see cref="MultiverseSession"/> with a shared D4
/// <see cref="IChaosScheduleEngine"/> so event-order rules and barrier releases align identically across all worlds.
/// </summary>
#pragma warning disable MA0182 // why: instantiated per MultiverseSession outside DI (MultiverseSession uses a factory); covered by tests via InternalsVisibleTo
internal sealed class MultiverseReplayCoordinator(
    MultiverseSession session,
    IMultiverseWorldDriver driver,
    IChaosScheduleEngine sharedChaos)
{
    private readonly IMultiverseWorldDriver _driver = driver ?? throw new ArgumentNullException(nameof(driver));
    private readonly IChaosScheduleEngine _sharedChaos = sharedChaos ?? throw new ArgumentNullException(nameof(sharedChaos));

    /// <summary>Gets the underlying 2–3 branch session.</summary>
    internal MultiverseSession Session { get; } = session ?? throw new ArgumentNullException(nameof(session));

    /// <summary>Installs a shared chaos rule on the coordinator's D4 schedule (enforcing D5 trust tier).</summary>
    /// <param name="rule">Rule to install across all participating worlds.</param>
    /// <param name="tier">Trust tier of the participating branch worlds.</param>
    /// <returns>The installed rule, or a refusal error.</returns>
    internal Result<ChaosRule> AddSharedRule(ChaosRule rule, UrlTrustTier tier) =>
        _sharedChaos.AddRule(rule, tier);

    /// <summary>Releases all branch worlds waiting on <paramref name="barrierId"/> in deterministic FIFO order.</summary>
    /// <param name="barrierId">Barrier identifier.</param>
    /// <returns>Number of released waiters.</returns>
    internal int ReleaseBarrier(ChaosBarrierId barrierId) => _sharedChaos.Release(barrierId);

    /// <summary>Replays <paramref name="action"/> across all worlds through the ranked semantic matcher.</summary>
    /// <param name="action">Semantic action to dispatch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Replay outcome including divergences or safe missing-target pause state.</returns>
    internal ValueTask<Result<MultiverseReplayOutcome>> ReplayAsync(
        MultiverseAction action,
        CancellationToken cancellationToken) =>
        Session.ReplayAsync(action, _driver, cancellationToken);

    /// <summary>Evaluates a shared chaos request for a specific world under the shared D4 schedule.</summary>
    /// <param name="worldId">World identifier.</param>
    /// <param name="method">HTTP/transport method.</param>
    /// <param name="path">Single-leading-slash relative request path (origin overrides are refused).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The chaos outcome, or an error if the world id is unknown or the path attempts an origin override.</returns>
    internal async ValueTask<Result<ChaosOutcome>> EvaluateWorldRequestAsync(
        MultiverseWorldId worldId,
        string method,
        string path,
        CancellationToken cancellationToken)
    {
        var world = Session.Worlds.FirstOrDefault(w => w.Id == worldId);
        if (world is null)
        {
            return MultiverseErrors.UnknownWorld.With($"World '{worldId.Value}' is not in this Multiverse session.");
        }

        if (!IsSafeRelativePath(path))
        {
            return ChaosErrors.TrustRefused.With("Request path must be a single-leading-slash relative path; origin overrides are refused.");
        }

        var outcome = await _sharedChaos.EvaluateAsync(new ChaosRequest(method, path, world.Url), cancellationToken).ConfigureAwait(false);
        return outcome;
    }

    private static bool IsSafeRelativePath(string? path)
    {
        if (string.IsNullOrEmpty(path) || path[0] != '/')
        {
            return false;
        }

        if (path.Length > 1 && (path[1] == '/' || path[1] == '\\'))
        {
            return false;
        }

        return !path.Any(static c => c is '\\' or <= ' ' or '\x7f');
    }
}
#pragma warning restore MA0182
