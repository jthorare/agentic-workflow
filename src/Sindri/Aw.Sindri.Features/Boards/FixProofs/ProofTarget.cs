using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>What a pack of outcomes is about.</summary>
/// <param name="Card">The card.</param>
/// <param name="Board">Its board.</param>
/// <param name="Repo">The pull request's repository, as owner/name.</param>
/// <param name="Pull">The pull request's number.</param>
/// <param name="Head">The pull request's live head.</param>
internal sealed record ProofTarget(BoardCardRow Card, BoardRow Board, string Repo, int Pull, string Head)
{
    /// <summary>The base branch's name.</summary>
    internal string BaseBranch { get; init; } = string.Empty;

    /// <summary>The base branch's newest commit, or null when the forge does not say.</summary>
    internal string? BaseSha { get; init; }
}
