namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>
/// Closes SSH.NET things away from the caller. After a drop the library still says it is connected, and its disconnect waits for an answer that never comes. So each
/// close gets its own background thread, the caller waits for it up to a limit, and a close that hangs holds no thread-pool thread.
/// </summary>
internal static class Aside
{
    /// <summary>Starts the close.</summary>
    /// <returns>A task that completes when the close ended, well or not. It never faults.</returns>
    internal static Task Start(Action close)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                close();
            }
            catch (Exception closing) when (closing is not OutOfMemoryException)
            {
                // A dead link makes any close fail. There is nothing left to close then, and nobody to tell.
            }

            ended.SetResult();
        })
        {
            IsBackground = true,
            Name = "ssh close",
        };
        thread.Start();
        return ended.Task;
    }

    /// <summary>Starts the close and waits for it, at most <paramref name="limit"/>.</summary>
    internal static async ValueTask Within(Action close, TimeSpan limit, TimeProvider clock)
    {
        using var stop = new CancellationTokenSource();
        _ = await Task.WhenAny(Start(close), Task.Delay(limit, clock, stop.Token)).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
    }
}
