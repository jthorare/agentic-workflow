namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One subtask as the card's panel lists it.</summary>
/// <param name="Title">The title.</param>
/// <param name="Note">The state, and the other board that holds it.</param>
/// <param name="IsDone">Completed.</param>
/// <param name="IsStarted">In progress.</param>
/// <param name="IsCanceled">Canceled, so struck through and not counted.</param>
internal sealed record BoardSubtaskRow(string Title, string Note, bool IsDone, bool IsStarted, bool IsCanceled);
