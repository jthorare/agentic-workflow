namespace Aw.Sindri.Core.CardContracts;

/// <summary>The answer of a card write.</summary>
/// <param name="Card">The card as the views will hold it.</param>
/// <param name="Sequence">The ledger sequence of the last event the write recorded (the read-your-writes token); null when it recorded none.</param>
/// <param name="Changed">Whether the write recorded an event; false for a delivery that found its work done.</param>
public sealed record BoardCardWritten(BoardCardRow Card, long? Sequence, bool Changed);
