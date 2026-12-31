namespace Aw.Sindri.Core.CardContracts;

/// <summary>One input of a workflow that a column offers.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Required">False when it may be left out.</param>
public sealed record ColumnWorkflowInput(string Name, bool Required);
