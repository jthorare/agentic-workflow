namespace Aw.Sindri.Ui.Api.Quota;

/// <summary>What the daily cap says about a session.</summary>
/// <param name="State">State: Asking, Unanswered, Paused, Fallback or Approved.</param>
/// <param name="NeededMicroUsd">NeededMicroUsd: the most the refused request can cost, in millionths of a dollar.</param>
internal sealed record SessionQuotaView(string State, long NeededMicroUsd);
