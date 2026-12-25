using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The test version of <see cref="IDraftPullPort"/> (issue 6266): a test run pushes nothing and opens no pull request.</summary>
/// <param name="live">The live port.</param>
internal sealed class FencedDraftPull(IDraftPullPort live) : IDraftPullPort
{
    public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken)
    {
        if (!GraphTestRecorder.Active)
        {
            return live.Publish(ask, cancellationToken);
        }

        GraphTestRecorder.Record($"would have: open a draft pull request for the card '{ask.Card.Value}' from the step '{ask.From.Value}'");
        return ValueTask.FromResult<Result<DraftPullMade>>(new DraftPullMade(string.Empty, Number: 0, OpenDraftPrBlock.BranchOf(ask.Card), string.Empty, DraftPullMade.Unchanged));
    }
}
