using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>The owner's answer for a launch at the daily cap (POST /sindri/quota/extra-usage-decision; the owner only).</summary>
/// <param name="LaunchId">The launch.</param>
/// <param name="Action">Pause, Fallback or Approve.</param>
/// <param name="MaxMicroUsd">With Approve, the most the one request may cost; null is what it needs.</param>
public sealed record DecideExtraUsageRequest(LaunchId LaunchId, ExtraUsageAction Action, long? MaxMicroUsd = null) : ICommand<ExtraUsageRow>;
