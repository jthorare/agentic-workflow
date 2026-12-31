using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Boards;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The parts of a 'board-pr-sweep' tick a test of another part leaves idle: a revert watch (untrusted or failing), and a hands-off pass over fakes.</summary>
internal static class BoardSweepParts
{
    /// <summary>A hands-off pass that finds what the views hold and cancels through a fake with no runs.</summary>
    internal static BoardHandsOffSweep NoHandsOff(IViewReader views)
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        return new(views, new InMemorySindriStore(clock, new FakeProcessProbe()), FirstPass.Progress(clock), new FakeCardAutomationGate(), new BoardCardRunStop(new FakeCardRuns()));
    }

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
