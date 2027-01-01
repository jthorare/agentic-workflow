using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Keeps what the tabs show current while the link is up and the app is on the screen. An event only says that something changed: everything shown is read again,
/// nothing is patched. An event that can change none of it reads nothing. Any other counts as seen only once
/// a read holds it; a read that fails or lags is made again.
/// When the stream ends, for whatever reason, it reads again and listens again. It stops as soon as the app leaves, so nothing polls behind it.
/// </summary>
#pragma warning disable CA1001 // why: Stop disposes the source, and the frame stops the reads whenever the app or the link goes
internal sealed class LiveReads(SindriApiClient api, Func<Uri> address, TimeProvider clock, Func<Task<long>> readAll)
#pragma warning restore CA1001
{
    /// <summary>What the read of the tabs gives while nothing was read whole yet.</summary>
    internal const long NotRead = -1;

    internal static readonly TimeSpan Again = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _soon = TimeSpan.FromMilliseconds(200);
    private readonly ReadPace _pace = new(clock);
    private CancellationTokenSource? _running;
    private Task _again = Task.CompletedTask;

    /// <summary>Gets the task of the last start, for a test to await after <see cref="Stop"/>.</summary>
    internal Task Run { get; private set; } = Task.CompletedTask;

    /// <summary>Gets or sets what hears each event and says whether what is shown must be read again for it.</summary>
    internal Func<EventView, bool> Hears { get; set; } = static _ => true;

    /// <summary>Gets or sets what is told that events may have been missed: nothing that was read counts as current any more.</summary>
    internal Action Missed { get; set; } = static () => { };

    internal void Start()
    {
        if (_running is not null)
        {
            return;
        }

        _running = new CancellationTokenSource();
        Run = Watch(_running.Token);
    }

    internal void Stop()
    {
        var stopped = _running;
        _running = null;
        stopped?.Cancel();
        stopped?.Dispose();
    }

    /// <summary>Makes one page's failed read again, alone, waiting longer each time, until it works or the reads stop. One at a time.</summary>
    /// <param name="read">Reads it; true when nothing is left to do.</param>
    internal void Retry(Func<Task<bool>> read)
    {
        if (_running is { } running && _again.IsCompleted)
        {
            _again = Repeat(read, running.Token);
        }
    }

    private async Task Repeat(Func<Task<bool>> read, CancellationToken stop)
    {
        try
        {
            var wait = _soon;
            do
            {
                await Task.Delay(wait, clock, stop).ConfigureAwait(true);
                wait = Longer(wait);
            }
            while (!await read().ConfigureAwait(true));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The app left, or the link went.
        }
    }

    private async Task Watch(CancellationToken stop)
    {
        try
        {
            var pause = _soon;
            while (!stop.IsCancellationRequested)
            {
                Missed();
                api.ForgetNeedsYou();   // why: the stream starts where this read says that Sindri is, and an unchanged answer doesn't say it
                // What the read holds: an event up to there is already on the screen. Before any read worked, the stream would start with Sindri's whole history.
                var seen = await CatchUp(0, stop).ConfigureAwait(true);
                var from = clock.GetTimestamp();
                await foreach (var next in api.Events(address(), seen, stop).ConfigureAwait(true))
                {
                    if (Hears(next) && next.Sequence > seen)
                    {
                        // Events that come during the wait or the read are in the stream still: the next read holds them all.
                        await _pace.Wait(stop).ConfigureAwait(true);
                        seen = await CatchUp(next.Sequence, stop).ConfigureAwait(true);
                        _pace.Mark();
                    }
                }

                // An ended stream may mean that the computer removed this phone, and the next read tells: the first one is soon. Streams that keep ending early
                // wait longer each time.
                if (clock.GetElapsedTime(from) >= Again)
                {
                    pause = _soon;
                }

                await Task.Delay(pause, clock, stop).ConfigureAwait(true);
                pause = Longer(pause);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The app left, or the link went.
        }
    }

    private static TimeSpan Longer(TimeSpan wait) => wait + wait < Again ? wait + wait : Again;

    // Reads until what was read reaches the event, waiting longer each time it doesn't.
    private async Task<long> CatchUp(long to, CancellationToken stop)
    {
        var wait = _soon;
        while (true)
        {
            api.WaitFor(to);   // why: reads that run side by side all hold the event then, and an answer of "unchanged" says that it does
            var read = await readAll().ConfigureAwait(true);
            if (read >= to)
            {
                return read;
            }

            await Task.Delay(wait, clock, stop).ConfigureAwait(true);
            wait = Longer(wait);
        }
    }
}
