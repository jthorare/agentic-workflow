using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.InstallKey;

/// <summary>The state the call ended in.</summary>
/// <param name="State">The state.</param>
public sealed record InstallKeyResponse(LinkState State);
