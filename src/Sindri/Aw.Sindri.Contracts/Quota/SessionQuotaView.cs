namespace Aw.Sindri.Contracts.Quota;

/// <summary>What the daily cap says about a session.</summary>
/// <param name="State">State: Asking, Unanswered, Paused, Fallback or Approved.</param>
/// <param name="NeededMicroUsd">NeededMicroUsd: the most the refused request can cost, in millionths of a dollar.</param>
public sealed record SessionQuotaView(string State, long NeededMicroUsd);
