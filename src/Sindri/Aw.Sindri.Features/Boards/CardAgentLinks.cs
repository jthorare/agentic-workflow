using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>The links a workflow step's agent leaves on its run's card.</summary>
/// <param name="cards">The card writer, which refuses a hands-off card.</param>
/// <param name="repoOf">A checkout's 'owner/name', or null when it has no usable origin.</param>
internal sealed class CardAgentLinks(IBoardWritePort cards, Func<string, CancellationToken, ValueTask<string?>> repoOf) : ICardAgentLinks
{
    /// <summary>The start of what a run's own link says it is from: a person's link says something else, or nothing.</summary>
    internal const string FromRun = "run ";

    public async ValueTask Link(WorkflowRun run, LaunchId launch, AgentId agent, string checkout, string branch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal) || CardBoundRun.CardOf(run.Trigger) is not { } card)
        {
            return;
        }

        var from = FromRun + run.Id.Value;
        await Write(new BoardCardToLink(card, BoardCardLinkKind.Session, $"{agent.Value}/{LaunchSessionName.For(launch)}", From: from), cancellationToken).ConfigureAwait(false);
        if (await repoOf(checkout, cancellationToken).ConfigureAwait(false) is { } repo)
        {
            await Write(new BoardCardToLink(card, BoardCardLinkKind.Branch, $"{repo}:{branch}", From: from), cancellationToken).ConfigureAwait(false);
        }
    }

    // a card that refuses (hands-off, removed) is no reason to fail the step
    private async ValueTask Write(BoardCardToLink link, CancellationToken cancellationToken) =>
        _ = await cards.LinkCard(link, cancellationToken).ConfigureAwait(false);
}
