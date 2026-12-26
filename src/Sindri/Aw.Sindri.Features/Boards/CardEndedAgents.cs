using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The cards whose agent ended and can be resumed, so the board says it before a card is opened. It asks most of the questions of the card's seat (<see cref="CardSeats"/>)
/// about what the board read already holds, so it can differ from the seat; an ended card costs a few file checks. When in doubt a card is left out.
/// </summary>
internal sealed class CardEndedAgents(CardAgentProof proof, ILaunchFiles files, CardRunIndex runs, SilentLaunches silent)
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

        var ended = new HashSet<BoardCardId>();
        foreach (var card in linked)
        {
            // why: an open run may start its next step at any moment
            if (!listed.Value.Of(card.Id.Value).Any(static r => CardReplyTargets.IsOpen(r.Status))
                && Resumes(launched.Launches, launched.Links[card.Id]) is { } gone
                && !await silent.Is(gone, proof, cancellationToken).ConfigureAwait(false))   // why: an agent that wrote no conversation has nothing to resume
            {
                _ = ended.Add(card.Id);
            }
        }

        return ended;
    }

    // the ended launch whose conversation the card's seat would offer to resume, or null
    private LaunchRow? Resumes(IReadOnlyList<LaunchRow> launches, HashSet<string> ids)
    {
        var followed = CardSessionLinks.Follow(launches, ids);
        var last = CardAgentResume.Last(launches, ids);
        if (last is null || followed.Any(l => CardLaunches.Alive(l, proof.Now)))
        {
            return null;
        }

        var foreign = CardAgentResume.Foreign(launches, ids).ToList();

        // why: a launch asked for a moment ago is linked before the launches view shows it
        if (foreign.Exists(static id => id.StartsWith("snd-", StringComparison.Ordinal)))
        {
            return null;
        }

        // why: the same order as the seat: the card's last agent when all links are Sindri's, else any linked conversation that can come back
        if (foreign.Count == 0 && CardAgentResume.Proven(last, proof) is { } conversation)
        {
            return conversation.Gone is { } gone && NotAskedFor(launches, gone) ? gone : null;
        }

        return CardReplyTargets.NewestThatComesBack(launches, ids, files);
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

            if (CardAgentResume.Asked(launch, row) is not null)
            {
                return false;
            }
        }
    }
}
