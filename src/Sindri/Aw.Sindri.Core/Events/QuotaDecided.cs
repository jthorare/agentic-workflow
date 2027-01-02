using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Events;

/// <summary>'quota.decision': the owner's answer for a launch at the daily cap.</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="Action">'Pause', 'Fallback' or 'Approve'.</param>
/// <param name="MaxMicroUsd">The most the approved request may cost, or null.</param>
public sealed record QuotaDecided(LaunchId LaunchId, string Action, long? MaxMicroUsd);
