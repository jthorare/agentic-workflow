namespace Aw.Sindri.Features.Boards;

/// <summary>A merge that happened.</summary>
/// <param name="Pull">The pull request ('owner/name#42').</param>
/// <param name="Head">The head that was merged.</param>
/// <param name="AllowedBy">Who allowed it.</param>
/// <param name="Card">The card, or null for a pull request without one.</param>
public sealed record MergeCardResponse(string Pull, string Head, MergeAllowedBy AllowedBy, string? Card = null)
{
    /// <summary>Whether this press merged nothing, because the pull request had merged already.</summary>
    public bool AlreadyMerged { get; init; }
}
