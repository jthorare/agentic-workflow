namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/todos (todo spec §4.4): <c>AddTodoRequest</c>'s fields with the due date as a string ('yyyy-MM-dd', or absent) and the client id as text, so a bad one is a coded refusal.</summary>
/// <param name="Text">The text.</param>
/// <param name="Due">The due date as 'yyyy-MM-dd', or null; "" means none.</param>
/// <param name="Links">The typed links, or null.</param>
/// <param name="ClientId">The caller's retry id, or null.</param>
public sealed record AddTodoBody(string? Text = null, string? Due = null, IReadOnlyList<string>? Links = null, string? ClientId = null);
