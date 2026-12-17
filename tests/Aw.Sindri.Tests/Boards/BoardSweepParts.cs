using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The parts of a 'board-pr-sweep' tick a test of another part leaves idle: a revert watch with no open PR, and a hands-off pass over fakes.</summary>
internal static class BoardSweepParts
{
    /// <summary>A hands-off pass that finds what the views hold and cancels through a fake with no runs.</summary>
    internal static BoardHandsOffSweep NoHandsOff(IViewReader views) => new(views, new FakeCardAutomationGate(), new BoardCardRunStop(new FakeCardRuns()));

    /// <summary>A revert watch that sees no open PR.</summary>
    internal static BoardRevertWatch NoReverts(IOpenPrIndex index, IViewReader views) =>
        // why: with no open revert PR and no card history the watch reads nothing it needs a card writer for
        new(new NoOpenPulls(), index, null!, views);

    private sealed class NoOpenPulls : IReviewFacts
    {
        public ValueTask<Result<ReviewFactsSnapshot>> Read(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<ReviewFactsSnapshot>>(new ReviewFactsSnapshot([], Github: null, new ReviewLibraryFacts(Reading: false, 0, 0, [])));
    }
}
