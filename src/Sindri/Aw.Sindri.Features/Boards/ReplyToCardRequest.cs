using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Sends one reply from a card (POST /sindri/boards/cards/{card}/reply, 'sindri board card reply'): request class.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Reply">A new lower-case UUID; repeating it never sends twice.</param>
/// <param name="Text">The reply.</param>
/// <param name="ExpectedVersion">The card version the sender saw.</param>
/// <param name="ExpectedTarget">The target token the sender saw.</param>
/// <param name="Accepts">Outcomes the caller knows beside the old ones; 'queued' lets the reply wait in the card's queue.</param>
public sealed record ReplyToCardRequest(string Card, string Reply, string Text, long ExpectedVersion, string ExpectedTarget, IReadOnlyList<string>? Accepts = null) : ICommand<ReplyToCardResponse>;
