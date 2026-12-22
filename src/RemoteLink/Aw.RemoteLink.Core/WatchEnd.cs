namespace Aw.RemoteLink.Core;

/// <summary>How the watch over a connected link ended.</summary>
/// <param name="Final">The failure that ends the link for good, or null for a drop the keeper repairs.</param>
/// <param name="Detail">What the transport or the probe said.</param>
/// <param name="Change">The two installs, when another Sindri answered.</param>
internal sealed record WatchEnd(LinkFailure? Final, string Detail, InstallChange? Change = null);
