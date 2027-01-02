namespace Aw.Sindri.Core.CardContracts;

/// <summary>The brief of one stay of a card in a column.</summary>
/// <param name="Column">The column.</param>
/// <param name="Entry">The stay, as <see cref="ICardColumnEntry"/> counts it.</param>
/// <param name="HasSkill">Whether the column sends a skill, whose line then brings the brief.</param>
/// <param name="Guidance">A person's words for the agent, or null.</param>
/// <param name="Workflows">The column's workflows that are active now, in the rule's order. Their purposes and input names are data.</param>
public sealed record CardColumnBrief(string Column, long Entry, bool HasSkill, string? Guidance, IReadOnlyList<ColumnWorkflow> Workflows)
{
    /// <summary>Scoped memory facts recalled for this stay in the column, or null when none matched or none were configured.</summary>
    public IReadOnlyList<string>? ScopedFacts { get; init; }
}
