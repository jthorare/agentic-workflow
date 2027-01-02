using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>'quota.alert': a launch waits at the daily cap.</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="NeededMicroUsd">The most the refused request can cost.</param>
/// <param name="ExpiresAt">When the owner's time to answer is over.</param>
public sealed record QuotaAlerted(LaunchId LaunchId, long NeededMicroUsd, DateTimeOffset ExpiresAt);
