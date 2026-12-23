namespace Aw.RemoteLink.Core;

/// <summary>
/// Disposes on the side. The ssh library's disconnect and forward stop hang after the link dropped, so the state machine never waits for a dispose:
/// it starts it and moves on. A dispose that fails or never ends harms nobody; a state machine that waited for it would stop at the first dead link.
/// </summary>
internal static class SideDispose
{
    /// <summary>Starts the dispose of each thing and returns at once. Give the forward before its session.</summary>
    /// <param name="things">What to dispose; nulls are skipped.</param>
    internal static void Of(params IAsyncDisposable?[] things)
    {
        foreach (var thing in things)
        {
            if (thing is not null)
            {
                _ = Run(thing);
            }
        }
    }

    private static async Task Run(IAsyncDisposable thing) => await thing.DisposeAsync().ConfigureAwait(false);
}
