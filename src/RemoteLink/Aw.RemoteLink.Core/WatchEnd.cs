namespace Aw.RemoteLink.Core;

/// <summary>How the watch over a connected link ended.</summary>
/// <param name="Final">The failure that ends the link for good, or null for a drop the keeper repairs.</param>
/// <param name="Detail">What the transport or the probe said.</param>
/// <param name="Change">The two installs, when another Sindri answered.</param>
/// <param name="Next">The new link that won the race against the old one, or null.</param>
/// <param name="Returned">True when the drop was found right after a return or a changed network: the first try has no wait.</param>
/// <param name="Dial">The dial that already runs beside the old link and counts as the first try, or null.</param>
/// <param name="LastTry">Why the dial failed that the reconnect goes on from, or null after a drop.</param>
internal sealed record WatchEnd(LinkFailure? Final, string Detail, InstallChange? Change = null, LiveLink? Next = null, bool Returned = false, RaceDial? Dial = null, LinkFailure? LastTry = null);
