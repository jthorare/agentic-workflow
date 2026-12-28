namespace Aw.Sindri.Ui.Api.Boards;

/// <summary>A card's pull request before a merge (GET /sindri/board-cards/{card}/merge).</summary>
internal sealed record CardMergeView(string Pull, string Head, string? Review = null, string? Blocker = null, string Checks = "", string Base = "", string? Reviewer = null)
{
    public string Method { get; init; } = "squash";
}
