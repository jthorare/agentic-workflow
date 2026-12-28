namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>A reply that waits for the card's agent, as the panel shows it.</summary>
/// <param name="ReplyId">The id it is taken back with.</param>
/// <param name="Line">Who sent it and how it starts.</param>
/// <param name="Note">Why it waits.</param>
internal sealed record CardReplyWaitingRow(string ReplyId, string Line, string Note);
