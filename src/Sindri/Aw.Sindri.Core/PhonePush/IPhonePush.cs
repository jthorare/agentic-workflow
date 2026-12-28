namespace Aw.Sindri.Core.PhonePush;

/// <summary>Sends one notification to one phone (port).</summary>
public interface IPhonePush
{
    /// <summary>Sends the note. It may take minutes when the service is busy, so a caller never waits for it in a loop that has other work.</summary>
    /// <param name="address">Where the phone is.</param>
    /// <param name="note">What to say.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>What came of it; no expected failure throws.</returns>
    public ValueTask<PushOutcome> Send(PushAddress address, PushNote note, CancellationToken cancellationToken);
}
