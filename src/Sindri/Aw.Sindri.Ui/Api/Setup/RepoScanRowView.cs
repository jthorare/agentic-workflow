namespace Aw.Sindri.Ui.Api.Setup;

/// <summary>One streamed row of GET /sindri/setup/repos (first-run spec §3.3): a main checkout found by the scan.</summary>
/// <param name="Path">The checkout's real path.</param>
/// <param name="Host">The origin's host, or null when it has no origin.</param>
/// <param name="Slug">The origin's owner/name, or null when it has no origin.</param>
/// <param name="Known">Whether the connected GitHub account worked on this repo lately.</param>
/// <param name="InProfile">Whether the live profile already names this folder.</param>
/// <param name="Worktrees">How many linked worktrees fold into this checkout.</param>
internal sealed record RepoScanRowView(string Path, string? Host, string? Slug, bool Known, bool InProfile, int Worktrees);
