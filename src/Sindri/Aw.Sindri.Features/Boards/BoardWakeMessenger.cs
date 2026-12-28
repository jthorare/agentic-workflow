using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Gives a red or conflicting pull request to its card's own agent (issues 5979 and 6003), as a wake of the card: it waits for a running agent's turn to end, an ended one goes on in its own conversation,
/// and one event key is one message. A card's first agent is never started here: the workflow starts one, when this says the card has none.
/// </summary>
/// <param name="cards">The card with its links.</param>
/// <param name="agents">Reaches the card's agent.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="own">The launches of the card's own agent.</param>
/// <param name="proof">The clock that says whether a launch is still on its way.</param>
/// <param name="wakes">Keeps the message for an agent that is still starting.</param>
internal sealed class BoardWakeMessenger(IBoardCards cards, ICardLiveAgent agents, ICallerContextAccessor callers, CardOwnAgents own, CardAgentProof proof, ICardWakes wakes)
{
    /// <summary>The source of a line an event of the card's pull request sends.</summary>
    internal const string Source = "pr-event";

    /// <summary>Tells the agent. The caller holds the card's lock.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the reads and the send.</param>
    /// <returns>What happened; null when the card has no agent that could go on.</returns>
    internal async ValueTask<Result<BoardWoken?>> Tell(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var read = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {card.Value}");
        }

        var starting = await Starting(ask, detail, cancellationToken).ConfigureAwait(false);
        if (starting.IsError || starting.Value is not null)
        {
            return starting;
        }

        var older = await DropOlder(ask, card, cancellationToken).ConfigureAwait(false);
        if (older.IsError)
        {
            return older.Error;
        }

        using var entered = callers.EnterService("workflow");
        var told = await agents.Tell(detail, Message(ask, card), cancellationToken).ConfigureAwait(false);
        return told.IsError ? Refused(told.Error, card) : Taken(told.Value, card);
    }

    // why: a kept line that waits for no agent may never be typed (a run that asks the owner can end with no agent), so it is not "told" and the run asks again
    private static Result<BoardWoken?> Taken(CardAgentTold told, BoardCardId card)
    {
        if (told.Launch is null)
        {
            return new BoardWoken(BoardWakeBranch.Skip, card, "no agent of the card takes a line yet; the message is kept") { AskAgain = true };
        }

        // why: only a person lifts what holds a resume back (#6796), so asking until the time limit helps nobody: the step ends and says why
        return told.Held
            ? new BoardWoken(BoardWakeBranch.Skip, card, told.Note ?? "the card's agent can't come back by itself; the message is kept")
            : new BoardWoken(BoardWakeBranch.Told, card, told.Resumed ? "the card's agent goes on and gets the message" : "the card's agent gets the message");
    }

    /// <summary>Takes back a line that waits for no agent, before the workflow starts one.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>Success.</returns>
    internal async ValueTask<Result<Unit>> Drop(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var found = await wakes.Find(Message(ask, card).Request, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value is not { State: CardWakeState.Waiting } kept)
        {
            return found.IsError ? found.Error : Unit.Value;
        }

        var cancelled = await wakes.Cancel(kept.Request, cancellationToken).ConfigureAwait(false);
        return cancelled.IsError ? cancelled.Error : Unit.Value;
    }

    /// <summary>Takes back the card's red-check lines that still wait for another head.</summary>
    /// <param name="ask">The pull request and the run that asks.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the read and the writes.</param>
    /// <returns>Success.</returns>
    // why: a red head replaces the one before it, so a line that still waits for an older one is stale
    internal async ValueTask<Result<Unit>> DropOlder(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        if (!ask.HeadSeen)
        {
            return Unit.Value;
        }

        var open = await wakes.Open(card, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var prefix = ask.Conflict ? "conflict:" : "checks:";
        foreach (var old in open.Value.Where(w => w.State == CardWakeState.Waiting && w.EventKey is { } key
            && key.StartsWith(prefix, StringComparison.Ordinal) && !string.Equals(key, ask.EventKey, StringComparison.Ordinal)))
        {
            var cancelled = await wakes.Cancel(old.Request, cancellationToken).ConfigureAwait(false);
            if (cancelled.IsError)
            {
                return cancelled.Error;
            }
        }

        return Unit.Value;
    }

    // what a message that was not taken means for the run
    private static Result<BoardWoken?> Refused(Error why, BoardCardId card)
    {
        // why: no agent ran for this card yet, or its conversation is lost
        if (Is(why, SindriErrors.WakeNotBuilt) || Is(why, SindriErrors.LaunchNoSession))
        {
            return Results.Success<BoardWoken?>(value: null);
        }

        // why: an agent that takes nothing keeps the message, and nothing may start beside it. A queue that is full or holds an uncertain message kept nothing,
        // and a commit fires one event. A later ask of the same key, for 12 hours, finds the agent or the queue free
        return Is(why, SindriErrors.WakeAgentUnreachable) || Is(why, SindriErrors.WakeUncertainEarlier) || Is(why, SindriErrors.WakeQueueFull)
            ? new BoardWoken(BoardWakeBranch.Skip, card, why.Message) { AskAgain = true }
            : why;
    }

    // why: an agent that is still starting is the card's agent too, and no launch of it shows yet, so the message waits for it here and the workflow starts no second one (issue 6086)
    private async ValueTask<Result<BoardWoken?>> Starting(BoardWakeAsk ask, BoardCardDetail card, CancellationToken cancellationToken)
    {
        var launches = await own.Of(card, cancellationToken).ConfigureAwait(false);
        if (launches.IsError)
        {
            return launches.Error;
        }

        var coming = launches.Value.Where(a => a.Row is null || LaunchRules.InFlight(a.Row, proof.Now)).Select(static a => a.Launch.Value).LastOrDefault();
        if (coming is null)
        {
            return Results.Success<BoardWoken?>(value: null);
        }

        var older = await DropOlder(ask, card.Card.Id, cancellationToken).ConfigureAwait(false);
        if (older.IsError)
        {
            return older.Error;
        }

        var kept = await wakes.Add(Message(ask, card.Card.Id) with { Launch = coming }, cancellationToken).ConfigureAwait(false);
        return kept.IsError
            ? new BoardWoken(BoardWakeBranch.Skip, card.Card.Id, "the card's own agent is starting and the message could not be kept for it") { AskAgain = true }
            : new BoardWoken(BoardWakeBranch.Told, card.Card.Id, "the card's agent is starting and gets the message");
    }

    private static NewCardWake Message(BoardWakeAsk ask, BoardCardId card)
    {
        var key = ask.EventKey;
        var line = CardWakeFence.FromEvent(ask.Conflict
            ? $"{ask.Pr} conflicts with its base branch at commit {ask.HeadSha}. Merge the base branch into the pull request's branch, resolve the conflicts and push."
            : $"CI is red on {ask.Pr} at commit {ask.HeadSha}. Read the failing checks, fix them on the pull request's branch and push. "
              + "If the base branch fails the same check, don't fix it here; say so on the card.");

        // why: one id per card and key, so a step the engine runs again, or a second run, finds the first message
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"board_card_wake:{card.Value}:{key}")).AsSpan(0, 16)).ToString("D");
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(line)));
        return new NewCardWake(card, id, hash, line, Source, key) { Actor = "service:workflow" };
    }

    private static bool Is(Error error, ErrorDefinition code) => string.Equals(error.Code, code.Code, StringComparison.Ordinal);
}
