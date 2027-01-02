namespace Aw.Sindri.Contracts.Boards;

/// <summary>A message that waits for the card's agent.</summary>
public sealed record CardSeatWaitingView(string RequestId = "", string Text = "", string Source = "", DateTimeOffset? At = null, string? Note = null);
