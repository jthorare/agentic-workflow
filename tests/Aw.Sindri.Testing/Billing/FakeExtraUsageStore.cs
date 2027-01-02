using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Testing.Billing;

/// <summary>The asks in memory.</summary>
public sealed class FakeExtraUsageStore : IExtraUsageStore
{
    private readonly Dictionary<LaunchId, ExtraUsageAsk> _asks = [];

    /// <inheritdoc/>
    public Task<Result<ExtraUsageAsk>> RefusedAsync(LaunchId launch, long neededMicroUsd, DateTimeOffset now, CancellationToken cancellationToken)
    {
        _asks[launch] = _asks.TryGetValue(launch, out var held) ? held.Refused(neededMicroUsd, now) : ExtraUsageAsk.New(launch, neededMicroUsd, now);
        return Task.FromResult<Result<ExtraUsageAsk>>(_asks[launch].At(now));
    }

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<ExtraUsageAsk>>> ListAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult(Results.Success<IReadOnlyList<ExtraUsageAsk>>([.. _asks.Values.Where(a => a.IsOf(now)).OrderBy(static a => a.AskedAt).Select(a => a.At(now))]));

    /// <inheritdoc/>
    public Task<Result<ExtraUsageAsk>> DecideAsync(ExtraUsageDecision decision, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (!_asks.TryGetValue(decision.Launch, out var held) || !held.IsOf(now))
        {
            return Task.FromResult<Result<ExtraUsageAsk>>(SindriErrors.ExtraUsageUnknown.With(decision.Launch.Value));
        }

        var decided = held.Decide(decision);
        if (decided.IsSuccess)
        {
            _asks[decision.Launch] = decided.Value;
        }

        return Task.FromResult(decided);
    }
}
