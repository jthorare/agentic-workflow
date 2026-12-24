using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.TrustHostKey;

/// <summary>The state the call ended in.</summary>
/// <param name="State">The state.</param>
public sealed record TrustHostKeyResponse(LinkState State);
