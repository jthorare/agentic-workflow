using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Features.SuspendComputer;

/// <summary>Tells the link the app leaves the screen.</summary>
/// <param name="ComputerId">The computer.</param>
public sealed record SuspendComputerRequest(ComputerId ComputerId);
