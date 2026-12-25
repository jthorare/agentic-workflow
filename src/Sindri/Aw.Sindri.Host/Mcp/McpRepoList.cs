namespace Aw.Sindri.Host.Mcp;

/// <summary>repo_list's answer.</summary>
/// <param name="Repos">The profile's repos, in its order.</param>
internal sealed record McpRepoList(IReadOnlyList<McpRepo> Repos);
