namespace Aw.RemoteLink.Core;

/// <summary>What a link takes from the app around it.</summary>
/// <param name="Observer">Told of every state change.</param>
/// <param name="Clock">The time source of every wait.</param>
/// <param name="DeviceName">The name this phone shows on the computer when it pairs. It goes in the HTTP pair body only, never into a shell command.</param>
/// <param name="ReconnectTries">How many reconnect tries a lost link makes before it ends as <see cref="LinkFailure.ConnectionLost"/>.</param>
public sealed record LinkEnvironment(ILinkObserver Observer, TimeProvider Clock, string DeviceName, int ReconnectTries = LinkRules.ReconnectTries);
