#pragma warning disable CS9113, MA0182, IDE0005 // red stub
using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Shows a pull request on its card. The caller holds the card's lock.</summary>
internal sealed class CardPullShown(BoardBindings store, IBoardCards cards, TimeProvider time)
{
    internal ValueTask<Result<bool>> Show(BoardCardRow card, CardPull pull, CancellationToken cancellationToken) => throw new NotSupportedException();
}

