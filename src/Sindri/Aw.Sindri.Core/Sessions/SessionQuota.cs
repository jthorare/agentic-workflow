using Aw.Sindri.Core.Billing;

namespace Aw.Sindri.Core.Sessions;

/// <summary>What the daily cap says about a session.</summary>
/// <param name="State">Where the owner's answer stands.</param>
/// <param name="NeededMicroUsd">The most its refused request can cost.</param>
public sealed record SessionQuota(ExtraUsageState State, long NeededMicroUsd);
