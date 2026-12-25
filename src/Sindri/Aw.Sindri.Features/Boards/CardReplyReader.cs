using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the card detail shows about replies: a page of history and where the next one would go.</summary>
internal sealed class CardReplyReader(BoardReplyHistory history, ICardReplyStore store, CardReplyTargets targets, IViewReader views, IAgentLastMessage said, ICardWakes wakes)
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

        var runs = open.Value.Count == 0 ? Results.Success(value: true) : await targets.HasAgent(detail, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var stranded = await Stranded(detail, open.Value, cancellationToken).ConfigureAwait(false);
        return stranded.IsError ? stranded.Error : (page.Value, CardWakeSentences.Add(reply.Value, open.Value, runs.Value, stranded.Value));
    }

    // a person's waiting messages that were written for another agent than the one that has the card now
    private async ValueTask<Result<IReadOnlySet<string>>> Stranded(BoardCardDetail detail, IReadOnlyList<CardWake> open, CancellationToken cancellationToken)
    {
        var stranded = new HashSet<string>(StringComparer.Ordinal);
        var aimed = open.Where(static w => w is { State: CardWakeState.Waiting, Launch: not null } && CardWakeSentences.IsPerson(w.Source)).ToList();
        if (aimed.Count == 0)
        {
            return Results.Success<IReadOnlySet<string>>(stranded);
        }

        var target = await targets.Resolve(detail, automatic: false, cancellationToken).ConfigureAwait(false);
        if (target.IsError || target.Value.Terminal is not { } now)
        {
            return target.IsError ? target.Error : Results.Success<IReadOnlySet<string>>(stranded);
        }

        foreach (var wake in aimed)
        {
            // why: the filter above keeps only rows that name a launch
            var same = await targets.Conversation(wake.Launch!, cancellationToken).ConfigureAwait(false);
            if (same.IsError)
            {
                return same.Error;
            }

            if (!same.Value.Contains(now.Value))
            {
                _ = stranded.Add(wake.Request);
            }
        }

        return Results.Success<IReadOnlySet<string>>(stranded);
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
