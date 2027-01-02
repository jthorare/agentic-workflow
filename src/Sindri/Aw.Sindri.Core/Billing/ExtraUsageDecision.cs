using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Billing;

/// <summary>The owner's answer for one launch.</summary>
/// <param name="Launch">The launch.</param>
/// <param name="Action">The answer.</param>
/// <param name="MaxMicroUsd">With <see cref="ExtraUsageAction.Approve"/>, the most the one request may cost; null is what it needs.</param>
public sealed record ExtraUsageDecision(LaunchId Launch, ExtraUsageAction Action, long? MaxMicroUsd = null);
