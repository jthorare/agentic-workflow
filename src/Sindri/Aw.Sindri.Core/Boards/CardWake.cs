using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>A message of a card's queue.</summary>
/// <param name="Card">The card.</param>
/// <param name="Request">The request id.</param>
/// <param name="Hash">What "the same request" compares.</param>
/// <param name="Payload">What to send.</param>
/// <param name="State">Where it stands.</param>
public sealed record CardWake(BoardCardId Card, string Request, string Hash, string Payload, CardWakeState State);
