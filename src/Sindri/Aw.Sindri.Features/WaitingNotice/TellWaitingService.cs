using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.WaitingNotice;

internal sealed class TellWaitingService(
    IViewReader views, IProjectorStatus status, WaitingBoards boards, IAskingCards asking, IWaitingMarks marks, IEnumerable<IWaitingTeller> tellers, TimeProvider clock)
    : IService<TellWaitingRequest, TellWaitingResponse>
{
    // one thing that may be told: a row of Needs you, or a card whose agent asks. Waits with one key are one wait for the person
    private sealed record Wait(string Mark, string Key, WaitingCard? Card, NeedsYouRow? Row);

    public async ValueTask<Result<TellWaitingResponse>> Handle(TellWaitingRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (status.Current.Rebuilding)
        {
            return new TellWaitingResponse(0);
        }

        var now = clock.GetUtcNow();
        var waits = await Waits(now, cancellationToken).ConfigureAwait(false);
        if (waits.IsError)
        {
            return waits.Error;
        }

        // why: the questions are told when the asking agents can't be read; the read's error is still the answer
        var told = await Tell(waits.Value.Waits, waits.Value.Unread is not null, now, cancellationToken).ConfigureAwait(false);
        return waits.Value.Unread is { } unread ? unread : told;
    }

    private async ValueTask<Result<TellWaitingResponse>> Tell(IReadOnlyList<Wait> waits, bool partial, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var total = waits.DistinctBy(static w => w.Key, StringComparer.Ordinal).Count();
        foreach (var teller in partial ? [] : tellers)
        {
            await teller.Still(total, cancellationToken).ConfigureAwait(false);
        }

        var claimed = await Claim(waits, cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        var untold = claimed.Value;
        if (untold.Count == 0)
        {
            return new TellWaitingResponse(0);
        }

        var batch = await Batch(untold, now, cancellationToken).ConfigureAwait(false);
        batch = batch with { Total = total, Partial = partial };
        foreach (var teller in tellers)
        {
            await teller.Tell(batch, cancellationToken).ConfigureAwait(false);
        }

        return new TellWaitingResponse(untold.Count);
    }

    private async ValueTask<WaitingBatch> Batch(IReadOnlyList<IGrouping<string, Wait>> groups, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var batch = Banner(groups, now);
        if (groups.Count != 1 || groups[0].Skip(1).Any())
        {
            return batch;
        }

        var single = groups[0].First();
        var row = single.Row;
        return batch with
        {
            HighRisk = await HighRisk(row, cancellationToken).ConfigureAwait(false),
            Title = row?.Title,
            Summary = row?.Reason,
            Target = single.Card?.Card.Value,
        };
    }

    private async ValueTask<bool> HighRisk(NeedsYouRow? row, CancellationToken cancellationToken)
    {
        if (row?.Kind != NeedsYouKind.Question)
        {
            return true;
        }

        var triage = await views.Get<InboxTriageRow>(ViewNames.InboxTriage, row.Id.Value, cancellationToken).ConfigureAwait(false);
        return triage.IsError || triage.Value is not { Risk: TriageRisk.Low };
    }

    private async ValueTask<Result<(IReadOnlyList<Wait> Waits, Error? Unread)>> Waits(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var records = await views.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        if (records.IsError)
        {
            return records.Error;
        }

        var waits = new List<Wait>();
        foreach (var row in WaitingRule.Due(records.Value.Select(static r => r.Row), now))
        {
            var card = await boards.Of(row, cancellationToken).ConfigureAwait(false);
            var mark = WaitingRule.Mark(row);
            waits.Add(new Wait(mark, card?.Card.Value ?? mark, card, row));
        }

        var cards = await asking.Due(now, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return (waits, cards.Error);
        }

        waits.AddRange(cards.Value.Select(static a => new Wait(WaitingRule.Mark(a.Card.Card, a.Since), a.Card.Card.Value, a.Card, Row: null)));
        return (waits, Unread: null);
    }

    // the waits that weren't told before, marked as told now. why: a card that was told while it already waited for one thing is not told again for a second
    private async ValueTask<Result<IReadOnlyList<IGrouping<string, Wait>>>> Claim(IReadOnlyList<Wait> waits, CancellationToken cancellationToken)
    {
        if (waits.Count == 0)
        {
            return Array.Empty<IGrouping<string, Wait>>();
        }

        var claimed = await marks.Claim([.. waits.Select(static w => w.Mark)], cancellationToken).ConfigureAwait(false);
        if (claimed.IsError)
        {
            return claimed.Error;
        }

        var fresh = claimed.Value.ToHashSet(StringComparer.Ordinal);
        IGrouping<string, Wait>[] untold = [.. waits.GroupBy(static w => w.Key, StringComparer.Ordinal).Where(g => g.All(w => fresh.Contains(w.Mark)))];
        return untold;
    }

    private static WaitingBatch Banner(IReadOnlyList<IGrouping<string, Wait>> waiting, DateTimeOffset now)
    {
        var cards = waiting.Select(static g => g.Select(static w => w.Card).FirstOrDefault(static c => c is not null)).ToList();
        var names = new SortedSet<string>(cards.OfType<WaitingCard>().Select(static c => c.Board), StringComparer.Ordinal);
        var one = waiting.Count == 1 ? cards[0] : null;
        var identity = "waiting:" + string.Join(',', waiting.SelectMany(static g => g).Select(static w => w.Mark).Order(StringComparer.Ordinal));
        return new WaitingBatch(identity, waiting.Count, [.. names], cards.Count(static c => c is null), Link(waiting, one), now, one?.Title);
    }

    // why: the app opens a card, a run or a decision by its own link; several waits, or another kind of row, open the list
    private static string Link(IReadOnlyList<IGrouping<string, Wait>> waiting, WaitingCard? one)
    {
        if (one is not null)
        {
            return "card/" + one.BoardId.Value + "/" + one.Card.Value;
        }

        var route = waiting.Count == 1 ? waiting[0].First().Row?.Open.Route : null;
        return route is not null && (route.StartsWith("workflow-run/", StringComparison.Ordinal) || route.StartsWith("decision/", StringComparison.Ordinal))
            ? route
            : "home/needs-you";
    }
}
