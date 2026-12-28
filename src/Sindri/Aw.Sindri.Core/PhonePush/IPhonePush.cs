namespace Aw.Sindri.Core.PhonePush;

/// <summary>Sends one notification to one phone (port).</summary>
public interface IPhonePush
{
    /// <summary>
    /// Sends the note. It may take minutes when the service is busy, so a caller never waits for it in a loop that has other work.
    /// Before it sends a newer note to an address, a caller cancels the older send and waits for it to end: else a late try of the
    /// older one can arrive last and put the old count back on the phone.
    /// </summary>
    /// <param name="address">Where the phone is.</param>
    /// <param name="note">What to say.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>What came of it; no expected failure throws.</returns>
    public ValueTask<PushOutcome> Send(PushAddress address, PushNote note, CancellationToken cancellationToken);

    /// <summary>Says whether a send could work now: this computer has what it takes. Nothing is asked of the service.</summary>
    /// <returns>False when something is missing on this computer.</returns>
    public bool CanSend();

    /// <summary>Drops what is kept about every address but these: a phone that was revoked or gave a new address leaves nothing behind.</summary>
    /// <param name="addresses">The addresses that are still in use.</param>
    public void Keep(IReadOnlyCollection<PushAddress> addresses);
}
