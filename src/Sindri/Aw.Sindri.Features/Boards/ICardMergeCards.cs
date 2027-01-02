using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a merge does with cards: it reads one, and keeps a line of what the merge did. Nothing on the card changes.</summary>
internal interface ICardMergeCards
{
    /// <summary>Reads a card with its links and its history, as <see cref="IBoardCards.Get"/> does.</summary>
    public ValueTask<Result<BoardCardDetail?>> Get(BoardCardId card, CancellationToken cancellationToken);

    /// <summary>The pull request merged through Sindri. Telling the same head twice keeps one line.</summary>
    public ValueTask<Result<Unit>> RecordMerge(BoardCardMerged merged, CancellationToken cancellationToken);

    /// <summary>A merge was asked for and the forge gave no answer.</summary>
    public ValueTask<Result<Unit>> RecordUnansweredMerge(BoardCardMergeUnanswered asked, CancellationToken cancellationToken);
}
