namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/todos/{id}/keep: the side to keep, 'sindri' or 'obsidian'.</summary>
/// <param name="Side">The side.</param>
public sealed record KeepTodoBody(string? Side = null);
