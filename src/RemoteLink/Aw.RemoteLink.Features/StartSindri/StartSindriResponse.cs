using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.StartSindri;

/// <summary>The state the call ended in.</summary>
/// <param name="State">The state.</param>
public sealed record StartSindriResponse(LinkState State);
