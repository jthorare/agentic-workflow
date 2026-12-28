using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.TrustComputerChange;

/// <summary>The state the call ended in.</summary>
/// <param name="State">The state.</param>
public sealed record TrustComputerChangeResponse(LinkState State);
