using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.ConnectComputer;

/// <summary>The state the connect ended in: connected, waiting for the person to trust a host key, or failed with the reason.</summary>
/// <param name="State">The state.</param>
public sealed record ConnectComputerResponse(LinkState State);
