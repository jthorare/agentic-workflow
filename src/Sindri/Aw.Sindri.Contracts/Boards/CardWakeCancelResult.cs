namespace Aw.Sindri.Contracts.Boards;

/// <summary>A message taken back.</summary>
public sealed record CardWakeCancelResult(string RequestId = "", string Outcome = "", string? Text = null);
