using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.ResumeComputer;

/// <summary>The state the call ended in.</summary>
/// <param name="State">The state.</param>
public sealed record ResumeComputerResponse(LinkState State);
