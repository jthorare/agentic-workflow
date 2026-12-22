using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.PairAgain;

/// <summary>The state the call ended in.</summary>
/// <param name="State">The state.</param>
public sealed record PairAgainResponse(LinkState State);
