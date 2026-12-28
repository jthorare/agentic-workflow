namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>What POST /sindri/mate/messages answers.</summary>
/// <param name="Id">The sender's id.</param>
/// <param name="Outcome">'delivered', 'sent' (typed, and not read back) or 'uncertain' (it may have arrived; it is never typed again).</param>
internal sealed record MateMessageResult(string Id, string Outcome);
