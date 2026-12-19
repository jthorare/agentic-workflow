namespace Aw.RemoteLink.Core;

/// <summary>What a link takes from the app around it.</summary>
/// <param name="Observer">Told of every state change.</param>
/// <param name="Clock">The time source of every wait.</param>
/// <param name="DeviceName">The name this phone shows on the computer when it pairs.</param>
public sealed record LinkEnvironment(ILinkObserver Observer, TimeProvider Clock, string DeviceName);
