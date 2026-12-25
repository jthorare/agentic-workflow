using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>The links a workflow step's agent leaves on its run's card.</summary>
/// <param name="cards">The card writer, which refuses a hands-off card.</param>
/// <param name="repoOf">A checkout's 'owner/name', or null when it has no usable origin.</param>
/// <param name="time">Paces the retry of a write the views were behind for.</param>
/// <param name="log">Says which link a card did not get.</param>
internal sealed partial class CardAgentLinks(IBoardWritePort cards, Func<string, CancellationToken, ValueTask<string?>> repoOf, TimeProvider time, ILogger<CardAgentLinks> log) : ICardAgentLinks
{
    /// <summary>How often a write is tried while the views are behind or rebuilding.</summary>
    internal const int Tries = 5;

    private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(200);

    public async ValueTask Link(WorkflowRun run, CardAgentStart start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(start);
        if (!string.Equals(run.Mode, WorkflowRunMode.Live, StringComparison.Ordinal) || CardBoundRun.CardOf(run.Trigger) is not { } card)
        {
            return;
        }

        try
        {
            await LinkBoth(card, run.Id.Value, start, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)   // boundary: the session is up already, so a card link never fails its step
        {
            Failed(log, e, card.Value, run.Id.Value);
        }
    }

    private async ValueTask LinkBoth(BoardCardId card, string run, CardAgentStart start, CancellationToken cancellationToken)
    {
        var from = "run " + run;
        await Write(new BoardCardToLink(card, BoardCardLinkKind.Session, $"{start.Agent.Value}/{LaunchSessionName.For(start.Launch)}", From: from), cancellationToken).ConfigureAwait(false);
        if (await repoOf(start.Checkout, cancellationToken).ConfigureAwait(false) is { } repo)
        {
            await Write(new BoardCardToLink(card, BoardCardLinkKind.Branch, $"{repo}:{start.Branch}", From: from), cancellationToken).ConfigureAwait(false);
        }
    }

    // why: right after a start the views can be behind or rebuilding; any other refusal (hands-off, removed) is final
    private async ValueTask Write(BoardCardToLink link, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var written = await cards.LinkCard(link, cancellationToken).ConfigureAwait(false);
            if (!written.IsError)
            {
                return;
            }

            if (attempt == Tries || !NotReady(written.Error.Code))
            {
                Refused(log, link.Card.Value, link.Kind, written.Error.Code);
                return;
            }

            await Task.Delay(_pause * attempt, time, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool NotReady(string code) =>
        string.Equals(code, SindriErrors.ViewsBehind.Code, StringComparison.Ordinal) || string.Equals(code, SindriErrors.ViewsRebuilding.Code, StringComparison.Ordinal);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The card {Card} did not get the {Kind} link of a workflow step ({Code})")]
    private static partial void Refused(ILogger logger, string card, BoardCardLinkKind kind, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Linking the step's agent of run {Run} on the card {Card} failed")]
    private static partial void Failed(ILogger logger, Exception error, string card, string run);
}
