using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <content>The sessions asked for a message: what is still to come and how many there were.</content>
internal sealed partial class CardAgentResume
{
    /// <summary>Whether a session that goes on with this launch's conversation was asked for and is still to come or running.</summary>
    internal async ValueTask<Result<bool>> Coming(string launch, CancellationToken cancellationToken)
    {
        var last = await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        if (last.IsError || last.Value is null)
        {
            return last.IsError ? last.Error : false;
        }

        var next = await Next(last.Value, cancellationToken).ConfigureAwait(false);
        if (next.IsError || !next.Value.Asked)
        {
            return next.IsError && !CardAgentStarts.Lost(next.Error) ? next.Error : false;
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, next.Value.Launch.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is not { StartedProcess: true, Live: false };
    }

    /// <summary>Whether a session was asked for this long ago and none came.</summary>
    internal bool Stalled(LaunchRow? row) => row is { State: LaunchState.Requested } && old.Proof.Now - row.RequestedAt >= LaunchRules.StalledAfter;

    /// <summary>True while the launch runs and its agent has written no conversation: it may sit at a question in its terminal.</summary>
    internal async ValueTask<Result<bool>> NoTurnYet(string launch, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is { Live: true } running && old.Proof.Unwritten(running);
    }

    /// <summary>Why nothing is typed into a running agent that has said nothing: it has had no turn yet, or Sindri has not heard from it; null when neither.</summary>
    internal async ValueTask<Result<string?>> Silent(string launch, CancellationToken cancellationToken)
    {
        var turn = await NoTurnYet(launch, cancellationToken).ConfigureAwait(false);
        if (turn.IsError || turn.Value)
        {
            return turn.IsError ? turn.Error : CardWakeSentences.NoTurn;
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : Results.Success(row.Value is { } running && old.Proof.Unheard(running) ? CardWakeSentences.NotHeard : null);
    }

    internal ValueTask<Result<LaunchRow?>> Row(string launch, CancellationToken cancellationToken) => views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken);

    /// <summary>True when the agent of the launch had a turn, so its conversation is there to go on: one without may sit at Claude Code's trust question.</summary>
    internal async ValueTask<Result<bool>> Written(string launch, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : row.Value is { } found && !old.Proof.Unwritten(found);
    }

    /// <summary>
    /// How many sessions were asked for a message since it was written, on the conversation it is aimed at, and whether the launch it is aimed at
    /// is stalled.
    /// </summary>
    internal async ValueTask<Result<(int Starts, bool Stalled)>> Spent(string launch, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var rows = listed.Value.ToDictionary(static l => l.Id.Value, StringComparer.Ordinal);
        var chain = new HashSet<string>(StringComparer.Ordinal);
        for (var at = launch; at is not null && chain.Add(at); at = rows.GetValueOrDefault(at)?.Resumes?.Value)
        {
        }

        // why: only a resume is a start here, so the agent the message was first written to never counts
        var starts = listed.Value.Count(l => l.RequestedAt >= since && l.Resumes is { } last && chain.Contains(last.Value));
        return (starts, Stalled(rows.GetValueOrDefault(launch)));
    }

    /// <summary>How many of the card's two newest agents ended before a first turn, as at Claude Code's trust question, which only the person answers.</summary>
    internal async ValueTask<Result<int>> AtTrust(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ran = CardSessionLinks.Follow(listed.Value, CardSessionLinks.Of(card)).Where(static l => l.StartedProcess).OrderByDescending(static l => l.Sequence).Take(2).ToList();
        var silent = 0;
        foreach (var row in ran)
        {
            if (!await old.Proof.NoConversation(row, cancellationToken).ConfigureAwait(false))
            {
                break;
            }

            silent++;
        }

        return silent;
    }

    /// <summary>What a launch that was asked for says: it is the one, or the conversation is lost. Null when it failed and the next attempt counts.</summary>
    internal static Result<(LaunchId Launch, bool Asked)>? Asked(LaunchId launch, LaunchRow? row)
    {
        if (row?.State != LaunchState.Failed)
        {
            return Results.Success((launch, true));
        }

        return string.Equals(row.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal)
            ? SindriErrors.LaunchNoSession.With($"The old conversation of the card's agent can't go on, and no new one starts by itself: {row.Message}")
            : (Result<(LaunchId Launch, bool Asked)>?)null;
    }

    /// <summary>
    /// The launch of the card's linked conversations that a resume would be about: a step's agent that is not proven gone, else the newest of the card's
    /// own, else the newest. A step's agent is not the card's own: once it is gone, the card's own conversation goes on (issue 6086).
    /// </summary>
    internal static LaunchRow? Last(IReadOnlyList<LaunchRow> launches, HashSet<string> links, CardAgentProof proof)
    {
        var started = CardSessionLinks.Follow(launches, links).Where(static l => l.StartedProcess).OrderByDescending(static l => l.Sequence).ToList();
        return started.Find(l => !string.IsNullOrEmpty(l.Step.Run) && !proof.Over(l)) ?? started.Find(static l => string.IsNullOrEmpty(l.Step.Run)) ?? started.FirstOrDefault();
    }

    // why: a session this computer asked for is linked before the launches view shows it, so a second press is not refused in that moment
    private async ValueTask<Result<bool>> AllAsked(IEnumerable<string> links, CancellationToken cancellationToken)
    {
        foreach (var link in links)
        {
            if (!link.StartsWith("snd-", StringComparison.Ordinal) || !LaunchId.TryFrom(link[4..], out var launch))
            {
                return false;
            }

            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            if (asked.IsError || asked.Value is null)
            {
                return asked.IsError ? asked.Error : false;
            }
        }

        return true;
    }

    /// <summary>The linked sessions that no launch names.</summary>
    internal static IEnumerable<string> Foreign(IReadOnlyList<LaunchRow> launches, HashSet<string> links) =>
        links.Where(id => !launches.Any(l => CardSessionLinks.Names(l, [id])));

    /// <summary>The card's last agent: not proven gone, gone and able to go on, or null when it can't.</summary>
    internal static CardConversation? Proven(LaunchRow last, CardAgentProof proof)
    {
        if (!proof.Revivable(last))
        {
            return new CardConversation(last.Id.Value, Gone: null);
        }

        return last.ResumableId is null || !string.IsNullOrEmpty(last.Step.Run)
            ? null
            : new CardConversation(last.Id.Value, last);
    }

    /// <summary>Whether the ended agent's conversation is a workflow step's, or may be one: a new agent would not have the step's settings.</summary>
    internal async ValueTask<Result<bool>> OfAStep(LaunchRow last, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        return ResumeChain.OfAStep(last, listed.Value);
    }

    /// <summary>
    /// Why the card's newest agent, a workflow step's that ended, can't be brought back at all; null when it can, or the newest is no step's. Its
    /// message is kept: no agent of the card's own takes its place.
    /// </summary>
    internal async ValueTask<Result<(string Launch, string Why)?>> NoWayBack(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        var pending = await AnyAsked(Foreign(listed.Value, CardSessionLinks.Of(card)), cancellationToken).ConfigureAwait(false);
        if (pending.IsError || pending.Value)
        {
            return pending.IsError ? pending.Error : Results.Success<(string, string)?>(value: null);
        }

        var newest = NewestOf(card, listed.Value, runs.Value);
        return newest is null || !old.Proof.Revivable(newest) || !ResumeChain.OfAStep(newest, listed.Value)
            ? Results.Success<(string, string)?>(value: null)
            : Results.Success(WhyNoWayBack(newest));
    }

    // why: an agent without a resume command in the catalog, or a step without a recorded conversation id, has no way back (issue 5696)
    private (string Launch, string Why)? WhyNoWayBack(LaunchRow newest)
    {
        var why = !old.Proof.CanResume(newest) ? $"This step ran in {newest.Target.Value}, which has no resume command."
            : newest.ResumableId is null ? "Sindri has no record of this step's conversation, so it can't come back."
            : null;
        return why is null ? null : (newest.Id.Value, why + " Your message is kept. Press Start to give it to a new agent.");
    }

    // why: a replacement launch is linked and recorded in the ledger before the launches view shows it
    private async ValueTask<Result<bool>> AnyAsked(IEnumerable<string> links, CancellationToken cancellationToken)
    {
        foreach (var link in links)
        {
            if (!link.StartsWith("snd-", StringComparison.Ordinal) || !LaunchId.TryFrom(link[4..], out var launch))
            {
                continue;
            }

            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            if (asked.IsError || asked.Value is not null)
            {
                return asked.IsError ? asked.Error : true;
            }
        }

        return false;
    }

    // newest started or in-flight launch of the card, across both linked sessions and the card's runs (a run_skill launch has no session link)
    private LaunchRow? NewestOf(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, CardRunLookup runs)
    {
        var runIds = runs.Of(card.Card.Id.Value).Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        return CardSessionLinks.Follow(launches, CardSessionLinks.Of(card))
            .Concat(launches.Where(l => l.Step.Run is { } run && runIds.Contains(run)))
            .Where(l => l.StartedProcess || LaunchRules.InFlight(l, old.Proof.Now))
            .MaxBy(static l => l.Sequence);
    }

    /// <summary>Whether the card's ended step has no way back, so a person's press of Start may hand it to a new agent of their choice (issue 5696).</summary>
    internal async ValueTask<Result<bool>> StepHandoff(BoardCardDetail card, CardResumeGate? gate, CancellationToken cancellationToken)
    {
        var found = await Find(card, besideForeign: false, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } conversation)
        {
            var stuck = await NoWayBack(card, cancellationToken).ConfigureAwait(false);
            return stuck.IsError ? stuck.Error : stuck.Value is not null;
        }

        return conversation.Closing || conversation.Gone is not { } last
            ? false
            : await GoneStepHandoff(last, gate, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> GoneStepHandoff(LaunchRow last, CardResumeGate? gate, CancellationToken cancellationToken)
    {
        var next = await Next(last, cancellationToken).ConfigureAwait(false);
        if (next.IsError)
        {
            return CardAgentStarts.Lost(next.Error) ? true : next.Error;
        }

        if (next.Value.Asked || gate is null)
        {
            return false;
        }

        var permanent = await gate.Permanent(last, cancellationToken).ConfigureAwait(false);
        return permanent.IsError ? permanent.Error
            : permanent.Value is { ForGood: false } transient ? transient.Error
            : permanent.Value is { ForGood: true };
    }
}
