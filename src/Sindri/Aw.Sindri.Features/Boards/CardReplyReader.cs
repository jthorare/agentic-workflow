using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the card detail shows about replies: a page of history and where the next one would go.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardReplyReader(BoardReplyHistory history, ICardReplyStore store, CardReplyTargets targets,
    IBoardViewReader views, IAgentLastMessage said, ICardWakes wakes, CardFirstLook? first = null)
{
    internal async ValueTask<Result<(BoardReplyPage Page, CardReplyState State)>> Read(BoardCardDetail detail, long? before, int limit, CancellationToken cancellationToken)
    {
        var page = await history.Read(detail.Card.Id, human: true, cancellationToken, before, limit).ConfigureAwait(false);
        if (page.IsError)
        {
            return page.Error;
        }

        var state = await State(detail, cancellationToken).ConfigureAwait(false);
        if (state.IsError)
        {
            return state.Error;
        }

        var open = await wakes.Open(detail.Card.Id, cancellationToken).ConfigureAwait(false);
        if (open.IsError)
        {
            return open.Error;
        }

        var reply = await Waitable(detail, state.Value, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        if (open.Value.Count == 0)
        {
            return (page.Value, reply.Value);
        }

        // why: 'Agent' says null for a card without an agent and fails only when a store can't be read; 'Resolve' refuses both the same way (issue 6694)
        var agent = await targets.Agent(detail, cancellationToken).ConfigureAwait(false);
        if (agent.IsError)
        {
            return agent.Error;
        }

        var stranded = await Stranded(agent.Value, open.Value, cancellationToken).ConfigureAwait(false);
        return stranded.IsError ? stranded.Error : (page.Value, CardWakeSentences.Add(reply.Value, open.Value, agent.Value is not null, stranded.Value));
    }

    // a person's waiting messages that were written for another agent than the one that has the card now
    private async ValueTask<Result<IReadOnlySet<string>>> Stranded(LaunchId? agent, IReadOnlyList<CardWake> open, CancellationToken cancellationToken)
    {
        var stranded = new HashSet<string>(StringComparer.Ordinal);
        var aimed = open.Where(static w => w is { State: CardWakeState.Waiting, Launch: not null } && CardWakeSentences.IsPerson(w.Source)).ToList();
        if (aimed.Count == 0 || agent is not { } now)
        {
            return Results.Success<IReadOnlySet<string>>(stranded);
        }

        foreach (var wake in aimed)
        {
            // why: the filter above keeps only rows that name a launch
            var reaches = await targets.Reaches(wake.Launch!, now.Value, cancellationToken).ConfigureAwait(false);
            if (reaches.IsError)
            {
                return reaches.Error;
            }

            if (reaches.Value)
            {
                continue;
            }

            var coming = await Coming(wake, now, cancellationToken).ConfigureAwait(false);
            if (coming.IsError)
            {
                return coming.Error;
            }

            if (!coming.Value)
            {
                _ = stranded.Add(wake.Request);
            }
        }

        return Results.Success<IReadOnlySet<string>>(stranded);
    }

    // why: the agent that has the card got this message in its first one and takes it once it is ready, so it was not written for another agent
    private async ValueTask<Result<bool>> Coming(CardWake wake, LaunchId agent, CancellationToken cancellationToken)
    {
        if (first is null)
        {
            return false;
        }

        var tie = await first.Tie(wake, cancellationToken).ConfigureAwait(false);
        return tie.IsError ? tie.Error : tie.Value is { Carried: true } carried && carried.Launch == agent;
    }

    // nothing runs, and a session of the card can come back: the reply box stays, and what is sent waits
    private async ValueTask<Result<CardReplyState>> Waitable(BoardCardDetail detail, CardReplyState state, CancellationToken cancellationToken)
    {
        if (!string.Equals(state.Availability, "unavailable", StringComparison.Ordinal))
        {
            return state;
        }

        var stopped = await targets.Waitable(detail, cancellationToken).ConfigureAwait(false);
        return stopped.IsError ? stopped.Error : stopped.Value is { } at ? state with { CanWait = true, Target = at.Token } : state;
    }

    private async ValueTask<string?> LastMessage(CardReplyTarget target, CancellationToken cancellationToken)
    {
        if (target.Terminal is not { } launch)
        {
            return null;
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
        return row is { IsSuccess: true, Value.ResumableId: { } session } ? await said.Of(session.Value, cancellationToken).ConfigureAwait(false) : null;
    }

    private async ValueTask<Result<CardReplyState>> State(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var pending = await store.Pending(detail.Card.Id, cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        if (pending.Value is { } outstanding)
        {
            var free = store.Open(outstanding);
            if (free.IsError)
            {
                return new CardReplyState("busy", PendingReplyId: outstanding.ReplyId);
            }

            free.Value.Dispose();
            return new CardReplyState("uncertain", PendingReplyId: outstanding.ReplyId,
                Reason: "Reply may not have been submitted. Check the agent's terminal, then release before sending again.");
        }

        var target = await targets.Resolve(detail, automatic: false, cancellationToken).ConfigureAwait(false);
        var last = target.IsError ? null : await LastMessage(target.Value, cancellationToken).ConfigureAwait(false);
        return target.IsError
            ? new CardReplyState("unavailable", Reason: target.Error.Message)
            : new CardReplyState("ready", target.Value.Route, target.Value.Token, Question: target.Value.Question)
            {
                Choices = target.Value.Choices,
                FreeText = target.Value.FreeText,
                Observed = target.Value.Observed,
                Recommended = target.Value.Recommended,
                LastMessage = last,
                InTerminal = target.Value.AskedInTerminal,
                Agent = target.Value.Agent,
                Run = target.Value.Run,
                Node = target.Value.Node,
            };
    }
}
