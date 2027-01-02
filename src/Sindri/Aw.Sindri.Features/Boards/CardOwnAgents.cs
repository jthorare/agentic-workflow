using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The launches of the card's own agent (issue 6086): the first starts and every resume a wake asked for. A step's agent is not one, and neither is a
/// session a person opened and linked. Read from the ledger, so a launch that is asked for and not in the view yet is there too.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardOwnAgents(IBoardViewReader views, IBoardLedger ledger)
{
    /// <summary>The launches, each with its row; a null row is asked for and not shown yet.</summary>
    /// <param name="card">The card with its links.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<IReadOnlyList<(LaunchId Launch, LaunchRow? Row)>>> Of(BoardCardDetail card, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var own = new List<LaunchId>();
        for (var attempt = 0; ; attempt++)
        {
            var first = CardFirstLook.Id(card.Card.Id, attempt);
            var asked = await Asked(first, cancellationToken).ConfigureAwait(false);
            if (asked.IsError || !asked.Value)
            {
                if (asked.IsError)
                {
                    return asked.Error;
                }

                break;
            }

            own.Add(first);
        }

        var resumed = await Resumed(own, listed.Value, CardSessionLinks.Of(card).ToHashSet(StringComparer.Ordinal), cancellationToken).ConfigureAwait(false);
        return resumed.IsError
            ? resumed.Error
            : Results.Success<IReadOnlyList<(LaunchId, LaunchRow?)>>([.. own.Concat(resumed.Value).Select(id => (id, listed.Value.FirstOrDefault(l => l.Id == id)))]);
    }

    // why: a person's linked session is no agent of the card, but the launch a wake started to continue it is
    private async ValueTask<Result<IReadOnlyList<LaunchId>>> Resumed(IReadOnlyList<LaunchId> own, IReadOnlyList<LaunchRow> launches, HashSet<string> links, CancellationToken cancellationToken)
    {
        var from = new Queue<LaunchId>(own.Concat(launches.Where(l => string.IsNullOrEmpty(l.Step.Run) && CardSessionLinks.Names(l, links)).Select(static l => l.Id)).Distinct());
        var found = new List<LaunchId>();
        while (from.TryDequeue(out var last))
        {
            for (var attempt = 0; ; attempt++)
            {
                var next = CardAgentResume.Id(last, attempt);
                var asked = await Asked(next, cancellationToken).ConfigureAwait(false);
                if (asked.IsError)
                {
                    return asked.Error;
                }

                if (!asked.Value)
                {
                    break;
                }

                found.Add(next);
                from.Enqueue(next);
            }
        }

        return found;
    }

    private async ValueTask<Result<bool>> Asked(LaunchId launch, CancellationToken cancellationToken)
    {
        var asked = await ledger.ByKey(CardFirstLook.Key(launch), cancellationToken).ConfigureAwait(false);
        return asked.IsError ? asked.Error : asked.Value is not null;
    }
}
