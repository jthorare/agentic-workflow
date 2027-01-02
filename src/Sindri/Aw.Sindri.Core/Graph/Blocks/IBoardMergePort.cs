using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>How 'board_card_merge' merges.</summary>
public interface IBoardMergePort
{
    /// <summary>Merges the card's pull request when its proof, its review and the owner's permission all stand at the named commit.</summary>
    /// <param name="merge">What to merge.</param>
    /// <param name="cancellationToken">Cancels the checks; a merge that was sent is not cancelled.</param>
    /// <returns>What happened; a check that does not stand is a result that says why. An error when it isn't known whether it merged.</returns>
    public ValueTask<Result<BoardCardMergedResult>> Merge(BoardCardToMerge merge, CancellationToken cancellationToken);
}
