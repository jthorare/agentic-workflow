namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>What waits on the test's UI thread.</summary>
internal static class UiQueue
{
    /// <summary>Lets everything that is queued on the UI thread run, and what that queues in turn, with no clock in it. Work on another thread is not waited for.</summary>
    internal static async Task Drain()
    {
        // why: the queue is first in, first out, so each turn runs what was queued before it
        for (var i = 0; i < 100; i++)
        {
            await Task.Yield();
        }
    }
}
