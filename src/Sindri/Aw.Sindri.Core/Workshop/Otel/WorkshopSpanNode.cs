namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>One node in a correlated trace's parent-child span tree.</summary>
/// <param name="Span">The span at this node.</param>
/// <param name="Children">Child spans ordered chronologically.</param>
public sealed record WorkshopSpanNode(WorkshopSpan Span, IReadOnlyList<WorkshopSpanNode> Children);
