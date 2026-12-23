using System.Collections.Concurrent;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>A UI thread for a unit test: everything awaited or posted inside runs here, in order, one at a time.</summary>
internal sealed class UiPump : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback Run, object? State)> _queue = [];

    /// <summary>Runs a test body on its own UI thread until it ends.</summary>
    internal static void Run(Func<Task> body)
    {
        var before = Current;
        using var pump = new UiPump();
        SetSynchronizationContext(pump);
        try
        {
            var done = body();
            while (!done.IsCompleted)
            {
                if (pump._queue.TryTake(out var item, TimeSpan.FromMilliseconds(5)))
                {
                    item.Run(item.State);
                }
            }

            done.GetAwaiter().GetResult();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }

    /// <inheritdoc />
    public override void Post(SendOrPostCallback d, object? state)
    {
        try
        {
            _queue.Add((d, state), CancellationToken.None);
        }
        catch (ObjectDisposedException)
        {
            // The test is over: a late change of a fake link has nobody to tell.
        }
    }

    public void Dispose() => _queue.Dispose();
}
