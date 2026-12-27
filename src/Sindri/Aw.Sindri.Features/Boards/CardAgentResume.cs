using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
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
internal sealed partial class CardAgentResume(IViewReader views, ILedgerStore ledger, EventFactory events, HeldLease held, OpenRequests opening, IBoardCards cards, CardOldSession old)
{
    private const string Agent = "claude-code";

    /// <summary>The card's last agent when none runs: gone and able to go on, or not proven gone; null when there is nothing to continue.</summary>
    internal async ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var own = await FindOwn(card, cancellationToken).ConfigureAwait(false);
        return own.IsError || own.Value is not null ? own : await new CardStepResume(views, old.Proof).Find(card, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <see cref="Find"/>, but never a workflow step's agent: a column's line is only for the card's own (issue 6782).</summary>
    internal async ValueTask<Result<CardConversation?>> FindOwn(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        return await Own(card, listed.Value, runs.Value, cancellationToken).ConfigureAwait(false);
    }

    // the agent the card links itself, never a workflow step's
    private async ValueTask<Result<CardConversation?>> Own(BoardCardDetail card, IReadOnlyList<LaunchRow> launches, CardRunLookup runs, CancellationToken cancellationToken)
    {
        // why: a run that is open may start its next step at any moment; what waits beside it goes to the card's Mate, which is not built
        if (runs.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return Results.Success<CardConversation?>(value: null);
        }

        var links = CardSessionLinks.Of(card);
        var last = Last(launches, links, old.Proof);
        if (last is null || !string.IsNullOrEmpty(last.Step.Run))
        {
            return Results.Success<CardConversation?>(value: null);   // the card names no agent Sindri started, or a workflow step's
        }

        // why: beside an ended one the card may link a session Sindri did not start: nothing proves it gone, and no launch names it for a kept message
        var halfway = await Halfway(card.Card.Id, last, cancellationToken).ConfigureAwait(false);
        var ours = halfway.IsError ? halfway.Error : await AllAsked(Foreign(launches, links).Where(id => !halfway.Value.Contains(id)), cancellationToken).ConfigureAwait(false);
        return ours.IsError ? ours.Error : Results.Success(ours.Value ? Proven(last, old.Proof) : null);
    }

    // why: a session is linked before it is asked for, so a stop between the two leaves a link to the card's next launch, and the next press asks for that one
    private async ValueTask<Result<IReadOnlySet<string>>> Halfway(BoardCardId card, LaunchRow last, CancellationToken cancellationToken)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var next = await Next(last, cancellationToken).ConfigureAwait(false);
        if (next.IsSuccess)
        {
            _ = names.Add(LaunchSessionName.For(next.Value.Launch));
        }
        else if (!CardAgentStarts.Lost(next.Error))
        {
            return next.Error;
        }

        for (var attempt = 0; ; attempt++)
        {
            var first = CardFirstLook.Id(card, attempt);
            var asked = await ledger.ByKey(Key(first), cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value is null)
            {
                _ = names.Add(LaunchSessionName.For(first));
                return names;
            }
        }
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

    /// <summary>The linked sessions that no launch names.</summary>
    internal static IEnumerable<string> Foreign(IReadOnlyList<LaunchRow> launches, HashSet<string> links) =>
        links.Where(id => !launches.Any(l => CardSessionLinks.Names(l, [id])));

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

    /// <summary>
    /// The launch that continues an ended one, and whether it was asked for already: its id comes from the ended one, so a second ask starts nothing.
    /// SND-LAUNCH-004 when an earlier try found that the conversation can't go on.
    /// </summary>
    internal async ValueTask<Result<(LaunchId Launch, bool Asked)>> Next(LaunchRow last, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var launch = Id(last.Id, attempt);
            var tried = await Tried(launch, cancellationToken).ConfigureAwait(false);
            if (tried.IsError || !tried.Value.Asked)
            {
                return tried.IsError ? tried.Error : await Unstartable(last, launch, cancellationToken).ConfigureAwait(false);
            }

            if (tried.Value.Refused is not { } refused)
            {
                return (launch, true);
            }

            // why: the next try would end the same way, so the card gets a new agent instead
            if (RefusedForGood(refused))
            {
                return Asked(launch, refused)!.Error;   // why: refused for good is a failed row, which Asked answers with the error
            }
        }
    }

    // whether the try was asked for, and its launch when it was refused
    private async ValueTask<Result<(bool Asked, LaunchRow? Refused)>> Tried(LaunchId launch, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
        if (asked.IsError || asked.Value is null)
        {
            return asked.IsError ? asked.Error : (false, null);
        }

        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? row.Error : (true, row.Value is { State: LaunchState.Failed } || Stalled(row.Value) ? row.Value : null);
    }

    // why: no conversation or folder to go on with; a repo path missing in the profile can be put back, so the conversation stays
    private static bool RefusedForGood(LaunchRow refused) => refused.Code == SindriErrors.LaunchNoSession.Code;

    // why: Sindri picks Claude Code's session id itself, so a launch has one even when Claude wrote no conversation; a resume of it would only end
    private async ValueTask<Result<(LaunchId Launch, bool Asked)>> Unstartable(LaunchRow last, LaunchId next, CancellationToken cancellationToken) =>
        await old.Proof.NoConversation(last, cancellationToken).ConfigureAwait(false)
            ? SindriErrors.LaunchNoSession.With("The card's agent ended before it wrote a conversation, so there is nothing to resume")
            : (next, false);

