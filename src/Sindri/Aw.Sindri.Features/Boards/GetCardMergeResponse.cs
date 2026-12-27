namespace Aw.Sindri.Features.Boards;

/// <summary>A card's pull request as the forge holds it now.</summary>
/// <param name="Pull">The pull request ('owner/name#42').</param>
/// <param name="Head">The head a merge would merge.</param>
/// <param name="Review">'APPROVED', 'CHANGES_REQUESTED' or null when there is no review.</param>
/// <param name="Blocker">Why it can't merge now, or null.</param>
/// <param name="Checks">How the checks of the head stand.</param>
public sealed record GetCardMergeResponse(string Pull, string Head, string? Review, string? Blocker, string Checks);
