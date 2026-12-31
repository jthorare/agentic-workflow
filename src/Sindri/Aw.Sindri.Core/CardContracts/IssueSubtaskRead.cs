namespace Aw.Sindri.Core.CardContracts;

/// <summary>The sub-issues a board's keys name, with the time Linear was last read without a failure.</summary>
/// <param name="Subtasks">The issues that have a parent.</param>
/// <param name="ReadAt">The end of the last sync that did not fail; null when none did, or when there is no subtask.</param>
public sealed record IssueSubtaskRead(IReadOnlyList<IssueSubtask> Subtasks, DateTimeOffset? ReadAt);
