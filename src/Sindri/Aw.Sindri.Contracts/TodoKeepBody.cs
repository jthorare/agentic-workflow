namespace Aw.Sindri.Contracts;

/// <summary>The body of POST /sindri/todos/{id}/keep (todo spec §4.4): which version wins.</summary>
/// <param name="Side">"sindri" or "obsidian".</param>
public sealed record TodoKeepBody(string Side);
