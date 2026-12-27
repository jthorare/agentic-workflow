using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>Tells a card's running agent that its pull request is red (issue 5979), as one reply from the card: <see cref="ReplyToCardService"/> reserves it, sends it and never sends it twice.</summary>
/// <param name="cards">The card with its links.</param>
/// <param name="targets">Where a reply from the card goes.</param>
/// <param name="replies">Sends the reply.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="agents">The launches of the card's own agent.</param>
/// <param name="proof">The clock that says whether a launch is still on its way.</param>
/// <param name="wakes">Keeps the message for an agent that is still starting.</param>
internal sealed class BoardWakeMessenger(IBoardCards cards, CardReplyTargets targets, IService<ReplyToCardRequest, ReplyToCardResponse> replies, ICallerContextAccessor callers,
    CardOwnAgents agents, CardAgentProof proof, ICardWakes wakes)
{
    /// <summary>Tells the agent.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads and the send.</param>
    /// <returns>What happened; null when the card has no running agent; an error when it runs but takes no message.</returns>
    internal async ValueTask<Result<BoardWoken?>> Tell(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var running = await targets.HasAgent(detail, cancellationToken).ConfigureAwait(false);
        if (running.IsError || !running.Value)
        {
            return running.IsError ? running.Error : await Starting(ask, detail, cancellationToken).ConfigureAwait(false);
        }

        var target = await targets.Resolve(detail, automatic: true, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return target.Error;
        }

        // why: a reply answers the open question first, and this message is no answer to a question for the owner
        return target.Value.Terminal is null
            ? new BoardWoken(BoardWakeBranch.Skip, card, "the card's run waits for the owner's answer") { AskAgain = true }
            : await Send(ask, detail.Card, target.Value.Token, cancellationToken).ConfigureAwait(false);
    }

    // why: an agent that is still starting is the card's agent too, so the message waits for it and the workflow starts no second one (issue 6086)
    private async ValueTask<Result<BoardWoken?>> Starting(BoardWakeAsk ask, BoardCardDetail card, CancellationToken cancellationToken)
    {
        var own = await agents.Of(card, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        var starting = own.Value.Where(a => a.Row is null || LaunchRules.InFlight(a.Row, proof.Now)).Select(static a => a.Launch.Value).LastOrDefault();
        if (starting is null)
        {
            return Results.Success<BoardWoken?>(value: null);
        }

        var text = Text(ask);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var kept = await wakes.Add(new NewCardWake(card.Card.Id, ReplyId(ask.Run.Value), hash, text, "workflow") { Actor = "service:workflow", Launch = starting }, cancellationToken).ConfigureAwait(false);
        return kept.IsError
            ? new BoardWoken(BoardWakeBranch.Skip, card.Card.Id, "the card's own agent is starting and the message could not be kept for it") { AskAgain = true }
            : new BoardWoken(BoardWakeBranch.Told, card.Card.Id, "the card's agent is starting and gets the message");
    }

    private async ValueTask<Result<BoardWoken?>> Send(BoardWakeAsk ask, BoardCardRow card, string target, CancellationToken cancellationToken)
    {
        using var entered = callers.EnterService("workflow");
        var text = Text(ask);
        var sent = await replies.Handle(new ReplyToCardRequest(card.Id.Value, ReplyId(ask.Run.Value), text, card.Version, target), cancellationToken).ConfigureAwait(false);
        if (sent.IsError)
        {
            return sent.Error;
        }

        return string.Equals(sent.Value.Outcome, "delivered", StringComparison.Ordinal) || string.Equals(sent.Value.Outcome, "sent", StringComparison.Ordinal)
            ? new BoardWoken(BoardWakeBranch.Told, card.Id, $"the card's agent was told ({sent.Value.Outcome})")
            : SindriErrors.GraphBlockFailed.With($"board_card_wake: delivery of reply {sent.Value.ReplyId.Value} on card {card.Id.Value} is uncertain. Check the conversation before releasing the reply.");
    }

    private static string Text(BoardWakeAsk ask) =>
        $"CI is red on {ask.Pr} at commit {ask.HeadSha}. Read the failing checks, fix them on the pull request's branch and push.";

    // why: one id per run, so a step the engine runs again after a crash replays its reply
    private static string ReplyId(string run) => new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("board_card_wake:" + run)).AsSpan(0, 16)).ToString("D");
}
