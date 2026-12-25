using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.WaitingNotice;

/// <summary>
/// Tells every teller about the Needs You rows that became due (<see cref="WaitingRule"/>), each once. The rows that are due together go as one batch.
/// It looks at nothing while the views rebuild: a replayed question looks open until its answer is folded again.
/// </summary>
/// <param name="views">The 'needs_you' view.</param>
/// <param name="status">Whether the views rebuild.</param>
/// <param name="boards">Names the board of a row.</param>
/// <param name="marks">What was told.</param>
/// <param name="tellers">The ways to tell.</param>
/// <param name="clock">The time.</param>
internal sealed class TellWaitingService(IViewReader views, IProjectorStatus status, WaitingBoards boards, IWaitingMarks marks, IEnumerable<IWaitingTeller> tellers, TimeProvider clock)
    : IService<TellWaitingRequest, TellWaitingResponse>
{
    public async ValueTask<Result<TellWaitingResponse>> Handle(TellWaitingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (status.Current.Rebuilding)
        {
            return new TellWaitingResponse(0);
        }

        var records = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var now = clock.GetUtcNow();
        var claimed = await Claim(WaitingRule.Due(records.Value.Select(static r => r.Row), now), cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        var rows = claimed.Value;
        if (rows.Count == 0)
        {
            return new TellWaitingResponse(0);
        }

        var batch = await Batch(rows, now, cancellationToken).ConfigureAwait(false);
        foreach (var teller in tellers)
        {
            await teller.Tell(batch, cancellationToken).ConfigureAwait(false);
        }

        return new TellWaitingResponse(rows.Count);
    }

    // the due rows that weren't told before, marked as told now
    private async ValueTask<Result<IReadOnlyList<NeedsYouRow>>> Claim(IReadOnlyList<NeedsYouRow> due, CancellationToken cancellationToken)
    {
        if (due.Count == 0)
        {
            return Array.Empty<NeedsYouRow>();
        }

        var claimed = await marks.Claim([.. due.Select(WaitingRule.Mark)], cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        var fresh = claimed.Value.ToHashSet(StringComparer.Ordinal);
        NeedsYouRow[] untold = [.. due.Where(r => fresh.Contains(WaitingRule.Mark(r)))];
        return untold;
    }

    private async ValueTask<WaitingBatch> Batch(IReadOnlyList<NeedsYouRow> rows, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var unboarded = 0;
        foreach (var row in rows)
        {
            if (await boards.Of(row, cancellationToken).ConfigureAwait(false) is { } name)
            {
                _ = names.Add(name);
            }
            else
            {
                unboarded++;
            }
        }

        // why: the app opens a run or a decision by its own link; several rows, or another kind of row, open the list
        var link = rows is [var one] && (one.Open.Route.StartsWith("workflow-run/", StringComparison.Ordinal) || one.Open.Route.StartsWith("decision/", StringComparison.Ordinal))
            ? one.Open.Route
            : "home/needs-you";
        var identity = "waiting:" + string.Join(',', rows.Select(WaitingRule.Mark).Order(StringComparer.Ordinal));
        return new WaitingBatch(identity, rows.Count, [.. names], unboarded, link, now);
    }
}
