namespace Aw.RemoteLink.Core;

/// <summary>What a link takes from the app around it.</summary>
/// <param name="Observer">Told of every state change.</param>
/// <param name="Clock">The time source of every wait.</param>
/// <param name="DeviceName">The name this phone shows on the computer when it pairs. It goes in the HTTP pair body only, never into a shell command.</param>
/// <param name="ReconnectTries">How many reconnect tries a lost link makes before it ends as <see cref="LinkFailure.ConnectionLost"/>.</param>
public sealed record LinkEnvironment(ILinkObserver Observer, TimeProvider Clock, string DeviceName, int ReconnectTries = LinkRules.ReconnectTries)
{
    /// <summary>
    /// Gets a value indicating whether a lost link tries again for as long as the app is on the screen: no number of tries ends it, the waits grow to
    /// 30 seconds (<see cref="LinkRules.KeptPause"/>) and each state says when the next try is. Only what a person has to change ends it.
    /// </summary>
    public bool KeepTrying { get; init; }

    /// <summary>Gets a source of random integers in [min, max) used to shorten retry pauses. Null keeps the full pause.</summary>
    public Func<int, int, int>? RandomInt { get; init; }
}
