using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// Keeps what the tabs show current while the link is up and the app is on the screen. An event only says that something changed: everything shown is read again,
/// nothing is patched. When the stream ends, for whatever reason, it says so at once, then reads again and listens again. It stops as soon as the app leaves, so nothing polls behind it.
/// </summary>
#pragma warning disable CA1001 // why: Stop disposes the source, and the frame stops the reads whenever the app or the link goes
internal sealed class LiveReads(ISindriApi api, Func<Uri> address, TimeProvider clock, Func<Task<long>> readAll, Action? ended = null)
#pragma warning restore CA1001
{
    internal static readonly TimeSpan Again = TimeSpan.FromSeconds(5);
    private CancellationTokenSource? _running;

    /// <summary>Gets the task of the last start, for a test to await after <see cref="Stop"/>.</summary>
    internal Task Run { get; private set; } = Task.CompletedTask;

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

    private async Task Watch(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                // What the read holds: an event up to there is already on the screen.
                var seen = await readAll().ConfigureAwait(true);
                await foreach (var next in api.Events(address(), seen, stop).ConfigureAwait(true))
                {
                    if (next.Sequence > seen)
                    {
                        seen = Math.Max(next.Sequence, await readAll().ConfigureAwait(true));
                    }
                }

                // Sindri ends the stream when it removes this phone: the link asks now, not at its next probe.
                ended?.Invoke();
                await Task.Delay(Again, clock, stop).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The app left, or the link went.
        }
    }
}
