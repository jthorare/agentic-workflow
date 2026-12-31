using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Ledger;

/// <summary>Only the fields needed to write a terminal delivery to the ledger.</summary>
public sealed record DeliveredReply(BoardCardId Card, string Request, string Actor, string? Launch, string Payload);
