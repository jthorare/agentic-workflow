using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What <see cref="IBoardWritePort.LinkCard"/> wrote.</summary>
/// <param name="CardId">The card id.</param>
/// <param name="Version">The card version after the link.</param>
/// <param name="PrimaryPr">The card's primary PR after the link, or null.</param>
/// <param name="Changed">True when the link changed the card.</param>
public sealed record BoardCardLinkedResult(BoardCardId CardId, long Version, string? PrimaryPr, bool Changed);
