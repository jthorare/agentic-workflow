#pragma warning disable CS9113, MA0182, IDE0005 // red stub
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>Finds the pull request of each card's branch and shows it on the card (issue 6750).</summary>
internal sealed class CardBranchPulls(IViewReader views, CardBranches branches, BranchPulls finder, ICardAutomationGate gate, CardPullShown shown, ILogger<CardBranchPulls> log)
{
    internal ValueTask<Result<int>> Run(CancellationToken cancellationToken) => throw new NotSupportedException();
}
