namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/todos/{id}/change: the version the caller saw and what to change. A field left out (or null) stays as it was; "" in due drops the date and [] in links drops the links.</summary>
/// <param name="Version">The version the caller saw (required).</param>
/// <param name="Text">New text, or null.</param>
/// <param name="Due">A new due date as 'yyyy-MM-dd', "" to clear it, or null to leave it.</param>
/// <param name="Links">The new whole list of links, or null.</param>
public sealed record ChangeTodoBody(long? Version = null, string? Text = null, string? Due = null, IReadOnlyList<string>? Links = null);