    /// <summary>
    /// Whether a resume a message was kept for was never asked for: the message names the launch to ask for, or the ended one it continues.
    /// </summary>
    internal async ValueTask<Result<bool>> Unasked(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        if (row.Value is not { } ended)
        {
            var asked = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
            return asked.IsError ? asked.Error : asked.Value is null;
        }

        if (!ended.StartedProcess || ended.Live)
        {
            return false;
        }

        var next = await Next(ended, cancellationToken).ConfigureAwait(false);
        return next.IsSuccess && !next.Value.Asked;
    }

    /// <summary>Refuses while another session of this agent starts or works on the item of the ended one.</summary>
    internal async ValueTask<Result<Unit>> Free(LaunchRow last, bool hasText, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ofItem = listed.Value.Where(l => l.Item == last.Item).ToList();
        return ofItem.Exists(l => LaunchRules.InFlight(l, old.Proof.Now) || (l.Live && l.Target == last.Target)) || opening.Unseen(last.Item, ofItem) is not null
            ? SindriErrors.WakeAgentUnreachable.With("Another session of this agent starts or works on the card's item, so nothing starts beside it" + (hasText
                ? ". Your message is kept (fix: write in that session, or take the message back)"
                : " (fix: write in that session)"))
            : Unit.Value;
    }

    /// <summary>Asks the launcher for the session.</summary>
    internal async ValueTask<Result<Unit>> Start(BoardCardId card, LaunchRow last, (LaunchId Id, bool HasText) next, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        // why: the same turn a person's open takes, so a click and a wake can't both pass. An open asks these too; a second agent on one conversation or one item would fight the first
        using var turn = await opening.Turn(cancellationToken).ConfigureAwait(false);
        var launch = next.Id;
        var already = await ledger.ByKey(Key(launch), cancellationToken).ConfigureAwait(false);
        if (already.IsError || already.Value is not null)
        {
            return already.IsError ? already.Error : Unit.Value;   // a wake and the delivery pass can want the same session at once
        }

        return await Ask(card, last, next, grant, cancellationToken).ConfigureAwait(false);
    }

    // why: in the launcher's turn, so nothing starts between the look at the item's sessions and the request
    private async ValueTask<Result<Unit>> Ask(BoardCardId card, LaunchRow last, (LaunchId Id, bool HasText) next, LeaseGrant grant, CancellationToken cancellationToken)
    {
        var launch = next.Id;
        var free = await Free(last, next.HasText, cancellationToken).ConfigureAwait(false);
        if (free.IsError)
        {
            return free.Error;
        }

        var cleared = await old.End(last, cancellationToken).ConfigureAwait(false);
        if (cleared.IsError)
        {
            return cleared.Error;
        }

        // why: the card shows the sessions it links, and the new one is the card's agent now
        var linked = await cards.Link(new BoardCardLinking(card, BoardCardLinkKind.Session, CardSessionLinks.RefOf(launch)), cancellationToken).ConfigureAwait(false);
        if (linked.IsError)
        {
            return linked.Error;
        }

        var known = await Knows(last, card, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        var requested = new ItemOpenRequested(launch, last.Item, LaunchMode.Resume, last.Target, "default") { Resumes = last.Id, Card = card, CardKnown = known.Value, NoViewer = true };   // the card shows the terminal itself
        var appended = await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, Key(launch), last.Item.Value), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return appended.Error;
        }

        opening.Note(last.Item, launch);
        return Unit.Value;
    }

    private static string Key(LaunchId launch) => $"{EventTypes.ItemOpenRequested}:{launch.Value}";

    /// <summary>The card's last agent: not proven gone, gone and able to go on, or null when it can't.</summary>
    internal static CardConversation? Proven(LaunchRow last, CardAgentProof proof)
    {
        if (!proof.Revivable(last))
        {
            return new CardConversation(last.Id.Value, Gone: null);
        }

        return last.ResumableId is null || !string.Equals(last.Target.Value, Agent, StringComparison.Ordinal) || !string.IsNullOrEmpty(last.Step.Run)
            ? null
            : new CardConversation(last.Id.Value, last);
    }

    /// <summary>The id of the launch that continues <paramref name="from"/> on this attempt.</summary>
    internal static LaunchId Id(LaunchId from, int attempt) =>
        LaunchId.From("LCH-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"wake|{from.Value}|{attempt}"))))[..32]);

    // why: only what Sindri wrote itself hands the card's files on: the resumed launch's own request, or the stamp of the run whose step it was
    private async ValueTask<Result<bool>> Knows(LaunchRow last, BoardCardId card, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey($"{EventTypes.ItemOpenRequested}:{last.Id.Value}", cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return asked.Error;
        }

        if (asked.Value is { } request && events.Payload<ItemOpenRequested>(request) is { IsSuccess: true, Value: { CardKnown: true } earlier } && earlier.Card == card)
        {
            return true;
        }

        var runs = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        return runs.Map(rows => rows.Any(r => string.Equals(r.Id.Value, last.Step.Run, StringComparison.Ordinal) && CardBoundRun.StampedCardOf(r.Trigger) == card));
    }
}
