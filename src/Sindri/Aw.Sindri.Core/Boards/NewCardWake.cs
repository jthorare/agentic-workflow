using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Boards;

/// <summary>A message to keep for a card.</summary>
/// <param name="Card">The card.</param>
/// <param name="Request">The request id.</param>
/// <param name="Hash">What "the same request" compares.</param>
/// <param name="Payload">What to send, redacted.</param>
/// <param name="EventKey">One message per card and key, or null.</param>
public sealed record NewCardWake(BoardCardId Card, string Request, string Hash, string Payload, string? EventKey = null);
