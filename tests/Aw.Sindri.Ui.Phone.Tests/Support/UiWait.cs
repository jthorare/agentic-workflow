using System.Runtime.CompilerServices;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The wait of the terminal tests: turns of the UI thread until something is there.</summary>
internal static class UiWait
{
    // why: a time and not a count of turns: on a loaded computer many turns pass with the work still queued. As long as PhoneRig.Until and WallScreen.Settle
    private static readonly TimeSpan _limit = TimeSpan.FromSeconds(30);

    /// <summary>Waits until <paramref name="there"/> is true; a failure names it. With <paramref name="thenRunJobs"/> it must still be true after the queued work ran.</summary>
    internal static async Task Until(Func<bool> there, bool thenRunJobs = false, [CallerArgumentExpression(nameof(there))] string what = "")
    {
        var from = TimeProvider.System.GetTimestamp();
        while (!there())
        {
            if (TimeProvider.System.GetElapsedTime(from) >= _limit)
            {
                Assert.Fail($"waited half a minute for: {what}");
            }

            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        if (thenRunJobs)
        {
            Dispatcher.UIThread.RunJobs();
            Assert.True(there(), $"gone again after the queued work ran: {what}");
        }
    }
}
