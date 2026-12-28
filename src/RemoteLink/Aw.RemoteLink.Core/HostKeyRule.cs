namespace Aw.RemoteLink.Core;

/// <summary>The one rule about host keys: no pin asks the person, the same key goes on, another key stops.</summary>
public static class HostKeyRule
{
    /// <summary>Compares the pin with the key the computer showed.</summary>
    /// <param name="pin">The trusted key, or null when there is none.</param>
    /// <param name="offer">The key the computer showed.</param>
    /// <returns>The verdict.</returns>
    public static HostKeyVerdict Decide(HostKeyPin? pin, HostKeyOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (pin is null)
        {
            return HostKeyVerdict.Ask;
        }

        return string.Equals(pin.Type, offer.Type, StringComparison.Ordinal) && string.Equals(pin.Sha256, offer.Sha256, StringComparison.Ordinal)
            ? HostKeyVerdict.Same
            : HostKeyVerdict.Changed;
    }
}
