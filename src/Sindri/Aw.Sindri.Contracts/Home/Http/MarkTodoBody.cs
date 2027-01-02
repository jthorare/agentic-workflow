namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/todos/{id}/done, /reopen, /remove and /restore: the version the caller saw, or none for the current one.</summary>
/// <param name="Version">The version the caller saw, or null.</param>
public sealed record MarkTodoBody(long? Version = null);
