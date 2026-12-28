namespace Aw.Sindri.Features.Boards;

/// <summary>A card's pull request as the forge holds it now.</summary>
/// <param name="Pull">The pull request ('owner/name#42').</param>
/// <param name="Head">The head a merge would merge.</param>
/// <param name="Review">'approved' or 'reviewed'; null when the review is not done or something else blocks.</param>
/// <param name="Blocker">Why it can't merge now, or null.</param>
/// <param name="Checks">How the checks of the head stand.</param>
public sealed record GetCardMergeResponse(string Pull, string Head, string? Review, string? Blocker, string Checks)
{
    /// <summary>The base branch the pull request merges into.</summary>
    public string Base { get; init; } = string.Empty;

    /// <summary>How a press merges: 'squash', 'merge' or 'rebase', as the profile's setting says now.</summary>
    public string Method { get; init; } = "squash";

    /// <summary>Who approved, for an approval.</summary>
    public string? Reviewer { get; init; }
}
