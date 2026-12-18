using Aw.Kernel;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The parts of a 'board-pr-sweep' tick a test of another part leaves idle: a revert watch (idle or failing), and a hands-off pass over fakes.</summary>
internal static class BoardSweepParts
{
    /// <summary>A hands-off pass that finds what the views hold and cancels through a fake with no runs.</summary>
    internal static BoardHandsOffSweep NoHandsOff(IViewReader views)
    {
        var slice = new SliceHarness();
        return new(views, new FakeCardAutomationGate(), new BoardCardRunStop(new FakeCardRuns()), slice.Store, new ViewsHarness().Progress);
    }

    /// <summary>A revert watch that sees no open PR.</summary>
    internal static BoardRevertWatch NoReverts(IOpenPrIndex index, IViewReader views) =>
        // why: with no open revert PR and no card history the watch reads nothing it needs a card writer for
        new(new NoOpenPulls(), index, null!, views);

    /// <summary>A revert watch whose read of the open PRs fails with <paramref name="error"/>.</summary>
    internal static BoardRevertWatch FailingReverts(Error error, IOpenPrIndex index, IViewReader views) =>
        // why: the read of the open PRs fails and there is no card history, so the watch never gets to a card writer
        new(new FakeReviewFacts().Failing(error), index, null!, views);
    private sealed class NoOpenPulls : IReviewFacts
    {
        public ValueTask<Result<ReviewFactsSnapshot>> Read(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<ReviewFactsSnapshot>>(new ReviewFactsSnapshot([], Github: null, new ReviewLibraryFacts(Reading: false, 0, 0, [])));
    }
}
