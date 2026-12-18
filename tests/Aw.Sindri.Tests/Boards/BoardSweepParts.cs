using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The revert watch of a 'board-pr-sweep' tick for a test of another part: one with no open PR (or an untrusted source), and one that fails.</summary>
internal static class BoardSweepParts
{
    /// <summary>A revert watch that sees an untrusted open-PR source.</summary>
    internal static BoardRevertWatch NoReverts(IOpenPrIndex index, IViewReader views) =>
        // why: with no open revert PR and no card history the watch reads nothing it needs a card writer for
        new(new FixedHeads(Results.Success<IReadOnlyList<OpenPrHead>?>(value: null)), index, null!, views);

    /// <summary>A revert watch whose read of the open PRs fails with <paramref name="error"/>.</summary>
    internal static BoardRevertWatch FailingReverts(Error error, IOpenPrIndex index, IViewReader views) =>
        // why: the read of the open PRs fails and there is no card history, so the watch never gets to a card writer
        new(new FixedHeads(error), index, null!, views);

    private sealed class FixedHeads(Result<IReadOnlyList<OpenPrHead>?> answer) : IOpenPrHeads
    {
        public ValueTask<Result<IReadOnlyList<OpenPrHead>?>> Open(CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }
}
