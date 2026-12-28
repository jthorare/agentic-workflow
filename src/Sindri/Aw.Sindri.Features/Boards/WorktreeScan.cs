namespace Aw.Sindri.Features.Boards;

/// <summary>What the collision radar last read about one worktree.</summary>
/// <param name="Ref">The worktree id.</param>
/// <param name="RepoRoot">The repo's main checkout.</param>
/// <param name="Path">The worktree's folder.</param>
/// <param name="Branch">The branch it checks out.</param>
/// <param name="Fingerprint">The stamp (HEAD commit and folder time) the files were read at.</param>
/// <param name="InspectedAt">When the files were read.</param>
/// <param name="CheckedAt">When the tree was last read or failed to be read; among trees whose stamp moved, the one checked longest ago is read first.</param>
/// <param name="Files">The files it changed against its base.</param>
internal sealed record WorktreeScan(string Ref, string RepoRoot, string Path, string Branch, string Fingerprint, DateTimeOffset InspectedAt, DateTimeOffset CheckedAt, IReadOnlyList<string> Files);
