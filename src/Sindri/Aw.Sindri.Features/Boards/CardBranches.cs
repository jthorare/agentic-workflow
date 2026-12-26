#pragma warning disable CS9113, MA0182, IDE0005 // red stub
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The branches a card's work is on.</summary>
internal sealed class CardBranches(IViewReader views, ILaunchViews launches, BoardRepos repos, IBranchTips tips)
{
    internal ValueTask<Result<IReadOnlyList<CardBranch>>> Of(BoardCardRow card, CancellationToken cancellationToken) => throw new NotSupportedException();
}
