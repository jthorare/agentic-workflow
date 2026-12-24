namespace Aw.Sindri.Core.Boards;

/// <summary>A tracker issue attached to a board card: its normalized key (e.g. 'GH-5512' or 'FRN-8949') and the board's 'owner/name' GitHub repository when known.</summary>
/// <param name="Key">The tracker issue key.</param>
/// <param name="Repo">The board's 'owner/name' repository for GitHub issues, or null.</param>
public sealed record BoardIssueRef(string Key, string? Repo);
