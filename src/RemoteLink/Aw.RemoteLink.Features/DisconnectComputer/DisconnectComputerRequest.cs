using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.DisconnectComputer;

/// <summary>Disconnects and leaves nothing open.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record DisconnectComputerRequest(ComputerId ComputerId);
