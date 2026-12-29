using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What became of a red pull request.</summary>
/// <param name="Branch">The output the node leaves by.</param>
/// <param name="Card">The pull request's card, or null when no card holds it.</param>
/// <param name="Reason">Why, in one sentence for the run page.</param>
public sealed record BoardWoken(BoardWakeBranch Branch, BoardCardId? Card, string Reason)
{
    /// <summary>Gets a value indicating whether somebody still has to be woken for this commit, only not now, so the run asks again. No second event comes for it.</summary>
    public bool AskAgain { get; init; }

    /// <summary>The key of the message that was asked about, so a later run knows it.</summary>
    public string? EventKey { get; init; }
}
