namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>One streamed row of GET /sindri/setup/repos (first-run spec §3.3).</summary>
internal sealed record RepoScanRowView(string Path, string? Host, string? Slug, bool Known, bool InProfile, int Worktrees);
