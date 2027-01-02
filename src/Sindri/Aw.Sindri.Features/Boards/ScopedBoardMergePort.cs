using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary><see cref="IBoardMergePort"/> for the engine's singleton blocks: each call runs in a scope of its own.</summary>
/// <param name="inScope">Merges in a new scope.</param>
internal sealed class ScopedBoardMergePort(Func<BoardCardToMerge, CancellationToken, ValueTask<Result<BoardCardMergedResult>>> inScope) : IBoardMergePort
{
    public ValueTask<Result<BoardCardMergedResult>> Merge(BoardCardToMerge merge, CancellationToken cancellationToken) => inScope(merge, cancellationToken);
}
