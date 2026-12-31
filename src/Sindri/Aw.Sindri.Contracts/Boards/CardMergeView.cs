namespace Aw.Sindri.Contracts.Boards;

/// <summary>A card's pull request before a merge (GET /sindri/board-cards/{card}/merge).</summary>
public sealed record CardMergeView(
    string Pull,
    string Head,
    string? Review = null,
    string? Blocker = null,
    string Checks = "",
    string Base = "",
    string? Reviewer = null)
{
    /// <summary>The ‘method’ field of CardMergeView.</summary>
    public string Method { get; init; } = "squash";
}
