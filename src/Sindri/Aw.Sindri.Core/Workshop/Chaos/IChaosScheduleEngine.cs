using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Port for the deterministic bounded-queue chaos schedule engine.</summary>
public interface IChaosScheduleEngine
{
    /// <summary>Number of requests currently parked on barriers.</summary>
    public int HeldCount { get; }

    /// <summary>Adds a chaos rule after enforcing D5 trust rules against <paramref name="tier"/>.</summary>
    /// <param name="rule">Rule to register.</param>
    /// <param name="tier">Trust tier of the active target origin.</param>
    /// <returns>The registered rule, or an error if refused or invalid.</returns>
    public Result<ChaosRule> AddRule(ChaosRule rule, UrlTrustTier tier);

    /// <summary>Removes an active rule by id.</summary>
    /// <param name="id">Rule identifier.</param>
    /// <returns>True if a rule was removed.</returns>
    public bool RemoveRule(ChaosRuleId id);

    /// <summary>Clears all active rules.</summary>
    public void ClearRules();

    /// <summary>Lists all active rules in deterministic registration order.</summary>
    /// <returns>Read-only snapshot of active rules.</returns>
    public IReadOnlyList<ChaosRule> ListRules();

    /// <summary>Releases all requests waiting on <paramref name="barrierId"/> in FIFO order.</summary>
    /// <param name="barrierId">Barrier identifier to release.</param>
    /// <returns>Number of held requests released.</returns>
    public int Release(ChaosBarrierId barrierId);

    /// <summary>Releases every held request across all barriers in FIFO order.</summary>
    /// <returns>Total number of held requests released.</returns>
    public int ReleaseAll();

    /// <summary>Evaluates an intercepted request against active rules, honoring delays, barriers, D5 trust, and cancellation.</summary>
    /// <param name="request">Intercepted request.</param>
    /// <param name="cancellationToken">Cancellation token for clean waiter teardown.</param>
    /// <returns>The deterministic chaos outcome.</returns>
    public ValueTask<ChaosOutcome> EvaluateAsync(ChaosRequest request, CancellationToken cancellationToken);
}
