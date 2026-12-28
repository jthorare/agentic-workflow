namespace Aw.RemoteLink.Core;

/// <summary>Runs work that no caller awaits, so that a failure becomes a Failed state the observer sees and never an unobserved exception.</summary>
internal static class BackgroundWork
{
    internal static async Task Observe(Func<Task> work, LinkStateBox box, string what, CancellationToken stop)
    {
        try
        {
            await work().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Ended on purpose: Disconnect or a new call cancelled it.
        }
#pragma warning disable CA1031 // The last line of defence for work nobody awaits: any other failure must reach the observer.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            box.Set(LinkState.Failed(LinkFailure.Other, $"{what} failed: {failure.GetType().Name}: {failure.Message}"));
        }
    }
}
