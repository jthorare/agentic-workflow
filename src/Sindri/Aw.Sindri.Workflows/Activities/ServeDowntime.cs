using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// How long Sindri was stopped inside a span (issue 6025): an agent session goes on while Sindri is stopped, so a step's time limit gets that time back. It reads the 'process.stopped' and
/// 'process.started' events by their keys, newest epoch first. A start with no stop before it (a crash) gives nothing back: nobody recorded when the process ended.
/// </summary>
/// <param name="ledger">The ledger.</param>
internal sealed class ServeDowntime(ILedgerStore ledger)
{
    private const int MaxEpochs = 64;

    /// <summary>The stopped time between <paramref name="since"/> and <paramref name="now"/>.</summary>
    /// <param name="since">The start of the span.</param>
    /// <param name="now">The end of the span.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The time; zero when the ledger can't be read.</returns>
    public async ValueTask<TimeSpan> Down(DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var latest = await ledger.Latest(EventTypes.ProcessStarted, cancellationToken).ConfigureAwait(false);
        if (latest.IsError || latest.Value is not { } started)
        {
            return TimeSpan.Zero;
        }

        var marks = await Marks(started.Epoch, async key => await ledger.ByKey(key, cancellationToken).ConfigureAwait(false) is { IsError: false, Value: { } found } ? found.Envelope.OccurredAt : null, since)
            .ConfigureAwait(false);
        return Sum(marks, since, now);
    }

    /// <summary>The stops and starts from <paramref name="epoch"/> back to the first start at or before <paramref name="since"/>, at most 64 epochs.</summary>
    /// <param name="epoch">The newest epoch.</param>
    /// <param name="at">When the event with a key happened; null when there is none.</param>
    /// <param name="since">The start of the span.</param>
    /// <returns>Each event's time, and whether it is a start.</returns>
    internal static async ValueTask<IReadOnlyList<(DateTimeOffset At, bool Up)>> Marks(long epoch, Func<string, ValueTask<DateTimeOffset?>> at, DateTimeOffset since)
    {
        var marks = new List<(DateTimeOffset At, bool Up)>();
        for (var e = epoch; e >= 1 && epoch - e < MaxEpochs; e--)
        {
            if (await at(Key(EventTypes.ProcessStopped, e)).ConfigureAwait(false) is { } stopped)
            {
                marks.Add((stopped, false));
            }

            if (await at(Key(EventTypes.ProcessStarted, e)).ConfigureAwait(false) is not { } started)
            {
                continue;
            }

            marks.Add((started, true));
            if (started <= since)
            {
                break;
            }
        }

        return marks;
    }

    /// <summary>The time between each stop and the start that follows it, inside the span.</summary>
    /// <param name="marks">The stops and starts, in any order.</param>
    /// <param name="since">The start of the span.</param>
    /// <param name="now">The end of the span.</param>
    /// <returns>The time.</returns>
    internal static TimeSpan Sum(IEnumerable<(DateTimeOffset At, bool Up)> marks, DateTimeOffset since, DateTimeOffset now)
    {
        var total = TimeSpan.Zero;
        DateTimeOffset? stopped = null;
        foreach (var (at, up) in marks.OrderBy(static m => m.At))
        {
            if (!up)
            {
                stopped = at;
                continue;
            }

            if (stopped is { } down)
            {
                var from = down > since ? down : since;
                var until = at < now ? at : now;
                total += until > from ? until - from : TimeSpan.Zero;
            }

            stopped = null;
        }

        return total;
    }

    private static string Key(string type, long epoch) => string.Create(CultureInfo.InvariantCulture, $"{type}:{epoch}");
}
