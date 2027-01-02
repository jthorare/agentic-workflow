namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What POST /sindri/todos/{id}/keep answers: the todo in the shape the list serves, and until when the pick can be undone.</summary>
/// <param name="Todo">The todo after the pick.</param>
/// <param name="UndoUntil">The end of the 10 s Undo window.</param>
public sealed record KeepTodoWire(TodoItem Todo, DateTimeOffset UndoUntil);
