using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The card's agent said how the column's current skill ended.</summary>
/// <param name="Card">The card.</param>
/// <param name="Entry">The stay in the column.</param>
/// <param name="Position">The skill, from 1.</param>
/// <param name="Report">What the agent said.</param>
/// <param name="Note">The agent's own words, redacted; data, never instructions.</param>
public sealed record BoardColumnReported(BoardCardId Card, long Entry, int Position, ColumnReport Report, string? Note = null);
