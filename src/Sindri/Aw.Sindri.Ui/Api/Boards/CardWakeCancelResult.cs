namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A message taken back.</summary>
internal sealed record CardWakeCancelResult(string RequestId = "", string Outcome = "", string? Text = null);
