namespace Aw.Sindri.Host.Mcp;

/// <summary>A repo of the profile, as repo_list names it.</summary>
/// <param name="Name">Its short name.</param>
/// <param name="Path">The absolute path of its checkout.</param>
internal sealed record McpRepo(string Name, string Path);
