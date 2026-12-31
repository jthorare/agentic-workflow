namespace Aw.Sindri.Core.CardContracts;

/// <summary>What became of a column's skill line.</summary>
/// <param name="Outcome">'delivered', 'queued', 'resumed', 'started', 'uncertain' or 'cancelled', as a wake answers it.</param>
/// <param name="Launch">The launch it went to or waits for, or null.</param>
public sealed record ColumnSkillSent(string Outcome, string? Launch);
