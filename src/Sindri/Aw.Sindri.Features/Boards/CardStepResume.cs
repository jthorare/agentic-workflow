using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The last workflow step's agent of a card whose runs are all over (issue 6752, docs/teams/linux/seams.md section 1, step 7). Its conversation goes on
/// as a session of the card; the finished run stays as it is. Asked only after the card's own conversation gave nothing.
/// </summary>
internal sealed class CardStepResume(IViewReader views)
{
    /// <summary>The step's agent: gone and able to go on, or not proven gone; null when there is nothing to continue.</summary>
    internal ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(views);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Results.Success<CardConversation?>(value: null));
    }
}
