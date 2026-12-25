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
internal sealed class CardAgentResume(IViewReader views, ILedgerStore ledger, EventFactory events, HeldLease held)
{
    private const string Agent = "claude-code";

    /// <summary>The conversation that can go on, null when the card has none, or SND-WAKE-001 when an agent may still be there.</summary>
    internal async ValueTask<Result<CardConversation?>> Find(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError || runs.IsError)
        {
            return listed.IsError ? listed.Error : runs.Error;
        }

        // why: a run that is open may start its next step at any moment; what waits beside it goes to the card's Mate, which is not built
        if (runs.Value.Of(card.Card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)))
        {
            return Results.Success<CardConversation?>(value: null);
        }

        var links = CardSessionLinks.Of(card);
        if (links.Any(id => !listed.Value.Any(l => CardSessionLinks.Names(l, [id]))))
        {
            return SindriErrors.WakeAgentUnreachable.With("The card links a session that Sindri did not start, and it can't tell that the session is gone, so nothing starts beside it (fix: write in that session, or remove the link)");
        }

        var last = CardSessionLinks.Follow(listed.Value, links).Where(static l => l.StartedProcess).OrderByDescending(static l => l.Sequence).FirstOrDefault();
        return last is null ? Results.Success<CardConversation?>(value: null) : Proven(listed.Value, last);
    }

    /// <summary>Asks the launcher for the new session. A second ask for the same ended one answers its launch and starts nothing.</summary>
    internal async ValueTask<Result<(LaunchId Launch, bool Started)>> Start(CardConversation conversation, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var launch = Next(conversation.Last.Id, attempt);
            var key = $"{EventTypes.ItemOpenRequested}:{launch.Value}";
            var asked = await ledger.ByKey(key, cancellationToken).ConfigureAwait(false);
            if (asked.IsError)
            {
                return asked.Error;
            }

            if (asked.Value is null)
            {
                return await Ask(conversation, launch, key, cancellationToken).ConfigureAwait(false);
            }

            var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
            if (row.IsError || row.Value?.State != LaunchState.Failed)
            {
                return row.IsError ? row.Error : (launch, false);
            }
        }
    }

    private static Result<CardConversation?> Proven(IReadOnlyList<LaunchRow> all, LaunchRow last)
    {
        if (last.Live || last.Ended is not { Reason: SessionEndReason.Exit or SessionEndReason.Limit })
        {
            return SindriErrors.WakeAgentUnreachable.With("The card's agent is not proven gone, so nothing starts beside it (fix: look at its terminal)");
        }

        if (last.ResumableId is not { } session || !string.Equals(last.Target.Value, Agent, StringComparison.Ordinal) || !string.IsNullOrEmpty(last.Step.Run))
        {
            return Results.Success<CardConversation?>(value: null);
        }

        var origin = all.Where(l => l.StartedProcess && l.ResumableId == session).OrderBy(static l => l.Sequence).First();
        return new CardConversation(origin, last);
    }

    private static LaunchId Next(LaunchId from, int attempt) =>
        LaunchId.From("LCH-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"wake|{from.Value}|{attempt}"))))[..32]);

    private async ValueTask<Result<(LaunchId Launch, bool Started)>> Ask(CardConversation conversation, LaunchId launch, string key, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var last = conversation.Last;
        var requested = new ItemOpenRequested(launch, last.Item, LaunchMode.Resume, last.Target, "default") { Resumes = conversation.Origin.Id };
        var appended = await ledger.Append(events.Entry(EventTypes.ItemOpenRequested, requested, key, last.Item.Value), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : (launch, true);
    }
}
