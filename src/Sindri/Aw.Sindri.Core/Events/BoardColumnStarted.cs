using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A column's first skill went to the card's agent, or waits for it.</summary>
/// <param name="Card">The card.</param>
/// <param name="Entry">The stay in the column.</param>
/// <param name="Skills">The column's skills as they were then.</param>
/// <param name="Request">The queue id of the line.</param>
public sealed record BoardColumnStarted(BoardCardId Card, long Entry, IReadOnlyList<BoardColumnSkill> Skills, string Request);
