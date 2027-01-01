namespace Aw.Sindri.Ui.Api;

/// <summary>
/// What an app sets for its own link to Sindri (<see cref="SindriApiClient"/>, continued): how long a call may take, and what a read does while
/// the views lag.
/// </summary>
internal sealed partial class SindriApiClient
{
    /// <summary>Gets how long a read may take.</summary>
    internal TimeSpan ReadLimit { get; init; } = CallTimeout;

    /// <summary>Gets how long a call that changes something may take.</summary>
    internal TimeSpan WriteLimit { get; init; } = CallTimeout;

    /// <summary>
    /// Gets a value indicating whether a read whose views are behind is made again at once without a sequence, so that the page gets what Sindri has now and
    /// no error. The desktop app says "behind" in words of its own; a phone's page has none.
    /// </summary>
    internal bool TakesViewsBehind { get; init; }

    /// <summary>Makes the next view reads wait until the views hold an event.</summary>
    /// <param name="sequence">The event's sequence.</param>
    // #3734: an event may come from a write that isn't the app's own (a CLI `todo add`), and the views can lag the ledger.
    // The first view read after it waits for its sequence like the read after the app's own command; never lowers a
    // sequence already pending.
    internal void WaitFor(long sequence)
    {
        long seen;
        do
        {
            seen = Volatile.Read(ref _after);
        }
        while (sequence > seen && Interlocked.CompareExchange(ref _after, sequence, seen) != seen);
    }
}
