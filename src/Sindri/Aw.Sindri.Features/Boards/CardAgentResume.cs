using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Continues the ended conversation of a card's agent in a new session (issue 6030, docs/teams/linux/seams.md section 1, step 7). Built for an
/// agent the card links, not for a workflow step's. The new launch's id comes from the one it continues, so one ended session starts one new one.
/// </summary>
internal sealed class CardAgentResume(IViewReader views, ILedgerStore ledger, EventFactory events, HeldLease held, OpenRequests opening, CardOldSession old, TimeProvider clock)
{
    private const string Agent = "claude-code";

    /// <summary>The card's last agent when none runs: gone and able to go on, or not proven gone; null when there is nothing to continue.</summary>
    internal async ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        var own = Own(card, listed.Value, runs.Value);
        return own is null ? await new CardStepResume(views).Find(card, cancellationToken).ConfigureAwait(false) : Results.Success<CardConversation?>(own);
    }

    // the agent the card links itself, never a workflow step's
    private static CardConversation? Own(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, CardRunLookup runs)
    {
        // why: a run that is open may start its next step at any moment; what waits beside it goes to the card's Mate, which is not built
        if (runs.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return null;
        }

        var links = CardSessionLinks.Of(card);
        var last = CardSessionLinks.Follow(launches, links).Where(static l => l.StartedProcess).OrderByDescending(static l => l.Sequence).FirstOrDefault();
        if (last is null || !string.IsNullOrEmpty(last.Step.Run))
        {
            return null;   // the card names no agent Sindri started, or a workflow step's
        }

        // why: beside an ended one the card may link a session Sindri did not start: nothing proves it gone, and no launch names it for a kept message
        return links.All(id => launches.Any(l => CardSessionLinks.Names(l, [id]))) ? Proven(last) : null;
    }

    /// <summary>
    /// The launch that continues an ended one, and whether it was asked for already: its id comes from the ended one, so a second ask starts nothing.
    /// SND-LAUNCH-004 when an earlier try found that the conversation can't go on.
    /// </summary>
    internal async ValueTask<Result<(LaunchId Launch, bool Asked)>> Next(LaunchRow last, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var launch = Id(last.Id, attempt);
            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            if (asked.IsError || asked.Value is null)
            {
                return asked.IsError ? asked.Error : (launch, false);
            }

            var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
            if (row.IsError || row.Value?.State != LaunchState.Failed)
            {
                return row.IsError ? row.Error : (launch, true);
            }

            if (string.Equals(row.Value.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal))
            {
                return SindriErrors.LaunchNoSession.With($"The old conversation of the card's agent can't go on, and no new one starts by itself: {row.Value.Message}");
            }
        }
    }

    /// <summary>Asks the launcher for the session.</summary>
    internal async ValueTask<Result<Unit>> Start(LaunchRow last, LaunchId launch, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        // why: the same turn a person's open takes, so a click and a wake can't both pass. An open asks these too; a second agent on one conversation or one item would fight the first
        using var turn = await opening.Turn(cancellationToken).ConfigureAwait(false);
        var already = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
        if (already.IsError || already.Value is not null)
        {
            return already.IsError ? already.Error : Unit.Value;   // a wake and the delivery pass can want the same session at once
        }

        return await Ask(last, launch, grant, cancellationToken).ConfigureAwait(false);
    }

    // why: in the launcher's turn, so nothing starts between the look at the item's sessions and the request
    private async ValueTask<Result<Unit>> Ask(LaunchRow last, LaunchId launch, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ofItem = listed.Value.Where(l => l.Item == last.Item).ToList();
        if (ofItem.Exists(l => LaunchRules.InFlight(l, clock.GetUtcNow()) || (l.Live && l.Target == last.Target)) || opening.Unseen(last.Item, ofItem) is not null)
        {
            return SindriErrors.WakeAgentUnreachable.With("Another session of this agent starts or works on the card's item, so nothing starts beside it. Your message is kept (fix: write in that session, or take the message back)");
        }

        var cleared = await old.End(last, cancellationToken).ConfigureAwait(false);
        if (cleared.IsError)
        {
            return cleared.Error;
        }

        var requested = new ItemOpenRequested(launch, last.Item, LaunchMode.Resume, last.Target, "default") { Resumes = last.Id };
        var appended = await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, Key(launch), last.Item.Value), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        opening.Note(last.Item, launch);
        return Unit.Value;
    }

    /// <summary>
    /// Brings back an idle-ended agent that a message still waits for, with nobody asking: the message was kept while its run closed, or while a
    /// person had its terminal open. One try only; after a failed one the next wake tries again.
    /// </summary>
    internal async ValueTask<Result<Unit>> Return(BoardCardDetail card, IReadOnlyList<CardWake> waiting, CancellationToken cancellationToken)
    {
        var found = await Find(card, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is { Gone: { Ended.Reason: SessionEndReason.Idle } last } conversation && waiting.Any(w => string.Equals(w.Launch, conversation.Seen, StringComparison.Ordinal))
            ? await Once(last, cancellationToken).ConfigureAwait(false)
            : Unit.Value;
    }

    private async ValueTask<Result<Unit>> Once(LaunchRow last, CancellationToken cancellationToken)
    {
        var next = await Next(last, cancellationToken).ConfigureAwait(false);
        if (next.IsError || next.Value.Asked || next.Value.Launch != Id(last.Id, 0))
        {
            return next.IsError && next.Error.Code != SindriErrors.LaunchNoSession.Code ? next.Error : Unit.Value;
        }

        var started = await Start(last, next.Value.Launch, cancellationToken).ConfigureAwait(false);
        return started.IsError && started.Error.Code != SindriErrors.WakeAgentUnreachable.Code ? started.Error : Unit.Value;
    }

    private static string Key(LaunchId launch) => $"{EventTypes.ItemOpenRequested}:{launch.Value}";

    private static CardConversation? Proven(LaunchRow last)
    {
        if (last.Live || last.Ended is not { Reason: SessionEndReason.Exit or SessionEndReason.Limit or SessionEndReason.Idle })
        {
            return new CardConversation(last.Id.Value, Gone: null);
        }

        return last.ResumableId is null || !string.Equals(last.Target.Value, Agent, StringComparison.Ordinal)
            ? null
            : new CardConversation(last.Id.Value, last);
    }

    private static LaunchId Id(LaunchId from, int attempt) =>
        LaunchId.From("LCH-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"wake|{from.Value}|{attempt}"))))[..32]);
}
