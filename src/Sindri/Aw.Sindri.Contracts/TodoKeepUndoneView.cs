namespace Aw.Sindri.Contracts;

/// <summary>The answer of POST /sindri/todos/{id}/keep/undo (todo spec §4.4): the todo with its conflict open again.</summary>
/// <param name="Todo">The todo with the conflict.</param>
public sealed record TodoKeepUndoneView(TodoView? Todo = null);
