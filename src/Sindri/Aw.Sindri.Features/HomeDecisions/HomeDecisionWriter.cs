using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>Notify phones only after Home commits a new decision or a new round of review.</summary>
internal sealed class HomeDecisionWriter(HomeRowWriter writer, IPhoneSends phones)
{
    internal async ValueTask<Result<int>> Write(HomePlan plan, ScheduledRun run, CancellationToken cancellationToken)
    {
        var written = await writer.Write(plan, run, cancellationToken).ConfigureAwait(false);
        if (written.IsError || written.Value == 0)
        {
            return written;
        }

        foreach (var change in plan.Raised.Concat(plan.Changed.Where(static c => c.Restarted)))
        {
            var row = change.Row;
            var review = row.Decision?.Surfaces.FirstOrDefault(static s => string.Equals(s.Source, ReviewWaitSource.SourceName, StringComparison.Ordinal));
            if (BoardPr.TryParse(review?.Ref, out var repo, out var number))
            {
                var why = row.Facts.FirstOrDefault(static fact => fact.Kind == HomeFactKind.Why)?.Text ?? "Review requested";
                await phones.TellPrReady(repo, number, row.Title, why, cancellationToken).ConfigureAwait(false);
            }
        }

        await phones.TellWidgetRefresh(cancellationToken).ConfigureAwait(false);
        return written;
    }
}
