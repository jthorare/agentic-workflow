namespace Aw.Sindri.Contracts.Setup;

/// <summary>One streamed row of GET /sindri/setup/repos (first-run spec §3.3).</summary>
public sealed record RepoScanRowView(string Path, string? Host, string? Slug, bool Known, bool InProfile, int Worktrees);
