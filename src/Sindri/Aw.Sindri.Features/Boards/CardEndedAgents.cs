using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The cards whose agent ended and can be resumed, so the board says it before a card is opened. It answers as the card's seat does (<see cref="CardSeats"/>),
/// from what the board read already holds: no read per card. When in doubt a card is left out.
/// </summary>
internal sealed class CardEndedAgents(CardAgentProof proof, ILaunchFiles files, CardRunIndex runs)
{
    public async ValueTask<Result<IReadOnlySet<BoardCardId>>> Of(IViewReader views, IReadOnlyList<BoardCardRow> cards, CardLaunches launched, CancellationToken cancellationToken)
    {
        var linked = cards.Where(c => !c.HandsOff && !c.Archived && launched.Links.ContainsKey(c.Id)).ToList();
        if (linked.Count == 0)
        {
            return FrozenSet<BoardCardId>.Empty;
        }

        var listed = await runs.Read(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        // why: an open run may start its next step at any moment
        return linked.Where(c => !listed.Value.Of(c.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status)) && Ended(launched.Launches, launched.Links[c.Id]))
            .Select(static c => c.Id).ToHashSet();
    }

    private bool Ended(IReadOnlyList<LaunchRow> launches, HashSet<string> ids)
    {
        var followed = CardSessionLinks.Follow(launches, ids);
        var last = followed.Where(static l => l.StartedProcess).OrderByDescending(static l => l.Sequence).FirstOrDefault();
        if (last is null || followed.Any(l => CardLaunches.Alive(l, proof.Now)))
        {
            return false;
        }

        var foreign = ids.Where(id => !launches.Any(l => CardSessionLinks.Names(l, [id]))).ToList();

        // why: a launch asked for a moment ago is linked before the launches view shows it
        if (foreign.Exists(static id => id.StartsWith("snd-", StringComparison.Ordinal)))
        {
            return false;
        }

        // why: the same order as the seat: the card's last agent when all links are Sindri's, else any linked conversation that can come back
        if (foreign.Count == 0)
        {
            if (!proof.Over(last))
            {
                return false;
            }

            if (CardAgentResume.GoesOn(last))
            {
                return NotAskedFor(launches, last);
            }
        }

        return launches.Any(l => CardReplyTargets.CanGoOn(l) && CardSessionLinks.Names(l, ids) && files.ReportsTurnEnds(l.Id));
    }

    // false while a resume starts or runs, and once one found the conversation lost
    private static bool NotAskedFor(IReadOnlyList<LaunchRow> launches, LaunchRow last)
    {
        for (var attempt = 0; ; attempt++)
        {
            var launch = CardAgentResume.Id(last.Id, attempt);
            var row = launches.FirstOrDefault(l => l.Id == launch);
            if (row is null)
            {
                return true;
            }

            if (row.State != LaunchState.Failed || string.Equals(row.Code, SindriErrors.LaunchNoSession.Code, StringComparison.Ordinal))
            {
                return false;
            }
        }
    }
}
