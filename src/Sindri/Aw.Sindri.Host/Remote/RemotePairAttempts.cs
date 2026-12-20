using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Decides which pair attempts reach the service, which writes an audit row for each one it sees. Under the cap every attempt does. Past it the code is only looked up: a right one
/// still goes on, a wrong one is counted in memory and told to wait.
/// </summary>
/// <param name="limiter">The cap on wrong codes.</param>
/// <param name="store">Where the open codes are looked up.</param>
/// <param name="wrongCodes">The count of the codes refused past the cap, for 'sindri remote status'.</param>
internal sealed class RemotePairAttempts(RemotePairLimiter limiter, IPairedDeviceStore store, RemoteWrongCodes wrongCodes)
{
    /// <summary>Admits one attempt or tells it to wait.</summary>
    /// <param name="typed">The code as it was typed.</param>
    /// <param name="ct">Stops the lookup.</param>
    /// <returns>Whether the attempt holds one of the cap's places, and how long to wait when it may not go on.</returns>
    internal async ValueTask<Attempt> Begin(string? typed, CancellationToken ct)
    {
        if (limiter.Take() is not { } wait)
        {
            return new Attempt(HoldsPlace: true, Wait: null);
        }

        if (await Pairs(typed, ct).ConfigureAwait(false))
        {
            return new Attempt(HoldsPlace: false, Wait: null);
        }

        wrongCodes.Add();
        return new Attempt(HoldsPlace: false, wait);
    }

    /// <summary>Ends an attempt whose code was not wrong: only a wrong code spends the cap.</summary>
    /// <param name="attempt">The attempt.</param>
    internal void NotWrong(Attempt attempt)
    {
        if (attempt.HoldsPlace)
        {
            limiter.GiveBack();
        }
    }

    private async ValueTask<bool> Pairs(string? typed, CancellationToken ct) =>
        RemoteSecrets.NormalizeCode(typed) is { } code && await store.Pairs(RemoteSecrets.Hash(code), ct).ConfigureAwait(false) is { IsSuccess: true, Value: true };

    /// <summary>One attempt.</summary>
    /// <param name="HoldsPlace">Whether it took one of the cap's places.</param>
    /// <param name="Wait">How long to wait when it may not go on, else null.</param>
    internal readonly record struct Attempt(bool HoldsPlace, TimeSpan? Wait);
}
