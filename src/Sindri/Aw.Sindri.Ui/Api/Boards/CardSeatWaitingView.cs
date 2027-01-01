namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A message that waits for the card's agent.</summary>
internal sealed record CardSeatWaitingView(string RequestId = "", string Text = "", string Source = "", DateTimeOffset? At = null, string? Note = null);
